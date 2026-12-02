#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BluffHouse.Net.Protocol;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam 大厅元数据不可变快照（用于序列化/反序列化与版本校验）。</summary>
    public readonly struct SteamLobbyMetadata
    {
        /// <summary>玩法模式标识。</summary>
        public string Mode { get; }
        /// <summary>协议版本号字符串。</summary>
        public string Version { get; }
        /// <summary>大厅阶段状态（lobby 或 playing）。</summary>
        public string State { get; }
        /// <summary>房主 64 位 SteamID。</summary>
        public ulong HostSteamId { get; }

        /// <summary>初始化大厅元数据快照。</summary>
        public SteamLobbyMetadata(string mode, string version, string state, ulong hostSteamId)
        {
            Mode = mode ?? string.Empty;
            Version = version ?? string.Empty;
            State = state ?? string.Empty;
            HostSteamId = hostSteamId;
        }
    }

    /// <summary>Steam 平台常量定义与纯函数配置解析（严禁在代码中硬编码 AppID）。</summary>
    public static class SteamConfig
    {
        /// <summary>工程根目录 AppID 配置文件名。</summary>
        public const string AppIdFileName = "steam_appid.txt";

        /// <summary>大厅最大人数。</summary>
        public const int MaxLobbyMembers = 4;

        /// <summary>默认 P2P 虚拟端口号。</summary>
        public const int DefaultVirtualPort = 0;

        /// <summary>大厅数据键：玩法模式。</summary>
        public const string KeyMode = "mode";
        /// <summary>大厅数据键：协议版本。</summary>
        public const string KeyVersion = "ver";
        /// <summary>大厅数据键：当前状态。</summary>
        public const string KeyState = "state";
        /// <summary>大厅数据键：房主 SteamID。</summary>
        public const string KeyHost = "host";

        /// <summary>大厅成员数据键：是否准备（0 或 1）。</summary>
        public const string MemberKeyReady = "ready";
        /// <summary>大厅成员数据键：座位号（0..3）。</summary>
        public const string MemberKeySeat = "seat";

        /// <summary>默认玩法模式值。</summary>
        public const string ValueModeLiarsDeck = "liars_deck";
        /// <summary>大厅状态值：等待中。</summary>
        public const string ValueStateLobby = "lobby";
        /// <summary>大厅状态值：对局中。</summary>
        public const string ValueStatePlaying = "playing";
        /// <summary>成员准备状态值：已准备。</summary>
        public const string ValueReadyTrue = "1";
        /// <summary>成员准备状态值：未准备。</summary>
        public const string ValueReadyFalse = "0";

        /// <summary>Rich Presence 键：显示组名。</summary>
        public const string PresenceKeyDisplay = "steam_display";
        /// <summary>Rich Presence 键：好友加入连接串。</summary>
        public const string PresenceKeyConnect = "connect";
        /// <summary>Rich Presence 键：辅助状态文本。</summary>
        public const string PresenceKeyStatus = "status";

        /// <summary>Rich Presence 显示键：大厅等待。</summary>
        public const string PresenceDisplayLobby = "#Status_InLobby";
        /// <summary>Rich Presence 显示键：对局进行中。</summary>
        public const string PresenceDisplayMatch = "#Status_InMatch";
        /// <summary>Rich Presence 显示键：主菜单。</summary>
        public const string PresenceDisplayMenu = "#Status_InMenu";

        /// <summary>命令行与 Rich Presence 加入大厅参数前缀。</summary>
        public const string ConnectLobbyArg = "+connect_lobby";

        /// <summary>当前兼容协议版本字符串。</summary>
        public static string CurrentVersionString =>
            ProtocolVersion.Current.ToString(CultureInfo.InvariantCulture);

        /// <summary>组装标准 Steam 大厅元数据字典。</summary>
        public static IReadOnlyDictionary<string, string> BuildLobbyMetadata(ulong hostSteamId, bool isPlaying)
        {
            return new Dictionary<string, string>(4)
            {
                { KeyMode, ValueModeLiarsDeck },
                { KeyVersion, CurrentVersionString },
                { KeyState, isPlaying ? ValueStatePlaying : ValueStateLobby },
                { KeyHost, hostSteamId.ToString(CultureInfo.InvariantCulture) }
            };
        }

        /// <summary>从键值对字典解析大厅元数据并校验合法性。</summary>
        public static bool TryParseLobbyMetadata(
            IReadOnlyDictionary<string, string>? data,
            out SteamLobbyMetadata metadata)
        {
            metadata = default(SteamLobbyMetadata);
            if (data == null) return false;
            if (!data.TryGetValue(KeyMode, out string? mode) || string.IsNullOrEmpty(mode)) return false;
            if (!data.TryGetValue(KeyVersion, out string? ver) || string.IsNullOrEmpty(ver)) return false;
            if (!data.TryGetValue(KeyState, out string? state) || string.IsNullOrEmpty(state)) return false;
            if (!data.TryGetValue(KeyHost, out string? hostRaw) ||
                !ulong.TryParse(hostRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong hostId))
            {
                return false;
            }

            metadata = new SteamLobbyMetadata(mode, ver, state, hostId);
            return true;
        }

        /// <summary>判断大厅元数据是否符合当前客户端可加入条件（模式/版本一致且处于等待阶段）。</summary>
        public static bool IsJoinableLobby(SteamLobbyMetadata metadata, int memberCount)
        {
            return string.Equals(metadata.Mode, ValueModeLiarsDeck, StringComparison.Ordinal) &&
                   string.Equals(metadata.Version, CurrentVersionString, StringComparison.Ordinal) &&
                   string.Equals(metadata.State, ValueStateLobby, StringComparison.Ordinal) &&
                   metadata.HostSteamId != 0UL &&
                   memberCount < MaxLobbyMembers;
        }

        /// <summary>格式化成员准备状态字符串。</summary>
        public static string FormatReadyValue(bool ready) => ready ? ValueReadyTrue : ValueReadyFalse;

        /// <summary>解析成员准备状态字符串。</summary>
        public static bool ParseReadyValue(string? value) => string.Equals(value, ValueReadyTrue, StringComparison.Ordinal);

        /// <summary>格式化座位号字符串（限制在 0..3）。</summary>
        public static string FormatSeatValue(int seat)
        {
            if (seat < 0 || seat >= MaxLobbyMembers)
            {
                return string.Empty;
            }

            return seat.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>解析成员座位号字符串（无效时返回 -1）。</summary>
        public static int ParseSeatValue(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return -1;
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seat)) return -1;
            return seat >= 0 && seat < MaxLobbyMembers ? seat : -1;
        }

        /// <summary>生成供 Rich Presence 与邀请使用的 +connect_lobby 连接串。</summary>
        public static string BuildConnectString(ulong lobbyId)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} {1}", ConnectLobbyArg, lobbyId);
        }

        /// <summary>从 Rich Presence connect 字符串中解析目标大厅 ID。</summary>
        public static bool TryParseConnectString(string? connectString, out ulong lobbyId)
        {
            lobbyId = 0UL;
            if (string.IsNullOrWhiteSpace(connectString)) return false;
            string[] tokens = connectString!.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return TryParseConnectArgs(tokens, out lobbyId);
        }

        /// <summary>从启动命令行参数数组中解析 +connect_lobby 目标大厅 ID。</summary>
        public static bool TryParseConnectArgs(IReadOnlyList<string>? args, out ulong lobbyId)
        {
            lobbyId = 0UL;
            if (args == null) return false;
            for (int i = 0; i < args.Count; i++)
            {
                if (!string.Equals(args[i], ConnectLobbyArg, StringComparison.OrdinalIgnoreCase)) continue;
                if (i + 1 < args.Count &&
                    ulong.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsed) &&
                    parsed != 0UL)
                {
                    lobbyId = parsed;
                    return true;
                }
            }

            return false;
        }

        /// <summary>从指定目录的 steam_appid.txt 读取非零 AppID（不硬编码任何默认值）。</summary>
        public static bool TryReadAppIdFromDirectory(string directoryPath, out uint appId)
        {
            appId = 0U;
            if (string.IsNullOrWhiteSpace(directoryPath)) return false;
            string filePath = Path.Combine(directoryPath, AppIdFileName);
            return TryReadAppIdFromFile(filePath, out appId);
        }

        /// <summary>从指定文件路径读取并校验非零正整数 AppID。</summary>
        public static bool TryReadAppIdFromFile(string filePath, out uint appId)
        {
            appId = 0U;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return false;
            try
            {
                string raw = File.ReadAllText(filePath).Trim();
                if (uint.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsed) && parsed > 0U)
                {
                    appId = parsed;
                    return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }
    }
}
