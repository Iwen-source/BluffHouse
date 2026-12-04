#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Session;

namespace BluffHouse.Net.Server
{
    /// <summary>服务端领域事件转译与私有信息隔离分发器：确保 DealPrivate 严格单播、公开事件无牌面广播。</summary>
    internal sealed class ServerEventDispatcher
    {
        private readonly INetworkSession _session;
        private readonly ClientRegistry _registry;

        internal ServerEventDispatcher(INetworkSession session, ClientRegistry registry)
        {
            _session = session;
            _registry = registry;
        }

        internal void SendTo(int connectionId, INetMessage msg)
        {
            _session.SendToClient(connectionId, MessageCodec.Encode(msg));
        }

        internal void Broadcast(INetMessage msg)
        {
            _session.BroadcastToClients(MessageCodec.Encode(msg));
        }

        internal void DispatchEvents(
            MatchStateMachine machine,
            IReadOnlyList<int> matchSeatToLobbySeat,
            IReadOnlyList<DomainEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                switch (events[i])
                {
                    case CardsDealt dealt:
                        SendDealPrivate(dealt, matchSeatToLobbySeat);
                        break;
                    case TurnStarted ts:
                        bool canChallenge = machine.LastPlaySeat >= 0 && machine.LastPlaySeat != ts.Context.Seat;
                        Broadcast(new TurnStartMsg(
                            ts.Context.TurnSeq, (byte)ts.Context.Seat, (byte)ts.TargetRank,
                            ts.Context.DeadlineUnixMs, (byte)ts.Context.Lap, canChallenge));
                        break;
                    case PlayAccepted pa:
                        Broadcast(new PlayAcceptedMsg(pa.TurnSeq, (byte)pa.Seat, (byte)pa.Count, (byte)pa.Claim));
                        break;
                    case ChallengeResolved cr:
                        Broadcast(new ChallengeResolvedMsg(
                            (byte)cr.ChallengerSeat, (byte)cr.TargetSeat, ExtractCardIds(cr.Revealed),
                            cr.LieDetected, (byte)cr.LoserSeat));
                        break;
                    case RouletteResult rr:
                        Broadcast(new RouletteResultMsg((byte)rr.Seat, rr.Survived, (byte)rr.ChamberIndex, (byte)rr.Chambers));
                        break;
                    case PlayerEliminated pe:
                        Broadcast(new PlayerEliminatedMsg((byte)pe.Seat, 0));
                        break;
                    case RoundReset rrEvt:
                        Broadcast(new RoundResetMsg((byte)rrEvt.TargetRank, (byte)rrEvt.StartSeat, BuildHandCounts(machine)));
                        break;
                    case MatchEnded me:
                        Broadcast(new MatchEndedMsg((byte)me.WinnerSeat));
                        break;
                }
            }
        }

        internal void BroadcastPrivateSnapshots(
            MatchStateMachine machine,
            IReadOnlyList<int> matchSeatToLobbySeat,
            long overrideDeadlineMs = -1L,
            MatchPhase? overridePhase = null)
        {
            for (int matchSeat = 0; matchSeat < matchSeatToLobbySeat.Count; matchSeat++)
            {
                SeatRegistration? reg = _registry.GetSeat(matchSeatToLobbySeat[matchSeat]);
                if (reg != null && reg.IsConnected && reg.ConnectionId >= 0)
                {
                    SendPrivateSnapshot(machine, reg.ConnectionId, matchSeat, overrideDeadlineMs, overridePhase);
                }
            }
        }

        internal void SendPrivateSnapshot(
            MatchStateMachine machine,
            int connectionId,
            int matchSeat,
            long overrideDeadlineMs = -1L,
            MatchPhase? overridePhase = null)
        {
            byte[] handCounts = BuildHandCounts(machine);
            byte[] aliveFlags = new byte[4];
            for (int i = 0; i < machine.Players.Count && i < 4; i++)
            {
                aliveFlags[i] = machine.Players[i].IsAlive ? (byte)1 : (byte)0;
            }

            bool canChallenge = machine.LastPlaySeat >= 0 && machine.LastPlaySeat != machine.CurrentTurn.Seat;
            int[] myCards = ExtractCardIds(machine.Players[matchSeat].Hand);
            if (matchSeat >= 0 && matchSeat < 4 && handCounts[matchSeat] != myCards.Length)
            {
                UnityEngine.Debug.LogError(
                    $"[INVARIANT] ServerSnapshotMismatch turnSeq={machine.CurrentTurn.TurnSeq} seat={matchSeat} phase={machine.Phase} handCounts[seat]={handCounts[matchSeat]} myCards.Length={myCards.Length}");
            }

            sbyte lastPlaySeat = machine.LastPlaySeat >= 0 ? (sbyte)machine.LastPlaySeat : (sbyte)-1;
            long deadline = overrideDeadlineMs > 0L ? overrideDeadlineMs : machine.CurrentTurn.DeadlineUnixMs;
            byte phaseByte = (byte)(overridePhase ?? machine.Phase);
            SendTo(connectionId, new SnapshotMsg(
                machine.CurrentTurn.TurnSeq, phaseByte, (byte)machine.CurrentTurn.TargetRank,
                (byte)machine.CurrentTurn.Seat, (byte)machine.LastPlayCount, canChallenge,
                handCounts, aliveFlags, myCards, lastPlaySeat, deadline));
        }

        internal void BroadcastTurnStart(MatchStateMachine machine, TurnStarted ts, long overrideDeadlineMs)
        {
            bool canChallenge = machine.LastPlaySeat >= 0 && machine.LastPlaySeat != ts.Context.Seat;
            Broadcast(new TurnStartMsg(
                ts.Context.TurnSeq, (byte)ts.Context.Seat, (byte)ts.TargetRank,
                overrideDeadlineMs, (byte)ts.Context.Lap, canChallenge));
        }

        internal void SendCurrentTurnStart(MatchStateMachine machine, int connectionId, long overrideDeadlineMs = -1L)
        {
            if (machine.Phase != MatchPhase.AwaitingPlay) return;
            bool canChallenge = machine.LastPlaySeat >= 0 && machine.LastPlaySeat != machine.CurrentTurn.Seat;
            long deadline = overrideDeadlineMs > 0L ? overrideDeadlineMs : machine.CurrentTurn.DeadlineUnixMs;
            SendTo(connectionId, new TurnStartMsg(
                machine.CurrentTurn.TurnSeq, (byte)machine.CurrentTurn.Seat, (byte)machine.CurrentTurn.TargetRank,
                deadline, (byte)machine.CurrentTurn.Lap, canChallenge));
        }

        private void SendDealPrivate(CardsDealt dealt, IReadOnlyList<int> matchSeatToLobbySeat)
        {
            int lobbySeat = matchSeatToLobbySeat[dealt.Seat];
            SeatRegistration? reg = _registry.GetSeat(lobbySeat);
            if (reg == null || !reg.IsConnected || reg.ConnectionId < 0) return;

            SendTo(reg.ConnectionId, new DealPrivateMsg((byte)dealt.Seat, ExtractCardIds(dealt.Cards)));
        }

        private static byte[] BuildHandCounts(MatchStateMachine machine)
        {
            byte[] counts = new byte[4];
            for (int i = 0; i < machine.Players.Count && i < 4; i++)
            {
                counts[i] = (byte)machine.Players[i].Hand.Count;
            }

            return counts;
        }

        private static int[] ExtractCardIds(IReadOnlyList<Card> cards)
        {
            int[] ids = new int[cards.Count];
            for (int i = 0; i < cards.Count; i++) ids[i] = cards[i].Id;
            return ids;
        }
    }
}
