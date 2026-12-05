#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BluffHouse.Core;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C5（手牌计数不变量 + MatchStartMsg.HumanPlayerCount）PlayMode 验收测试。</summary>
    public sealed class HandInvariantAndReconnectTests
    {
        private const string EvidenceDir = "docs/evidence/c5";

        [Test]
        public void Should_EncodeAndDecodeMatchStartHumanPlayerCount_When_Roundtripped()
        {
            MatchStartMsg raw = new MatchStartMsg(7, 4, 1);
            byte[] bytes = MessageCodec.Encode(raw);
            INetMessage decoded = MessageCodec.Decode(bytes, 0, bytes.Length);
            Assert.IsInstanceOf<MatchStartMsg>(decoded);
            MatchStartMsg msg = (MatchStartMsg)decoded;
            Assert.AreEqual(4, msg.PlayerCount);
            Assert.AreEqual(1, msg.HumanPlayerCount);

            ClientStateMirror mirror = new ClientStateMirror();
            mirror.Apply(msg);
            Assert.AreEqual(1, mirror.HumanPlayerCount);
        }

        [Test]
        public void Should_PreserveFourHumanMatchCount_When_GuestReconnectsIntoFreshClient()
        {
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609, presentationDelayScale: 0f);
            using MatchClient host = new MatchClient(new LoopbackSession(hub));
            using MatchClient guest = new MatchClient(new LoopbackSession(hub));
            using MatchClient guestTwo = new MatchClient(new LoopbackSession(hub));
            using MatchClient guestThree = new MatchClient(new LoopbackSession(hub));
            using MatchClient fresh = new MatchClient(new LoopbackSession(hub));
            MatchClient[] original = { host, guest, guestTwo, guestThree };
            long now = 100000L;
            Assert.IsTrue(server.Start());
            for (int i = 0; i < original.Length; i++)
                Assert.IsTrue(original[i].Connect("127.0.0.1", 7777, "Human" + i));
            server.Poll(now);
            host.StartMatch();
            server.Poll(++now);
            host.Poll(now);
            foreach (MatchClient client in original)
            {
                Assert.IsTrue(client.State.IsJoined);
                Assert.AreEqual(4, client.State.HumanPlayerCount);
            }

            int disconnectedSeat = guest.State.MySeat;
            string token = guest.State.ReconnectToken;
            guest.Disconnect();
            Assert.IsFalse(server.Registry.GetSeat(disconnectedSeat)!.IsConnected);
            int disconnectedHostHumans = host.State.HumanPlayerCount;
            Assert.AreEqual(4, disconnectedHostHumans);
            Assert.AreEqual(4, host.State.LobbyPlayers.Count);

            MatchStartMsg? resumedStart = null;
            fresh.State.OnStateChanged += msg =>
            {
                if (msg is MatchStartMsg start) resumedStart = start;
            };
            Assert.IsTrue(fresh.Reconnect("127.0.0.1", 7777, token));
            server.Poll(++now);
            fresh.Poll(now);
            Assert.IsTrue(fresh.State.IsJoined);
            Assert.AreEqual(4, resumedStart?.HumanPlayerCount);
            Assert.AreEqual(4, fresh.State.HumanPlayerCount);
            Assert.AreEqual(4, fresh.State.LobbyPlayers.Count);

            string achievementPath = Path.Combine(Path.GetTempPath(), "BluffHouse_M4a_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                AchievementService achievements = new AchievementService(achievementPath);
                achievements.BeginMatch();
                achievements.RecordMatchEnded(false, fresh.State.HumanPlayerCount, 2, 0);
                Assert.IsTrue(achievements.IsUnlocked(AchievementId.FullHouse));
                Debug.Log($"[M4a] startedHumans=4 disconnectedHostHumans={disconnectedHostHumans} " +
                          $"reconnectWireHumans={resumedStart?.HumanPlayerCount} reconnectedHumans={fresh.State.HumanPlayerCount} " +
                          $"lobbySeats={fresh.State.LobbyPlayers.Count} FULL_HOUSE={achievements.IsUnlocked(AchievementId.FullHouse)}");
            }
            finally
            {
                File.Delete(achievementPath);
            }
        }

        [UnityTest]
        public IEnumerator Should_KeepVisualCardsSeatCountAndSnapshotEqual_And_ZeroInvariants_AfterReconnect()
        {
            Directory.CreateDirectory(EvidenceDir);
            Directory.CreateDirectory("Logs");
            ClientStateMirror.ResetInvariantViolationCountForTest();
            List<string> logs = new List<string>();

            yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            yield return null;
            yield return null;

            GameBootstrap boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
            TableHud hud = UnityEngine.Object.FindFirstObjectByType<TableHud>(FindObjectsInactive.Include);
            Assert.IsNotNull(boot);
            Assert.IsNotNull(hud);

            const ushort port = 19881;
#if UNITY_EDITOR
            boot.Flow.ServerSeedForTests = 202612;
#endif
            Assert.IsTrue(boot.Flow.HostRoom("房主小张", port, fillWithAi: false));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.IsJoined, 5f);
            boot.Flow.Server!.PresentationDelayScale = 0f;

            FishNetSession guestSession = new FishNetSession();
            MatchClient guestClient = new MatchClient(guestSession);
            FishNetSession reconSession = new FishNetSession();
            MatchClient reconClient = new MatchClient(reconSession);
            try
            {
                Assert.IsTrue(guestClient.Connect("127.0.0.1", port, "访客老李", 0UL));
                yield return PollUntil(guestClient, () => guestClient.State.IsJoined, 5f);
                boot.Flow.Server.AddBotToLobby(Localizer.Get("bot.name.1"));
                boot.Flow.Server.AddBotToLobby(Localizer.Get("bot.name.2"));
                guestClient.SetReady(true);
                boot.Flow.Client!.SetReady(true);
                yield return PollUntil(guestClient, () => boot.Flow.Client.State.LobbyPlayers.Count >= 4, 4f);

                boot.Flow.Client.StartMatch();
                yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
                TutorialService.Instance.Skip();
                Assert.AreEqual(2, boot.Flow.Client.State.HumanPlayerCount, "2 真人 + 2 AI 局 HumanPlayerCount 必须为 2");

                // 让房主真实出 1 张牌（模拟 C4 出现 4 vs 3 矛盾的场景）
                string savedToken = guestClient.State.ReconnectToken;
                yield return PollUntil(guestClient, () =>
                {
                    ClientStateMirror st = boot.Flow.Client.State;
                    if (st.Phase == MatchPhase.AwaitingPlay && st.ActiveSeat == 0 && st.MyHandIds.Count > 0)
                    {
                        boot.Flow.Client.SubmitPlayCards(new[] { st.MyHandIds[0] });
                    }

                    return st.LastPlaySeat == 0 && st.LastPlayCount > 0;
                }, 8f);

                // 等待一帧让权威 SnapshotMsg 与 HandView 完全落地
                for (int i = 0; i < 4; i++)
                {
                    guestClient.Poll(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    yield return null;
                }

                // 访客断开并用 ReconnectToken 重连
                guestClient.Dispose();
                guestSession.Dispose();
                yield return null;

                reconClient.State.Apply(new HelloAckMsg(true, 1, savedToken, "seed_token"));
                Assert.IsTrue(reconClient.Reconnect("127.0.0.1", port));
                yield return PollUntil(reconClient, () => reconClient.State.TurnSeq >= 1 && reconClient.State.MyHandIds.Count > 0 && reconClient.State.LobbyPlayers.Count >= 4, 6f);

                // 断言主机三者一致：3D 视觉张数 == MyHandIds.Count == HandCounts[0]
                hud.Refresh();
                int hostVisual = TableController.Active!.HandView!.HandCards.Count;
                int hostMyCards = boot.Flow.Client.State.MyHandIds.Count;
                int hostSeatCount = boot.Flow.Client.State.HandCounts[0];
                int reconMyCards = reconClient.State.MyHandIds.Count;
                int reconSeatCount = reconClient.State.HandCounts[1];

                string line = $"[C5-A] Host(visual={hostVisual}, myCards={hostMyCards}, handCounts[0]={hostSeatCount}) | Reconnect(myCards={reconMyCards}, handCounts[1]={reconSeatCount}) | InvariantViolations={ClientStateMirror.InvariantViolationCount}";
                Debug.Log(line);
                logs.Add(line);
                File.WriteAllLines("Logs/c5_hand_invariant.log", logs);

                Assert.AreEqual(hostMyCards, hostVisual, "主机 3D 视觉张数必须等于 MyHandIds.Count");
                Assert.AreEqual(hostMyCards, hostSeatCount, "主机座位卡片计数必须等于 MyHandIds.Count");
                Assert.AreEqual(reconMyCards, reconSeatCount, "重连客户端 handCounts[mySeat] 必须等于 myCards.Length");
                Assert.AreEqual(0, ClientStateMirror.InvariantViolationCount, "修复后 [INVARIANT] 违例必须恒为 0");

                Camera? cam = TableController.Active.CameraRig?.MainCamera ?? Camera.main;
                Canvas? canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
                AudioLifecycleTests.RenderCanvasToPng(cam!, canvas!, Path.Combine(EvidenceDir, "a_reconnect_hand_sync.png"), 1280, 720);
            }
            finally
            {
                reconClient.Dispose();
                reconSession.Dispose();
                guestClient.Dispose();
                guestSession.Dispose();
                boot.Flow.LeaveToMenu();
            }

            yield return WaitUntil(() => !SceneManager.GetSceneByName("Table").isLoaded, 5f);
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, float timeoutSec)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - t0 < timeoutSec) yield return null;
            Assert.IsTrue(predicate(), "等待超时 (" + timeoutSec + "s)");
        }

        private static IEnumerator PollUntil(MatchClient client, Func<bool> predicate, float timeoutSec)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - t0 < timeoutSec)
            {
                client.Poll(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                yield return null;
            }

            Assert.IsTrue(predicate(), "客户端等待超时 (" + timeoutSec + "s)");
        }
    }
}
