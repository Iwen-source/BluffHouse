#nullable enable

using System;
using System.IO;
using Steamworks;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam 平台生命周期单例：负责初始化、主线程回调泵、安全关闭与无 Steam 回落。</summary>
    public sealed class SteamService : MonoBehaviour
    {
        private static SteamService? _instance;
        private bool _initialized;
        private bool _forceUnavailable;

        /// <summary>全局唯一 SteamService 实例。</summary>
        public static SteamService? Instance => _instance;

        /// <summary>静态快捷判断 Steam 当前是否可用。</summary>
        public static bool IsSteamAvailable => _instance != null && _instance.IsAvailable;

        /// <summary>当前 Steam 运行时是否已成功初始化。</summary>
        public bool IsAvailable { get; private set; }

        /// <summary>当前已读取并生效的 AppID（不可用时为 0）。</summary>
        public uint ActiveAppId { get; private set; }

        /// <summary>本地登录用户的 64 位 SteamID（不可用时为 0）。</summary>
        public ulong LocalSteamId { get; private set; }

        /// <summary>本地登录用户的 Steam 昵称（不可用时为空串）。</summary>
        public string LocalPersonaName { get; private set; } = string.Empty;

        /// <summary>初始化完成通知（参数为是否可用）。</summary>
        public event Action<bool>? OnInitialized;

        /// <summary>获取或创建持久化在场景间的 SteamService 单例对象。</summary>
        public static SteamService EnsureInstance()
        {
            if (_instance != null) return _instance;
            GameObject go = new GameObject("BluffHouse_SteamService");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<SteamService>();
            return _instance;
        }

        /// <summary>供测试显式模拟“无 Steam 客户端”环境，禁止在业务代码中调用。</summary>
        public void SetForceUnavailableForTest(bool forceUnavailable)
        {
            _forceUnavailable = forceUnavailable;
        }

        /// <summary>尝试初始化 SteamAPI 与 SDR 网络；无 Steam 或配置缺失时安全返回 false。</summary>
        /// <param name="appIdDirectoryOverride">可选 AppID 文件检索目录（默认使用当前工作目录）。</param>
        public bool Initialize(string? appIdDirectoryOverride = null)
        {
            if (_initialized) return IsAvailable;
            _initialized = true;
            IsAvailable = false;
            ActiveAppId = 0U;
            LocalSteamId = 0UL;
            LocalPersonaName = string.Empty;

            if (_forceUnavailable)
            {
                LogFallback();
                OnInitialized?.Invoke(false);
                return false;
            }

            try
            {
                string searchDir = string.IsNullOrWhiteSpace(appIdDirectoryOverride)
                    ? Directory.GetCurrentDirectory()
                    : appIdDirectoryOverride!;

                uint configuredAppId = 0U;
                bool hasAppIdFile = SteamConfig.TryReadAppIdFromDirectory(searchDir, out configuredAppId);
                bool launchedViaSteam = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamAppId"));

                if (!hasAppIdFile && !launchedViaSteam)
                {
                    LogFallback();
                    OnInitialized?.Invoke(false);
                    return false;
                }

                if (!Packsize.Test() || !DllCheck.Test())
                {
                    LogFallback();
                    OnInitialized?.Invoke(false);
                    return false;
                }

                if (!SteamAPI.Init())
                {
                    LogFallback();
                    OnInitialized?.Invoke(false);
                    return false;
                }

                IsAvailable = true;
                ActiveAppId = configuredAppId > 0U ? configuredAppId : SteamUtils.GetAppID().m_AppId;
                LocalSteamId = SteamUser.GetSteamID().m_SteamID;
                LocalPersonaName = SteamFriends.GetPersonaName() ?? "Player";

                try
                {
                    SteamNetworkingUtils.InitRelayNetworkAccess();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Steam] InitRelayNetworkAccess warning: " + ex.Message);
                }

                SteamPresence.SetInMenu();
                OnInitialized?.Invoke(true);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Steam] Init exception: " + ex.Message);
                LogFallback();
                IsAvailable = false;
                OnInitialized?.Invoke(false);
                return false;
            }
        }

        /// <summary>安全关闭 SteamAPI 并重置本地状态。</summary>
        public void Shutdown()
        {
            if (!_initialized) return;
            bool wasAvailable = IsAvailable;
            IsAvailable = false;
            _initialized = false;
            ActiveAppId = 0U;
            LocalSteamId = 0UL;
            LocalPersonaName = string.Empty;

            if (!wasAvailable) return;
            try
            {
                SteamPresence.Clear();
                SteamAPI.Shutdown();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Steam] Shutdown warning: " + ex.Message);
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            if (!IsAvailable) return;
            try
            {
                SteamAPI.RunCallbacks();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Steam] RunCallbacks exception: " + ex.Message);
            }
        }

        private void OnApplicationQuit()
        {
            Shutdown();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                Shutdown();
                _instance = null;
            }
        }

        private static void LogFallback()
        {
            Debug.Log("[Steam] unavailable, falling back to direct IP");
        }
    }
}
