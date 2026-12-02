#nullable enable

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BluffHouse.Game.Meta
{
    /// <summary>隐私脱敏与安全日志工具：严格保证日志仅输出 SteamID 后 4 位，永不把玩家昵称当文件路径。</summary>
    public static class PrivacyMask
    {
        /// <summary>将 64 位 SteamID 脱敏为仅保留后 4 位（如 ****5678）。</summary>
        public static string MaskSteamId(ulong steamId)
        {
            if (steamId == 0UL) return "****0000";
            string raw = steamId.ToString(CultureInfo.InvariantCulture);
            if (raw.Length <= 4) return "****" + raw.PadLeft(4, '0');
            return "****" + raw.Substring(raw.Length - 4);
        }

        /// <summary>获取安全持久化数据目录（与 Player.log 同级）。</summary>
        public static string GetLogDirectoryPath() => Application.persistentDataPath;

        /// <summary>在操作系统文件管理器中打开本地日志目录（静默容错）。</summary>
        public static bool OpenLogDirectory()
        {
            try
            {
                string dir = GetLogDirectoryPath();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[PrivacyMask] OpenLogDirectory failed: " + ex.Message);
                return false;
            }
        }
    }
}
