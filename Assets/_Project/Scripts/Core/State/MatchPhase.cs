#nullable enable

namespace BluffHouse.Core
{
    /// <summary>对局状态机阶段枚举。</summary>
    public enum MatchPhase
    {
        /// <summary>大厅等待开局阶段。</summary>
        Lobby = 0,

        /// <summary>初始发牌阶段。</summary>
        Dealing = 1,

        /// <summary>等待当前玩家行动（出牌/质疑/过牌）。</summary>
        AwaitingPlay = 2,

        /// <summary>质疑翻牌结算阶段。</summary>
        Resolving = 3,

        /// <summary>俄罗斯轮盘判定阶段。</summary>
        Roulette = 4,

        /// <summary>轮次重置补牌阶段。</summary>
        RoundReset = 5,

        /// <summary>对局已结束阶段。</summary>
        Ended = 6
    }
}
