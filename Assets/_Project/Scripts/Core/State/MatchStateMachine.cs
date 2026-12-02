#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>吹牛牌局（Liars' Deck）权威对局状态机。纯 C# 实现，不依赖引擎与网络。</summary>
    public sealed class MatchStateMachine
    {
        private readonly MatchConfig _config;
        private readonly DeterministicRng _rng;
        private readonly IEventSink _sink;
        private readonly List<PlayerState> _players;
        private readonly List<Card> _tableCards;
        private readonly List<Card> _lastPlayCards;

        private Deck? _deck;
        private int _lastPlaySeat = -1;
        private int _playsInRound;
        private long _nowUnixMs;

        /// <summary>初始化吹牛牌局对局状态机。</summary>
        /// <param name="config">规则配置参数。</param>
        /// <param name="names">按座位顺序排列的玩家昵称数组。</param>
        /// <param name="seed">确定性随机种子。</param>
        /// <param name="sink">领域事件输出接收器。</param>
        public MatchStateMachine(MatchConfig config, string[] names, int seed, IEventSink sink)
        {
            RuleValidator.ValidateConstructorArgs(config, names, sink);
            _config = config;
            Seed = seed;
            _rng = new DeterministicRng(seed);
            _sink = sink;
            _players = new List<PlayerState>(config.PlayerCount);
            _tableCards = new List<Card>(52);
            _lastPlayCards = new List<Card>(config.MaxCardsPerPlay);

            for (int i = 0; i < config.PlayerCount; i++)
            {
                _players.Add(new PlayerState(i, names[i]));
            }

            Phase = MatchPhase.Lobby;
        }

        /// <summary>当前所处的对局阶段。</summary>
        public MatchPhase Phase { get; private set; }

        /// <summary>本局使用的随机种子。</summary>
        public int Seed { get; }

        /// <summary>当前行动回合上下文。</summary>
        public TurnContext CurrentTurn { get; private set; }

        /// <summary>全体玩家状态只读列表。</summary>
        public IReadOnlyList<PlayerState> Players => _players;

        /// <summary>上一手出牌的声明提示（仅携带目标点数与数量，绝不含真实牌面）。</summary>
        public Card? LastPlayedCardsHint =>
            _lastPlaySeat < 0 || _lastPlayCards.Count == 0
                ? (Card?)null
                : new Card(CurrentTurn.TargetRank, Suit.Spades, _lastPlayCards.Count);

        /// <summary>上一手打出的张数（无上一手时为 0）。</summary>
        public int LastPlayCount => _lastPlayCards.Count;

        /// <summary>上一手出牌者的座位号（无上一手时为 -1）。</summary>
        public int LastPlaySeat => _lastPlaySeat;

        /// <summary>当前抽牌堆剩余张数。</summary>
        public int DeckDrawCount => _deck != null ? _deck.DrawCount : 0;

        /// <summary>当前弃牌堆张数。</summary>
        public int DeckDiscardCount => _deck != null ? _deck.DiscardCount : 0;

        /// <summary>当前桌面已打出但尚未回收的牌张数。</summary>
        public int TableCardCount => _tableCards.Count;

        /// <summary>启动对局：洗牌、发起始手牌、抽取目标点数与首轮起始座位。</summary>
        public void Start()
        {
            if (Phase != MatchPhase.Lobby)
            {
                throw new InvalidOperationException("对局只能从 Lobby 阶段启动。");
            }

            List<DomainEvent> batch = new List<DomainEvent>(12);
            Phase = MatchPhase.Dealing;
            _deck = new Deck(_rng);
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

            Rank targetRank = DrawNextTargetRank(null);
            int startSeat = _rng.Next(_players.Count);
            _playsInRound = 0;
            _lastPlaySeat = -1;
            _lastPlayCards.Clear();
            _tableCards.Clear();

            Phase = MatchPhase.AwaitingPlay;
            CurrentTurn = new TurnContext(1, startSeat, targetRank, ComputeDeadline(), 1);
            Emit(new TurnStarted(CurrentTurn, targetRank), batch);
        }

        /// <summary>提交出牌命令并推进状态机。</summary>
        public CommandResult Submit(PlayCardsCommand cmd)
        {
            ErrorCode err = RuleValidator.ValidatePlay(Phase, CurrentTurn, _config, _players, cmd);
            if (err != ErrorCode.None)
            {
                return CommandResult.Failure(err);
            }

            PlayerState player = _players[cmd.Seat];
            List<DomainEvent> batch = new List<DomainEvent>(12);
            _lastPlayCards.Clear();
            for (int i = 0; i < cmd.CardIds.Length; i++)
            {
                player.TryRemoveCardById(cmd.CardIds[i], out Card removed);
                _lastPlayCards.Add(removed);
                _tableCards.Add(removed);
            }

            _lastPlaySeat = cmd.Seat;
            _playsInRound++;
            Emit(new PlayAccepted(cmd.Seat, _lastPlayCards.Count, CurrentTurn.TargetRank, cmd.TurnSeq), batch);

            int aliveCount = CountAlivePlayers();
            bool reachedMaxLaps = _config.MaxLaps > 0 && _playsInRound >= aliveCount * _config.MaxLaps;
            if (player.Hand.Count == 0 || reachedMaxLaps)
            {
                ResetRound(cmd.Seat, batch);
            }
            else
            {
                int nextSeat = FindNextAliveSeat(cmd.Seat);
                int nextLap = (_playsInRound / aliveCount) + 1;
                CurrentTurn = new TurnContext(CurrentTurn.TurnSeq + 1, nextSeat, CurrentTurn.TargetRank, ComputeDeadline(), nextLap);
                Emit(new TurnStarted(CurrentTurn, CurrentTurn.TargetRank), batch);
            }

            return CommandResult.Success(batch);
        }

        /// <summary>提交质疑命令，翻开上一手牌并执行俄罗斯轮盘结算。</summary>
        public CommandResult Submit(ChallengeCommand cmd)
        {
            ErrorCode err = RuleValidator.ValidateChallenge(Phase, CurrentTurn, _lastPlaySeat, _lastPlayCards.Count, cmd);
            if (err != ErrorCode.None)
            {
                return CommandResult.Failure(err);
            }

            List<DomainEvent> batch = new List<DomainEvent>(16);
            Phase = MatchPhase.Resolving;

            List<Card> revealed = new List<Card>(_lastPlayCards);
            bool lieDetected = false;
            for (int i = 0; i < revealed.Count; i++)
            {
                if (revealed[i].Rank != CurrentTurn.TargetRank)
                {
                    lieDetected = true;
                    break;
                }
            }

            int targetSeat = _lastPlaySeat;
            int loserSeat = lieDetected ? targetSeat : cmd.Seat;
            Emit(new ChallengeResolved(cmd.Seat, targetSeat, revealed, lieDetected, loserSeat), batch);

            Phase = MatchPhase.Roulette;
            ResolveRoulette(loserSeat, cmd.Seat, batch);
            return CommandResult.Success(batch);
        }

        /// <summary>提交过牌命令（仅当手牌为空且当前轮到该玩家时合法）。</summary>
        public CommandResult Submit(PassCommand cmd)
        {
            ErrorCode err = RuleValidator.ValidatePass(Phase, CurrentTurn, _players, cmd);
            if (err != ErrorCode.None)
            {
                return CommandResult.Failure(err);
            }

            List<DomainEvent> batch = new List<DomainEvent>(12);
            ResetRound(cmd.Seat, batch);
            return CommandResult.Success(batch);
        }

        /// <summary>推进状态机时钟；若当前回合已超时，自动通过 Submit 执行最小合法动作。</summary>
        /// <param name="nowUnixMs">当前 Unix 毫秒时间戳。</param>
        public void Tick(long nowUnixMs)
        {
            _nowUnixMs = nowUnixMs;
            if (Phase != MatchPhase.AwaitingPlay || nowUnixMs < CurrentTurn.DeadlineUnixMs)
            {
                return;
            }

            PlayerState player = _players[CurrentTurn.Seat];
            if (player.Hand.Count == 0)
            {
                Submit(new PassCommand(CurrentTurn.TurnSeq, player.Seat));
                return;
            }

            int chosenCardId = player.Hand[0].Id;
            for (int i = 0; i < player.Hand.Count; i++)
            {
                if (player.Hand[i].Rank == CurrentTurn.TargetRank)
                {
                    chosenCardId = player.Hand[i].Id;
                    break;
                }
            }

            Submit(new PlayCardsCommand(CurrentTurn.TurnSeq, player.Seat, new[] { chosenCardId }));
        }

        private void ResolveRoulette(int loserSeat, int actorSeat, List<DomainEvent> batch)
        {
            int chamberIndex = _rng.Next(_config.Chambers);
            bool survived = chamberIndex >= _config.Bullets;
            Emit(new RouletteResult(loserSeat, survived, chamberIndex, _config.Chambers), batch);

            if (!survived)
            {
                PlayerState loser = _players[loserSeat];
                loser.Eliminate();
                List<Card> discarded = loser.ClearHand();
                if (discarded.Count > 0 && _deck != null)
                {
                    _deck.Discard(discarded);
                }

                Emit(new PlayerEliminated(loserSeat), batch);
            }

            if (CountAlivePlayers() <= 1)
            {
                RecycleTableCards();
                Phase = MatchPhase.Ended;
                Emit(new MatchEnded(FindFirstAliveSeat()), batch);
                return;
            }

            ResetRound(actorSeat, batch);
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

            for (int i = 0; i < _players.Count; i++)
            {
                PlayerState player = _players[i];
                if (!player.IsAlive)
                {
                    continue;
                }

                while (player.Hand.Count < _config.StartingHand)
                {
                    player.AddCard(_deck.Draw());
                }

                Emit(new CardsDealt(player.Seat, new List<Card>(player.Hand)), batch);
            }

            Rank nextRank = DrawNextTargetRank(CurrentTurn.TargetRank);
            int startSeat = FindNextAliveSeat(lastActorSeat);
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

        private Rank DrawNextTargetRank(Rank? previousRank)
        {
            if (!previousRank.HasValue)
            {
                return (Rank)(_rng.Next(13) + 1);
            }

            int prevValue = (int)previousRank.Value;
            int offset = _rng.Next(12) + 1;
            return (Rank)(((prevValue - 1 + offset) % 13) + 1);
        }

        private int FindNextAliveSeat(int fromSeat)
        {
            int count = _players.Count;
            for (int step = 1; step <= count; step++)
            {
                int candidate = (fromSeat + step) % count;
                if (_players[candidate].IsAlive)
                {
                    return candidate;
                }
            }

            return fromSeat;
        }

        private int FindFirstAliveSeat()
        {
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i].IsAlive)
                {
                    return i;
                }
            }

            return -1;
        }

        private int CountAlivePlayers()
        {
            int alive = 0;
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i].IsAlive)
                {
                    alive++;
                }
            }

            return alive;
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
