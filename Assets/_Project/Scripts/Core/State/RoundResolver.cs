#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>轮次重置与目标点数抽取辅助服务，负责弃牌回收、补满手牌与不重复目标点数。</summary>
    internal sealed class RoundResolver
    {
        private readonly MatchConfig _config;
        private readonly DeterministicRng _rng;

        internal RoundResolver(MatchConfig config, DeterministicRng rng)
        {
            _config = config;
            _rng = rng;
        }

        internal Rank DrawNextTargetRank(Rank? previousRank)
        {
            if (!previousRank.HasValue)
            {
                return (Rank)(_rng.Next(13) + 1);
            }

            int prevValue = (int)previousRank.Value;
            int offset = _rng.Next(12) + 1;
            return (Rank)(((prevValue - 1 + offset) % 13) + 1);
        }

        internal int FindNextAliveSeat(IReadOnlyList<PlayerState> players, int fromSeat)
        {
            int count = players.Count;
            for (int step = 1; step <= count; step++)
            {
                int candidate = (fromSeat + step) % count;
                if (players[candidate].IsAlive)
                {
                    return candidate;
                }
            }

            return fromSeat;
        }

        internal int FindFirstAliveSeat(IReadOnlyList<PlayerState> players)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsAlive)
                {
                    return i;
                }
            }

            return -1;
        }

        internal int CountAlivePlayers(IReadOnlyList<PlayerState> players)
        {
            int alive = 0;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsAlive)
                {
                    alive++;
                }
            }

            return alive;
        }

        internal void RefillAliveHands(IReadOnlyList<PlayerState> players, Deck deck, Action<DomainEvent> emit)
        {
            for (int i = 0; i < players.Count; i++)
            {
                PlayerState player = players[i];
                if (!player.IsAlive)
                {
                    continue;
                }

                while (player.Hand.Count < _config.StartingHand)
                {
                    player.AddCard(deck.Draw());
                }

                emit(new CardsDealt(player.Seat, new List<Card>(player.Hand)));
            }
        }
    }
}
