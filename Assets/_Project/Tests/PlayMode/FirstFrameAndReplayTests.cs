#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BluffHouse.Core;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Session;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C4（P2-06 第 3 条 / P1-08）PlayMode 验收测试：4 条进桌路径首帧无假值、再来一局 5 连点幂等与场景互斥状态机。</summary>
    public sealed class FirstFrameAndReplayTests
    {
        private const string EvidenceDir = "docs/evidence/c4";

        [Test]
        public void Should_EncodeAndDecodeSnapshotWithLastPlaySeatAndDeadlineMs_When_Roundtripped()
        {
            SnapshotMsg raw = new SnapshotMsg(
                7, (byte)MatchPhase.AwaitingPlay, (byte)Rank.Queen, 2, 2, true,
                new byte[] { 3, 4, 5, 2 }, new byte[] { 1, 1, 1, 1 }, new[] { 0, 13, 26 },
                1, 1733320025000L);
            byte[] bytes = MessageCodec.Encode(raw);
            INetMessage decoded = MessageCodec.Decode(bytes, 0, bytes.Length);
            Assert.IsInstanceOf<SnapshotMsg>(decoded);
            SnapshotMsg snap = (SnapshotMsg)decoded;
            Assert.AreEqual(1, snap.LastPlaySeat);
            Assert.AreEqual(1733320025000L, snap.DeadlineMs);

            ClientStateMirror mirror = new ClientStateMirror();
            mirror.Apply(snap);
            Assert.AreEqual(1, mirror.LastPlaySeat);
            Assert.AreEqual(1733320025000L, mirror.DeadlineMs);
            Assert.AreEqual(7, mirror.TurnSeq);
        }

        [UnityTest]
        public IEnumerator Should_RenderRealFirstFrameHudAcrossAllFourPaths_And_KeepPlayAgainIdempotent()
        {
            Directory.CreateDirectory(EvidenceDir);
            Directory.CreateDirectory("Logs");

            yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            yield return null;
            yield return null;

            GameBootstrap boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
            GreyboxAppRoot appRoot = UnityEngine.Object.FindFirstObjectByType<GreyboxAppRoot>();
            TableHud hud = UnityEngine.Object.FindFirstObjectByType<TableHud>(FindObjectsInactive.Include);
            ResultScreen resultScreen = UnityEngine.Object.FindFirstObjectByType<ResultScreen>(FindObjectsInactive.Include);
            Assert.IsNotNull(boot);
            Assert.IsNotNull(appRoot);
            Assert.IsNotNull(hud);
            Assert.IsNotNull(resultScreen);

            // 路径 4：单人 AI 局首帧
            Assert.IsTrue(boot.Flow.HostRoom("房主小张", 19861, fillWithAi: true));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.LobbyPlayers.Count >= 4, 5f);
            boot.Flow.Server!.PresentationDelayScale = 0f;
            boot.Flow.Client!.SetReady(true);
            boot.Flow.Client.StartMatch();
            yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
            TutorialService.Instance.Skip();
            hud.Refresh();
            AssertValidFirstFrameHud(hud, boot.Flow.Client.State, "SoloAI");
            CaptureTable(Path.Combine(EvidenceDir, "a4_solo_ai.png"));

            // 路径 3 + 验收 b：进入结算页并连续快速点击「再来一局」5 次
            int loadsBeforeReplay = appRoot.TableSceneLoadCount;
            boot.Flow.Server.Dispose();
            // 重新用加速房主对局并走完结算（通过模拟 MatchEndedMsg + 新局测试幂等；为了真实触发 Server.StartMatch，直接让当前局在服务端收尾）
            boot.Flow.LeaveToMenu();
            yield return WaitUntil(() => !SceneManager.GetSceneByName("Table").isLoaded, 5f);

            // 开启用于「再来一局 5 连点」的真实房主对局（先正常进桌，再以低超时/模拟结算切 ResultScreen）
            Assert.IsTrue(boot.Flow.HostRoom("房主小张", 19862, fillWithAi: true));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.LobbyPlayers.Count >= 4, 5f);
            boot.Flow.Server!.PresentationDelayScale = 0f;
            boot.Flow.Client!.SetReady(true);
            boot.Flow.Client.StartMatch();
            yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
            yield return null;

            // 等本局在 0 延迟模式下自然结束进入 ResultScreen（快速 AI 推进：对 0 号位也自动超时 1s）
            boot.Flow.Server.TurnSecondsOverride = 1;
            int loadCountBeforePlayAgain = appRoot.TableSceneLoadCount;
            // 直接触发结算状态以便测试房主点击再来一局（先让服务端结束当前对局：模拟对局走完或等 AI 结束）
            float waitEnd = Time.realtimeSinceStartup;
            while (boot.Flow.CurrentScreen != AppScreenState.Result && Time.realtimeSinceStartup - waitEnd < 18f)
            {
                if (boot.Flow.Client.State.Phase == MatchPhase.AwaitingPlay && boot.Flow.Client.State.ActiveSeat == boot.Flow.Client.State.MySeat)
                {
                    if (boot.Flow.Client.State.CanChallenge) boot.Flow.Client.SubmitChallenge();
                    else if (boot.Flow.Client.State.MyHandIds.Count > 0) boot.Flow.Client.SubmitPlayCards(new[] { boot.Flow.Client.State.MyHandIds[0] });
                    else boot.Flow.Client.SubmitPass();
                }

                yield return null;
            }

            Assert.AreEqual(AppScreenState.Result, boot.Flow.CurrentScreen, "应真实打完一局并进入结算页");
            boot.Flow.Server.TurnSecondsOverride = 0;
            resultScreen.Refresh();
            int prevMatchId = boot.Flow.Client.State.MatchId;
            for (int i = 0; i < 5; i++)
            {
                resultScreen.OnClickPlayAgain();
            }

            Assert.AreEqual(1, resultScreen.PlayAgainStartRequestCount, "连点 5 次再来一局必须幂等，只发 1 次 StartMatch");
            yield return WaitUntil(() => boot.Flow.CurrentScreen == AppScreenState.Table && boot.Flow.Client.State.MatchId > prevMatchId, 6f);
            yield return null;
            Assert.AreEqual(loadCountBeforePlayAgain, appRoot.TableSceneLoadCount, "再来一局必须留在 Table.unity 内无缝重开，场景不重复加载");
            hud.Refresh();
            AssertValidFirstFrameHud(hud, boot.Flow.Client.State, "PlayAgain");
            CaptureTable(Path.Combine(EvidenceDir, "a3_play_again.png"));

            // 验收 c：快速离桌并核对互斥状态机日志无 load/unload 重叠
            boot.Flow.LeaveToMenu();
            yield return WaitUntil(() => !SceneManager.GetSceneByName("Table").isLoaded, 5f);
            VerifySceneMutexLog(appRoot.SceneTransitionLog);

            // 路径 1 & 2：多人新开局首帧 + 真实断线重连首帧
            const ushort multiPort = 19863;
            Assert.IsTrue(boot.Flow.HostRoom("房主小张", multiPort, fillWithAi: false));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.IsJoined, 5f);
            boot.Flow.Server!.PresentationDelayScale = 0f;

            FishNetSession guestSession = new FishNetSession();
            MatchClient guestClient = new MatchClient(guestSession);
            FishNetSession reconSession = new FishNetSession();
            MatchClient reconClient = new MatchClient(reconSession);
            try
            {
                Assert.IsTrue(guestClient.Connect("127.0.0.1", multiPort, "访客老李", 0UL));
                yield return PollClientUntil(guestClient, () => guestClient.State.IsJoined, 5f);
                boot.Flow.Server.AddBotToLobby("女郎·艾拉");
                boot.Flow.Server.AddBotToLobby("老头·巴克");
                guestClient.SetReady(true);
                boot.Flow.Client!.SetReady(true);
                yield return PollClientUntil(guestClient, () => boot.Flow.Client.State.LobbyPlayers.Count >= 4, 4f);

                boot.Flow.Client.StartMatch();
                yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
                yield return PollClientUntil(guestClient, () => guestClient.State.TurnSeq >= 1 && guestClient.State.DeadlineMs > 0L, 4f);

                hud.Refresh();
                AssertValidFirstFrameHud(hud, boot.Flow.Client.State, "NewMatch");
                CaptureTable(Path.Combine(EvidenceDir, "a1_new_match.png"));

                // 让至少 1 手出牌发生，然后让访客老李断线并用 ReconnectToken 重连
                string savedToken = guestClient.State.ReconnectToken;
                Assert.IsFalse(string.IsNullOrEmpty(savedToken), "访客重连令牌不应为空");
                MatchClient hostClient = boot.Flow.Client;
                yield return PollClientUntil(guestClient, () =>
                {
                    ClientStateMirror hostState = hostClient.State;
                    if (hostState.LastPlayCount > 0) return true;

                    MatchClient actor = hostState.ActiveSeat == guestClient.State.MySeat ? guestClient : hostClient;
                    ClientStateMirror state = actor.State;
                    if (state.Phase == MatchPhase.AwaitingPlay && state.TurnSeq == hostState.TurnSeq &&
                        state.ActiveSeat == state.MySeat && state.MyHandIds.Count > 0)
                    {
                        actor.SubmitPlayCards(new[] { state.MyHandIds[0] });
                    }

                    return false;
                }, 6f);

                guestClient.Dispose();
                guestSession.Dispose();
                yield return null;

                // 用全新客户端（初始 ClientStateMirror 全空）重连，验证首帧即有真实 TurnSeq / LastPlaySeat / DeadlineMs / 昵称
                reconClient.State.Apply(new HelloAckMsg(true, 1, savedToken, "seed_token"));
                Assert.IsTrue(reconClient.Reconnect("127.0.0.1", multiPort));
                yield return PollClientUntil(reconClient, () => reconClient.State.TurnSeq >= 1 && reconClient.State.DeadlineMs > 0L && reconClient.State.LobbyPlayers.Count >= 4, 6f);

                Assert.GreaterOrEqual(reconClient.State.TurnSeq, 1, "重连首帧 TurnSeq 必须 >= 1");
                Assert.Greater(reconClient.State.DeadlineMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "重连首帧 DeadlineMs 必须大于当前时间");
                Assert.GreaterOrEqual(reconClient.State.LastPlaySeat, 0, "重连首帧 SnapshotMsg 必须补齐真实 LastPlaySeat");
                Assert.IsTrue(reconClient.State.TryGetSeatIdentity(0, out SeatIdentity reconS0) && reconS0.Name == "房主小张", "重连首帧必须同步全部座位昵称");
                Debug.Log("[C4-RECONNECT] Verified first-frame reconnect: TurnSeq=" + reconClient.State.TurnSeq
                    + " ActiveSeat=" + reconClient.State.ActiveSeat + " LastPlaySeat=" + reconClient.State.LastPlaySeat
                    + " Seat0=" + reconS0.Name);

                hud.Refresh();
                AssertValidFirstFrameHud(hud, boot.Flow.Client.State, "Reconnect");
                CaptureTable(Path.Combine(EvidenceDir, "a2_reconnect.png"));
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
            File.WriteAllLines("Logs/c4_scene_mutex.log", appRoot.SceneTransitionLog);
            Assert.GreaterOrEqual(loadsBeforeReplay, 1);
        }

        private static void AssertValidFirstFrameHud(TableHud hud, ClientStateMirror state, string tag)
        {
            Assert.GreaterOrEqual(state.TurnSeq, 1, tag + ": 首帧 TurnSeq 必须 >= 1");
            Assert.GreaterOrEqual(state.ActiveSeat, 0, tag + ": 首帧 ActiveSeat 必须 >= 0");
            Assert.Greater(state.DeadlineMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), tag + ": 首帧 DeadlineMs 必须大于当前时间");
            string text = hud.CurrentTurnTimerText;
            Assert.IsFalse(string.IsNullOrEmpty(text), tag + ": 首帧顶部回合栏不应为空");
            Assert.IsFalse(text.Contains("第 0 回合") || text.Contains("Turn 0"), tag + ": 禁止出现第 0 回合，实际=" + text);
            Assert.IsFalse(text.Contains("未知玩家") || text.Contains("Unknown"), tag + ": 禁止出现未知玩家，实际=" + text);
            Assert.IsFalse(text.EndsWith("| 0s", StringComparison.Ordinal), tag + ": 禁止出现 0s，实际=" + text);
            Debug.Log("[C4-FIRSTFRAME] " + tag + " => " + text);
        }

        private static void VerifySceneMutexLog(IReadOnlyList<string> logs)
        {
            Assert.GreaterOrEqual(logs.Count, 4, "应记录完整的加载/卸载状态机转移");
            bool inLoading = false;
            bool inUnloading = false;
            for (int i = 0; i < logs.Count; i++)
            {
                string line = logs[i];
                if (line.Contains("Unloaded->Loading"))
                {
                    Assert.IsFalse(inUnloading, "禁止卸载未完成时启动加载: " + line);
                    inLoading = true;
                }
                else if (line.Contains("Loading->Loaded"))
                {
                    inLoading = false;
                }
                else if (line.Contains("Loaded->Unloading"))
                {
                    Assert.IsFalse(inLoading, "禁止加载未完成时启动卸载: " + line);
                    inUnloading = true;
                }
                else if (line.Contains("Unloading->Unloaded"))
                {
                    inUnloading = false;
                }
            }
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, float timeoutSec)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - t0 < timeoutSec) yield return null;
            Assert.IsTrue(predicate(), "等待超时 (" + timeoutSec + "s)");
        }

        private static IEnumerator PollClientUntil(MatchClient client, Func<bool> predicate, float timeoutSec)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - t0 < timeoutSec)
            {
                client.Poll(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                yield return null;
            }

            Assert.IsTrue(predicate(), "客户端等待超时 (" + timeoutSec + "s)");
        }

        private static void CaptureTable(string path)
        {
            Camera? cam = TableController.Active?.CameraRig?.MainCamera ?? Camera.main;
            Canvas? canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            Assert.IsNotNull(cam);
            Assert.IsNotNull(canvas);
            AudioLifecycleTests.RenderCanvasToPng(cam!, canvas!, path, 1280, 720);
        }
    }
}
