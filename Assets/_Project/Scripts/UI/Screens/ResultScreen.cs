#nullable enable

using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Table;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>酒馆结算界面：支持中英实时切换、展示胜者与房主表内幂等无缝重开。</summary>
    public sealed class ResultScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _winnerLabel;
        private Button? _playAgainBtn;
        private TextMeshProUGUI? _playAgainLabel;
        private TextMeshProUGUI? _backLobbyLabel;
        private bool _playAgainPending;
        private int _playAgainMatchId = -1;

        /// <summary>累计发出的 StartMatch 次数（供连点幂等验收断言）。</summary>
        public int PlayAgainStartRequestCount { get; private set; }

        /// <summary>绑定流程控制器并构建结算页控件。</summary>
        public void Initialize(AppFlow flow)
        {
            _flow = flow;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "ResultBg", new Color(0.06f, 0.05f, 0.05f, 0.82f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(root, "ResultCard", Vector2.zero, new Vector2(560f, 320f), new Color(0.14f, 0.10f, 0.09f, 0.96f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 40f, TextAlignmentOptions.Center, new Vector2(0f, 104f), new Vector2(480f, 56f));
            _winnerLabel = GreyboxUiFactory.CreateLabel(card, "Winner", string.Empty, 28f, TextAlignmentOptions.Center, new Vector2(0f, 24f), new Vector2(480f, 48f));

            _playAgainBtn = GreyboxUiFactory.CreateButton(card, "PlayAgainBtn", string.Empty, new Vector2(-120f, -88f), new Vector2(208f, 48f), new Color(0.20f, 0.46f, 0.30f, 1f), OnClickPlayAgain);
            _playAgainLabel = _playAgainBtn.GetComponentInChildren<TextMeshProUGUI>();
            _backLobbyLabel = GreyboxUiFactory.CreateButton(card, "BackLobbyBtn", string.Empty, new Vector2(120f, -88f), new Vector2(208f, 48f), new Color(0.26f, 0.28f, 0.36f, 1f), OnClickBackLobby).GetComponentInChildren<TextMeshProUGUI>();

            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshStaticTexts();
        }

        /// <summary>刷新胜者文本与房主重开按钮显隐及幂等状态。</summary>
        public void Refresh()
        {
            if (_flow?.Client == null || _winnerLabel == null) return;
            var state = _flow.Client.State;
            if (_playAgainPending && state.MatchId != _playAgainMatchId)
            {
                _playAgainPending = false;
                _playAgainMatchId = -1;
            }

            int winner = state.WinnerSeat;
            if (winner == state.MySeat)
            {
                _winnerLabel.text = GreyboxUiFactory.TextOf("ui.result.winner_you");
            }
            else
            {
                string name = TableHud.ResolveSeatDisplayName(state, winner);
                _winnerLabel.text = GreyboxUiFactory.FormatOf("ui.result.winner", name);
            }

            if (_playAgainBtn != null)
            {
                bool canHost = state.MySeat >= 0 && state.MySeat == state.HostSeat;
                _playAgainBtn.gameObject.SetActive(canHost);
                _playAgainBtn.interactable = canHost && !_playAgainPending;
            }
        }

        private void OnDisable()
        {
            _playAgainPending = false;
            _playAgainMatchId = -1;
        }

        private void OnDestroy()
        {
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshStaticTexts();

        private void RefreshStaticTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.result.title");
            if (_playAgainLabel != null) _playAgainLabel.text = GreyboxUiFactory.TextOf("ui.result.again");
            if (_backLobbyLabel != null) _backLobbyLabel.text = GreyboxUiFactory.TextOf("ui.result.lobby");
        }

        /// <summary>P1-08：房主留在 Table.unity 内直接 StartMatch(0) 无缝重开，幂等防连点。</summary>
        public void OnClickPlayAgain()
        {
            if (_playAgainPending || _flow?.Client == null) return;
            var state = _flow.Client.State;
            if (state.MySeat < 0 || state.MySeat != state.HostSeat) return;

            _playAgainPending = true;
            _playAgainMatchId = state.MatchId;
            if (_playAgainBtn != null) _playAgainBtn.interactable = false;
            PlayAgainStartRequestCount++;
            _flow.Client.StartMatch(0);
        }

        private void OnClickBackLobby() => _flow?.ReturnToLobby();
    }
}
