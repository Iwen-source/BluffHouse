#nullable enable

using System;
using System.Globalization;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Meta;
using BluffHouse.Net.Client;
using BluffHouse.Net.Session;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam 平台与 AppFlow 的运行时桥接器：Steam 可用时接管大厅/P2P/邀请/语音/成就，不可用时无缝回落直连模式。</summary>
    public sealed class SteamFlowBridge : IDisposable
    {
        private static SteamFlowBridge? _activeBridge;

        private readonly AppFlow _flow;
        private readonly SteamService _service;
        private readonly SteamLobbyService _lobby;
        private readonly SteamInviteHandler _invites;
        private SteamVoiceService? _voiceService;
        private SteamTransport? _sharedTransport;
        private GameObject? _transportHost;
        private string _pendingHostNick = "Player";
        private ushort _pendingHostPort = AppFlow.DefaultPort;
        private bool _pendingHostFillAi;
        private bool _disposed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterBootstrapHook()
        {
            GameBootstrap.OnFlowCreated -= HandleFlowCreated;
            GameBootstrap.OnFlowCreated += HandleFlowCreated;
        }

        private static void HandleFlowCreated(AppFlow flow)
        {
            _activeBridge?.Dispose();
            _activeBridge = new SteamFlowBridge(flow, SteamService.EnsureInstance());
            _activeBridge.Initialize();
        }

        /// <summary>使用指定的 AppFlow 与 SteamService 构建桥接器（支持测试注入）。</summary>
        public SteamFlowBridge(AppFlow flow, SteamService service)
        {
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _lobby = new SteamLobbyService();
            _invites = new SteamInviteHandler();
        }

        /// <summary>当前是否已激活 Steam P2P 联机模式。</summary>
        public bool IsSteamModeActive => _service.IsAvailable;

        /// <summary>初始化 Steam 运行时并绑定 AppFlow（无 Steam 时安全回落直连模式）。</summary>
        public bool Initialize(string? appIdDirectoryOverride = null)
        {
            bool available = _service.Initialize(appIdDirectoryOverride);
            if (!available)
            {
                _flow.SetPlatformMode(false, "ui.mode.direct_ip");
                return false;
            }

            _lobby.Initialize();
            _invites.Initialize();

            _lobby.OnLobbyJoined += HandleLobbyJoined;
            _lobby.OnHostLeft += HandleHostLeft;
            _invites.OnJoinLobbyRequested += HandleJoinLobbyRequested;

            _flow.LocalAccountId = _service.LocalSteamId;
            _flow.DefaultNickname = _service.LocalPersonaName;
            _flow.HostSessionFactory = CreateSteamSession;
            _flow.ClientSessionFactory = CreateSteamSession;
            _flow.PlatformHostInterceptor = HandlePlatformHost;
            _flow.PlatformInviteHandler = () => _lobby.OpenInviteOverlay();
            _flow.PlatformLeaveHandler = () => _lobby.LeaveLobby();
            _flow.PlatformMatchStateHandler = playing =>
            {
                _lobby.SetMatchState(playing);
                if (playing) SyncVoiceSeatBindings();
            };
            _flow.PlatformReadyHandler = ready => _lobby.SetReady(ready);
            _flow.SetPlatformMode(true, "ui.mode.steam");

            AchievementService.Instance.SteamUnlockSync = apiName => SteamAchievementSync.TrySyncUnlock(apiName);
            _voiceService = new SteamVoiceService { IsFreeMic = AudioSettingsStore.Load().voiceFreeMic };
            NullVoiceService.Active = _voiceService;

            if (_invites.TryConsumePendingLobby(out ulong pendingLobbyId))
            {
                _lobby.JoinLobby(pendingLobbyId);
            }

            return true;
        }

        /// <summary>释放 Steam 大厅、邀请监听与底层传输对象。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _lobby.OnLobbyJoined -= HandleLobbyJoined;
            _lobby.OnHostLeft -= HandleHostLeft;
            _invites.OnJoinLobbyRequested -= HandleJoinLobbyRequested;
            _invites.Dispose();
            _lobby.Dispose();
            if (_voiceService != null)
            {
                _voiceService.Dispose();
                if (ReferenceEquals(NullVoiceService.Active, _voiceService))
                {
                    NullVoiceService.Active = new NullVoiceService();
                }

                _voiceService = null;
            }
            if (_transportHost != null)
            {
                UnityEngine.Object.Destroy(_transportHost);
                _transportHost = null;
                _sharedTransport = null;
            }
        }

        /// <summary>创建一个独立挂载 SteamTransport 的网络会话（供上层装配与回落测试使用）。</summary>
        public static INetworkSession CreateStandaloneSteamSession()
        {
            GameObject host = new GameObject("BluffHouse_SteamTransport_Standalone");
            UnityEngine.Object.DontDestroyOnLoad(host);
            SteamTransport transport = host.AddComponent<SteamTransport>();
            return new FishNetSession(transport);
        }

        private INetworkSession CreateSteamSession()
        {
            if (_sharedTransport == null)
            {
                _transportHost = new GameObject("BluffHouse_SteamTransport");
                UnityEngine.Object.DontDestroyOnLoad(_transportHost);
                _sharedTransport = _transportHost.AddComponent<SteamTransport>();
            }

            return new FishNetSession(_sharedTransport);
        }

        private bool HandlePlatformHost(string nickname, ushort port, bool fillWithAi)
        {
            if (!_service.IsAvailable) return false;
            _pendingHostNick = string.IsNullOrWhiteSpace(nickname) ? _service.LocalPersonaName : nickname;
            _pendingHostPort = port;
            _pendingHostFillAi = fillWithAi;
            return _lobby.CreateLobby(privateOnly: false);
        }

        private void HandleJoinLobbyRequested(ulong lobbyId)
        {
            if (!_service.IsAvailable || lobbyId == 0UL) return;
            _lobby.JoinLobby(lobbyId);
        }

        private void HandleLobbyJoined(bool ok, ulong lobbyId, ulong hostSteamId, string errorKey)
        {
            if (!ok)
            {
                _flow.NotifyNoticeKey(errorKey);
                return;
            }

            string hostAddress = hostSteamId.ToString(CultureInfo.InvariantCulture);
            string nick = string.IsNullOrWhiteSpace(_pendingHostNick) ? _service.LocalPersonaName : _pendingHostNick;
            if (hostSteamId == _service.LocalSteamId)
            {
                _flow.StartHostedSession(hostAddress, nick, _pendingHostPort, _pendingHostFillAi, usePlatformFactory: true);
            }
            else
            {
                _flow.JoinRoomWithSession(hostAddress, AppFlow.DefaultPort, _service.LocalPersonaName, usePlatformFactory: true);
            }
        }

        private void HandleHostLeft()
        {
            _flow.LeaveToMenu();
            _flow.NotifyNoticeKey("ui.steam.host_left");
        }

        private void SyncVoiceSeatBindings()
        {
            if (_voiceService == null || _flow.Client == null) return;
            ClientStateMirror state = _flow.Client.State;
            for (int seat = 0; seat < 4; seat++)
            {
                if (state.TryGetSeatIdentity(seat, out SeatIdentity id) && !id.IsBot && id.AccountId != 0UL)
                {
                    _voiceService.BindSeatSteamId(seat, id.AccountId);
                }
            }
        }
    }
}
