#nullable enable

using System.Collections;
using System.Collections.Generic;
using BluffHouse.Game.Presentation;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>A3(P0-05) 服务端权威节奏门控、超时起算、局部慢放曲线与客户端积压快进验证测试。</summary>
    public sealed class PacingAndFastForwardTests
    {
        [Test]
        public void Should_PaceMatchStartAndAiTurnsOverEightSeconds_When_DelayScaleIsOne()
        {
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609, presentationDelayScale: 1.0f);
            List<string> logs = new List<string>(64);
            server.OnPacingLog += line => logs.Add(line);
            Assert.IsTrue(server.Start());

            using MatchClient human = new MatchClient(new LoopbackSession(hub));
            long now = 100000L;
            human.Connect("127.0.0.1", 7777, "HumanHost", 1001UL);
            Pump(server, human, ref now, 5, 50L);

            Assert.IsTrue(server.AddBotToLobby("BotA"));
            Assert.IsTrue(server.AddBotToLobby("BotB"));
            Assert.IsTrue(server.AddBotToLobby("BotC"));
            Pump(server, human, ref now, 3, 50L);

            long humanTurnReceivedAt = -1L;
            TurnStartMsg? humanTurnMsg = null;
            int aiActCountBeforeHuman = 0;

            human.State.OnStateChanged += msg =>
            {
                if (msg is PlayAcceptedMsg pa && pa.Seat != human.State.MySeat)
                {
                    aiActCountBeforeHuman++;
                }
                else if (msg is ChallengeResolvedMsg cr && cr.Challenger != human.State.MySeat)
                {
                    aiActCountBeforeHuman++;
                }

                if (msg is TurnStartMsg ts && ts.Seat == human.State.MySeat)
                {
                    if (aiActCountBeforeHuman < 3 && human.State.MyHandIds.Count > 0)
                    {
                        human.SubmitPlayCards(new[] { human.State.MyHandIds[0] });
                    }
                    else if (aiActCountBeforeHuman >= 3 && humanTurnReceivedAt < 0L)
                    {
                        humanTurnReceivedAt = now;
                        humanTurnMsg = ts;
                    }
                }
            };

            long matchStartMs = now;
            human.StartMatch();
            for (int step = 0; step < 800 && humanTurnReceivedAt < 0L; step++)
            {
                now += 50L;
                server.Poll(now);
                human.Poll(now);
            }

            Assert.IsTrue(humanTurnMsg.HasValue, "应收到 3 个 AI 行动后轮到人类的 TurnStartMsg");
            long elapsedMs = humanTurnReceivedAt - matchStartMs;
            Debug.Log($"[A3-Verify-a] Start={matchStartMs}ms -> HumanTurn={humanTurnReceivedAt}ms | Elapsed={elapsedMs}ms | AiActs={aiActCountBeforeHuman}\n"
                      + string.Join("\n", logs));
            Assert.GreaterOrEqual(elapsedMs, 8000L, "发牌 + 3 个 AI 回合与各演出窗口总耗时必须 >= 8s");

            // 验收 b：DeadlineUnixMs 必须等于 gate 释放时刻 + 25000ms（严格晚于 gate 释放时刻）
            long gateReleaseMs = server.GateReleaseUnixMs;
            long deadlineMs = humanTurnMsg!.Value.DeadlineMs;
            Debug.Log($"[A3-Verify-b] TurnStart turnSeq={humanTurnMsg.Value.TurnSeq} seat={humanTurnMsg.Value.Seat} gateRelease={gateReleaseMs}ms deadline={deadlineMs}ms delta={deadlineMs - gateReleaseMs}ms");
            Assert.AreEqual(gateReleaseMs + 25000L, deadlineMs, "TurnStartMsg.DeadlineMs 必须从演出门控释放时刻起算 25s");
        }

        [Test]
        public void Should_CompleteFullPacedMatchWithChallengeAndRoulette_When_DelayScaleIsOne()
        {
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609, presentationDelayScale: 1.0f);
            Assert.IsTrue(server.Start());

            using MatchClient observer = new MatchClient(new LoopbackSession(hub));
            long now = 200000L;
            observer.Connect("127.0.0.1", 7777, "ObserverHost", 2001UL);
            Pump(server, observer, ref now, 5, 50L);

            Assert.IsTrue(server.AddBotToLobby("Bot1"));
            Assert.IsTrue(server.AddBotToLobby("Bot2"));
            Assert.IsTrue(server.AddBotToLobby("Bot3"));
            Pump(server, observer, ref now, 3, 50L);

            int challenges = 0;
            int roulettes = 0;
            bool ended = false;
            observer.State.OnStateChanged += msg =>
            {
                if (msg is ChallengeResolvedMsg) challenges++;
                else if (msg is RouletteResultMsg) roulettes++;
                else if (msg is MatchEndedMsg) ended = true;
                else if (msg is TurnStartMsg ts && ts.Seat == observer.State.MySeat && observer.State.MyHandIds.Count > 0)
                {
                    // 人类座位每次轮到就出 1 张牌，让整局自然推进直至分出胜负
                    observer.SubmitPlayCards(new[] { observer.State.MyHandIds[0] });
                }
            };

            long startMs = now;
            observer.StartMatch();
            for (int step = 0; step < 6000 && !ended; step++)
            {
                now += 100L;
                server.Poll(now);
                observer.Poll(now);
            }

            long totalMs = now - startMs;
            Debug.Log($"[A3-Verify-f] FullMatchEnded={ended} TotalDuration={totalMs}ms ({totalMs / 1000.0:F2}s) Challenges={challenges} Roulettes={roulettes}");
            Assert.IsTrue(ended, "完整节奏对局应顺利完赛");
            Assert.GreaterOrEqual(challenges, 1, "完整对局应包含至少一次质疑翻牌");
            Assert.GreaterOrEqual(roulettes, 1, "完整对局应包含至少一次轮盘开枪");
            Assert.GreaterOrEqual(totalMs, 15000L, "带权威演出冷却的完整对局不应在极短时间内瞬间跑完");
        }

        [UnityTest]
        public IEnumerator Should_CoalesceProcessAndKeepOutcomes_When_EventPlayerBacklogReachesFour()
        {
            GameObject go = new GameObject("A3_TestEventPlayer");
            EventPlayer player = go.AddComponent<EventPlayer>();
            player.SetDurationScale(0.05f);

            // 连续入队：第 1 条立刻开始播，随后 4 条进入队列（2 过程 + 2 结果）达到 >=4 阈值立刻触发合并
            player.EnqueuePlayCards(1, 1);                                    // 立即出队开始播
            player.EnqueueDeal(new[] { 0, 1, 2, 3, 4 });                      // 过程类（应合并丢弃并应用手牌）
            player.EnqueuePlayCards(2, 2);                                    // 过程类（应合并丢弃）
            player.EnqueueChallengeReveal(new[] { 12, 25 });                  // 结果类（必须保留）
            player.EnqueueRoulette(1, survived: false, isLocalPlayer: false); // 结果类（必须保留，触发 >=4 合并）

            Assert.GreaterOrEqual(player.FastForwardTriggerCount, 1, "队列积压 >= 4 时必须触发合并快进");
            string dropped = string.Join(",", player.LastFastForwardDropped);
            string kept = string.Join(",", player.LastFastForwardKept);
            Debug.Log($"[A3-Verify-d] FastForwardTriggers={player.FastForwardTriggerCount} Dropped=[{dropped}] Kept=[{kept}]");

            CollectionAssert.Contains(player.LastFastForwardDropped, PresentationStepKind.DealProcess);
            CollectionAssert.Contains(player.LastFastForwardDropped, PresentationStepKind.PlayCardsProcess);
            CollectionAssert.Contains(player.LastFastForwardKept, PresentationStepKind.ChallengeRevealOutcome);
            CollectionAssert.Contains(player.LastFastForwardKept, PresentationStepKind.RouletteOutcome);

            // 验证局部慢放速度曲线（0..0.12s 顿帧 → 0.12..0.72s 0.35倍速 → 1.0）
            Assert.AreEqual(0f, EventPlayer.EvaluateHitSlowMoSpeed(0.05f), 0.001f);
            Assert.AreEqual(0.35f, EventPlayer.EvaluateHitSlowMoSpeed(0.30f), 0.001f);
            Assert.AreEqual(1.0f, EventPlayer.EvaluateHitSlowMoSpeed(0.80f), 0.001f);

            float waitStart = Time.realtimeSinceStartup;
            while (player.IsPlaying && (Time.realtimeSinceStartup - waitStart) < 3f)
            {
                yield return null;
            }

            Assert.IsFalse(player.IsPlaying, "剩余保留的结果类演出应播放完毕");
            Object.Destroy(go);
        }

        private static void Pump(MatchServer server, MatchClient client, ref long now, int steps, long deltaMs)
        {
            for (int i = 0; i < steps; i++)
            {
                now += deltaMs;
                server.Poll(now);
                client.Poll(now);
            }
        }
    }
}
