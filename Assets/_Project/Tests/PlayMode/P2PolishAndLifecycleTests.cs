#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BluffHouse.Core;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Table;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C5（P2-02/03/04/05 与 C4 遗留收口）PlayMode 验收测试：统计条、质疑防抖、英文 4 图、居中布局、Ready 重置、5 面板销毁退订与单次写盘。</summary>
    public sealed class P2PolishAndLifecycleTests
    {
        private const string EvidenceDir = "docs/evidence/c5";

        [UnityTest]
        public IEnumerator Should_DecrementListenerCount_When_PanelDestroyed()
        {
            Directory.CreateDirectory("Logs");
            List<string> logs = new List<string>();
            int baseline = Localizer.LanguageChangedListenerCount;

            GameObject canvasGo = new GameObject("TempCanvas", typeof(Canvas));
            AppFlow tempFlow = new AppFlow();
            try
            {
                Action<Transform>[] factories =
                {
                    p => { var x = new GameObject("P1", typeof(RectTransform)).AddComponent<AchievementsPanel>(); x.transform.SetParent(p, false); x.Initialize(); },
                    p => { var x = new GameObject("P2", typeof(RectTransform)).AddComponent<SettingsPanel>(); x.transform.SetParent(p, false); x.Initialize(); },
                    p => { var x = new GameObject("P3", typeof(RectTransform)).AddComponent<PrivacyPanel>(); x.transform.SetParent(p, false); x.Initialize(); },
                    p => { var x = new GameObject("P4", typeof(RectTransform)).AddComponent<ModerationPanel>(); x.transform.SetParent(p, false); x.Initialize(); },
                    p => { var x = new GameObject("P5", typeof(RectTransform)).AddComponent<ResultScreen>(); x.transform.SetParent(p, false); x.Initialize(tempFlow); }
                };

                for (int i = 0; i < factories.Length; i++)
                {
                    int beforeCreate = Localizer.LanguageChangedListenerCount;
                    GameObject holder = new GameObject("Holder_" + i, typeof(RectTransform));
                    holder.transform.SetParent(canvasGo.transform, false);
                    factories[i](holder.transform);
                    int afterCreate = Localizer.LanguageChangedListenerCount;
                    Assert.AreEqual(beforeCreate + 1, afterCreate, "创建第 " + (i + 1) + " 个面板应新增 1 个监听");

                    UnityEngine.Object.Destroy(holder);
                    yield return null;
                    int afterDestroy = Localizer.LanguageChangedListenerCount;
                    Assert.AreEqual(beforeCreate, afterDestroy, "销毁第 " + (i + 1) + " 个面板后监听数必须减 1");
                    string line = $"[C5-J1] Panel {i + 1}: before={beforeCreate} -> created={afterCreate} -> destroyed={afterDestroy}";
                    Debug.Log(line);
                    logs.Add(line);
                }

                Assert.AreEqual(baseline, Localizer.LanguageChangedListenerCount);
                File.WriteAllLines("Logs/c5_panel_destroy_listeners.log", logs);
            }
            finally
            {
                tempFlow.Dispose();
                UnityEngine.Object.Destroy(canvasGo);
            }
        }

        [UnityTest]
        public IEnumerator Should_VerifyStats_ChallengeDebounce_EnglishUi_CenteredButtons_ReadyReset_And_SingleSave()
        {
            Directory.CreateDirectory(EvidenceDir);
            Directory.CreateDirectory("Logs");
            List<string> logs = new List<string>();

            // 备份真实 achievements.json 防止污染
            string realAchPath = Path.Combine(Application.persistentDataPath, "achievements.json");
            bool hadRealAch = File.Exists(realAchPath);
            string? realAchBackup = hadRealAch ? File.ReadAllText(realAchPath) : null;

            try
            {
                yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
                yield return null;
                yield return null;

                GameBootstrap boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
                AchievementsPanel achPanel = UnityEngine.Object.FindFirstObjectByType<AchievementsPanel>(FindObjectsInactive.Include);
                SettingsPanel settingsPanel = UnityEngine.Object.FindFirstObjectByType<SettingsPanel>(FindObjectsInactive.Include);
                PrivacyPanel privacyPanel = UnityEngine.Object.FindFirstObjectByType<PrivacyPanel>(FindObjectsInactive.Include);
                LobbyScreen lobbyScreen = UnityEngine.Object.FindFirstObjectByType<LobbyScreen>(FindObjectsInactive.Include);
                ModerationPanel modPanel = UnityEngine.Object.FindFirstObjectByType<ModerationPanel>(FindObjectsInactive.Include);
                TableHud hud = UnityEngine.Object.FindFirstObjectByType<TableHud>(FindObjectsInactive.Include);
                Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
                Camera bootCam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();

                // 验收 d：先记录一场真实统计数据，打开成就页截统计条图（非 0 占位）
                if (AchievementService.Instance.TotalMatches == 0)
                {
                    AchievementService.Instance.BeginMatch();
                    AchievementService.Instance.RecordMatchEnded(true, 1, 2, 1, new DateTime(2026, 12, 4, 14, 0, 0));
                }

                Localizer.SetLanguage(Localizer.LangZhHans);
                achPanel.Show();
                yield return null;
                Assert.IsFalse(string.IsNullOrEmpty(achPanel.CurrentStatsText));
                Assert.IsTrue(achPanel.CurrentStatsText.Contains(AchievementService.Instance.TotalMatches.ToString()), "统计条必须展示真实局数");
                AudioLifecycleTests.RenderCanvasToPng(bootCam, canvas, Path.Combine(EvidenceDir, "d_ach_stats.png"), 1280, 720);
                achPanel.Hide();

                // 验收 j2：滑条松手写盘 1 次后，关闭面板不再重复写盘（savesAfterDrag=1, savesAfterHideDelta=0）
                settingsPanel.Show();
                yield return null;
                Slider? masterSlider = FindSliderByName(settingsPanel.transform, "MasterSlider");
                Assert.IsNotNull(masterSlider);
                AudioSettingsStore.ResetSaveCallCountForTest();
                masterSlider!.value = Mathf.Abs(masterSlider.value - 0.52f) < 0.05f ? 0.68f : 0.52f;
                Assert.AreEqual(0, AudioSettingsStore.SaveCallCount, "拖动期间不写盘");
                settingsPanel.FlushPendingSettingsToDisk();
                int savesAfterRelease = AudioSettingsStore.SaveCallCount;
                settingsPanel.Hide();
                int savesAfterHideDelta = AudioSettingsStore.SaveCallCount - savesAfterRelease;
                Assert.AreEqual(1, savesAfterRelease, "松手应写盘 1 次");
                Assert.AreEqual(0, savesAfterHideDelta, "松手已写盘后关闭面板增量必须为 0");
                logs.Add($"[C5-J2] savesAfterDrag={savesAfterRelease} savesAfterHideDelta={savesAfterHideDelta}");

                // 验收 g：英文模式 4 张截图（设置页含语言高亮、主菜单、隐私页、大厅）
                Localizer.SetLanguage(Localizer.LangEn);
                settingsPanel.Show();
                yield return null;
                AudioLifecycleTests.RenderCanvasToPng(bootCam, canvas, Path.Combine(EvidenceDir, "g1_en_settings.png"), 1280, 720);
                settingsPanel.Hide();
                yield return null;
                AudioLifecycleTests.RenderCanvasToPng(bootCam, canvas, Path.Combine(EvidenceDir, "g2_en_mainmenu.png"), 1280, 720);
                privacyPanel.Show();
                yield return null;
                AudioLifecycleTests.RenderCanvasToPng(bootCam, canvas, Path.Combine(EvidenceDir, "g3_en_privacy.png"), 1280, 720);
                privacyPanel.Hide();

                // 进大厅（验收 g4 英文大厅 + h1 隐藏 InviteBtn 自动居中 + i 断开重进 Ready 重置）
#if UNITY_EDITOR
                boot.Flow.ServerSeedForTests = 202612;
#endif
                Assert.IsTrue(boot.Flow.HostRoom("HostAlice", 19882, fillWithAi: true));
                yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.LobbyPlayers.Count >= 4, 5f);
                lobbyScreen.Refresh();
                yield return null;
                AudioLifecycleTests.RenderCanvasToPng(bootCam, canvas, Path.Combine(EvidenceDir, "g4_en_lobby.png"), 1280, 720);
                AudioLifecycleTests.RenderCanvasToPng(bootCam, canvas, Path.Combine(EvidenceDir, "h1_lobby_centered.png"), 1280, 720);

                // 验收 i：勾选 Ready → 断开回主菜单 → 再进大厅，Ready 必须为 false
                Button? readyBtn = FindButtonByName(lobbyScreen.transform, "ReadyBtn");
                Assert.IsNotNull(readyBtn);
                readyBtn!.onClick.Invoke();
                Assert.IsTrue(lobbyScreen.IsLocalReady, "点击 Ready 后应为 true");
                boot.Flow.LeaveToMenu();
                yield return null;
                Assert.IsFalse(lobbyScreen.IsLocalReady, "断开回主菜单后 Ready 必须重置为 false");

                Localizer.SetLanguage(Localizer.LangZhHans);
                Assert.IsTrue(boot.Flow.HostRoom("房主小张", 19883, fillWithAi: true));
                yield return WaitUntil(() => boot.Flow.Client != null && boot.Flow.Client.State.LobbyPlayers.Count >= 4, 5f);
                Assert.IsFalse(lobbyScreen.IsLocalReady, "重新进入大厅时 Ready 必须为未勾选状态");
                logs.Add("[C5-I] ReadyReset verified: afterLeave=False, afterReenterLobby=False");

                // 验收 h2：举报弹窗隐藏 CopyIdBtn 时 CloseBtn 自动居中
                modPanel.ShowForSeat(1, "访客老李（赌徒）", "访客老李", 0UL, "direct-m1-n1-s1", AccountIdSource.Direct, 0UL, 1);
                yield return null;
                AudioLifecycleTests.RenderCanvasToPng(bootCam, canvas, Path.Combine(EvidenceDir, "h2_moderation_centered.png"), 1280, 720);
                modPanel.Hide();

                // 验收 f：进桌测试质疑 0.2s 双击防抖（0~0.3s 忽略，0.3~1.5s 二次点击提交 1 个包）
                boot.Flow.Server!.PresentationDelayScale = 0f;
                boot.Flow.Client!.SetReady(true);
                boot.Flow.Client.StartMatch();
                yield return WaitUntil(() => TableController.Active != null && boot.Flow.CurrentScreen == AppScreenState.Table, 6f);
                TutorialService.Instance.Skip();

                yield return WaitUntil(() =>
                    boot.Flow.Client.State.Phase == MatchPhase.AwaitingPlay
                    && boot.Flow.Client.State.ActiveSeat == boot.Flow.Client.State.MySeat
                    && boot.Flow.Client.State.CanChallenge, 8f);

                int beforeCh = boot.Flow.Client.SentChallengeCount;
                hud.OnClickChallenge(); // 第 1 次点击进入确认态
                yield return new WaitForSecondsRealtime(0.15f);
                hud.OnClickChallenge(); // 0.15s (<0.3s) 内连点必须被防抖忽略
                int afterFastDouble = boot.Flow.Client.SentChallengeCount - beforeCh;
                Assert.AreEqual(0, afterFastDouble, "0.2s 内重复点击质疑必须忽略，不得发包");

                yield return new WaitForSecondsRealtime(0.25f); // 累计 0.40s (0.3~1.5s)
                hud.OnClickChallenge(); // 正式确认提交
                int afterConfirm = boot.Flow.Client.SentChallengeCount - beforeCh;
                Assert.AreEqual(1, afterConfirm, "0.3~1.5s 窗口内二次点击必须恰好发 1 个质疑包");
                logs.Add($"[C5-F] ChallengeDebounce: fastDouble0.15sSent={afterFastDouble}, confirm0.40sSent={afterConfirm}");

                File.WriteAllLines("Logs/c5_polish_verify.log", logs);
                boot.Flow.LeaveToMenu();
                yield return WaitUntil(() => !SceneManager.GetSceneByName("Table").isLoaded, 5f);
            }
            finally
            {
                Localizer.SetLanguage(Localizer.LangZhHans);
                if (hadRealAch && realAchBackup != null) File.WriteAllText(realAchPath, realAchBackup);
                else if (!hadRealAch && File.Exists(realAchPath)) File.Delete(realAchPath);
            }
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, float timeoutSec)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - t0 < timeoutSec) yield return null;
            Assert.IsTrue(predicate(), "等待超时 (" + timeoutSec + "s)");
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
    }
}
