#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core.Ai
{
    /// <summary>随机基线大脑：有上一手时 30% 概率质疑，否则随机打出 1-3 张牌。</summary>
    public sealed class RandomBrain : IAiBrain
    {
        private readonly DeterministicRng _rng;

        /// <summary>初始化随机基线大脑。</summary>
        /// <param name="rng">确定性随机数生成器。</param>
        public RandomBrain(DeterministicRng rng)
        {
            _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        }

        /// <summary>执行随机合法决策。</summary>
        public AiDecision Decide(AiObservation observation)
        {
            bool canChallenge = observation.LastPlayCount > 0 && observation.LastPlaySeat >= 0 && observation.LastPlaySeat != observation.MySeat;
            if (canChallenge && _rng.Next(100) < 30)
            {
                return new AiDecision(AiAction.Challenge, null, "随机基线触发 30% 质疑。");
            }

            if (observation.MyHand.Count == 0)
            {
                return new AiDecision(AiAction.Pass, null, "手牌为空，执行过牌。");
            }

            int maxPlay = Math.Min(3, observation.MyHand.Count);
            int playCount = _rng.Next(maxPlay) + 1;
            List<int> pool = new List<int>(observation.MyHand.Count);
            for (int i = 0; i < observation.MyHand.Count; i++)
            {
                pool.Add(observation.MyHand[i].Id);
            }

            _rng.Shuffle(pool);
            int[] chosen = new int[playCount];
            for (int i = 0; i < playCount; i++)
            {
                chosen[i] = pool[i];
            }

            return new AiDecision(AiAction.Play, chosen, "随机基线打出 " + playCount + " 张牌。");
        }
    }
}
