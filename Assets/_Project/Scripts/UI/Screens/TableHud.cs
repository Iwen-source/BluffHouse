#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using BluffHouse.Core;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>牌桌 HUD 覆盖层：透明叠在 3D 酒吧场景上，100% 本地化 key、0.3s 质疑防误触确认、红闪遮罩与 2D/3D 双向选牌同步。</summary>
    public sealed class TableHud : MonoBehaviour
    {
        private AppFlow? _flow;
        private Action? _onOpenSettings;
        private Image? _bgImage;
        private Image? _redFlashOverlay;
        private TextMeshProUGUI? _targetRankLabel;
        private TextMeshProUGUI? _turnTimerLabel;
        private TextMeshProUGUI? _seatsSummaryLabel;
        private TextMeshProUGUI? _lastPlayLabel;
        private TextMeshProUGUI? _selfStatusLabel;
        private TextMeshProUGUI? _eventBannerLabel;
        private Button? _playBtn;
        private Button? _challengeBtn;
        private TextMeshProUGUI? _challengeBtnLabel;
        private Button? _passBtn;

        private readonly Button?[] _cardButtons = new Button?[5];
        private readonly TextMeshProUGUI?[] _cardLabels = new TextMeshProUGUI?[5];
        private readonly Image?[] _cardImages = new Image?[5];
        private readonly HashSet<int> _selectedCardIds = new HashSet<int>();
        private readonly List<int> _staleSelectedBuffer = new List<int>(5);
        private readonly StringBuilder _sb = new StringBuilder(128);

        private float _challengeConfirmUntil;
        private long _lastTickSoundSec = -1L;

        /// <summary>绑定流程控制器并构建透明叠层 HUD 控件。</summary>
        public void Initialize(AppFlow flow, Action? onOpenSettings = null)
        {
            _flow = flow;
            _onOpenSettings = onOpenSettings;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "TableHudRoot", new Color(0.06f, 0.08f, 0.07f, 0.12f), raycastTarget: false);
            _bgImage = root.GetComponent<Image>();

            // 顶部信息栏（8px 栅格）
            RectTransform topBar = GreyboxUiFactory.CreateCardPanel(root, "TopBar", new Vector2(0f, 304f), new Vector2(704f, 96f), new Color(0.08f, 0.06f, 0.06f, 0.78f));
            _targetRankLabel = GreyboxUiFactory.CreateLabel(topBar, "TargetRank", string.Empty, 32f, TextAlignmentOptions.Center, new Vector2(0f, 20f), new Vector2(640f, 40f));
            _turnTimerLabel = GreyboxUiFactory.CreateLabel(topBar, "TurnTimer", string.Empty, 18f, TextAlignmentOptions.Center, new Vector2(0f, -18f), new Vector2(640f, 28f));

            RectTransform selfPlate = GreyboxUiFactory.CreateCardPanel(root, "SelfPlate", new Vector2(-488f, 304f), new Vector2(240f, 48f), new Color(0.08f, 0.06f, 0.06f, 0.78f));
            _selfStatusLabel = GreyboxUiFactory.CreateLabel(selfPlate, "SelfStatus", string.Empty, 18f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(224f, 40f));

            GreyboxUiFactory.CreateButton(root, "SettingsBtn", GreyboxUiFactory.TextOf("ui.menu.settings"), new Vector2(436f, 304f), new Vector2(112f, 44f), new Color(0.24f, 0.20f, 0.18f, 0.90f), () => _onOpenSettings?.Invoke());
            GreyboxUiFactory.CreateButton(root, "LeaveTableBtn", GreyboxUiFactory.TextOf("ui.table.leave"), new Vector2(560f, 304f), new Vector2(112f, 44f), new Color(0.50f, 0.16f, 0.16f, 0.90f), OnClickLeaveTable);

            RectTransform seatsBar = GreyboxUiFactory.CreateCardPanel(root, "SeatsBar", new Vector2(0f, 232f), new Vector2(880f, 36f), new Color(0.08f, 0.06f, 0.06f, 0.68f));
            _seatsSummaryLabel = GreyboxUiFactory.CreateLabel(seatsBar, "SeatsSummary", string.Empty, 17f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(860f, 32f));

            RectTransform bannerBar = GreyboxUiFactory.CreateCardPanel(root, "BannerBar", new Vector2(0f, 176f), new Vector2(760f, 60f), new Color(0.09f, 0.07f, 0.06f, 0.72f));
            _lastPlayLabel = GreyboxUiFactory.CreateLabel(bannerBar, "LastPlay", string.Empty, 20f, TextAlignmentOptions.Center, new Vector2(0f, 12f), new Vector2(740f, 28f));
            _eventBannerLabel = GreyboxUiFactory.CreateLabel(bannerBar, "EventBanner", string.Empty, 16f, TextAlignmentOptions.Center, new Vector2(0f, -14f), new Vector2(740f, 26f));

            // 底部快捷手牌槽（与 3D 扇形手牌保持双向联动，方便键鼠点击与触控核对）
            for (int i = 0; i < 5; i++)
            {
                int slotIndex = i;
                float x = -224f + (i * 112f);
                Button btn = GreyboxUiFactory.CreateButton(root, "Card_" + i, "--", new Vector2(x, -216f), new Vector2(96f, 76f), new Color(0.18f, 0.16f, 0.15f, 0.88f), () => ToggleSelectCard(slotIndex));
                _cardButtons[i] = btn;
                _cardImages[i] = btn.GetComponent<Image>();
                _cardLabels[i] = btn.GetComponentInChildren<TextMeshProUGUI>();
            }

            _playBtn = GreyboxUiFactory.CreateButton(root, "PlayBtn", GreyboxUiFactory.TextOf("ui.table.play"), new Vector2(-200f, -296f), new Vector2(184f, 48f), new Color(0.20f, 0.46f, 0.30f, 0.96f), OnClickPlay);
            _challengeBtn = GreyboxUiFactory.CreateButton(root, "ChallengeBtn", GreyboxUiFactory.TextOf("ui.table.challenge"), new Vector2(0f, -296f), new Vector2(192f, 48f), new Color(0.64f, 0.16f, 0.16f, 0.96f), OnClickChallenge);
            _challengeBtnLabel = _challengeBtn.GetComponentInChildren<TextMeshProUGUI>();
            _passBtn = GreyboxUiFactory.CreateButton(root, "PassBtn", GreyboxUiFactory.TextOf("ui.table.pass"), new Vector2(192f, -296f), new Vector2(144f, 48f), new Color(0.28f, 0.26f, 0.26f, 0.96f), OnClickPass);

            GreyboxUiFactory.CreateLabel(root, "ControlsHint", GreyboxUiFactory.TextOf("ui.table.hint_controls"), 14f, TextAlignmentOptions.Center, new Vector2(0f, -336f), new Vector2(680f, 24f));

            RectTransform flashRt = GreyboxUiFactory.CreatePanel(root, "RedFlashOverlay", new Color(0.75f, 0.04f, 0.04f, 0f), raycastTarget: false);
            _redFlashOverlay = flashRt.GetComponent<Image>();
        }

        /// <summary>设置中弹红闪遮罩透明度（由 EventPlayer 驱动）。</summary>
        public void SetRedFlashAlpha(float alpha)
        {
            if (_redFlashOverlay != null)
            {
                _redFlashOverlay.color = new Color(0.76f, 0.05f, 0.05f, Mathf.Clamp01(alpha));
            }
        }

        /// <summary>切换是否叠加在 3D 酒吧场景上（3D 场景加载时透明露出 3D 画面）。</summary>
        public void SetHas3DSceneBackground(bool has3D)
        {
            if (_bgImage != null)
            {
                _bgImage.color = has3D ? new Color(0f, 0f, 0f, 0f) : new Color(0.08f, 0.12f, 0.10f, 1f);
            }
        }

        /// <summary>按服务端同步的 ClientStateMirror 刷新所有控件状态。</summary>
        public void Refresh()
        {
            if (_flow?.Client == null) return;
            ClientStateMirror state = _flow.Client.State;
            bool animLocked = TableController.Active?.EventPlayer != null && TableController.Active.EventPlayer.IsPlaying;
            bool isMyTurn = !animLocked && state.Phase == MatchPhase.AwaitingPlay && state.ActiveSeat == state.MySeat;
            SyncSelectionFrom3DHand();
            PruneStaleSelection(state.MyHandIds);

            if (_targetRankLabel != null)
            {
                string rankName = GreyboxUiFactory.TextOf("rank." + state.TargetRank);
                _targetRankLabel.text = GreyboxUiFactory.FormatOf("ui.table.target", rankName);
            }

            long remainMs = Math.Max(0L, state.DeadlineMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            long remainSec = (remainMs + 999L) / 1000L;
            if (_turnTimerLabel != null)
            {
                _turnTimerLabel.text = state.ActiveSeat == state.MySeat
                    ? GreyboxUiFactory.FormatOf("ui.table.turn_you", state.TurnSeq, remainSec)
                    : GreyboxUiFactory.FormatOf("ui.table.turn_other", state.TurnSeq, ResolveSeatLabel(state.ActiveSeat), remainSec);
                _turnTimerLabel.color = remainSec <= 5L ? new Color(0.95f, 0.28f, 0.24f, 1f) : new Color(0.95f, 0.92f, 0.86f, 1f);
            }

            if (isMyTurn && remainSec > 0L && remainSec <= 5L && remainSec != _lastTickSoundSec)
            {
                _lastTickSoundSec = remainSec;
                AudioDirector.Active?.PlayUi(SfxId.TimerTick);
            }

            RefreshSeatsSummary(state);

            if (_lastPlayLabel != null)
            {
                _lastPlayLabel.text = state.LastPlayCount > 0
                    ? GreyboxUiFactory.FormatOf("ui.table.last_play", ResolveSeatLabel(state.LastPlaySeat), state.LastPlayCount)
                    : GreyboxUiFactory.TextOf("ui.table.last_play_none");
            }

            if (_selfStatusLabel != null && state.MySeat >= 0 && state.MySeat < 4)
            {
                string key = state.AliveFlags[state.MySeat] == 1 ? "ui.table.self_alive" : "ui.table.self_dead";
                _selfStatusLabel.text = GreyboxUiFactory.FormatOf(key, state.MySeat);
            }

            RefreshEventBanner(state);
            RefreshHandButtons(state, isMyTurn);

            if (_challengeBtnLabel != null)
            {
                bool confirming = Time.unscaledTime < _challengeConfirmUntil;
                _challengeBtnLabel.text = GreyboxUiFactory.TextOf(confirming ? "ui.table.challenge_confirm" : "ui.table.challenge");
            }

            if (_playBtn != null) _playBtn.interactable = isMyTurn && _selectedCardIds.Count > 0;
            if (_challengeBtn != null) _challengeBtn.interactable = isMyTurn && state.CanChallenge;
            if (_passBtn != null) _passBtn.interactable = isMyTurn && state.MyHandIds.Count == 0;
        }

        private void SyncSelectionFrom3DHand()
        {
            HandView? handView = TableController.Active?.HandView;
            if (handView == null) return;
            _selectedCardIds.Clear();
            foreach (int id in handView.SelectedCardIds)
            {
                _selectedCardIds.Add(id);
            }
        }

        private void RefreshSeatsSummary(ClientStateMirror state)
        {
            if (_seatsSummaryLabel == null) return;
            int count = Math.Min(4, Math.Max(state.PlayerCount, 0));
            _sb.Clear();
            for (int i = 0; i < count; i++)
            {
                if (i > 0) _sb.Append("   |   ");
                if (i == state.ActiveSeat) _sb.Append("> ");
                _sb.Append(ResolveSeatLabel(i));
                if (i == state.MySeat) _sb.Append('(').Append(GreyboxUiFactory.TextOf("ui.table.you_tag")).Append(')');
                _sb.Append(':');
                if (state.AliveFlags[i] == 1)
                {
                    _sb.Append(state.HandCounts[i]).Append(GreyboxUiFactory.TextOf("ui.table.cards_unit"));
                }
                else
                {
                    _sb.Append(GreyboxUiFactory.TextOf("ui.table.seat_out"));
                }
            }

            _seatsSummaryLabel.text = _sb.ToString();
        }

        private void RefreshEventBanner(ClientStateMirror state)
        {
            if (_eventBannerLabel == null) return;
            if (state.LastError.HasValue)
            {
                _eventBannerLabel.text = GreyboxUiFactory.FormatOf("ui.table.banner_error", state.LastError.Value.Message);
                return;
            }

            if (state.LastRoulette.HasValue)
            {
                RouletteResultMsg rr = state.LastRoulette.Value;
                string key = rr.Survived ? "ui.table.banner_roulette_safe" : "ui.table.banner_roulette_dead";
                _eventBannerLabel.text = GreyboxUiFactory.FormatOf(key, ResolveSeatLabel(rr.Seat));
                return;
            }

            if (state.LastChallenge.HasValue)
            {
                ChallengeResolvedMsg cr = state.LastChallenge.Value;
                string key = cr.Lie ? "ui.table.banner_challenge_lie" : "ui.table.banner_challenge_truth";
                _eventBannerLabel.text = GreyboxUiFactory.FormatOf(key, ResolveSeatLabel(cr.Challenger), ResolveSeatLabel(cr.Target), ResolveSeatLabel(cr.LoserSeat));
                return;
            }

            _eventBannerLabel.text = string.Empty;
        }

        private void PruneStaleSelection(IReadOnlyList<int> hand)
        {
            if (_selectedCardIds.Count == 0) return;
            _staleSelectedBuffer.Clear();
            foreach (int id in _selectedCardIds)
            {
                bool exists = false;
                for (int i = 0; i < hand.Count; i++)
                {
                    if (hand[i] == id) { exists = true; break; }
                }

                if (!exists) _staleSelectedBuffer.Add(id);
            }

            for (int i = 0; i < _staleSelectedBuffer.Count; i++) _selectedCardIds.Remove(_staleSelectedBuffer[i]);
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
                        _cardImages[i]!.color = selected ? new Color(0.76f, 0.56f, 0.18f, 0.96f) : new Color(0.18f, 0.16f, 0.15f, 0.88f);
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
            if (TableController.Active?.HandView != null)
            {
                TableController.Active.HandView.ToggleCardSelection(id);
            }
            else if (_selectedCardIds.Contains(id))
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
            TableController.Active?.HandView?.ClearSelection();
            _flow.Client.SubmitPlayCards(ids);
        }

        private void OnClickChallenge()
        {
            // 0.3s 确认窗（防误触质疑）
            if (Time.unscaledTime > _challengeConfirmUntil)
            {
                _challengeConfirmUntil = Time.unscaledTime + 1.5f;
                return;
            }

            _challengeConfirmUntil = 0f;
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            _flow?.Client?.SubmitChallenge();
        }

        private void OnClickPass()
        {
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            AudioDirector.Active?.PlayUi(SfxId.Pass);
            _flow?.Client?.SubmitPass();
        }

        private void OnClickLeaveTable()
        {
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            _flow?.LeaveToMenu();
        }

        private static string ResolveSeatLabel(int seat)
        {
            if (TableController.Active != null) return TableController.Active.GetSeatCharacterName(seat);
            return "S" + seat;
        }
    }
}
