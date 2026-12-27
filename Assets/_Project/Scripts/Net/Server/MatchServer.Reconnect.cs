#nullable enable

using System;
using BluffHouse.Core;
using BluffHouse.Net.Protocol;

namespace BluffHouse.Net.Server
{
    public sealed partial class MatchServer
    {
        private const int ReconnectRouletteResultLimit = 2;

        private void HandleReconnect(int connectionId, ReconnectMsg msg)
        {
            if (_registry.TryGetSeatByConnection(connectionId, out _))
            {
                RejectHandshake(connectionId, "already_joined");
                return;
            }

            if (!Protocol.ProtocolVersion.IsCompatible(msg.ProtocolVersion))
            {
                RejectHandshake(connectionId, "protocol_mismatch");
                return;
            }

            bool hasRoom = _registry.HostSeat >= 0;
            if (!_registry.TryReconnect(connectionId, msg.Token, _nowMs, ReconnectGraceMs,
                    out SeatRegistration? reg, out bool expired) || reg == null)
            {
                string reason = expired ? "reconnect_token_expired" : hasRoom ? "invalid_token" : "room_not_found";
                RejectHandshake(connectionId, reason);
                return;
            }

            if (_machine == null || !_lobbySeatToMatchSeat.TryGetValue(reg.Seat, out int matchSeat))
            {
                _dispatcher.SendTo(connectionId, new HelloAckMsg(true, (byte)reg.Seat, reg.ReconnectToken, "reconnected"));
                BroadcastLobbyState();
                return;
            }

            _machine.SetPlayerConnection(matchSeat, true);
            _dispatcher.SendTo(connectionId, new HelloAckMsg(true, (byte)matchSeat, reg.ReconnectToken, "reconnected"));
            byte hostSeat = _registry.HostSeat >= 0 ? (byte)_registry.HostSeat : (byte)0;
            _dispatcher.SendTo(connectionId, new LobbyStateMsg(_registry.BuildLobbySnapshot(), hostSeat, RoomCode));
            _dispatcher.SendTo(connectionId, new MatchStartMsg(_matchId, (byte)_machine.Players.Count, _matchHumanCount));
            _dispatcher.SendPrivateSnapshot(_machine, connectionId, matchSeat, _activeTurnDeadlineMs, SnapshotPhaseOverride);

            // 同一连接先应用权威快照，再按结算顺序补发最近两次轮盘。
            var rouletteHistory = _machine.CachedRouletteResults;
            for (int i = Math.Max(0, rouletteHistory.Count - ReconnectRouletteResultLimit); i < rouletteHistory.Count; i++)
            {
                _dispatcher.SendTo(connectionId, ServerEventDispatcher.CreateRouletteMessage(rouletteHistory[i]));
            }

            if (_activeTurnDeadlineMs > 0L)
            {
                _dispatcher.SendCurrentTurnStart(_machine, connectionId, _activeTurnDeadlineMs);
            }
            else if (_matchEventLog != null && _matchEventLog.Count > 0 &&
                     _matchEventLog.Entries[_matchEventLog.Count - 1].Event is MatchEnded ended)
            {
                _dispatcher.SendTo(connectionId, new MatchEndedMsg((byte)ended.WinnerSeat));
            }
        }
    }
}
