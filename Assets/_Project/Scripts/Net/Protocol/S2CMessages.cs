#nullable enable

using System;

namespace BluffHouse.Net.Protocol
{
    /// <summary>S2C 101: 握手结果单播。</summary>
    public readonly struct HelloAckMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.HelloAck;
        /// <summary>是否允许加入。</summary>
        public bool Ok { get; }
        /// <summary>分配到的座位号。</summary>
        public byte Seat { get; }
        /// <summary>重连令牌。</summary>
        public string Token { get; }
        /// <summary>拒绝原因或本地化键。</summary>
        public string Reason { get; }
        /// <summary>初始化握手响应。</summary>
        public HelloAckMsg(bool ok, byte seat, string token, string reason)
        {
            Ok = ok; Seat = seat; Token = token ?? string.Empty; Reason = reason ?? string.Empty;
        }
    }

    /// <summary>S2C 102: 大厅状态广播。</summary>
    public readonly struct LobbyStateMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.LobbyState;
        /// <summary>当前大厅所有玩家列表。</summary>
        public LobbyPlayerInfo[] Players { get; }
        /// <summary>房主座位号。</summary>
        public byte HostSeat { get; }
        /// <summary>房间码。</summary>
        public string RoomCode { get; }
        /// <summary>初始化大厅状态消息。</summary>
        public LobbyStateMsg(LobbyPlayerInfo[] players, byte hostSeat, string roomCode)
        {
            Players = players ?? Array.Empty<LobbyPlayerInfo>(); HostSeat = hostSeat; RoomCode = roomCode ?? string.Empty;
        }
    }

    /// <summary>S2C 103: 对局开始广播。</summary>
    public readonly struct MatchStartMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.MatchStart;
        /// <summary>对局编号。</summary>
        public int MatchId { get; }
        /// <summary>参战总人数。</summary>
        public byte PlayerCount { get; }
        /// <summary>权威真实人类玩家数（非 Bot 数量，供 FULL_HOUSE 成就判定）。</summary>
        public byte HumanPlayerCount { get; }
        /// <summary>初始化包含权威人类玩家数的对局开始消息。</summary>
        public MatchStartMsg(int matchId, byte playerCount, byte humanPlayerCount)
        {
            MatchId = matchId; PlayerCount = playerCount; HumanPlayerCount = humanPlayerCount;
        }
    }

    /// <summary>S2C 104: 私有手牌下发（严禁广播，仅单播给目标座位）。</summary>
    public readonly struct DealPrivateMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.DealPrivate;
        /// <summary>归属座位号。</summary>
        public byte Seat { get; }
        /// <summary>该座位的私有手牌 Id 列表。</summary>
        public int[] CardIds { get; }
        /// <summary>初始化私有发牌消息。</summary>
        public DealPrivateMsg(byte seat, int[] cardIds) { Seat = seat; CardIds = cardIds ?? Array.Empty<int>(); }
    }

    /// <summary>S2C 105: 回合开始广播。</summary>
    public readonly struct TurnStartMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.TurnStart;
        /// <summary>回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>当前行动座位号。</summary>
        public byte Seat { get; }
        /// <summary>目标声明点数。</summary>
        public byte TargetRank { get; }
        /// <summary>截止时间（Unix 毫秒）。</summary>
        public long DeadlineMs { get; }
        /// <summary>当前轮次绕桌圈数。</summary>
        public byte Lap { get; }
        /// <summary>当前行动者是否允许发起质疑。</summary>
        public bool CanChallenge { get; }
        /// <summary>初始化回合开始消息。</summary>
        public TurnStartMsg(int turnSeq, byte seat, byte targetRank, long deadlineMs, byte lap, bool canChallenge)
        {
            TurnSeq = turnSeq; Seat = seat; TargetRank = targetRank; DeadlineMs = deadlineMs; Lap = lap; CanChallenge = canChallenge;
        }
    }

    /// <summary>S2C 106: 出牌受理广播（严禁携带任何牌面或牌 Id 字段）。</summary>
    public readonly struct PlayAcceptedMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.PlayAccepted;
        /// <summary>对应回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>出牌者座位号。</summary>
        public byte Seat { get; }
        /// <summary>打出的张数。</summary>
        public byte Count { get; }
        /// <summary>声明点数。</summary>
        public byte ClaimRank { get; }
        /// <summary>初始化出牌受理消息。</summary>
        public PlayAcceptedMsg(int turnSeq, byte seat, byte count, byte claimRank)
        {
            TurnSeq = turnSeq; Seat = seat; Count = count; ClaimRank = claimRank;
        }
    }

    /// <summary>S2C 107: 质疑翻牌结算广播。</summary>
    public readonly struct ChallengeResolvedMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.ChallengeResolved;
        /// <summary>质疑者座位号。</summary>
        public byte Challenger { get; }
        /// <summary>被质疑者座位号。</summary>
        public byte Target { get; }
        /// <summary>公开翻开的牌 Id 列表。</summary>
        public int[] CardIds { get; }
        /// <summary>是否抓到撒谎。</summary>
        public bool Lie { get; }
        /// <summary>进入轮盘的败者座位号。</summary>
        public byte LoserSeat { get; }
        /// <summary>初始化质疑结算消息。</summary>
        public ChallengeResolvedMsg(byte challenger, byte target, int[] cardIds, bool lie, byte loserSeat)
        {
            Challenger = challenger; Target = target; CardIds = cardIds ?? Array.Empty<int>(); Lie = lie; LoserSeat = loserSeat;
        }
    }

    /// <summary>S2C 108: 左轮轮盘结果广播。</summary>
    public readonly struct RouletteResultMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.RouletteResult;
        /// <summary>触发本次结算的回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>扣扳机座位号。</summary>
        public byte Seat { get; }
        /// <summary>是否存活。</summary>
        public bool Survived { get; }
        /// <summary>命中弹膛编号。</summary>
        public byte ChamberIndex { get; }
        /// <summary>弹膛总数。</summary>
        public byte Chambers { get; }
        /// <summary>初始化轮盘结果消息。</summary>
        public RouletteResultMsg(int turnSeq, byte seat, bool survived, byte chamberIndex, byte chambers)
        {
            TurnSeq = turnSeq; Seat = seat; Survived = survived; ChamberIndex = chamberIndex; Chambers = chambers;
        }
    }

    /// <summary>S2C 109: 玩家淘汰广播。</summary>
    public readonly struct PlayerEliminatedMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.PlayerEliminated;
        /// <summary>淘汰座位号。</summary>
        public byte Seat { get; }
        /// <summary>淘汰原因（0=中弹，1=掉线超时弃赛）。</summary>
        public byte Reason { get; }
        /// <summary>初始化玩家淘汰消息。</summary>
        public PlayerEliminatedMsg(byte seat, byte reason) { Seat = seat; Reason = reason; }
    }

    /// <summary>S2C 110: 轮次重置广播。</summary>
    public readonly struct RoundResetMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.RoundReset;
        /// <summary>新目标点数。</summary>
        public byte TargetRank { get; }
        /// <summary>新轮次起始座位号。</summary>
        public byte StartSeat { get; }
        /// <summary>四个座位公开剩余手牌数。</summary>
        public byte[] HandCounts { get; }
        /// <summary>初始化轮次重置消息。</summary>
        public RoundResetMsg(byte targetRank, byte startSeat, byte[] handCounts)
        {
            TargetRank = targetRank; StartSeat = startSeat; HandCounts = handCounts ?? new byte[4];
        }
    }

    /// <summary>S2C 111: 对局结束广播。</summary>
    public readonly struct MatchEndedMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.MatchEnded;
        /// <summary>获胜者座位号。</summary>
        public byte WinnerSeat { get; }
        /// <summary>初始化对局结束消息。</summary>
        public MatchEndedMsg(byte winnerSeat) { WinnerSeat = winnerSeat; }
    }

    /// <summary>S2C 112: 校验错误单播。</summary>
    public readonly struct ErrorMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Error;
        /// <summary>出错的回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>错误码字节值。</summary>
        public byte Code { get; }
        /// <summary>错误说明或本地化键。</summary>
        public string Message { get; }
        /// <summary>初始化错误消息。</summary>
        public ErrorMsg(int turnSeq, byte code, string message)
        {
            TurnSeq = turnSeq; Code = code; Message = message ?? string.Empty;
        }
    }

    /// <summary>S2C 115: 向原提交者确认已处理的回合命令，不触发表现。</summary>
    public readonly struct CommandAckMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.CommandAck;
        /// <summary>已确认的命令回合。</summary>
        public int TurnSeq { get; }
        /// <summary>初始化命令确认。</summary>
        public CommandAckMsg(int turnSeq) => TurnSeq = turnSeq;
    }

    /// <summary>S2C 113: 心跳回应。</summary>
    public readonly struct PongMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Pong;
        /// <summary>客户端发送时间戳。</summary>
        public long ClientTimeMs { get; }
        /// <summary>服务端处理时间戳。</summary>
        public long ServerTimeMs { get; }
        /// <summary>初始化心跳回应。</summary>
        public PongMsg(long clientTimeMs, long serverTimeMs) { ClientTimeMs = clientTimeMs; ServerTimeMs = serverTimeMs; }
    }

    /// <summary>S2C 114: 断线重连与定期兜底快照（只含公开状态与本人私有手牌）。</summary>
    public readonly struct SnapshotMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Snapshot;
        /// <summary>当前回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>当前对局阶段。</summary>
        public byte Phase { get; }
        /// <summary>当前目标点数。</summary>
        public byte TargetRank { get; }
        /// <summary>当前行动座位号。</summary>
        public byte ActiveSeat { get; }
        /// <summary>上一手张数。</summary>
        public byte LastPlayCount { get; }
        /// <summary>当前行动者是否可质疑。</summary>
        public bool CanChallenge { get; }
        /// <summary>四个座位公开手牌张数。</summary>
        public byte[] HandCounts { get; }
        /// <summary>四个座位存活标记。</summary>
        public byte[] AliveFlags { get; }
        /// <summary>仅属于接收者本人的手牌 Id 列表。</summary>
        public int[] MyCards { get; }
        /// <summary>上一手出牌座位号（-1 表示本轮尚无上一手）。</summary>
        public sbyte LastPlaySeat { get; }
        /// <summary>当前回合权威截止时间（Unix 毫秒，0 表示暂无）。</summary>
        public long DeadlineMs { get; }

        /// <summary>初始化重连快照消息（向后兼容 9 参构造）。</summary>
        public SnapshotMsg(
            int turnSeq, byte phase, byte targetRank, byte activeSeat, byte lastPlayCount, bool canChallenge,
            byte[] handCounts, byte[] aliveFlags, int[] myCards)
            : this(turnSeq, phase, targetRank, activeSeat, lastPlayCount, canChallenge, handCounts, aliveFlags, myCards, -1, 0L)
        {
        }

        /// <summary>初始化包含上一手座位与权威截止时间的完整重连快照消息。</summary>
        public SnapshotMsg(
            int turnSeq, byte phase, byte targetRank, byte activeSeat, byte lastPlayCount, bool canChallenge,
            byte[] handCounts, byte[] aliveFlags, int[] myCards, sbyte lastPlaySeat, long deadlineMs)
        {
            TurnSeq = turnSeq; Phase = phase; TargetRank = targetRank; ActiveSeat = activeSeat;
            LastPlayCount = lastPlayCount; CanChallenge = canChallenge;
            HandCounts = handCounts ?? new byte[4]; AliveFlags = aliveFlags ?? new byte[4];
            MyCards = myCards ?? Array.Empty<int>();
            LastPlaySeat = lastPlaySeat;
            DeadlineMs = deadlineMs;
        }
    }
}
