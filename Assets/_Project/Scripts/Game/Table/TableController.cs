#nullable enable

using System;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Presentation;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using UnityEngine;

namespace BluffHouse.Game.Table
{
    /// <summary>Table.unity 唯一场景总控入口：桥接 ClientStateMirror 下行事件到 3D 表现队列与音频，不写游戏规则。</summary>
    public sealed class TableController : MonoBehaviour
    {
        [SerializeField] private TextAsset? _localizationCsv;
        [SerializeField] private CameraRig? _cameraRig;
        [SerializeField] private HandView? _handView;
        [SerializeField] private RevolverView? _revolverView;
        [SerializeField] private AudioDirector? _audioDirector;
        [SerializeField] private EventPlayer? _eventPlayer;
        [SerializeField] private SeatView[] _seatViews = Array.Empty<SeatView>();

        private AppFlow? _flow;
        private ClientStateMirror? _boundMirror;

        /// <summary>当前激活的场景总控实例。</summary>
        public static TableController? Active { get; private set; }

        /// <summary>3D 手牌控制器只读访问。</summary>
        public HandView? HandView => _handView;

        /// <summary>演出队列播放器只读访问。</summary>
        public EventPlayer? EventPlayer => _eventPlayer;

        /// <summary>音频导演只读访问。</summary>
        public AudioDirector? AudioDirector => _audioDirector;

        /// <summary>第一人称相机控制器只读访问。</summary>
        public CameraRig? CameraRig => _cameraRig;

        /// <summary>显式注入场景全部子组件引用（由 Editor 场景构建器写入）。</summary>
        public void Configure(
            TextAsset? locCsv,
            CameraRig cameraRig,
            HandView handView,
            RevolverView revolverView,
            AudioDirector audioDirector,
            EventPlayer eventPlayer,
            SeatView[] seatViews)
        {
            _localizationCsv = locCsv;
            _cameraRig = cameraRig;
            _handView = handView;
            _revolverView = revolverView;
            _audioDirector = audioDirector;
            _eventPlayer = eventPlayer;
            _seatViews = seatViews ?? Array.Empty<SeatView>();
            WireSubsystems();
        }

        /// <summary>绑定当前运行的 AppFlow 与客户端镜像，开始按服务端消息驱动 3D 表现。</summary>
        public void BindFlow(AppFlow? flow)
        {
            UnbindMirror();
            _flow = flow;
            if (_flow?.Client == null) return;

            _boundMirror = _flow.Client.State;
            _boundMirror.OnStateChanged += HandleMirrorMessage;
            SyncFromCurrentState(_boundMirror);
            _audioDirector?.StartTableAmbience();
        }

        /// <summary>供 UI 获取指定席位角色本地化名称。</summary>
        public string GetSeatCharacterName(int seatIndex)
        {
            for (int i = 0; i < _seatViews.Length; i++)
            {
                if (_seatViews[i] != null && _seatViews[i].SeatIndex == seatIndex)
                {
                    return Localizer.Get(_seatViews[i].CharacterLocKey);
                }
            }

            return "Seat " + seatIndex;
        }

        /// <summary>手动向表现层喂入一条协议消息（供 PlayMode 演出集成测试驱动）。</summary>
        public void SimulateMessageForTest(INetMessage msg, int localSeat = 0)
        {
            WireSubsystems();
            DispatchMessage(msg, localSeat);
        }

        private void Awake()
        {
            Active = this;
            if (_localizationCsv != null) Localizer.LoadFromAsset(_localizationCsv);
            WireSubsystems();
        }

        private void OnDestroy()
        {
            UnbindMirror();
            _audioDirector?.StopTableAmbience();
            if (Active == this) Active = null;
        }

        private void WireSubsystems()
        {
            if (_eventPlayer != null)
            {
                _eventPlayer.Configure(_cameraRig, _handView, _revolverView, _audioDirector, _seatViews);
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
            _eventPlayer?.ResetAll();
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
            int localSeat = _boundMirror != null ? _boundMirror.MySeat : 0;
            DispatchMessage(msg, localSeat);
        }

        private void DispatchMessage(INetMessage msg, int localSeat)
        {
            if (_eventPlayer == null) return;
            switch (msg)
            {
                case MatchStartMsg _:
                    _eventPlayer.ResetAll();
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
                    _eventPlayer.EnqueueChallengeReveal(challenge.CardIds);
                    break;
                case RouletteResultMsg roulette:
                    _eventPlayer.EnqueueRoulette(roulette.Seat, roulette.Survived, roulette.Seat == localSeat);
                    break;
                case RoundResetMsg _:
                    _eventPlayer.EnqueueRoundReset();
                    break;
                case MatchEndedMsg ended:
                    _eventPlayer.EnqueueSettlement(ended.WinnerSeat, ended.WinnerSeat == localSeat);
                    break;
                case SnapshotMsg snap:
                    _handView?.SyncHandImmediate(snap.MyCards);
                    break;
            }
        }
    }
}
