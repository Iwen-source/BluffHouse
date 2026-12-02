#nullable enable

using System;

namespace BluffHouse.Core
{
    /// <summary>出牌命令：指定回合序号、出牌座位与打出的牌 Id 列表。</summary>
    public readonly struct PlayCardsCommand
    {
        /// <summary>目标回合序号。</summary>
        public int TurnSeq { get; }

        /// <summary>发起出牌的玩家座位号。</summary>
        public int Seat { get; }

        /// <summary>要打出的牌唯一编号数组。</summary>
        public int[] CardIds { get; }

        /// <summary>初始化出牌命令。</summary>
        /// <param name="turnSeq">回合序号。</param>
        /// <param name="seat">座位号。</param>
        /// <param name="cardIds">要打出的牌 Id 数组。</param>
        public PlayCardsCommand(int turnSeq, int seat, int[] cardIds)
        {
            TurnSeq = turnSeq;
            Seat = seat;
            CardIds = cardIds ?? Array.Empty<int>();
        }
    }

    /// <summary>质疑命令：质疑上一手出牌者在撒谎。</summary>
    public readonly struct ChallengeCommand
    {
        /// <summary>目标回合序号。</summary>
        public int TurnSeq { get; }

        /// <summary>发起质疑的玩家座位号。</summary>
        public int Seat { get; }

        /// <summary>初始化质疑命令。</summary>
        /// <param name="turnSeq">回合序号。</param>
        /// <param name="seat">座位号。</param>
        public ChallengeCommand(int turnSeq, int seat)
        {
            TurnSeq = turnSeq;
            Seat = seat;
        }
    }

    /// <summary>过牌命令：仅当手牌为空且轮到自己时合法。</summary>
    public readonly struct PassCommand
    {
        /// <summary>目标回合序号。</summary>
        public int TurnSeq { get; }

        /// <summary>发起过牌的玩家座位号。</summary>
        public int Seat { get; }

        /// <summary>初始化过牌命令。</summary>
        /// <param name="turnSeq">回合序号。</param>
        /// <param name="seat">座位号。</param>
        public PassCommand(int turnSeq, int seat)
        {
            TurnSeq = turnSeq;
            Seat = seat;
        }
    }
}
