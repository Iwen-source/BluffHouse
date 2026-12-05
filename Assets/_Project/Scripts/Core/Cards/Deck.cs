#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>标准 52 张扑克牌牌堆，支持确定性洗牌与弃牌堆自动洗回。</summary>
    public sealed class Deck
    {
        private readonly Func<int, int> _next;
        private readonly List<Card> _drawPile;
        private readonly List<Card> _discardPile;

        /// <summary>构造标准 52 张牌堆并使用指定随机数生成器洗牌。</summary>
        /// <param name="rng">确定性随机数生成器。</param>
        public Deck(DeterministicRng rng) : this((rng ?? throw new ArgumentNullException(nameof(rng))).Next)
        {
        }

        internal Deck(Func<int, int> next)
        {
            _next = next;
            _drawPile = new List<Card>(52);
            _discardPile = new List<Card>(52);

            int id = 0;
            for (int suitIndex = 0; suitIndex < 4; suitIndex++)
            {
                Suit suit = (Suit)suitIndex;
                for (int rankValue = 1; rankValue <= 13; rankValue++)
                {
                    _drawPile.Add(new Card((Rank)rankValue, suit, id));
                    id++;
                }
            }

            DeterministicRng.Shuffle(_drawPile, _next);
        }

        /// <summary>当前抽牌堆剩余张数。</summary>
        public int DrawCount
        {
            get { return _drawPile.Count; }
        }

        /// <summary>当前弃牌堆张数。</summary>
        public int DiscardCount
        {
            get { return _discardPile.Count; }
        }

        /// <summary>从抽牌堆顶抽出一张牌；牌堆空时自动将弃牌堆洗回；均空则抛出异常。</summary>
        public Card Draw()
        {
            if (_drawPile.Count == 0)
            {
                if (_discardPile.Count == 0)
                {
                    throw new InvalidOperationException("抽牌堆与弃牌堆均已为空，无法继续抽牌。");
                }

                ResetAndShuffle();
            }

            int lastIndex = _drawPile.Count - 1;
            Card card = _drawPile[lastIndex];
            _drawPile.RemoveAt(lastIndex);
            return card;
        }

        /// <summary>将指定牌序列放入弃牌堆。</summary>
        /// <param name="cards">待弃置的牌集合。</param>
        public void Discard(IEnumerable<Card> cards)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            foreach (Card card in cards)
            {
                _discardPile.Add(card);
            }
        }

        /// <summary>将弃牌堆全部牌合并回抽牌堆并确定性洗牌。</summary>
        public void ResetAndShuffle()
        {
            if (_discardPile.Count > 0)
            {
                _drawPile.AddRange(_discardPile);
                _discardPile.Clear();
            }

            DeterministicRng.Shuffle(_drawPile, _next);
        }
    }
}
