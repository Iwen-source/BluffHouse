#nullable enable

using System;
using System.Diagnostics;
using System.Globalization;

namespace BluffHouse.Game.Bootstrap
{
    /// <summary>构建元信息（CommitShortHash 由 Tools/BuildRelease.ps1 在构建前写入）与当前进程启动时刻。</summary>
    public static class BuildInfo
    {
        /// <summary>出包时刻的 Git 短哈希（由 Tools/BuildRelease.ps1 自动生成）。</summary>
        public const string CommitShortHash = "d1-passed";

        /// <summary>当前进程启动时刻（精确到秒，运行时动态读取，用于区分独立进程截图）。</summary>
        public static readonly string ProcessStartTimeText = ResolveProcessStartTime();

        private static string ResolveProcessStartTime()
        {
            try
            {
                return Process.GetCurrentProcess().StartTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }
            catch
            {
                return DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }
        }
    }
}
