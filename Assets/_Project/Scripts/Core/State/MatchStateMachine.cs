#nullable enable

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace BluffHouse.Core
{
    /// <summary>吹牛牌局（Liars' Deck）权威对局状态机。纯 C# 实现，不依赖引擎与网络。</summary>
    public sealed class MatchStateMachine
    {
        private enum CommandKind { None = 0, Play = 1, Challenge = 2, Pass = 3 }

        private readonly MatchConfig _config;
        private readonly Func<int, int> _next;
        private readonly IEventSink _sink;
        private readonly RouletteService _roulette;
        private readonly RoundResolver _roundResolver;
        private readonly List<PlayerState> _players;
        private readonly List<Card> _tableCards;
        private readonly List<Card> _lastPlayCards;

        private Deck? _deck;
        private int _lastPlaySeat = -1;
        private int _playsInRound;
        private long _nowUnixMs;

        private int _lastCommittedTurnSeq = -1;
        private int _lastCommittedSeat = -1;
        private CommandKind _lastCommittedKind = CommandKind.None;
        private int[]? _lastCommittedCardIds;
        private CommandResult _lastCommittedResult;

        /// <summary>使用显式种子初始化可重放的确定性对局。</summary>
        public MatchStateMachine(MatchConfig config, string[] names, int seed, IEventSink sink)
            : this(config, names, seed, new DeterministicRng(seed).Next, sink)
        { }

        /// <summary>使用系统安全随机源初始化正式对局。</summary>
        public MatchStateMachine(MatchConfig config, string[] names, IEventSink sink)
            : this(config, names, null, RandomNumberGenerator.GetInt32, sink)
        { }

        private MatchStateMachine(MatchConfig config, string[] names, int? seed, Func<int, int> next, IEventSink sink)
        {
            RuleValidator.ValidateConstructorArgs(config, names, sink);
            _config = config;
            Seed = seed;
            _next = next;
            _sink = sink;
            _roulette = new RouletteService(config, _next);
            _roundResolver = new RoundResolver(config, _next);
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

        /// <summary>仅确定性对局使用的本地种子，正式对局为空。</summary>
        public int? Seed { get; }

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

        /// <summary>已缓存的全部轮盘结果历史（供断线重连后补播，对应 R12）。</summary>
        public IReadOnlyList<RouletteResult> CachedRouletteResults => _roulette.History;

        /// <summary>最近一次轮盘结果（无记录时为 null）。</summary>
        public RouletteResult? LastRouletteResult => _roulette.Latest;

        /// <summary>更新指定座位的在线连接状态（不影响权威结算照常执行）。</summary>
        public void SetPlayerConnection(int seat, bool isConnected)
        {
            if (seat < 0 || seat >= _players.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(seat), "座位号超出范围。");
            }

            _players[seat].SetConnected(isConnected);
        }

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

        /// <summary>提交出牌命令并推进状态机（同一回合重复提交相同命令按 R07 幂等返回上次结果）。</summary>
        public CommandResult Submit(PlayCardsCommand cmd)
        {
            if (TryGetIdempotentResult(cmd.TurnSeq, cmd.Seat, CommandKind.Play, cmd.CardIds, out CommandResult cached))
            {
                return cached;
            }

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

            int aliveCount = _roundResolver.CountAlivePlayers(_players);
            bool reachedMaxLaps = _config.MaxLaps > 0 && _playsInRound >= aliveCount * _config.MaxLaps;
            bool immediateEmptyReset = player.Hand.Count == 0 && !_config.DeferResetOnEmptyHand;

            if (immediateEmptyReset || reachedMaxLaps)
            {
                ResetRound(cmd.Seat, batch);
            }
            else
            {
                int nextSeat = _roundResolver.FindNextAliveSeat(_players, cmd.Seat);
                int nextLap = (_playsInRound / aliveCount) + 1;
                CurrentTurn = new TurnContext(CurrentTurn.TurnSeq + 1, nextSeat, CurrentTurn.TargetRank, ComputeDeadline(), nextLap);
                Emit(new TurnStarted(CurrentTurn, CurrentTurn.TargetRank), batch);
            }

            CommandResult result = CommandResult.Success(batch);
            RecordCommitted(cmd.TurnSeq, cmd.Seat, CommandKind.Play, cmd.CardIds, result);
            return result;
        }

        /// <summary>提交质疑命令，翻开上一手牌并执行俄罗斯轮盘结算（支持 R07 幂等）。</summary>
        public CommandResult Submit(ChallengeCommand cmd)
        {
            if (TryGetIdempotentResult(cmd.TurnSeq, cmd.Seat, CommandKind.Challenge, null, out CommandResult cached))
            {
                return cached;
            }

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
            _roulette.SpinAndApply(loserSeat, _players, _deck, e => Emit(e, batch));

            if (_roundResolver.CountAlivePlayers(_players) <= 1)
            {
                RecycleTableCards();
                Phase = MatchPhase.Ended;
                Emit(new MatchEnded(_roundResolver.FindFirstAliveSeat(_players)), batch);
            }
            else
            {
                ResetRound(cmd.Seat, batch);
            }

            CommandResult result = CommandResult.Success(batch);
            RecordCommitted(cmd.TurnSeq, cmd.Seat, CommandKind.Challenge, null, result);
            return result;
        }

        /// <summary>提交过牌命令（仅当手牌为空且当前轮到该玩家时合法，支持 R07 幂等）。</summary>
        public CommandResult Submit(PassCommand cmd)
        {
            if (TryGetIdempotentResult(cmd.TurnSeq, cmd.Seat, CommandKind.Pass, null, out CommandResult cached))
            {
                return cached;
            }

            ErrorCode err = RuleValidator.ValidatePass(Phase, CurrentTurn, _players, cmd);
            if (err != ErrorCode.None)
            {
                return CommandResult.Failure(err);
            }

            List<DomainEvent> batch = new List<DomainEvent>(12);
            ResetRound(cmd.Seat, batch);

            CommandResult result = CommandResult.Success(batch);
            RecordCommitted(cmd.TurnSeq, cmd.Seat, CommandKind.Pass, null, result);
            return result;
        }

        /// <summary>推进状态机时钟；若当前回合已超时，自动通过 Submit 执行最小合法动作。</summary>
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

        private bool TryGetIdempotentResult(
            int turnSeq,
            int seat,
            CommandKind kind,
            int[]? cardIds,
            out CommandResult result)
        {
            if (_lastCommittedTurnSeq >= 0 &&
                turnSeq == _lastCommittedTurnSeq &&
                seat == _lastCommittedSeat &&
                kind == _lastCommittedKind &&
                AreSameIds(_lastCommittedCardIds, cardIds))
            {
                result = _lastCommittedResult;
                return true;
            }

            result = default(CommandResult);
            return false;
        }

        private void RecordCommitted(int turnSeq, int seat, CommandKind kind, int[]? cardIds, CommandResult result)
        {
            _lastCommittedTurnSeq = turnSeq;
            _lastCommittedSeat = seat;
            _lastCommittedKind = kind;
            _lastCommittedCardIds = cardIds != null ? (int[])cardIds.Clone() : null;
            _lastCommittedResult = result;
        }

        private static bool AreSameIds(int[]? left, int[]? right)
        {
            if (left == null && right == null)
            {
                return true;
            }

            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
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
