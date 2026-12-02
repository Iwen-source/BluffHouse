#nullable enable

using BluffHouse.Game.Bootstrap;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>灰盒 UI 根装配器：显式绑定 GameBootstrap 与四块灰盒屏幕。</summary>
    public sealed class GreyboxAppRoot : MonoBehaviour
    {
        private GameBootstrap? _bootstrap;
        private MainMenuScreen? _menu;
        private LobbyScreen? _lobby;
        private TableHud? _table;
        private ResultScreen? _result;

        private void Start()
        {
            EnsureAudioListener();
            EnsureEventSystem();
            Canvas canvas = CreateRootCanvas();

            GameObject bootGo = new GameObject("GameBootstrap");
            _bootstrap = bootGo.AddComponent<GameBootstrap>();
            AppFlow flow = _bootstrap.Flow;

            _menu = CreateScreen<MainMenuScreen>(canvas.transform, "MainMenuScreen");
            _lobby = CreateScreen<LobbyScreen>(canvas.transform, "LobbyScreen");
            _table = CreateScreen<TableHud>(canvas.transform, "TableHud");
            _result = CreateScreen<ResultScreen>(canvas.transform, "ResultScreen");

            _menu.Initialize(flow);
            _lobby.Initialize(flow);
            _table.Initialize(flow);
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
            GameObject go = new GameObject("GreyboxCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            return canvas;
        }

        private static void EnsureAudioListener()
        {
            Camera? mainCam = Camera.main;
            if (mainCam != null && mainCam.GetComponent<AudioListener>() == null)
            {
                mainCam.gameObject.AddComponent<AudioListener>();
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
