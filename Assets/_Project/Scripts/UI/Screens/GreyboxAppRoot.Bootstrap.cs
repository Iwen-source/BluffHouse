#nullable enable

using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    public sealed partial class GreyboxAppRoot
    {
        /// <summary>由 Editor 构建工具注入序列化主题、双语表与全局音频混音器资源。</summary>
        public void ConfigureAssets(
            TextAsset? localizationCsv,
            Sprite? roundedUiSprite,
            AudioBank? audioBank,
            StringTableSettings? stringTableSettings = null,
            AudioMixer? audioMixer = null)
        {
            _localizationCsv = localizationCsv;
            _roundedUiSprite = roundedUiSprite;
            _audioBank = audioBank;
            if (stringTableSettings != null) _stringTableSettings = stringTableSettings;
            if (audioMixer != null) _audioMixer = audioMixer;
        }

        private void Start()
        {
            AudioSettingsData saved = AudioSettingsStore.Load();
            if (_stringTableSettings != null)
            {
                Localizer.LoadFromSettings(_stringTableSettings, saved.languageCode);
            }

            GreyboxUiFactory.ConfigureTheme(_roundedUiSprite, _stringTableSettings == null ? _localizationCsv : null);
            NullVoiceService.Active.IsFreeMic = saved.voiceFreeMic;

            _bootCamera = Camera.main;
            EnsureAudioListener();
            EnsureGlobalAudioDirector();
            EnsureEventSystem();
            Canvas canvas = CreateRootCanvas();

            GameObject bootGo = new GameObject("GameBootstrap");
            _bootstrap = bootGo.AddComponent<GameBootstrap>();
            AppFlow flow = _bootstrap.Flow;

            _menu = CreateScreen<MainMenuScreen>(canvas.transform, "MainMenuScreen");
            _lobby = CreateScreen<LobbyScreen>(canvas.transform, "LobbyScreen");
            _table = CreateScreen<TableHud>(canvas.transform, "TableHud");
            _result = CreateScreen<ResultScreen>(canvas.transform, "ResultScreen");
            _tutorial = CreateScreen<TutorialOverlay>(canvas.transform, "TutorialOverlay");
            _settings = CreateScreen<SettingsPanel>(canvas.transform, "SettingsPanel");
            _achievements = CreateScreen<AchievementsPanel>(canvas.transform, "AchievementsPanel");
            _moderation = CreateScreen<ModerationPanel>(canvas.transform, "ModerationPanel");
            _privacy = CreateScreen<PrivacyPanel>(canvas.transform, "PrivacyPanel");

            _settings.Initialize();
            _achievements.Initialize();
            _moderation.Initialize();
            _privacy.Initialize();
            _tutorial.Initialize();
            _menu.Initialize(flow, _settings.Show, _achievements.Show, _privacy.Show);
            _lobby.Initialize(flow);
            _table.Initialize(flow, _settings.Show, OpenModerationForSeat);
            _result.Initialize(flow);

            _toastPanel = GreyboxUiFactory.CreateCardPanel(canvas.transform, "AchToast", new Vector2(0f, -12f), new Vector2(460f, 44f), new Color(0.62f, 0.44f, 0.14f, 0.96f));
            _toastPanel.anchorMin = new Vector2(0.5f, 1f);
            _toastPanel.anchorMax = new Vector2(0.5f, 1f);
            _toastPanel.pivot = new Vector2(0.5f, 1f);
            _toastPanel.anchoredPosition = new Vector2(0f, -12f);
            _toastLabel = GreyboxUiFactory.CreateLabel(_toastPanel, "Text", string.Empty, 17f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(440f, 36f));
            _toastPanel.gameObject.SetActive(false);

            AchievementService.Instance.OnAchievementUnlocked += HandleAchievementUnlocked;
            flow.OnScreenChanged += SwitchScreen;
            flow.OnNoticeKey += HandleNoticeKey;
            SwitchScreen(flow.CurrentScreen);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ReleaseAchCaptureHook.AttachIfRequested(_achievements, canvas, _bootCamera);
#endif
        }

        private void EnsureGlobalAudioDirector()
        {
            AudioDirector dir = AudioDirector.EnsureGlobalInstance(_audioBank, _audioMixer);
            dir.StartMenuAmbience();
        }

        private static T CreateScreen<T>(Transform parent, string name) where T : MonoBehaviour
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return go.AddComponent<T>();
        }

        private static Canvas CreateRootCanvas()
        {
            GameObject go = new GameObject("BluffHouseCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return canvas;
        }

        private void EnsureAudioListener()
        {
            if (_bootCamera != null && _bootCamera.GetComponent<AudioListener>() == null) _bootCamera.gameObject.AddComponent<AudioListener>();
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }
    }
}
