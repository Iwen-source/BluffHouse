#nullable enable

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using BluffHouse.Core;
using BluffHouse.Core.Ai;
using BluffHouse.Core.Replay;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Session;

namespace BluffHouse.Net.Server
{
    /// <summary>Host 权威对局服务：只接收客户端意图，经 MatchStateMachine 校验后严格隔离下发事件。</summary>
    public sealed partial class MatchServer : IDisposable
    {
        /// <summary>断线保留重连宽限期（60 秒）。</summary>
        public const long ReconnectGraceMs = 60000L;
        private const long HandshakeRejectionDrainMs = 1000L;

        private readonly INetworkSession _session;
        private readonly DeterministicRng _rng;
        private readonly bool _useDeterministicMatchRandomness;
        private readonly ClientRegistry _registry;
        private readonly ServerEventDispatcher _dispatcher;
        private readonly TurnTimer _timer;
        private readonly Dictionary<int, AiPlayer> _autoAis = new Dictionary<int, AiPlayer>();
        private readonly List<int> _matchSeatToLobbySeat = new List<int>(4);
        private readonly Dictionary<int, int> _lobbySeatToMatchSeat = new Dictionary<int, int>();
        private readonly List<(int ConnectionId, long CloseAtMs)> _rejectedHandshakes = new List<(int, long)>();

        private MatchStateMachine? _machine;
        private EventLog? _matchEventLog;
        private int _matchId;
        private long _nowMs;
        private bool _disposed;

        /// <summary>当前 4 位房间码（确定性生成）。</summary>
        public string RoomCode { get; }

        /// <summary>当前是否处于对局中。</summary>
        public bool IsMatchRunning => _machine != null && _machine.Phase != MatchPhase.Ended;

        /// <summary>当前房间是否为单人房主对阵 AI（仅 1 名人类玩家且其余为 Bot 时为 true）。</summary>
        public bool IsSoloVsBots
        {
            get
            {
                int humans = 0;
                int bots = 0;
                for (int i = 0; i < ClientRegistry.MaxSeats; i++)
                {
                    SeatRegistration? reg = _registry.GetSeat(i);
                    if (reg == null) continue;
                    if (reg.IsBot) bots++;
                    else humans++;
                }

                return humans == 1 && bots > 0;
            }
        }

        /// <summary>可选回合超时覆盖秒数（大于 0 时覆盖默认 25s，供超时验收与测试使用）。</summary>
        public int TurnSecondsOverride { get; set; }

        /// <summary>服务端客户端注册表只读访问。</summary>
        public ClientRegistry Registry => _registry;

        /// <summary>初始化权威主机服务端，显式种子供确定性测试使用。</summary>
        public MatchServer(INetworkSession session, int? seed = null, float presentationDelayScale = 1f)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _useDeterministicMatchRandomness = seed.HasValue;
            _rng = new DeterministicRng(seed ?? RandomNumberGenerator.GetInt32(int.MaxValue));
            _registry = new ClientRegistry(_rng);
            _dispatcher = new ServerEventDispatcher(_session, _registry);
            _timer = new TurnTimer();
            _presentationDelayScale = presentationDelayScale < 0f ? 0f : presentationDelayScale;
            RoomCode = GenerateRoomCode(_rng);

            _session.OnClientConnected += HandleClientConnected;
            _session.OnClientDisconnected += HandleClientDisconnected;
            _session.OnServerReceived += HandleServerReceived;
        }

        /// <summary>启动主机监听。</summary>
        public bool Start(ushort port = 7777)
        {
            return _session.StartHost(port);
        }

        /// <summary>大厅补齐托管 AI 座位（方便单机试玩）。</summary>
        public bool AddBotToLobby(string botName)
        {
            if (IsMatchRunning || !_registry.TryAddBot(botName, out _)) return false;
            BroadcastLobbyState();
            return true;
        }

        /// <summary>每帧或测试循环轮询，驱动网络收发、权威演出门控、AI 节奏与超时检测。</summary>
        public void Poll(long nowMs)
        {
            _nowMs = nowMs;
            _session.Poll(nowMs);
            for (int i = _rejectedHandshakes.Count - 1; i >= 0; i--)
            {
                (int connectionId, long closeAtMs) = _rejectedHandshakes[i];
                if (nowMs < closeAtMs) continue;
                _rejectedHandshakes.RemoveAt(i);
                _session.DisconnectClient(connectionId);
            }

            if (_machine != null && _machine.Phase == MatchPhase.AwaitingPlay)
            {
                AdvancePacingOnPoll(nowMs);
                _timer.Update(nowMs, HandlePacedTimerTick, _ => _dispatcher.BroadcastPrivateSnapshots(
                    _machine, _matchSeatToLobbySeat, _activeTurnDeadlineMs, SnapshotPhaseOverride));
            }
        }

        /// <summary>停止主机并释放事件绑定。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session.OnClientConnected -= HandleClientConnected;
            _session.OnClientDisconnected -= HandleClientDisconnected;
            _session.OnServerReceived -= HandleServerReceived;
            _session.Disconnect();
        }

        private void HandleClientConnected(int connectionId) { }

        private void HandleClientDisconnected(int connectionId)
        {
            _rejectedHandshakes.RemoveAll(attempt => attempt.ConnectionId == connectionId);
            SeatRegistration? reg = _registry.HandleDisconnect(connectionId, IsMatchRunning, _nowMs);
            if (reg == null) return;

            if (IsMatchRunning && _machine != null && _lobbySeatToMatchSeat.TryGetValue(reg.Seat, out int matchSeat))
            {
                _machine.SetPlayerConnection(matchSeat, false);
                if (Core.ProtocolVersion.ShouldDisbandRoomOnLeave(reg.Seat, _registry.HostSeat))
                {
                    _session.Disconnect();
                    return;
                }
            }

            BroadcastLobbyState();
        }

        private void HandleServerReceived(int connectionId, byte[] frame)
        {
            if (_rejectedHandshakes.Exists(attempt => attempt.ConnectionId == connectionId)) return;
            INetMessage msg;
            try
            {
                msg = MessageCodec.Decode(frame, 0, frame.Length);
            }
            catch (ProtocolFrameException)
            {
                _session.DisconnectClient(connectionId);
                return;
            }

            switch (msg)
            {
                case HelloMsg hello: HandleHello(connectionId, hello); break;
                case ReconnectMsg recon: HandleReconnect(connectionId, recon); break;
                case SetReadyMsg ready: HandleSetReady(connectionId, ready); break;
                case KickPlayerMsg kick: HandleKickPlayer(connectionId, kick); break;
                case StartMatchMsg start: HandleStartMatch(connectionId, start); break;
                case PlayCardsMsg play: HandlePlayCards(connectionId, play); break;
                case ChallengeMsg challenge: HandleChallenge(connectionId, challenge); break;
                case PassMsg pass: HandlePass(connectionId, pass); break;
            }
        }

        private void HandleHello(int connectionId, HelloMsg msg)
        {
            if (!Protocol.ProtocolVersion.IsCompatible(msg.ProtocolVersion))
            {
                RejectHandshake(connectionId, "protocol_mismatch");
                return;
            }

            if (IsMatchRunning)
            {
                RejectHandshake(connectionId, "match_in_progress");
                return;
            }

            if (!_registry.TryRegister(connectionId, msg.SteamId, msg.Nickname, out SeatRegistration? reg, out int kickedOld, out string reason) || reg == null)
            {
                RejectHandshake(connectionId, reason);
                return;
            }

            if (kickedOld >= 0) _session.DisconnectClient(kickedOld);
            _dispatcher.SendTo(connectionId, new HelloAckMsg(true, (byte)reg.Seat, reg.ReconnectToken, string.Empty));
            BroadcastLobbyState();
        }

        private void HandleReconnect(int connectionId, ReconnectMsg msg)
        {
            bool hasRoom = _registry.HostSeat >= 0;
            if (!_registry.TryReconnect(connectionId, msg.Token, _nowMs, ReconnectGraceMs,
                    out SeatRegistration? reg, out bool expired) || reg == null)
            {
                string reason = expired ? "reconnect_token_expired" : hasRoom ? "invalid_token" : "room_not_found";
                RejectHandshake(connectionId, reason);
                return;
            }

            if (_machine != null && _lobbySeatToMatchSeat.TryGetValue(reg.Seat, out int matchSeat))
            {
                _machine.SetPlayerConnection(matchSeat, true);
                _dispatcher.SendTo(connectionId, new HelloAckMsg(true, (byte)matchSeat, reg.ReconnectToken, "reconnected"));
                // 重连首帧必须具备所有座位真实昵称/AccountId/IsBot 以及完整 Snapshot（含 LastPlaySeat 与 DeadlineMs）
                byte hostSeat = _registry.HostSeat >= 0 ? (byte)_registry.HostSeat : (byte)0;
                _dispatcher.SendTo(connectionId, new LobbyStateMsg(_registry.BuildLobbySnapshot(), hostSeat, RoomCode));
                _dispatcher.SendPrivateSnapshot(_machine, connectionId, matchSeat, _activeTurnDeadlineMs, SnapshotPhaseOverride);
                if (_activeTurnDeadlineMs > 0L)
                {
                    _dispatcher.SendCurrentTurnStart(_machine, connectionId, _activeTurnDeadlineMs);
                }
            }
            else
            {
                _dispatcher.SendTo(connectionId, new HelloAckMsg(true, (byte)reg.Seat, reg.ReconnectToken, "reconnected"));
                BroadcastLobbyState();
            }
        }

        private void RejectHandshake(int connectionId, string reason)
        {
            _dispatcher.SendTo(connectionId, new HelloAckMsg(false, 0, string.Empty, reason));
            // 等传输层发出拒绝应答再断开，期间丢弃该连接后续请求。
            _rejectedHandshakes.Add((connectionId, _nowMs + HandshakeRejectionDrainMs));
        }

        private void HandleSetReady(int connectionId, SetReadyMsg msg)
        {
            if (IsMatchRunning || !_registry.TryGetSeatByConnection(connectionId, out int seat)) return;
            SeatRegistration? reg = _registry.GetSeat(seat);
            if (reg == null) return;
            reg.IsReady = msg.Ready;
            BroadcastLobbyState();
        }

        private void HandleKickPlayer(int connectionId, KickPlayerMsg msg)
        {
            if (IsMatchRunning || !_registry.TryGetSeatByConnection(connectionId, out int seat) || seat != _registry.HostSeat) return;
            if (msg.TargetSeat == _registry.HostSeat) return;
            int oldConn = _registry.RemoveSeat(msg.TargetSeat);
            if (oldConn >= 0) _session.DisconnectClient(oldConn);
            BroadcastLobbyState();
        }

        private void HandleStartMatch(int connectionId, StartMatchMsg msg)
        {
            if (IsMatchRunning || !_registry.TryGetSeatByConnection(connectionId, out int seat) || seat != _registry.HostSeat)
            {
                _dispatcher.SendTo(connectionId, new ErrorMsg(0, (byte)ErrorCode.NotYourTurn, "only_host_can_start"));
                return;
            }

            List<SeatRegistration> players = _registry.GetOccupiedOrdered();
            if (players.Count < 2)
            {
                _dispatcher.SendTo(connectionId, new ErrorMsg(0, (byte)ErrorCode.Internal, "need_at_least_two_players"));
                return;
            }

            _matchSeatToLobbySeat.Clear();
            _lobbySeatToMatchSeat.Clear();
            _autoAis.Clear();

            string[] names = new string[players.Count];
            for (int i = 0; i < players.Count; i++)
            {
                _matchSeatToLobbySeat.Add(players[i].Seat);
                _lobbySeatToMatchSeat[players[i].Seat] = i;
                names[i] = players[i].Name;
                _autoAis[i] = new AiPlayer(i, "Greedy", new GreedyBrain(new DeterministicRng(_rng.Next(int.MaxValue))));
            }

            MatchConfig config = new MatchConfig { PlayerCount = players.Count };
            if (TurnSecondsOverride > 0) config.TurnSeconds = TurnSecondsOverride;
            _matchId++;
            _matchEventLog = new EventLog();
            _machine = _useDeterministicMatchRandomness
                ? new MatchStateMachine(config, names, _rng.Next(int.MaxValue), _matchEventLog)
                : new MatchStateMachine(config, names, _matchEventLog);

            for (int i = 0; i < players.Count; i++)
            {
                SeatRegistration playerReg = players[i];
                if (!playerReg.IsBot && playerReg.IsConnected && playerReg.ConnectionId >= 0 && playerReg.Seat != i)
                {
                    _dispatcher.SendTo(playerReg.ConnectionId, new HelloAckMsg(true, (byte)i, playerReg.ReconnectToken, "seat_remap"));
                }
            }

            if (_nowMs <= 0)
            {
                _nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }

            byte humanCount = 0;
            for (int i = 0; i < players.Count; i++)
            {
                if (!players[i].IsBot) humanCount++;
            }

            BroadcastLobbyState();
            _dispatcher.Broadcast(new MatchStartMsg(_matchId, (byte)players.Count, humanCount));
            ResetPacingForMatch(_nowMs, config.TurnSeconds);
            int beforeCount = _matchEventLog.Count;
            _machine.Tick(_nowMs);
            _machine.Start();
            _timer.Reset(_nowMs);
            DispatchNewLogEvents(beforeCount);
            // 首帧同步回合和行动者，门控期间截止时间为 0。
            _dispatcher.BroadcastPrivateSnapshots(_machine, _matchSeatToLobbySeat, _activeTurnDeadlineMs, SnapshotPhaseOverride);
        }

        private void HandlePlayCards(int connectionId, PlayCardsMsg msg)
        {
            if (!TryResolveSenderMatchSeat(connectionId, msg.Seat, msg.TurnSeq, out int matchSeat)) return;
            CommandResult res = _machine!.Submit(new PlayCardsCommand(msg.TurnSeq, matchSeat, msg.CardIds));
            ReplyToSubmittedCommand(connectionId, msg.TurnSeq, res);
        }

        private void HandleChallenge(int connectionId, ChallengeMsg msg)
        {
            if (!TryResolveSenderMatchSeat(connectionId, msg.Seat, msg.TurnSeq, out int matchSeat)) return;
            CommandResult res = _machine!.Submit(new ChallengeCommand(msg.TurnSeq, matchSeat));
            ReplyToSubmittedCommand(connectionId, msg.TurnSeq, res);
        }

        private void HandlePass(int connectionId, PassMsg msg)
        {
            if (!TryResolveSenderMatchSeat(connectionId, msg.Seat, msg.TurnSeq, out int matchSeat)) return;
            CommandResult res = _machine!.Submit(new PassCommand(msg.TurnSeq, matchSeat));
            ReplyToSubmittedCommand(connectionId, msg.TurnSeq, res);
        }

        private void ReplyToSubmittedCommand(int connectionId, int turnSeq, CommandResult result)
        {
            if (result.Ok && result.Events.Count == 0)
                _dispatcher.SendTo(connectionId, new CommandAckMsg(turnSeq));
            else
                ProcessCommandResult(connectionId, turnSeq, result);
        }

        private bool TryResolveSenderMatchSeat(int connectionId, byte claimedSeat, int turnSeq, out int matchSeat)
        {
            matchSeat = -1;
            if (_machine == null || !_registry.TryGetSeatByConnection(connectionId, out int lobbySeat) || !_lobbySeatToMatchSeat.TryGetValue(lobbySeat, out matchSeat))
            {
                _dispatcher.SendTo(connectionId, new ErrorMsg(turnSeq, (byte)ErrorCode.MatchEnded, "not_in_match"));
                return false;
            }

            if (claimedSeat != matchSeat)
            {
                _dispatcher.SendTo(connectionId, new ErrorMsg(turnSeq, (byte)ErrorCode.NotYourTurn, "seat_spoof"));
                return false;
            }

            return true;
        }

        private void DispatchNewLogEvents(int fromIndex)
        {
            if (_machine == null || _matchEventLog == null) return;
            List<DomainEvent> list = new List<DomainEvent>(_matchEventLog.Count - fromIndex);
            for (int i = fromIndex; i < _matchEventLog.Count; i++) list.Add(_matchEventLog.Entries[i].Event);
            DispatchEventsWithPacing(list);
        }

        private void BroadcastLobbyState()
        {
            byte host = _registry.HostSeat >= 0 ? (byte)_registry.HostSeat : (byte)0;
            _dispatcher.Broadcast(new LobbyStateMsg(_registry.BuildLobbySnapshot(), host, RoomCode));
        }

        private static string GenerateRoomCode(DeterministicRng rng)
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            char[] buf = new char[4];
            for (int i = 0; i < 4; i++) buf[i] = alphabet[rng.Next(alphabet.Length)];
            return new string(buf);
        }
    }
}
