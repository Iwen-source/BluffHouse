#nullable enable

using BluffHouse.Game.Localization;
using TMPro;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    /// <summary>游戏内隐私政策与举报说明弹窗（Steam 上架合规入口）。</summary>
    public sealed class PrivacyPanel : MonoBehaviour
    {
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _bodyLabel;
        private TextMeshProUGUI? _closeBtnLabel;

        /// <summary>构建隐私与举报说明弹窗。</summary>
        public void Initialize()
        {
            RectTransform backdrop = GreyboxUiFactory.CreatePanel(transform, "PrivacyBackdrop", new Color(0.04f, 0.03f, 0.03f, 0.80f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(backdrop, "PrivacyCard", Vector2.zero, new Vector2(600f, 320f), new Color(0.14f, 0.11f, 0.10f, 0.98f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 26f, TextAlignmentOptions.Center, new Vector2(0f, 112f), new Vector2(520f, 40f));
            _bodyLabel = GreyboxUiFactory.CreateLabel(card, "Body", string.Empty, 18f, TextAlignmentOptions.Center, new Vector2(0f, 12f), new Vector2(528f, 128f));

            var closeBtn = GreyboxUiFactory.CreateButton(card, "CloseBtn", string.Empty, new Vector2(0f, -104f), new Vector2(192f, 44f), new Color(0.24f, 0.44f, 0.30f, 1f), Hide);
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

        /// <summary>显示弹窗。</summary>
        public void Show()
        {
            RefreshTexts();
            gameObject.SetActive(true);
        }

        /// <summary>隐藏弹窗。</summary>
        public void Hide() => gameObject.SetActive(false);

        private void RefreshTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.privacy.title");
            if (_bodyLabel != null) _bodyLabel.text = GreyboxUiFactory.TextOf("ui.privacy.body");
            if (_closeBtnLabel != null) _closeBtnLabel.text = GreyboxUiFactory.TextOf("ui.privacy.close");
        }
    }
}
