#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>牌堆与确定性洗牌单元测试。</summary>
    public sealed class DeckTests
    {
        /// <summary>验证新牌堆包含 52 张全局唯一编号（0-51）的扑克牌。</summary>
        [Test]
        public void Deck_Should_Have_52_Unique_Cards()
        {
            Deck deck = new Deck(new DeterministicRng(12345));
            Assert.AreEqual(52, deck.DrawCount);
            Assert.AreEqual(0, deck.DiscardCount);

            HashSet<int> ids = new HashSet<int>();
            for (int i = 0; i < 52; i++)
            {
                Card card = deck.Draw();
                Assert.IsTrue(card.Id >= 0 && card.Id < 52, "牌编号应在 0-51 范围内。");
                Assert.IsTrue(ids.Add(card.Id), "牌堆中出现重复牌编号。");
            }

            Assert.AreEqual(52, ids.Count);
            Assert.AreEqual(0, deck.DrawCount);
        }

        /// <summary>验证相同随机种子洗出的 52 张牌顺序完全一致。</summary>
        [Test]
        public void Deck_Should_Be_Deterministic_For_Same_Seed()
        {
            Deck deckA = new Deck(new DeterministicRng(2026));
            Deck deckB = new Deck(new DeterministicRng(2026));

            for (int i = 0; i < 52; i++)
            {
                Assert.AreEqual(deckA.Draw(), deckB.Draw());
            }
        }

        /// <summary>验证不同随机种子洗出的牌堆顺序存在差异。</summary>
        [Test]
        public void Deck_Should_Differ_For_Different_Seeds()
        {
            Deck deckA = new Deck(new DeterministicRng(100));
            Deck deckB = new Deck(new DeterministicRng(200));

            bool anyDifference = false;
            for (int i = 0; i < 52; i++)
            {
                if (deckA.Draw() != deckB.Draw())
                {
                    anyDifference = true;
                    break;
                }
            }

            Assert.IsTrue(anyDifference, "不同种子应洗出不同的牌序。");
        }
    }
}
