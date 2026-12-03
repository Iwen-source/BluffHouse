#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Core.Ai;
using BluffHouse.Core.Replay;
using BluffHouse.Net.Protocol;

namespace BluffHouse.Net.Server
{
    public sealed partial class MatchServer
    {
        private readonly PresentationGate _gate = new PresentationGate();
        private float _presentationDelayScale = 1f;
        private TurnStarted? _pendingTurnStart;
        private long _pendingGateReleaseMs;
        private long _activeTurnDeadlineMs;
        private long _aiThinkUntilMs;
        private int _aiThinkScheduledTurnSeq = -1;
        private int _roundCounter = 1;
        private long _turnTimeoutMs = 25000L;

        /// <summary>演出与 AI 节奏时长缩放系数（默认 1.0；单元测试与 PlayMode 测试可设为 0 加速）。</summary>
        public float PresentationDelayScale
        {
            get => _presentationDelayScale;
            set => _presentationDelayScale = value < 0f ? 0f : value;
        }

        /// <summary>当前演出门控释放时间戳（Unix 毫秒）。</summary>
        public long GateReleaseUnixMs => _gate.ReleaseUnixMs;

        /// <summary>当前生效的回合超时截止时间戳（从演出释放时刻起算）。</summary>
        public long ActiveTurnDeadlineUnixMs => _activeTurnDeadlineMs;

        /// <summary>服务端权威节奏日志回调（供测试与诊断采集完整时间戳）。</summary>
        public event Action<string>? OnPacingLog;

        private void ResetPacingForMatch(long nowMs, int turnSeconds)
        {
            _gate.Reset(nowMs);
            _pendingTurnStart = null;
            _pendingGateReleaseMs = nowMs;
            _turnTimeoutMs = Math.Max(1, turnSeconds) * 1000L;
            _activeTurnDeadlineMs = nowMs + _turnTimeoutMs;
            _aiThinkUntilMs = 0L;
            _aiThinkScheduledTurnSeq = -1;
            _roundCounter = 1;
        }

        private void DispatchEventsWithPacing(IReadOnlyList<DomainEvent> events)
        {
            if (_machine == null || events.Count == 0) return;

            TurnStarted? turnStarted = null;
            List<DomainEvent> immediate = new List<DomainEvent>(events.Count);
            for (int i = 0; i < events.Count; i++)
            {
                DomainEvent evt = events[i];
                if (evt is RoundReset) _roundCounter++;
                if (evt is TurnStarted ts)
                {
                    turnStarted = ts;
                }
                else
                {
                    immediate.Add(evt);
                }
            }

            long releaseMs = _gate.ExtendForEvents(_nowMs, events, _presentationDelayScale, out long addedMs);
            if (immediate.Count > 0)
            {
                _dispatcher.DispatchEvents(_machine, _matchSeatToLobbySeat, immediate);
                EmitPacingLog($"t={_nowMs}ms events={FormatEventNames(immediate)} gateExtend=+{addedMs}ms gateRelease={releaseMs}ms");
            }

            if (turnStarted != null)
            {
                if (releaseMs <= _nowMs)
                {
                    ReleaseTurnStart(turnStarted, _nowMs);
                }
                else
                {
                    _pendingTurnStart = turnStarted;
                    _pendingGateReleaseMs = releaseMs;
                }
            }
        }

        private void ReleaseTurnStart(TurnStarted ts, long releaseMs)
        {
            if (_machine == null) return;
            long deadlineMs = releaseMs + _turnTimeoutMs;
            _activeTurnDeadlineMs = deadlineMs;
            _pendingTurnStart = null;
            _aiThinkScheduledTurnSeq = -1;

            _dispatcher.BroadcastTurnStart(_machine, ts, deadlineMs);
            EmitPacingLog(
                $"t={_nowMs}ms TurnStart turnSeq={ts.Context.TurnSeq} seat={ts.Context.Seat} gateRelease={releaseMs}ms deadline={deadlineMs}ms (window=+{deadlineMs - releaseMs}ms)");
        }

        private void AdvancePacingOnPoll(long nowMs)
        {
            if (_machine == null || _machine.Phase != MatchPhase.AwaitingPlay) return;

            if (_pendingTurnStart != null && nowMs >= _pendingGateReleaseMs)
            {
                ReleaseTurnStart(_pendingTurnStart, _pendingGateReleaseMs);
            }
        }

        private void HandlePacedTimerTick(long nowMs)
        {
            if (_machine == null || _matchEventLog == null || _machine.Phase != MatchPhase.AwaitingPlay) return;

            if (_pendingTurnStart != null)
            {
                if (nowMs < _pendingGateReleaseMs) return;
                ReleaseTurnStart(_pendingTurnStart, _pendingGateReleaseMs);
            }

            if (_gate.IsLocked(nowMs)) return;

            int activeMatchSeat = _machine.CurrentTurn.Seat;
            SeatRegistration? reg = _registry.GetSeat(_matchSeatToLobbySeat[activeMatchSeat]);
            if (reg != null && (reg.IsBot || !reg.IsConnected) && _autoAis.TryGetValue(activeMatchSeat, out AiPlayer? ai))
            {
                int seq = _machine.CurrentTurn.TurnSeq;
                if (_aiThinkScheduledTurnSeq != seq)
                {
                    long thinkMs = PresentationGate.ComputeAiThinkDelayMs(_roundCounter, activeMatchSeat, _presentationDelayScale);
                    _aiThinkUntilMs = nowMs + thinkMs;
                    _aiThinkScheduledTurnSeq = seq;
                    if (thinkMs > 0L)
                    {
                        EmitPacingLog($"t={nowMs}ms AI_ThinkStart round={_roundCounter} seat={activeMatchSeat} delay={thinkMs}ms actAt={_aiThinkUntilMs}ms");
                        return;
                    }
                }

                if (nowMs < _aiThinkUntilMs) return;

                _aiThinkScheduledTurnSeq = -1;
                CommandResult aiRes = ai.Act(_machine, null, out LoggedCommand _);
                if (aiRes.Ok)
                {
                    EmitPacingLog($"t={nowMs}ms AI_Act seat={activeMatchSeat} events={FormatEventNames(aiRes.Events)}");
                    DispatchEventsWithPacing(aiRes.Events);
                }

                return;
            }

            if (nowMs < _activeTurnDeadlineMs) return;

            int beforeCount = _matchEventLog.Count;
            long coreTriggerMs = Math.Max(nowMs, _machine.CurrentTurn.DeadlineUnixMs);
            _machine.Tick(coreTriggerMs);
            if (_matchEventLog.Count > beforeCount) DispatchNewLogEvents(beforeCount);
        }

        private void EmitPacingLog(string line)
        {
            OnPacingLog?.Invoke(line);
        }

        private static string FormatEventNames(IReadOnlyList<DomainEvent> events)
        {
            string[] names = new string[events.Count];
            for (int i = 0; i < events.Count; i++) names[i] = events[i].GetType().Name;
            return string.Join(",", names);
        }
    }
}
