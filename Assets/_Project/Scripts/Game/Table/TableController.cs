#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Game.Art;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using BluffHouse.Game.Presentation;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using UnityEngine;

namespace BluffHouse.Game.Table
{
    /// <summary>Table.unity 唯一场景总控入口：桥接 ClientStateMirror 下行事件到 3D 表现队列、音频、语音与成就统计，不写游戏规则。</summary>
    public sealed class TableController : MonoBehaviour
    {
        [SerializeField] private CharacterRegistry? _characterRegistry = null;
        [SerializeField] private TextAsset? _localizationCsv;
        [SerializeField] private CameraRig? _cameraRig;
        [SerializeField] private HandView? _handView;
        [SerializeField] private RevolverView? _revolverView;
        [SerializeField] private EventPlayer? _eventPlayer;
        [SerializeField] private SeatView[] _seatViews = Array.Empty<SeatView>();

        private ClientStateMirror? _boundMirror;
        private readonly HashSet<(int TurnSeq, byte Seat)> _queuedRoulette = new HashSet<(int, byte)>();
        private int _aliveBeforeWin = 4;
        private int _activeLocalSeat;

        /// <summary>当前本机视角绑定的逻辑座位号（0..3）。</summary>
        public int ActiveLocalSeat => _activeLocalSeat;

        /// <summary>当前激活的场景总控实例。</summary>
        public static TableController? Active { get; private set; }

        /// <summary>3D 手牌控制器只读访问。</summary>
        public HandView? HandView => _handView;

        /// <summary>演出队列播放器只读访问。</summary>
        public EventPlayer? EventPlayer => _eventPlayer;

        /// <summary>音频导演只读访问（统一复用全局唯一常驻 AudioDirector.Active）。</summary>
        public AudioDirector? AudioDirector => AudioDirector.Active;

        /// <summary>第一人称相机控制器只读访问。</summary>
        public CameraRig? CameraRig => _cameraRig;

        /// <summary>显式注入场景全部子组件引用（由 Editor 场景构建器写入；音频统一复用全局 AudioDirector.Active）。</summary>
        public void Configure(
            TextAsset? locCsv,
            CameraRig cameraRig,
            HandView handView,
            RevolverView revolverView,
            EventPlayer eventPlayer,
            SeatView[] seatViews)
        {
            _localizationCsv = locCsv;
            _cameraRig = cameraRig;
            _handView = handView;
            _revolverView = revolverView;
            _eventPlayer = eventPlayer;
            _seatViews = seatViews ?? Array.Empty<SeatView>();
            WireSubsystems();
        }

        /// <summary>绑定当前运行的 AppFlow 与客户端镜像，开始按服务端消息驱动 3D 表现。</summary>
        public void BindFlow(AppFlow? flow) => BindMirror(flow?.Client?.State);

        /// <summary>绑定协议镜像并同步场景当前状态。</summary>
        public void BindMirror(ClientStateMirror? mirror)
        {
            UnbindMirror();
            if (mirror == null) return;

            _boundMirror = mirror;
            _boundMirror.OnStateChanged += HandleMirrorMessage;
            SyncFromCurrentState(_boundMirror);
            AudioDirector.Active?.StartTableAmbience();
            AchievementService.Instance.BeginMatch();
            TutorialService.Instance.TryStartForMatch();
            NullVoiceService.Active.SetTableActive(true);
            foreach (RouletteResultMsg roulette in mirror.PendingRouletteResults) QueueRoulette(roulette, _activeLocalSeat);
        }

        /// <summary>供 UI 获取指定席位角色本地化名称（无效座位兜底返回“未知玩家”，禁止暴露 -1 等内部索引）。</summary>
        public string GetSeatCharacterName(int seatIndex)
        {
            if (seatIndex < 0 || seatIndex >= 4)
            {
                return Localizer.Get("ui.table.unknown_player");
            }

            for (int i = 0; i < _seatViews.Length; i++)
            {
                if (_seatViews[i] != null && _seatViews[i].SeatIndex == seatIndex)
                {
                    return Localizer.Get(_seatViews[i].CharacterLocKey);
                }
            }

            return Localizer.Get("ui.table.unknown_player");
        }

        /// <summary>手动向表现层喂入一条协议消息（供 PlayMode 演出集成测试驱动）。</summary>
        public void SimulateMessageForTest(INetMessage msg, int localSeat = 0)
        {
            WireSubsystems();
            DispatchMessage(msg, localSeat);
        }

        /// <summary>读取 4 个座位的真实世界锚点坐标（按席位号 0..3 对齐）。</summary>
        public Vector3[] GetSeatPositions()
        {
            Vector3[] positions =
            {
                new Vector3(0f, 0.48f, -1.12f),
                new Vector3(-1.12f, 0.48f, 0f),
                new Vector3(0f, 0.48f, 1.12f),
                new Vector3(1.12f, 0.48f, 0f)
            };

            for (int i = 0; i < _seatViews.Length; i++)
            {
                SeatView? sv = _seatViews[i];
                if (sv != null && sv.SeatIndex >= 0 && sv.SeatIndex < 4)
                {
                    positions[sv.SeatIndex] = sv.transform.position;
                }
            }

            return positions;
        }

        /// <summary>按指定座位动态配置第一人称相机朝向桌心、隐藏本机模型与阴影，并同步手牌/左轮方位基准。</summary>
        public void ApplyLocalSeatPerspective(int requestedSeat)
        {
            int mySeat = DebugSeatOverride.ResolveSeat(requestedSeat);
            _activeLocalSeat = mySeat;

            Vector3[] seatPositions = GetSeatPositions();
            Vector3 tableCenter = new Vector3(0f, 0.76f, 0f);
            if (_cameraRig != null)
            {
                Camera? cam = _cameraRig.MainCamera != null ? _cameraRig.MainCamera : _cameraRig.GetComponentInChildren<Camera>();
                if (cam != null)
                {
                    _cameraRig.Configure(cam, seatPositions[mySeat], tableCenter);
                }

                _handView?.SetCameraBasis(_cameraRig);
                _revolverView?.AlignRestToCamera(_cameraRig.LocalForward, _cameraRig.LocalRight);
            }

            for (int i = 0; i < _seatViews.Length; i++)
            {
                if (_seatViews[i] != null)
                {
                    _seatViews[i].SetLocalPlayerVisible(_seatViews[i].SeatIndex != mySeat);
                }
            }
        }

        private void Awake()
        {
            Active = this;
            if (_localizationCsv != null && Localizer.EntryCount == 0)
            {
                Localizer.LoadLanguageAsset(Localizer.LangZhHans, _localizationCsv);
            }

            WireSubsystems();
            foreach (SeatView seat in _seatViews)
                if (seat != null) seat.MountCharacter(_characterRegistry);
            ApplyLocalSeatPerspective(0);
        }

        private void Update()
        {
            NullVoiceService.Active.Tick();
        }

        private void OnDestroy()
        {
            UnbindMirror();
            NullVoiceService.Active.SetTableActive(false);
            AudioDirector.Active?.RestoreMenuAudio();
            if (Active == this) Active = null;
        }

        private void WireSubsystems()
        {
            AudioDirector? dir = AudioDirector.Active;
            if (dir == null && Application.isPlaying)
            {
                // 仅当独立加载 Table.unity 运行场景单元测试时兜底创建全局单例，正常流程均由 Boot 提前创建
                dir = AudioDirector.EnsureGlobalInstance(null);
            }

            if (_eventPlayer != null)
            {
                _eventPlayer.Configure(_cameraRig, _handView, _revolverView, dir, _seatViews);
            }
        }

        private void UnbindMirror()
        {
            if (_boundMirror != null)
            {
                _boundMirror.OnStateChanged -= HandleMirrorMessage;
                _boundMirror = null;
            }
        }

        private void SyncFromCurrentState(ClientStateMirror mirror)
        {
            ApplyLocalSeatPerspective(mirror.MySeat >= 0 ? mirror.MySeat : 0);
            _eventPlayer?.ResetAll();
            _queuedRoulette.Clear();
            _handView?.ClearTablePile();
            for (int i = 0; i < _seatViews.Length; i++)
            {
                if (_seatViews[i] == null) continue;
                _seatViews[i].ResetForNewMatch();
                int seat = _seatViews[i].SeatIndex;
                if (seat >= 0 && seat < 4 && mirror.AliveFlags[seat] == 0)
                {
                    _seatViews[i].SetAlive(false);
                }
            }

            if (mirror.MyHandIds.Count > 0)
            {
                _handView?.SyncHandImmediate(mirror.MyHandIds);
            }
        }

        private void HandleMirrorMessage(INetMessage msg)
        {
            int rawSeat = _boundMirror != null && _boundMirror.MySeat >= 0 ? _boundMirror.MySeat : _activeLocalSeat;
            int localSeat = DebugSeatOverride.ResolveSeat(rawSeat);
            DispatchMessage(msg, localSeat);
        }

        private void DispatchMessage(INetMessage msg, int localSeat)
        {
            if (_eventPlayer == null) return;
            switch (msg)
            {
                case HelloAckMsg ack:
                    if (ack.Ok) ApplyLocalSeatPerspective(ack.Seat);
                    break;
                case MatchStartMsg start:
                    _aliveBeforeWin = start.PlayerCount;
                    ModerationService.Instance.BeginNewMatchSession();
                    AchievementService.Instance.BeginMatch();
                    _eventPlayer.ResetAll();
                    _queuedRoulette.Clear();
                    _handView?.ClearTablePile();
                    for (int i = 0; i < _seatViews.Length; i++)
                    {
                        if (_seatViews[i] != null) _seatViews[i].ResetForNewMatch();
                    }

                    break;
                case DealPrivateMsg deal:
                    if (deal.Seat == localSeat)
                    {
                        _eventPlayer.EnqueueDeal(deal.CardIds);
                    }

                    break;
                case PlayAcceptedMsg play:
                    _eventPlayer.EnqueuePlayCards(play.Seat, play.Count);
                    if (play.Seat == localSeat && _boundMirror != null)
                    {
                        _handView?.SyncHandImmediate(_boundMirror.MyHandIds);
                    }

                    break;
                case ChallengeResolvedMsg challenge:
                    int remainHand = _boundMirror != null ? _boundMirror.MyHandIds.Count : 0;
                    AchievementService.Instance.RecordChallenge(
                        challenge.Challenger == localSeat,
                        challenge.Target == localSeat,
                        challenge.Lie,
                        remainHand);
                    _eventPlayer.EnqueueChallengeReveal(challenge.CardIds);
                    break;
                case RouletteResultMsg roulette:
                    QueueRoulette(roulette, localSeat);
                    break;
                case RoundResetMsg _:
                    _eventPlayer.EnqueueRoundReset();
                    break;
                case MatchEndedMsg ended:
                    int humanCount = _boundMirror != null ? _boundMirror.HumanPlayerCount : 1;
                    int finalHand = _boundMirror != null ? _boundMirror.MyHandIds.Count : 0;
                    AchievementService.Instance.RecordMatchEnded(
                        ended.WinnerSeat == localSeat,
                        humanCount,
                        _aliveBeforeWin,
                        finalHand);
                    _eventPlayer.EnqueueSettlement(ended.WinnerSeat, ended.WinnerSeat == localSeat);
                    break;
                case SnapshotMsg snap:
                    _eventPlayer.OnSnapshotReceived(snap.MyCards, snap.AliveFlags);
                    break;
            }
        }

        private void QueueRoulette(RouletteResultMsg roulette, int localSeat)
        {
            ClientStateMirror? mirror = _boundMirror;
            var key = (roulette.TurnSeq, roulette.Seat);
            if (_eventPlayer == null || mirror?.HasPresentedRoulette(roulette) == true || !_queuedRoulette.Add(key)) return;

            if (roulette.Seat == localSeat) AchievementService.Instance.RecordLocalRoulette(roulette.Survived);

            if (!roulette.Survived && mirror != null)
            {
                int alive = 0;
                for (int i = 0; i < mirror.PlayerCount && i < 4; i++)
                {
                    if (mirror.AliveFlags[i] == 1) alive++;
                }
                _aliveBeforeWin = Math.Max(alive, 2);
            }

            _eventPlayer.EnqueueRoulette(roulette.Seat, roulette.Survived, roulette.Seat == localSeat,
                () => mirror?.MarkRoulettePresented(roulette));
        }

        private static int CountHumanPlayers(AppFlow flow)
        {
            if (flow.Server == null) return 1;
            int humans = 0;
            var seats = flow.Server.Registry.GetOccupiedOrdered();
            for (int i = 0; i < seats.Count; i++)
            {
                if (!seats[i].IsBot) humans++;
            }

            return humans;
        }
    }
}
