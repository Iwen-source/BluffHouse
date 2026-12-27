#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using BluffHouse.Core;
using BluffHouse.Net.Protocol;

namespace BluffHouse.Net.Server
{
    /// <summary>服务端单个座位注册信息。</summary>
    public sealed class SeatRegistration
    {
        /// <summary>座位号（0-3）。</summary>
        public int Seat { get; }
        /// <summary>当前绑定的传输连接编号（-1 表示已掉线或由本地 AI 填充）。</summary>
        public int ConnectionId { get; internal set; }
        /// <summary>账号 ID。</summary>
        public ulong SteamId { get; }
        /// <summary>清洗后的玩家昵称。</summary>
        public string Name { get; }
        /// <summary>服务端签发的重连令牌。</summary>
        public string ReconnectToken { get; }
        /// <summary>大厅准备状态。</summary>
        public bool IsReady { get; internal set; }
        /// <summary>当前是否在线。</summary>
        public bool IsConnected { get; internal set; }
        /// <summary>掉线时刻的逻辑毫秒时间戳（在线时为 -1）。</summary>
        public long DisconnectedAtMs { get; internal set; }
        /// <summary>是否为大厅本地填充的纯 AI 座位。</summary>
        public bool IsBot { get; }

        /// <summary>初始化座位注册记录。</summary>
        public SeatRegistration(int seat, int connectionId, ulong steamId, string name, string token, bool isBot)
        {
            Seat = seat;
            ConnectionId = connectionId;
            SteamId = steamId;
            Name = name;
            ReconnectToken = token;
            IsReady = isBot;
            IsConnected = !isBot;
            DisconnectedAtMs = -1;
            IsBot = isBot;
        }
    }

    /// <summary>服务端客户端注册表：管理 seat 与 connection 映射、重连令牌与防重复加入。</summary>
    public sealed class ClientRegistry
    {
        /// <summary>最大座位数。</summary>
        public const int MaxSeats = 4;

        private readonly SeatRegistration?[] _seats = new SeatRegistration?[MaxSeats];
        private readonly Dictionary<int, int> _connToSeat = new Dictionary<int, int>();
        private readonly Dictionary<string, int> _tokenToSeat = new Dictionary<string, int>();

        /// <summary>当前房主座位号（无玩家时为 -1）。</summary>
        public int HostSeat { get; private set; } = -1;

        /// <summary>初始化客户端注册表。</summary>
        public ClientRegistry(DeterministicRng rng)
        {
            // rng 参数保留兼容既有调用；令牌已改用密码学随机源，不再消费确定性序列。
            if (rng == null) throw new ArgumentNullException(nameof(rng));
        }

        /// <summary>尝试为新连接分配最小空闲座位；若同一账号重复加入则标出需踢掉的旧连接。</summary>
        public bool TryRegister(
            int connectionId,
            ulong steamId,
            string rawNickname,
            out SeatRegistration? registration,
            out int kickedOldConnectionId,
            out string rejectReason)
        {
            kickedOldConnectionId = -1;
            registration = null;
            rejectReason = string.Empty;

            if (steamId != 0UL)
            {
                for (int i = 0; i < MaxSeats; i++)
                {
                    SeatRegistration? existing = _seats[i];
                    if (existing != null && Core.ProtocolVersion.ShouldKickExistingOnDuplicateJoin(existing.SteamId, steamId))
                    {
                        kickedOldConnectionId = existing.ConnectionId;
                        if (existing.ConnectionId >= 0) _connToSeat.Remove(existing.ConnectionId);
                        existing.ConnectionId = connectionId;
                        existing.IsConnected = true;
                        existing.DisconnectedAtMs = -1;
                        _connToSeat[connectionId] = existing.Seat;
                        registration = existing;
                        return true;
                    }
                }
            }

            int freeSeat = FindSmallestFreeSeat();
            if (freeSeat < 0)
            {
                rejectReason = "room_full";
                return false;
            }

            string cleanName = NameSanitizer.Sanitize(rawNickname);
            string token = GenerateToken(freeSeat);
            SeatRegistration created = new SeatRegistration(freeSeat, connectionId, steamId, cleanName, token, false);
            _seats[freeSeat] = created;
            _connToSeat[connectionId] = freeSeat;
            _tokenToSeat[token] = freeSeat;
            if (HostSeat < 0) HostSeat = freeSeat;

            registration = created;
            return true;
        }

        /// <summary>凭令牌在宽限期内恢复连接，首次发现超期时作废令牌。</summary>
        public bool TryReconnect(int newConnectionId, string token, long nowMs, long graceMs,
            out SeatRegistration? registration, out bool expired)
        {
            registration = null;
            expired = false;
            if (string.IsNullOrEmpty(token) || !_tokenToSeat.TryGetValue(token, out int seat))
            {
                return false;
            }

            SeatRegistration? reg = _seats[seat];
            if (reg == null || reg.IsBot) return false;

            if (reg.DisconnectedAtMs >= 0L && nowMs - reg.DisconnectedAtMs > graceMs)
            {
                _tokenToSeat.Remove(token);
                expired = true;
                return false;
            }

            if (reg.ConnectionId >= 0) _connToSeat.Remove(reg.ConnectionId);
            reg.ConnectionId = newConnectionId;
            reg.IsConnected = true;
            reg.DisconnectedAtMs = -1;
            _connToSeat[newConnectionId] = seat;
            registration = reg;
            return true;
        }

        /// <summary>在指定空闲座位添加本地托管机器人（供单人体验大厅快速补齐人数）。</summary>
        public bool TryAddBot(string name, out SeatRegistration? reg)
        {
            reg = null;
            int freeSeat = FindSmallestFreeSeat();
            if (freeSeat < 0) return false;

            string token = GenerateToken(freeSeat);
            reg = new SeatRegistration(freeSeat, -1, 0UL, NameSanitizer.Sanitize(name), token, true);
            _seats[freeSeat] = reg;
            return true;
        }

        /// <summary>处理连接断开：大厅阶段直接释放座位，对局阶段保留座位并记录断线时间戳。</summary>
        public SeatRegistration? HandleDisconnect(int connectionId, bool matchInProgress, long nowMs)
        {
            if (!_connToSeat.TryGetValue(connectionId, out int seat)) return null;
            _connToSeat.Remove(connectionId);

            SeatRegistration? reg = _seats[seat];
            if (reg == null) return null;

            reg.ConnectionId = -1;
            reg.IsConnected = false;
            reg.DisconnectedAtMs = nowMs;

            if (!matchInProgress)
            {
                RemoveSeat(seat);
            }

            return reg;
        }

        /// <summary>移除指定座位（大厅踢人或离开）。</summary>
        public int RemoveSeat(int seat)
        {
            if (seat < 0 || seat >= MaxSeats) return -1;
            SeatRegistration? reg = _seats[seat];
            if (reg == null) return -1;

            int oldConn = reg.ConnectionId;
            if (oldConn >= 0) _connToSeat.Remove(oldConn);
            _tokenToSeat.Remove(reg.ReconnectToken);
            _seats[seat] = null;

            if (HostSeat == seat)
            {
                // 房主离开大厅后由剩余座位中最小者接任，避免房间无人能开局/踢人；
                // 仅当房间已空时才无房主。对局中房主离开的解散规则在 MatchServer 处理。
                HostSeat = -1;
                for (int i = 0; i < MaxSeats; i++)
                {
                    if (_seats[i] != null)
                    {
                        HostSeat = i;
                        break;
                    }
                }
            }

            return oldConn;
        }

        /// <summary>根据连接编号反查真实座位号。</summary>
        public bool TryGetSeatByConnection(int connectionId, out int seat)
        {
            return _connToSeat.TryGetValue(connectionId, out seat);
        }

        /// <summary>根据座位号获取注册信息。</summary>
        public SeatRegistration? GetSeat(int seat)
        {
            return seat >= 0 && seat < MaxSeats ? _seats[seat] : null;
        }

        /// <summary>获取当前占用座位的玩家总数。</summary>
        public int OccupiedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxSeats; i++)
                {
                    if (_seats[i] != null) count++;
                }

                return count;
            }
        }

        /// <summary>构建大厅成员广播数组。</summary>
        public LobbyPlayerInfo[] BuildLobbySnapshot()
        {
            List<LobbyPlayerInfo> list = new List<LobbyPlayerInfo>(MaxSeats);
            for (int i = 0; i < MaxSeats; i++)
            {
                SeatRegistration? reg = _seats[i];
                if (reg != null)
                {
                    list.Add(new LobbyPlayerInfo((byte)reg.Seat, reg.Name, reg.IsReady, reg.IsConnected, reg.SteamId, reg.IsBot));
                }
            }

            return list.ToArray();
        }

        /// <summary>获取当前所有已占用座位的昵称数组（按 0..Occupied-1 紧凑排列，返回座位映射）。</summary>
        public List<SeatRegistration> GetOccupiedOrdered()
        {
            List<SeatRegistration> list = new List<SeatRegistration>(MaxSeats);
            for (int i = 0; i < MaxSeats; i++)
            {
                if (_seats[i] != null) list.Add(_seats[i]!);
            }

            return list;
        }

        private int FindSmallestFreeSeat()
        {
            for (int i = 0; i < MaxSeats; i++)
            {
                if (_seats[i] == null) return i;
            }

            return -1;
        }

        private string GenerateToken(int seat)
        {
            // 重连令牌是座位接管凭证，必须用密码学随机源，不能用可预测的确定性 RNG 序列。
            byte[] bytes = new byte[16];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "BH{0}_{1}",
                seat,
                BitConverter.ToString(bytes).Replace("-", string.Empty));
        }
    }
}
