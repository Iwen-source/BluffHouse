#nullable enable

using System;
using System.Collections;
using System.IO;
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
using UnityEngine.UI;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C3（P1-09）PlayMode 验收测试：真实 AccountId/IsBot 协议同步、多人座位「昵称（角色名）」、AI 席位禁举报、reports.jsonl 与直连跨局隔离。</summary>
    public sealed class ModerationIdentityTests
    {
        private const string EvidenceDir = "docs/evidence/c3";

        [Test]
        public void Should_SyncRealAccountIdAndBotFlag_When_LobbySnapshotDecoded()
        {
            LobbyPlayerInfo[] players =
            {
                new LobbyPlayerInfo(0, "HostAlice", true, true, 76561198011112222UL, false),
                new LobbyPlayerInfo(1, "GuestBob", true, true, 76561198099998888UL, false),
                new LobbyPlayerInfo(2, "Bot_Lady", true, false, 0UL, true),
                new LobbyPlayerInfo(3, "DirectCarol", true, true, 0UL, false)
            };

            byte[] frame = MessageCodec.Encode(new LobbyStateMsg(players, 0, "ROOM88"));
            INetMessage decoded = MessageCodec.Decode(frame, 0, frame.Length);
            Assert.IsInstanceOf<LobbyStateMsg>(decoded);

            ClientStateMirror mirror = new ClientStateMirror();
            mirror.Apply(decoded);

            Assert.IsTrue(mirror.TryGetSeatIdentity(0, out SeatIdentity s0));
            Assert.AreEqual("HostAlice", s0.Name);
            Assert.AreEqual(76561198011112222UL, s0.AccountId);
            Assert.IsFalse(s0.IsBot);

            Assert.IsTrue(mirror.TryGetSeatIdentity(2, out SeatIdentity s2));
            Assert.AreEqual(0UL, s2.AccountId);
            Assert.IsTrue(s2.IsBot);
        }

        [UnityTest]
        public IEnumerator Should_ShowNicknameWithCharacterAndGuardAiModeration_When_InTable()
        {
            Directory.CreateDirectory(EvidenceDir);
            Directory.CreateDirectory("Logs");

            yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            yield return null;
            yield return null;

            GameBootstrap boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
            Assert.IsNotNull(boot);

            // 1. 单人 AI 局：验证点击 AI 座位不弹 ModerationPanel，并显示「AI 托管席位」
            Assert.IsTrue(boot.Flow.HostRoom("HostSolo", 19843, fillWithAi: true));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.LobbyPlayers.Count >= 4, 5f);
            boot.Flow.Client!.SetReady(true);
            boot.Flow.Client.StartMatch();
            yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
            TutorialService.Instance.Skip();
            yield return null;

            TableHud hud = UnityEngine.Object.FindFirstObjectByType<TableHud>(FindObjectsInactive.Include);
            ModerationPanel modPanel = UnityEngine.Object.FindFirstObjectByType<ModerationPanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(hud);
            Assert.IsNotNull(modPanel);

            Button? seat1Btn = FindButtonByName(hud.transform, "SeatPlate_1");
            Assert.IsNotNull(seat1Btn, "缺少 SeatPlate_1");
            seat1Btn!.onClick.Invoke();
            yield return null;

            Assert.IsFalse(modPanel.gameObject.activeInHierarchy, "点击 AI 托管席位绝不可弹出语音/举报弹窗");
            Assert.IsTrue(hud.IsAiSeatNoticeVisible, "点击 AI 托管席位应显示右上贴边轻量提示");
            Assert.IsTrue(hud.CurrentAiSeatNoticeText.Contains("AI"), "提示内容应包含 AI 托管席位说明，实际=" + hud.CurrentAiSeatNoticeText);
            CaptureTableScreenshot(Path.Combine(EvidenceDir, "f_solo_ai_seat_notice.png"));

            // 2. 离开单人局，开启本地 Loopback 多人局（HostAlice + GuestBob + 2 Bots）
            boot.Flow.LeaveToMenu();
            yield return WaitUntilTableUnloaded();

            const ushort multiPort = 19844;
            Assert.IsTrue(boot.Flow.HostRoom("HostAlice", multiPort, fillWithAi: false));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.IsJoined, 5f);

            FishNetSession guestSession = new FishNetSession();
            MatchClient guestClient = new MatchClient(guestSession);
            try
            {
                Assert.IsTrue(guestClient.Connect("127.0.0.1", multiPort, "GuestBob", 0UL));
                float t0 = Time.realtimeSinceStartup;
                while (!guestClient.State.IsJoined && Time.realtimeSinceStartup - t0 < 5f)
                {
                    guestClient.Poll(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    yield return null;
                }

                Assert.IsTrue(guestClient.State.IsJoined, "GuestBob 应成功加入本地多人大厅");
                boot.Flow.Server!.AddBotToLobby("Bot_Lady");
                boot.Flow.Server.AddBotToLobby("Bot_Elder");
                guestClient.SetReady(true);
                boot.Flow.Client!.SetReady(true);

                float t1 = Time.realtimeSinceStartup;
                while (boot.Flow.Client.State.LobbyPlayers.Count < 4 && Time.realtimeSinceStartup - t1 < 3f)
                {
                    guestClient.Poll(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    yield return null;
                }

                boot.Flow.Client.StartMatch();
                yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
                for (int i = 0; i < 6; i++)
                {
                    guestClient.Poll(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    yield return null;
                }

                // 验收 e：座位卡片必须显示「玩家昵称（角色名）」
                string seat0Disp = TableHud.ResolveSeatDisplayName(boot.Flow.Client.State, 0);
                string seat1Disp = TableHud.ResolveSeatDisplayName(boot.Flow.Client.State, 1);
                Assert.IsTrue(seat0Disp.Contains("HostAlice") && seat0Disp.Contains("（"), "Seat 0 应显示 昵称（角色名），实际=" + seat0Disp);
                Assert.IsTrue(seat1Disp.Contains("GuestBob") && seat1Disp.Contains("（"), "Seat 1 应显示 昵称（角色名），实际=" + seat1Disp);
                CaptureTableScreenshot(Path.Combine(EvidenceDir, "e_multi_seat_cards.png"));

                // 验收 g：生成 steam + direct 两行真实 reports.jsonl 落盘样本
                string sampleDir = Path.Combine(Path.GetTempPath(), "BluffHouse_C3_Sample_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(sampleDir);
                try
                {
                    ModerationService sampleMod = new ModerationService(sampleDir);
                    sampleMod.SubmitSeatReport(76561198011112222UL, 76561198099998888UL, null, "SteamPlayerBob", AccountIdSource.Steam, "verbal_abuse", boot.Flow.Client.State.MatchSeed);
                    sampleMod.SubmitSeatReport(0UL, 0UL, boot.Flow.Client.State.BuildDirectSessionId(1), "GuestBob", AccountIdSource.Direct, "griefing", boot.Flow.Client.State.MatchSeed);
                    File.Copy(sampleMod.ReportsFilePath, "Logs/c3_reports_sample.jsonl", true);
                }
                finally
                {
                    if (Directory.Exists(sampleDir)) Directory.Delete(sampleDir, true);
                }

                // 验收 h：直连模式屏蔽座位 1，切到下一局后确认不误屏蔽新坐座位 1 的人
                string match1Key = boot.Flow.Client.State.BuildDirectSessionId(1);
                ModerationService.Instance.SetSeatBlocked(0UL, match1Key, AccountIdSource.Direct, true);
                Assert.IsTrue(ModerationService.Instance.IsSeatBlocked(0UL, match1Key));
                boot.Flow.Client.State.Apply(new MatchStartMsg(boot.Flow.Client.State.MatchId + 1, 202699, 4));
                ModerationService.Instance.BeginNewMatchSession();
                string match2Key = boot.Flow.Client.State.BuildDirectSessionId(1);
                Assert.IsFalse(ModerationService.Instance.IsSeatBlocked(0UL, match2Key), "直连模式跨局不得误屏蔽新玩家");
                Debug.Log("[C3-H] Direct block isolation verified: match1Key=" + match1Key + " -> match2Key=" + match2Key + ", nextMatchBlocked=False");
            }
            finally
            {
                guestClient.Dispose();
                guestSession.Dispose();
                boot.Flow.LeaveToMenu();
            }

            yield return WaitUntilTableUnloaded();
        }

        private static IEnumerator WaitUntilTableUnloaded()
        {
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetSceneByName("Table").isLoaded && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, float timeoutSec)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - t0 < timeoutSec) yield return null;
            Assert.IsTrue(predicate(), "等待条件超时 (" + timeoutSec + "s)");
        }

        private static Button? FindButtonByName(Transform root, string name)
        {
            Button[] all = root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++) if (all[i].name == name) return all[i];
            return null;
        }

        private static void CaptureTableScreenshot(string path)
        {
            Camera? cam = TableController.Active?.CameraRig?.MainCamera ?? Camera.main;
            Canvas? canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            Assert.IsNotNull(cam);
            Assert.IsNotNull(canvas);
            AudioLifecycleTests.RenderCanvasToPng(cam!, canvas!, path, 1280, 720);
        }
    }
}
