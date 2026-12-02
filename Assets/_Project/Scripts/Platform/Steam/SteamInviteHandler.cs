#nullable enable

using System;
using Steamworks;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam 好友邀请处理器：统一监听覆盖层邀请、Rich Presence 加入请求与启动 +connect_lobby 参数。</summary>
    public sealed class SteamInviteHandler : IDisposable
    {
        private Callback<GameLobbyJoinRequested_t>? _lobbyJoinRequestedCb;
        private Callback<GameRichPresenceJoinRequested_t>? _richPresenceJoinCb;
        private bool _disposed;

        /// <summary>最近一条尚未被消费的待加入大厅 ID（为 0 表示无待处理邀请）。</summary>
        public ulong PendingLobbyId { get; private set; }

        /// <summary>收到有效大厅加入邀请时触发（即使在主菜单或大厅外也能即时响应）。</summary>
        public event Action<ulong>? OnJoinLobbyRequested;

        /// <summary>初始化 Steam 邀请回调并扫描命令行 +connect_lobby 启动参数。</summary>
        public void Initialize(string[]? commandLineArgs = null)
        {
            CheckCommandLineArgs(commandLineArgs ?? Environment.GetCommandLineArgs());
            if (!SteamService.IsSteamAvailable) return;
            try
            {
                _lobbyJoinRequestedCb = Callback<GameLobbyJoinRequested_t>.Create(HandleLobbyJoinRequested);
                _richPresenceJoinCb = Callback<GameRichPresenceJoinRequested_t>.Create(HandleRichPresenceJoinRequested);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamInvite] Callback init failed: " + ex.Message);
            }
        }

        /// <summary>检查命令行参数中是否存在 +connect_lobby 并触发加入请求。</summary>
        public bool CheckCommandLineArgs(string[]? args)
        {
            if (!SteamConfig.TryParseConnectArgs(args, out ulong lobbyId)) return false;
            NotifyJoinRequested(lobbyId);
            return true;
        }

        /// <summary>取出并清空当前缓存的待加入大厅 ID。</summary>
        public bool TryConsumePendingLobby(out ulong lobbyId)
        {
            lobbyId = PendingLobbyId;
            PendingLobbyId = 0UL;
            return lobbyId != 0UL;
        }

        /// <summary>释放 Steam 邀请回调句柄。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _lobbyJoinRequestedCb?.Dispose();
            _richPresenceJoinCb?.Dispose();
        }

        private void HandleLobbyJoinRequested(GameLobbyJoinRequested_t cb)
        {
            try
            {
                ulong lobbyId = cb.m_steamIDLobby.m_SteamID;
                if (lobbyId != 0UL)
                {
                    NotifyJoinRequested(lobbyId);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamInvite] HandleLobbyJoinRequested exception: " + ex.Message);
            }
        }

        private void HandleRichPresenceJoinRequested(GameRichPresenceJoinRequested_t cb)
        {
            try
            {
                if (SteamConfig.TryParseConnectString(cb.m_rgchConnect, out ulong lobbyId))
                {
                    NotifyJoinRequested(lobbyId);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamInvite] HandleRichPresenceJoinRequested exception: " + ex.Message);
            }
        }

        private void NotifyJoinRequested(ulong lobbyId)
        {
            PendingLobbyId = lobbyId;
            OnJoinLobbyRequested?.Invoke(lobbyId);
        }
    }
}
