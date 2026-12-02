#nullable enable

using System.Globalization;
using BluffHouse.Game.Bootstrap;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>灰盒结算界面：展示胜者、再来一局与回大厅按钮。</summary>
    public sealed class ResultScreen : MonoBehaviour
    {
        private AppFlow? _flow;
        private TextMeshProUGUI? _winnerLabel;
        private Button? _playAgainBtn;

        /// <summary>绑定流程控制器并构建结算页控件。</summary>
        public void Initialize(AppFlow flow)
        {
            _flow = flow;
            RectTransform root = GreyboxUiFactory.CreatePanel(transform, "ResultBg", new Color(0.10f, 0.10f, 0.14f, 1f));

            GreyboxUiFactory.CreateLabel(root, "Title", GreyboxUiFactory.TextOf("ui.result.title"), 44f, TextAlignmentOptions.Center, new Vector2(0f, 160f), new Vector2(520f, 70f));
            _winnerLabel = GreyboxUiFactory.CreateLabel(root, "Winner", "WINNER: SEAT 0", 36f, TextAlignmentOptions.Center, new Vector2(0f, 60f), new Vector2(520f, 60f));

            _playAgainBtn = GreyboxUiFactory.CreateButton(root, "PlayAgainBtn", GreyboxUiFactory.TextOf("ui.result.again"), new Vector2(-130f, -80f), new Vector2(220f, 54f), new Color(0.22f, 0.45f, 0.32f, 1f), OnClickPlayAgain);
            GreyboxUiFactory.CreateButton(root, "BackLobbyBtn", GreyboxUiFactory.TextOf("ui.result.lobby"), new Vector2(130f, -80f), new Vector2(220f, 54f), new Color(0.28f, 0.32f, 0.42f, 1f), OnClickBackLobby);
        }

        /// <summary>刷新胜者文本与房主重开按钮显隐。</summary>
        public void Refresh()
        {
            if (_flow?.Client == null || _winnerLabel == null) return;
            var state = _flow.Client.State;
            int winner = state.WinnerSeat;
            string suffix = winner == state.MySeat ? " (YOU)" : string.Empty;
            _winnerLabel.text = string.Format(CultureInfo.InvariantCulture, "WINNER: SEAT {0}{1}", winner, suffix);
            if (_playAgainBtn != null)
            {
                _playAgainBtn.gameObject.SetActive(state.MySeat >= 0 && state.MySeat == state.HostSeat);
            }
        }

        private void OnClickPlayAgain()
        {
            _flow?.ReturnToLobby();
            _flow?.Client?.StartMatch(0);
        }

        private void OnClickBackLobby()
        {
            _flow?.ReturnToLobby();
        }
    }
}
