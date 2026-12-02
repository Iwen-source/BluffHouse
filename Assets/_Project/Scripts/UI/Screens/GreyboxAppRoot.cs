#nullable enable

using System.Collections;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Table;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>UI 根装配器：显式绑定 GameBootstrap、四块界面、设置弹窗以及进入对局时的 3D Table.unity 叠加加载。</summary>
    public sealed class GreyboxAppRoot : MonoBehaviour
    {
        private const string TableSceneName = "Table";

        [SerializeField] private TextAsset? _localizationCsv;
        [SerializeField] private Sprite? _roundedUiSprite;
        [SerializeField] private AudioBank? _audioBank;

        private GameBootstrap? _bootstrap;
        private Camera? _bootCamera;
        private MainMenuScreen? _menu;
        private LobbyScreen? _lobby;
        private TableHud? _table;
        private ResultScreen? _result;
        private SettingsPanel? _settings;
        private bool _tableSceneLoaded;
        private bool _tableSceneLoading;

        /// <summary>由 Editor 构建工具注入序列化主题资源（杜绝 Resources.Load）。</summary>
        public void ConfigureAssets(TextAsset? localizationCsv, Sprite? roundedUiSprite, AudioBank? audioBank)
        {
            _localizationCsv = localizationCsv;
            _roundedUiSprite = roundedUiSprite;
            _audioBank = audioBank;
        }

        private void Start()
        {
            GreyboxUiFactory.ConfigureTheme(_roundedUiSprite, _localizationCsv);
            _bootCamera = Camera.main;
            EnsureAudioListener();
            EnsureMenuAudioDirector();
            EnsureEventSystem();
            Canvas canvas = CreateRootCanvas();

            GameObject bootGo = new GameObject("GameBootstrap");
            _bootstrap = bootGo.AddComponent<GameBootstrap>();
            AppFlow flow = _bootstrap.Flow;

            _menu = CreateScreen<MainMenuScreen>(canvas.transform, "MainMenuScreen");
            _lobby = CreateScreen<LobbyScreen>(canvas.transform, "LobbyScreen");
            _table = CreateScreen<TableHud>(canvas.transform, "TableHud");
            _result = CreateScreen<ResultScreen>(canvas.transform, "ResultScreen");
            _settings = CreateScreen<SettingsPanel>(canvas.transform, "SettingsPanel");

            _settings.Initialize();
            _menu.Initialize(flow, _settings.Show);
            _lobby.Initialize(flow);
            _table.Initialize(flow, _settings.Show);
            _result.Initialize(flow);

            flow.OnScreenChanged += SwitchScreen;
            flow.OnNoticeKey += key => _menu.ShowNotice(key);
            SwitchScreen(flow.CurrentScreen);
        }

        private void Update()
        {
            if (_bootstrap == null) return;
            AppScreenState state = _bootstrap.Flow.CurrentScreen;
            if (state == AppScreenState.Lobby) _lobby?.Refresh();
            else if (state == AppScreenState.Table) _table?.Refresh();
            else if (state == AppScreenState.Result) _result?.Refresh();
        }

        private void SwitchScreen(AppScreenState screen)
        {
            if (_menu != null) _menu.gameObject.SetActive(screen == AppScreenState.MainMenu);
            if (_lobby != null) _lobby.gameObject.SetActive(screen == AppScreenState.Lobby);
            if (_table != null) _table.gameObject.SetActive(screen == AppScreenState.Table);
            if (_result != null) _result.gameObject.SetActive(screen == AppScreenState.Result);

            bool needTableScene = screen == AppScreenState.Table || screen == AppScreenState.Result;
            if (needTableScene && !_tableSceneLoaded && !_tableSceneLoading)
            {
                StartCoroutine(CoLoadTableScene());
            }
            else if (!needTableScene && _tableSceneLoaded)
            {
                StartCoroutine(CoUnloadTableScene());
            }
        }

        private IEnumerator CoLoadTableScene()
        {
            if (!Application.CanStreamedLevelBeLoaded(TableSceneName)) yield break;
            _tableSceneLoading = true;
            AsyncOperation? op = SceneManager.LoadSceneAsync(TableSceneName, LoadSceneMode.Additive);
            if (op != null)
            {
                while (!op.isDone) yield return null;
            }

            _tableSceneLoading = false;
            _tableSceneLoaded = true;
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
        }

        private IEnumerator CoUnloadTableScene()
        {
            if (TableController.Active?.EventPlayer != null && _table != null)
            {
                TableController.Active.EventPlayer.OnRedFlashChanged -= _table.SetRedFlashAlpha;
            }

            _table?.SetRedFlashAlpha(0f);
            _table?.SetHas3DSceneBackground(false);
            if (_bootCamera != null) _bootCamera.gameObject.SetActive(true);
            _tableSceneLoaded = false;

            Scene scene = SceneManager.GetSceneByName(TableSceneName);
            if (scene.IsValid() && scene.isLoaded)
            {
                AsyncOperation? op = SceneManager.UnloadSceneAsync(TableSceneName);
                if (op != null)
                {
                    while (!op.isDone) yield return null;
                }
            }
        }

        private void EnsureMenuAudioDirector()
        {
            if (AudioDirector.Active != null || _audioBank == null) return;
            GameObject go = new GameObject("MenuAudioDirector");
            DontDestroyOnLoad(go);
            AudioDirector dir = go.AddComponent<AudioDirector>();
            dir.Configure(_audioBank);
        }

        private static T CreateScreen<T>(Transform parent, string name) where T : MonoBehaviour
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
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
            return canvas;
        }

        private void EnsureAudioListener()
        {
            if (_bootCamera != null && _bootCamera.GetComponent<AudioListener>() == null)
            {
                _bootCamera.gameObject.AddComponent<AudioListener>();
            }
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }
        }
    }
}
