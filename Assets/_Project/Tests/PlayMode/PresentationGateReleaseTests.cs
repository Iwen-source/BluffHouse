#nullable enable

using System.Collections;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Presentation;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>用真实牌桌演出检验服务端开放下一回合的瞬间。</summary>
    public sealed class PresentationGateReleaseTests
    {
        [UnityTest]
        public IEnumerator Should_CompletePresentationBeforeTurnStart_When_RouletteDryFires() =>
            VerifyGateRelease(seed: 202609, rouletteSeat: 1, survived: true);

        [UnityTest]
        public IEnumerator Should_CompletePresentationBeforeTurnStart_When_RouletteHitsLocalSeat() =>
            VerifyGateRelease(seed: 202611, rouletteSeat: 2, survived: false);

        private static IEnumerator VerifyGateRelease(int seed, int rouletteSeat, bool survived)
        {
            yield return SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);
            TableController controller = TableController.Active!;
            Assert.IsNotNull(controller);
            EventPlayer player = controller.EventPlayer!;
            Assert.IsNotNull(player);
            Assert.IsNotNull(controller.HandView);

            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: seed);
            using LoopbackSession first = new LoopbackSession(hub);
            using LoopbackSession second = new LoopbackSession(hub);
            using LoopbackSession third = new LoopbackSession(hub);
            using LoopbackSession fourth = new LoopbackSession(hub);
            using MatchClient host = new MatchClient(first);
            using MatchClient guestOne = new MatchClient(second);
            using MatchClient guestTwo = new MatchClient(third);
            using MatchClient guestThree = new MatchClient(fourth);
            MatchClient[] clients = { host, guestOne, guestTwo, guestThree };
            LoopbackSession[] sessions = { first, second, third, fourth };
            MatchClient observer = clients[rouletteSeat];
            Assert.IsTrue(server.Start());
            Assert.AreEqual(1f, server.PresentationDelayScale);
            for (int i = 0; i < clients.Length; i++)
                Assert.IsTrue(clients[i].Connect("127.0.0.1", 7777, "Human" + i));

            long now = 100000L + (long)(Time.realtimeSinceStartupAsDouble * 1000.0);
            server.Poll(now);
            Assert.AreEqual(rouletteSeat, observer.State.MySeat);
            controller.BindMirror(observer.State);
            int originalFps = Application.targetFrameRate;
            GameBootstrap.ApplyFrameRateCap(60);

            int revealCount = 0;
            int rouletteStarts = 0;
            long lastVisualEnd = -1;
            bool releaseChecked = false;
            void ObserveReveal(INetMessage message)
            {
                if (message is ChallengeResolvedMsg reveal) revealCount = reveal.CardIds.Length;
            }
            void ObserveStep(PresentationStepKind kind)
            {
                if (kind == PresentationStepKind.RouletteOutcome) rouletteStarts++;
            }
            void ObserveInputLock(bool locked)
            {
                if (!locked && rouletteStarts > 0)
                    lastVisualEnd = 100000L + (long)(Time.realtimeSinceStartupAsDouble * 1000.0);
            }
            void CheckRelease(MessageSpyRecord record)
            {
                if (record.MessageType != MessageType.TurnStart || record.TargetConnectionId != sessions[rouletteSeat].LocalConnectionId ||
                    !(observer.State.LastRoulette is RouletteResultMsg roulette) || releaseChecked) return;
                TurnStartMsg turn = (TurnStartMsg)MessageCodec.Decode(record.FrameBytes, 0, record.FrameBytes.Length);
                if (turn.TurnSeq <= roulette.TurnSeq) return;

                // 此回调在线帧入队时同步触发，早于客户端收到新回合。
                Assert.AreEqual(3, revealCount);
                Assert.AreEqual(survived, roulette.Survived);
                Assert.AreEqual(rouletteSeat, roulette.Seat);
                Assert.AreEqual(1, rouletteStarts);
                Assert.IsTrue(observer.State.HasPresentedRoulette(roulette), "门控释放时轮盘完成回调必须已执行");
                Assert.IsFalse(player.IsPlaying, "服务端开放回合时 EventPlayer 必须已解除演出锁");
                Assert.AreEqual(0, player.PendingCount);
                long gateRelease = server.GateReleaseUnixMs;
                Assert.That(lastVisualEnd, Is.GreaterThanOrEqualTo(0L).And.LessThanOrEqualTo(gateRelease));
                Assert.AreEqual(25000L, turn.DeadlineMs - gateRelease);
                releaseChecked = true;
                string branch = survived ? "dry" : "hit";
                Debug.Log($"[M5-release] branch={branch} fps={Application.targetFrameRate} revealed={revealCount} " +
                          $"turnSeq={turn.TurnSeq} animationDone=True playing={player.IsPlaying} " +
                          $"headroomMs={gateRelease - lastVisualEnd} dispatchLagMs={now - gateRelease} turnWindowMs={turn.DeadlineMs - gateRelease}");
            }

            observer.State.OnStateChanged += ObserveReveal;
            player.OnStepStarted += ObserveStep;
            player.OnInputLockChanged += ObserveInputLock;
            MessageCodec.OnFrameDispatched += CheckRelease;
            try
            {
                int submittedTurn = 0;
                host.StartMatch();
                double timeout = Time.realtimeSinceStartupAsDouble + 15.0;
                while (!releaseChecked && Time.realtimeSinceStartupAsDouble < timeout)
                {
                    now = 100000L + (long)(Time.realtimeSinceStartupAsDouble * 1000.0);
                    server.Poll(now);
                    observer.Poll(now);
                    if (host.State.TurnSeq == submittedTurn + 1 && submittedTurn < 2 && host.State.DeadlineMs > now)
                    {
                        MatchClient actor = clients[host.State.ActiveSeat];
                        if (submittedTurn == 0)
                            actor.SubmitPlayCards(new[] { actor.State.MyHandIds[0], actor.State.MyHandIds[1], actor.State.MyHandIds[2] });
                        else
                            actor.SubmitChallenge();
                        submittedTurn++;
                    }
                    yield return null;
                }
                Assert.IsTrue(releaseChecked, "必须抓到质疑结算后的下一次 TurnStart");
            }
            finally
            {
                MessageCodec.OnFrameDispatched -= CheckRelease;
                player.OnInputLockChanged -= ObserveInputLock;
                player.OnStepStarted -= ObserveStep;
                observer.State.OnStateChanged -= ObserveReveal;
                controller.BindMirror(null);
                Application.targetFrameRate = originalFps;
            }
        }
    }
}
