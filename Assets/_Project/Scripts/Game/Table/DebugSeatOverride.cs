#nullable enable

using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace BluffHouse.Game.Table
{
    /// <summary>运行时强制席位调试解析器（优先级：命令行 -seat > 编辑器菜单 > 默认值；仅 Editor 与 Development Build 生效，正式包编译期忽略）。</summary>
    public static class DebugSeatOverride
    {
        /// <summary>EditorPrefs 存储强制席位的键名（-1 表示未强制）。</summary>
        public const string EditorPrefKey = "BluffHouse.Debug.ForcedSeat";

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static int? _runtimeTestOverride;
#endif

        /// <summary>解析当前应使用的本机席位（0..3）。正式包下直接返回 fallbackSeat。</summary>
        public static int ResolveSeat(int fallbackSeat)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_runtimeTestOverride.HasValue)
            {
                return ClampSeat(_runtimeTestOverride.Value);
            }

            if (TryReadCommandLineSeat(out int cliSeat))
            {
                return cliSeat;
            }

#if UNITY_EDITOR
            int prefSeat = EditorPrefs.GetInt(EditorPrefKey, -1);
            if (prefSeat >= 0 && prefSeat <= 3)
            {
                return prefSeat;
            }
#endif
#endif
            return ClampSeat(fallbackSeat);
        }

        /// <summary>供自动化测试在 Editor/Development Build 中临时指定强制席位（传 null 清除）。</summary>
        public static void SetRuntimeOverrideForTest(int? seat)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _runtimeTestOverride = seat.HasValue ? ClampSeat(seat.Value) : (int?)null;
#endif
        }

        /// <summary>尝试解析命令行参数中的 -seat 0|1|2|3（仅 Editor/Development Build 生效）。</summary>
        public static bool TryReadCommandLineSeat(out int seat)
        {
            seat = 0;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-seat", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(args[i + 1], out int parsed)
                    && parsed >= 0 && parsed <= 3)
                {
                    seat = parsed;
                    return true;
                }
            }
#endif
            return false;
        }

        private static int ClampSeat(int seat) => seat < 0 ? 0 : (seat > 3 ? 3 : seat);
    }
}
