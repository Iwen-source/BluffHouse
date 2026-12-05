#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>领域事件抽象基类，所有规则状态变更均通过领域事件向外发布。</summary>
    public abstract class DomainEvent
    {
    }

    /// <summary>对局开始事件。</summary>
    public sealed class MatchStarted : DomainEvent
    {
        /// <summary>仅确定性对局记录的随机种子，正式对局为空。</summary>
        public int? Seed { get; }

        /// <summary>本局参与人数。</summary>
        public int PlayerCount { get; }

        /// <summary>初始化对局开始事件。</summary>
        public MatchStarted(int? seed, int playerCount)
        {
            Seed = seed;
            PlayerCount = playerCount;
        }
    }

    /// <summary>私有发牌事件（网络层只允许单播给对应座位）。</summary>
    public sealed class CardsDealt : DomainEvent
    {
        /// <summary>接收手牌的座位号。</summary>
        public int Seat { get; }

        /// <summary>该座位本次获得的完整手牌或新发手牌集合。</summary>
        public IReadOnlyList<Card> Cards { get; }

        /// <summary>初始化发牌事件。</summary>
        public CardsDealt(int seat, IReadOnlyList<Card> cards)
        {
            Seat = seat;
            Cards = cards ?? Array.Empty<Card>();
        }
    }

    /// <summary>回合开始事件。</summary>
    public sealed class TurnStarted : DomainEvent
    {
        /// <summary>当前回合上下文。</summary>
        public TurnContext Context { get; }

        /// <summary>本轮声明目标点数。</summary>
        public Rank TargetRank { get; }

        /// <summary>初始化回合开始事件。</summary>
        public TurnStarted(TurnContext context, Rank targetRank)
        {
            Context = context;
            TargetRank = targetRank;
        }
    }

    /// <summary>出牌受理事件（仅包含数量与声明点数，严禁包含牌面）。</summary>
    public sealed class PlayAccepted : DomainEvent
    {
        /// <summary>出牌玩家座位号。</summary>
        public int Seat { get; }

        /// <summary>本次打出的张数。</summary>
        public int Count { get; }

        /// <summary>声明点数。</summary>
        public Rank Claim { get; }

        /// <summary>该次出牌对应的回合序号。</summary>
        public int TurnSeq { get; }

        /// <summary>初始化出牌受理事件。</summary>
        public PlayAccepted(int seat, int count, Rank claim, int turnSeq)
        {
            Seat = seat;
            Count = count;
            Claim = claim;
            TurnSeq = turnSeq;
        }
    }

    /// <summary>质疑结算事件（此时公开被质疑一手牌的牌面）。</summary>
    public sealed class ChallengeResolved : DomainEvent
    {
        /// <summary>发起质疑的座位号。</summary>
        public int ChallengerSeat { get; }

        /// <summary>被质疑的出牌者座位号。</summary>
        public int TargetSeat { get; }

        /// <summary>翻开的牌面列表。</summary>
        public IReadOnlyList<Card> Revealed { get; }

        /// <summary>是否检测到撒谎（任意一张不等于目标点数即为 true）。</summary>
        public bool LieDetected { get; }

        /// <summary>本轮质疑失败、需进入轮盘的座位号。</summary>
        public int LoserSeat { get; }

        /// <summary>初始化质疑结算事件。</summary>
        public ChallengeResolved(
            int challengerSeat,
            int targetSeat,
            IReadOnlyList<Card> revealed,
            bool lieDetected,
            int loserSeat)
        {
            ChallengerSeat = challengerSeat;
            TargetSeat = targetSeat;
            Revealed = revealed ?? Array.Empty<Card>();
            LieDetected = lieDetected;
            LoserSeat = loserSeat;
        }
    }

    /// <summary>俄罗斯轮盘结果事件。</summary>
    public sealed class RouletteResult : DomainEvent
    {
        /// <summary>触发本次轮盘结算的回合序号。</summary>
        public int TurnSeq { get; }

        /// <summary>扣动扳机的座位号。</summary>
        public int Seat { get; }

        /// <summary>是否存活（true 表示空枪，false 表示中弹）。</summary>
        public bool Survived { get; }

        /// <summary>本次命中的弹膛编号（0..Chambers-1）。</summary>
        public int ChamberIndex { get; }

        /// <summary>总弹膛数。</summary>
        public int Chambers { get; }

        /// <summary>初始化轮盘结果事件。</summary>
        public RouletteResult(int turnSeq, int seat, bool survived, int chamberIndex, int chambers)
        {
            TurnSeq = turnSeq;
            Seat = seat;
            Survived = survived;
            ChamberIndex = chamberIndex;
            Chambers = chambers;
        }
    }

    /// <summary>玩家淘汰出局事件。</summary>
    public sealed class PlayerEliminated : DomainEvent
    {
        /// <summary>被淘汰的座位号。</summary>
        public int Seat { get; }

        /// <summary>初始化玩家淘汰事件。</summary>
        public PlayerEliminated(int seat)
        {
            Seat = seat;
        }
    }

    /// <summary>轮次重置事件（补牌并切换新目标点数）。</summary>
    public sealed class RoundReset : DomainEvent
    {
        /// <summary>新一轮的目标点数。</summary>
        public Rank TargetRank { get; }

        /// <summary>新一轮的起始行动座位号。</summary>
        public int StartSeat { get; }

        /// <summary>初始化轮次重置事件。</summary>
        public RoundReset(Rank targetRank, int startSeat)
        {
            TargetRank = targetRank;
            StartSeat = startSeat;
        }
    }

    /// <summary>对局结束事件。</summary>
    public sealed class MatchEnded : DomainEvent
    {
        /// <summary>最终获胜者的座位号。</summary>
        public int WinnerSeat { get; }

        /// <summary>初始化对局结束事件。</summary>
        public MatchEnded(int winnerSeat)
        {
            WinnerSeat = winnerSeat;
        }
    }

    /// <summary>AI 决策诊断事件（通过 IEventSink 输出，不直接写控制台日志）。</summary>
    public sealed class AiDecided : DomainEvent
    {
        /// <summary>AI 所在座位号。</summary>
        public int Seat { get; }

        /// <summary>大脑名称。</summary>
        public string BrainName { get; }

        /// <summary>选择的动作名称。</summary>
        public string Action { get; }

        /// <summary>简短可解释决策理由。</summary>
        public string Reason { get; }

        /// <summary>初始化 AI 决策事件。</summary>
        public AiDecided(int seat, string brainName, string action, string reason)
        {
            Seat = seat;
            BrainName = brainName ?? string.Empty;
            Action = action ?? string.Empty;
            Reason = reason ?? string.Empty;
        }
    }
}
