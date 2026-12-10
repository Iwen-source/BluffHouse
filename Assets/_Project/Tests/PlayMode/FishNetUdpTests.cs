#nullable enable

using System;
using System.Collections;
using BluffHouse.Core;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Net.Client;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>真实 FishNet Tugboat UDP 127.0.0.1 端到端集成测试，验证真机 Play 路径无断联与瞬间超时。</summary>
    public sealed class FishNetUdpTests
    {
        private IDisposable? _settingsScope;

        /// <summary>隔离此用例的设置与帧率限制。</summary>
        [SetUp]
        public void SetUp() => _settingsScope = PlayModeSettingsIsolation.BeginUncappedTest();

        /// <summary>恢复进入用例前的设置路径、帧率和垂直同步。</summary>
        [TearDown]
        public void TearDown() => _settingsScope?.Dispose();

        [UnityTest]
        public IEnumerator FishNetUdp_HostSoloVs3Ai_CompletesFullMatch()
        {
            const ushort port = 17777;
            using AppFlow flow = new AppFlow();
#if UNITY_EDITOR
            flow.ServerSeedForTests = 202612;
#endif
            Assert.IsTrue(flow.HostRoom("HostPlayer", port, fillWithAi: true), "UDP Host 启动失败");
            Assert.AreEqual(AppScreenState.Lobby, flow.CurrentScreen);

            // 等待真实 UDP 握手并自动补齐 3 个 AI
            long startWait = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            while (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startWait < 5000L)
            {
                flow.Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if (flow.Client != null && flow.Client.State.IsJoined && flow.Client.State.LobbyPlayers.Count == 4)
                {
                    break;
                }

                yield return null;
            }

            Assert.IsNotNull(flow.Client);
            Assert.IsTrue(flow.Client!.State.IsJoined, "本机客户端未通过 Tugboat UDP 完成握手");
            Assert.AreEqual(0, flow.Client.State.MySeat, "单人开房房主应稳坐 Seat 0");
            Assert.AreEqual(4, flow.Client.State.LobbyPlayers.Count, "3 个 AI 应自动补满至 4 人");

            // 房主开始对局
            flow.Client.StartMatch(0);
            long matchWait = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            while (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - matchWait < 5000L)
            {
                flow.Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if (flow.CurrentScreen == AppScreenState.Table &&
                    flow.Client.State.Phase == MatchPhase.AwaitingPlay &&
                    flow.Client.State.MyHandIds.Count == 5)
                {
                    break;
                }

                yield return null;
            }

            Assert.AreEqual(AppScreenState.Table, flow.CurrentScreen, "开局后应切换至牌桌界面");
            Assert.AreEqual(5, flow.Client.State.MyHandIds.Count, "开局应收到 5 张私有手牌");
            Assert.AreEqual(1, flow.Client.State.TurnSeq, "第 1 回合不应被误判超时跳过");
            long nowCheck = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Assert.Greater(flow.Client.State.DeadlineMs, nowCheck + 15000L, "第 1 回合截止时间应为真实未来时间，不得瞬间超时");

            // 推进完整一局（人类轮次通过真 UDP 出牌/质疑，AI 由 TurnTimer 自动推进）
            long simClock = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long loopStartRealMs = simClock;
            int lastActedTurn = -1;
            int safetyFrames = 0;
            while (flow.CurrentScreen != AppScreenState.Result &&
                   safetyFrames < 10000 &&
                   DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - loopStartRealMs < 10000L)
            {
                ClientStateMirror state = flow.Client.State;
                bool isHumanTurn = state.Phase == MatchPhase.AwaitingPlay && state.ActiveSeat == state.MySeat;
                if (isHumanTurn && state.TurnSeq != lastActedTurn)
                {
                    lastActedTurn = state.TurnSeq;
                    if (state.CanChallenge && state.TurnSeq % 2 == 0)
                    {
                        flow.Client.SubmitChallenge();
                    }
                    else if (state.MyHandIds.Count > 0)
                    {
                        flow.Client.SubmitPlayCards(new[] { state.MyHandIds[0] });
                    }
                    else
                    {
                        flow.Client.SubmitPass();
                    }
                }

                // 仅在轮到 AI 时快速拨动服务端逻辑时钟，避免把正在通过真 UDP 传输中的人类指令误判超时
                simClock += isHumanTurn ? 10L : 300L;
                flow.Tick(simClock);

                safetyFrames++;
                yield return null;
            }

            ClientStateMirror finalState = flow.Client.State;
            string diag = string.Format(
                "screen={0} phase={1} turn={2} active={3} my={4} alive=[{5},{6},{7},{8}] err={9}",
                flow.CurrentScreen, finalState.Phase, finalState.TurnSeq, finalState.ActiveSeat, finalState.MySeat,
                finalState.AliveFlags[0], finalState.AliveFlags[1], finalState.AliveFlags[2], finalState.AliveFlags[3],
                finalState.LastError.HasValue ? finalState.LastError.Value.Message : "none");
            Assert.AreEqual(AppScreenState.Result, flow.CurrentScreen, "整局应能通过真实 Tugboat UDP 完整打完进入结算页: " + diag);
            Assert.GreaterOrEqual(flow.Client.State.WinnerSeat, 0);
            Assert.Less(flow.Client.State.WinnerSeat, 4);
        }

        [UnityTest]
        public IEnumerator FishNetUdp_HostAndRemoteClient_JoinAndDealPrivate()
        {
            const ushort port = 17778;
            using FishNetSession hostSession = new FishNetSession();
            using MatchServer server = new MatchServer(hostSession, seed: 8888, presentationDelayScale: 0f);
            Assert.IsTrue(server.Start(port), "Host UDP 启动失败");

            using FishNetSession hostLocalSession = new FishNetSession();
            using MatchClient hostClient = new MatchClient(hostLocalSession);
            using FishNetSession remoteSession = new FishNetSession();
            using MatchClient remoteClient = new MatchClient(remoteSession);

            Assert.IsTrue(hostClient.Connect("127.0.0.1", port, "Alice", 2001UL));
            long hostWait = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            while (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - hostWait < 4000L)
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                server.Poll(now);
                hostClient.Poll(now);
                if (hostClient.State.IsJoined) break;
                yield return null;
            }

            Assert.IsTrue(hostClient.State.IsJoined, "Alice 应先连入成为房主");
            Assert.IsTrue(remoteClient.Connect("127.0.0.1", port, "Bob", 2002UL));

            long waitStart = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            while (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - waitStart < 5000L)
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                server.Poll(now);
                hostClient.Poll(now);
                remoteClient.Poll(now);
                if (hostClient.State.IsJoined && remoteClient.State.IsJoined && hostClient.State.LobbyPlayers.Count == 2)
                {
                    break;
                }

                yield return null;
            }

            Assert.IsTrue(hostClient.State.IsJoined && remoteClient.State.IsJoined, "两个 UDP 客户端均应成功握手");
            Assert.AreEqual(2, hostClient.State.LobbyPlayers.Count);

            hostClient.StartMatch(0);
            long dealWait = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            while (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - dealWait < 5000L)
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                server.Poll(now);
                hostClient.Poll(now);
                remoteClient.Poll(now);
                if (hostClient.State.MyHandIds.Count == 5 && remoteClient.State.MyHandIds.Count == 5)
                {
                    break;
                }

                yield return null;
            }

            Assert.AreEqual(5, hostClient.State.MyHandIds.Count, "Alice 应收到 5 张私有手牌");
            Assert.AreEqual(5, remoteClient.State.MyHandIds.Count, "Bob 应收到 5 张私有手牌");
            for (int i = 0; i < 5; i++)
            {
                CollectionAssert.DoesNotContain(remoteClient.State.MyHandIds, hostClient.State.MyHandIds[i], "双方私有手牌绝不能重叠泄露");
            }
        }
    }
}
