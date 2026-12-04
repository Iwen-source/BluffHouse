#nullable enable

using System.Globalization;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>成就与统计弹窗：顶部展示真实局数/胜场/胜率统计条与 8 个成就状态；ach_test 仅在 Editor/Development 构建编译。</summary>
    public sealed class AchievementsPanel : MonoBehaviour
    {
        private RectTransform? _card;
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _statsLabel;
        private TextMeshProUGUI? _closeLabel;
        private readonly TextMeshProUGUI?[] _rowLabels = new TextMeshProUGUI?[8];

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private TextMeshProUGUI? _cmdRunLabel;
        private TextMeshProUGUI? _feedbackLabel;
        private TMP_InputField? _cmdInput;
#endif

        /// <summary>当前统计条显示文本（只读，供验收核对）。</summary>
        public string CurrentStatsText => _statsLabel != null ? _statsLabel.text : string.Empty;

        /// <summary>构建成就列表弹窗（使用 VerticalLayoutGroup + ContentSizeFitter 自适应高度，Release 隐藏调试行后零空洞）。</summary>
        public void Initialize()
        {
            RectTransform backdrop = GreyboxUiFactory.CreatePanel(transform, "AchBackdrop", new Color(0.04f, 0.03f, 0.03f, 0.80f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(backdrop, "AchCard", Vector2.zero, new Vector2(720f, 520f), new Color(0.13f, 0.10f, 0.09f, 0.98f));
            _card = card;

            VerticalLayoutGroup layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(36, 36, 22, 22);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 28f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(648f, 40f));

            RectTransform statsBar = GreyboxUiFactory.CreateCardPanel(card, "StatsBar", Vector2.zero, new Vector2(648f, 34f), new Color(0.20f, 0.16f, 0.13f, 1f));
            _statsLabel = GreyboxUiFactory.CreateLabel(statsBar, "StatsText", string.Empty, 16f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(632f, 28f));
            _statsLabel.color = new Color(0.95f, 0.86f, 0.56f, 1f);

            for (int i = 0; i < AchievementId.All.Length; i++)
            {
                RectTransform row = GreyboxUiFactory.CreateCardPanel(card, "AchRow_" + i, Vector2.zero, new Vector2(648f, 36f), new Color(0.18f, 0.14f, 0.13f, 1f));
                _rowLabels[i] = GreyboxUiFactory.CreateLabel(row, "Text", string.Empty, 15f, TextAlignmentOptions.MidlineLeft, new Vector2(12f, 0f), new Vector2(624f, 32f));
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            GameObject cmdRowObj = new GameObject("CmdRow", typeof(RectTransform));
            cmdRowObj.transform.SetParent(card, false);
            RectTransform cmdRow = (RectTransform)cmdRowObj.transform;
            cmdRow.sizeDelta = new Vector2(648f, 40f);
            _cmdInput = GreyboxUiFactory.CreateInputField(cmdRow, "CmdInput", "ach_test FIRST_WIN", new Vector2(-104f, 0f), new Vector2(440f, 40f));
            var runBtn = GreyboxUiFactory.CreateButton(cmdRow, "RunCmdBtn", string.Empty, new Vector2(204f, 0f), new Vector2(144f, 40f), new Color(0.62f, 0.42f, 0.16f, 1f), OnClickRunCmd);
            _cmdRunLabel = runBtn.GetComponentInChildren<TextMeshProUGUI>();
            _feedbackLabel = GreyboxUiFactory.CreateLabel(card, "Feedback", string.Empty, 15f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(648f, 24f));
#endif

            var closeBtn = GreyboxUiFactory.CreateButton(card, "CloseBtn", string.Empty, Vector2.zero, new Vector2(192f, 44f), new Color(0.24f, 0.44f, 0.30f, 1f), Hide);
            _closeLabel = closeBtn.GetComponentInChildren<TextMeshProUGUI>();

            LayoutRebuilder.ForceRebuildLayoutImmediate(card);
            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshTexts();
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshTexts();

        /// <summary>打开弹窗并刷新统计条与 8 成就最新解锁状态。</summary>
        public void Show()
        {
            RefreshTexts();
            gameObject.SetActive(true);
            if (_card != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_card);
        }

        /// <summary>关闭弹窗。</summary>
        public void Hide() => gameObject.SetActive(false);

        /// <summary>刷新全部多语言标签、统计条与解锁状态。</summary>
        public void RefreshTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.ach.title");
            if (_closeLabel != null) _closeLabel.text = GreyboxUiFactory.TextOf("ui.ach.close");
            if (_statsLabel != null)
            {
                int matches = AchievementService.Instance.TotalMatches;
                int wins = AchievementService.Instance.TotalWins;
                float winRate = matches > 0 ? (wins * 100f) / matches : 0f;
                _statsLabel.text = GreyboxUiFactory.FormatOf("ui.ach.stats", matches, wins, winRate.ToString("F1", CultureInfo.InvariantCulture));
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_cmdRunLabel != null) _cmdRunLabel.text = GreyboxUiFactory.TextOf("ui.ach.cmd_run");
#endif

            for (int i = 0; i < AchievementId.All.Length && i < _rowLabels.Length; i++)
            {
                if (_rowLabels[i] == null) continue;
                string id = AchievementId.All[i];
                bool unlocked = AchievementService.Instance.IsUnlocked(id);
                string tag = GreyboxUiFactory.TextOf(unlocked ? "ui.ach.unlocked" : "ui.ach.locked");
                string name = GreyboxUiFactory.TextOf("ach." + id + ".name");
                string desc = GreyboxUiFactory.TextOf("ach." + id + ".desc");
                _rowLabels[i]!.text = string.Format("[{0}] {1} — {2}", tag, name, desc);
                _rowLabels[i]!.color = unlocked ? new Color(0.95f, 0.80f, 0.36f, 1f) : new Color(0.76f, 0.74f, 0.70f, 1f);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void OnClickRunCmd()
        {
            if (_cmdInput == null) return;
            bool ok = AchievementService.Instance.ExecuteConsoleCommand(_cmdInput.text);
            if (_feedbackLabel != null)
            {
                _feedbackLabel.text = GreyboxUiFactory.TextOf(ok ? "ui.ach.cmd_ok" : "ui.ach.cmd_err");
                _feedbackLabel.color = ok ? new Color(0.45f, 0.90f, 0.50f, 1f) : new Color(0.95f, 0.36f, 0.30f, 1f);
            }

            RefreshTexts();
        }
#endif
    }
}
