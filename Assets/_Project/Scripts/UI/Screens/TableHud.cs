#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using BluffHouse.Core;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Net.Client;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>灰盒牌桌界面：完全由 ClientStateMirror 驱动，不在 UI 内写游戏规则判断。</summary>
    public sealed class TableHud : MonoBehaviour
    {
        private AppFlow? _flow;
        private TextMeshProUGUI? _targetRankLabel;
        private TextMeshProUGUI? _turnTimerLabel;
        private TextMeshProUGUI? _lastPlayLabel;
        private TextMeshProUGUI? _selfStatusLabel;
        private TextMeshProUGUI? _eventBannerLabel;
        private Button? _playBtn;
        private Button? _challengeBtn;
        private Button? _passBtn;

        private readonly Button?[] _cardButtons = new Button?[5];
        private readonly TextMeshProUGUI?[] _cardLabels = new TextMeshProUGUI?[5];
        private readonly Image?[] _cardImages = new Image?[5];
        private readonly HashSet<int> _selectedCardIds = new HashSet<int>();

        /// <summary>绑定流程控制器并构建灰盒牌桌控件。</summary>
        public void Initialize(AppFlow flow)
        {
            _flow = flow;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "TableBg", new Color(0.08f, 0.14f, 0.11f, 1f));

            _selfStatusLabel = GreyboxUiFactory.CreateLabel(root, "SelfStatus", "SEAT 0 | ALIVE", 22f, TextAlignmentOptions.TopLeft, new Vector2(-420f, 290f), new Vector2(320f, 44f));
            _targetRankLabel = GreyboxUiFactory.CreateLabel(root, "TargetRank", "TARGET: K", 52f, TextAlignmentOptions.Center, new Vector2(0f, 260f), new Vector2(460f, 70f));
            _turnTimerLabel = GreyboxUiFactory.CreateLabel(root, "TurnTimer", "TURN 1 | 25s", 24f, TextAlignmentOptions.Center, new Vector2(0f, 195f), new Vector2(560f, 40f));

            _lastPlayLabel = GreyboxUiFactory.CreateLabel(root, "LastPlay", "LAST PLAY: 0", 30f, TextAlignmentOptions.Center, new Vector2(0f, 50f), new Vector2(540f, 60f));
            _eventBannerLabel = GreyboxUiFactory.CreateLabel(root, "EventBanner", string.Empty, 22f, TextAlignmentOptions.Center, new Vector2(0f, -20f), new Vector2(760f, 48f));

            for (int i = 0; i < 5; i++)
            {
                int slotIndex = i;
                float x = -280f + (i * 140f);
                Button btn = GreyboxUiFactory.CreateButton(root, "Card_" + i, "--", new Vector2(x, -170f), new Vector2(120f, 150f), new Color(0.22f, 0.24f, 0.28f, 1f), () => ToggleSelectCard(slotIndex));
                _cardButtons[i] = btn;
                _cardImages[i] = btn.GetComponent<Image>();
                _cardLabels[i] = btn.GetComponentInChildren<TextMeshProUGUI>();
            }

            _playBtn = GreyboxUiFactory.CreateButton(root, "PlayBtn", GreyboxUiFactory.TextOf("ui.table.play"), new Vector2(-210f, -290f), new Vector2(210f, 54f), new Color(0.22f, 0.48f, 0.30f, 1f), OnClickPlay);
            _challengeBtn = GreyboxUiFactory.CreateButton(root, "ChallengeBtn", GreyboxUiFactory.TextOf("ui.table.challenge"), new Vector2(30f, -290f), new Vector2(210f, 54f), new Color(0.62f, 0.18f, 0.18f, 1f), OnClickChallenge);
            _passBtn = GreyboxUiFactory.CreateButton(root, "PassBtn", GreyboxUiFactory.TextOf("ui.table.pass"), new Vector2(270f, -290f), new Vector2(160f, 54f), new Color(0.32f, 0.32f, 0.38f, 1f), OnClickPass);
        }

        /// <summary>按服务端同步的 ClientStateMirror 刷新所有控件状态。</summary>
        public void Refresh()
        {
            if (_flow?.Client == null) return;
            ClientStateMirror state = _flow.Client.State;
            bool isMyTurn = state.Phase == MatchPhase.AwaitingPlay && state.ActiveSeat == state.MySeat;

            if (_targetRankLabel != null)
            {
                _targetRankLabel.text = "TARGET: " + state.TargetRank.ToString().ToUpperInvariant();
            }

            long remainSec = Math.Max(0L, (state.DeadlineMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 1000L);
            if (_turnTimerLabel != null)
            {
                _turnTimerLabel.text = string.Format(CultureInfo.InvariantCulture, "TURN #{0} | ACTIVE: SEAT {1} | {2}s", state.TurnSeq, state.ActiveSeat, remainSec);
            }

            if (_lastPlayLabel != null)
            {
                _lastPlayLabel.text = state.LastPlayCount > 0
                    ? string.Format(CultureInfo.InvariantCulture, "LAST PLAY: SEAT {0} x {1}", state.LastPlaySeat, state.LastPlayCount)
                    : "LAST PLAY: NONE";
            }

            if (_selfStatusLabel != null && state.MySeat >= 0 && state.MySeat < 4)
            {
                string alive = state.AliveFlags[state.MySeat] == 1 ? "ALIVE" : "ELIMINATED";
                _selfStatusLabel.text = string.Format(CultureInfo.InvariantCulture, "YOU: SEAT {0} | {1}", state.MySeat, alive);
            }

            if (_eventBannerLabel != null && state.LastError.HasValue)
            {
                _eventBannerLabel.text = "ERR: " + state.LastError.Value.Message;
            }

            RefreshHandButtons(state, isMyTurn);

            if (_playBtn != null) _playBtn.interactable = isMyTurn && _selectedCardIds.Count > 0;
            if (_challengeBtn != null) _challengeBtn.interactable = isMyTurn && state.CanChallenge;
            if (_passBtn != null) _passBtn.interactable = isMyTurn && state.MyHandIds.Count == 0;
        }

        private void RefreshHandButtons(ClientStateMirror state, bool isMyTurn)
        {
            IReadOnlyList<int> hand = state.MyHandIds;
            for (int i = 0; i < _cardButtons.Length; i++)
            {
                Button? btn = _cardButtons[i];
                if (btn == null) continue;

                if (i < hand.Count)
                {
                    btn.gameObject.SetActive(true);
                    btn.interactable = isMyTurn;
                    int id = hand[i];
                    Card card = ClientStateMirror.CardFromId(id);
                    if (_cardLabels[i] != null) _cardLabels[i]!.text = card.ToString();
                    bool selected = _selectedCardIds.Contains(id);
                    if (_cardImages[i] != null)
                    {
                        _cardImages[i]!.color = selected
                            ? new Color(0.75f, 0.56f, 0.18f, 1f)
                            : new Color(0.22f, 0.24f, 0.28f, 1f);
                    }
                }
                else
                {
                    btn.gameObject.SetActive(false);
                }
            }
        }

        private void ToggleSelectCard(int slotIndex)
        {
            if (_flow?.Client == null) return;
            IReadOnlyList<int> hand = _flow.Client.State.MyHandIds;
            if (slotIndex < 0 || slotIndex >= hand.Count) return;

            int id = hand[slotIndex];
            if (_selectedCardIds.Contains(id))
            {
                _selectedCardIds.Remove(id);
            }
            else if (_selectedCardIds.Count < 3)
            {
                _selectedCardIds.Add(id);
            }

            Refresh();
        }

        private void OnClickPlay()
        {
            if (_flow?.Client == null || _selectedCardIds.Count == 0) return;
            int[] ids = new int[_selectedCardIds.Count];
            _selectedCardIds.CopyTo(ids);
            _selectedCardIds.Clear();
            _flow.Client.SubmitPlayCards(ids);
        }

        private void OnClickChallenge()
        {
            _selectedCardIds.Clear();
            _flow?.Client?.SubmitChallenge();
        }

        private void OnClickPass()
        {
            _selectedCardIds.Clear();
            _flow?.Client?.SubmitPass();
        }
    }
}
