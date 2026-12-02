#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using FishNet.Transporting;

namespace BluffHouse.Platform.Steam
{
    /// <summary>基于 SteamNetworkingSockets（默认 SDR 中继并支持直连回退）的 FishNet Transport 实现。</summary>
    public sealed class SteamTransport : Transport
    {
        private const int LocalLoopbackConnId = 1;
        private const int DefaultMtu = 1200;

        private readonly SteamSocketDriver _driver = new SteamSocketDriver();
        private readonly Queue<byte[]> _loopbackToServer = new Queue<byte[]>();
        private readonly Queue<byte[]> _loopbackToClient = new Queue<byte[]>();

        private LocalConnectionState _serverState = LocalConnectionState.Stopped;
        private LocalConnectionState _clientState = LocalConnectionState.Stopped;
        private string _clientAddress = string.Empty;
        private int _virtualPort = SteamConfig.DefaultVirtualPort;
        private bool _usingLocalLoopback;
        private bool _driverBound;

        /// <summary>客户端本地连接状态变更事件。</summary>
        public override event Action<ClientConnectionStateArgs>? OnClientConnectionState;
        /// <summary>服务端本地连接状态变更事件。</summary>
        public override event Action<ServerConnectionStateArgs>? OnServerConnectionState;
        /// <summary>远端客户端接入或断开事件。</summary>
        public override event Action<RemoteConnectionStateArgs>? OnRemoteConnectionState;
        /// <summary>客户端收到数据事件。</summary>
        public override event Action<ClientReceivedDataArgs>? OnClientReceivedData;
        /// <summary>服务端收到数据事件。</summary>
        public override event Action<ServerReceivedDataArgs>? OnServerReceivedData;

        /// <summary>当前底层 Steam 运行时是否可用。</summary>
        public bool IsSteamAvailable => SteamService.IsSteamAvailable;

        /// <summary>获取远端连接对应的 SteamID 字符串。</summary>
        public override string GetConnectionAddress(int connectionId)
        {
            if (connectionId == LocalLoopbackConnId && _usingLocalLoopback && SteamService.Instance != null)
            {
                return SteamService.Instance.LocalSteamId.ToString(CultureInfo.InvariantCulture);
            }

            ulong id = _driver.GetRemoteSteamId(connectionId);
            return id != 0UL ? id.ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        /// <summary>触发客户端本地状态回调。</summary>
        public override void HandleClientConnectionState(ClientConnectionStateArgs args) => OnClientConnectionState?.Invoke(args);
        /// <summary>触发服务端本地状态回调。</summary>
        public override void HandleServerConnectionState(ServerConnectionStateArgs args) => OnServerConnectionState?.Invoke(args);
        /// <summary>触发远端连接状态回调。</summary>
        public override void HandleRemoteConnectionState(RemoteConnectionStateArgs args) => OnRemoteConnectionState?.Invoke(args);
        /// <summary>触发客户端接收数据回调。</summary>
        public override void HandleClientReceivedDataArgs(ClientReceivedDataArgs args) => OnClientReceivedData?.Invoke(args);
        /// <summary>触发服务端接收数据回调。</summary>
        public override void HandleServerReceivedDataArgs(ServerReceivedDataArgs args) => OnServerReceivedData?.Invoke(args);

        /// <summary>查询本地服务端或客户端连接状态。</summary>
        public override LocalConnectionState GetConnectionState(bool server) => server ? _serverState : _clientState;

        /// <summary>查询指定远端客户端连接状态。</summary>
        public override RemoteConnectionState GetConnectionState(int connectionId)
        {
            if (connectionId == LocalLoopbackConnId && _usingLocalLoopback) return RemoteConnectionState.Started;
            return _driver.HasRemote(connectionId) ? RemoteConnectionState.Started : RemoteConnectionState.Stopped;
        }

        /// <summary>设置客户端连接目标地址（房主 64 位 SteamID 字符串）。</summary>
        public override void SetClientAddress(string address) => _clientAddress = address ?? string.Empty;
        /// <summary>获取客户端连接目标地址。</summary>
        public override string GetClientAddress() => _clientAddress;
        /// <summary>设置最大客户端数量。</summary>
        public override void SetMaximumClients(int value) => _driver.SetMaximumClients(value);
        /// <summary>获取最大客户端数量。</summary>
        public override int GetMaximumClients() => _driver.GetMaximumClients();
        /// <summary>设置 P2P 虚拟端口（对 SteamNetworkingSockets 默认映射为 0）。</summary>
        public override void SetPort(ushort port) => _virtualPort = port < 1000 ? port : SteamConfig.DefaultVirtualPort;
        /// <summary>获取当前虚拟端口。</summary>
        public override ushort GetPort() => (ushort)_virtualPort;
        /// <summary>获取单包建议 MTU 大小。</summary>
        public override int GetMTU(byte channel) => DefaultMtu;

        /// <summary>启动 P2P 监听或作为客户端连接到房主 SteamID（无 Steam 时安全返回 false）。</summary>
        public override bool StartConnection(bool server)
        {
            if (!SteamService.IsSteamAvailable) return false;
            EnsureDriverBound();
            return server ? StartServerInternal() : StartClientInternal();
        }

        /// <summary>停止服务端或客户端连接。</summary>
        public override bool StopConnection(bool server) => server ? StopServerInternal() : StopClientInternal();

        /// <summary>主动断开指定远端客户端。</summary>
        public override bool StopConnection(int connectionId, bool immediately)
        {
            if (connectionId == LocalLoopbackConnId && _usingLocalLoopback)
            {
                StopClientInternal();
                return true;
            }

            return _driver.DisconnectRemote(connectionId);
        }

        /// <summary>关闭当前 P2P 套接字与监听（保留驱动实例以便同场二次建房复用）。</summary>
        public override void Shutdown()
        {
            StopClientInternal();
            StopServerInternal();
        }

        /// <summary>客户端发送可靠有序帧到房主。</summary>
        public override void SendToServer(byte channelId, ArraySegment<byte> segment)
        {
            if (_clientState != LocalConnectionState.Started || segment.Array == null || segment.Count == 0) return;
            if (_usingLocalLoopback)
            {
                byte[] copy = new byte[segment.Count];
                Buffer.BlockCopy(segment.Array, segment.Offset, copy, 0, segment.Count);
                _loopbackToServer.Enqueue(copy);
                return;
            }

            _driver.SendToServer(channelId, segment);
        }

        /// <summary>服务端发送可靠有序帧到指定远端或本机客户端。</summary>
        public override void SendToClient(byte channelId, ArraySegment<byte> segment, int connectionId)
        {
            if (_serverState != LocalConnectionState.Started || segment.Array == null || segment.Count == 0) return;
            if (connectionId == LocalLoopbackConnId && _usingLocalLoopback)
            {
                byte[] copy = new byte[segment.Count];
                Buffer.BlockCopy(segment.Array, segment.Offset, copy, 0, segment.Count);
                _loopbackToClient.Enqueue(copy);
                return;
            }

            _driver.SendToClient(channelId, segment, connectionId);
        }

        /// <summary>轮询接收底层 SteamNetworkingSockets 与本机回环队列消息。</summary>
        public override void IterateIncoming(bool asServer)
        {
            if (asServer)
            {
                DrainLoopbackQueue(_loopbackToServer, isServerQueue: true);
                if (_serverState == LocalConnectionState.Started) _driver.PollIncoming(asServer: true);
            }
            else
            {
                DrainLoopbackQueue(_loopbackToClient, isServerQueue: false);
                if (_clientState == LocalConnectionState.Started) _driver.PollIncoming(asServer: false);
            }
        }

        /// <summary>主动刷出待发缓冲区，降低回合制指令延迟。</summary>
        public override void IterateOutgoing(bool asServer) => _driver.FlushOutgoing(asServer);

        private void OnDestroy()
        {
            Shutdown();
            _driver.Dispose();
        }

        private void EnsureDriverBound()
        {
            if (_driverBound) return;
            _driverBound = true;
            _driver.OnRemoteConnected += connId => HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Started, connId, Index));
            _driver.OnRemoteDisconnected += connId => HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Stopped, connId, Index));
            _driver.OnClientConnected += () => SetClientState(LocalConnectionState.Started);
            _driver.OnClientDisconnected += () => SetClientState(LocalConnectionState.Stopped);
            _driver.OnServerMessage += (connId, data) => HandleServerReceivedDataArgs(new ServerReceivedDataArgs(new ArraySegment<byte>(data), Channel.Reliable, connId, Index));
            _driver.OnClientMessage += data => HandleClientReceivedDataArgs(new ClientReceivedDataArgs(new ArraySegment<byte>(data), Channel.Reliable, Index));
        }

        private bool StartServerInternal()
        {
            if (!_driver.StartServer(_virtualPort))
            {
                SetServerState(LocalConnectionState.Stopped);
                return false;
            }

            SetServerState(LocalConnectionState.Started);
            return true;
        }

        private bool StartClientInternal()
        {
            if (!ulong.TryParse(_clientAddress, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong hostSteamId) || hostSteamId == 0UL)
            {
                return false;
            }

            if (SteamService.Instance != null && hostSteamId == SteamService.Instance.LocalSteamId && _serverState == LocalConnectionState.Started)
            {
                _usingLocalLoopback = true;
                _loopbackToServer.Clear();
                _loopbackToClient.Clear();
                HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Started, LocalLoopbackConnId, Index));
                SetClientState(LocalConnectionState.Started);
                return true;
            }

            SetClientState(LocalConnectionState.Starting);
            if (!_driver.StartClient(hostSteamId, _virtualPort))
            {
                SetClientState(LocalConnectionState.Stopped);
                return false;
            }

            return true;
        }

        private bool StopServerInternal()
        {
            if (_serverState == LocalConnectionState.Stopped) return false;
            if (_usingLocalLoopback) StopClientInternal();
            _driver.StopServer();
            SetServerState(LocalConnectionState.Stopped);
            return true;
        }

        private bool StopClientInternal()
        {
            bool wasActive = _clientState != LocalConnectionState.Stopped || _usingLocalLoopback;
            if (_usingLocalLoopback)
            {
                _usingLocalLoopback = false;
                _loopbackToServer.Clear();
                _loopbackToClient.Clear();
                HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Stopped, LocalLoopbackConnId, Index));
            }

            _driver.StopClient();
            if (wasActive) SetClientState(LocalConnectionState.Stopped);
            return wasActive;
        }

        private void DrainLoopbackQueue(Queue<byte[]> queue, bool isServerQueue)
        {
            while (queue.Count > 0)
            {
                ArraySegment<byte> seg = new ArraySegment<byte>(queue.Dequeue());
                if (isServerQueue) HandleServerReceivedDataArgs(new ServerReceivedDataArgs(seg, Channel.Reliable, LocalLoopbackConnId, Index));
                else HandleClientReceivedDataArgs(new ClientReceivedDataArgs(seg, Channel.Reliable, Index));
            }
        }

        private void SetServerState(LocalConnectionState next)
        {
            if (_serverState == next) return;
            _serverState = next;
            HandleServerConnectionState(new ServerConnectionStateArgs(next, Index));
        }

        private void SetClientState(LocalConnectionState next)
        {
            if (_clientState == next) return;
            _clientState = next;
            HandleClientConnectionState(new ClientConnectionStateArgs(next, Index));
        }
    }
}
