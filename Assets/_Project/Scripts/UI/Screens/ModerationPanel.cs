#nullable enable

using System.Globalization;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>玩家互动管理弹窗（静音 / 屏蔽 / 举报 / 单人语音音量 / 复制举报 ID）。</summary>
    public sealed class ModerationPanel : MonoBehaviour
    {
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _volLabel;
        private TextMeshProUGUI? _volValLabel;
        private TextMeshProUGUI? _muteBtnLabel;
        private TextMeshProUGUI? _blockBtnLabel;
        private TextMeshProUGUI? _repAbuseLabel;
        private TextMeshProUGUI? _repCheatLabel;
        private TextMeshProUGUI? _repGriefLabel;
        private TextMeshProUGUI? _copyBtnLabel;
        private TextMeshProUGUI? _closeBtnLabel;
        private TextMeshProUGUI? _statusLabel;
        private Slider? _volSlider;
        private Button? _copyIdBtn;

        private int _targetSeat = -1;
        private ulong _targetAccountId;
        private string? _targetDirectSessionId;
        private AccountIdSource _targetSource = AccountIdSource.Direct;
        private ulong _reporterId;
        private int _matchSeed;
        private string _targetDisplayName = string.Empty;
        private string _targetNickname = string.Empty;
        private string _lastReportId = string.Empty;
        private bool _updatingSlider;

        /// <summary>构建玩家管理弹窗控件。</summary>
        public void Initialize()
        {
            RectTransform backdrop = GreyboxUiFactory.CreatePanel(transform, "ModBackdrop", new Color(0.04f, 0.03f, 0.03f, 0.78f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(backdrop, "ModCard", Vector2.zero, new Vector2(544f, 480f), new Color(0.14f, 0.11f, 0.10f, 0.98f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 24f, TextAlignmentOptions.Center, new Vector2(0f, 196f), new Vector2(480f, 40f));

            _volLabel = GreyboxUiFactory.CreateLabel(card, "VolLabel", string.Empty, 17f, TextAlignmentOptions.MidlineLeft, new Vector2(-168f, 136f), new Vector2(176f, 32f));
            _volSlider = GreyboxUiFactory.CreateSlider(card, "VolSlider", new Vector2(28f, 136f), new Vector2(200f, 28f), 1f, OnVolumeChanged);
            _volValLabel = GreyboxUiFactory.CreateLabel(card, "VolVal", "100%", 17f, TextAlignmentOptions.MidlineRight, new Vector2(196f, 136f), new Vector2(72f, 32f));

            var muteBtn = GreyboxUiFactory.CreateButton(card, "MuteBtn", string.Empty, new Vector2(-120f, 72f), new Vector2(216f, 44f), new Color(0.28f, 0.28f, 0.34f, 1f), OnClickToggleMute);
            _muteBtnLabel = muteBtn.GetComponentInChildren<TextMeshProUGUI>();
            var blockBtn = GreyboxUiFactory.CreateButton(card, "BlockBtn", string.Empty, new Vector2(120f, 72f), new Vector2(216f, 44f), new Color(0.46f, 0.24f, 0.18f, 1f), OnClickToggleBlock);
            _blockBtnLabel = blockBtn.GetComponentInChildren<TextMeshProUGUI>();

            var abuseBtn = GreyboxUiFactory.CreateButton(card, "RepAbuseBtn", string.Empty, new Vector2(0f, 8f), new Vector2(456f, 40f), new Color(0.50f, 0.16f, 0.16f, 1f), () => SubmitReport("verbal_abuse"));
            _repAbuseLabel = abuseBtn.GetComponentInChildren<TextMeshProUGUI>();
            var cheatBtn = GreyboxUiFactory.CreateButton(card, "RepCheatBtn", string.Empty, new Vector2(0f, -40f), new Vector2(456f, 40f), new Color(0.50f, 0.16f, 0.16f, 1f), () => SubmitReport("suspected_cheating"));
            _repCheatLabel = cheatBtn.GetComponentInChildren<TextMeshProUGUI>();
            var griefBtn = GreyboxUiFactory.CreateButton(card, "RepGriefBtn", string.Empty, new Vector2(0f, -88f), new Vector2(456f, 40f), new Color(0.50f, 0.16f, 0.16f, 1f), () => SubmitReport("griefing"));
            _repGriefLabel = griefBtn.GetComponentInChildren<TextMeshProUGUI>();

            _statusLabel = GreyboxUiFactory.CreateLabel(card, "Status", string.Empty, 15f, TextAlignmentOptions.Center, new Vector2(0f, -136f), new Vector2(480f, 32f));

            GameObject bottomRowGo = new GameObject("BottomButtonRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bottomRowGo.transform.SetParent(card, false);
            RectTransform bottomRowRt = bottomRowGo.GetComponent<RectTransform>();
            bottomRowRt.sizeDelta = new Vector2(460f, 48f);
            bottomRowRt.anchoredPosition = new Vector2(0f, -188f);
            HorizontalLayoutGroup hlg = bottomRowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 24f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            _copyIdBtn = GreyboxUiFactory.CreateButton(bottomRowRt, "CopyIdBtn", string.Empty, Vector2.zero, new Vector2(208f, 44f), new Color(0.22f, 0.36f, 0.54f, 1f), OnClickCopyReportId);
            _copyBtnLabel = _copyIdBtn.GetComponentInChildren<TextMeshProUGUI>();
            _copyIdBtn.gameObject.SetActive(false);

            var closeBtn = GreyboxUiFactory.CreateButton(bottomRowRt, "CloseBtn", string.Empty, Vector2.zero, new Vector2(208f, 44f), new Color(0.24f, 0.44f, 0.30f, 1f), Hide);
            _closeBtnLabel = closeBtn.GetComponentInChildren<TextMeshProUGUI>();

            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshTexts();
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshTexts();

        /// <summary>打开指定目标席位的玩家操作菜单（绑定真实 SteamID 或直连会话临时 ID，严禁伪造 900000+seat）。</summary>
        public void ShowForSeat(
            int seat,
            string displayName,
            string targetNickname,
            ulong targetAccountId,
            string? directSessionId,
            AccountIdSource source,
            ulong reporterId,
            int matchSeed)
        {
            _targetSeat = seat;
            _targetDisplayName = displayName;
            _targetNickname = string.IsNullOrWhiteSpace(targetNickname) ? displayName : targetNickname;
            _targetAccountId = source == AccountIdSource.Steam ? targetAccountId : 0UL;
            _targetDirectSessionId = source == AccountIdSource.Direct ? directSessionId : null;
            _targetSource = source == AccountIdSource.Steam && targetAccountId != 0UL
                ? AccountIdSource.Steam
                : AccountIdSource.Direct;
            _reporterId = reporterId;
            _matchSeed = matchSeed;
            _lastReportId = string.Empty;
            if (_statusLabel != null)
            {
                _statusLabel.text = _targetSource == AccountIdSource.Direct
                    ? GreyboxUiFactory.TextOf("ui.mod.direct_session_only")
                    : string.Empty;
            }

            if (_copyIdBtn != null) _copyIdBtn.gameObject.SetActive(false);

            float vol = NullVoiceService.Active.GetSeatVolume(seat);
            _updatingSlider = true;
            if (_volSlider != null) _volSlider.value = vol;
            _updatingSlider = false;
            if (_volValLabel != null) _volValLabel.text = string.Format(CultureInfo.InvariantCulture, "{0}%", Mathf.RoundToInt(vol * 100f));

            RefreshTexts();
            gameObject.SetActive(true);
        }

        /// <summary>关闭弹窗。</summary>
        public void Hide() => gameObject.SetActive(false);

        /// <summary>刷新所有本地化标签。</summary>
        public void RefreshTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.FormatOf("ui.mod.title", _targetDisplayName);
            if (_volLabel != null) _volLabel.text = GreyboxUiFactory.TextOf("ui.mod.volume");
            bool muted = ModerationService.Instance.IsSeatMuted(_targetAccountId, _targetDirectSessionId);
            bool blocked = ModerationService.Instance.IsSeatBlocked(_targetAccountId, _targetDirectSessionId);
            if (_muteBtnLabel != null) _muteBtnLabel.text = GreyboxUiFactory.TextOf(muted ? "ui.mod.unmute" : "ui.mod.mute");
            if (_blockBtnLabel != null) _blockBtnLabel.text = GreyboxUiFactory.TextOf(blocked ? "ui.mod.unblock" : "ui.mod.block");
            if (_repAbuseLabel != null) _repAbuseLabel.text = GreyboxUiFactory.TextOf("ui.mod.report_abuse");
            if (_repCheatLabel != null) _repCheatLabel.text = GreyboxUiFactory.TextOf("ui.mod.report_cheat");
            if (_repGriefLabel != null) _repGriefLabel.text = GreyboxUiFactory.TextOf("ui.mod.report_grief");
            if (_copyBtnLabel != null) _copyBtnLabel.text = GreyboxUiFactory.TextOf("ui.mod.copy_id");
            if (_closeBtnLabel != null) _closeBtnLabel.text = GreyboxUiFactory.TextOf("ui.mod.close");
        }

        private void OnVolumeChanged(float v)
        {
            if (_updatingSlider || _targetSeat < 0) return;
            NullVoiceService.Active.SetSeatVolume(_targetSeat, v);
            if (_volValLabel != null) _volValLabel.text = string.Format(CultureInfo.InvariantCulture, "{0}%", Mathf.RoundToInt(v * 100f));
        }

        private void OnClickToggleMute()
        {
            bool next = !ModerationService.Instance.IsSeatMuted(_targetAccountId, _targetDirectSessionId);
            ModerationService.Instance.SetSeatMuted(_targetAccountId, _targetDirectSessionId, _targetSource, next);
            RefreshTexts();
        }

        private void OnClickToggleBlock()
        {
            bool next = !ModerationService.Instance.IsSeatBlocked(_targetAccountId, _targetDirectSessionId);
            ModerationService.Instance.SetSeatBlocked(_targetAccountId, _targetDirectSessionId, _targetSource, next);
            RefreshTexts();
        }

        private void SubmitReport(string reason)
        {
            _lastReportId = ModerationService.Instance.SubmitSeatReport(
                _reporterId,
                _targetAccountId,
                _targetDirectSessionId,
                _targetNickname,
                _targetSource,
                reason,
                _matchSeed);
            if (_statusLabel != null) _statusLabel.text = GreyboxUiFactory.FormatOf("ui.mod.report_saved", _lastReportId);
            if (_copyIdBtn != null) _copyIdBtn.gameObject.SetActive(true);
        }

        private void OnClickCopyReportId()
        {
            if (string.IsNullOrEmpty(_lastReportId)) return;
            ModerationService.CopyReportIdToClipboard(_lastReportId);
            if (_statusLabel != null) _statusLabel.text = GreyboxUiFactory.FormatOf("ui.mod.copied", _lastReportId);
        }
    }
}
