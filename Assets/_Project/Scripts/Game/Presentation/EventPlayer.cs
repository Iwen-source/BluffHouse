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
    public sealed partial class EventPlayer : MonoBehaviour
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

    }
}
