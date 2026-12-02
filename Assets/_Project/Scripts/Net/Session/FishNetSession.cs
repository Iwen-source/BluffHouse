#nullable enable

using System;
using System.Collections.Generic;
using System.Reflection;
using BluffHouse.Net.Protocol;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using UnityEngine;

namespace BluffHouse.Net.Session
{
    /// <summary>基于 FishNet 4.x Transport（默认 Tugboat UDP）的局域网/直连会话实现。</summary>
    public sealed class FishNetSession : INetworkSession
    {
        private readonly GameObject _ownerObject;
        private readonly bool _ownsObject;
        private readonly Transport _transport;
        private readonly Action? _tugboatPollSocket;
        private readonly HashSet<int> _connectedClients = new HashSet<int>();
        private bool _disposed;

        /// <summary>当前会话角色。</summary>
        public SessionRole Role { get; private set; }

        /// <summary>是否为主机。</summary>
        public bool IsHost => Role == SessionRole.Host;

        /// <summary>当前传输层是否处于活跃状态。</summary>
        public bool IsActive { get; private set; }

        /// <summary>主机侧事件：远端客户端已连接。</summary>
        public event Action<int>? OnClientConnected;
        /// <summary>主机侧事件：远端客户端已断开。</summary>
        public event Action<int>? OnClientDisconnected;
        /// <summary>主机侧事件：收到远端客户端协议帧。</summary>
        public event Action<int, byte[]>? OnServerReceived;
        /// <summary>客户端侧事件：已连接到主机。</summary>
        public event Action? OnConnectedToServer;
        /// <summary>客户端侧事件：与主机断开。</summary>
        public event Action<string>? OnDisconnectedFromServer;
        /// <summary>客户端侧事件：收到主机协议帧。</summary>
        public event Action<byte[]>? OnClientReceived;

        /// <summary>使用默认 Tugboat UDP 传输层初始化 FishNet 会话（不向调用方暴露 FishNet 类型）。</summary>
        public FishNetSession() : this(null)
        {
        }

        /// <summary>使用自定义传输组件初始化 FishNet 会话（供 M3 SteamTransport 等外部传输注入）。</summary>
        /// <param name="transport">可选外部传输层（为 null 时自动创建隐藏对象挂载 Tugboat）。</param>
        public FishNetSession(Transport? transport)
        {
            if (transport != null)
            {
                _transport = transport;
                _ownerObject = transport.gameObject;
                _ownsObject = false;
            }
            else
            {
                _ownerObject = new GameObject("BluffHouse_FishNetTransport");
                UnityEngine.Object.DontDestroyOnLoad(_ownerObject);
                _transport = _ownerObject.AddComponent<Tugboat>();
                _ownsObject = true;
            }

            _tugboatPollSocket = CreateTugboatPollDelegate(_transport);
            _transport.OnServerConnectionState += HandleServerState;
            _transport.OnClientConnectionState += HandleClientState;
            _transport.OnRemoteConnectionState += HandleRemoteState;
            _transport.OnServerReceivedData += HandleServerData;
            _transport.OnClientReceivedData += HandleClientData;
        }

        /// <summary>启动 UDP 服务端监听（默认端口 7777）。</summary>
        public bool StartHost(ushort port)
        {
            Role = SessionRole.Host;
            _transport.SetPort(port);
            _transport.SetMaximumClients(8);
            bool started = _transport.StartConnection(true);
            if (!started)
            {
                IsActive = false;
                return false;
            }

            _tugboatPollSocket?.Invoke();
            _transport.IterateIncoming(true);
            LocalConnectionState state = _transport.GetConnectionState(true);
            IsActive = state == LocalConnectionState.Started || state == LocalConnectionState.Starting;
            return IsActive;
        }

        /// <summary>作为客户端连接到指定 IP 与端口。</summary>
        public bool Connect(string address, ushort port)
        {
            Role = SessionRole.Client;
            _transport.SetClientAddress(string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim());
            _transport.SetPort(port);
            bool started = _transport.StartConnection(false);
            IsActive = started;
            if (started)
            {
                _tugboatPollSocket?.Invoke();
                _transport.IterateIncoming(false);
            }

            return started;
        }

        /// <summary>停止传输连接并清理本地连接表。</summary>
        public void Disconnect()
        {
            if (!IsActive) return;
            IsActive = false;
            if (Role == SessionRole.Host)
            {
                _transport.StopConnection(true);
                _connectedClients.Clear();
            }
            else if (Role == SessionRole.Client)
            {
                _transport.StopConnection(false);
            }
        }

        /// <summary>主机主动断开指定远端客户端。</summary>
        public void DisconnectClient(int connectionId)
        {
            if (!IsHost) return;
            _transport.StopConnection(connectionId, true);
            _connectedClients.Remove(connectionId);
        }

        /// <summary>客户端通过可靠有序通道发送帧到主机。</summary>
        public void SendToServer(byte[] frame)
        {
            if (Role != SessionRole.Client || !IsActive || frame == null || frame.Length == 0) return;
            _transport.SendToServer((byte)Channel.Reliable, new ArraySegment<byte>(frame));
        }

        /// <summary>主机通过可靠有序通道单播帧到指定客户端。</summary>
        public void SendToClient(int connectionId, byte[] frame)
        {
            if (!IsHost || !IsActive || frame == null || frame.Length == 0) return;
            if (frame.Length > 0)
            {
                MessageCodec.NotifySpy(connectionId, false, (MessageType)frame[0], (byte[])frame.Clone());
            }

            _transport.SendToClient((byte)Channel.Reliable, new ArraySegment<byte>(frame), connectionId);
        }

        /// <summary>主机通过可靠有序通道广播帧到全部已连接客户端。</summary>
        public void BroadcastToClients(byte[] frame)
        {
            if (!IsHost || !IsActive || frame == null || frame.Length == 0) return;
            foreach (int connId in _connectedClients)
            {
                if (frame.Length > 0)
                {
                    MessageCodec.NotifySpy(connId, true, (MessageType)frame[0], (byte[])frame.Clone());
                }

                _transport.SendToClient((byte)Channel.Reliable, new ArraySegment<byte>(frame), connId);
            }
        }

        /// <summary>每帧轮询驱动 FishNet 底层套接字事件与收发队列。</summary>
        public void Poll(long nowMs)
        {
            if (!IsActive) return;
            bool asServer = IsHost;
            _tugboatPollSocket?.Invoke();
            _transport.IterateIncoming(asServer);
            if (!IsActive) return;
            _transport.IterateOutgoing(asServer);
        }

        /// <summary>注销回调并释放底层 Transport 对象。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Disconnect();
            _transport.OnServerConnectionState -= HandleServerState;
            _transport.OnClientConnectionState -= HandleClientState;
            _transport.OnRemoteConnectionState -= HandleRemoteState;
            _transport.OnServerReceivedData -= HandleServerData;
            _transport.OnClientReceivedData -= HandleClientData;
            if (_ownsObject)
            {
                _transport.Shutdown();
                if (_ownerObject != null)
                {
                    UnityEngine.Object.Destroy(_ownerObject);
                }
            }
        }

        private static Action? CreateTugboatPollDelegate(Transport transport)
        {
            if (!(transport is Tugboat tugboat)) return null;
            MethodInfo? method = typeof(Tugboat).GetMethod(
                "TimeManager_OnUpdate",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null) return null;
            return (Action)Delegate.CreateDelegate(typeof(Action), tugboat, method);
        }

        private void HandleServerState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                IsActive = false;
                _connectedClients.Clear();
            }
        }

        private void HandleClientState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started)
            {
                IsActive = true;
                OnConnectedToServer?.Invoke();
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                IsActive = false;
                OnDisconnectedFromServer?.Invoke("transport_stopped");
            }
        }

        private void HandleRemoteState(RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Started)
            {
                _connectedClients.Add(args.ConnectionId);
                OnClientConnected?.Invoke(args.ConnectionId);
            }
            else if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                _connectedClients.Remove(args.ConnectionId);
                OnClientDisconnected?.Invoke(args.ConnectionId);
            }
        }

        private void HandleServerData(ServerReceivedDataArgs args)
        {
            if (args.Data.Array == null || args.Data.Count == 0) return;
            byte[] copy = new byte[args.Data.Count];
            Buffer.BlockCopy(args.Data.Array, args.Data.Offset, copy, 0, args.Data.Count);
            OnServerReceived?.Invoke(args.ConnectionId, copy);
        }

        private void HandleClientData(ClientReceivedDataArgs args)
        {
            if (args.Data.Array == null || args.Data.Count == 0) return;
            byte[] copy = new byte[args.Data.Count];
            Buffer.BlockCopy(args.Data.Array, args.Data.Offset, copy, 0, args.Data.Count);
            OnClientReceived?.Invoke(copy);
        }
    }
}
