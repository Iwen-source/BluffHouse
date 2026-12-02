#nullable enable

using BluffHouse.Game.Bootstrap;
using TMPro;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    /// <summary>灰盒主菜单界面：支持建房、单人打 AI、直连加入与退出。</summary>
    public sealed class MainMenuScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private TMP_InputField? _nameInput;
        private TMP_InputField? _addressInput;
        private TextMeshProUGUI? _statusLabel;

        /// <summary>绑定流程控制器并构建灰盒控件。</summary>
        public void Initialize(AppFlow flow)
        {
            _flow = flow;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "MainMenuBg", new Color(0.10f, 0.11f, 0.14f, 1f));

            GreyboxUiFactory.CreateLabel(root, "Title", GreyboxUiFactory.TextOf("ui.title"), 48f, TextAlignmentOptions.Center, new Vector2(0f, 220f), new Vector2(600f, 80f));
            string defaultName = !string.IsNullOrWhiteSpace(flow.DefaultNickname) ? flow.DefaultNickname : "Player1";
            _nameInput = GreyboxUiFactory.CreateInputField(root, "NameInput", defaultName, new Vector2(0f, 120f), new Vector2(320f, 48f));
            _addressInput = GreyboxUiFactory.CreateInputField(root, "AddressInput", "127.0.0.1", new Vector2(0f, 60f), new Vector2(320f, 48f));

            GreyboxUiFactory.CreateButton(root, "HostBtn", GreyboxUiFactory.TextOf("ui.menu.host"), new Vector2(0f, -10f), new Vector2(320f, 52f), new Color(0.22f, 0.45f, 0.32f, 1f), OnClickHost);
            GreyboxUiFactory.CreateButton(root, "SoloAiBtn", GreyboxUiFactory.TextOf("ui.menu.host_ai"), new Vector2(0f, -75f), new Vector2(320f, 52f), new Color(0.20f, 0.36f, 0.54f, 1f), OnClickSoloAi);
            GreyboxUiFactory.CreateButton(root, "JoinBtn", GreyboxUiFactory.TextOf("ui.menu.join"), new Vector2(0f, -140f), new Vector2(320f, 52f), new Color(0.42f, 0.34f, 0.20f, 1f), OnClickJoin);
            GreyboxUiFactory.CreateButton(root, "QuitBtn", GreyboxUiFactory.TextOf("ui.menu.quit"), new Vector2(0f, -205f), new Vector2(320f, 52f), new Color(0.48f, 0.18f, 0.18f, 1f), OnClickQuit);

            _statusLabel = GreyboxUiFactory.CreateLabel(root, "Status", GreyboxUiFactory.TextOf(flow.PlatformModeNoticeKey), 20f, TextAlignmentOptions.Center, new Vector2(0f, -270f), new Vector2(700f, 40f));
        }

        /// <summary>更新状态提示键文本。</summary>
        public void ShowNotice(string key)
        {
            if (_statusLabel != null) _statusLabel.text = GreyboxUiFactory.TextOf(key);
        }

        private void OnClickHost()
        {
            if (_flow == null) return;
            string nick = _nameInput != null ? _nameInput.text : "Host";
            _flow.HostRoom(nick, AppFlow.DefaultPort, false);
        }

        private void OnClickSoloAi()
        {
            if (_flow == null) return;
            string nick = _nameInput != null ? _nameInput.text : "Host";
            _flow.HostRoom(nick, AppFlow.DefaultPort, true);
        }

        private void OnClickJoin()
        {
            if (_flow == null) return;
            string addr = _addressInput != null ? _addressInput.text : "127.0.0.1";
            string nick = _nameInput != null ? _nameInput.text : "Client";
            _flow.JoinRoom(addr, AppFlow.DefaultPort, nick);
        }

        private void OnClickQuit()
        {
            Application.Quit();
        }
    }
}
