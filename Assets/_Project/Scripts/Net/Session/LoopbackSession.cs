#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Net.Protocol;

namespace BluffHouse.Net.Session
{
    /// <summary>进程内回环中继枢纽：支持多客户端直连测试及确定性延迟/丢包注入。</summary>
    public sealed class LoopbackHub
    {
        private readonly struct PendingPacket
        {
            internal readonly long DeliverAtMs;
            internal readonly bool ToServer;
            internal readonly int ConnectionId;
            internal readonly byte[] Payload;

            internal PendingPacket(long deliverAtMs, bool toServer, int connectionId, byte[] payload)
            {
                DeliverAtMs = deliverAtMs;
                ToServer = toServer;
                ConnectionId = connectionId;
                Payload = payload;
            }
        }

        private readonly DeterministicRng _rng;
        private readonly Dictionary<int, LoopbackSession> _clients = new Dictionary<int, LoopbackSession>();
        private readonly List<PendingPacket> _queue = new List<PendingPacket>(64);
        private LoopbackSession? _host;
        private int _nextConnectionId = 1;
        private long _nowMs;

        /// <summary>当前网络延迟与丢包配置。</summary>
        public LoopbackNetworkProfile Profile { get; set; }

        /// <summary>初始化进程内回环枢纽。</summary>
        public LoopbackHub(LoopbackNetworkProfile profile, int rngSeed = 7777)
        {
            Profile = profile;
            _rng = new DeterministicRng(rngSeed);
        }

        /// <summary>使用理想零延迟零丢包配置初始化。</summary>
        public LoopbackHub() : this(LoopbackNetworkProfile.Ideal, 7777) { }

        internal bool RegisterHost(LoopbackSession host)
        {
            _host = host;
            return true;
        }

        internal void UnregisterHost()
        {
            if (_host == null) return;
            List<LoopbackSession> active = new List<LoopbackSession>(_clients.Values);
            _clients.Clear();
            _queue.Clear();
            _host = null;
            for (int i = 0; i < active.Count; i++)
            {
                active[i].HandleRemoteDisconnect("host_left");
            }
        }

        internal int ConnectClient(LoopbackSession client)
        {
            if (_host == null) return -1;
            int connId = _nextConnectionId++;
            _clients[connId] = client;
            client.AttachConnection(connId);
            _host.NotifyClientConnected(connId);
            client.NotifyConnectedToServer();
            return connId;
        }

        internal void DisconnectClient(int connId, string reason, bool initiatedByHost)
        {
            if (!_clients.TryGetValue(connId, out LoopbackSession? client))
            {
                return;
            }

            _clients.Remove(connId);
            if (_host != null)
            {
                _host.NotifyClientDisconnected(connId);
            }

            if (initiatedByHost)
            {
                client.HandleRemoteDisconnect(reason);
            }
        }

        internal void EnqueueToServer(int connId, byte[] frame)
        {
            if (_host == null || !_clients.ContainsKey(connId)) return;
            if (ShouldDrop()) return;

            byte[] copy = (byte[])frame.Clone();
            long deliverAt = _nowMs + SampleDelay();
            _queue.Add(new PendingPacket(deliverAt, true, connId, copy));
        }

        internal void EnqueueToClient(int connId, byte[] frame, bool isBroadcast)
        {
            if (!_clients.ContainsKey(connId)) return;
            if (frame.Length > 0)
            {
                MessageCodec.NotifySpy(connId, isBroadcast, (MessageType)frame[0], (byte[])frame.Clone());
            }

            if (ShouldDrop()) return;
            byte[] copy = (byte[])frame.Clone();
            long deliverAt = _nowMs + SampleDelay();
            _queue.Add(new PendingPacket(deliverAt, false, connId, copy));
        }

        internal void EnqueueBroadcast(byte[] frame)
        {
            List<int> ids = new List<int>(_clients.Keys);
            for (int i = 0; i < ids.Count; i++)
            {
                EnqueueToClient(ids[i], frame, true);
            }
        }

        /// <summary>按逻辑时钟推进所有到期报文投递。</summary>
        public void Pump(long nowMs)
        {
            if (nowMs > _nowMs) _nowMs = nowMs;

            int guard = 0;
            while (guard < 512)
            {
                guard++;
                List<PendingPacket>? ready = null;
                for (int i = 0; i < _queue.Count; i++)
                {
                    if (_queue[i].DeliverAtMs <= _nowMs)
                    {
                        if (ready == null) ready = new List<PendingPacket>();
                        ready.Add(_queue[i]);
                    }
                }

                if (ready == null || ready.Count == 0)
                {
                    break;
                }

                for (int i = _queue.Count - 1; i >= 0; i--)
                {
                    if (_queue[i].DeliverAtMs <= _nowMs)
                    {
                        _queue.RemoveAt(i);
                    }
                }

                for (int i = 0; i < ready.Count; i++)
                {
                    PendingPacket pkt = ready[i];
                    if (pkt.ToServer)
                    {
                        if (_host != null && _clients.ContainsKey(pkt.ConnectionId))
                        {
                            _host.DeliverServerData(pkt.ConnectionId, pkt.Payload);
                        }
                    }
                    else if (_clients.TryGetValue(pkt.ConnectionId, out LoopbackSession? target))
                    {
                        target.DeliverClientData(pkt.Payload);
                    }
                }
            }
        }

        private int SampleDelay()
        {
            if (Profile.MaxDelayMs <= Profile.MinDelayMs) return Profile.MinDelayMs;
            return Profile.MinDelayMs + _rng.Next(Profile.MaxDelayMs - Profile.MinDelayMs + 1);
        }

        private bool ShouldDrop()
        {
            if (Profile.DropRate <= 0.0) return false;
            int permille = (int)Math.Round(Profile.DropRate * 1000.0);
            return _rng.Next(1000) < permille;
        }
    }

    /// <summary>进程内回环会话端点实现，支持单元测试与 PlayMode 多端模拟。</summary>
    public sealed class LoopbackSession : INetworkSession
    {
        private readonly LoopbackHub _hub;
        private int _localConnId = -1;

        /// <summary>当前会话角色。</summary>
        public SessionRole Role { get; private set; }

        /// <summary>是否为主机。</summary>
        public bool IsHost => Role == SessionRole.Host;

        /// <summary>是否已激活。</summary>
        public bool IsActive { get; private set; }

        /// <summary>当前客户端连接编号（仅客户端角色有效）。</summary>
        public int LocalConnectionId => _localConnId;

        /// <summary>主机侧新连接事件。</summary>
        public event Action<int>? OnClientConnected;
        /// <summary>主机侧断线事件。</summary>
        public event Action<int>? OnClientDisconnected;
        /// <summary>主机侧收到帧事件。</summary>
        public event Action<int, byte[]>? OnServerReceived;
        /// <summary>客户端侧连接成功事件。</summary>
        public event Action? OnConnectedToServer;
        /// <summary>客户端侧断开连接事件。</summary>
        public event Action<string>? OnDisconnectedFromServer;
        /// <summary>客户端侧收到帧事件。</summary>
        public event Action<byte[]>? OnClientReceived;

        /// <summary>初始化进程内回环会话端点。</summary>
        public LoopbackSession(LoopbackHub hub)
        {
            _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        }

        /// <summary>注册为主机。</summary>
        public bool StartHost(ushort port)
        {
            Role = SessionRole.Host;
            IsActive = _hub.RegisterHost(this);
            return IsActive;
        }

        /// <summary>以客户端接入枢纽。</summary>
        public bool Connect(string address, ushort port)
        {
            Role = SessionRole.Client;
            int connId = _hub.ConnectClient(this);
            return connId >= 0;
        }

        /// <summary>断开当前端点。</summary>
        public void Disconnect()
        {
            if (!IsActive) return;
            IsActive = false;
            if (Role == SessionRole.Host)
            {
                _hub.UnregisterHost();
            }
            else if (_localConnId >= 0)
            {
                int id = _localConnId;
                _localConnId = -1;
                _hub.DisconnectClient(id, "client_disconnect", false);
                OnDisconnectedFromServer?.Invoke("client_disconnect");
            }
        }

        /// <summary>主机主动断开指定客户端。</summary>
        public void DisconnectClient(int connectionId)
        {
            if (IsHost) _hub.DisconnectClient(connectionId, "kicked", true);
        }

        /// <summary>客户端发送帧至主机。</summary>
        public void SendToServer(byte[] frame)
        {
            if (Role == SessionRole.Client && IsActive && _localConnId >= 0)
            {
                _hub.EnqueueToServer(_localConnId, frame);
            }
        }

        /// <summary>主机单播帧至指定客户端。</summary>
        public void SendToClient(int connectionId, byte[] frame)
        {
            if (IsHost && IsActive) _hub.EnqueueToClient(connectionId, frame, false);
        }

        /// <summary>主机广播帧至所有已连接客户端。</summary>
        public void BroadcastToClients(byte[] frame)
        {
            if (IsHost && IsActive) _hub.EnqueueBroadcast(frame);
        }

        /// <summary>轮询推进延迟投递队列。</summary>
        public void Poll(long nowMs)
        {
            _hub.Pump(nowMs);
        }

        /// <summary>释放会话资源。</summary>
        public void Dispose()
        {
            Disconnect();
        }

        internal void AttachConnection(int connId)
        {
            _localConnId = connId;
            IsActive = true;
        }

        internal void NotifyClientConnected(int connId) { OnClientConnected?.Invoke(connId); }
        internal void NotifyClientDisconnected(int connId) { OnClientDisconnected?.Invoke(connId); }
        internal void DeliverServerData(int connId, byte[] frame) { OnServerReceived?.Invoke(connId, frame); }
        internal void NotifyConnectedToServer() { OnConnectedToServer?.Invoke(); }
        internal void DeliverClientData(byte[] frame) { OnClientReceived?.Invoke(frame); }

        internal void HandleRemoteDisconnect(string reason)
        {
            IsActive = false;
            _localConnId = -1;
            OnDisconnectedFromServer?.Invoke(reason);
        }
    }
}
