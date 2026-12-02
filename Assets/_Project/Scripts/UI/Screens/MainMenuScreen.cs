#nullable enable

using System;
using BluffHouse.Game.Bootstrap;
using TMPro;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    /// <summary>酒馆主菜单界面：8px 栅格与 4px 圆角风格，支持建房、单人打 AI、直连加入、音量设置与退出。</summary>
    public sealed class MainMenuScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private Action? _onOpenSettings;
        private TMP_InputField? _nameInput;
        private TMP_InputField? _addressInput;
        private TextMeshProUGUI? _statusLabel;

        /// <summary>绑定流程控制器并构建主菜单控件。</summary>
        public void Initialize(AppFlow flow, Action? onOpenSettings = null)
        {
            _flow = flow;
            _onOpenSettings = onOpenSettings;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "MainMenuBg", new Color(0.08f, 0.06f, 0.06f, 1f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(root, "MenuCard", Vector2.zero, new Vector2(464f, 608f), new Color(0.13f, 0.10f, 0.09f, 0.96f));

            GreyboxUiFactory.CreateLabel(card, "Title", GreyboxUiFactory.TextOf("ui.title"), 48f, TextAlignmentOptions.Center, new Vector2(0f, 240f), new Vector2(400f, 64f));
            GreyboxUiFactory.CreateLabel(card, "Subtitle", GreyboxUiFactory.TextOf("ui.subtitle"), 18f, TextAlignmentOptions.Center, new Vector2(0f, 192f), new Vector2(400f, 32f));

            string defaultName = !string.IsNullOrWhiteSpace(flow.DefaultNickname) ? flow.DefaultNickname : "Player1";
            GreyboxUiFactory.CreateLabel(card, "NickLabel", GreyboxUiFactory.TextOf("ui.menu.nick_label"), 16f, TextAlignmentOptions.MidlineLeft, new Vector2(-128f, 144f), new Vector2(128f, 24f));
            _nameInput = GreyboxUiFactory.CreateInputField(card, "NameInput", defaultName, new Vector2(0f, 112f), new Vector2(368f, 44f));
            GreyboxUiFactory.CreateLabel(card, "AddrLabel", GreyboxUiFactory.TextOf("ui.menu.addr_label"), 16f, TextAlignmentOptions.MidlineLeft, new Vector2(-128f, 68f), new Vector2(128f, 24f));
            _addressInput = GreyboxUiFactory.CreateInputField(card, "AddressInput", "127.0.0.1", new Vector2(0f, 36f), new Vector2(368f, 44f));

            GreyboxUiFactory.CreateButton(card, "HostBtn", GreyboxUiFactory.TextOf("ui.menu.host"), new Vector2(0f, -32f), new Vector2(368f, 48f), new Color(0.20f, 0.44f, 0.30f, 1f), OnClickHost);
            GreyboxUiFactory.CreateButton(card, "SoloAiBtn", GreyboxUiFactory.TextOf("ui.menu.host_ai"), new Vector2(0f, -88f), new Vector2(368f, 48f), new Color(0.62f, 0.42f, 0.16f, 1f), OnClickSoloAi);
            GreyboxUiFactory.CreateButton(card, "JoinBtn", GreyboxUiFactory.TextOf("ui.menu.join"), new Vector2(0f, -144f), new Vector2(368f, 48f), new Color(0.24f, 0.34f, 0.50f, 1f), OnClickJoin);
            GreyboxUiFactory.CreateButton(card, "SettingsBtn", GreyboxUiFactory.TextOf("ui.menu.settings"), new Vector2(-96f, -204f), new Vector2(176f, 44f), new Color(0.28f, 0.24f, 0.22f, 1f), OnClickSettings);
            GreyboxUiFactory.CreateButton(card, "QuitBtn", GreyboxUiFactory.TextOf("ui.menu.quit"), new Vector2(96f, -204f), new Vector2(176f, 44f), new Color(0.50f, 0.16f, 0.16f, 1f), OnClickQuit);

            _statusLabel = GreyboxUiFactory.CreateLabel(card, "Status", GreyboxUiFactory.TextOf(flow.PlatformModeNoticeKey), 16f, TextAlignmentOptions.Center, new Vector2(0f, -264f), new Vector2(420f, 36f));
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

        private void OnClickSettings() => _onOpenSettings?.Invoke();

        private void OnClickQuit() => Application.Quit();
    }
}
