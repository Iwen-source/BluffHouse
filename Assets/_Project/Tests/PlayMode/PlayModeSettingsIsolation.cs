#nullable enable

using System;
using System.IO;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using NUnit.Framework.Interfaces;
using UnityEngine;
using UnityEngine.TestRunner;

[assembly: TestRunCallback(typeof(BluffHouse.Tests.PlayMode.PlayModeSettingsIsolation))]

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>为 PlayMode 用例隔离设置文件和帧率初值。</summary>
    public sealed class PlayModeSettingsIsolation : ITestRunCallback
    {
        private string? _previousSettingsPath;
        private string? _runSettingsPath;
        private string? _testSettingsPath;
        private int _previousFrameRate;
        private int _previousVsync;

        /// <summary>在测试套件启动时备份运行环境并切换到临时设置。</summary>
        public void RunStarted(ITest testsToRun)
        {
            if (!Application.isPlaying || _runSettingsPath != null) return;
            _previousSettingsPath = AudioSettingsStore.SettingsPathOverrideForTests;
            _previousFrameRate = Application.targetFrameRate;
            _previousVsync = QualitySettings.vSyncCount;
            _runSettingsPath = CreateTemporarySettingsPath();
            AudioSettingsStore.SettingsPathOverrideForTests = _runSettingsPath;
        }

        /// <summary>为每条用例指定独立路径并恢复默认帧率。</summary>
        public void TestStarted(ITest test)
        {
            if (_runSettingsPath == null || test.IsSuite) return;
            _testSettingsPath = CreateTemporarySettingsPath();
            AudioSettingsStore.SettingsPathOverrideForTests = _testSettingsPath;
            GameBootstrap.ApplyFrameRateCap(AudioSettingsData.CreateDefault().targetFrameRate);
        }

        /// <summary>清理用例写出的设置并切回套件临时路径。</summary>
        public void TestFinished(ITestResult result)
        {
            if (result.Test.IsSuite || _testSettingsPath == null) return;
            AudioSettingsStore.SettingsPathOverrideForTests = _runSettingsPath;
            File.Delete(_testSettingsPath);
            _testSettingsPath = null;
        }

        /// <summary>在套件结束后恢复设置路径、帧率和垂直同步。</summary>
        public void RunFinished(ITestResult testResults)
        {
            if (_runSettingsPath == null) return;
            AudioSettingsStore.SettingsPathOverrideForTests = _previousSettingsPath;
            Application.targetFrameRate = _previousFrameRate;
            QualitySettings.vSyncCount = _previousVsync;
            File.Delete(_runSettingsPath);
            _runSettingsPath = null;
        }

        internal static IDisposable BeginUncappedTest() => new UncappedTestScope();

        private sealed class UncappedTestScope : IDisposable
        {
            private readonly string? _previousPath = AudioSettingsStore.SettingsPathOverrideForTests;
            private readonly int _previousFps = Application.targetFrameRate;
            private readonly int _previousVsync = QualitySettings.vSyncCount;
            private readonly string _settingsPath = CreateTemporarySettingsPath();

            internal UncappedTestScope()
            {
                AudioSettingsStore.SettingsPathOverrideForTests = _settingsPath;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }

            /// <summary>恢复用例外的设置路径、帧率及垂直同步。</summary>
            public void Dispose()
            {
                AudioSettingsStore.SettingsPathOverrideForTests = _previousPath;
                Application.targetFrameRate = _previousFps;
                QualitySettings.vSyncCount = _previousVsync;
                File.Delete(_settingsPath);
            }
        }

        private static string CreateTemporarySettingsPath() =>
            Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"BluffHouse.PlayMode.{Guid.NewGuid():N}.json");
    }
}
