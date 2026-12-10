#nullable enable

using System.Collections.Generic;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    public sealed partial class TableHud
    {
        private void ToggleSelectCard(int slotIndex)
        {
            if (_flow?.Client == null) return;
            IReadOnlyList<int> hand = _flow.Client.State.MyHandIds;
            if (slotIndex < 0 || slotIndex >= hand.Count) return;
            int id = hand[slotIndex];
            if (TableController.Active?.HandView != null) TableController.Active.HandView.ToggleCardSelection(id);
            else if (_selectedCardIds.Contains(id)) _selectedCardIds.Remove(id);
            else if (_selectedCardIds.Count < 3) _selectedCardIds.Add(id);
            Refresh();
        }

        private void OnClickSeatPlate(int seatIdx)
        {
            if (_flow?.Client == null || seatIdx == _flow.Client.State.MySeat) return;
            ClientStateMirror state = _flow.Client.State;
            if (state.TryGetSeatIdentity(seatIdx, out SeatIdentity identity) && identity.IsBot)
            {
                ShowAiSeatNotice(GreyboxUiFactory.TextOf("ui.mod.ai_seat_notice"), Time.unscaledTime);
                return;
            }

            _onOpenModeration?.Invoke(seatIdx, ResolveSeatDisplayName(state, seatIdx));
        }

        private void OnClickPlay()
        {
            if (_flow?.Client == null || _selectedCardIds.Count == 0) return;
            int[] ids = new int[_selectedCardIds.Count];
            _selectedCardIds.CopyTo(ids);
            ClientStateMirror st = _flow.Client.State;
            bool hasLie = false;
            for (int i = 0; i < ids.Length; i++)
            {
                if (ClientStateMirror.CardFromId(ids[i]).Rank != st.TargetRank) { hasLie = true; break; }
            }

            AchievementService.Instance.RecordLocalPlay(hasLie);
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            _flow.Client.SubmitPlayCards(ids);
        }

        /// <summary>P2-03：质疑防误触双击（0~0.3s 忽略重复点击，0.3~1.5s 二次点击提交，使用 unscaledTime）。</summary>
        public void OnClickChallenge()
        {
            float now = Time.unscaledTime;
            if (now > _challengeConfirmUntil)
            {
                _challengeFirstClickAt = now;
                _challengeConfirmUntil = now + ChallengeConfirmWindowSeconds;
                return;
            }

            if (now - _challengeFirstClickAt < ChallengeDebounceSeconds)
            {
                return;
            }

            _challengeFirstClickAt = -10f;
            _challengeConfirmUntil = 0f;
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            _flow?.Client?.SubmitChallenge();
        }

        private void OnClickPass()
        {
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            AudioDirector.Active?.PlayUi(SfxId.Pass);
            _flow?.Client?.SubmitPass();
        }

        private void OnClickLeaveTable()
        {
            _selectedCardIds.Clear();
            TableController.Active?.HandView?.ClearSelection();
            _flow?.LeaveToMenu();
        }
    }
}
