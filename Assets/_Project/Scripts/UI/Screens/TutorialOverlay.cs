#nullable enable

using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    /// <summary>第一局 3 步新手引导气泡叠层（看牌 → 出牌 → 质疑），不做过场，支持随时跳过。</summary>
    public sealed class TutorialOverlay : MonoBehaviour
    {
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _bodyLabel;
        private TextMeshProUGUI? _nextBtnLabel;
        private TextMeshProUGUI? _skipBtnLabel;

        /// <summary>构建酒保引导气泡控件。</summary>
        public void Initialize()
        {
            RectTransform card = GreyboxUiFactory.CreateCardPanel(transform, "TutorialBubble", new Vector2(0f, 32f), new Vector2(640f, 184f), new Color(0.11f, 0.08f, 0.07f, 0.94f));
            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 20f, TextAlignmentOptions.MidlineLeft, new Vector2(-144f, 60f), new Vector2(320f, 32f));
            _titleLabel.color = new Color(0.95f, 0.78f, 0.36f, 1f);
            _bodyLabel = GreyboxUiFactory.CreateLabel(card, "Body", string.Empty, 17f, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 8f), new Vector2(592f, 68f));

            var nextBtn = GreyboxUiFactory.CreateButton(card, "NextBtn", string.Empty, new Vector2(-112f, -56f), new Vector2(176f, 40f), new Color(0.20f, 0.46f, 0.30f, 1f), OnClickNext);
            _nextBtnLabel = nextBtn.GetComponentInChildren<TextMeshProUGUI>();
            var skipBtn = GreyboxUiFactory.CreateButton(card, "SkipBtn", string.Empty, new Vector2(112f, -56f), new Vector2(176f, 40f), new Color(0.32f, 0.26f, 0.24f, 1f), OnClickSkip);
            _skipBtnLabel = skipBtn.GetComponentInChildren<TextMeshProUGUI>();

            TutorialService.Instance.OnChanged += Refresh;
            Localizer.OnLanguageChanged += _ => Refresh();
            Refresh();
        }

        /// <summary>按当前引导步骤刷新显隐与文本。</summary>
        public void Refresh()
        {
            bool active = TutorialService.Instance.IsActive;
            gameObject.SetActive(active);
            if (!active) return;

            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.tut.title");
            if (_bodyLabel != null) _bodyLabel.text = GreyboxUiFactory.TextOf(TutorialService.Instance.CurrentStepKey);
            if (_nextBtnLabel != null) _nextBtnLabel.text = GreyboxUiFactory.TextOf(TutorialService.Instance.IsLastStep ? "ui.tut.finish" : "ui.tut.next");
            if (_skipBtnLabel != null) _skipBtnLabel.text = GreyboxUiFactory.TextOf("ui.tut.skip");
        }

        private void OnDestroy()
        {
            TutorialService.Instance.OnChanged -= Refresh;
        }

        private void OnClickNext() => TutorialService.Instance.Advance();
        private void OnClickSkip() => TutorialService.Instance.Skip();
    }
}
