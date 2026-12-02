#nullable enable

namespace BluffHouse.Core
{
    /// <summary>当前行动回合上下文。</summary>
    public readonly struct TurnContext
    {
        /// <summary>单调递增的回合序号。</summary>
        public int TurnSeq { get; }

        /// <summary>当前行动玩家座位号。</summary>
        public int Seat { get; }

        /// <summary>本轮声明目标点数。</summary>
        public Rank TargetRank { get; }

        /// <summary>当前回合截止时间（Unix 毫秒）。</summary>
        public long DeadlineUnixMs { get; }

        /// <summary>当前轮次绕桌圈数（从 1 开始）。</summary>
        public int Lap { get; }

        /// <summary>初始化回合上下文。</summary>
        public TurnContext(int turnSeq, int seat, Rank targetRank, long deadlineUnixMs, int lap)
        {
            TurnSeq = turnSeq;
            Seat = seat;
            TargetRank = targetRank;
            DeadlineUnixMs = deadlineUnixMs;
            Lap = lap;
        }
    }
}
