#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>M5 元系统与双语本地化验收测试：覆盖中英 100% 双向对齐、8 成就逻辑与控制台命令、举报脱敏与新手引导持久化。</summary>
    public sealed class M5MetaAndLocalizationTests
    {
        [Test]
        public void Should_Have100PercentParity_Between_ZhHans_And_En_Csv()
        {
            TextAsset? zh = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Settings/Localization/Loc_zh-Hans.csv");
            TextAsset? en = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Settings/Localization/Loc_en.csv");
            Assert.IsNotNull(zh, "缺失 Loc_zh-Hans.csv");
            Assert.IsNotNull(en, "缺失 Loc_en.csv");

            Localizer.LoadLanguageAsset(Localizer.LangZhHans, zh);
            Localizer.LoadLanguageAsset(Localizer.LangEn, en);

            HashSet<string> zhKeys = new HashSet<string>(Localizer.GetKeysForLanguage(Localizer.LangZhHans));
            HashSet<string> enKeys = new HashSet<string>(Localizer.GetKeysForLanguage(Localizer.LangEn));
            Assert.Greater(zhKeys.Count, 80, "本地化词条数异常偏少");

            foreach (string key in zhKeys)
            {
                Assert.IsTrue(enKeys.Contains(key), "Loc_en.csv 缺少键: " + key);
            }

            foreach (string key in enKeys)
            {
                Assert.IsTrue(zhKeys.Contains(key), "Loc_zh-Hans.csv 缺少键: " + key);
            }

            Localizer.SetLanguage(Localizer.LangEn);
            Assert.AreEqual("BluffHouse", Localizer.Get("ui.title"));
            Localizer.SetLanguage(Localizer.LangZhHans);
            Assert.AreEqual("吹牛酒馆", Localizer.Get("ui.title"));
        }

        [Test]
        public void Should_UnlockAllEightAchievements_ViaLogicAndConsoleCommand()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "BluffHouse_AchTest_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                List<string> synced = new List<string>();
                AchievementService svc = new AchievementService(tempFile);
                svc.SteamUnlockSync = id => synced.Add(id);

                // 模拟正常对局逻辑触发
                svc.BeginMatch();
                svc.RecordLocalPlay(containedLie: false);
                svc.RecordChallenge(true, false, true, 3);
                svc.RecordChallenge(true, false, true, 2);
                svc.RecordChallenge(true, false, true, 1);
                svc.RecordChallenge(false, true, false, 0);
                for (int i = 0; i < 5; i++) svc.RecordLocalRoulette(survived: true);
                svc.RecordMatchEnded(
                    localWon: true,
                    humanPlayerCount: 4,
                    aliveCountBeforeWin: 2,
                    localFinalHandCount: 0,
                    localNowOverride: new DateTime(2026, 12, 2, 3, 15, 0));

                Assert.AreEqual(8, svc.UnlockedCount, "8 个成就应全部通过真实条件解锁");
                for (int i = 0; i < AchievementId.All.Length; i++)
                {
                    Assert.IsTrue(svc.IsUnlocked(AchievementId.All[i]), "未解锁: " + AchievementId.All[i]);
                }

                // 验证持久化重读与 ach_test 控制台命令
                AchievementService reloaded = new AchievementService(tempFile);
                Assert.AreEqual(8, reloaded.UnlockedCount);

                string tempCmdFile = Path.Combine(Path.GetTempPath(), "BluffHouse_AchCmd_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    AchievementService cmdSvc = new AchievementService(tempCmdFile);
                    for (int i = 0; i < AchievementId.All.Length; i++)
                    {
                        Assert.IsTrue(cmdSvc.ExecuteConsoleCommand("ach_test " + AchievementId.All[i]));
                        Assert.IsTrue(cmdSvc.IsUnlocked(AchievementId.All[i]));
                    }

                    Assert.IsFalse(cmdSvc.ExecuteConsoleCommand("ach_test UNKNOWN_ID"));
                }
                finally
                {
                    if (File.Exists(tempCmdFile)) File.Delete(tempCmdFile);
                }
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [Test]
        public void Should_PersistModerationBlockAndWriteReportsJsonl_WithMaskedSteamIds()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BluffHouse_ModTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                const ulong reporter = 76561198011112222UL;
                const ulong target = 76561198099998888UL;
                ModerationService mod = new ModerationService(tempDir);
                mod.SetBlocked(target, true);
                Assert.IsTrue(mod.IsBlocked(target));
                Assert.IsTrue(mod.IsMuted(target));

                string reportId = mod.SubmitReport(reporter, target, "verbal_abuse", 202612);
                Assert.IsTrue(reportId.StartsWith("RPT-", StringComparison.Ordinal));
                Assert.IsTrue(File.Exists(mod.ReportsFilePath));

                string content = File.ReadAllText(mod.ReportsFilePath);
                Assert.IsTrue(content.Contains(reportId), "reports.jsonl 必须包含举报单号");
                Assert.IsTrue(content.Contains("****2222"), "应保留举报人后 4 位");
                Assert.IsTrue(content.Contains("****8888"), "应保留被举报人后 4 位");
                Assert.IsFalse(content.Contains(reporter.ToString()), "严禁泄露完整举报人 SteamID");
                Assert.IsFalse(content.Contains(target.ToString()), "严禁泄露完整被举报人 SteamID");

                ModerationService reloaded = new ModerationService(tempDir);
                Assert.IsTrue(reloaded.IsBlocked(target));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void Should_AdvanceAndSkipTutorial_AndPersistCompletion()
        {
            string tempSettings = Path.Combine(Path.GetTempPath(), "BluffHouse_TutTest_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                TutorialService tut = new TutorialService(tempSettings);
                Assert.IsFalse(tut.IsCompleted);
                tut.TryStartForMatch();
                Assert.IsTrue(tut.IsActive);
                Assert.AreEqual("ui.tut.step1", tut.CurrentStepKey);
                tut.Advance();
                Assert.AreEqual("ui.tut.step2", tut.CurrentStepKey);
                tut.Skip();
                Assert.IsTrue(tut.IsCompleted);
                Assert.IsFalse(tut.IsActive);

                // 重启后再次进入不再弹出
                TutorialService reloaded = new TutorialService(tempSettings);
                Assert.IsTrue(reloaded.IsCompleted);
                reloaded.TryStartForMatch();
                Assert.IsFalse(reloaded.IsActive);
            }
            finally
            {
                if (File.Exists(tempSettings)) File.Delete(tempSettings);
            }
        }
    }
}
