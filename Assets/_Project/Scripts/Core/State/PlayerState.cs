#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>单个座位的玩家运行时状态（外部仅可读，变更由状态机控制）。</summary>
    public sealed class PlayerState
    {
        private readonly List<Card> _hand;

        /// <summary>玩家座位号（0..PlayerCount-1）。</summary>
        public int Seat { get; }

        /// <summary>玩家昵称。</summary>
        public string Name { get; }

        /// <summary>当前手牌只读视图。</summary>
        public IReadOnlyList<Card> Hand
        {
            get { return _hand; }
        }

        /// <summary>玩家是否仍存活。</summary>
        public bool IsAlive { get; private set; }

        /// <summary>玩家当前连接状态。</summary>
        public bool IsConnected { get; private set; }

        /// <summary>初始化玩家状态。</summary>
        /// <param name="seat">座位号。</param>
        /// <param name="name">昵称。</param>
        public PlayerState(int seat, string name)
        {
            Seat = seat;
            Name = name ?? string.Empty;
            _hand = new List<Card>(8);
            IsAlive = true;
            IsConnected = true;
        }

        internal void AddCard(Card card)
        {
            _hand.Add(card);
        }

        internal bool TryRemoveCardById(int cardId, out Card removed)
        {
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_hand[i].Id == cardId)
                {
                    removed = _hand[i];
                    _hand.RemoveAt(i);
                    return true;
                }
            }

            removed = default(Card);
            return false;
        }

        internal List<Card> ClearHand()
        {
            List<Card> copy = new List<Card>(_hand);
            _hand.Clear();
            return copy;
        }

        internal void Eliminate()
        {
            IsAlive = false;
        }

        internal void SetConnected(bool connected)
        {
            IsConnected = connected;
        }
    }
}
