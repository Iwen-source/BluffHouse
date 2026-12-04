#nullable enable

using System;
using System.IO;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Localization;
using BluffHouse.UI.Screens;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace BluffHouse.Tools
{
    /// <summary>M5 发布前配置与 Windows IL2CPP 一键构建工具。</summary>
    public static class M5BuildTool
    {
        private const string StringTablePath = "Assets/_Project/Settings/Localization/StringTable.settings.asset";
        private const string ZhCsvPath = "Assets/_Project/Settings/Localization/Loc_zh-Hans.csv";
        private const string EnCsvPath = "Assets/_Project/Settings/Localization/Loc_en.csv";
        private const string BootScenePath = "Assets/_Project/Scenes/Boot.unity";
        private const string TableScenePath = "Assets/_Project/Scenes/Table.unity";

        /// <summary>生成 StringTable.settings.asset、绑定 Boot.unity 并配置 M5 发布 PlayerSettings。</summary>
        [MenuItem("Tools/BluffHouse/Configure M5 Release Settings")]
        public static void ConfigureReleaseSettings()
        {
            StringTableSettings tableSettings = CreateOrUpdateStringTable();
            BindBootSceneLocalization(tableSettings);
            ApplyPlayerSettings(GetRequestedVersion());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[M5BuildTool] Configured StringTable.settings.asset & Release PlayerSettings.");
        }

        /// <summary>命令行一键构建 Windows 64 位 IL2CPP 客户端至 Build/Windows/BluffHouse.exe。</summary>
        [MenuItem("Tools/BluffHouse/Build Windows IL2CPP")]
        public static void BuildWindows()
        {
            ConfigureReleaseSettings();

            string projectRoot = Directory.GetCurrentDirectory();
            string outputDir = Path.Combine(projectRoot, "Build", "Windows");
            Directory.CreateDirectory(outputDir);
            string exePath = Path.Combine(outputDir, "BluffHouse.exe");

            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = new[] { BootScenePath, TableScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary summary = report.summary;
            Debug.Log(string.Format(
                "[M5BuildTool] BuildWindows result={0} totalSize={1:F2}MB duration={2:F1}s output={3}",
                summary.result,
                summary.totalSize / (1024.0 * 1024.0),
                summary.totalTime.TotalSeconds,
                exePath));

            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException("Windows IL2CPP build failed: " + summary.result);
            }
        }

        private static StringTableSettings CreateOrUpdateStringTable()
        {
            StringTableSettings? settings = AssetDatabase.LoadAssetAtPath<StringTableSettings>(StringTablePath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<StringTableSettings>();
                AssetDatabase.CreateAsset(settings, StringTablePath);
            }

            TextAsset? zh = AssetDatabase.LoadAssetAtPath<TextAsset>(ZhCsvPath);
            TextAsset? en = AssetDatabase.LoadAssetAtPath<TextAsset>(EnCsvPath);
            settings.SetTables(zh, en, Localizer.LangZhHans);
            EditorUtility.SetDirty(settings);
            return settings;
        }

        private static void BindBootSceneLocalization(StringTableSettings tableSettings)
        {
            TextAsset? zh = AssetDatabase.LoadAssetAtPath<TextAsset>(ZhCsvPath);
            Sprite? rounded = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/UI/RoundedPanel.png");
            AudioBank? bank = AssetDatabase.LoadAssetAtPath<AudioBank>("Assets/_Project/Audio/AudioBank.asset");
            AudioMixer? mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerAssetBuilder.MixerAssetPath);
            if (mixer == null) mixer = AudioMixerAssetBuilder.BuildOrRebuildMixer();

            Scene bootScene = EditorSceneManager.OpenScene(BootScenePath, OpenSceneMode.Single);
            foreach (GameObject rootObj in bootScene.GetRootGameObjects())
            {
                GreyboxAppRoot? appRoot = rootObj.GetComponentInChildren<GreyboxAppRoot>(true);
                if (appRoot != null)
                {
                    appRoot.ConfigureAssets(zh, rounded, bank, tableSettings, mixer);
                    EditorUtility.SetDirty(appRoot);
                }
            }

            EditorSceneManager.SaveScene(bootScene, BootScenePath);
        }

        private static void ApplyPlayerSettings(string version)
        {
            PlayerSettings.companyName = "BluffHouseStudio";
            PlayerSettings.productName = "BluffHouse";
            PlayerSettings.bundleVersion = version;

            NamedBuildTarget target = NamedBuildTarget.Standalone;
            PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(target, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Low);
        }

        private static string GetRequestedVersion()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-buildVersion", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    return args[i + 1].Trim();
                }
            }

            return "0.5.0";
        }
    }
}
