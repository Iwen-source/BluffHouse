#nullable enable

using System;

namespace BluffHouse.Net.Protocol
{
    /// <summary>所有网络协议消息的标记接口。</summary>
    public interface INetMessage
    {
        /// <summary>对应的协议消息类型。</summary>
        MessageType Type { get; }
    }

    /// <summary>大厅成员条目只读结构。</summary>
    public readonly struct LobbyPlayerInfo
    {
        /// <summary>座位号（0-3）。</summary>
        public byte Seat { get; }
        /// <summary>清洗后的玩家昵称。</summary>
        public string Name { get; }
        /// <summary>是否已准备。</summary>
        public bool Ready { get; }
        /// <summary>是否在线。</summary>
        public bool Connected { get; }
        /// <summary>真实平台账号 ID（Steam 模式为 64 位 SteamID，直连或 AI 为 0）。</summary>
        public ulong AccountId { get; }
        /// <summary>是否为 AI 托管席位。</summary>
        public bool IsBot { get; }

        /// <summary>初始化大厅成员信息（向后兼容旧 4 参构造）。</summary>
        public LobbyPlayerInfo(byte seat, string name, bool ready, bool connected)
            : this(seat, name, ready, connected, 0UL, false)
        {
        }

        /// <summary>初始化包含真实账号与 AI 标记的大厅成员信息。</summary>
        public LobbyPlayerInfo(byte seat, string name, bool ready, bool connected, ulong accountId, bool isBot)
        {
            Seat = seat;
            Name = name ?? string.Empty;
            Ready = ready;
            Connected = connected;
            AccountId = accountId;
            IsBot = isBot;
        }
    }

    /// <summary>C2S 1: 握手消息。</summary>
    public readonly struct HelloMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Hello;
        /// <summary>客户端协议版本。</summary>
        public int ProtocolVersion { get; }
        /// <summary>平台账号唯一 ID。</summary>
        public ulong SteamId { get; }
        /// <summary>玩家昵称（最长 32 字符）。</summary>
        public string Nickname { get; }
        /// <summary>初始化握手消息。</summary>
        public HelloMsg(int protocolVersion, ulong steamId, string nickname)
        {
            ProtocolVersion = protocolVersion; SteamId = steamId; Nickname = nickname ?? string.Empty;
        }
    }

    /// <summary>C2S 2: 设置大厅准备状态。</summary>
    public readonly struct SetReadyMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.SetReady;
        /// <summary>是否已准备。</summary>
        public bool Ready { get; }
        /// <summary>初始化准备消息。</summary>
        public SetReadyMsg(bool ready) { Ready = ready; }
    }

    /// <summary>C2S 3: 房主开始对局请求。</summary>
    public readonly struct StartMatchMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.StartMatch;
        /// <summary>规则配置编号。</summary>
        public byte ConfigId { get; }
        /// <summary>初始化开始对局消息。</summary>
        public StartMatchMsg(byte configId) { ConfigId = configId; }
    }

    /// <summary>C2S 4: 出牌意图。</summary>
    public readonly struct PlayCardsMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.PlayCards;
        /// <summary>目标回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>声称的出牌座位号（服务端强制校验防冒充）。</summary>
        public byte Seat { get; }
        /// <summary>要打出的牌 Id 列表。</summary>
        public int[] CardIds { get; }
        /// <summary>初始化出牌消息。</summary>
        public PlayCardsMsg(int turnSeq, byte seat, int[] cardIds)
        {
            TurnSeq = turnSeq; Seat = seat; CardIds = cardIds ?? Array.Empty<int>();
        }
    }

    /// <summary>C2S 5: 质疑意图。</summary>
    public readonly struct ChallengeMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Challenge;
        /// <summary>目标回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>声称的质疑发起座位号。</summary>
        public byte Seat { get; }
        /// <summary>被质疑的上一手座位号。</summary>
        public byte TargetSeat { get; }
        /// <summary>初始化质疑消息。</summary>
        public ChallengeMsg(int turnSeq, byte seat, byte targetSeat)
        {
            TurnSeq = turnSeq; Seat = seat; TargetSeat = targetSeat;
        }
    }

    /// <summary>C2S 6: 过牌意图。</summary>
    public readonly struct PassMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Pass;
        /// <summary>目标回合序号。</summary>
        public int TurnSeq { get; }
        /// <summary>声称的过牌座位号。</summary>
        public byte Seat { get; }
        /// <summary>初始化过牌消息。</summary>
        public PassMsg(int turnSeq, byte seat) { TurnSeq = turnSeq; Seat = seat; }
    }

    /// <summary>C2S 7: 表情或快捷语。</summary>
    public readonly struct EmoteMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Emote;
        /// <summary>表情或快捷语编号。</summary>
        public byte EmoteId { get; }
        /// <summary>初始化表情消息。</summary>
        public EmoteMsg(byte emoteId) { EmoteId = emoteId; }
    }

    /// <summary>C2S 8: 断线重连请求。</summary>
    public readonly struct ReconnectMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.Reconnect;
        /// <summary>服务端签发的重连令牌。</summary>
        public string Token { get; }
        /// <summary>客户端协议版本。</summary>
        public int ProtocolVersion { get; }
        /// <summary>客户端已收到的最后事件序号。</summary>
        public int LastEventSeq { get; }
        /// <summary>初始化重连消息。</summary>
        public ReconnectMsg(string token, int protocolVersion, int lastEventSeq)
        {
            Token = token ?? string.Empty;
            ProtocolVersion = protocolVersion;
            LastEventSeq = lastEventSeq;
        }
    }

    /// <summary>C2S 9: 房主踢出座位请求。</summary>
    public readonly struct KickPlayerMsg : INetMessage
    {
        /// <summary>消息类型。</summary>
        public MessageType Type => MessageType.KickPlayer;
        /// <summary>目标座位号。</summary>
        public byte TargetSeat { get; }
        /// <summary>初始化踢人消息。</summary>
        public KickPlayerMsg(byte targetSeat) { TargetSeat = targetSeat; }
    }
}
