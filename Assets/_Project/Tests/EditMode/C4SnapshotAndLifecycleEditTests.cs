#nullable enable

using System;
using System.IO;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Localization;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>C4（P2-06）EditMode 单元测试：校验语言切换退订无泄漏与 AudioSettingsStore 写盘计数。</summary>
    public sealed class C4SnapshotAndLifecycleEditTests
    {
        [Test]
        public void Should_NotGrowLanguageListenerCount_When_SwitchingLanguageTwentyTimes()
        {
            int before = Localizer.LanguageChangedListenerCount;
            int invoked = 0;
            Action<string> handler = _ => invoked++;
            Localizer.OnLanguageChanged += handler;
            try
            {
                Assert.AreEqual(before + 1, Localizer.LanguageChangedListenerCount);
                for (int i = 0; i < 20; i++)
                {
                    Localizer.SetLanguage(i % 2 == 0 ? Localizer.LangEn : Localizer.LangZhHans);
                }

                Assert.AreEqual(20, invoked);
                Assert.AreEqual(before + 1, Localizer.LanguageChangedListenerCount, "切换 20 次语言后订阅数绝不可增长");
            }
            finally
            {
                Localizer.OnLanguageChanged -= handler;
            }

            Assert.AreEqual(before, Localizer.LanguageChangedListenerCount, "退订后监听数必须恢复原值");
        }

        [Test]
        public void Should_CountDiskSavesAccurately_When_SettingsSavedOnce()
        {
            string tempPath = Path.Combine(Path.GetTempPath(), "BluffHouse_C4_Set_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                AudioSettingsStore.ResetSaveCallCountForTest();
                Assert.AreEqual(0, AudioSettingsStore.SaveCallCount);
                AudioSettingsData data = AudioSettingsData.CreateDefault();
                data.masterVolume = 0.42f;
                Assert.IsTrue(AudioSettingsStore.Save(data, tempPath));
                Assert.AreEqual(1, AudioSettingsStore.SaveCallCount);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }
    }
}
