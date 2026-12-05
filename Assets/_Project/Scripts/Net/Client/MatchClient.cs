#nullable enable

using System;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Session;

namespace BluffHouse.Net.Client
{
    /// <summary>联机客户端控制器：负责发送玩家意图并同步服务端下发事件至本地状态镜像。</summary>
    public sealed class MatchClient : IDisposable
    {
        private readonly INetworkSession _session;
        private readonly ClientStateMirror _mirror;
        private string _pendingNickname = "Player";
        private ulong _pendingSteamId;
        private bool _pendingReconnect;
        private string _pendingReconnectToken = string.Empty;
        private int[]? _lastPendingPlayedIds;
        private int _lastSubmittedPlayTurnSeq = -1;
        private bool _disposed;

        /// <summary>累计发出的质疑消息包计数（供防抖双击验收）。</summary>
        public int SentChallengeCount { get; private set; }

        /// <summary>只读本地状态镜像。</summary>
        public ClientStateMirror State => _mirror;

        /// <summary>当前底层连接是否活跃。</summary>
        public bool IsConnected => _session.IsActive;

        /// <summary>与服务端断开连接事件。</summary>
        public event Action<string>? OnDisconnected;

        /// <summary>客户端本地拦截非法/过期出牌请求通知（例如超时自动出牌后的幽灵牌点击）。</summary>
        public event Action<string>? OnLocalPlayBlocked;

        /// <summary>初始化联机客户端。</summary>
        public MatchClient(INetworkSession session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _mirror = new ClientStateMirror();

            _session.OnConnectedToServer += HandleConnected;
            _session.OnDisconnectedFromServer += HandleDisconnected;
            _session.OnClientReceived += HandleReceived;
        }

        /// <summary>连接服务端并在建立连接后发送 Hello 握手。</summary>
        public bool Connect(string address, ushort port, string nickname, ulong steamId = 0UL)
        {
            _pendingNickname = nickname ?? "Player";
            _pendingSteamId = steamId;
            _pendingReconnect = false;
            return _session.Connect(address, port);
        }

        /// <summary>使用既有重连令牌重新连接服务端恢复对局。</summary>
        public bool Reconnect(string address, ushort port, string? tokenOverride = null)
        {
            string token = tokenOverride ?? _mirror.ReconnectToken;
            if (string.IsNullOrEmpty(token)) return false;
            _pendingReconnect = true;
            _pendingReconnectToken = token;
            return _session.Connect(address, port);
        }

        /// <summary>主动断开连接。</summary>
        public void Disconnect()
        {
            _session.Disconnect();
        }

        /// <summary>发送大厅准备状态。</summary>
        public void SetReady(bool ready)
        {
            Send(new SetReadyMsg(ready));
        }

        /// <summary>房主请求开始对局。</summary>
        public void StartMatch(byte configId = 0)
        {
            Send(new StartMatchMsg(configId));
        }

        /// <summary>房主请求踢出指定座位。</summary>
        public void KickPlayer(byte targetSeat)
        {
            Send(new KickPlayerMsg(targetSeat));
        }

        /// <summary>提交出牌意图（先校验所选牌均存在于本地手牌镜像，防止发送过期幽灵牌吃 CardNotInHand）。</summary>
        public void SubmitPlayCards(int[] cardIds)
        {
            if (_mirror.MySeat < 0 || cardIds == null || cardIds.Length == 0) return;
            if (_lastSubmittedPlayTurnSeq == _mirror.TurnSeq && _mirror.TurnSeq > 0) return;
            for (int i = 0; i < cardIds.Length; i++)
            {
                if (!IsCardInLocalHand(cardIds[i]))
                {
                    OnLocalPlayBlocked?.Invoke($"Blocked stale play locally: cardId={cardIds[i]} not in MyHandIds (count={_mirror.MyHandIds.Count})");
                    return;
                }
            }

            _lastSubmittedPlayTurnSeq = _mirror.TurnSeq;
            _lastPendingPlayedIds = (int[])cardIds.Clone();
            Send(new PlayCardsMsg(_mirror.TurnSeq, (byte)_mirror.MySeat, _lastPendingPlayedIds));
        }

        private bool IsCardInLocalHand(int cardId)
        {
            for (int i = 0; i < _mirror.MyHandIds.Count; i++)
            {
                if (_mirror.MyHandIds[i] == cardId) return true;
            }

            return false;
        }

        /// <summary>提交质疑上一手意图。</summary>
        public void SubmitChallenge()
        {
            if (_mirror.MySeat < 0) return;
            byte target = _mirror.LastPlaySeat >= 0 ? (byte)_mirror.LastPlaySeat : (byte)0;
            SentChallengeCount++;
            Send(new ChallengeMsg(_mirror.TurnSeq, (byte)_mirror.MySeat, target));
        }

        /// <summary>提交过牌意图。</summary>
        public void SubmitPass()
        {
            if (_mirror.MySeat < 0) return;
            Send(new PassMsg(_mirror.TurnSeq, (byte)_mirror.MySeat));
        }

        /// <summary>发送原始协议消息（供安全测试验证防冒充与边界校验）。</summary>
        public void SendRaw(INetMessage message)
        {
            Send(message);
        }

        /// <summary>轮询推进传输收发。</summary>
        public void Poll(long nowMs)
        {
            _session.Poll(nowMs);
        }

        /// <summary>释放客户端与底层连接。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session.OnConnectedToServer -= HandleConnected;
            _session.OnDisconnectedFromServer -= HandleDisconnected;
            _session.OnClientReceived -= HandleReceived;
            _session.Disconnect();
        }

        private void HandleConnected()
        {
            if (_pendingReconnect)
            {
                _pendingReconnect = false;
                string token = !string.IsNullOrEmpty(_pendingReconnectToken) ? _pendingReconnectToken : _mirror.ReconnectToken;
                Send(new ReconnectMsg(token, Protocol.ProtocolVersion.Current, _mirror.ReceivedEventSeq));
            }
            else
            {
                Send(new HelloMsg(Protocol.ProtocolVersion.Current, _pendingSteamId, _pendingNickname));
            }
        }

        private void HandleDisconnected(string reason)
        {
            OnDisconnected?.Invoke(reason);
        }

        private void HandleReceived(byte[] frame)
        {
            INetMessage msg;
            try
            {
                msg = MessageCodec.Decode(frame, 0, frame.Length);
            }
            catch (ProtocolFrameException)
            {
                return;
            }

            if (msg is ErrorMsg || msg is RoundResetMsg || msg is MatchStartMsg start && start.MatchId != _mirror.MatchId)
            {
                _lastSubmittedPlayTurnSeq = -1;
                _lastPendingPlayedIds = null;
            }

            if (_lastPendingPlayedIds != null &&
                (msg is PlayAcceptedMsg pa && pa.Seat == _mirror.MySeat && pa.TurnSeq == _lastSubmittedPlayTurnSeq ||
                 msg is CommandAckMsg ack && ack.TurnSeq == _lastSubmittedPlayTurnSeq))
            {
                _mirror.RemoveLocalPlayedCards(_lastPendingPlayedIds);
                _lastPendingPlayedIds = null;
            }

            _mirror.Apply(msg);
        }

        private void Send(INetMessage message)
        {
            _session.SendToServer(MessageCodec.Encode(message));
        }
    }
}
