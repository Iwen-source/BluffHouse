#nullable enable

using System;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>酒馆主菜单界面：支持中英实时切换、建房、单人打 AI、加入、成就、设置、隐私说明与打开日志目录。</summary>
    public sealed class MainMenuScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private Action? _onOpenSettings;
        private Action? _onOpenAchievements;
        private Action? _onOpenPrivacy;
        private TMP_InputField? _nameInput;
        private TMP_InputField? _addressInput;

        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _subtitleLabel;
        private TextMeshProUGUI? _nickLabel;
        private TextMeshProUGUI? _addrLabel;
        private TextMeshProUGUI? _hostBtnLabel;
        private TextMeshProUGUI? _soloBtnLabel;
        private TextMeshProUGUI? _joinBtnLabel;
        private TextMeshProUGUI? _achBtnLabel;
        private TextMeshProUGUI? _settingsBtnLabel;
        private TextMeshProUGUI? _logsBtnLabel;
        private TextMeshProUGUI? _privacyBtnLabel;
        private TextMeshProUGUI? _quitBtnLabel;
        private TextMeshProUGUI? _statusLabel;
        private Button? _reconnectButton;
        private TextMeshProUGUI? _reconnectLabel;
        private string _lastNoticeKey = "ui.mode.direct_ip";

        /// <summary>主菜单状态标签正在显示的本地化文本。</summary>
        public string CurrentNoticeText => _statusLabel?.text ?? string.Empty;

        /// <summary>绑定流程控制器与弹窗回调并构建主菜单控件。</summary>
        public void Initialize(AppFlow flow, Action? onOpenSettings = null, Action? onOpenAchievements = null, Action? onOpenPrivacy = null)
        {
            _flow = flow;
            _onOpenSettings = onOpenSettings;
            _onOpenAchievements = onOpenAchievements;
            _onOpenPrivacy = onOpenPrivacy;
            _lastNoticeKey = flow.PlatformModeNoticeKey;

            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "MainMenuBg", new Color(0.08f, 0.06f, 0.06f, 1f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(root, "MenuCard", Vector2.zero, new Vector2(512f, 656f), new Color(0.13f, 0.10f, 0.09f, 0.96f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 44f, TextAlignmentOptions.Center, new Vector2(0f, 272f), new Vector2(440f, 56f));
            _subtitleLabel = GreyboxUiFactory.CreateLabel(card, "Subtitle", string.Empty, 17f, TextAlignmentOptions.Center, new Vector2(0f, 228f), new Vector2(440f, 28f));

            string defaultName = !string.IsNullOrWhiteSpace(flow.DefaultNickname) ? flow.DefaultNickname : "Player1";
            _nickLabel = GreyboxUiFactory.CreateLabel(card, "NickLabel", string.Empty, 15f, TextAlignmentOptions.MidlineLeft, new Vector2(-140f, 184f), new Vector2(140f, 24f));
            _nameInput = GreyboxUiFactory.CreateInputField(card, "NameInput", defaultName, new Vector2(0f, 152f), new Vector2(416f, 40f));
            _addrLabel = GreyboxUiFactory.CreateLabel(card, "AddrLabel", string.Empty, 15f, TextAlignmentOptions.MidlineLeft, new Vector2(-140f, 112f), new Vector2(140f, 24f));
            _addressInput = GreyboxUiFactory.CreateInputField(card, "AddressInput", "127.0.0.1", new Vector2(0f, 80f), new Vector2(416f, 40f));

            _hostBtnLabel = GreyboxUiFactory.CreateButton(card, "HostBtn", string.Empty, new Vector2(0f, 16f), new Vector2(416f, 46f), new Color(0.20f, 0.44f, 0.30f, 1f), OnClickHost).GetComponentInChildren<TextMeshProUGUI>();
            _soloBtnLabel = GreyboxUiFactory.CreateButton(card, "SoloAiBtn", string.Empty, new Vector2(0f, -38f), new Vector2(416f, 46f), new Color(0.62f, 0.42f, 0.16f, 1f), OnClickSoloAi).GetComponentInChildren<TextMeshProUGUI>();
            _joinBtnLabel = GreyboxUiFactory.CreateButton(card, "JoinBtn", string.Empty, new Vector2(0f, -92f), new Vector2(416f, 46f), new Color(0.24f, 0.34f, 0.50f, 1f), OnClickJoin).GetComponentInChildren<TextMeshProUGUI>();

            _achBtnLabel = GreyboxUiFactory.CreateButton(card, "AchBtn", string.Empty, new Vector2(-108f, -150f), new Vector2(200f, 42f), new Color(0.38f, 0.30f, 0.16f, 1f), () => _onOpenAchievements?.Invoke()).GetComponentInChildren<TextMeshProUGUI>();
            _settingsBtnLabel = GreyboxUiFactory.CreateButton(card, "SettingsBtn", string.Empty, new Vector2(108f, -150f), new Vector2(200f, 42f), new Color(0.28f, 0.24f, 0.22f, 1f), () => _onOpenSettings?.Invoke()).GetComponentInChildren<TextMeshProUGUI>();

            _logsBtnLabel = GreyboxUiFactory.CreateButton(card, "LogsBtn", string.Empty, new Vector2(-140f, -204f), new Vector2(132f, 38f), new Color(0.22f, 0.20f, 0.20f, 1f), () => PrivacyMask.OpenLogDirectory()).GetComponentInChildren<TextMeshProUGUI>();
            _privacyBtnLabel = GreyboxUiFactory.CreateButton(card, "PrivacyBtn", string.Empty, new Vector2(0f, -204f), new Vector2(136f, 38f), new Color(0.22f, 0.20f, 0.20f, 1f), () => _onOpenPrivacy?.Invoke()).GetComponentInChildren<TextMeshProUGUI>();
            _quitBtnLabel = GreyboxUiFactory.CreateButton(card, "QuitBtn", string.Empty, new Vector2(140f, -204f), new Vector2(132f, 38f), new Color(0.50f, 0.16f, 0.16f, 1f), Application.Quit).GetComponentInChildren<TextMeshProUGUI>();

            _reconnectButton = GreyboxUiFactory.CreateButton(card, "ReconnectBtn", string.Empty, new Vector2(0f, -244f), new Vector2(416f, 32f), new Color(0.24f, 0.34f, 0.50f, 1f), OnClickReconnect);
            _reconnectLabel = _reconnectButton.GetComponentInChildren<TextMeshProUGUI>();
            _statusLabel = GreyboxUiFactory.CreateLabel(card, "Status", string.Empty, 15f, TextAlignmentOptions.Center, new Vector2(0f, -290f), new Vector2(460f, 54f));

            TextMeshProUGUI versionLabel = GreyboxUiFactory.CreateLabel(root, "VersionStamp", string.Format("v{0} ({1}) | {2}", Application.version, BuildInfo.CommitShortHash, BuildInfo.ProcessStartTimeText), 12f, TextAlignmentOptions.BottomRight, Vector2.zero, new Vector2(320f, 22f));
            RectTransform vRt = versionLabel.rectTransform;
            vRt.anchorMin = new Vector2(1f, 0f);
            vRt.anchorMax = new Vector2(1f, 0f);
            vRt.pivot = new Vector2(1f, 0f);
            vRt.anchoredPosition = new Vector2(-16f, 12f);
            versionLabel.color = new Color(0.55f, 0.52f, 0.50f, 0.72f);

            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshTexts();
        }

        private void OnDestroy()
        {
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshTexts();

        private void OnEnable() => RefreshReconnectButton();

        /// <summary>更新状态提示键文本。</summary>
        public void ShowNotice(string key)
        {
            _lastNoticeKey = key;
            if (_statusLabel != null) _statusLabel.text = GreyboxUiFactory.TextOf(key);
            RefreshReconnectButton();
        }

        /// <summary>按当前语言刷新全部主菜单静态文本。</summary>
        public void RefreshTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.title");
            if (_subtitleLabel != null) _subtitleLabel.text = GreyboxUiFactory.TextOf("ui.subtitle");
            if (_nickLabel != null) _nickLabel.text = GreyboxUiFactory.TextOf("ui.menu.nick_label");
            if (_addrLabel != null) _addrLabel.text = GreyboxUiFactory.TextOf("ui.menu.addr_label");
            if (_hostBtnLabel != null) _hostBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.host");
            if (_soloBtnLabel != null) _soloBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.host_ai");
            if (_joinBtnLabel != null) _joinBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.join");
            if (_achBtnLabel != null) _achBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.achievements");
            if (_settingsBtnLabel != null) _settingsBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.settings");
            if (_logsBtnLabel != null) _logsBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.open_logs");
            if (_privacyBtnLabel != null) _privacyBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.privacy");
            if (_quitBtnLabel != null) _quitBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.quit");
            if (_reconnectLabel != null) _reconnectLabel.text = GreyboxUiFactory.TextOf("ui.menu.reconnect");
            if (_statusLabel != null) _statusLabel.text = GreyboxUiFactory.TextOf(_lastNoticeKey);
            RefreshReconnectButton();
        }

        private void RefreshReconnectButton()
        {
            if (_reconnectButton != null) _reconnectButton.gameObject.SetActive(_flow?.CanReconnect == true);
        }

        private void OnClickReconnect()
        {
            _flow?.TryReconnect();
            RefreshReconnectButton();
        }

        private void OnClickHost()
        {
            if (_flow == null) return;
            _flow.HostRoom(_nameInput != null ? _nameInput.text : "Host", AppFlow.DefaultPort, false);
        }

        private void OnClickSoloAi()
        {
            if (_flow == null) return;
            _flow.HostRoom(_nameInput != null ? _nameInput.text : "Host", AppFlow.DefaultPort, true);
        }

        private void OnClickJoin()
        {
            if (_flow == null) return;
            _flow.JoinRoom(_addressInput != null ? _addressInput.text : "127.0.0.1", AppFlow.DefaultPort, _nameInput != null ? _nameInput.text : "Client");
        }
    }
}
