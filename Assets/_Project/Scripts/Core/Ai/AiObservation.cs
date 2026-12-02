#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core.Ai
{
    /// <summary>AI 能看到的信息。严禁包含他人手牌或牌堆顺序。</summary>
    public readonly struct AiObservation
    {
        private readonly int[] _remainingHandCounts;

        /// <summary>AI 自身座位号。</summary>
        public int MySeat { get; }

        /// <summary>AI 自己的当前手牌。</summary>
        public IReadOnlyList<Card> MyHand { get; }

        /// <summary>本轮声明目标点数。</summary>
        public Rank TargetRank { get; }

        /// <summary>上一手打出的张数（不知道牌面；无上一手时为 0）。</summary>
        public int LastPlayCount { get; }

        /// <summary>上一手出牌者座位号（无上一手时为 -1）。</summary>
        public int LastPlaySeat { get; }

        /// <summary>当前场上存活玩家总数。</summary>
        public int AliveCount { get; }

        /// <summary>当前轮次绕桌圈数。</summary>
        public int Lap { get; }

        /// <summary>初始化 AI 观测视图。</summary>
        public AiObservation(
            int mySeat,
            IReadOnlyList<Card> myHand,
            Rank targetRank,
            int lastPlayCount,
            int lastPlaySeat,
            int aliveCount,
            int lap,
            int[] remainingHandCounts)
        {
            MySeat = mySeat;
            MyHand = myHand ?? Array.Empty<Card>();
            TargetRank = targetRank;
            LastPlayCount = lastPlayCount;
            LastPlaySeat = lastPlaySeat;
            AliveCount = aliveCount;
            Lap = lap;
            _remainingHandCounts = remainingHandCounts != null ? (int[])remainingHandCounts.Clone() : Array.Empty<int>();
        }

        /// <summary>查询指定座位的公开剩余手牌张数。</summary>
        /// <param name="seat">玩家座位号。</param>
        public int RemainingHandCountOf(int seat)
        {
            if (seat < 0 || seat >= _remainingHandCounts.Length)
            {
                return 0;
            }

            return _remainingHandCounts[seat];
        }
    }
}
