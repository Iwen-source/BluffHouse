#nullable enable

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>C6 正式 Release 构建入口：严格使用 BuildOptions.None 与 IL2CPP 输出至 Builds/Release/。</summary>
    public static class C6ReleaseBuilder
    {
        private const string BootScenePath = "Assets/_Project/Scenes/Boot.unity";
        private const string TableScenePath = "Assets/_Project/Scenes/Table.unity";

        /// <summary>CLI 入口：由 Tools/BuildRelease.ps1 调用，构建非 Development IL2CPP 发布包至 Builds/Release/BluffHouse.exe。</summary>
        [MenuItem("Tools/BluffHouse/Build Release (Builds/Release)")]
        public static void BuildReleasePlayer()
        {
            M5BuildTool.ConfigureReleaseSettings();

            NamedBuildTarget target = NamedBuildTarget.Standalone;
            PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(target, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Low);

            string projectRoot = Directory.GetCurrentDirectory();
            string outputDir = Path.Combine(projectRoot, "Builds", "Release");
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
                "[C6ReleaseBuilder] result={0} options=None backend=IL2CPP totalSize={1:F2}MB duration={2:F1}s warnings={3} errors={4} output={5}",
                summary.result,
                summary.totalSize / (1024.0 * 1024.0),
                summary.totalTime.TotalSeconds,
                summary.totalWarnings,
                summary.totalErrors,
                exePath));

            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException("[C6ReleaseBuilder] Release build failed: " + summary.result);
            }
        }
    }
}
