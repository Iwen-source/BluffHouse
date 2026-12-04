#nullable enable

using System;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>TableHud 边缘锚点布局构建分部文件（TopBar 下中央带唯一单横条 + 右上贴边 AI 轻提示 + 底部安全区零重叠）。</summary>
    public sealed partial class TableHud
    {
        private void BuildHudLayout()
        {
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "TableHudRoot", new Color(0.06f, 0.08f, 0.07f, 0.12f), raycastTarget: false);
            _bgImage = root.GetComponent<Image>();

            // 顶部中央栏：锚定 (0.5, 1)
            RectTransform topBar = GreyboxUiFactory.CreateCardPanel(root, "TopBar", Vector2.zero, new Vector2(580f, 68f), new Color(0.08f, 0.06f, 0.06f, 0.80f));
            PinToEdge(topBar, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f));
            _targetRankLabel = GreyboxUiFactory.CreateLabel(topBar, "TargetRank", string.Empty, 26f, TextAlignmentOptions.Center, new Vector2(0f, 13f), new Vector2(548f, 32f));
            _turnTimerLabel = GreyboxUiFactory.CreateLabel(topBar, "TurnTimer", string.Empty, 16f, TextAlignmentOptions.Center, new Vector2(0f, -15f), new Vector2(548f, 24f));
            _turnTimerLabel.gameObject.SetActive(false);

            // 中央带唯一横条：平时显示「上一手」，新战局事件到达时即时抢占（3.5s 淡出后恢复）；与错误条互斥显隐，中央带同时最多 1 条
            _bannerBarPanel = GreyboxUiFactory.CreateCardPanel(root, "BannerBar", Vector2.zero, new Vector2(580f, 34f), new Color(0.09f, 0.07f, 0.06f, 0.76f));
            PinToEdge(_bannerBarPanel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f));
            _eventBannerLabel = GreyboxUiFactory.CreateLabel(_bannerBarPanel, "EventBanner", string.Empty, 15f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(556f, 26f));

            // 独立错误 Toast：与 BannerBar 同位互斥显示（不并存为两条中央横条），2.5s 自动消失，不覆盖战局横幅文本状态
            _errorToastPanel = GreyboxUiFactory.CreateCardPanel(root, "ErrorToast", Vector2.zero, new Vector2(580f, 34f), new Color(0.52f, 0.14f, 0.14f, 0.92f));
            PinToEdge(_errorToastPanel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f));
            _errorToastLabel = GreyboxUiFactory.CreateLabel(_errorToastPanel, "ErrorToastText", string.Empty, 15f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(556f, 26f));
            _errorToastPanel.gameObject.SetActive(false);

            // 左上状态板：锚定 (0, 1)，展示本机角色名（不再显示内部“座位 0（存活）”）
            RectTransform selfPlate = GreyboxUiFactory.CreateCardPanel(root, "SelfPlate", Vector2.zero, new Vector2(224f, 36f), new Color(0.08f, 0.06f, 0.06f, 0.80f));
            PinToEdge(selfPlate, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -10f));
            _selfStatusLabel = GreyboxUiFactory.CreateLabel(selfPlate, "SelfStatus", string.Empty, 16f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(210f, 30f));

            RectTransform voicePlate = GreyboxUiFactory.CreateCardPanel(root, "VoicePlate", Vector2.zero, new Vector2(224f, 32f), new Color(0.08f, 0.06f, 0.06f, 0.74f));
            PinToEdge(voicePlate, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -52f));
            _voiceStatusLabel = GreyboxUiFactory.CreateLabel(voicePlate, "VoiceStatus", string.Empty, 14f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(210f, 26f));

            // 右上按钮、4 个席位卡片与贴边中性色 AI 托管轻量提示：锚定 (1, 1)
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

            // AI 托管席位轻量提示：紧贴右侧席位列表下方、中性灰底、不拦截射线、不遮挡桌面中线/底牌/手牌
            _aiSeatNoticePanel = GreyboxUiFactory.CreateCardPanel(root, "AiSeatNotice", Vector2.zero, new Vector2(244f, 30f), new Color(0.20f, 0.21f, 0.23f, 0.92f));
            Image? aiBg = _aiSeatNoticePanel.GetComponent<Image>();
            if (aiBg != null) aiBg.raycastTarget = false;
            PinToEdge(_aiSeatNoticePanel, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -244f));
            _aiSeatNoticeLabel = GreyboxUiFactory.CreateLabel(_aiSeatNoticePanel, "AiSeatNoticeText", string.Empty, 13f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(230f, 24f));
            _aiSeatNoticeLabel.raycastTarget = false;
            _aiSeatNoticeLabel.color = new Color(0.86f, 0.87f, 0.90f, 1f);
            _aiSeatNoticePanel.gameObject.SetActive(false);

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

        /// <summary>按到达顺序处理一条服务端消息，更新唯一中央横幅（即时抢占 + 3.5s 淡出）或互斥错误条（2.5s）。</summary>
        public void HandleNetMessageForBanner(INetMessage msg, float nowUnscaledTime)
        {
            ClientStateMirror? st = _flow?.Client?.State;
            switch (msg)
            {
                case MatchStartMsg _:
                    ClearEventBanner();
                    HideErrorToast();
                    HideAiSeatNotice();
                    break;
                case RoundResetMsg _:
                    ClearEventBanner();
                    break;
                case PlayAcceptedMsg play:
                    ShowEventBanner(GreyboxUiFactory.FormatOf("ui.table.banner_play", ResolveSeatShortName(st, play.Seat), play.Count), nowUnscaledTime);
                    break;
                case ChallengeResolvedMsg cr:
                    ShowEventBanner(
                        GreyboxUiFactory.FormatOf(cr.Lie ? "ui.table.banner_challenge_lie" : "ui.table.banner_challenge_truth",
                            ResolveSeatShortName(st, cr.Challenger), ResolveSeatShortName(st, cr.Target), ResolveSeatShortName(st, cr.LoserSeat)),
                        nowUnscaledTime);
                    break;
                case RouletteResultMsg rr:
                    ShowEventBanner(
                        GreyboxUiFactory.FormatOf(rr.Survived ? "ui.table.banner_roulette_safe" : "ui.table.banner_roulette_dead",
                            ResolveSeatShortName(st, rr.Seat)),
                        nowUnscaledTime);
                    break;
                case PlayerEliminatedMsg elim:
                    ShowEventBanner(GreyboxUiFactory.FormatOf("ui.table.banner_elim", ResolveSeatShortName(st, elim.Seat)), nowUnscaledTime);
                    break;
                case ErrorMsg err:
                    ShowErrorToast(GreyboxUiFactory.FormatOf("ui.table.banner_error", err.Message), nowUnscaledTime);
                    break;
            }
        }

        /// <summary>按指定时间戳推进战局横幅 3.5s 淡出、错误条 2.5s 与 AI 轻提示 2.0s 自动隐藏。</summary>
        public void UpdateBannerAndToastTimers(float nowUnscaledTime)
        {
            if (_bannerHideAt > 0f)
            {
                float remain = _bannerHideAt - nowUnscaledTime;
                if (remain <= 0f)
                {
                    ClearEventBanner();
                }
                else if (_eventBannerLabel != null)
                {
                    float alpha = remain < BannerFadeOutSeconds ? Mathf.Clamp01(remain / BannerFadeOutSeconds) : 1f;
                    Color c = _eventBannerLabel.color;
                    _eventBannerLabel.color = new Color(c.r, c.g, c.b, alpha);
                }
            }

            if (_errorToastPanel != null && _errorToastPanel.gameObject.activeSelf && nowUnscaledTime >= _errorToastHideAt)
            {
                HideErrorToast();
            }

            if (_aiSeatNoticePanel != null && _aiSeatNoticePanel.gameObject.activeSelf && nowUnscaledTime >= _aiSeatNoticeHideAt)
            {
                HideAiSeatNotice();
            }

            SyncCenterStripVisibility();
        }

        private void EnsureMirrorSubscribed(ClientStateMirror mirror)
        {
            if (_subscribedMirror == mirror) return;
            if (_subscribedMirror != null) _subscribedMirror.OnStateChanged -= OnMirrorStateChanged;
            _subscribedMirror = mirror;
            _subscribedMirror.OnStateChanged += OnMirrorStateChanged;
        }

        private void OnMirrorStateChanged(INetMessage msg) => HandleNetMessageForBanner(msg, Time.unscaledTime);

        private void ShowEventBanner(string text, float nowUnscaledTime)
        {
            _activeEventBannerText = text;
            _bannerHideAt = nowUnscaledTime + BannerDurationSeconds;
            if (_eventBannerLabel != null)
            {
                _eventBannerLabel.text = text;
                Color c = _eventBannerLabel.color;
                _eventBannerLabel.color = new Color(c.r, c.g, c.b, 1f);
            }

            SyncCenterStripVisibility();
        }

        private void ClearEventBanner()
        {
            _bannerHideAt = 0f;
            _activeEventBannerText = string.Empty;
            if (_eventBannerLabel != null)
            {
                _eventBannerLabel.text = string.Empty;
                Color c = _eventBannerLabel.color;
                _eventBannerLabel.color = new Color(c.r, c.g, c.b, 1f);
            }

            SyncCenterStripVisibility();
        }

        private void ShowErrorToast(string text, float nowUnscaledTime)
        {
            if (_errorToastPanel == null || _errorToastLabel == null) return;
            _errorToastLabel.text = text;
            _errorToastPanel.gameObject.SetActive(true);
            _errorToastHideAt = nowUnscaledTime + ErrorToastDurationSeconds;
            SyncCenterStripVisibility();
        }

        private void HideErrorToast()
        {
            _errorToastHideAt = 0f;
            if (_errorToastPanel != null) _errorToastPanel.gameObject.SetActive(false);
            if (_errorToastLabel != null) _errorToastLabel.text = string.Empty;
            SyncCenterStripVisibility();
        }

        private void ShowAiSeatNotice(string text, float nowUnscaledTime)
        {
            if (_aiSeatNoticePanel == null || _aiSeatNoticeLabel == null) return;
            _aiSeatNoticeLabel.text = text;
            _aiSeatNoticePanel.gameObject.SetActive(true);
            _aiSeatNoticeHideAt = nowUnscaledTime + AiNoticeDurationSeconds;
        }

        private void HideAiSeatNotice()
        {
            _aiSeatNoticeHideAt = 0f;
            if (_aiSeatNoticePanel != null) _aiSeatNoticePanel.gameObject.SetActive(false);
            if (_aiSeatNoticeLabel != null) _aiSeatNoticeLabel.text = string.Empty;
        }

        private void SyncCenterStripVisibility()
        {
            bool errorActive = _errorToastPanel != null && _errorToastPanel.gameObject.activeSelf;
            if (_bannerBarPanel != null) _bannerBarPanel.gameObject.SetActive(!errorActive);
        }

        private void HideAll2DCardButtons()
        {
            for (int i = 0; i < _cardButtons.Length; i++)
            {
                if (_cardButtons[i] != null) _cardButtons[i]!.gameObject.SetActive(false);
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
            Game.Meta.IVoiceService voice = Game.Meta.NullVoiceService.Active;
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

        /// <summary>解析席位短称：优先返回真实玩家昵称（含中文 AI 昵称），缺失时退回角色名。</summary>
        public static string ResolveSeatShortName(ClientStateMirror? state, int seat)
        {
            if (state != null && state.TryGetSeatIdentity(seat, out SeatIdentity identity) && !string.IsNullOrWhiteSpace(identity.Name))
            {
                return identity.Name;
            }

            return ResolveSeatLabel(seat);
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
            return Game.Table.TableController.Active != null
                ? Game.Table.TableController.Active.GetSeatCharacterName(seat)
                : GreyboxUiFactory.TextOf("ui.table.unknown_player");
        }
    }
}
