#nullable enable

namespace BluffHouse.Net.Protocol
{
    /// <summary>网络协议消息类型标识（1-99 为 C2S 上行，101-199 为 S2C 下行）。</summary>
    public enum MessageType : byte
    {
        /// <summary>C2S 握手消息。</summary>
        Hello = 1,

        /// <summary>C2S 大厅准备状态切换。</summary>
        SetReady = 2,

        /// <summary>C2S 房主请求开始对局。</summary>
        StartMatch = 3,

        /// <summary>C2S 出牌意图。</summary>
        PlayCards = 4,

        /// <summary>C2S 质疑上一手意图。</summary>
        Challenge = 5,

        /// <summary>C2S 过牌意图。</summary>
        Pass = 6,

        /// <summary>C2S 表情或快捷语。</summary>
        Emote = 7,

        /// <summary>C2S 断线重连请求。</summary>
        Reconnect = 8,

        /// <summary>C2S 房主踢出指定座位。</summary>
        KickPlayer = 9,

        /// <summary>S2C 握手响应。</summary>
        HelloAck = 101,

        /// <summary>S2C 大厅座位与准备状态同步。</summary>
        LobbyState = 102,

        /// <summary>S2C 对局开始通知。</summary>
        MatchStart = 103,

        /// <summary>S2C 私有发牌消息（严禁广播，只单播给对应座位）。</summary>
        DealPrivate = 104,

        /// <summary>S2C 回合开始通知。</summary>
        TurnStart = 105,

        /// <summary>S2C 出牌受理广播（严禁包含牌面信息）。</summary>
        PlayAccepted = 106,

        /// <summary>S2C 质疑翻牌结算广播。</summary>
        ChallengeResolved = 107,

        /// <summary>S2C 俄罗斯轮盘结果广播。</summary>
        RouletteResult = 108,

        /// <summary>S2C 玩家淘汰广播。</summary>
        PlayerEliminated = 109,

        /// <summary>S2C 轮次重置广播。</summary>
        RoundReset = 110,

        /// <summary>S2C 对局结束广播。</summary>
        MatchEnded = 111,

        /// <summary>S2C 错误提示单播。</summary>
        Error = 112,

        /// <summary>S2C 心跳延迟回应。</summary>
        Pong = 113,

        /// <summary>S2C 断线重连与状态兜底快照（含公开信息与本人私有手牌）。</summary>
        Snapshot = 114,

        /// <summary>S2C 已接受命令的重传确认单播。</summary>
        CommandAck = 115
    }
}
