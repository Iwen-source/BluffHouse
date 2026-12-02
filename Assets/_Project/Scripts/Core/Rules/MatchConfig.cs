#nullable enable

namespace BluffHouse.Core
{
    /// <summary>对局规则参数配置，避免平衡参数散落在代码逻辑中。</summary>
    public sealed class MatchConfig
    {
        /// <summary>玩家人数（2-4，默认 4）。</summary>
        public int PlayerCount { get; set; } = 4;

        /// <summary>每轮起始/补满手牌张数（默认 5）。</summary>
        public int StartingHand { get; set; } = 5;

        /// <summary>单次出牌上限张数（默认 3）。</summary>
        public int MaxCardsPerPlay { get; set; } = 3;

        /// <summary>单回合限时秒数（默认 25）。</summary>
        public int TurnSeconds { get; set; } = 25;

        /// <summary>左轮弹膛总数（默认 6）。</summary>
        public int Chambers { get; set; } = 6;

        /// <summary>左轮实弹数（默认 1）。</summary>
        public int Bullets { get; set; } = 1;

        /// <summary>单轮最大绕桌圈数（默认 2）。</summary>
        public int MaxLaps { get; set; } = 2;
    }
}
