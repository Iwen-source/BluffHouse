#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BluffHouse.Core;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using BluffHouse.Net.Session;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C4（P2-06 第 1/2 条 & C3 五项回归收口）PlayMode 验收测试：语言退订、滑条 3s 零写盘、AI 轻提示可出牌、中文 Bot 名与多人中途对局。</summary>
    public sealed class HudPolishAndMultiMidgameTests
    {
        private const string EvidenceDir = "docs/evidence/c4";

        [UnityTest]
        public IEnumerator Should_KeepListenersBounded_And_SaveOnlyOnSliderRelease()
        {
            Directory.CreateDirectory("Logs");
            List<string> logs = new List<string>();

            yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            yield return null;
            yield return null;

            // 验收 d：切换 20 次语言前后，OnLanguageChanged 订阅数恒定不增长
            int countBefore = Localizer.LanguageChangedListenerCount;
            for (int i = 0; i < 20; i++)
            {
                Localizer.SetLanguage(i % 2 == 0 ? Localizer.LangEn : Localizer.LangZhHans);
            }

            int countAfter = Localizer.LanguageChangedListenerCount;
            string langLine = "[C4-D] OnLanguageChanged listeners before20=" + countBefore + " after20=" + countAfter;
            Debug.Log(langLine);
            logs.Add(langLine);
            Assert.AreEqual(countBefore, countAfter, "切换 20 次语言后订阅数绝不可增长");
            Assert.Greater(countBefore, 0);

            // 验收 e：SettingsPanel 滑条连续拖动 3 秒期间零磁盘写入，松手后恰好写盘 1 次
            SettingsPanel settings = UnityEngine.Object.FindFirstObjectByType<SettingsPanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(settings);
            settings.Show();
            yield return null;

            Slider? masterSlider = FindSliderByName(settings.transform, "MasterSlider");
            Assert.IsNotNull(masterSlider);
            AudioSettingsStore.ResetSaveCallCountForTest();

            Stopwatch sw = Stopwatch.StartNew();
            int steps = 0;
            while (sw.ElapsedMilliseconds < 3050L)
            {
                masterSlider!.value = 0.2f + ((steps % 60) * 0.01f);
                steps++;
                yield return null;
            }

            sw.Stop();
            int savesDuringDrag = AudioSettingsStore.SaveCallCount;
            Assert.AreEqual(0, savesDuringDrag, "滑条拖动 3 秒期间必须零磁盘写入");

            settings.FlushPendingSettingsToDisk();
            int savesAfterRelease = AudioSettingsStore.SaveCallCount;
            Assert.AreEqual(1, savesAfterRelease, "松手后必须恰好写盘 1 次");

            settings.Hide();
            int savesAfterHide = AudioSettingsStore.SaveCallCount;
            Assert.AreEqual(1, savesAfterHide, "松手已写盘后关闭面板不应重复写盘");

            string sliderLine = "[C4-E] Slider drag durationMs=" + sw.ElapsedMilliseconds
                + " valueUpdates=" + steps
                + " savesDuringDrag=" + savesDuringDrag
                + " savesAfterRelease=" + savesAfterRelease
                + " savesAfterHide=" + savesAfterHide;
            Debug.Log(sliderLine);
            logs.Add(sliderLine);
            File.WriteAllLines("Logs/c4_lifecycle_and_slider.log", logs);
        }

        [UnityTest]
        public IEnumerator Should_ShowLightAiNotice_ChineseBots_SingleStrip_And_MultiMidgame()
        {
            Directory.CreateDirectory(EvidenceDir);

            yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            yield return null;
            yield return null;

            GameBootstrap boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
            TableHud hud = UnityEngine.Object.FindFirstObjectByType<TableHud>(FindObjectsInactive.Include);
            Assert.IsNotNull(boot);
            Assert.IsNotNull(hud);

            // 1. 单人 AI 局：验证中文 Bot 昵称（无 Bot_）、AI 轻提示不压中线且点击后可正常出牌、中央带 ≤ 1 条
            Assert.IsTrue(boot.Flow.HostRoom("房主小张", 19864, fillWithAi: true));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.LobbyPlayers.Count >= 4, 5f);
            boot.Flow.Server!.PresentationDelayScale = 0f;
            boot.Flow.Client!.SetReady(true);
            boot.Flow.Client.StartMatch();
            yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
            TutorialService.Instance.Skip();
            yield return null;

            // 校验机器人为中文昵称且 IsBot == true，禁止 Bot_ 前缀
            for (int s = 1; s <= 3; s++)
            {
                Assert.IsTrue(boot.Flow.Client.State.TryGetSeatIdentity(s, out SeatIdentity id));
                Assert.IsTrue(id.IsBot, "席位 " + s + " 必须保留 IsBot=true 标记");
                Assert.IsFalse(id.Name.StartsWith("Bot_", StringComparison.OrdinalIgnoreCase), "禁止渲染 Bot_ 程序名，实际=" + id.Name);
            }

            // 等轮到本机玩家回合且发牌动画结束
            yield return WaitUntil(() =>
                boot.Flow.Client.State.Phase == MatchPhase.AwaitingPlay
                && boot.Flow.Client.State.ActiveSeat == boot.Flow.Client.State.MySeat
                && boot.Flow.Client.State.MyHandIds.Count > 0
                && !(TableController.Active?.EventPlayer?.IsPlaying ?? false), 10f);
            hud.Refresh();
            Assert.LessOrEqual(hud.VisibleCenterStripCount, 1, "TopBar 下方中央带同时最多只能有 1 条横条");

            // 点击 AI 席位触发右上贴边中性色轻提示并截图 f & g
            Button? seat1Btn = FindButtonByName(hud.transform, "SeatPlate_1");
            Assert.IsNotNull(seat1Btn);
            seat1Btn!.onClick.Invoke();
            yield return null;
            Assert.IsTrue(hud.IsAiSeatNoticeVisible, "点击 AI 席位应显示贴边轻提示");
            Assert.IsFalse(hud.IsErrorToastVisible, "AI 席位提示绝不可占用中央红色 ErrorToast");
            Assert.LessOrEqual(hud.VisibleCenterStripCount, 1, "点击 AI 席位后中央带仍最多 1 条横条");
            CaptureTable(Path.Combine(EvidenceDir, "f_ai_seat_light_notice.png"));
            CaptureTable(Path.Combine(EvidenceDir, "g_bot_chinese_names.png"));

            // 点击 AI 提示后立即正常选牌并出牌（验证完全不阻挡操作）
            int handBefore = boot.Flow.Client.State.MyHandIds.Count;
            int cardId = boot.Flow.Client.State.MyHandIds[0];
            TableController.Active!.HandView!.ToggleCardSelection(cardId);
            hud.Refresh();
            Button? playBtn = FindButtonByName(hud.transform, "PlayBtn");
            Assert.IsNotNull(playBtn);
            Assert.IsTrue(playBtn!.interactable, "点击 AI 席位轻提示后出牌按钮必须保持可交互");
            playBtn.onClick.Invoke();
            yield return WaitUntil(() => boot.Flow.Client.State.MyHandIds.Count < handBefore, 5f);

            boot.Flow.LeaveToMenu();
            yield return WaitUntil(() => !SceneManager.GetSceneByName("Table").isLoaded, 5f);

            // 2. 验收 h：真实多人 UDP loopback 对局中途截图（双实例，至少已出牌 1 手）
            const ushort multiPort = 19865;
            Assert.IsTrue(boot.Flow.HostRoom("房主小张", multiPort, fillWithAi: false));
            yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.IsJoined, 5f);
            boot.Flow.Server!.PresentationDelayScale = 0f;

            FishNetSession guestSession = new FishNetSession();
            MatchClient guestClient = new MatchClient(guestSession);
            try
            {
                Assert.IsTrue(guestClient.Connect("127.0.0.1", multiPort, "访客老李", 0UL));
                yield return PollUntil(guestClient, () => guestClient.State.IsJoined, 5f);
                boot.Flow.Server.AddBotToLobby(Localizer.Get("bot.name.1"));
                boot.Flow.Server.AddBotToLobby(Localizer.Get("bot.name.2"));
                guestClient.SetReady(true);
                boot.Flow.Client!.SetReady(true);
                yield return PollUntil(guestClient, () => boot.Flow.Client.State.LobbyPlayers.Count >= 4, 4f);

                boot.Flow.Client.StartMatch();
                yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
                yield return PollUntil(guestClient, () =>
                {
                    ClientStateMirror hostSt = boot.Flow.Client.State;
                    if (hostSt.Phase == MatchPhase.AwaitingPlay && hostSt.ActiveSeat == 0 && hostSt.MyHandIds.Count > 0)
                    {
                        boot.Flow.Client.SubmitPlayCards(new[] { hostSt.MyHandIds[0] });
                    }
                    else if (guestClient.State.Phase == MatchPhase.AwaitingPlay && guestClient.State.ActiveSeat == 1 && guestClient.State.MyHandIds.Count > 0)
                    {
                        guestClient.SubmitPlayCards(new[] { guestClient.State.MyHandIds[0] });
                    }

                    return hostSt.LastPlayCount > 0 && hostSt.TurnSeq >= 2;
                }, 8f);

                hud.Refresh();
                Assert.LessOrEqual(hud.VisibleCenterStripCount, 1);
                CaptureTable(Path.Combine(EvidenceDir, "h_multi_udp_midgame.png"));
            }
            finally
            {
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

        private static Slider? FindSliderByName(Transform root, string name)
        {
            Slider[] all = root.GetComponentsInChildren<Slider>(true);
            for (int i = 0; i < all.Length; i++) if (all[i].name == name) return all[i];
            return null;
        }

        private static Button? FindButtonByName(Transform root, string name)
        {
            Button[] all = root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++) if (all[i].name == name) return all[i];
            return null;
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
