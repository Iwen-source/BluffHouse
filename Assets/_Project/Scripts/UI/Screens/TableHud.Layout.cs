#nullable enable

using System;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>TableHud 边缘锚点布局构建分部文件（保证 16:9 / 宽屏 / 超宽屏均不裁切且与 3D 手牌零重叠）。</summary>
    public sealed partial class TableHud
    {
        private void BuildHudLayout()
        {
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "TableHudRoot", new Color(0.06f, 0.08f, 0.07f, 0.12f), raycastTarget: false);
            _bgImage = root.GetComponent<Image>();

            // 顶部中央栏：锚定 (0.5, 1)
            RectTransform topBar = GreyboxUiFactory.CreateCardPanel(root, "TopBar", Vector2.zero, new Vector2(580f, 72f), new Color(0.08f, 0.06f, 0.06f, 0.80f));
            PinToEdge(topBar, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f));
            _targetRankLabel = GreyboxUiFactory.CreateLabel(topBar, "TargetRank", string.Empty, 28f, TextAlignmentOptions.Center, new Vector2(0f, 14f), new Vector2(548f, 34f));
            _turnTimerLabel = GreyboxUiFactory.CreateLabel(topBar, "TurnTimer", string.Empty, 16f, TextAlignmentOptions.Center, new Vector2(0f, -16f), new Vector2(548f, 24f));

            RectTransform bannerBar = GreyboxUiFactory.CreateCardPanel(root, "BannerBar", Vector2.zero, new Vector2(580f, 48f), new Color(0.09f, 0.07f, 0.06f, 0.74f));
            PinToEdge(bannerBar, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -88f));
            _lastPlayLabel = GreyboxUiFactory.CreateLabel(bannerBar, "LastPlay", string.Empty, 17f, TextAlignmentOptions.Center, new Vector2(0f, 10f), new Vector2(560f, 22f));
            _eventBannerLabel = GreyboxUiFactory.CreateLabel(bannerBar, "EventBanner", string.Empty, 14f, TextAlignmentOptions.Center, new Vector2(0f, -11f), new Vector2(560f, 20f));

            // 独立错误 Toast：位于战局横幅下方，2.5s 自动消失，绝不覆盖战局横幅
            _errorToastPanel = GreyboxUiFactory.CreateCardPanel(root, "ErrorToast", Vector2.zero, new Vector2(480f, 34f), new Color(0.58f, 0.12f, 0.12f, 0.92f));
            PinToEdge(_errorToastPanel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -142f));
            _errorToastLabel = GreyboxUiFactory.CreateLabel(_errorToastPanel, "ErrorToastText", string.Empty, 14f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(460f, 28f));
            _errorToastPanel.gameObject.SetActive(false);

            // 左上状态板：锚定 (0, 1)
            RectTransform selfPlate = GreyboxUiFactory.CreateCardPanel(root, "SelfPlate", Vector2.zero, new Vector2(224f, 38f), new Color(0.08f, 0.06f, 0.06f, 0.80f));
            PinToEdge(selfPlate, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -10f));
            _selfStatusLabel = GreyboxUiFactory.CreateLabel(selfPlate, "SelfStatus", string.Empty, 16f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(210f, 32f));

            RectTransform voicePlate = GreyboxUiFactory.CreateCardPanel(root, "VoicePlate", Vector2.zero, new Vector2(224f, 32f), new Color(0.08f, 0.06f, 0.06f, 0.74f));
            PinToEdge(voicePlate, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -54f));
            _voiceStatusLabel = GreyboxUiFactory.CreateLabel(voicePlate, "VoiceStatus", string.Empty, 14f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(210f, 26f));

            // 右上按钮与 4 个席位卡片：锚定 (1, 1)
            Button leaveBtn = GreyboxUiFactory.CreateButton(root, "LeaveTableBtn", string.Empty, Vector2.zero, new Vector2(104f, 36f), new Color(0.50f, 0.16f, 0.16f, 0.90f), OnClickLeaveTable);
            PinToEdge(leaveBtn.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -10f));
            _leaveBtnLabel = leaveBtn.GetComponentInChildren<TextMeshProUGUI>();

            Button settingsBtn = GreyboxUiFactory.CreateButton(root, "SettingsBtn", string.Empty, Vector2.zero, new Vector2(104f, 36f), new Color(0.24f, 0.20f, 0.18f, 0.90f), () => _onOpenSettings?.Invoke());
            PinToEdge(settingsBtn.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-126f, -10f));
            _settingsBtnLabel = settingsBtn.GetComponentInChildren<TextMeshProUGUI>();

            for (int i = 0; i < 4; i++)
            {
                int seatIdx = i;
                Button seatBtn = GreyboxUiFactory.CreateButton(root, "SeatPlate_" + i, string.Empty, Vector2.zero, new Vector2(244f, 40f), new Color(0.11f, 0.09f, 0.09f, 0.84f), () => OnClickSeatPlate(seatIdx));
                PinToEdge(seatBtn.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -58f - (i * 46f)));
                _seatButtons[i] = seatBtn;
                _seatImages[i] = seatBtn.GetComponent<Image>();
                _seatLabels[i] = seatBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (_seatLabels[i] != null)
                {
                    _seatLabels[i]!.fontSize = 14f;
                    _seatLabels[i]!.enableAutoSizing = true;
                    _seatLabels[i]!.fontSizeMin = 11f;
                    _seatLabels[i]!.fontSizeMax = 14f;
                }
            }

            // M2 纯灰盒测试模式 2D 手牌按钮（仅 has3D == false 时可见）
            for (int i = 0; i < 5; i++)
            {
                int slotIndex = i;
                float x = -224f + (i * 112f);
                Button btn = GreyboxUiFactory.CreateButton(root, "Card_" + i, "--", Vector2.zero, new Vector2(96f, 72f), new Color(0.18f, 0.16f, 0.15f, 0.88f), () => ToggleSelectCard(slotIndex));
                PinToEdge(btn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(x, 88f));
                _cardButtons[i] = btn;
                _cardImages[i] = btn.GetComponent<Image>();
                _cardLabels[i] = btn.GetComponentInChildren<TextMeshProUGUI>();
            }

            // 底部安全区条带（锚定底部 0.5,0 铺宽，总高 82px ≈ 11.4% < 12% 安全区）：右下独立操作栏 + 上移 8px 的底部自适应提示
            GameObject bottomGo = new GameObject("BottomBar", typeof(RectTransform));
            bottomGo.transform.SetParent(root, false);
            RectTransform bottomBar = bottomGo.GetComponent<RectTransform>();
            bottomBar.anchorMin = new Vector2(0f, 0f);
            bottomBar.anchorMax = new Vector2(1f, 0f);
            bottomBar.pivot = new Vector2(0.5f, 0f);
            bottomBar.sizeDelta = new Vector2(0f, 82f);
            bottomBar.anchoredPosition = Vector2.zero;

            RectTransform actionBar = GreyboxUiFactory.CreateCardPanel(bottomBar, "ActionBar", Vector2.zero, new Vector2(408f, 44f), new Color(0.08f, 0.06f, 0.06f, 0.72f));
            PinToEdge(actionBar, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 34f));

            _playBtn = GreyboxUiFactory.CreateButton(actionBar, "PlayBtn", string.Empty, new Vector2(-132f, 0f), new Vector2(132f, 36f), new Color(0.20f, 0.46f, 0.30f, 0.96f), OnClickPlay);
            _playBtnLabel = _playBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (_playBtnLabel != null) _playBtnLabel.fontSize = 17f;

            _challengeBtn = GreyboxUiFactory.CreateButton(actionBar, "ChallengeBtn", string.Empty, new Vector2(6f, 0f), new Vector2(132f, 36f), new Color(0.64f, 0.16f, 0.16f, 0.96f), OnClickChallenge);
            _challengeBtnLabel = _challengeBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (_challengeBtnLabel != null) _challengeBtnLabel.fontSize = 17f;

            _passBtn = GreyboxUiFactory.CreateButton(actionBar, "PassBtn", string.Empty, new Vector2(138f, 0f), new Vector2(116f, 36f), new Color(0.28f, 0.26f, 0.26f, 0.96f), OnClickPass);
            _passBtnLabel = _passBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (_passBtnLabel != null) _passBtnLabel.fontSize = 17f;

            _controlsHintLabel = GreyboxUiFactory.CreateLabel(bottomBar, "ControlsHint", string.Empty, 13f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(720f, 22f));
            _controlsHintLabel.enableAutoSizing = true;
            _controlsHintLabel.fontSizeMin = 10f;
            _controlsHintLabel.fontSizeMax = 13f;
            PinToEdge(_controlsHintLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f));

            _redFlashOverlay = GreyboxUiFactory.CreatePanel(root, "RedFlashOverlay", new Color(0.75f, 0.04f, 0.04f, 0f), raycastTarget: false).GetComponent<Image>();
        }

        private static void PinToEdge(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 anchoredPos)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
        }

        /// <summary>按到达顺序处理一条服务端消息，更新战局横幅（即时抢占 + 3.5s 淡出）或独立错误 Toast（2.5s）。</summary>
        public void HandleNetMessageForBanner(INetMessage msg, float nowUnscaledTime)
        {
            switch (msg)
            {
                case MatchStartMsg _:
                    ClearEventBanner();
                    _errorToastHideAt = 0f;
                    if (_errorToastPanel != null) _errorToastPanel.gameObject.SetActive(false);
                    break;
                case RoundResetMsg _:
                    ClearEventBanner();
                    break;
                case PlayAcceptedMsg play:
                    ShowEventBanner(GreyboxUiFactory.FormatOf("ui.table.banner_play", ResolveSeatLabel(play.Seat), play.Count), nowUnscaledTime);
                    break;
                case ChallengeResolvedMsg cr:
                    ShowEventBanner(
                        GreyboxUiFactory.FormatOf(cr.Lie ? "ui.table.banner_challenge_lie" : "ui.table.banner_challenge_truth",
                            ResolveSeatLabel(cr.Challenger), ResolveSeatLabel(cr.Target), ResolveSeatLabel(cr.LoserSeat)),
                        nowUnscaledTime);
                    break;
                case RouletteResultMsg rr:
                    ShowEventBanner(
                        GreyboxUiFactory.FormatOf(rr.Survived ? "ui.table.banner_roulette_safe" : "ui.table.banner_roulette_dead",
                            ResolveSeatLabel(rr.Seat)),
                        nowUnscaledTime);
                    break;
                case PlayerEliminatedMsg elim:
                    ShowEventBanner(GreyboxUiFactory.FormatOf("ui.table.banner_elim", ResolveSeatLabel(elim.Seat)), nowUnscaledTime);
                    break;
                case ErrorMsg err:
                    ShowErrorToast(GreyboxUiFactory.FormatOf("ui.table.banner_error", err.Message), nowUnscaledTime);
                    break;
            }
        }

        /// <summary>按指定时间戳推进战局横幅 3.5s 淡出与错误 Toast 2.5s 自动隐藏（支持自动化测试确定性推进）。</summary>
        public void UpdateBannerAndToastTimers(float nowUnscaledTime)
        {
            if (_eventBannerLabel != null && _bannerHideAt > 0f)
            {
                float remain = _bannerHideAt - nowUnscaledTime;
                if (remain <= 0f)
                {
                    ClearEventBanner();
                }
                else
                {
                    float alpha = remain < BannerFadeOutSeconds ? Mathf.Clamp01(remain / BannerFadeOutSeconds) : 1f;
                    Color c = _eventBannerLabel.color;
                    _eventBannerLabel.color = new Color(c.r, c.g, c.b, alpha);
                }
            }

            if (_errorToastPanel != null && _errorToastPanel.gameObject.activeSelf && nowUnscaledTime >= _errorToastHideAt)
            {
                _errorToastPanel.gameObject.SetActive(false);
                if (_errorToastLabel != null) _errorToastLabel.text = string.Empty;
            }
        }

        private void EnsureMirrorSubscribed(ClientStateMirror mirror)
        {
            if (_subscribedMirror == mirror) return;
            if (_subscribedMirror != null) _subscribedMirror.OnStateChanged -= OnMirrorStateChanged;
            _subscribedMirror = mirror;
            _subscribedMirror.OnStateChanged += OnMirrorStateChanged;
        }

        private void OnMirrorStateChanged(INetMessage msg)
        {
            HandleNetMessageForBanner(msg, Time.unscaledTime);
        }

        private void ShowEventBanner(string text, float nowUnscaledTime)
        {
            if (_eventBannerLabel == null) return;
            _eventBannerLabel.text = text;
            Color c = _eventBannerLabel.color;
            _eventBannerLabel.color = new Color(c.r, c.g, c.b, 1f);
            _bannerHideAt = nowUnscaledTime + BannerDurationSeconds;
        }

        private void ClearEventBanner()
        {
            _bannerHideAt = 0f;
            if (_eventBannerLabel != null)
            {
                _eventBannerLabel.text = string.Empty;
                Color c = _eventBannerLabel.color;
                _eventBannerLabel.color = new Color(c.r, c.g, c.b, 1f);
            }
        }

        private void ShowErrorToast(string text, float nowUnscaledTime)
        {
            if (_errorToastPanel == null || _errorToastLabel == null) return;
            _errorToastLabel.text = text;
            _errorToastPanel.gameObject.SetActive(true);
            _errorToastHideAt = nowUnscaledTime + ErrorToastDurationSeconds;
        }
    }
}
