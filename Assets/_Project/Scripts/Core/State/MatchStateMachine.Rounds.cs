#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    public sealed partial class MatchStateMachine
    {
        /// <summary>启动对局：洗牌、发起始手牌、抽取目标点数与首轮起始座位。</summary>
        public void Start()
        {
            if (Phase != MatchPhase.Lobby)
            {
                throw new InvalidOperationException("对局只能从 Lobby 阶段启动。");
            }

            List<DomainEvent> batch = new List<DomainEvent>(12);
            Phase = MatchPhase.Dealing;
            _deck = new Deck(_next);
            Emit(new MatchStarted(Seed, _players.Count), batch);

            for (int i = 0; i < _players.Count; i++)
            {
                PlayerState player = _players[i];
                for (int c = 0; c < _config.StartingHand; c++)
                {
                    player.AddCard(_deck.Draw());
                }

                Emit(new CardsDealt(player.Seat, new List<Card>(player.Hand)), batch);
            }

            Rank targetRank = _roundResolver.DrawNextTargetRank(null);
            int startSeat = _next(_players.Count);
            _playsInRound = 0;
            _lastPlaySeat = -1;
            _lastPlayCards.Clear();
            _tableCards.Clear();
            _lastCommittedTurnSeq = -1;

            Phase = MatchPhase.AwaitingPlay;
            CurrentTurn = new TurnContext(1, startSeat, targetRank, ComputeDeadline(), 1);
            Emit(new TurnStarted(CurrentTurn, targetRank), batch);
        }

        private void ResetRound(int lastActorSeat, List<DomainEvent> batch)
        {
            Phase = MatchPhase.RoundReset;
            RecycleTableCards();
            _playsInRound = 0;
            if (_deck == null)
            {
                throw new InvalidOperationException("牌堆尚未初始化。");
            }

            _roundResolver.RefillAliveHands(_players, _deck, e => Emit(e, batch));
            Rank nextRank = _roundResolver.DrawNextTargetRank(CurrentTurn.TargetRank);
            int startSeat = _roundResolver.FindNextAliveSeat(_players, lastActorSeat);
            Emit(new RoundReset(nextRank, startSeat), batch);

            Phase = MatchPhase.AwaitingPlay;
            CurrentTurn = new TurnContext(CurrentTurn.TurnSeq + 1, startSeat, nextRank, ComputeDeadline(), 1);
            Emit(new TurnStarted(CurrentTurn, nextRank), batch);
        }

        private void RecycleTableCards()
        {
            if (_tableCards.Count > 0 && _deck != null)
            {
                _deck.Discard(_tableCards);
                _tableCards.Clear();
            }

            _lastPlayCards.Clear();
            _lastPlaySeat = -1;
        }

        private long ComputeDeadline()
        {
            return _nowUnixMs + (_config.TurnSeconds * 1000L);
        }

        private void Emit(DomainEvent domainEvent, List<DomainEvent> batch)
        {
            batch.Add(domainEvent);
            _sink.Publish(domainEvent);
        }
    }
}
