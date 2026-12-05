#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Table;
using UnityEngine;

namespace BluffHouse.Game.Presentation
{
    /// <summary>演出队列步骤类别：过程类在积压时可快进丢动画并直接应用最终态；结果类必须保留。</summary>
    public enum PresentationStepKind
    {
        DealProcess,
        PlayCardsProcess,
        RoundResetProcess,
        ChallengeRevealOutcome,
        RouletteOutcome,
        SettlementOutcome
    }

    /// <summary>事件驱动的表现演出队列：无全局时间缩放，支持 unscaled 局部顿帧曲线与积压>=4条/快照合并快进。</summary>
    public sealed class EventPlayer : MonoBehaviour
    {
        /// <summary>触发队列合并快进的积压阈值。</summary>
        public const int FastForwardThreshold = 4;
        /// <summary>中弹顿帧时长（秒）。</summary>
        public const float HitFreezeLengthSeconds = 0.12f;
        /// <summary>中弹局部 0.35 倍速慢放持续时长（秒）。</summary>
        public const float HitSlowMoLengthSeconds = 0.60f;
        /// <summary>中弹慢放阶段局部速度倍率。</summary>
        public const float HitSlowMoSpeed = 0.35f;

        private readonly struct QueuedStep
        {
            public readonly PresentationStepKind Kind;
            public readonly bool IsOutcome;
            public readonly Func<IEnumerator> PlayRoutine;
            public readonly Action? FastForwardApply;
            public QueuedStep(PresentationStepKind kind, bool isOutcome, Func<IEnumerator> playRoutine, Action? fastForwardApply)
            { Kind = kind; IsOutcome = isOutcome; PlayRoutine = playRoutine; FastForwardApply = fastForwardApply; }
        }

        private readonly LinkedList<QueuedStep> _queue = new LinkedList<QueuedStep>();
        private readonly List<PresentationStepKind> _lastDroppedKinds = new List<PresentationStepKind>(8);
        private readonly List<PresentationStepKind> _lastKeptKinds = new List<PresentationStepKind>(8);

        private CameraRig? _cameraRig;
        private HandView? _handView;
        private RevolverView? _revolverView;
        private AudioDirector? _audio;
        private SeatView[] _seats = Array.Empty<SeatView>();
        private float _durationScale = 1f;
        private float _currentLocalSpeed = 1f;
        private bool _isPlaying;

        /// <summary>当前是否正在播放演出动画（用于锁输入）。</summary>
        public bool IsPlaying => _isPlaying;

        /// <summary>当前排队待播的步骤数。</summary>
        public int PendingCount => _queue.Count;
        /// <summary>演出步骤实际开始时发出的通知。</summary>
        public event Action<PresentationStepKind>? OnStepStarted;

        /// <summary>当前中弹局部速度曲线采样值（仅作用于局部演出，绝不修改全局时钟）。</summary>
        public float CurrentLocalSpeed => _currentLocalSpeed;

        /// <summary>最近一次积压快进丢弃的过程类步骤类型列表。</summary>
        public IReadOnlyList<PresentationStepKind> LastFastForwardDropped => _lastDroppedKinds;

        /// <summary>最近一次积压快进保留的结果类步骤类型列表。</summary>
        public IReadOnlyList<PresentationStepKind> LastFastForwardKept => _lastKeptKinds;

        /// <summary>累计触发积压合并/快进次数。</summary>
        public int FastForwardTriggerCount { get; private set; }

        /// <summary>中弹红闪遮罩强度回调（0..1，供 UI 叠层消费）。</summary>
        public event Action<float>? OnRedFlashChanged;

        /// <summary>质疑横幅缩放脉冲事件。</summary>
        public event Action? OnChallengePulse;

        /// <summary>演出期间输入锁定状态变更事件。</summary>
        public event Action<bool>? OnInputLockChanged;

        /// <summary>计算中弹局部速度曲线（0..0.12s 为 0 顿帧 → 0.12..0.72s 为 0.35 倍速 → 回到 1.0）。</summary>
        public static float EvaluateHitSlowMoSpeed(float unscaledElapsed)
        {
            if (unscaledElapsed < 0f) return 1f;
            if (unscaledElapsed < HitFreezeLengthSeconds) return 0f;
            if (unscaledElapsed < HitFreezeLengthSeconds + HitSlowMoLengthSeconds) return HitSlowMoSpeed;
            return 1f;
        }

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
        public void SetDurationScale(float scale) => _durationScale = Mathf.Clamp(scale, 0.02f, 2f);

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

        /// <summary>入队左轮轮盘结果演出（结果类，积压快进时必须保留）。</summary>
        public void EnqueueRoulette(int loserSeat, bool survived, bool isLocalPlayer, Action? onCompleted = null)
        {
            EnqueueStep(new QueuedStep(
                PresentationStepKind.RouletteOutcome,
                isOutcome: true,
                () => CoRouletteSequence(loserSeat, survived, isLocalPlayer, onCompleted),
                () => { if (!survived) MarkSeatEliminated(loserSeat); }));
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

        /// <summary>入队终局结算结果演出（结果类，必须保留）。</summary>
        public void EnqueueSettlement(int winnerSeat, bool localWon)
        {
            EnqueueStep(new QueuedStep(
                PresentationStepKind.SettlementOutcome,
                isOutcome: true,
                () => CoSettlement(winnerSeat, localWon),
                fastForwardApply: null));
        }

        /// <summary>收到权威快照时触发队列快进合并：丢弃积压过程类动画并立即落地最终手牌与存活状态，保留结果类事件。</summary>
        public void OnSnapshotReceived(IReadOnlyList<int> myCards, IReadOnlyList<byte>? aliveFlags = null)
        {
            if (_queue.Count > 0)
            {
                CoalesceBacklog(forceAllProcess: true);
            }

            _handView?.SyncHandImmediate(myCards);
            if (aliveFlags != null)
            {
                for (int i = 0; i < _seats.Length; i++)
                {
                    if (_seats[i] == null) continue;
                    int idx = _seats[i].SeatIndex;
                    if (idx >= 0 && idx < aliveFlags.Count && aliveFlags[idx] == 0)
                    {
                        _seats[i].SetAlive(false);
                    }
                }
            }
        }

        /// <summary>立即中断清空所有演出队列并恢复音频与局部速度。</summary>
        public void ResetAll()
        {
            StopAllCoroutines();
            _queue.Clear();
            RestoreDefaults();
        }

        private void OnDisable() => RestoreDefaults();
        private void OnDestroy() => RestoreDefaults();

        private void EnqueueStep(QueuedStep step)
        {
            _queue.AddLast(step);
            if (_queue.Count >= FastForwardThreshold) CoalesceBacklog(forceAllProcess: false);
            if (!_isPlaying) StartCoroutine(CoDrainQueue());
        }

        private void CoalesceBacklog(bool forceAllProcess)
        {
            _lastDroppedKinds.Clear();
            _lastKeptKinds.Clear();
            LinkedListNode<QueuedStep>? node = _queue.First;
            while (node != null)
            {
                LinkedListNode<QueuedStep>? next = node.Next;
                QueuedStep step = node.Value;
                if (!step.IsOutcome && (forceAllProcess || next != null))
                {
                    step.FastForwardApply?.Invoke();
                    _lastDroppedKinds.Add(step.Kind);
                    _queue.Remove(node);
                }
                else
                {
                    _lastKeptKinds.Add(step.Kind);
                }

                node = next;
            }

            if (_lastDroppedKinds.Count > 0) FastForwardTriggerCount++;
        }

        private IEnumerator CoDrainQueue()
        {
            _isPlaying = true;
            SetLocked(true);

            while (_queue.Count > 0)
            {
                QueuedStep step = _queue.First.Value;
                _queue.RemoveFirst();
                OnStepStarted?.Invoke(step.Kind);
                yield return StartCoroutine(step.PlayRoutine());
            }

            RestoreDefaults();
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

        private IEnumerator CoRoundReset()
        {
            _handView?.ClearTablePile();
            _audio?.PlayUi(SfxId.RoundReset);
            yield return new WaitForSecondsRealtime(0.18f * _durationScale);
        }

        private IEnumerator CoSettlement(int winnerSeat, bool localWon)
        {
            _audio?.PlayUi(localWon ? SfxId.Victory : SfxId.Defeat);
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null) _seats[i].PlaySettlementPose(_seats[i].SeatIndex == winnerSeat);
            }

            yield return new WaitForSecondsRealtime(Mathf.Min(1.2f, 5.0f * _durationScale));
        }

        private Vector3 ResolveSeatOrigin(int seat)
        {
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null && _seats[i].SeatIndex == seat) return _seats[i].PlayOriginWorldPos;
            }

            return new Vector3(0f, 0.9f, -0.7f);
        }

        private void MarkSeatEliminated(int seat)
        {
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null && _seats[i].SeatIndex == seat) _seats[i].SetAlive(false);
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
            _currentLocalSpeed = 1f;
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
