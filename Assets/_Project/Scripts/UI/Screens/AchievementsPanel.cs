#nullable enable

using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    /// <summary>成就与统计弹窗：展示 8 个成就实时解锁状态，并内置 ach_test &lt;id&gt; 验收命令入口。</summary>
    public sealed class AchievementsPanel : MonoBehaviour
    {
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _cmdRunLabel;
        private TextMeshProUGUI? _closeLabel;
        private TextMeshProUGUI? _feedbackLabel;
        private TMP_InputField? _cmdInput;
        private readonly TextMeshProUGUI?[] _rowLabels = new TextMeshProUGUI?[8];

        /// <summary>构建成就列表弹窗。</summary>
        public void Initialize()
        {
            RectTransform backdrop = GreyboxUiFactory.CreatePanel(transform, "AchBackdrop", new Color(0.04f, 0.03f, 0.03f, 0.80f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(backdrop, "AchCard", Vector2.zero, new Vector2(720f, 608f), new Color(0.13f, 0.10f, 0.09f, 0.98f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 28f, TextAlignmentOptions.Center, new Vector2(0f, 260f), new Vector2(640f, 44f));

            for (int i = 0; i < AchievementId.All.Length; i++)
            {
                float y = 200f - (i * 44f);
                RectTransform row = GreyboxUiFactory.CreateCardPanel(card, "AchRow_" + i, new Vector2(0f, y), new Vector2(648f, 38f), new Color(0.18f, 0.14f, 0.13f, 1f));
                _rowLabels[i] = GreyboxUiFactory.CreateLabel(row, "Text", string.Empty, 16f, TextAlignmentOptions.MidlineLeft, new Vector2(12f, 0f), new Vector2(624f, 34f));
            }

            _cmdInput = GreyboxUiFactory.CreateInputField(card, "CmdInput", "ach_test FIRST_WIN", new Vector2(-92f, -184f), new Vector2(440f, 40f));
            var runBtn = GreyboxUiFactory.CreateButton(card, "RunCmdBtn", string.Empty, new Vector2(216f, -184f), new Vector2(144f, 40f), new Color(0.62f, 0.42f, 0.16f, 1f), OnClickRunCmd);
            _cmdRunLabel = runBtn.GetComponentInChildren<TextMeshProUGUI>();

            _feedbackLabel = GreyboxUiFactory.CreateLabel(card, "Feedback", string.Empty, 15f, TextAlignmentOptions.Center, new Vector2(0f, -224f), new Vector2(640f, 28f));

            var closeBtn = GreyboxUiFactory.CreateButton(card, "CloseBtn", string.Empty, new Vector2(0f, -264f), new Vector2(192f, 44f), new Color(0.24f, 0.44f, 0.30f, 1f), Hide);
            _closeLabel = closeBtn.GetComponentInChildren<TextMeshProUGUI>();

            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshTexts();
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshTexts();

        /// <summary>打开弹窗并刷新 8 成就最新解锁状态。</summary>
        public void Show()
        {
            RefreshTexts();
            gameObject.SetActive(true);
        }

        /// <summary>关闭弹窗。</summary>
        public void Hide() => gameObject.SetActive(false);

        /// <summary>刷新全部多语言标签与解锁状态。</summary>
        public void RefreshTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.ach.title");
            if (_cmdRunLabel != null) _cmdRunLabel.text = GreyboxUiFactory.TextOf("ui.ach.cmd_run");
            if (_closeLabel != null) _closeLabel.text = GreyboxUiFactory.TextOf("ui.ach.close");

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

        private void OnClickRunCmd()
        {
            if (_cmdInput == null) return;
            bool ok = AchievementService.Instance.ExecuteConsoleCommand(_cmdInput.text);
            if (_feedbackLabel != null)
            {
                _feedbackLabel.text = ok ? _cmdInput.text + " -> OK" : GreyboxUiFactory.TextOf("ui.ach.cmd_placeholder");
            }

            RefreshTexts();
        }
    }
}
