#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Table;
using UnityEngine;

namespace BluffHouse.Game.Presentation
{
    /// <summary>事件驱动的表现演出队列：严格按 GDD 时序编排发牌/出牌/翻牌/轮盘/结算，演出期间锁定输入并防卡死。</summary>
    public sealed class EventPlayer : MonoBehaviour
    {
        private readonly Queue<Func<IEnumerator>> _queue = new Queue<Func<IEnumerator>>();
        private CameraRig? _cameraRig;
        private HandView? _handView;
        private RevolverView? _revolverView;
        private AudioDirector? _audio;
        private SeatView[] _seats = Array.Empty<SeatView>();
        private float _timeScaleFactor = 1f;
        private bool _isPlaying;

        /// <summary>当前是否正在播放演出动画（用于锁输入）。</summary>
        public bool IsPlaying => _isPlaying;

        /// <summary>中弹红闪遮罩强度回调（0..1，供 UI 叠层消费）。</summary>
        public event Action<float>? OnRedFlashChanged;

        /// <summary>质疑横幅缩放脉冲事件。</summary>
        public event Action? OnChallengePulse;

        /// <summary>演出期间输入锁定状态变更事件。</summary>
        public event Action<bool>? OnInputLockChanged;

        /// <summary>显式绑定全部表现层子视图引用。</summary>
        public void Configure(CameraRig? cameraRig, HandView? handView, RevolverView? revolverView, AudioDirector? audio, SeatView[] seats)
        {
            _cameraRig = cameraRig;
            _handView = handView;
            _revolverView = revolverView;
            _audio = audio;
            _seats = seats ?? Array.Empty<SeatView>();
        }

        /// <summary>设置演出节奏倍率（1.0 为正式时序，自动化测试可加速）。</summary>
        public void SetDurationScale(float scale) => _timeScaleFactor = Mathf.Clamp(scale, 0.02f, 2f);

        /// <summary>入队发牌演出（0.45s/张，间隔 0.08s）。</summary>
        public void EnqueueDeal(IReadOnlyList<int> handIds)
        {
            int[] snapshot = CopyIds(handIds);
            Enqueue(() => _handView != null ? _handView.CoDealHand(snapshot, 0.45f * _timeScaleFactor, 0.08f * _timeScaleFactor) : CoEmpty());
        }

        /// <summary>入队出牌演出（0.35s 飞向桌面中心并播落桌音）。</summary>
        public void EnqueuePlayCards(int seat, int count)
        {
            Enqueue(() =>
            {
                Vector3 src = ResolveSeatOrigin(seat);
                return _handView != null ? _handView.CoPlayCardsToTable(src, count, 0.35f * _timeScaleFactor) : CoEmpty();
            });
        }

        /// <summary>入队质疑 + 逐张翻牌演出（质疑 0.25s 桌震，翻牌 0.35s/张）。</summary>
        public void EnqueueChallengeReveal(IReadOnlyList<int> revealedCardIds)
        {
            int[] snapshot = CopyIds(revealedCardIds);
            Enqueue(() => CoChallengeAndReveal(snapshot));
        }

        /// <summary>入队完整左轮轮盘演出（转膛 1.8s → 扣扳机 0.5s 静音心跳 → 空枪 0.6s / 中弹 1.2s）。</summary>
        public void EnqueueRoulette(int loserSeat, bool survived, bool isLocalPlayer)
        {
            Enqueue(() => CoRouletteSequence(loserSeat, survived, isLocalPlayer));
        }

        /// <summary>入队轮次重置清空桌面牌堆与提示音。</summary>
        public void EnqueueRoundReset()
        {
            Enqueue(() => CoRoundReset());
        }

        /// <summary>入队终局结算演出（最长 5s，胜者站起，其余低头）。</summary>
        public void EnqueueSettlement(int winnerSeat, bool localWon)
        {
            Enqueue(() => CoSettlement(winnerSeat, localWon));
        }

        /// <summary>立即中断清空所有演出队列并恢复音频与时间缩放。</summary>
        public void ResetAll()
        {
            StopAllCoroutines();
            _queue.Clear();
            RestoreDefaults();
        }

        private void OnDisable() => RestoreDefaults();
        private void OnDestroy() => RestoreDefaults();

        private void Enqueue(Func<IEnumerator> factory)
        {
            _queue.Enqueue(factory);
            if (!_isPlaying)
            {
                StartCoroutine(CoDrainQueue());
            }
        }

        private IEnumerator CoDrainQueue()
        {
            _isPlaying = true;
            SetLocked(true);

            while (_queue.Count > 0)
            {
                Func<IEnumerator> step = _queue.Dequeue();
                IEnumerator routine = step();
                yield return StartCoroutine(routine);
            }

            RestoreDefaults();
        }

        private IEnumerator CoChallengeAndReveal(int[] revealedIds)
        {
            OnChallengePulse?.Invoke();
            _audio?.Play(SfxId.Challenge, Vector3.zero);
            if (_cameraRig != null)
            {
                _cameraRig.PlayTableShake(0.25f * _timeScaleFactor, 0.028f);
            }

            yield return new WaitForSecondsRealtime(0.25f * _timeScaleFactor);
            if (_handView != null && revealedIds.Length > 0)
            {
                yield return StartCoroutine(_handView.CoRevealCards(revealedIds, 0.35f * _timeScaleFactor));
            }
        }

        private IEnumerator CoRouletteSequence(int loserSeat, bool survived, bool isLocalPlayer)
        {
            Vector3 targetPos = ResolveSeatOrigin(loserSeat);

            // 1. 转膛 1.8s：环境音压低 12dB，镜头拉近，弹巢加速→减速
            _audio?.SetRouletteDucking(true, 0.2f * _timeScaleFactor);
            _audio?.Play(SfxId.RouletteSpin, Vector3.zero);
            _cameraRig?.PlayRouletteZoom(true, 0.4f * _timeScaleFactor);
            if (_revolverView != null)
            {
                yield return StartCoroutine(_revolverView.CoAimAndSpin(targetPos, 1.8f * _timeScaleFactor));
            }
            else
            {
                yield return new WaitForSecondsRealtime(1.8f * _timeScaleFactor);
            }

            // 2. 扣扳机 0.5s：完全静音，只留心跳
            _audio?.SetTriggerSilence(true);
            _audio?.Play(SfxId.RouletteHeartbeat, Vector3.zero);
            yield return new WaitForSecondsRealtime(0.5f * _timeScaleFactor);
            _audio?.SetTriggerSilence(false);

            // 3. 空枪 0.6s 或 中弹 1.2s（红闪 + 耳鸣 + 慢动作 + 镜头后仰）
            if (survived)
            {
                _audio?.Play(SfxId.RouletteDryFire, targetPos);
                if (_revolverView != null) StartCoroutine(_revolverView.CoFireFeedback(false, 0.5f * _timeScaleFactor));
                yield return new WaitForSecondsRealtime(0.6f * _timeScaleFactor);
            }
            else
            {
                _audio?.Play(SfxId.RouletteGunshot, targetPos);
                if (_revolverView != null) StartCoroutine(_revolverView.CoFireFeedback(true, 0.6f * _timeScaleFactor));
                MarkSeatEliminated(loserSeat);

                Time.timeScale = 0.35f;
                if (isLocalPlayer)
                {
                    _cameraRig?.PlayShotRecoil(1.2f * _timeScaleFactor);
                    yield return StartCoroutine(CoRedFlash(1.2f * _timeScaleFactor));
                }
                else
                {
                    _cameraRig?.PlayTableShake(0.35f * _timeScaleFactor, 0.035f);
                    yield return StartCoroutine(CoRedFlash(0.55f * _timeScaleFactor, 0.45f));
                    yield return new WaitForSecondsRealtime(0.65f * _timeScaleFactor);
                }

                Time.timeScale = 1f;
                _audio?.Play(SfxId.RouletteShell, Vector3.zero);
            }

            _cameraRig?.PlayRouletteZoom(false, 0.35f * _timeScaleFactor);
            _audio?.SetRouletteDucking(false, 0.3f * _timeScaleFactor);
        }

        private IEnumerator CoRoundReset()
        {
            _handView?.ClearTablePile();
            _audio?.PlayUi(SfxId.RoundReset);
            yield return new WaitForSecondsRealtime(0.18f * _timeScaleFactor);
        }

        private IEnumerator CoSettlement(int winnerSeat, bool localWon)
        {
            _audio?.PlayUi(localWon ? SfxId.Victory : SfxId.Defeat);
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null)
                {
                    _seats[i].PlaySettlementPose(_seats[i].SeatIndex == winnerSeat);
                }
            }

            yield return new WaitForSecondsRealtime(Mathf.Min(1.2f, 5.0f * _timeScaleFactor));
        }

        private IEnumerator CoRedFlash(float duration, float peakAlpha = 0.82f)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float alpha = t < 0.15f ? Mathf.Lerp(0f, peakAlpha, t / 0.15f) : Mathf.Lerp(peakAlpha, 0f, (t - 0.15f) / 0.85f);
                OnRedFlashChanged?.Invoke(alpha);
                yield return null;
            }

            OnRedFlashChanged?.Invoke(0f);
        }

        private Vector3 ResolveSeatOrigin(int seat)
        {
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null && _seats[i].SeatIndex == seat)
                {
                    return _seats[i].PlayOriginWorldPos;
                }
            }

            return new Vector3(0f, 0.9f, -0.7f);
        }

        private void MarkSeatEliminated(int seat)
        {
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null && _seats[i].SeatIndex == seat)
                {
                    _seats[i].SetAlive(false);
                }
            }
        }

        private void SetLocked(bool locked)
        {
            _handView?.SetInteractionLocked(locked);
            OnInputLockChanged?.Invoke(locked);
        }

        private void RestoreDefaults()
        {
            _isPlaying = false;
            Time.timeScale = 1f;
            OnRedFlashChanged?.Invoke(0f);
            _audio?.SetTriggerSilence(false);
            _audio?.SetRouletteDucking(false, 0.1f);
            SetLocked(false);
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
