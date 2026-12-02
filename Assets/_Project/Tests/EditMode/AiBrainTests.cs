#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Core.Ai;
using BluffHouse.Core.Replay;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>三个可解释 AI 大脑行为与信息隔离单元测试。</summary>
    public sealed class AiBrainTests
    {
        /// <summary>验证 GreedyBrain 在手牌全真且不超过 3 张时一次打空。</summary>
        [Test]
        public void GreedyBrain_Should_Dump_All_When_Hand_AllTrue()
        {
            GreedyBrain brain = new GreedyBrain(new DeterministicRng(101));
            List<Card> hand = new List<Card>
            {
                new Card(Rank.King, Suit.Clubs, 12),
                new Card(Rank.King, Suit.Hearts, 38)
            };
            AiObservation obs = new AiObservation(0, hand, Rank.King, 1, 3, 4, 1, new[] { 2, 5, 5, 4 });

            AiDecision decision = brain.Decide(obs);
            Assert.AreEqual(AiAction.Play, decision.Action);
            Assert.AreEqual(2, decision.CardIds.Length);
        }

        /// <summary>验证 BayesianBrain 在己方真牌数 + 上家出牌数超过 4 张时必判定撒谎并发起质疑。</summary>
        [Test]
        public void BayesianBrain_Should_Challenge_When_Opponent_Claim_Impossible()
        {
            BayesianBrain brain = new BayesianBrain(new DeterministicRng(102));
            List<Card> hand = new List<Card>
            {
                new Card(Rank.Ace, Suit.Clubs, 0),
                new Card(Rank.Ace, Suit.Diamonds, 13),
                new Card(Rank.Ace, Suit.Hearts, 26)
            };
            AiObservation obs = new AiObservation(0, hand, Rank.Ace, 2, 1, 4, 1, new[] { 3, 3, 5, 5 });

            Assert.AreEqual(1.0, brain.EstimateLieProbability(1, 2, 3), 0.0001);
            AiDecision decision = brain.Decide(obs);
            Assert.AreEqual(AiAction.Challenge, decision.Action);
        }

        /// <summary>验证 BayesianBrain 消费公开质疑结果后会提升撒谎对手的后验撒谎概率。</summary>
        [Test]
        public void BayesianBrain_Should_Update_Prior_After_Observed_Lies()
        {
            BayesianBrain brain = new BayesianBrain(new DeterministicRng(103));
            double before = brain.EstimateLieProbability(2, 1, 0);

            brain.ObserveChallenge(new ChallengeResolved(0, 2, new[] { new Card(Rank.Two, Suit.Clubs, 1) }, true, 2));
            brain.ObserveChallenge(new ChallengeResolved(0, 2, new[] { new Card(Rank.Three, Suit.Clubs, 2) }, true, 2));

            double after = brain.EstimateLieProbability(2, 1, 0);
            Assert.Greater(after, before);
        }

        /// <summary>验证四个混合 AI 通过 AiPlayer 能完整打完一局并产出 AiDecided 诊断事件。</summary>
        [Test]
        public void MixedAiPlayers_Should_Complete_Full_Match_Via_Submit()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = new MatchStateMachine(new MatchConfig(), new[] { "B", "G1", "G2", "R" }, 2026, log);
            sm.Start();

            AiPlayer[] players =
            {
                new AiPlayer(0, "Bayesian", new BayesianBrain(new DeterministicRng(1))),
                new AiPlayer(1, "Greedy", new GreedyBrain(new DeterministicRng(2))),
                new AiPlayer(2, "Greedy", new GreedyBrain(new DeterministicRng(3))),
                new AiPlayer(3, "Random", new RandomBrain(new DeterministicRng(4)))
            };

            int aiEvents = 0;
            while (sm.Phase != MatchPhase.Ended)
            {
                int seat = sm.CurrentTurn.Seat;
                CommandResult res = players[seat].Act(sm, log, out LoggedCommand _);
                Assert.IsTrue(res.Ok, "AI 必须总是提交合法命令，但失败: " + res.Code);
                for (int i = 0; i < players.Length; i++)
                {
                    players[i].NotifyPublicEvents(res.Events);
                }

                aiEvents++;
                Assert.LessOrEqual(aiEvents, 500, "混合 AI 对局不应死锁。");
            }

            bool hasAiDecided = false;
            for (int i = 0; i < log.Entries.Count; i++)
            {
                if (log.Entries[i].Event is AiDecided)
                {
                    hasAiDecided = true;
                    break;
                }
            }

            Assert.IsTrue(hasAiDecided, "AI 行动应通过 IEventSink 发布 AiDecided 事件。");
        }

        /// <summary>验证 RandomBrain 在无手牌时返回 Pass。</summary>
        [Test]
        public void RandomBrain_Should_Pass_When_Hand_Is_Empty()
        {
            RandomBrain brain = new RandomBrain(new DeterministicRng(105));
            AiObservation obs = new AiObservation(0, new Card[0], Rank.Queen, 0, -1, 2, 1, new[] { 0, 4 });
            AiDecision decision = brain.Decide(obs);
            Assert.AreEqual(AiAction.Pass, decision.Action);
        }
    }
}
