#nullable enable

using System;
using System.IO;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Localization;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>M4 表现层资产、URP 材质规范、AudioBank 完整度与本地化 key 覆盖率单元测试。</summary>
    public sealed class M4AssetAndLocTests
    {
        [Test]
        public void Should_HaveAllUiKeys_In_ZhHansLocalizationCsv()
        {
            TextAsset? csv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Settings/Localization/Loc_zh-Hans.csv");
            Assert.IsNotNull(csv, "缺失 Loc_zh-Hans.csv");
            Localizer.LoadFromAsset(csv);

            string[] requiredKeys =
            {
                "ui.title", "ui.menu.host", "ui.menu.host_ai", "ui.menu.join", "ui.menu.settings", "ui.menu.quit",
                "ui.lobby.title", "ui.lobby.ready", "ui.lobby.unready", "ui.lobby.start", "ui.lobby.add_bot", "ui.lobby.invite", "ui.lobby.leave",
                "ui.table.target", "ui.table.turn_you", "ui.table.turn_other", "ui.table.last_play", "ui.table.play",
                "ui.table.challenge", "ui.table.challenge_confirm", "ui.table.pass", "ui.table.leave",
                "ui.table.banner_challenge_lie", "ui.table.banner_challenge_truth", "ui.table.banner_roulette_safe", "ui.table.banner_roulette_dead",
                "ui.result.title", "ui.result.winner", "ui.result.again", "ui.result.lobby",
                "ui.settings.title", "ui.settings.master", "ui.settings.music", "ui.settings.sfx",
                "char.bartender", "char.gambler", "char.lady", "char.elder"
            };

            for (int i = 0; i < requiredKeys.Length; i++)
            {
                Assert.IsTrue(Localizer.HasKey(requiredKeys[i]), "本地化 CSV 缺失关键 key: " + requiredKeys[i]);
                Assert.IsFalse(string.IsNullOrWhiteSpace(Localizer.Get(requiredKeys[i])), "本地化译文为空: " + requiredKeys[i]);
            }
        }

        [Test]
        public void Should_UseOnlyUrpShaders_And_ValidCardAtlas_And_CompleteAudioBank()
        {
            Assert.IsNotNull(GraphicsSettings.defaultRenderPipeline, "GraphicsSettings 未绑定 URP 管线资产");

            Texture2D? atlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Cards/CardAtlas.png");
            Assert.IsNotNull(atlas, "缺失 2048x2048 扑克牌图集");
            Assert.AreEqual(2048, atlas!.width);
            Assert.AreEqual(2048, atlas.height);

            const string dustMaterialPath = "Assets/_Project/Art/Environment/Mat_TavernDust.mat";
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Material>(dustMaterialPath), "缺失酒馆灰尘材质");

            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project/Art" });
            Assert.GreaterOrEqual(matGuids.Length, 10, "美术材质数量异常偏少");
            for (int i = 0; i < matGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
                Material? mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(mat, "材质加载失败: " + path);
                string shaderName = mat!.shader != null ? mat.shader.name : string.Empty;
                bool isApprovedUrpShader = path == dustMaterialPath
                    ? shaderName == "Universal Render Pipeline/Particles/Unlit"
                    : shaderName == "Universal Render Pipeline/Lit" || shaderName == "Universal Render Pipeline/Unlit";
                Assert.IsTrue(isApprovedUrpShader, "材质未使用指定的 URP 着色器 (" + path + "): " + shaderName);
            }

            AudioBank? bank = AssetDatabase.LoadAssetAtPath<AudioBank>("Assets/_Project/Audio/AudioBank.asset");
            Assert.IsNotNull(bank, "缺失 AudioBank.asset");
            Assert.IsNotNull(bank!.AmbientClip, "AudioBank 缺失酒吧环境底噪");
            Assert.IsNotNull(bank.MusicClip, "AudioBank 缺失对局背景音乐");
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                Assert.IsTrue(bank.TryGet(id, out SfxEntry entry) && entry.Clip != null, "AudioBank 缺失音效: " + id);
            }
        }

        [Test]
        public void Should_PersistAndReload_AudioSettingsJson()
        {
            string tempPath = Path.Combine(Path.GetTempPath(), "BluffHouse_AudioSettings_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                AudioSettingsData saved = new AudioSettingsData { masterVolume = 0.72f, musicVolume = 0.33f, sfxVolume = 0.91f };
                Assert.IsTrue(AudioSettingsStore.Save(saved, tempPath));
                AudioSettingsData loaded = AudioSettingsStore.Load(tempPath);
                Assert.AreEqual(0.72f, loaded.masterVolume, 0.001f);
                Assert.AreEqual(0.33f, loaded.musicVolume, 0.001f);
                Assert.AreEqual(0.91f, loaded.sfxVolume, 0.001f);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }
    }
}
