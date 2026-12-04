#nullable enable

using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>酒馆联机大厅界面：支持中英即时切换、4 席位状态、准备切换、邀请好友与房主开始。</summary>
    public sealed class LobbyScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _roomCodeLabel;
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
        private bool _localReady;

        /// <summary>绑定流程控制器并构建大厅控件。</summary>
        public void Initialize(AppFlow flow)
        {
            _flow = flow;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "LobbyBg", new Color(0.08f, 0.06f, 0.06f, 1f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(root, "LobbyCard", Vector2.zero, new Vector2(720f, 592f), new Color(0.13f, 0.10f, 0.09f, 0.96f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 38f, TextAlignmentOptions.Center, new Vector2(0f, 240f), new Vector2(400f, 56f));
            _roomCodeLabel = GreyboxUiFactory.CreateLabel(card, "RoomCode", string.Empty, 20f, TextAlignmentOptions.Center, new Vector2(0f, 192f), new Vector2(560f, 36f));

            for (int i = 0; i < 4; i++)
            {
                float y = 120f - (i * 64f);
                RectTransform slot = GreyboxUiFactory.CreateCardPanel(card, "SeatSlot_" + i, new Vector2(0f, y), new Vector2(608f, 52f), new Color(0.18f, 0.14f, 0.13f, 1f));
                _seatLabels[i] = GreyboxUiFactory.CreateLabel(slot, "Text", string.Empty, 20f, TextAlignmentOptions.MidlineLeft, new Vector2(16f, 0f), new Vector2(568f, 44f));
            }

            _readyBtn = GreyboxUiFactory.CreateButton(card, "ReadyBtn", string.Empty, new Vector2(-224f, -168f), new Vector2(136f, 48f), new Color(0.20f, 0.44f, 0.30f, 1f), OnClickToggleReady);
            _readyBtnLabel = _readyBtn.GetComponentInChildren<TextMeshProUGUI>();
            _startBtn = GreyboxUiFactory.CreateButton(card, "StartBtn", string.Empty, new Vector2(-72f, -168f), new Vector2(136f, 48f), new Color(0.62f, 0.42f, 0.16f, 1f), OnClickStart);
            _startBtnLabel = _startBtn.GetComponentInChildren<TextMeshProUGUI>();
            _addBotBtn = GreyboxUiFactory.CreateButton(card, "AddBotBtn", string.Empty, new Vector2(72f, -168f), new Vector2(136f, 48f), new Color(0.32f, 0.28f, 0.20f, 1f), OnClickAddBot);
            _addBotBtnLabel = _addBotBtn.GetComponentInChildren<TextMeshProUGUI>();
            _inviteBtn = GreyboxUiFactory.CreateButton(card, "InviteBtn", string.Empty, new Vector2(224f, -168f), new Vector2(136f, 48f), new Color(0.22f, 0.36f, 0.54f, 1f), OnClickInvite);
            _inviteBtnLabel = _inviteBtn.GetComponentInChildren<TextMeshProUGUI>();
            _leaveBtnLabel = GreyboxUiFactory.CreateButton(card, "LeaveBtn", string.Empty, new Vector2(0f, -236f), new Vector2(224f, 44f), new Color(0.50f, 0.16f, 0.16f, 1f), OnClickLeave).GetComponentInChildren<TextMeshProUGUI>();

            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshStaticTexts();
        }

        private void OnDestroy()
        {
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshStaticTexts();

        /// <summary>按当前客户端状态镜像刷新大厅视图。</summary>
        public void Refresh()
        {
            if (_flow == null || _flow.Client == null) return;
            ClientStateMirror state = _flow.Client.State;

            if (_roomCodeLabel != null)
            {
                _roomCodeLabel.text = GreyboxUiFactory.FormatOf("ui.lobby.room_code", state.RoomCode, state.MySeat);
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
                    string readyTag = p.Ready ? " " + GreyboxUiFactory.TextOf("ui.lobby.ready_tag") : " " + GreyboxUiFactory.TextOf("ui.lobby.wait_tag");
                    _seatLabels[p.Seat]!.text = string.Format("{0}  |  {1}{2}{3}", p.Seat, p.Name, hostTag, readyTag);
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
    }
}
