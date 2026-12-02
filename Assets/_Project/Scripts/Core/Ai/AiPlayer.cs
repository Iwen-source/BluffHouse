#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Core.Replay;

namespace BluffHouse.Core.Ai
{
    /// <summary>AI 玩家执行适配器：只提取公开与自身手牌观测，并通过 MatchStateMachine.Submit 行动。</summary>
    public sealed class AiPlayer
    {
        /// <summary>AI 所控制的座位号。</summary>
        public int Seat { get; }

        /// <summary>策略大脑名称。</summary>
        public string BrainName { get; }

        /// <summary>策略大脑实例。</summary>
        public IAiBrain Brain { get; }

        /// <summary>初始化 AI 玩家。</summary>
        public AiPlayer(int seat, string brainName, IAiBrain brain)
        {
            Seat = seat;
            BrainName = brainName ?? "Unknown";
            Brain = brain ?? throw new ArgumentNullException(nameof(brain));
        }

        /// <summary>根据状态机构造严格隔离的观测对象（绝不包含他人手牌与牌堆信息）。</summary>
        public AiObservation BuildObservation(MatchStateMachine machine)
        {
            if (machine == null)
            {
                throw new ArgumentNullException(nameof(machine));
            }

            IReadOnlyList<PlayerState> players = machine.Players;
            int[] handCounts = new int[players.Count];
            int aliveCount = 0;
            for (int i = 0; i < players.Count; i++)
            {
                handCounts[i] = players[i].Hand.Count;
                if (players[i].IsAlive)
                {
                    aliveCount++;
                }
            }

            IReadOnlyList<Card> myHand = players[Seat].Hand;
            return new AiObservation(
                Seat,
                myHand,
                machine.CurrentTurn.TargetRank,
                machine.LastPlayCount,
                machine.LastPlaySeat,
                aliveCount,
                machine.CurrentTurn.Lap,
                handCounts);
        }

        /// <summary>为本座位做出决策并通过状态机公开 Submit 接口执行，同时记录已执行命令与事件。</summary>
        public CommandResult Act(
            MatchStateMachine machine,
            IEventSink? diagnosticSink,
            out LoggedCommand executedCommand)
        {
            if (machine == null)
            {
                throw new ArgumentNullException(nameof(machine));
            }

            AiObservation obs = BuildObservation(machine);
            AiDecision decision = Brain.Decide(obs);
            diagnosticSink?.Publish(new AiDecided(Seat, BrainName, decision.Action.ToString(), decision.Reason));

            int turnSeq = machine.CurrentTurn.TurnSeq;
            if (decision.Action == AiAction.Challenge)
            {
                executedCommand = new LoggedCommand(turnSeq, Seat, LoggedCommandType.Challenge, null);
                return machine.Submit(new ChallengeCommand(turnSeq, Seat));
            }

            if (decision.Action == AiAction.Pass)
            {
                executedCommand = new LoggedCommand(turnSeq, Seat, LoggedCommandType.Pass, null);
                return machine.Submit(new PassCommand(turnSeq, Seat));
            }

            executedCommand = new LoggedCommand(turnSeq, Seat, LoggedCommandType.PlayCards, decision.CardIds);
            return machine.Submit(new PlayCardsCommand(turnSeq, Seat, decision.CardIds));
        }

        /// <summary>将公开领域事件通知给支持在线统计更新的大脑（如 BayesianBrain）。</summary>
        public void NotifyPublicEvents(IReadOnlyList<DomainEvent> events)
        {
            if (events == null || !(Brain is BayesianBrain bayes))
            {
                return;
            }

            for (int i = 0; i < events.Count; i++)
            {
                if (events[i] is ChallengeResolved resolved)
                {
                    bayes.ObserveChallenge(resolved);
                }
            }
        }
    }
}
