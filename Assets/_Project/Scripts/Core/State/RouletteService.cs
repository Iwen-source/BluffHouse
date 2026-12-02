#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>俄罗斯轮盘结算服务，负责确定性抽膛、淘汰处理与断线重连结果缓存（R12/R14）。</summary>
    internal sealed class RouletteService
    {
        private readonly MatchConfig _config;
        private readonly DeterministicRng _rng;
        private readonly List<RouletteResult> _history = new List<RouletteResult>(8);

        internal RouletteService(MatchConfig config, DeterministicRng rng)
        {
            _config = config;
            _rng = rng;
        }

        internal IReadOnlyList<RouletteResult> History => _history;

        internal RouletteResult? Latest => _history.Count > 0 ? _history[_history.Count - 1] : null;

        internal RouletteResult SpinAndApply(
            int loserSeat,
            IReadOnlyList<PlayerState> players,
            Deck? deck,
            Action<DomainEvent> emit)
        {
            int chamberIndex = _rng.Next(_config.Chambers);
            bool survived = chamberIndex >= _config.Bullets;
            RouletteResult result = new RouletteResult(loserSeat, survived, chamberIndex, _config.Chambers);
            _history.Add(result);
            emit(result);

            if (!survived)
            {
                PlayerState loser = players[loserSeat];
                loser.Eliminate();
                List<Card> discarded = loser.ClearHand();
                if (discarded.Count > 0 && deck != null)
                {
                    deck.Discard(discarded);
                }

                emit(new PlayerEliminated(loserSeat));
            }

            return result;
        }
    }
}
