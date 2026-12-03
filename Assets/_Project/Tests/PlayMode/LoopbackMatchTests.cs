#nullable enable

using System.Collections;
using BluffHouse.Core;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>进程内 4 端 Loopback 联机对局与权限校验 PlayMode 测试。</summary>
    public sealed class LoopbackMatchTests
    {
        private static void PumpAll(LoopbackHub hub, MatchServer server, MatchClient[] clients, ref long nowMs, int steps = 5)
        {
            for (int s = 0; s < steps; s++)
            {
                nowMs += 20L;
                server.Poll(nowMs);
                for (int i = 0; i < clients.Length; i++) clients[i].Poll(nowMs);
                hub.Pump(nowMs);
            }
        }

        private static void SetupFourClientMatch(
            out LoopbackHub hub,
            out MatchServer server,
            out MatchClient[] clients,
            out long nowMs)
        {
            hub = new LoopbackHub(LoopbackNetworkProfile.Ideal, 3030);
            LoopbackSession hostSession = new LoopbackSession(hub);
            server = new MatchServer(hostSession, 2026, presentationDelayScale: 0f);
            Assert.IsTrue(server.Start(7777));

            clients = new MatchClient[4];
            nowMs = 1000L;
            for (int i = 0; i < 4; i++)
            {
                LoopbackSession cs = new LoopbackSession(hub);
                clients[i] = new MatchClient(cs);
                Assert.IsTrue(clients[i].Connect("127.0.0.1", 7777, "P" + i, (ulong)(1000 + i)));
            }

            PumpAll(hub, server, clients, ref nowMs);
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(clients[i].State.IsJoined);
                Assert.AreEqual(i, clients[i].State.MySeat);
                clients[i].SetReady(true);
            }

            PumpAll(hub, server, clients, ref nowMs);
            clients[0].StartMatch(0);
            PumpAll(hub, server, clients, ref nowMs);
        }

        /// <summary>验证 4 个 LoopbackSession 客户端能完整打完一局且四端终局状态一致。</summary>
        [UnityTest]
        public IEnumerator Loopback_FourClients_CompleteOneMatch()
        {
            SetupFourClientMatch(out LoopbackHub hub, out MatchServer server, out MatchClient[] clients, out long nowMs);
            DeterministicRng rng = new DeterministicRng(9001);

            int guard = 0;
            while (clients[0].State.Phase != MatchPhase.Ended && guard < 400)
            {
                guard++;
                int active = clients[0].State.ActiveSeat;
                MatchClient actor = clients[active];
                if (actor.State.CanChallenge && rng.Next(100) < 35)
                {
                    actor.SubmitChallenge();
                }
                else if (actor.State.MyHandIds.Count == 0)
                {
                    actor.SubmitPass();
                }
                else
                {
                    actor.SubmitPlayCards(new[] { actor.State.MyHandIds[0] });
                }

                PumpAll(hub, server, clients, ref nowMs, 4);
                yield return null;
            }

            Assert.AreEqual(MatchPhase.Ended, clients[0].State.Phase);
            int winner = clients[0].State.WinnerSeat;
            Assert.IsTrue(winner >= 0 && winner < 4);
            for (int i = 1; i < 4; i++)
            {
                Assert.AreEqual(MatchPhase.Ended, clients[i].State.Phase);
                Assert.AreEqual(winner, clients[i].State.WinnerSeat);
            }

            for (int i = 0; i < 4; i++) clients[i].Dispose();
            server.Dispose();
        }

        /// <summary>验证非当前行动座位提交出牌被服务端拒绝并返回 NotYourTurn。</summary>
        [UnityTest]
        public IEnumerator Loopback_Rejects_PlayWhenNotYourTurn()
        {
            SetupFourClientMatch(out LoopbackHub hub, out MatchServer server, out MatchClient[] clients, out long nowMs);
            yield return null;

            int active = clients[0].State.ActiveSeat;
            int wrongSeat = (active + 1) % 4;
            int turnBefore = clients[0].State.TurnSeq;

            MatchClient wrongClient = clients[wrongSeat];
            wrongClient.SubmitPlayCards(new[] { wrongClient.State.MyHandIds[0] });
            PumpAll(hub, server, clients, ref nowMs);

            Assert.IsTrue(wrongClient.State.LastError.HasValue);
            Assert.AreEqual((byte)ErrorCode.NotYourTurn, wrongClient.State.LastError!.Value.Code);
            Assert.AreEqual(turnBefore, clients[0].State.TurnSeq);

            for (int i = 0; i < 4; i++) clients[i].Dispose();
            server.Dispose();
        }

        /// <summary>验证客户端 A 冒充当前行动座位 B 提交出牌会被服务端拒绝且不断线。</summary>
        [UnityTest]
        public IEnumerator Loopback_Rejects_SpoofedSeat()
        {
            SetupFourClientMatch(out LoopbackHub hub, out MatchServer server, out MatchClient[] clients, out long nowMs);
            yield return null;

            int activeSeat = clients[0].State.ActiveSeat;
            int attackerSeat = (activeSeat + 1) % 4;
            MatchClient attacker = clients[attackerSeat];
            int victimCardId = clients[activeSeat].State.MyHandIds[0];

            // 攻击者用自己的连接发送声称为 activeSeat 的出牌指令
            attacker.SendRaw(new PlayCardsMsg(clients[0].State.TurnSeq, (byte)activeSeat, new[] { victimCardId }));
            PumpAll(hub, server, clients, ref nowMs);

            Assert.IsTrue(attacker.IsConnected, "冒充请求应被拒绝但不应断开连接。");
            Assert.IsTrue(attacker.State.LastError.HasValue);
            Assert.AreEqual((byte)ErrorCode.NotYourTurn, attacker.State.LastError!.Value.Code);
            Assert.AreEqual("seat_spoof", attacker.State.LastError!.Value.Message);

            for (int i = 0; i < 4; i++) clients[i].Dispose();
            server.Dispose();
        }
    }
}
