#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>牌桌 HUD 覆盖层：中英即时切换、4 席位头像（说话绿框 + 点击弹出静音/屏蔽/举报）、语音指示、0.3s 防误触质疑与红闪遮罩。</summary>
    public sealed class TableHud : MonoBehaviour
    {
        private AppFlow? _flow;
        private Action? _onOpenSettings;
        private Action<int, string>? _onOpenModeration;
        private Image? _bgImage;
        private Image? _redFlashOverlay;
        private TextMeshProUGUI? _targetRankLabel;
        private TextMeshProUGUI? _turnTimerLabel;
        private TextMeshProUGUI? _lastPlayLabel;
        private TextMeshProUGUI? _selfStatusLabel;
        private TextMeshProUGUI? _eventBannerLabel;
        private TextMeshProUGUI? _voiceStatusLabel;
        private TextMeshProUGUI? _controlsHintLabel;
        private TextMeshProUGUI? _settingsBtnLabel;
        private TextMeshProUGUI? _leaveBtnLabel;
        private TextMeshProUGUI? _playBtnLabel;
        private TextMeshProUGUI? _challengeBtnLabel;
        private TextMeshProUGUI? _passBtnLabel;
        private Button? _playBtn;
        private Button? _challengeBtn;
        private Button? _passBtn;

        private readonly Button?[] _seatButtons = new Button?[4];
        private readonly Image?[] _seatImages = new Image?[4];
        private readonly TextMeshProUGUI?[] _seatLabels = new TextMeshProUGUI?[4];
        private readonly Button?[] _cardButtons = new Button?[5];
        private readonly TextMeshProUGUI?[] _cardLabels = new TextMeshProUGUI?[5];
        private readonly Image?[] _cardImages = new Image?[5];
        private readonly HashSet<int> _selectedCardIds = new HashSet<int>();
        private readonly List<int> _staleSelectedBuffer = new List<int>(5);

        private float _challengeConfirmUntil;
        private long _lastTickSoundSec = -1L;

        /// <summary>绑定流程控制器与弹窗回调并构建透明叠层 HUD。</summary>
        public void Initialize(AppFlow flow, Action? onOpenSettings = null, Action<int, string>? onOpenModeration = null)
        {
            _flow = flow;
            _onOpenSettings = onOpenSettings;
            _onOpenModeration = onOpenModeration;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "TableHudRoot", new Color(0.06f, 0.08f, 0.07f, 0.12f), raycastTarget: false);
            _bgImage = root.GetComponent<Image>();

            RectTransform topBar = GreyboxUiFactory.CreateCardPanel(root, "TopBar", new Vector2(0f, 304f), new Vector2(672f, 96f), new Color(0.08f, 0.06f, 0.06f, 0.80f));
            _targetRankLabel = GreyboxUiFactory.CreateLabel(topBar, "TargetRank", string.Empty, 30f, TextAlignmentOptions.Center, new Vector2(0f, 20f), new Vector2(620f, 40f));
            _turnTimerLabel = GreyboxUiFactory.CreateLabel(topBar, "TurnTimer", string.Empty, 17f, TextAlignmentOptions.Center, new Vector2(0f, -18f), new Vector2(620f, 28f));

            RectTransform selfPlate = GreyboxUiFactory.CreateCardPanel(root, "SelfPlate", new Vector2(-496f, 312f), new Vector2(240f, 44f), new Color(0.08f, 0.06f, 0.06f, 0.80f));
            _selfStatusLabel = GreyboxUiFactory.CreateLabel(selfPlate, "SelfStatus", string.Empty, 17f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(224f, 36f));

            RectTransform voicePlate = GreyboxUiFactory.CreateCardPanel(root, "VoicePlate", new Vector2(-496f, 260f), new Vector2(240f, 36f), new Color(0.08f, 0.06f, 0.06f, 0.74f));
            _voiceStatusLabel = GreyboxUiFactory.CreateLabel(voicePlate, "VoiceStatus", string.Empty, 14f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(224f, 28f));

            _settingsBtnLabel = GreyboxUiFactory.CreateButton(root, "SettingsBtn", string.Empty, new Vector2(436f, 312f), new Vector2(112f, 40f), new Color(0.24f, 0.20f, 0.18f, 0.90f), () => _onOpenSettings?.Invoke()).GetComponentInChildren<TextMeshProUGUI>();
            _leaveBtnLabel = GreyboxUiFactory.CreateButton(root, "LeaveTableBtn", string.Empty, new Vector2(560f, 312f), new Vector2(112f, 40f), new Color(0.50f, 0.16f, 0.16f, 0.90f), OnClickLeaveTable).GetComponentInChildren<TextMeshProUGUI>();

            // 右侧 4 个玩家席位卡片（点击弹出静音/屏蔽/举报，说话时亮绿框）
            for (int i = 0; i < 4; i++)
            {
                int seatIdx = i;
                float y = 216f - (i * 56f);
                Button seatBtn = GreyboxUiFactory.CreateButton(root, "SeatPlate_" + i, string.Empty, new Vector2(512f, y), new Vector2(208f, 46f), new Color(0.11f, 0.09f, 0.09f, 0.84f), () => OnClickSeatPlate(seatIdx));
                _seatButtons[i] = seatBtn;
                _seatImages[i] = seatBtn.GetComponent<Image>();
                _seatLabels[i] = seatBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (_seatLabels[i] != null) _seatLabels[i]!.fontSize = 15f;
            }

            RectTransform bannerBar = GreyboxUiFactory.CreateCardPanel(root, "BannerBar", new Vector2(0f, 208f), new Vector2(672f, 58f), new Color(0.09f, 0.07f, 0.06f, 0.74f));
            _lastPlayLabel = GreyboxUiFactory.CreateLabel(bannerBar, "LastPlay", string.Empty, 19f, TextAlignmentOptions.Center, new Vector2(0f, 12f), new Vector2(656f, 26f));
            _eventBannerLabel = GreyboxUiFactory.CreateLabel(bannerBar, "EventBanner", string.Empty, 15f, TextAlignmentOptions.Center, new Vector2(0f, -14f), new Vector2(656f, 24f));

            for (int i = 0; i < 5; i++)
            {
                int slotIndex = i;
                float x = -224f + (i * 112f);
                Button btn = GreyboxUiFactory.CreateButton(root, "Card_" + i, "--", new Vector2(x, -216f), new Vector2(96f, 76f), new Color(0.18f, 0.16f, 0.15f, 0.88f), () => ToggleSelectCard(slotIndex));
                _cardButtons[i] = btn;
                _cardImages[i] = btn.GetComponent<Image>();
                _cardLabels[i] = btn.GetComponentInChildren<TextMeshProUGUI>();
            }

            _playBtn = GreyboxUiFactory.CreateButton(root, "PlayBtn", string.Empty, new Vector2(-200f, -296f), new Vector2(184f, 48f), new Color(0.20f, 0.46f, 0.30f, 0.96f), OnClickPlay);
            _playBtnLabel = _playBtn.GetComponentInChildren<TextMeshProUGUI>();
            _challengeBtn = GreyboxUiFactory.CreateButton(root, "ChallengeBtn", string.Empty, new Vector2(0f, -296f), new Vector2(192f, 48f), new Color(0.64f, 0.16f, 0.16f, 0.96f), OnClickChallenge);
            _challengeBtnLabel = _challengeBtn.GetComponentInChildren<TextMeshProUGUI>();
            _passBtn = GreyboxUiFactory.CreateButton(root, "PassBtn", string.Empty, new Vector2(192f, -296f), new Vector2(144f, 48f), new Color(0.28f, 0.26f, 0.26f, 0.96f), OnClickPass);
            _passBtnLabel = _passBtn.GetComponentInChildren<TextMeshProUGUI>();

            _controlsHintLabel = GreyboxUiFactory.CreateLabel(root, "ControlsHint", string.Empty, 14f, TextAlignmentOptions.Center, new Vector2(0f, -336f), new Vector2(720f, 24f));
            _redFlashOverlay = GreyboxUiFactory.CreatePanel(root, "RedFlashOverlay", new Color(0.75f, 0.04f, 0.04f, 0f), raycastTarget: false).GetComponent<Image>();

            Localizer.OnLanguageChanged += _ => RefreshStaticTexts();
            RefreshStaticTexts();
        }

        /// <summary>设置中弹红闪遮罩透明度。</summary>
        public void SetRedFlashAlpha(float alpha)
        {
            if (_redFlashOverlay != null) _redFlashOverlay.color = new Color(0.76f, 0.05f, 0.05f, Mathf.Clamp01(alpha));
        }

        /// <summary>切换是否叠加在 3D 酒吧场景上。</summary>
        public void SetHas3DSceneBackground(bool has3D)
        {
            if (_bgImage != null) _bgImage.color = has3D ? new Color(0f, 0f, 0f, 0f) : new Color(0.08f, 0.12f, 0.10f, 1f);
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
                _targetRankLabel.text = GreyboxUiFactory.FormatOf("ui.table.target", GreyboxUiFactory.TextOf("rank." + state.TargetRank));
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

            RefreshVoiceIndicator();
            RefreshSeatPlates(state);

            if (_lastPlayLabel != null)
            {
                _lastPlayLabel.text = state.LastPlayCount > 0
                    ? GreyboxUiFactory.FormatOf("ui.table.last_play", ResolveSeatLabel(state.LastPlaySeat), state.LastPlayCount)
                    : GreyboxUiFactory.TextOf("ui.table.last_play_none");
            }

            if (_selfStatusLabel != null && state.MySeat >= 0 && state.MySeat < 4)
            {
                _selfStatusLabel.text = GreyboxUiFactory.FormatOf(state.AliveFlags[state.MySeat] == 1 ? "ui.table.self_alive" : "ui.table.self_dead", state.MySeat);
            }

            RefreshEventBanner(state);
            RefreshHandButtons(state, isMyTurn);

            if (_challengeBtnLabel != null)
            {
                _challengeBtnLabel.text = GreyboxUiFactory.TextOf(Time.unscaledTime < _challengeConfirmUntil ? "ui.table.challenge_confirm" : "ui.table.challenge");
            }

            if (_playBtn != null) _playBtn.interactable = isMyTurn && _selectedCardIds.Count > 0;
            if (_challengeBtn != null) _challengeBtn.interactable = isMyTurn && state.CanChallenge;
            if (_passBtn != null) _passBtn.interactable = isMyTurn && state.MyHandIds.Count == 0;
        }

        private void RefreshStaticTexts()
        {
            if (_settingsBtnLabel != null) _settingsBtnLabel.text = GreyboxUiFactory.TextOf("ui.menu.settings");
            if (_leaveBtnLabel != null) _leaveBtnLabel.text = GreyboxUiFactory.TextOf("ui.table.leave");
            if (_playBtnLabel != null) _playBtnLabel.text = GreyboxUiFactory.TextOf("ui.table.play");
            if (_challengeBtnLabel != null) _challengeBtnLabel.text = GreyboxUiFactory.TextOf("ui.table.challenge");
            if (_passBtnLabel != null) _passBtnLabel.text = GreyboxUiFactory.TextOf("ui.table.pass");
            if (_controlsHintLabel != null) _controlsHintLabel.text = GreyboxUiFactory.TextOf("ui.table.hint_controls");
        }

        private void RefreshVoiceIndicator()
        {
            if (_voiceStatusLabel == null) return;
            IVoiceService voice = NullVoiceService.Active;
            if (voice.IsLocalSpeaking)
            {
                _voiceStatusLabel.text = GreyboxUiFactory.TextOf("ui.table.voice_talking");
                _voiceStatusLabel.color = new Color(0.36f, 0.90f, 0.44f, 1f);
            }
            else
            {
                _voiceStatusLabel.text = GreyboxUiFactory.TextOf(voice.IsFreeMic ? "ui.table.voice_free" : "ui.table.voice_ptt");
                _voiceStatusLabel.color = new Color(0.84f, 0.80f, 0.74f, 1f);
            }
        }

        private void RefreshSeatPlates(ClientStateMirror state)
        {
            int count = Math.Min(4, Math.Max(state.PlayerCount, 0));
            for (int i = 0; i < 4; i++)
            {
                if (_seatButtons[i] == null) continue;
                bool visible = i < count;
                _seatButtons[i]!.gameObject.SetActive(visible);
                if (!visible) continue;

                ulong pseudoId = (ulong)(900000 + i);
                bool blocked = ModerationService.Instance.IsBlocked(pseudoId);
                string label = blocked ? GreyboxUiFactory.TextOf("ui.mod.blocked_tag") : ResolveSeatLabel(i);
                string youTag = i == state.MySeat ? "(" + GreyboxUiFactory.TextOf("ui.table.you_tag") + ")" : string.Empty;
                string status = state.AliveFlags[i] == 1 ? state.HandCounts[i] + GreyboxUiFactory.TextOf("ui.table.cards_unit") : GreyboxUiFactory.TextOf("ui.table.seat_out");
                string turnPrefix = i == state.ActiveSeat ? "> " : string.Empty;
                if (_seatLabels[i] != null) _seatLabels[i]!.text = turnPrefix + label + youTag + " : " + status;

                bool speaking = (i == state.MySeat && NullVoiceService.Active.IsLocalSpeaking) || NullVoiceService.Active.IsSeatSpeaking(i);
                if (_seatImages[i] != null)
                {
                    _seatImages[i]!.color = speaking
                        ? new Color(0.18f, 0.56f, 0.26f, 0.96f)
                        : (i == state.ActiveSeat ? new Color(0.34f, 0.24f, 0.14f, 0.92f) : new Color(0.11f, 0.09f, 0.09f, 0.84f));
                }
            }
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
                _eventBannerLabel.text = GreyboxUiFactory.FormatOf(rr.Survived ? "ui.table.banner_roulette_safe" : "ui.table.banner_roulette_dead", ResolveSeatLabel(rr.Seat));
                return;
            }

            if (state.LastChallenge.HasValue)
            {
                ChallengeResolvedMsg cr = state.LastChallenge.Value;
                _eventBannerLabel.text = GreyboxUiFactory.FormatOf(cr.Lie ? "ui.table.banner_challenge_lie" : "ui.table.banner_challenge_truth", ResolveSeatLabel(cr.Challenger), ResolveSeatLabel(cr.Target), ResolveSeatLabel(cr.LoserSeat));
                return;
            }

            _eventBannerLabel.text = string.Empty;
        }

        private void SyncSelectionFrom3DHand()
        {
            HandView? handView = TableController.Active?.HandView;
            if (handView == null) return;
            _selectedCardIds.Clear();
            foreach (int id in handView.SelectedCardIds) _selectedCardIds.Add(id);
        }

        private void PruneStaleSelection(IReadOnlyList<int> hand)
        {
            if (_selectedCardIds.Count == 0) return;
            _staleSelectedBuffer.Clear();
            foreach (int id in _selectedCardIds)
            {
                bool exists = false;
                for (int i = 0; i < hand.Count; i++) { if (hand[i] == id) { exists = true; break; } }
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
                    if (_cardLabels[i] != null) _cardLabels[i]!.text = ClientStateMirror.CardFromId(id).ToString();
                    if (_cardImages[i] != null)
                    {
                        _cardImages[i]!.color = _selectedCardIds.Contains(id) ? new Color(0.76f, 0.56f, 0.18f, 0.96f) : new Color(0.18f, 0.16f, 0.15f, 0.88f);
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
            if (TableController.Active?.HandView != null) TableController.Active.HandView.ToggleCardSelection(id);
            else if (_selectedCardIds.Contains(id)) _selectedCardIds.Remove(id);
            else if (_selectedCardIds.Count < 3) _selectedCardIds.Add(id);
            Refresh();
        }

        private void OnClickSeatPlate(int seatIdx)
        {
            if (_flow?.Client == null || seatIdx == _flow.Client.State.MySeat) return;
            _onOpenModeration?.Invoke(seatIdx, ResolveSeatLabel(seatIdx));
        }

        private void OnClickPlay()
        {
            if (_flow?.Client == null || _selectedCardIds.Count == 0) return;
            int[] ids = new int[_selectedCardIds.Count];
            _selectedCardIds.CopyTo(ids);
            ClientStateMirror st = _flow.Client.State;
            bool hasLie = false;
            for (int i = 0; i < ids.Length; i++)
            {
                if (ClientStateMirror.CardFromId(ids[i]).Rank != st.TargetRank) { hasLie = true; break; }
            }

            AchievementService.Instance.RecordLocalPlay(hasLie);
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            _flow.Client.SubmitPlayCards(ids);
        }

        private void OnClickChallenge()
        {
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

        private static string ResolveSeatLabel(int seat) =>
            TableController.Active != null ? TableController.Active.GetSeatCharacterName(seat) : "S" + seat;
    }
}
