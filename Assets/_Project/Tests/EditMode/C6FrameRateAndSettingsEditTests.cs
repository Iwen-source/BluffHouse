#nullable enable

using System.IO;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using NUnit.Framework;
using UnityEngine;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>C6 P2-07 帧率上限与持久化单元测试。</summary>
    public sealed class C6FrameRateAndSettingsEditTests
    {
        /// <summary>默认配置应为 120 FPS，且旧配置文件缺省值（0）或非法值应自动归一化为 120。</summary>
        [Test]
        public void Should_DefaultTo120AndNormalizeInvalidFps_When_LoadingSettings()
        {
            AudioSettingsData def = AudioSettingsData.CreateDefault();
            Assert.AreEqual(120, def.targetFrameRate);
            Assert.AreEqual(60, AudioSettingsStore.NormalizeFrameRate(60));
            Assert.AreEqual(120, AudioSettingsStore.NormalizeFrameRate(120));
            Assert.AreEqual(144, AudioSettingsStore.NormalizeFrameRate(144));
            Assert.AreEqual(120, AudioSettingsStore.NormalizeFrameRate(0));
            Assert.AreEqual(120, AudioSettingsStore.NormalizeFrameRate(-1));
            Assert.AreEqual(120, AudioSettingsStore.NormalizeFrameRate(999));
        }

        /// <summary>写入 60/120/144 三档帧率后重新读取应精确还原，不污染真实存档。</summary>
        [Test]
        public void Should_PersistSelectedFrameRateCap_When_SavedToDisk()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BluffHouse_C6_FpsTest_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string tempFile = Path.Combine(tempDir, "settings.json");
            try
            {
                int[] tiers = { 60, 120, 144 };
                foreach (int fps in tiers)
                {
                    AudioSettingsData data = AudioSettingsData.CreateDefault();
                    data.targetFrameRate = fps;
                    Assert.IsTrue(AudioSettingsStore.Save(data, tempFile));

                    AudioSettingsData loaded = AudioSettingsStore.Load(tempFile);
                    Assert.AreEqual(fps, loaded.targetFrameRate);
                }

                // 模拟旧版无 targetFrameRate 字段的 settings.json
                File.WriteAllText(tempFile, "{\"masterVolume\":0.8,\"musicVolume\":0.6,\"sfxVolume\":0.9,\"languageCode\":\"zh-Hans\"}");
                AudioSettingsData upgraded = AudioSettingsStore.Load(tempFile);
                Assert.AreEqual(120, upgraded.targetFrameRate);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        /// <summary>调用 ApplyFrameRateCap 时应关闭 vSync 并设置对应 targetFrameRate。</summary>
        [Test]
        public void Should_SetTargetFrameRateAndDisableVSync_When_ApplyFrameRateCapCalled()
        {
            int prevVSync = QualitySettings.vSyncCount;
            int prevFps = Application.targetFrameRate;
            try
            {
                QualitySettings.vSyncCount = 1;
                int applied = GameBootstrap.ApplyFrameRateCap(120);
                Assert.AreEqual(120, applied);
                Assert.AreEqual(0, QualitySettings.vSyncCount);
                Assert.AreEqual(120, Application.targetFrameRate);

                Assert.AreEqual(60, GameBootstrap.ApplyFrameRateCap(60));
                Assert.AreEqual(60, Application.targetFrameRate);

                Assert.AreEqual(144, GameBootstrap.ApplyFrameRateCap(144));
                Assert.AreEqual(144, Application.targetFrameRate);

                Assert.AreEqual(120, GameBootstrap.ApplyFrameRateCap(300));
                Assert.AreEqual(120, Application.targetFrameRate);
            }
            finally
            {
                QualitySettings.vSyncCount = prevVSync;
                Application.targetFrameRate = prevFps;
            }
        }
    }
}
