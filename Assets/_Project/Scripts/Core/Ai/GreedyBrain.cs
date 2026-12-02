#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core.Ai
{
    /// <summary>贪心普通难度大脑：优先全真打空或出多张真牌，无真牌时高概率质疑或小张撒谎。</summary>
    public sealed class GreedyBrain : IAiBrain
    {
        private readonly DeterministicRng _rng;

        /// <summary>初始化贪心策略大脑。</summary>
        /// <param name="rng">确定性随机数生成器。</param>
        public GreedyBrain(DeterministicRng rng)
        {
            _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        }

        /// <summary>按固定优先级做出可解释决策。</summary>
        public AiDecision Decide(AiObservation observation)
        {
            IReadOnlyList<Card> hand = observation.MyHand;
            if (hand.Count == 0)
            {
                return new AiDecision(AiAction.Pass, null, "手牌为空，执行过牌。");
            }

            List<int> trueIds = new List<int>(hand.Count);
            List<int> falseIds = new List<int>(hand.Count);
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].Rank == observation.TargetRank)
                {
                    trueIds.Add(hand[i].Id);
                }
                else
                {
                    falseIds.Add(hand[i].Id);
                }
            }

            // 1. 能一次打空手牌且全真 -> 直接打空
            if (hand.Count <= 3 && trueIds.Count == hand.Count)
            {
                return new AiDecision(AiAction.Play, trueIds.ToArray(), "全部手牌为真牌，一次打空。");
            }

            // 2. 手上有 >=2 张真牌 -> 出真牌（最多 3 张）
            if (trueIds.Count >= 2)
            {
                int count = Math.Min(3, trueIds.Count);
                int[] chosen = new int[count];
                for (int i = 0; i < count; i++)
                {
                    chosen[i] = trueIds[i];
                }

                return new AiDecision(AiAction.Play, chosen, "持有至少两张真牌，诚实打出。");
            }

            // 3. 无真牌且上家出牌张数 <= 2 -> 60% 质疑
            bool canChallenge = observation.LastPlayCount > 0 && observation.LastPlaySeat >= 0 && observation.LastPlaySeat != observation.MySeat;
            if (trueIds.Count == 0 && canChallenge && observation.LastPlayCount <= 2 && _rng.Next(100) < 60)
            {
                return new AiDecision(AiAction.Challenge, null, "手中无真牌且上家出牌不多，按 60% 概率质疑。");
            }

            // 4. 若有 1 张真牌则出真牌，否则撒谎出 1 张假牌
            if (trueIds.Count == 1)
            {
                return new AiDecision(AiAction.Play, new[] { trueIds[0] }, "打出手上唯一真牌。");
            }

            int bluffIndex = _rng.Next(falseIds.Count);
            return new AiDecision(AiAction.Play, new[] { falseIds[bluffIndex] }, "无真牌且放弃质疑，撒谎打出 1 张。");
        }
    }
}
