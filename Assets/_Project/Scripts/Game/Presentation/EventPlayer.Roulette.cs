#nullable enable

using System;
using System.Collections;
using BluffHouse.Game.Audio;
using UnityEngine;

namespace BluffHouse.Game.Presentation
{
    public sealed partial class EventPlayer
    {
        /// <summary>计算中弹局部速度曲线（0..0.12s 为 0 顿帧 → 0.12..0.72s 为 0.35 倍速 → 回到 1.0）。</summary>
        public static float EvaluateHitSlowMoSpeed(float unscaledElapsed)
        {
            if (unscaledElapsed < 0f) return 1f;
            if (unscaledElapsed < HitFreezeLengthSeconds) return 0f;
            if (unscaledElapsed < HitFreezeLengthSeconds + HitSlowMoLengthSeconds) return HitSlowMoSpeed;
            return 1f;
        }

        /// <summary>入队左轮轮盘结果演出（结果类，积压快进时必须保留）。</summary>
        public void EnqueueRoulette(int loserSeat, bool survived, bool isLocalPlayer, Action? onCompleted = null)
        {
            EnqueueStep(new QueuedStep(
                PresentationStepKind.RouletteOutcome,
                isOutcome: true,
                () => CoRouletteSequence(loserSeat, survived, isLocalPlayer, onCompleted),
                () => { if (!survived) MarkSeatEliminated(loserSeat); }));
        }

        private IEnumerator CoRouletteSequence(int loserSeat, bool survived, bool isLocalPlayer, Action? onCompleted)
        {
            Vector3 targetPos = ResolveSeatOrigin(loserSeat);

            _audio?.SetRouletteDucking(true, 0.2f * _durationScale);
            _audio?.Play(SfxId.RouletteSpin, Vector3.zero);
            _cameraRig?.PlayRouletteZoom(true, 0.4f * _durationScale);
            if (_revolverView != null)
            {
                Vector3? fallbackFwd = _cameraRig != null ? _cameraRig.LocalForward : (Vector3?)null;
                yield return StartCoroutine(_revolverView.CoAimAndSpin(targetPos, 1.2f * _durationScale, fallbackFwd));
            }
            else
            {
                yield return new WaitForSecondsRealtime(1.2f * _durationScale);
            }

            _audio?.SetTriggerSilence(true);
            _audio?.Play(SfxId.RouletteHeartbeat, Vector3.zero);
            yield return new WaitForSecondsRealtime(0.45f * _durationScale);
            _audio?.SetTriggerSilence(false);

            if (survived)
            {
                _audio?.Play(SfxId.RouletteDryFire, targetPos);
                if (_revolverView != null) StartCoroutine(_revolverView.CoFireFeedback(false, 0.5f * _durationScale));
                yield return new WaitForSecondsRealtime(0.6f * _durationScale);
            }
            else
            {
                _audio?.Play(SfxId.RouletteGunshot, targetPos);
                if (_revolverView != null) StartCoroutine(_revolverView.CoFireFeedback(true, 0.6f * _durationScale));
                MarkSeatEliminated(loserSeat);
                yield return StartCoroutine(CoHitSlowMoImpact(isLocalPlayer));
                _audio?.Play(SfxId.RouletteShell, Vector3.zero);
            }

            _cameraRig?.PlayRouletteZoom(false, 0.35f * _durationScale);
            _audio?.SetRouletteDucking(false, 0.3f * _durationScale);
            onCompleted?.Invoke();
        }

        private IEnumerator CoHitSlowMoImpact(bool isLocalPlayer)
        {
            float totalUnscaled = (HitFreezeLengthSeconds + HitSlowMoLengthSeconds + 0.48f) * _durationScale;
            float peakAlpha = isLocalPlayer ? 0.82f : 0.45f;
            if (isLocalPlayer) _cameraRig?.PlayShotRecoil(totalUnscaled);
            else _cameraRig?.PlayTableShake(0.35f * _durationScale, 0.035f);

            float unscaledElapsed = 0f;
            while (unscaledElapsed < totalUnscaled)
            {
                unscaledElapsed += Time.unscaledDeltaTime;
                float curveTime = _durationScale > 1e-4f ? (unscaledElapsed / _durationScale) : totalUnscaled;
                _currentLocalSpeed = EvaluateHitSlowMoSpeed(curveTime);
                float t = Mathf.Clamp01(unscaledElapsed / Mathf.Max(0.001f, totalUnscaled));
                float alpha = t < 0.15f ? Mathf.Lerp(0f, peakAlpha, t / 0.15f) : Mathf.Lerp(peakAlpha, 0f, (t - 0.15f) / 0.85f);
                OnRedFlashChanged?.Invoke(alpha);
                yield return null;
            }

            _currentLocalSpeed = 1f;
            OnRedFlashChanged?.Invoke(0f);
        }
    }
}
