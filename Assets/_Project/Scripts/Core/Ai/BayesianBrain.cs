#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;

namespace BluffHouse.Core.Ai
{
    /// <summary>贝叶斯高难度大脑：维护对手先验撒谎率（初值 0.45），结合出牌张数更新后验概率做可解释决策。</summary>
    public sealed class BayesianBrain : IAiBrain
    {
        private const double PriorAlpha = 4.5;
        private const double PriorBeta = 5.5;
        private const double ChallengeThreshold = 0.55;

        private readonly DeterministicRng _rng;
        private readonly Dictionary<int, double> _lieAlphas = new Dictionary<int, double>();
        private readonly Dictionary<int, double> _honestBetas = new Dictionary<int, double>();

        /// <summary>初始化贝叶斯策略大脑。</summary>
        /// <param name="rng">确定性随机数生成器。</param>
        public BayesianBrain(DeterministicRng rng)
        {
            _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        }

        /// <summary>消费公开的质疑翻牌事件以更新对手的历史撒谎率后验。</summary>
        /// <param name="evt">公开质疑结算事件。</param>
        public void ObserveChallenge(ChallengeResolved evt)
        {
            if (evt == null)
            {
                return;
            }

            EnsureSeatInitialized(evt.TargetSeat);
            if (evt.LieDetected)
            {
                _lieAlphas[evt.TargetSeat] = Math.Min(10.0, _lieAlphas[evt.TargetSeat] + 0.4);
            }
            else
            {
                _honestBetas[evt.TargetSeat] = Math.Min(10.0, _honestBetas[evt.TargetSeat] + 0.4);
            }
        }

        /// <summary>估算指定对手在给定出牌张数与己方真牌数下的撒谎后验概率。</summary>
        public double EstimateLieProbability(int opponentSeat, int playCount, int myTrueCount)
        {
            if (playCount <= 0)
            {
                return 0.0;
            }

            if (myTrueCount + playCount > 4)
            {
                return 1.0;
            }

            EnsureSeatInitialized(opponentSeat);
            double alpha = _lieAlphas[opponentSeat];
            double beta = _honestBetas[opponentSeat];
            double priorLie = alpha / (alpha + beta);

            double countLikelihood;
            if (playCount == 1)
            {
                countLikelihood = 0.96;
            }
            else if (playCount == 2)
            {
                countLikelihood = 0.62;
            }
            else
            {
                countLikelihood = 0.28;
            }

            double availabilityFactor = (4.0 - myTrueCount) / 4.0;
            double honestLikelihood = Math.Max(0.08, countLikelihood * availabilityFactor);

            double numerator = priorLie;
            double denominator = priorLie + ((1.0 - priorLie) * honestLikelihood);
            return denominator > 0.0 ? numerator / denominator : priorLie;
        }

        /// <summary>基于贝叶斯后验做出可解释决策。</summary>
        public AiDecision Decide(AiObservation observation)
        {
            IReadOnlyList<Card> hand = observation.MyHand;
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

            bool canChallenge = observation.LastPlayCount > 0 && observation.LastPlaySeat >= 0 && observation.LastPlaySeat != observation.MySeat;
            if (canChallenge)
            {
                double pLie = EstimateLieProbability(observation.LastPlaySeat, observation.LastPlayCount, trueIds.Count);
                bool impossibleTruth = trueIds.Count + observation.LastPlayCount > 4;
                int callChance = observation.AliveCount <= 2 ? 75 : (observation.Lap >= 2 ? 55 : 28);
                bool shouldCall = impossibleTruth ||
                                  (pLie > ChallengeThreshold && trueIds.Count <= 1 && _rng.Next(100) < callChance);
                if (shouldCall)
                {
                    string reason = string.Format(
                        CultureInfo.InvariantCulture,
                        "估算对手撒谎概率 P(lie)={0:F2} > 0.55 且真牌<=1，发起质疑。",
                        pLie);
                    return new AiDecision(AiAction.Challenge, null, reason);
                }
            }

            if (hand.Count == 0)
            {
                return new AiDecision(AiAction.Pass, null, "手牌为空，执行过牌。");
            }

            if (trueIds.Count > 0)
            {
                int count = Math.Min(3, trueIds.Count);
                int[] chosen = new int[count];
                for (int i = 0; i < count; i++)
                {
                    chosen[i] = trueIds[i];
                }

                return new AiDecision(AiAction.Play, chosen, "优先诚实打出 " + count + " 张真牌。");
            }

            // 撒谎时在 4 人局可适当出 3 张威慑，但在残局或手牌较少时出 1-2 张避免僵持
            int bluffCount = (observation.AliveCount >= 3 && falseIds.Count >= 3 && _rng.Next(100) < 45) ? 3 : 1;
            int[] bluffCards = new int[bluffCount];
            _rng.Shuffle(falseIds);
            for (int i = 0; i < bluffCount; i++)
            {
                bluffCards[i] = falseIds[i];
            }

            return new AiDecision(AiAction.Play, bluffCards, "真牌不足，策略性撒谎打出 " + bluffCount + " 张。");
        }

        private void EnsureSeatInitialized(int seat)
        {
            if (!_lieAlphas.ContainsKey(seat))
            {
                _lieAlphas[seat] = PriorAlpha;
                _honestBetas[seat] = PriorBeta;
            }
        }
    }
}
