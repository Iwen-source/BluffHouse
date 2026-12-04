#nullable enable

using System.Net;
using System.Net.Sockets;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>酒馆联机大厅界面：底部自动居中布局、进出大厅自动重置 Ready、直连展示本机局域网 IP:端口并支持一键复制。</summary>
    public sealed class LobbyScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _roomCodeLabel;
        private RectTransform? _lanRow;
        private TextMeshProUGUI? _lanAddressLabel;
        private TextMeshProUGUI? _copyAddrBtnLabel;
        private readonly TextMeshProUGUI?[] _seatLabels = new TextMeshProUGUI?[4];
        private Button? _readyBtn;
        private TextMeshProUGUI? _readyBtnLabel;
        private Button? _startBtn;
        private TextMeshProUGUI? _startBtnLabel;
        private Button? _addBotBtn;
        private TextMeshProUGUI? _addBotBtnLabel;
        private Button? _inviteBtn;
        private TextMeshProUGUI? _inviteBtnLabel;
        private TextMeshProUGUI? _leaveBtnLabel;
        private string _cachedLanIp = "127.0.0.1";
        private bool _localReady;

        /// <summary>当前本地准备状态（只读，供断线重进重置验收）。</summary>
        public bool IsLocalReady => _localReady;

        /// <summary>绑定流程控制器并构建大厅控件。</summary>
        public void Initialize(AppFlow flow)
        {
            _flow = flow;
            _cachedLanIp = ResolveLocalLanIp();

            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "LobbyBg", new Color(0.08f, 0.06f, 0.06f, 1f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(root, "LobbyCard", Vector2.zero, new Vector2(720f, 616f), new Color(0.13f, 0.10f, 0.09f, 0.96f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 36f, TextAlignmentOptions.Center, new Vector2(0f, 256f), new Vector2(440f, 48f));
            _roomCodeLabel = GreyboxUiFactory.CreateLabel(card, "RoomCode", string.Empty, 19f, TextAlignmentOptions.Center, new Vector2(0f, 212f), new Vector2(580f, 32f));

            // 直连模式本机局域网 IP:端口展示 + 一键复制
            _lanRow = GreyboxUiFactory.CreateCardPanel(card, "LanAddrRow", new Vector2(0f, 170f), new Vector2(608f, 36f), new Color(0.16f, 0.14f, 0.13f, 0.92f));
            _lanAddressLabel = GreyboxUiFactory.CreateLabel(_lanRow, "LanAddrText", string.Empty, 15f, TextAlignmentOptions.MidlineLeft, new Vector2(-56f, 0f), new Vector2(456f, 30f));
            Button copyBtn = GreyboxUiFactory.CreateButton(_lanRow, "CopyAddrBtn", string.Empty, new Vector2(236f, 0f), new Vector2(112f, 28f), new Color(0.24f, 0.36f, 0.52f, 1f), OnClickCopyLanAddress);
            _copyAddrBtnLabel = copyBtn.GetComponentInChildren<TextMeshProUGUI>();

            for (int i = 0; i < 4; i++)
            {
                float y = 112f - (i * 58f);
                RectTransform slot = GreyboxUiFactory.CreateCardPanel(card, "SeatSlot_" + i, new Vector2(0f, y), new Vector2(608f, 48f), new Color(0.18f, 0.14f, 0.13f, 1f));
                _seatLabels[i] = GreyboxUiFactory.CreateLabel(slot, "Text", string.Empty, 19f, TextAlignmentOptions.MidlineLeft, new Vector2(16f, 0f), new Vector2(568f, 40f));
            }

            // P2-05：底部按钮栏采用 HorizontalLayoutGroup(MiddleCenter)，隐藏任意按钮后其余按钮自动居中
            GameObject btnRowGo = new GameObject("BottomButtonRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRowGo.transform.SetParent(card, false);
            RectTransform btnRowRt = btnRowGo.GetComponent<RectTransform>();
            btnRowRt.sizeDelta = new Vector2(640f, 52f);
            btnRowRt.anchoredPosition = new Vector2(0f, -172f);
            HorizontalLayoutGroup hlg = btnRowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 16f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            _readyBtn = GreyboxUiFactory.CreateButton(btnRowRt, "ReadyBtn", string.Empty, Vector2.zero, new Vector2(138f, 46f), new Color(0.20f, 0.44f, 0.30f, 1f), OnClickToggleReady);
            _readyBtnLabel = _readyBtn.GetComponentInChildren<TextMeshProUGUI>();
            _startBtn = GreyboxUiFactory.CreateButton(btnRowRt, "StartBtn", string.Empty, Vector2.zero, new Vector2(138f, 46f), new Color(0.62f, 0.42f, 0.16f, 1f), OnClickStart);
            _startBtnLabel = _startBtn.GetComponentInChildren<TextMeshProUGUI>();
            _addBotBtn = GreyboxUiFactory.CreateButton(btnRowRt, "AddBotBtn", string.Empty, Vector2.zero, new Vector2(138f, 46f), new Color(0.32f, 0.28f, 0.20f, 1f), OnClickAddBot);
            _addBotBtnLabel = _addBotBtn.GetComponentInChildren<TextMeshProUGUI>();
            _inviteBtn = GreyboxUiFactory.CreateButton(btnRowRt, "InviteBtn", string.Empty, Vector2.zero, new Vector2(138f, 46f), new Color(0.22f, 0.36f, 0.54f, 1f), OnClickInvite);
            _inviteBtnLabel = _inviteBtn.GetComponentInChildren<TextMeshProUGUI>();

            _leaveBtnLabel = GreyboxUiFactory.CreateButton(card, "LeaveBtn", string.Empty, new Vector2(0f, -242f), new Vector2(224f, 44f), new Color(0.50f, 0.16f, 0.16f, 1f), OnClickLeave).GetComponentInChildren<TextMeshProUGUI>();

            _flow.OnScreenChanged += HandleScreenChanged;
            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshStaticTexts();
        }

        private void OnDestroy()
        {
            if (_flow != null) _flow.OnScreenChanged -= HandleScreenChanged;
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshStaticTexts();

        private void HandleScreenChanged(AppScreenState screen)
        {
            // 进入大厅或断开回主菜单时一律重置本地 Ready 状态，避免脏勾选残留
            if (screen == AppScreenState.Lobby || screen == AppScreenState.MainMenu)
            {
                _localReady = false;
                RefreshStaticTexts();
            }
        }

        /// <summary>按当前客户端状态镜像刷新大厅视图。</summary>
        public void Refresh()
        {
            if (_flow == null || _flow.Client == null) return;
            ClientStateMirror state = _flow.Client.State;

            if (_roomCodeLabel != null)
            {
                _roomCodeLabel.text = GreyboxUiFactory.FormatOf("ui.lobby.room_code", state.RoomCode, state.MySeat);
            }

            bool showLan = !_flow.IsPlatformLobbyMode;
            if (_lanRow != null) _lanRow.gameObject.SetActive(showLan);
            if (showLan && _lanAddressLabel != null)
            {
                _lanAddressLabel.text = GreyboxUiFactory.FormatOf("ui.lobby.lan_addr", _cachedLanIp, _flow.CurrentPort);
            }

            for (int i = 0; i < 4; i++)
            {
                if (_seatLabels[i] != null) _seatLabels[i]!.text = GreyboxUiFactory.FormatOf("ui.lobby.seat_empty", i);
            }

            for (int i = 0; i < state.LobbyPlayers.Count; i++)
            {
                LobbyPlayerInfo p = state.LobbyPlayers[i];
                if (p.Seat < 4 && _seatLabels[p.Seat] != null)
                {
                    string hostTag = p.Seat == state.HostSeat ? " " + GreyboxUiFactory.TextOf("ui.lobby.host_tag") : string.Empty;
                    string botTag = p.IsBot ? " " + GreyboxUiFactory.TextOf("ui.table.bot_badge") : string.Empty;
                    string readyTag = p.Ready ? " " + GreyboxUiFactory.TextOf("ui.lobby.ready_tag") : " " + GreyboxUiFactory.TextOf("ui.lobby.wait_tag");
                    _seatLabels[p.Seat]!.text = string.Format("{0}  |  {1}{2}{3}{4}", p.Seat, p.Name, botTag, hostTag, readyTag);
                }
            }

            if (_readyBtnLabel != null) _readyBtnLabel.text = GreyboxUiFactory.TextOf(_localReady ? "ui.lobby.unready" : "ui.lobby.ready");

            bool isHost = state.MySeat >= 0 && state.MySeat == state.HostSeat;
            if (_startBtn != null) _startBtn.gameObject.SetActive(isHost);
            if (_addBotBtn != null) _addBotBtn.gameObject.SetActive(_flow.Server != null && state.LobbyPlayers.Count < 4);
            if (_inviteBtn != null) _inviteBtn.gameObject.SetActive(_flow.IsPlatformLobbyMode);
        }

        private void RefreshStaticTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.lobby.title");
            if (_readyBtnLabel != null) _readyBtnLabel.text = GreyboxUiFactory.TextOf(_localReady ? "ui.lobby.unready" : "ui.lobby.ready");
            if (_startBtnLabel != null) _startBtnLabel.text = GreyboxUiFactory.TextOf("ui.lobby.start");
            if (_addBotBtnLabel != null) _addBotBtnLabel.text = GreyboxUiFactory.TextOf("ui.lobby.add_bot");
            if (_inviteBtnLabel != null) _inviteBtnLabel.text = GreyboxUiFactory.TextOf("ui.lobby.invite");
            if (_leaveBtnLabel != null) _leaveBtnLabel.text = GreyboxUiFactory.TextOf("ui.lobby.leave");
            if (_copyAddrBtnLabel != null) _copyAddrBtnLabel.text = GreyboxUiFactory.TextOf("ui.lobby.copy_addr");
        }

        private void OnClickCopyLanAddress()
        {
            if (_flow == null) return;
            string addr = _cachedLanIp + ":" + _flow.CurrentPort;
            GUIUtility.systemCopyBuffer = addr;
            if (_lanAddressLabel != null)
            {
                _lanAddressLabel.text = GreyboxUiFactory.FormatOf("ui.lobby.copied_addr", _cachedLanIp, _flow.CurrentPort);
            }
        }

        private void OnClickToggleReady()
        {
            if (_flow?.Client == null) return;
            _localReady = !_localReady;
            _flow.Client.SetReady(_localReady);
            _flow.NotifyReadyChanged(_localReady);
        }

        private void OnClickStart() => _flow?.Client?.StartMatch(0);

        private void OnClickAddBot()
        {
            int nextIndex = _flow?.Server != null ? _flow.Server.Registry.OccupiedCount : 1;
            string botName = GreyboxUiFactory.TextOf("bot.name." + (nextIndex % 4));
            _flow?.Server?.AddBotToLobby(botName);
        }

        private void OnClickInvite() => _flow?.RequestInviteFriend();

        private void OnClickLeave()
        {
            _localReady = false;
            _flow?.LeaveToMenu();
        }

        private static string ResolveLocalLanIp()
        {
            try
            {
                IPAddress[] addrs = Dns.GetHostAddresses(Dns.GetHostName());
                for (int i = 0; i < addrs.Length; i++)
                {
                    if (addrs[i].AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(addrs[i]))
                    {
                        return addrs[i].ToString();
                    }
                }
            }
            catch
            {
                // 回退本机回环地址
            }

            return "127.0.0.1";
        }
    }
}
