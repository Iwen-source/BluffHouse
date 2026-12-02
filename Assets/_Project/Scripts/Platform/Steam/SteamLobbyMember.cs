#nullable enable

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam 大厅成员只读快照。</summary>
    public readonly struct SteamLobbyMember
    {
        /// <summary>成员 64 位 SteamID。</summary>
        public ulong SteamId { get; }

        /// <summary>Steam 昵称。</summary>
        public string Name { get; }

        /// <summary>大厅分配的座位号（0..3，未分配时为 -1）。</summary>
        public int Seat { get; }

        /// <summary>成员是否已准备。</summary>
        public bool IsReady { get; }

        /// <summary>成员是否为当前房主。</summary>
        public bool IsHost { get; }

        /// <summary>初始化 Steam 大厅成员快照。</summary>
        public SteamLobbyMember(ulong steamId, string name, int seat, bool isReady, bool isHost)
        {
            SteamId = steamId;
            Name = name ?? string.Empty;
            Seat = seat;
            IsReady = isReady;
            IsHost = isHost;
        }
    }

    /// <summary>Steam 大厅发现结果只读条目。</summary>
    public readonly struct SteamLobbySummary
    {
        /// <summary>大厅 64 位 ID。</summary>
        public ulong LobbyId { get; }
        /// <summary>房主 64 位 SteamID。</summary>
        public ulong HostSteamId { get; }
        /// <summary>当前成员人数。</summary>
        public int MemberCount { get; }
        /// <summary>最大人数。</summary>
        public int MaxMembers { get; }

        /// <summary>初始化大厅摘要条目。</summary>
        public SteamLobbySummary(ulong lobbyId, ulong hostSteamId, int memberCount, int maxMembers)
        {
            LobbyId = lobbyId;
            HostSteamId = hostSteamId;
            MemberCount = memberCount;
            MaxMembers = maxMembers;
        }
    }
}
