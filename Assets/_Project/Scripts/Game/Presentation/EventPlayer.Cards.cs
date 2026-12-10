#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using BluffHouse.Game.Audio;
using UnityEngine;

namespace BluffHouse.Game.Presentation
{
    public sealed partial class EventPlayer
    {
        /// <summary>入队发牌过程演出（快进时直接同步最终手牌）。</summary>
        public void EnqueueDeal(IReadOnlyList<int> handIds)
        {
            int[] snapshot = CopyIds(handIds);
            EnqueueStep(new QueuedStep(
                PresentationStepKind.DealProcess,
                isOutcome: false,
                () => _handView != null ? _handView.CoDealHand(snapshot, 0.45f * _durationScale, 0.08f * _durationScale) : CoEmpty(),
                () => _handView?.SyncHandImmediate(snapshot)));
        }

        /// <summary>入队出牌过程演出（0.35s 飞向桌面中心并播落桌音）。</summary>
        public void EnqueuePlayCards(int seat, int count)
        {
            EnqueueStep(new QueuedStep(
                PresentationStepKind.PlayCardsProcess,
                isOutcome: false,
                () =>
                {
                    Vector3 src = ResolveSeatOrigin(seat);
                    return _handView != null ? _handView.CoPlayCardsToTable(src, count, 0.35f * _durationScale) : CoEmpty();
                },
                fastForwardApply: null));
        }

        /// <summary>入队质疑翻牌结果演出（结果类，积压快进时必须保留）。</summary>
        public void EnqueueChallengeReveal(IReadOnlyList<int> revealedCardIds)
        {
            int[] snapshot = CopyIds(revealedCardIds);
            EnqueueStep(new QueuedStep(
                PresentationStepKind.ChallengeRevealOutcome,
                isOutcome: true,
                () => CoChallengeAndReveal(snapshot),
                fastForwardApply: null));
        }

        /// <summary>入队轮次重置过程演出（快进时直接清空桌面牌堆）。</summary>
        public void EnqueueRoundReset()
        {
            EnqueueStep(new QueuedStep(
                PresentationStepKind.RoundResetProcess,
                isOutcome: false,
                () => CoRoundReset(),
                () => _handView?.ClearTablePile()));
        }

        private IEnumerator CoChallengeAndReveal(int[] revealedIds)
        {
            OnChallengePulse?.Invoke();
            _audio?.Play(SfxId.Challenge, Vector3.zero);
            if (_cameraRig != null) _cameraRig.PlayTableShake(0.25f * _durationScale, 0.028f);

            yield return new WaitForSecondsRealtime(0.25f * _durationScale);
            if (_handView != null && revealedIds.Length > 0)
            {
                yield return StartCoroutine(_handView.CoRevealCards(revealedIds, 0.35f * _durationScale));
            }
        }

        private IEnumerator CoRoundReset()
        {
            _handView?.ClearTablePile();
            _audio?.PlayUi(SfxId.RoundReset);
            yield return new WaitForSecondsRealtime(0.18f * _durationScale);
        }

        private static IEnumerator CoEmpty()
        {
            yield break;
        }

        private static int[] CopyIds(IReadOnlyList<int>? ids)
        {
            if (ids == null || ids.Count == 0) return Array.Empty<int>();
            int[] copy = new int[ids.Count];
            for (int i = 0; i < ids.Count; i++) copy[i] = ids[i];
            return copy;
        }
    }
}
