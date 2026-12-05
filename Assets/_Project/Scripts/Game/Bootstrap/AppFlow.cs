#nullable enable

using System;
using BluffHouse.Core;
using BluffHouse.Game.Localization;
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

        /// <summary>当前活跃会话绑定的局域网直连端口。</summary>
        public ushort CurrentPort => _lastPort;

        /// <summary>当前所处界面状态。</summary>
        public AppScreenState CurrentScreen { get; private set; } = AppScreenState.MainMenu;

        /// <summary>当前是否处于平台联机模式（如 Steam P2P；false 表示直连回落模式）。</summary>
        public bool IsPlatformLobbyMode { get; private set; }

        /// <summary>当前运行模式对应的本地化提示键。</summary>
        public string PlatformModeNoticeKey { get; private set; } = "ui.mode.direct_ip";

        /// <summary>本机平台账号 ID（无平台时默认为 0）。</summary>
        public ulong LocalAccountId { get; set; }

        /// <summary>平台提供的默认昵称（可选）。</summary>
        public string DefaultNickname { get; set; } = string.Empty;

        /// <summary>自定义 Host 会话工厂（未设置时默认创建 Tugboat UDP 会话）。</summary>
        public Func<INetworkSession>? HostSessionFactory { get; set; }

        /// <summary>自定义 Client 会话工厂（未设置时默认创建 Tugboat UDP 会话）。</summary>
        public Func<INetworkSession>? ClientSessionFactory { get; set; }

#if UNITY_EDITOR
        /// <summary>供编辑器集成测试复现固定服务端牌局，默认使用安全随机源。</summary>
        public int? ServerSeedForTests { get; set; }
#endif

        /// <summary>平台建房拦截回调（如先建 Steam Lobby 再启动会话；返回 true 表示已接管）。</summary>
        public Func<string, ushort, bool, bool>? PlatformHostInterceptor { get; set; }

        /// <summary>平台好友邀请触发回调。</summary>
        public Action? PlatformInviteHandler { get; set; }

        /// <summary>离开房间时的平台清理回调。</summary>
        public Action? PlatformLeaveHandler { get; set; }

        /// <summary>对局开始/结束时的平台状态同步回调。</summary>
        public Action<bool>? PlatformMatchStateHandler { get; set; }

        /// <summary>客户端准备状态变化时的平台同步回调。</summary>
        public Action<bool>? PlatformReadyHandler { get; set; }

        /// <summary>当前权威服务端实例（仅房主非空）。</summary>
        public MatchServer? Server => _server;

        /// <summary>当前是否为单人房主对阵 AI 模式（多人联机模式为 false，绝不允许暂停对局）。</summary>
        public bool IsSoloMatch => _server != null && _server.IsSoloVsBots;

        /// <summary>当前客户端控制器。</summary>
        public MatchClient? Client => _client;

        /// <summary>当前断线会话是否具有可用于重连的令牌。</summary>
        public bool CanReconnect => _client is { IsConnected: false } client && !string.IsNullOrEmpty(client.State.ReconnectToken);

        /// <summary>界面切换通知事件。</summary>
        public event Action<AppScreenState>? OnScreenChanged;

        /// <summary>状态提示文本键通知事件。</summary>
        public event Action<string>? OnNoticeKey;

        /// <summary>设置当前联机平台模式与提示键。</summary>
        public void SetPlatformMode(bool isPlatformLobbyMode, string noticeKey)
        {
            IsPlatformLobbyMode = isPlatformLobbyMode;
            PlatformModeNoticeKey = string.IsNullOrEmpty(noticeKey) ? "ui.mode.direct_ip" : noticeKey;
            OnNoticeKey?.Invoke(PlatformModeNoticeKey);
        }

        /// <summary>向界面推送一条本地化状态提示键。</summary>
        public void NotifyNoticeKey(string noticeKey)
        {
            if (!string.IsNullOrEmpty(noticeKey))
            {
                OnNoticeKey?.Invoke(noticeKey);
            }
        }

        /// <summary>以房主身份开房并接入本机客户端（可选自动补齐 3 个 AI 方便单机试玩）。</summary>
        public bool HostRoom(string nickname, ushort port = DefaultPort, bool fillWithAi = false)
        {
            if (!fillWithAi && PlatformHostInterceptor != null && PlatformHostInterceptor(nickname, port, false))
            {
                return true;
            }

            return StartHostedSession("127.0.0.1", nickname, port, fillWithAi, usePlatformFactory: false);
        }

        /// <summary>直接启动权威服务端与本机客户端会话（供直连模式或平台大厅建房完成后调用）。</summary>
        public bool StartHostedSession(
            string localConnectAddress,
            string nickname,
            ushort port,
            bool fillWithAi,
            bool usePlatformFactory)
        {
            ShutdownSessions();
            _lastHostAddress = string.IsNullOrWhiteSpace(localConnectAddress) ? "127.0.0.1" : localConnectAddress.Trim();
            _lastPort = port;

            _hostSession = usePlatformFactory && HostSessionFactory != null ? HostSessionFactory() : new FishNetSession();
#if UNITY_EDITOR
            _server = new MatchServer(_hostSession, seed: ServerSeedForTests);
#else
            _server = new MatchServer(_hostSession);
#endif
            if (!_server.Start(port))
            {
                OnNoticeKey?.Invoke("ui.error.host_failed");
                ShutdownSessions();
                return false;
            }

            _pendingFillBots = fillWithAi;
            _clientSession = usePlatformFactory && ClientSessionFactory != null ? ClientSessionFactory() : new FishNetSession();
            _client = CreateBoundClient(_clientSession);
            ulong accountId = IsPlatformLobbyMode ? LocalAccountId : 0UL;
            if (!_client.Connect(_lastHostAddress, port, nickname, accountId))
            {
                OnNoticeKey?.Invoke("ui.error.host_failed");
                ShutdownSessions();
                return false;
            }

            SetScreen(AppScreenState.Lobby);
            return true;
        }

        /// <summary>以客户端身份直连指定 IP/地址与端口加入房间。</summary>
        public bool JoinRoom(string address, ushort port, string nickname)
        {
            return JoinRoomWithSession(address, port, nickname, usePlatformFactory: false);
        }

        /// <summary>以客户端身份通过指定工厂（直连或平台 P2P）连接目标房主。</summary>
        public bool JoinRoomWithSession(string address, ushort port, string nickname, bool usePlatformFactory)
        {
            ShutdownSessions();
            _lastHostAddress = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            _lastPort = port;

            _clientSession = usePlatformFactory && ClientSessionFactory != null ? ClientSessionFactory() : new FishNetSession();
            _client = CreateBoundClient(_clientSession);
            if (!_client.Connect(_lastHostAddress, _lastPort, nickname, LocalAccountId))
            {
                OnNoticeKey?.Invoke("ui.error.join_failed");
                ShutdownSessions();
                return false;
            }

            SetScreen(AppScreenState.Lobby);
            return true;
        }

        /// <summary>触发平台好友邀请窗口（仅平台联机模式有效）。</summary>
        public void RequestInviteFriend()
        {
            PlatformInviteHandler?.Invoke();
        }

        /// <summary>通知平台同步本地准备状态。</summary>
        public void NotifyReadyChanged(bool ready)
        {
            PlatformReadyHandler?.Invoke(ready);
        }

        /// <summary>尝试使用当前保存的令牌重连最近房间。</summary>
        public bool TryReconnect()
        {
            if (_client == null || !CanReconnect) return false;
            if (_client.Reconnect(_lastHostAddress, _lastPort)) return true;
            LeaveToMenu();
            NotifyNoticeKey("ui.error.room_not_found");
            return false;
        }

        /// <summary>离开当前房间返回主菜单。</summary>
        public void LeaveToMenu()
        {
            ShutdownSessions();
            PlatformLeaveHandler?.Invoke();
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

            PlatformMatchStateHandler?.Invoke(false);
            SetScreen(AppScreenState.Lobby);
        }

        /// <summary>每帧轮询驱动服务端与客户端网络收发。</summary>
        public void Tick(long nowMs)
        {
            _server?.Poll(nowMs);
            _client?.Poll(nowMs);
            if (_client?.State.LastHelloRejectionReason is string reason)
            {
                string noticeKey = reason switch
                {
                    "protocol_mismatch" => "ui.error.protocol_mismatch",
                    "match_in_progress" => "ui.error.match_in_progress",
                    "invalid_token" => "ui.error.invalid_token",
                    "reconnect_token_expired" => "ui.error.reconnect_token_expired",
                    "room_not_found" => "ui.error.room_not_found",
                    _ => "ui.error.join_failed"
                };
                LeaveToMenu();
                NotifyNoticeKey(noticeKey);
            }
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
                _server.AddBotToLobby(Localizer.Get("bot.name.0"));
                _server.AddBotToLobby(Localizer.Get("bot.name.1"));
                _server.AddBotToLobby(Localizer.Get("bot.name.2"));
            }
            else if (msg is MatchStartMsg || msg is SnapshotMsg)
            {
                if (_client != null && _client.State.Phase != MatchPhase.Ended && _client.State.Phase != MatchPhase.Lobby)
                {
                    if (msg is MatchStartMsg) PlatformMatchStateHandler?.Invoke(true);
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
            SetScreen(AppScreenState.MainMenu);
            OnNoticeKey?.Invoke("ui.notice.disconnected");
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
