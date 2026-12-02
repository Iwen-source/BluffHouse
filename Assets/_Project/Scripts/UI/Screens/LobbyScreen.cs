#nullable enable

using System.Globalization;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>灰盒大厅界面：展示 4 个座位格、房间码、准备按钮、房主开始按钮与离开按钮。</summary>
    public sealed class LobbyScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private TextMeshProUGUI? _roomCodeLabel;
        private readonly TextMeshProUGUI?[] _seatLabels = new TextMeshProUGUI?[4];
        private Button? _readyBtn;
        private TextMeshProUGUI? _readyBtnLabel;
        private Button? _startBtn;
        private Button? _addBotBtn;
        private Button? _inviteBtn;
        private bool _localReady;

        /// <summary>绑定流程控制器并构建灰盒大厅控件。</summary>
        public void Initialize(AppFlow flow)
        {
            _flow = flow;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "LobbyBg", new Color(0.11f, 0.13f, 0.16f, 1f));

            GreyboxUiFactory.CreateLabel(root, "Title", GreyboxUiFactory.TextOf("ui.lobby.title"), 40f, TextAlignmentOptions.Center, new Vector2(0f, 250f), new Vector2(400f, 60f));
            _roomCodeLabel = GreyboxUiFactory.CreateLabel(root, "RoomCode", "ROOM: ----", 26f, TextAlignmentOptions.Center, new Vector2(0f, 195f), new Vector2(420f, 45f));

            for (int i = 0; i < 4; i++)
            {
                float y = 115f - (i * 68f);
                RectTransform slot = GreyboxUiFactory.CreatePanel(root, "SeatSlot_" + i, new Color(0.18f, 0.20f, 0.25f, 1f));
                slot.anchorMin = new Vector2(0.5f, 0.5f);
                slot.anchorMax = new Vector2(0.5f, 0.5f);
                slot.sizeDelta = new Vector2(560f, 54f);
                slot.anchoredPosition = new Vector2(0f, y);
                _seatLabels[i] = GreyboxUiFactory.CreateLabel(slot, "Text", "SEAT " + i + " : EMPTY", 22f, TextAlignmentOptions.MidlineLeft, new Vector2(16f, 0f), new Vector2(520f, 48f));
            }

            _readyBtn = GreyboxUiFactory.CreateButton(root, "ReadyBtn", GreyboxUiFactory.TextOf("ui.lobby.ready"), new Vector2(-240f, -190f), new Vector2(150f, 52f), new Color(0.22f, 0.45f, 0.32f, 1f), OnClickToggleReady);
            _readyBtnLabel = _readyBtn.GetComponentInChildren<TextMeshProUGUI>();
            _startBtn = GreyboxUiFactory.CreateButton(root, "StartBtn", GreyboxUiFactory.TextOf("ui.lobby.start"), new Vector2(-80f, -190f), new Vector2(150f, 52f), new Color(0.20f, 0.38f, 0.60f, 1f), OnClickStart);
            _addBotBtn = GreyboxUiFactory.CreateButton(root, "AddBotBtn", GreyboxUiFactory.TextOf("ui.lobby.add_bot"), new Vector2(80f, -190f), new Vector2(150f, 52f), new Color(0.42f, 0.34f, 0.20f, 1f), OnClickAddBot);
            _inviteBtn = GreyboxUiFactory.CreateButton(root, "InviteBtn", GreyboxUiFactory.TextOf("ui.lobby.invite"), new Vector2(240f, -190f), new Vector2(150f, 52f), new Color(0.25f, 0.36f, 0.56f, 1f), OnClickInvite);
            GreyboxUiFactory.CreateButton(root, "LeaveBtn", GreyboxUiFactory.TextOf("ui.lobby.leave"), new Vector2(0f, -260f), new Vector2(220f, 48f), new Color(0.48f, 0.18f, 0.18f, 1f), OnClickLeave);
        }

        /// <summary>按当前客户端状态镜像刷新大厅视图。</summary>
        public void Refresh()
        {
            if (_flow == null || _flow.Client == null) return;
            ClientStateMirror state = _flow.Client.State;

            if (_roomCodeLabel != null)
            {
                _roomCodeLabel.text = "ROOM: " + state.RoomCode + "  |  SEAT: " + state.MySeat;
            }

            for (int i = 0; i < 4; i++)
            {
                if (_seatLabels[i] != null) _seatLabels[i]!.text = string.Format(CultureInfo.InvariantCulture, "SEAT {0} : EMPTY", i);
            }

            for (int i = 0; i < state.LobbyPlayers.Count; i++)
            {
                LobbyPlayerInfo p = state.LobbyPlayers[i];
                if (p.Seat < 4 && _seatLabels[p.Seat] != null)
                {
                    string hostTag = p.Seat == state.HostSeat ? " [HOST]" : string.Empty;
                    string readyTag = p.Ready ? " [READY]" : " [WAIT]";
                    _seatLabels[p.Seat]!.text = string.Format(CultureInfo.InvariantCulture, "SEAT {0} : {1}{2}{3}", p.Seat, p.Name, hostTag, readyTag);
                }
            }

            if (_readyBtnLabel != null)
            {
                _readyBtnLabel.text = GreyboxUiFactory.TextOf(_localReady ? "ui.lobby.unready" : "ui.lobby.ready");
            }

            bool isHost = state.MySeat >= 0 && state.MySeat == state.HostSeat;
            if (_startBtn != null) _startBtn.gameObject.SetActive(isHost);
            if (_addBotBtn != null) _addBotBtn.gameObject.SetActive(_flow.Server != null && state.LobbyPlayers.Count < 4);
            if (_inviteBtn != null) _inviteBtn.gameObject.SetActive(_flow.IsPlatformLobbyMode);
        }

        private void OnClickToggleReady()
        {
            if (_flow?.Client == null) return;
            _localReady = !_localReady;
            _flow.Client.SetReady(_localReady);
            _flow.NotifyReadyChanged(_localReady);
        }

        private void OnClickInvite()
        {
            _flow?.RequestInviteFriend();
        }

        private void OnClickStart()
        {
            _flow?.Client?.StartMatch(0);
        }

        private void OnClickAddBot()
        {
            int nextIndex = _flow?.Server != null ? _flow.Server.Registry.OccupiedCount : 1;
            _flow?.Server?.AddBotToLobby("Bot_" + nextIndex);
        }

        private void OnClickLeave()
        {
            _localReady = false;
            _flow?.LeaveToMenu();
        }
    }
}
