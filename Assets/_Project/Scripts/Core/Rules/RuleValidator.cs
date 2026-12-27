#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>对局配置与玩家命令的纯校验器（零副作用，校验失败不改动状态）。</summary>
    internal static class RuleValidator
    {
        internal static void ValidateConstructorArgs(MatchConfig config, string[] names, IEventSink sink)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (names == null)
            {
                throw new ArgumentNullException(nameof(names));
            }

            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }

            if (config.PlayerCount < 2 || config.PlayerCount > 4)
            {
                throw new ArgumentOutOfRangeException(nameof(config), "玩家人数必须为 2-4 人。");
            }

            if (config.TurnSeconds < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(config), "单回合限时必须至少为 1 秒。");
            }

            if (names.Length != config.PlayerCount)
            {
                throw new ArgumentException("玩家昵称数量必须与 PlayerCount 一致。", nameof(names));
            }

            if (config.StartingHand < 1 || config.StartingHand * config.PlayerCount > 52)
            {
                throw new ArgumentOutOfRangeException(nameof(config), "起始手牌总数超出 52 张牌堆上限。");
            }

            if (config.MaxCardsPerPlay < 1 || config.Chambers < 1 || config.Bullets < 0 || config.Bullets > config.Chambers)
            {
                throw new ArgumentOutOfRangeException(nameof(config), "出牌上限或轮盘参数不合法。");
            }
        }

        internal static ErrorCode ValidatePlay(
            MatchPhase phase,
            TurnContext turn,
            MatchConfig config,
            IReadOnlyList<PlayerState> players,
            PlayCardsCommand cmd)
        {
            if (phase != MatchPhase.AwaitingPlay)
            {
                return phase == MatchPhase.Ended ? ErrorCode.MatchEnded : ErrorCode.InvalidPhase;
            }

            if (cmd.TurnSeq != turn.TurnSeq)
            {
                return ErrorCode.StaleTurn;
            }

            if (cmd.Seat != turn.Seat)
            {
                return ErrorCode.NotYourTurn;
            }

            PlayerState player = players[cmd.Seat];
            int[] cardIds = cmd.CardIds;
            if (cardIds == null || cardIds.Length == 0 || cardIds.Length > config.MaxCardsPerPlay || cardIds.Length > player.Hand.Count)
            {
                return ErrorCode.IllegalCardCount;
            }

            HashSet<int> seenIds = new HashSet<int>();
            for (int i = 0; i < cardIds.Length; i++)
            {
                int id = cardIds[i];
                if (!seenIds.Add(id) || !HasCardInHand(player, id))
                {
                    return ErrorCode.CardNotInHand;
                }
            }

            return ErrorCode.None;
        }

        internal static ErrorCode ValidateChallenge(
            MatchPhase phase,
            TurnContext turn,
            int lastPlaySeat,
            int lastPlayCount,
            ChallengeCommand cmd)
        {
            if (phase != MatchPhase.AwaitingPlay)
            {
                return phase == MatchPhase.Ended ? ErrorCode.MatchEnded : ErrorCode.InvalidPhase;
            }

            if (cmd.TurnSeq != turn.TurnSeq)
            {
                return ErrorCode.StaleTurn;
            }

            if (lastPlaySeat < 0 || lastPlayCount == 0)
            {
                return cmd.Seat != turn.Seat ? ErrorCode.NotYourTurn : ErrorCode.NoPreviousPlay;
            }

            if (lastPlaySeat == cmd.Seat)
            {
                return ErrorCode.CannotChallengeSelf;
            }

            if (cmd.Seat != turn.Seat)
            {
                return ErrorCode.NotYourTurn;
            }

            return ErrorCode.None;
        }

        internal static ErrorCode ValidatePass(
            MatchPhase phase,
            TurnContext turn,
            IReadOnlyList<PlayerState> players,
            PassCommand cmd)
        {
            if (phase != MatchPhase.AwaitingPlay)
            {
                return phase == MatchPhase.Ended ? ErrorCode.MatchEnded : ErrorCode.InvalidPhase;
            }

            if (cmd.TurnSeq != turn.TurnSeq)
            {
                return ErrorCode.StaleTurn;
            }

            if (cmd.Seat != turn.Seat)
            {
                return ErrorCode.NotYourTurn;
            }

            return players[cmd.Seat].Hand.Count > 0 ? ErrorCode.IllegalCardCount : ErrorCode.None;
        }

        private static bool HasCardInHand(PlayerState player, int cardId)
        {
            IReadOnlyList<Card> hand = player.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].Id == cardId)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
