#nullable enable

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>C5 Release 构建校验工具：以非 Development 模式构建 StandaloneWindows64 验证 P2-01 无作弊 UI 节点。</summary>
    public static class C5ReleaseVerifyBuilder
    {
        /// <summary>CLI 入口：使用 Mono 非 Development 构建快速生成可运行的 Release 验收包。</summary>
        public static void BuildReleaseVerifyPlayer()
        {
            string outDir = "Builds/C5Release";
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "BluffHouse.exe");

            NamedBuildTarget target = NamedBuildTarget.Standalone;
            ScriptingImplementation prevBackend = PlayerSettings.GetScriptingBackend(target);
            try
            {
                // 临时使用 Mono 加速验收构建，严格关闭 Development（BuildOptions.None）确保 !DEVELOPMENT_BUILD && !UNITY_EDITOR
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                BuildPlayerOptions opts = new BuildPlayerOptions
                {
                    scenes = new[] { "Assets/_Project/Scenes/Boot.unity", "Assets/_Project/Scenes/Table.unity" },
                    locationPathName = exePath,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                };

                BuildReport report = BuildPipeline.BuildPlayer(opts);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException("[C5-RELEASE-BUILD] Failed: " + report.summary.result);
                }

                Debug.Log("[C5-RELEASE-BUILD] Succeeded: " + exePath + " sizeBytes=" + report.summary.totalSize);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target, prevBackend);
            }
        }
    }
}
