#nullable enable

using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    /// <summary>第一局 3 步新手引导叠层：单人模式为居中引导气泡并暂停对局；多人联机模式为左下角非阻塞提示条，绝不遮挡牌桌或暂停对局。</summary>
    public sealed class TutorialOverlay : MonoBehaviour
    {
        private RectTransform? _cardRect;
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _bodyLabel;
        private TextMeshProUGUI? _nextBtnLabel;
        private TextMeshProUGUI? _skipBtnLabel;
        private RectTransform? _nextBtnRect;
        private RectTransform? _skipBtnRect;
        private bool _compactCornerMode;

        /// <summary>当前是否为多人联机非阻塞角落提示条形态。</summary>
        public bool IsCompactCornerMode => _compactCornerMode;

        /// <summary>当前是否处于单人阻塞弹窗形态（仅该形态锁定相机与暂停单人服务端）。</summary>
        public bool IsBlockingModal => gameObject.activeInHierarchy && !_compactCornerMode;

        /// <summary>构建酒保引导气泡控件。</summary>
        public void Initialize()
        {
            _cardRect = GreyboxUiFactory.CreateCardPanel(transform, "TutorialBubble", new Vector2(0f, 32f), new Vector2(640f, 184f), new Color(0.11f, 0.08f, 0.07f, 0.94f));
            _titleLabel = GreyboxUiFactory.CreateLabel(_cardRect, "Title", string.Empty, 20f, TextAlignmentOptions.MidlineLeft, new Vector2(-144f, 60f), new Vector2(320f, 32f));
            _titleLabel.color = new Color(0.95f, 0.78f, 0.36f, 1f);
            _bodyLabel = GreyboxUiFactory.CreateLabel(_cardRect, "Body", string.Empty, 17f, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 8f), new Vector2(592f, 68f));

            var nextBtn = GreyboxUiFactory.CreateButton(_cardRect, "NextBtn", string.Empty, new Vector2(-112f, -56f), new Vector2(176f, 40f), new Color(0.20f, 0.46f, 0.30f, 1f), OnClickNext);
            _nextBtnRect = nextBtn.GetComponent<RectTransform>();
            _nextBtnLabel = nextBtn.GetComponentInChildren<TextMeshProUGUI>();
            var skipBtn = GreyboxUiFactory.CreateButton(_cardRect, "SkipBtn", string.Empty, new Vector2(112f, -56f), new Vector2(176f, 40f), new Color(0.32f, 0.26f, 0.24f, 1f), OnClickSkip);
            _skipBtnRect = skipBtn.GetComponent<RectTransform>();
            _skipBtnLabel = skipBtn.GetComponentInChildren<TextMeshProUGUI>();

            TutorialService.Instance.OnChanged += Refresh;
            Localizer.OnLanguageChanged += OnLanguageChanged;
            ApplyLayoutMode();
            Refresh();
        }

        /// <summary>切换引导显示形态（false = 单人居中气泡，true = 多人左下角非阻塞提示条）。</summary>
        public void SetCompactCornerMode(bool compactCornerMode)
        {
            if (_compactCornerMode == compactCornerMode) return;
            _compactCornerMode = compactCornerMode;
            ApplyLayoutMode();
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
            Localizer.OnLanguageChanged -= OnLanguageChanged;
        }

        private void OnLanguageChanged(string _) => Refresh();

        private void ApplyLayoutMode()
        {
            if (_cardRect == null) return;
            if (_compactCornerMode)
            {
                // 多人联机非阻塞形态：锚定左上状态板下方，绝不遮挡 3D 手牌与桌面中心
                _cardRect.anchorMin = new Vector2(0f, 1f);
                _cardRect.anchorMax = new Vector2(0f, 1f);
                _cardRect.pivot = new Vector2(0f, 1f);
                _cardRect.sizeDelta = new Vector2(312f, 126f);
                _cardRect.anchoredPosition = new Vector2(14f, -96f);
                if (_titleLabel != null)
                {
                    _titleLabel.fontSize = 15f;
                    _titleLabel.rectTransform.anchoredPosition = new Vector2(0f, 44f);
                    _titleLabel.rectTransform.sizeDelta = new Vector2(288f, 24f);
                }

                if (_bodyLabel != null)
                {
                    _bodyLabel.fontSize = 13f;
                    _bodyLabel.rectTransform.anchoredPosition = new Vector2(0f, 6f);
                    _bodyLabel.rectTransform.sizeDelta = new Vector2(288f, 46f);
                }

                if (_nextBtnRect != null) { _nextBtnRect.sizeDelta = new Vector2(128f, 30f); _nextBtnRect.anchoredPosition = new Vector2(-68f, -40f); }
                if (_skipBtnRect != null) { _skipBtnRect.sizeDelta = new Vector2(128f, 30f); _skipBtnRect.anchoredPosition = new Vector2(68f, -40f); }
            }
            else
            {
                // 单人模式居中气泡形态
                _cardRect.anchorMin = new Vector2(0.5f, 0.5f);
                _cardRect.anchorMax = new Vector2(0.5f, 0.5f);
                _cardRect.pivot = new Vector2(0.5f, 0.5f);
                _cardRect.sizeDelta = new Vector2(640f, 184f);
                _cardRect.anchoredPosition = new Vector2(0f, 32f);
                if (_titleLabel != null)
                {
                    _titleLabel.fontSize = 20f;
                    _titleLabel.rectTransform.anchoredPosition = new Vector2(-144f, 60f);
                    _titleLabel.rectTransform.sizeDelta = new Vector2(320f, 32f);
                }

                if (_bodyLabel != null)
                {
                    _bodyLabel.fontSize = 17f;
                    _bodyLabel.rectTransform.anchoredPosition = new Vector2(0f, 8f);
                    _bodyLabel.rectTransform.sizeDelta = new Vector2(592f, 68f);
                }

                if (_nextBtnRect != null) { _nextBtnRect.sizeDelta = new Vector2(176f, 40f); _nextBtnRect.anchoredPosition = new Vector2(-112f, -56f); }
                if (_skipBtnRect != null) { _skipBtnRect.sizeDelta = new Vector2(176f, 40f); _skipBtnRect.anchoredPosition = new Vector2(112f, -56f); }
            }
        }

        private void OnClickNext() => TutorialService.Instance.Advance();
        private void OnClickSkip() => TutorialService.Instance.Skip();
    }
}
