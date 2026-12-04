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
    public sealed partial class TableHud : MonoBehaviour
    {
        private const float BannerDurationSeconds = 3.5f;
        private const float BannerFadeOutSeconds = 0.4f;
        private const float ErrorToastDurationSeconds = 2.5f;

        private AppFlow? _flow;
        private ClientStateMirror? _subscribedMirror;
        private Action? _onOpenSettings;
        private Action<int, string>? _onOpenModeration;
        private Image? _bgImage;
        private Image? _redFlashOverlay;
        private RectTransform? _errorToastPanel;
        private TextMeshProUGUI? _errorToastLabel;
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
        private bool _has3DScene;
        private float _bannerHideAt;
        private float _errorToastHideAt;

        /// <summary>当前战局事件横幅文本（只读，供验收测试核对）。</summary>
        public string CurrentBannerText => _eventBannerLabel != null ? _eventBannerLabel.text : string.Empty;

        /// <summary>当前独立错误 Toast 是否处于显示状态。</summary>
        public bool IsErrorToastVisible => _errorToastPanel != null && _errorToastPanel.gameObject.activeSelf;

        /// <summary>当前独立错误 Toast 文本。</summary>
        public string CurrentErrorToastText => _errorToastLabel != null ? _errorToastLabel.text : string.Empty;

        /// <summary>绑定流程控制器与弹窗回调并构建透明叠层 HUD。</summary>
        public void Initialize(AppFlow flow, Action? onOpenSettings = null, Action<int, string>? onOpenModeration = null)
        {
            _flow = flow;
            _onOpenSettings = onOpenSettings;
            _onOpenModeration = onOpenModeration;
            BuildHudLayout();

            Localizer.OnLanguageChanged += _ => RefreshStaticTexts();
            RefreshStaticTexts();
        }

        /// <summary>设置中弹红闪遮罩透明度。</summary>
        public void SetRedFlashAlpha(float alpha)
        {
            if (_redFlashOverlay != null) _redFlashOverlay.color = new Color(0.76f, 0.05f, 0.05f, Mathf.Clamp01(alpha));
        }

        /// <summary>切换是否叠加在 3D 酒吧场景上（3D 模式下隐藏 2D 灰盒选牌按钮）。</summary>
        public void SetHas3DSceneBackground(bool has3D)
        {
            _has3DScene = has3D;
            if (_bgImage != null) _bgImage.color = has3D ? new Color(0f, 0f, 0f, 0f) : new Color(0.08f, 0.12f, 0.10f, 1f);
            if (_has3DScene) HideAll2DCardButtons();
        }

        private void HideAll2DCardButtons()
        {
            for (int i = 0; i < _cardButtons.Length; i++)
            {
                if (_cardButtons[i] != null) _cardButtons[i]!.gameObject.SetActive(false);
            }
        }

        /// <summary>按服务端同步的 ClientStateMirror 刷新所有控件状态。</summary>
        public void Refresh()
        {
            if (_flow?.Client == null) return;
            EnsureMirrorSubscribed(_flow.Client.State);
            if (!_has3DScene && Input.GetKeyDown(KeyCode.Escape) && _selectedCardIds.Count > 0)
            {
                _selectedCardIds.Clear();
            }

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

            UpdateBannerAndToastTimers(Time.unscaledTime);
            RefreshHandButtons(state, isMyTurn);

            if (_challengeBtnLabel != null)
            {
                _challengeBtnLabel.text = GreyboxUiFactory.TextOf(Time.unscaledTime < _challengeConfirmUntil ? "ui.table.challenge_confirm" : "ui.table.challenge");
            }

            if (_playBtn != null) _playBtn.interactable = isMyTurn && _selectedCardIds.Count > 0;
            if (_challengeBtn != null) _challengeBtn.interactable = isMyTurn && state.CanChallenge;
            if (_passBtn != null) _passBtn.interactable = isMyTurn && state.MyHandIds.Count == 0;
        }

        private void OnDestroy()
        {
            if (_subscribedMirror != null)
            {
                _subscribedMirror.OnStateChanged -= OnMirrorStateChanged;
                _subscribedMirror = null;
            }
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

                bool hasId = state.TryGetSeatIdentity(i, out SeatIdentity identity);
                bool isBot = hasId && identity.IsBot;
                ulong accountId = hasId ? identity.AccountId : 0UL;
                string directKey = state.BuildDirectSessionId(i);
                bool blocked = !isBot && ModerationService.Instance.IsSeatBlocked(accountId, directKey);
                string label = blocked ? GreyboxUiFactory.TextOf("ui.mod.blocked_tag") : ResolveSeatDisplayName(state, i);
                string youTag = i == state.MySeat ? "(" + GreyboxUiFactory.TextOf("ui.table.you_tag") + ")" : string.Empty;
                string status = state.AliveFlags[i] == 1 ? state.HandCounts[i] + GreyboxUiFactory.TextOf("ui.table.cards_unit") : GreyboxUiFactory.TextOf("ui.table.seat_out");
                string turnPrefix = i == state.ActiveSeat ? "> " : string.Empty;
                if (_seatLabels[i] != null)
                {
                    _seatLabels[i]!.text = turnPrefix + label + youTag + " : " + status;
                    _seatLabels[i]!.color = isBot ? new Color(0.70f, 0.70f, 0.72f, 1f) : new Color(0.95f, 0.92f, 0.86f, 1f);
                }

                bool speaking = !isBot && ((i == state.MySeat && NullVoiceService.Active.IsLocalSpeaking) || NullVoiceService.Active.IsSeatSpeaking(i));
                if (_seatImages[i] != null)
                {
                    if (isBot)
                    {
                        _seatImages[i]!.color = i == state.ActiveSeat
                            ? new Color(0.28f, 0.25f, 0.22f, 0.86f)
                            : new Color(0.18f, 0.18f, 0.19f, 0.72f);
                    }
                    else
                    {
                        _seatImages[i]!.color = speaking
                            ? new Color(0.18f, 0.56f, 0.26f, 0.96f)
                            : (i == state.ActiveSeat ? new Color(0.34f, 0.24f, 0.14f, 0.92f) : new Color(0.11f, 0.09f, 0.09f, 0.84f));
                    }
                }
            }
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
            if (_has3DScene)
            {
                HideAll2DCardButtons();
                return;
            }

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
            ClientStateMirror state = _flow.Client.State;
            if (state.TryGetSeatIdentity(seatIdx, out SeatIdentity identity) && identity.IsBot)
            {
                ShowErrorToast(GreyboxUiFactory.TextOf("ui.mod.ai_seat_notice"), Time.unscaledTime);
                return;
            }

            _onOpenModeration?.Invoke(seatIdx, ResolveSeatDisplayName(state, seatIdx));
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

        /// <summary>解析席位卡片显示名：有真实昵称时返回「玩家昵称（角色名）」，否则退回角色名。</summary>
        public static string ResolveSeatDisplayName(ClientStateMirror? state, int seat)
        {
            string charName = ResolveSeatLabel(seat);
            if (state != null && state.TryGetSeatIdentity(seat, out SeatIdentity identity) && !string.IsNullOrWhiteSpace(identity.Name))
            {
                if (string.Equals(identity.Name, charName, StringComparison.Ordinal)) return charName;
                return GreyboxUiFactory.FormatOf("ui.table.seat_name_with_char", identity.Name, charName);
            }

            return charName;
        }

        /// <summary>解析席位显示名（无效座位号兜底返回本地化“未知玩家”，禁止把 -1 渲染到屏幕）。</summary>
        public static string ResolveSeatLabel(int seat)
        {
            if (seat < 0 || seat >= 4) return GreyboxUiFactory.TextOf("ui.table.unknown_player");
            return TableController.Active != null
                ? TableController.Active.GetSeatCharacterName(seat)
                : GreyboxUiFactory.TextOf("ui.table.unknown_player");
        }
    }
}
