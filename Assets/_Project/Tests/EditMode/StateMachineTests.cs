#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>对局状态机核心规则单元测试（13 条，与 DeckTests 合计 16 条）。</summary>
    public sealed class StateMachineTests
    {
        private static readonly string[] FourNames = { "酒保", "赌徒", "女郎", "老头" };

        private static MatchStateMachine CreateStartedMatch(int seed, MatchConfig? config, EventLog log)
        {
            MatchConfig cfg = config ?? new MatchConfig();
            string[] names = cfg.PlayerCount == 2 ? new[] { "酒保", "赌徒" } : FourNames;
            MatchStateMachine sm = new MatchStateMachine(cfg, names, seed, log);
            sm.Start();
            return sm;
        }

        /// <summary>验证开局给 4 名玩家各发 5 张牌，且牌堆剩余 32 张。</summary>
        [Test]
        public void Deal_Should_Give_Each_Player_Five_Cards()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            Assert.AreEqual(MatchPhase.AwaitingPlay, sm.Phase);
            Assert.AreEqual(4, sm.Players.Count);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(5, sm.Players[i].Hand.Count);
            }

            Assert.AreEqual(32, sm.DeckDrawCount);
        }

        /// <summary>验证正式对局用安全随机源发牌，开始事件没有可供复算的种子。</summary>
        [Test]
        public void Should_DealDistinctCardsWithoutSeed_When_StartingLiveMatch()
        {
            EventLog log = new EventLog();
            MatchStateMachine match = new MatchStateMachine(new MatchConfig(), FourNames, log);
            match.Start();

            HashSet<int> dealtIds = new HashSet<int>();
            foreach (PlayerState player in match.Players)
            {
                Assert.AreEqual(5, player.Hand.Count);
                foreach (Card card in player.Hand) Assert.IsTrue(dealtIds.Add(card.Id));
            }

            Assert.AreEqual(32, match.DeckDrawCount);
            Assert.IsNull(((MatchStarted)log.Entries[0].Event).Seed);
        }

        /// <summary>验证非当前行动座位出牌被拒绝且状态不变。</summary>
        [Test]
        public void PlayCards_Should_Reject_When_NotYourTurn()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            int otherSeat = (sm.CurrentTurn.Seat + 1) % 4;
            int cardId = sm.Players[otherSeat].Hand[0].Id;
            int turnBefore = sm.CurrentTurn.TurnSeq;

            CommandResult res = sm.Submit(new PlayCardsCommand(turnBefore, otherSeat, new[] { cardId }));

            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.NotYourTurn, res.Code);
            Assert.AreEqual(turnBefore, sm.CurrentTurn.TurnSeq);
            Assert.AreEqual(5, sm.Players[otherSeat].Hand.Count);
        }

        /// <summary>验证出牌数量为 0 或超过单次上限时被拒绝。</summary>
        [Test]
        public void PlayCards_Should_Reject_When_Count_Is_Zero_Or_Above_Max()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            int seat = sm.CurrentTurn.Seat;
            IReadOnlyList<Card> hand = sm.Players[seat].Hand;

            CommandResult zeroRes = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, new int[0]));
            Assert.IsFalse(zeroRes.Ok);
            Assert.AreEqual(ErrorCode.IllegalCardCount, zeroRes.Code);

            int[] fourCards = { hand[0].Id, hand[1].Id, hand[2].Id, hand[3].Id };
            CommandResult aboveMaxRes = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, fourCards));
            Assert.IsFalse(aboveMaxRes.Ok);
            Assert.AreEqual(ErrorCode.IllegalCardCount, aboveMaxRes.Code);
        }

        /// <summary>验证出牌包含不在手里的牌或重复牌 Id 时被拒绝。</summary>
        [Test]
        public void PlayCards_Should_Reject_Cards_Not_In_Hand()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            int seat = sm.CurrentTurn.Seat;
            int otherSeat = (seat + 1) % 4;
            int otherCardId = sm.Players[otherSeat].Hand[0].Id;

            CommandResult res = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, new[] { otherCardId }));
            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.CardNotInHand, res.Code);

            int ownCardId = sm.Players[seat].Hand[0].Id;
            CommandResult dupRes = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, new[] { ownCardId, ownCardId }));
            Assert.IsFalse(dupRes.Ok);
            Assert.AreEqual(ErrorCode.CardNotInHand, dupRes.Code);
        }

        /// <summary>验证合法出牌后会从手牌移除对应牌并推进到下一位玩家。</summary>
        [Test]
        public void PlayCards_Should_Remove_Cards_From_Hand()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            int seat = sm.CurrentTurn.Seat;
            IReadOnlyList<Card> hand = sm.Players[seat].Hand;
            int[] toPlay = { hand[0].Id, hand[1].Id };

            CommandResult res = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, toPlay));

            Assert.IsTrue(res.Ok);
            Assert.AreEqual(ErrorCode.None, res.Code);
            Assert.AreEqual(3, sm.Players[seat].Hand.Count);
            Assert.AreEqual(2, sm.LastPlayCount);
            Assert.AreEqual(seat, sm.LastPlaySeat);
            Assert.AreEqual((seat + 1) % 4, sm.CurrentTurn.Seat);
        }

        /// <summary>验证提交过期或错误的 TurnSeq 会返回 StaleTurn。</summary>
        [Test]
        public void PlayCards_Should_Reject_Stale_TurnSeq()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            int firstSeat = sm.CurrentTurn.Seat;
            int firstSeq = sm.CurrentTurn.TurnSeq;
            sm.Submit(new PlayCardsCommand(firstSeq, firstSeat, new[] { sm.Players[firstSeat].Hand[0].Id }));

            int nextSeat = sm.CurrentTurn.Seat;
            CommandResult staleRes = sm.Submit(new PlayCardsCommand(firstSeq, nextSeat, new[] { sm.Players[nextSeat].Hand[0].Id }));

            Assert.IsFalse(staleRes.Ok);
            Assert.AreEqual(ErrorCode.StaleTurn, staleRes.Code);
        }

        /// <summary>验证首手尚无上一手牌时发起质疑被拒绝。</summary>
        [Test]
        public void Challenge_Should_Reject_When_No_Previous_Play()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, sm.CurrentTurn.Seat));

            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.NoPreviousPlay, res.Code);
        }

        /// <summary>验证玩家不能质疑自己刚打出的牌。</summary>
        [Test]
        public void Challenge_Should_Reject_When_Challenging_Self()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(42, null, log);

            int firstSeat = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, firstSeat, new[] { sm.Players[firstSeat].Hand[0].Id }));

            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, firstSeat));

            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.CannotChallengeSelf, res.Code);
        }

        /// <summary>验证翻牌中只要存在任意一张不等于目标点数，即判定为撒谎并由出牌者受罚。</summary>
        [Test]
        public void Challenge_Should_Detect_Lie_When_Any_Card_Mismatches()
        {
            MatchStateMachine? targetSm = null;
            int lieCardId = -1;
            int trueCardId = -1;

            for (int seed = 1; seed < 500; seed++)
            {
                MatchStateMachine sm = CreateStartedMatch(seed, null, new EventLog());
                IReadOnlyList<Card> hand = sm.Players[sm.CurrentTurn.Seat].Hand;
                int foundTrue = -1;
                int foundLie = -1;
                for (int i = 0; i < hand.Count; i++)
                {
                    if (hand[i].Rank == sm.CurrentTurn.TargetRank)
                    {
                        foundTrue = hand[i].Id;
                    }
                    else
                    {
                        foundLie = hand[i].Id;
                    }
                }

                if (foundTrue >= 0 && foundLie >= 0)
                {
                    targetSm = sm;
                    trueCardId = foundTrue;
                    lieCardId = foundLie;
                    break;
                }
            }

            Assert.IsNotNull(targetSm);
            int liarSeat = targetSm!.CurrentTurn.Seat;
            targetSm.Submit(new PlayCardsCommand(targetSm.CurrentTurn.TurnSeq, liarSeat, new[] { trueCardId, lieCardId }));

            int challengerSeat = targetSm.CurrentTurn.Seat;
            CommandResult challengeRes = targetSm.Submit(new ChallengeCommand(targetSm.CurrentTurn.TurnSeq, challengerSeat));

            Assert.IsTrue(challengeRes.Ok);
            ChallengeResolved? resolved = FindEvent<ChallengeResolved>(challengeRes.Events);
            Assert.IsNotNull(resolved);
            Assert.IsTrue(resolved!.LieDetected);
            Assert.AreEqual(liarSeat, resolved.LoserSeat);
        }

        /// <summary>验证翻牌全部等于目标点数时，质疑失败并由质疑者受罚。</summary>
        [Test]
        public void Challenge_Should_Blame_Challenger_When_All_Cards_Match()
        {
            MatchStateMachine? targetSm = null;
            int trueCardId = -1;

            for (int seed = 1; seed < 500; seed++)
            {
                MatchStateMachine sm = CreateStartedMatch(seed, null, new EventLog());
                IReadOnlyList<Card> hand = sm.Players[sm.CurrentTurn.Seat].Hand;
                for (int i = 0; i < hand.Count; i++)
                {
                    if (hand[i].Rank == sm.CurrentTurn.TargetRank)
                    {
                        targetSm = sm;
                        trueCardId = hand[i].Id;
                        break;
                    }
                }

                if (targetSm != null)
                {
                    break;
                }
            }

            Assert.IsNotNull(targetSm);
            int honestSeat = targetSm!.CurrentTurn.Seat;
            targetSm.Submit(new PlayCardsCommand(targetSm.CurrentTurn.TurnSeq, honestSeat, new[] { trueCardId }));

            int challengerSeat = targetSm.CurrentTurn.Seat;
            CommandResult challengeRes = targetSm.Submit(new ChallengeCommand(targetSm.CurrentTurn.TurnSeq, challengerSeat));

            Assert.IsTrue(challengeRes.Ok);
            ChallengeResolved? resolved = FindEvent<ChallengeResolved>(challengeRes.Events);
            Assert.IsNotNull(resolved);
            Assert.IsFalse(resolved!.LieDetected);
            Assert.AreEqual(challengerSeat, resolved.LoserSeat);
        }

        /// <summary>验证左轮命中实弹会淘汰败者并将其剩余手牌弃置回牌堆。</summary>
        [Test]
        public void Roulette_Should_Eliminate_Player_On_Bullet()
        {
            MatchConfig cfg = new MatchConfig { Chambers = 1, Bullets = 1 };
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(77, cfg, log);

            int firstSeat = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, firstSeat, new[] { sm.Players[firstSeat].Hand[0].Id }));

            int challengerSeat = sm.CurrentTurn.Seat;
            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, challengerSeat));

            Assert.IsTrue(res.Ok);
            RouletteResult? roulette = FindEvent<RouletteResult>(res.Events);
            PlayerEliminated? eliminated = FindEvent<PlayerEliminated>(res.Events);
            Assert.IsNotNull(roulette);
            Assert.IsFalse(roulette!.Survived);
            Assert.IsNotNull(eliminated);
            Assert.AreEqual(roulette.Seat, eliminated!.Seat);
            Assert.IsFalse(sm.Players[eliminated.Seat].IsAlive);
            Assert.AreEqual(0, sm.Players[eliminated.Seat].Hand.Count);
        }

        /// <summary>验证出牌者打空手牌后立即触发轮次重置（补满手牌、更换目标点数且不触发轮盘）。</summary>
        [Test]
        public void Round_Should_Reset_When_Hand_Becomes_Empty()
        {
            MatchConfig cfg = new MatchConfig { StartingHand = 3, MaxCardsPerPlay = 3 };
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(99, cfg, log);

            int seat = sm.CurrentTurn.Seat;
            Rank prevRank = sm.CurrentTurn.TargetRank;
            IReadOnlyList<Card> hand = sm.Players[seat].Hand;
            int[] allThree = { hand[0].Id, hand[1].Id, hand[2].Id };

            CommandResult res = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, allThree));

            Assert.IsTrue(res.Ok);
            Assert.IsNull(FindEvent<RouletteResult>(res.Events));
            RoundReset? resetEvt = FindEvent<RoundReset>(res.Events);
            Assert.IsNotNull(resetEvt);
            Assert.AreNotEqual(prevRank, resetEvt!.TargetRank);
            Assert.AreEqual(3, sm.Players[seat].Hand.Count);
        }

        /// <summary>验证场上仅剩 1 名存活玩家时立即进入 Ended 阶段并发布 MatchEnded。</summary>
        [Test]
        public void Match_Should_End_When_Only_One_Player_Alive()
        {
            MatchConfig cfg = new MatchConfig { PlayerCount = 2, Chambers = 1, Bullets = 1 };
            EventLog log = new EventLog();
            MatchStateMachine sm = CreateStartedMatch(55, cfg, log);

            int firstSeat = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, firstSeat, new[] { sm.Players[firstSeat].Hand[0].Id }));

            int secondSeat = sm.CurrentTurn.Seat;
            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, secondSeat));

            Assert.IsTrue(res.Ok);
            Assert.AreEqual(MatchPhase.Ended, sm.Phase);
            MatchEnded? ended = FindEvent<MatchEnded>(res.Events);
            Assert.IsNotNull(ended);
            Assert.IsTrue(sm.Players[ended!.WinnerSeat].IsAlive);

            int alive = 0;
            for (int i = 0; i < sm.Players.Count; i++)
            {
                if (sm.Players[i].IsAlive)
                {
                    alive++;
                }
            }

            Assert.AreEqual(1, alive);
        }

        private static T? FindEvent<T>(IReadOnlyList<DomainEvent> events) where T : DomainEvent
        {
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i] is T typed)
                {
                    return typed;
                }
            }

            return null;
        }
    }
}
