#nullable enable

using System;

namespace BluffHouse.Core
{
    /// <summary>一张牌。Id 为 0-51 的全局唯一编号，用于网络传输与判重。</summary>
    public readonly struct Card : IEquatable<Card>
    {
        /// <summary>牌面点数。</summary>
        public Rank Rank { get; }

        /// <summary>牌面花色。</summary>
        public Suit Suit { get; }

        /// <summary>全局唯一编号（0-51）。</summary>
        public int Id { get; }

        /// <summary>初始化一张扑克牌实例。</summary>
        /// <param name="rank">点数。</param>
        /// <param name="suit">花色。</param>
        /// <param name="id">唯一编号（0-51）。</param>
        public Card(Rank rank, Suit suit, int id)
        {
            Rank = rank;
            Suit = suit;
            Id = id;
        }

        /// <summary>判断两张牌是否完全一致。</summary>
        public bool Equals(Card other)
        {
            return Id == other.Id && Rank == other.Rank && Suit == other.Suit;
        }

        /// <summary>判断与任意对象是否相等。</summary>
        public override bool Equals(object? obj)
        {
            return obj is Card other && Equals(other);
        }

        /// <summary>返回牌的哈希码。</summary>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Id;
                hash = (hash * 397) ^ (int)Rank;
                hash = (hash * 397) ^ (int)Suit;
                return hash;
            }
        }

        /// <summary>相等运算符。</summary>
        public static bool operator ==(Card left, Card right)
        {
            return left.Equals(right);
        }

        /// <summary>不等运算符。</summary>
        public static bool operator !=(Card left, Card right)
        {
            return !left.Equals(right);
        }

        /// <summary>返回简短牌面表示，形如 "SK"、"H10"、"CA"。</summary>
        public override string ToString()
        {
            string suitPrefix;
            switch (Suit)
            {
                case Suit.Clubs:
                    suitPrefix = "C";
                    break;
                case Suit.Diamonds:
                    suitPrefix = "D";
                    break;
                case Suit.Hearts:
                    suitPrefix = "H";
                    break;
                case Suit.Spades:
                    suitPrefix = "S";
                    break;
                default:
                    suitPrefix = "?";
                    break;
            }

            string rankText;
            switch (Rank)
            {
                case Rank.Ace:
                    rankText = "A";
                    break;
                case Rank.Jack:
                    rankText = "J";
                    break;
                case Rank.Queen:
                    rankText = "Q";
                    break;
                case Rank.King:
                    rankText = "K";
                    break;
                default:
                    rankText = ((int)Rank).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    break;
            }

            return suitPrefix + rankText;
        }
    }
}
