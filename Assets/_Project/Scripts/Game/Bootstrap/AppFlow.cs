#nullable enable

using System;
using BluffHouse.Core;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;

namespace BluffHouse.Game.Bootstrap
{
    /// <summary>应用主界面流程状态枚举。</summary>
    public enum AppScreenState
    {
        /// <summary>主菜单界面。</summary>
        MainMenu = 0,

        /// <summary>联机大厅界面。</summary>
        Lobby = 1,

        /// <summary>牌桌对局界面。</summary>
        Table = 2,

        /// <summary>对局结算界面。</summary>
        Result = 3
    }

    /// <summary>主流程控制器：管理主菜单/大厅/牌桌/结算状态切换以及 Host 与 Client 会话生命周期。</summary>
    public sealed class AppFlow : IDisposable
    {
        /// <summary>默认局域网直连端口号。</summary>
        public const ushort DefaultPort = 7777;

        private INetworkSession? _hostSession;
        private INetworkSession? _clientSession;
        private MatchServer? _server;
        private MatchClient? _client;
        private string _lastHostAddress = "127.0.0.1";
        private ushort _lastPort = DefaultPort;
        private bool _pendingFillBots;

        /// <summary>当前所处界面状态。</summary>
        public AppScreenState CurrentScreen { get; private set; } = AppScreenState.MainMenu;

        /// <summary>当前权威服务端实例（仅房主非空）。</summary>
        public MatchServer? Server => _server;

        /// <summary>当前客户端控制器。</summary>
        public MatchClient? Client => _client;

        /// <summary>界面切换通知事件。</summary>
        public event Action<AppScreenState>? OnScreenChanged;

        /// <summary>状态提示文本键通知事件。</summary>
        public event Action<string>? OnNoticeKey;

        /// <summary>以房主身份开房并接入本机客户端（可选自动补齐 3 个 AI 方便单机试玩）。</summary>
        public bool HostRoom(string nickname, ushort port = DefaultPort, bool fillWithAi = false)
        {
            ShutdownSessions();
            _lastHostAddress = "127.0.0.1";
            _lastPort = port;

            _hostSession = new FishNetSession();
            _server = new MatchServer(_hostSession);
            if (!_server.Start(port))
            {
                OnNoticeKey?.Invoke("ui.error.host_failed");
                ShutdownSessions();
                return false;
            }

            _pendingFillBots = fillWithAi;
            _clientSession = new FishNetSession();
            _client = CreateBoundClient(_clientSession);
            if (!_client.Connect("127.0.0.1", port, nickname, 10001UL))
            {
                OnNoticeKey?.Invoke("ui.error.host_failed");
                ShutdownSessions();
                return false;
            }

            SetScreen(AppScreenState.Lobby);
            return true;
        }

        /// <summary>以客户端身份直连指定 IP 与端口加入房间。</summary>
        public bool JoinRoom(string address, ushort port, string nickname)
        {
            ShutdownSessions();
            _lastHostAddress = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            _lastPort = port;

            _clientSession = new FishNetSession();
            _client = CreateBoundClient(_clientSession);
            if (!_client.Connect(_lastHostAddress, _lastPort, nickname, 0UL))
            {
                OnNoticeKey?.Invoke("ui.error.join_failed");
                ShutdownSessions();
                return false;
            }

            SetScreen(AppScreenState.Lobby);
            return true;
        }

        /// <summary>尝试使用当前保存的令牌重连最近房间。</summary>
        public bool TryReconnect()
        {
            if (_client == null || string.IsNullOrEmpty(_client.State.ReconnectToken)) return false;
            return _client.Reconnect(_lastHostAddress, _lastPort);
        }

        /// <summary>离开当前房间返回主菜单。</summary>
        public void LeaveToMenu()
        {
            ShutdownSessions();
            SetScreen(AppScreenState.MainMenu);
        }

        /// <summary>结算页点击返回大厅（保持连接）。</summary>
        public void ReturnToLobby()
        {
            if (_client == null || !_client.IsConnected)
            {
                LeaveToMenu();
                return;
            }

            SetScreen(AppScreenState.Lobby);
        }

        /// <summary>每帧轮询驱动服务端与客户端网络收发。</summary>
        public void Tick(long nowMs)
        {
            _server?.Poll(nowMs);
            _client?.Poll(nowMs);
        }

        /// <summary>释放全部网络资源。</summary>
        public void Dispose()
        {
            ShutdownSessions();
        }

        private MatchClient CreateBoundClient(INetworkSession session)
        {
            MatchClient client = new MatchClient(session);
            client.State.OnStateChanged += HandleClientMessage;
            client.OnDisconnected += HandleClientDisconnected;
            return client;
        }

        private void HandleClientMessage(INetMessage msg)
        {
            if (msg is HelloAckMsg ack && ack.Ok && _pendingFillBots && _server != null)
            {
                _pendingFillBots = false;
                _server.AddBotToLobby("Bot_Gambler");
                _server.AddBotToLobby("Bot_Lady");
                _server.AddBotToLobby("Bot_Elder");
            }
            else if (msg is MatchStartMsg || msg is SnapshotMsg)
            {
                if (_client != null && _client.State.Phase != MatchPhase.Ended && _client.State.Phase != MatchPhase.Lobby)
                {
                    SetScreen(AppScreenState.Table);
                }
            }
            else if (msg is MatchEndedMsg)
            {
                SetScreen(AppScreenState.Result);
            }
        }

        private void HandleClientDisconnected(string reason)
        {
            OnNoticeKey?.Invoke("ui.notice.disconnected");
            SetScreen(AppScreenState.MainMenu);
        }

        private void ShutdownSessions()
        {
            _pendingFillBots = false;
            if (_client != null)
            {
                _client.State.OnStateChanged -= HandleClientMessage;
                _client.OnDisconnected -= HandleClientDisconnected;
                _client.Dispose();
                _client = null;
            }

            _clientSession?.Dispose();
            _clientSession = null;

            _server?.Dispose();
            _server = null;

            _hostSession?.Dispose();
            _hostSession = null;
        }

        private void SetScreen(AppScreenState next)
        {
            if (CurrentScreen == next) return;
            CurrentScreen = next;
            OnScreenChanged?.Invoke(next);
        }
    }
}
