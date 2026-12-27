#nullable enable

using System.Collections;
using System.Collections.Generic;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace BluffHouse.UI.Screens
{
    /// <summary>UI 根装配器：管理双语加载、四屏流程、设置/成就/举报/隐私弹窗、新手引导、成就 Toast 与 3D Table.unity 叠加切换。</summary>
    public sealed partial class GreyboxAppRoot : MonoBehaviour
    {
        private const string TableSceneName = "Table";

        [SerializeField] private TextAsset? _localizationCsv;
        [SerializeField] private StringTableSettings? _stringTableSettings;
        [SerializeField] private Sprite? _roundedUiSprite;
        [SerializeField] private AudioBank? _audioBank;
        [SerializeField] private AudioMixer? _audioMixer;

        private GameBootstrap? _bootstrap;
        private Camera? _bootCamera;
        private MainMenuScreen? _menu;
        private LobbyScreen? _lobby;
        private TableHud? _table;
        private ResultScreen? _result;
        private SettingsPanel? _settings;
        private AchievementsPanel? _achievements;
        private ModerationPanel? _moderation;
        private TutorialOverlay? _tutorial;
        private PrivacyPanel? _privacy;
        private enum TableSceneState { Unloaded = 0, Loading = 1, Loaded = 2, Unloading = 3 }

        private RectTransform? _toastPanel;
        private TextMeshProUGUI? _toastLabel;
        private float _toastHideAt;
        private TableSceneState _tableSceneState = TableSceneState.Unloaded;
        private bool _desiredTableScene;
        private bool _transitionPumpRunning;
        private readonly List<string> _sceneTransitionLog = new List<string>(16);

        /// <summary>累计执行 Table.unity 加载次数（供再来一局与互斥状态机验收）。</summary>
        public int TableSceneLoadCount { get; private set; }

        /// <summary>Table.unity 场景加载/卸载互斥状态机完整日志。</summary>
        public IReadOnlyList<string> SceneTransitionLog => _sceneTransitionLog;

        private void Update()
        {
            if (_toastPanel != null && _toastPanel.gameObject.activeSelf && Time.unscaledTime >= _toastHideAt)
            {
                _toastPanel.gameObject.SetActive(false);
            }

            SyncTutorialAndServerPause();
            SyncCameraLookLock();

            if (_bootstrap == null) return;
            AppScreenState state = _bootstrap.Flow.CurrentScreen;
            if (state == AppScreenState.Lobby) _lobby?.Refresh();
            else if (state == AppScreenState.Table) _table?.Refresh();
            else if (state == AppScreenState.Result) _result?.Refresh();
        }

        /// <summary>P1-10：单人模式教程激活时暂停本地权威服务端且居中弹窗；多人模式绝不暂停且切为左下角非阻塞提示条。</summary>
        private void SyncTutorialAndServerPause()
        {
            if (_bootstrap == null) return;
            bool inTable = _bootstrap.Flow.CurrentScreen == AppScreenState.Table;
            bool isSolo = _bootstrap.Flow.IsSoloMatch;
            if (_tutorial != null)
            {
                _tutorial.SetCompactCornerMode(!isSolo);
            }

            if (_bootstrap.Flow.Server != null)
            {
                bool shouldPause = inTable && isSolo && TutorialService.Instance.IsActive;
                _bootstrap.Flow.Server.SetPaused(shouldPause, System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }
        }

        /// <summary>当设置/举报/单人阻塞教程/结算等模态面板任一打开时自动锁定 3D 相机，全部关闭时恢复。</summary>
        private void SyncCameraLookLock()
        {
            if (TableController.Active?.CameraRig == null) return;
            bool modalOpen =
                (_settings != null && _settings.gameObject.activeInHierarchy) ||
                (_moderation != null && _moderation.gameObject.activeInHierarchy) ||
                (_tutorial != null && _tutorial.IsBlockingModal) ||
                (_result != null && _result.gameObject.activeInHierarchy);
            TableController.Active.CameraRig.SetLookEnabled(!modalOpen);
        }

        private void OnDestroy()
        {
            AchievementService.Instance.OnAchievementUnlocked -= HandleAchievementUnlocked;
            if (_bootstrap != null)
            {
                _bootstrap.Flow.OnScreenChanged -= SwitchScreen;
                _bootstrap.Flow.OnNoticeKey -= HandleNoticeKey;
            }

            NullVoiceService.Active.SetTableActive(false);
        }

        private void HandleNoticeKey(string key) => _menu?.ShowNotice(key);

        private void OpenModerationForSeat(int seat, string displayName)
        {
            if (_moderation == null || _bootstrap?.Flow.Client == null) return;
            ClientStateMirror state = _bootstrap.Flow.Client.State;
            bool hasIdentity = state.TryGetSeatIdentity(seat, out SeatIdentity identity);
            if (hasIdentity && identity.IsBot) return;

            ulong targetAccountId = hasIdentity ? identity.AccountId : 0UL;
            AccountIdSource source = targetAccountId != 0UL ? AccountIdSource.Steam : AccountIdSource.Direct;
            string? directSessionId = source == AccountIdSource.Direct ? state.BuildDirectSessionId(seat) : null;
            string targetNickname = hasIdentity && !string.IsNullOrWhiteSpace(identity.Name) ? identity.Name : displayName;
            ulong reporter = _bootstrap.Flow.IsPlatformLobbyMode ? _bootstrap.Flow.LocalAccountId : 0UL;
            _moderation.ShowForSeat(seat, displayName, targetNickname, targetAccountId, directSessionId, source, reporter, state.MatchId);
        }

        private void HandleAchievementUnlocked(string apiName)
        {
            if (_toastPanel == null || _toastLabel == null) return;
            string achName = GreyboxUiFactory.TextOf("ach." + apiName + ".name");
            _toastLabel.text = GreyboxUiFactory.FormatOf("ui.ach.toast", achName);
            _toastPanel.gameObject.SetActive(true);
            _toastHideAt = Time.unscaledTime + 3.2f;
        }

        private void SwitchScreen(AppScreenState screen)
        {
            if (_menu != null) _menu.gameObject.SetActive(screen == AppScreenState.MainMenu);
            if (_lobby != null) _lobby.gameObject.SetActive(screen == AppScreenState.Lobby);
            if (_table != null) _table.gameObject.SetActive(screen == AppScreenState.Table);
            if (_result != null) _result.gameObject.SetActive(screen == AppScreenState.Result);
            if (screen != AppScreenState.Table) _moderation?.Hide();

            _desiredTableScene = screen == AppScreenState.Table || screen == AppScreenState.Result;
            if (!_transitionPumpRunning)
            {
                StartCoroutine(CoPumpTableSceneTransitions());
            }
        }

        /// <summary>P1-08：Table.unity 串行互斥状态机泵，严禁并发加载与卸载重叠。</summary>
        private IEnumerator CoPumpTableSceneTransitions()
        {
            _transitionPumpRunning = true;
            try
            {
                while (true)
                {
                    if (_desiredTableScene && _tableSceneState == TableSceneState.Unloaded)
                    {
                        yield return CoLoadTableScene();
                        continue;
                    }

                    if (!_desiredTableScene && _tableSceneState == TableSceneState.Loaded)
                    {
                        yield return CoUnloadTableScene();
                        continue;
                    }

                    break;
                }
            }
            finally
            {
                _transitionPumpRunning = false;
            }
        }

        private IEnumerator CoLoadTableScene()
        {
            if (!Application.CanStreamedLevelBeLoaded(TableSceneName))
            {
                // 场景未进 Build Settings 时必须放弃本次加载并清掉期望状态，
                // 否则泵循环会在同一帧内无限重试 CoLoadTableScene 直接挂死。
                Debug.LogError("[C4-SCENE] Table scene is not in Build Settings; staying on boot scene.");
                _desiredTableScene = false;
                yield break;
            }
            _tableSceneState = TableSceneState.Loading;
            TableSceneLoadCount++;
            LogSceneTransition("Unloaded->Loading (loadCount=" + TableSceneLoadCount + ")");

            void OnTableLoaded(Scene loaded, LoadSceneMode mode)
            {
                if (loaded.name == TableSceneName) SetBootAudioListenerEnabled(false);
            }

            SceneManager.sceneLoaded += OnTableLoaded;
            try
            {
                AsyncOperation? op = SceneManager.LoadSceneAsync(TableSceneName, LoadSceneMode.Additive);
                if (op != null) { while (!op.isDone) yield return null; }
            }
            finally
            {
                SceneManager.sceneLoaded -= OnTableLoaded;
            }

            SetBootAudioListenerEnabled(false);
            _tableSceneState = TableSceneState.Loaded;
            LogSceneTransition("Loading->Loaded");
            if (_bootCamera != null) _bootCamera.gameObject.SetActive(false);
            _table?.SetHas3DSceneBackground(true);

            if (TableController.Active != null && _bootstrap != null)
            {
                TableController.Active.BindFlow(_bootstrap.Flow);
                if (TableController.Active.EventPlayer != null && _table != null)
                {
                    TableController.Active.EventPlayer.OnRedFlashChanged += _table.SetRedFlashAlpha;
                }
            }

            _tutorial?.Refresh();
        }

        private IEnumerator CoUnloadTableScene()
        {
            _tableSceneState = TableSceneState.Unloading;
            LogSceneTransition("Loaded->Unloading");
            if (TableController.Active?.EventPlayer != null && _table != null)
            {
                TableController.Active.EventPlayer.OnRedFlashChanged -= _table.SetRedFlashAlpha;
            }

            NullVoiceService.Active.SetTableActive(false);
            _table?.SetRedFlashAlpha(0f);
            _table?.SetHas3DSceneBackground(false);

            // 先关闭 Table 侧相机监听，再同步开启 Boot 相机监听，确保异步卸载期间恒为 1 个 AudioListener
            DisableTableSceneAudioListeners();
            if (_bootCamera != null) _bootCamera.gameObject.SetActive(true);
            SetBootAudioListenerEnabled(true);

            Scene scene = SceneManager.GetSceneByName(TableSceneName);
            if (scene.IsValid() && scene.isLoaded)
            {
                AsyncOperation? op = SceneManager.UnloadSceneAsync(TableSceneName);
                if (op != null) { while (!op.isDone) yield return null; }
            }

            _tableSceneState = TableSceneState.Unloaded;
            LogSceneTransition("Unloading->Unloaded");
            AudioDirector.Active?.RestoreMenuAudio();
        }

        private void LogSceneTransition(string step)
        {
            string entry = "[C4-SCENE] " + step + " | state=" + _tableSceneState + " | desired=" + _desiredTableScene;
            _sceneTransitionLog.Add(entry);
            Debug.Log(entry);
        }

        private static void DisableTableSceneAudioListeners()
        {
            Scene scene = SceneManager.GetSceneByName(TableSceneName);
            if (!scene.IsValid() || !scene.isLoaded) return;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                AudioListener[] listeners = root.GetComponentsInChildren<AudioListener>(true);
                for (int i = 0; i < listeners.Length; i++)
                {
                    listeners[i].enabled = false;
                }
            }
        }

        private void SetBootAudioListenerEnabled(bool enabled)
        {
            if (_bootCamera == null) return;
            AudioListener? listener = _bootCamera.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = enabled;
        }

    }
}
