#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>GDD 第 3.3 节 R01-R20 边界规则逐条单元测试。</summary>
    public sealed class EdgeCaseTests
    {
        private static readonly string[] Names4 = { "酒保", "赌徒", "女郎", "老头" };
        private static readonly string[] Names2 = { "酒保", "赌徒" };

        private static MatchStateMachine StartMatch(int seed, MatchConfig? cfg = null)
        {
            MatchConfig c = cfg ?? new MatchConfig();
            string[] names = c.PlayerCount == 2 ? Names2 : Names4;
            MatchStateMachine sm = new MatchStateMachine(c, names, seed, new EventLog());
            sm.Start();
            return sm;
        }

        /// <summary>R01：轮到空手牌玩家时只能 Pass，Pass 后本轮立即结束。</summary>
        [Test]
        public void Rule_R01_EmptyHand_Must_Pass_And_Reset_Round()
        {
            MatchConfig cfg = new MatchConfig { PlayerCount = 2, StartingHand = 3, MaxCardsPerPlay = 3, DeferResetOnEmptyHand = true };
            MatchStateMachine sm = StartMatch(11, cfg);
            int seatA = sm.CurrentTurn.Seat;
            IReadOnlyList<Card> handA = sm.Players[seatA].Hand;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seatA, new[] { handA[0].Id, handA[1].Id, handA[2].Id }));

            int seatB = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seatB, new[] { sm.Players[seatB].Hand[0].Id }));

            Assert.AreEqual(seatA, sm.CurrentTurn.Seat);
            Assert.AreEqual(0, sm.Players[seatA].Hand.Count);
            Assert.AreEqual(ErrorCode.IllegalCardCount, sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seatA, new[] { 0 })).Code);

            CommandResult passRes = sm.Submit(new PassCommand(sm.CurrentTurn.TurnSeq, seatA));
            Assert.IsTrue(passRes.Ok);
            Assert.AreEqual(3, sm.Players[seatA].Hand.Count);
        }

        /// <summary>R02：第一手尚无上一手时质疑返回 NoPreviousPlay。</summary>
        [Test]
        public void Rule_R02_FirstTurn_Challenge_Returns_NoPreviousPlay()
        {
            MatchStateMachine sm = StartMatch(12);
            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, sm.CurrentTurn.Seat));
            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.NoPreviousPlay, res.Code);
        }

        /// <summary>R03：质疑自己刚出的牌返回 CannotChallengeSelf。</summary>
        [Test]
        public void Rule_R03_Challenge_Self_Returns_CannotChallengeSelf()
        {
            MatchStateMachine sm = StartMatch(13);
            int seat = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, new[] { sm.Players[seat].Hand[0].Id }));
            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, seat));
            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.CannotChallengeSelf, res.Code);
        }

        /// <summary>R04：出牌张数大于当前手牌数返回 IllegalCardCount。</summary>
        [Test]
        public void Rule_R04_PlayCount_Exceeds_Hand_Returns_IllegalCardCount()
        {
            MatchConfig cfg = new MatchConfig { StartingHand = 2, MaxCardsPerPlay = 3 };
            MatchStateMachine sm = StartMatch(14, cfg);
            int seat = sm.CurrentTurn.Seat;
            IReadOnlyList<Card> h = sm.Players[seat].Hand;
            CommandResult res = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, new[] { h[0].Id, h[1].Id, 99 }));
            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.IllegalCardCount, res.Code);
        }

        /// <summary>R05：出牌张数为 0 返回 IllegalCardCount。</summary>
        [Test]
        public void Rule_R05_PlayCount_Zero_Returns_IllegalCardCount()
        {
            MatchStateMachine sm = StartMatch(15);
            CommandResult res = sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, sm.CurrentTurn.Seat, new int[0]));
            Assert.IsFalse(res.Ok);
            Assert.AreEqual(ErrorCode.IllegalCardCount, res.Code);
        }

        /// <summary>R06：包含不在手里或重复的牌返回 CardNotInHand。</summary>
        [Test]
        public void Rule_R06_CardNotInHand_Rejected()
        {
            MatchStateMachine sm = StartMatch(16);
            int seat = sm.CurrentTurn.Seat;
            int foreignId = sm.Players[(seat + 1) % 4].Hand[0].Id;
            Assert.AreEqual(ErrorCode.CardNotInHand, sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, new[] { foreignId })).Code);
        }

        /// <summary>R07：同一座位重复提交同一 TurnSeq 相同命令，幂等返回上次结果且不重复推进。</summary>
        [Test]
        public void Rule_R07_Duplicate_TurnSeq_Is_Idempotent()
        {
            EventLog log = new EventLog();
            MatchStateMachine sm = new MatchStateMachine(new MatchConfig(), Names4, 17, log);
            sm.Start();

            int seq = sm.CurrentTurn.TurnSeq;
            int seat = sm.CurrentTurn.Seat;
            int[] ids = { sm.Players[seat].Hand[0].Id };

            CommandResult first = sm.Submit(new PlayCardsCommand(seq, seat, ids));
            int eventsAfterFirst = log.Count;
            int turnAfterFirst = sm.CurrentTurn.TurnSeq;

            CommandResult duplicate = sm.Submit(new PlayCardsCommand(seq, seat, ids));
            Assert.IsTrue(duplicate.Ok);
            Assert.IsFalse(first.WasReplay);
            Assert.IsTrue(duplicate.WasReplay);
            Assert.Greater(first.Events.Count, 0);
            Assert.IsEmpty(duplicate.Events);
            Assert.AreEqual(ErrorCode.None, duplicate.Code);
            Assert.AreEqual(eventsAfterFirst, log.Count);
            Assert.AreEqual(turnAfterFirst, sm.CurrentTurn.TurnSeq);
        }

        /// <summary>R08：提交已过期 TurnSeq 返回 StaleTurn。</summary>
        [Test]
        public void Rule_R08_Stale_TurnSeq_Returns_StaleTurn()
        {
            MatchStateMachine sm = StartMatch(18);
            int s0 = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(1, s0, new[] { sm.Players[s0].Hand[0].Id }));
            int s1 = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(2, s1, new[] { sm.Players[s1].Hand[0].Id }));

            CommandResult stale = sm.Submit(new PlayCardsCommand(1, sm.CurrentTurn.Seat, new[] { sm.Players[sm.CurrentTurn.Seat].Hand[0].Id }));
            Assert.IsFalse(stale.Ok);
            Assert.AreEqual(ErrorCode.StaleTurn, stale.Code);
        }

        /// <summary>R09：翻牌仅部分为假时仍判定为撒谎。</summary>
        [Test]
        public void Rule_R09_PartialLie_Detected_As_Lie()
        {
            for (int seed = 1; seed < 300; seed++)
            {
                MatchStateMachine sm = StartMatch(seed);
                int seat = sm.CurrentTurn.Seat;
                IReadOnlyList<Card> h = sm.Players[seat].Hand;
                int tId = -1, fId = -1;
                for (int i = 0; i < h.Count; i++)
                {
                    if (h[i].Rank == sm.CurrentTurn.TargetRank) tId = h[i].Id;
                    else fId = h[i].Id;
                }

                if (tId >= 0 && fId >= 0)
                {
                    sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seat, new[] { tId, fId }));
                    CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, sm.CurrentTurn.Seat));
                    ChallengeResolved? cr = Find<ChallengeResolved>(res.Events);
                    Assert.IsNotNull(cr);
                    Assert.IsTrue(cr!.LieDetected);
                    Assert.AreEqual(seat, cr.LoserSeat);
                    return;
                }
            }

            Assert.Fail("未找到同时含真假牌的测试种子。");
        }

        /// <summary>R10：打空手牌后被质疑，先结算质疑与轮盘再重置本轮。</summary>
        [Test]
        public void Rule_R10_EmptyHand_Challenged_Resolves_Before_Reset()
        {
            MatchConfig cfg = new MatchConfig { StartingHand = 2, MaxCardsPerPlay = 2, Chambers = 6, Bullets = 0, DeferResetOnEmptyHand = true };
            MatchStateMachine sm = StartMatch(20, cfg);
            int seatA = sm.CurrentTurn.Seat;
            IReadOnlyList<Card> h = sm.Players[seatA].Hand;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, seatA, new[] { h[0].Id, h[1].Id }));

            Assert.AreEqual(0, sm.Players[seatA].Hand.Count);
            int challengeTurnSeq = sm.CurrentTurn.TurnSeq;
            CommandResult res = sm.Submit(new ChallengeCommand(challengeTurnSeq, sm.CurrentTurn.Seat));
            Assert.IsTrue(res.Ok);
            Assert.IsNotNull(Find<ChallengeResolved>(res.Events));
            Assert.IsNotNull(Find<RouletteResult>(res.Events));
            Assert.AreEqual(challengeTurnSeq, Find<RouletteResult>(res.Events)!.TurnSeq);
            Assert.IsNotNull(Find<RoundReset>(res.Events));
        }

        /// <summary>R11：同回合并发竞争，先到者生效，后到者因 TurnSeq 过期被拒。</summary>
        [Test]
        public void Rule_R11_Concurrent_SameTurn_Second_Rejected()
        {
            MatchStateMachine sm = StartMatch(21);
            int seq = sm.CurrentTurn.TurnSeq;
            int s0 = sm.CurrentTurn.Seat;
            int s1 = (s0 + 1) % 4;

            Assert.IsTrue(sm.Submit(new PlayCardsCommand(seq, s0, new[] { sm.Players[s0].Hand[0].Id })).Ok);
            CommandResult second = sm.Submit(new PlayCardsCommand(seq, s1, new[] { sm.Players[s1].Hand[0].Id }));
            Assert.IsFalse(second.Ok);
            Assert.AreEqual(ErrorCode.StaleTurn, second.Code);
        }

        /// <summary>R12：玩家掉线后轮盘结算照常完成并缓存结果供重连补播。</summary>
        [Test]
        public void Rule_R12_Disconnected_During_Roulette_Still_Resolves_And_Caches()
        {
            MatchStateMachine sm = StartMatch(22);
            int s0 = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, s0, new[] { sm.Players[s0].Hand[0].Id }));
            sm.SetPlayerConnection(s0, false);

            Assert.IsFalse(sm.Players[s0].IsConnected);
            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, sm.CurrentTurn.Seat));
            Assert.IsTrue(res.Ok);
            Assert.AreEqual(1, sm.CachedRouletteResults.Count);
            Assert.IsNotNull(sm.LastRouletteResult);
        }

        /// <summary>R13：牌堆耗尽时弃牌堆洗回且总数恒为 52。</summary>
        [Test]
        public void Rule_R13_Deck_Exhaustion_Reshuffles_Discard_Deterministically()
        {
            Deck deck = new Deck(new DeterministicRng(23));
            List<Card> drawn = new List<Card>(52);
            for (int i = 0; i < 52; i++) drawn.Add(deck.Draw());
            Assert.AreEqual(0, deck.DrawCount);

            deck.Discard(drawn);
            Assert.AreEqual(52, deck.DiscardCount);
            Card afterReshuffle = deck.Draw();
            Assert.AreEqual(51, deck.DrawCount);
            Assert.AreEqual(0, deck.DiscardCount);
            Assert.IsTrue(afterReshuffle.Id >= 0 && afterReshuffle.Id < 52);
        }

        /// <summary>R14：淘汰者手牌全部进入弃牌堆，且全场牌数保持 52。</summary>
        [Test]
        public void Rule_R14_Eliminated_Player_Hand_Goes_To_Discard()
        {
            MatchConfig cfg = new MatchConfig { Chambers = 1, Bullets = 1 };
            MatchStateMachine sm = StartMatch(24, cfg);
            int s0 = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, s0, new[] { sm.Players[s0].Hand[0].Id }));
            sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, sm.CurrentTurn.Seat));

            int handTotal = 0;
            for (int i = 0; i < sm.Players.Count; i++) handTotal += sm.Players[i].Hand.Count;
            Assert.AreEqual(52, handTotal + sm.DeckDrawCount + sm.DeckDiscardCount + sm.TableCardCount);
        }

        /// <summary>R15：2 人局正常出牌、质疑并决出唯一胜者。</summary>
        [Test]
        public void Rule_R15_TwoPlayer_Match_Completes_Cleanly()
        {
            MatchConfig cfg = new MatchConfig { PlayerCount = 2, Chambers = 1, Bullets = 1 };
            MatchStateMachine sm = StartMatch(25, cfg);
            int s0 = sm.CurrentTurn.Seat;
            sm.Submit(new PlayCardsCommand(sm.CurrentTurn.TurnSeq, s0, new[] { sm.Players[s0].Hand[0].Id }));
            CommandResult res = sm.Submit(new ChallengeCommand(sm.CurrentTurn.TurnSeq, sm.CurrentTurn.Seat));

            Assert.IsTrue(res.Ok);
            Assert.AreEqual(MatchPhase.Ended, sm.Phase);
            Assert.IsNotNull(Find<MatchEnded>(res.Events));
        }

        /// <summary>R16：deadline 之前 Tick 不触发代打，达到 deadline 时自动出最小合法牌。</summary>
        [Test]
        public void Rule_R16_Timeout_Boundary_Respects_Deadline()
        {
            MatchStateMachine sm = StartMatch(26);
            int seqBefore = sm.CurrentTurn.TurnSeq;
            long deadline = sm.CurrentTurn.DeadlineUnixMs;

            sm.Tick(deadline - 1);
            Assert.AreEqual(seqBefore, sm.CurrentTurn.TurnSeq);

            sm.Tick(deadline);
            Assert.AreEqual(seqBefore + 1, sm.CurrentTurn.TurnSeq);
        }

        /// <summary>R17：房主离开策略纯函数校验。</summary>
        [Test]
        public void Rule_R17_HostLeave_Disbands_Room()
        {
            Assert.IsTrue(ProtocolVersion.ShouldDisbandRoomOnLeave(0, 0));
            Assert.IsFalse(ProtocolVersion.ShouldDisbandRoomOnLeave(2, 0));
        }

        /// <summary>R18：昵称过滤控制字符并截断至 16 字符。</summary>
        [Test]
        public void Rule_R18_NameSanitizer_Truncates_And_Filters_ControlChars()
        {
            Assert.AreEqual("Alice", NameSanitizer.Sanitize("\0\r\n  Alice\t\u200B "));
            Assert.AreEqual("1234567890123456", NameSanitizer.Sanitize("12345678901234567890"));
            Assert.AreEqual(NameSanitizer.DefaultFallback, NameSanitizer.Sanitize("\n\t   "));
        }

        /// <summary>R19：同一账号重复加入时判定踢旧保新。</summary>
        [Test]
        public void Rule_R19_DuplicateAccount_Kicks_Old_Connection()
        {
            Assert.IsTrue(ProtocolVersion.ShouldKickExistingOnDuplicateJoin(76561198000000001UL, 76561198000000001UL));
            Assert.IsFalse(ProtocolVersion.ShouldKickExistingOnDuplicateJoin(76561198000000001UL, 76561198000000002UL));
        }

        /// <summary>R20：协议版本号不匹配时握手校验拒绝。</summary>
        [Test]
        public void Rule_R20_ProtocolVersion_Compatibility_Check()
        {
            Assert.IsTrue(ProtocolVersion.IsCompatible(ProtocolVersion.Current));
            Assert.IsFalse(ProtocolVersion.IsCompatible(ProtocolVersion.Current + 1));
            Assert.IsFalse(ProtocolVersion.IsCompatible(0));
        }

        private static T? Find<T>(IReadOnlyList<DomainEvent> list) where T : DomainEvent
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is T item) return item;
            }

            return null;
        }
    }
}
