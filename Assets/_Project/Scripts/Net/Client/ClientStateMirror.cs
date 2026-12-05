#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Net.Protocol;

namespace BluffHouse.Net.Client
{
    /// <summary>客户端缓存的单个席位真实身份信息（来源于服务端 LobbyStateMsg，严禁客户端自行伪造）。</summary>
    public readonly struct SeatIdentity
    {
        /// <summary>逻辑座位号（0-3）。</summary>
        public int Seat { get; }
        /// <summary>玩家昵称。</summary>
        public string Name { get; }
        /// <summary>真实平台账号 ID（Steam 模式为 64 位 SteamID；直连或 AI 为 0）。</summary>
        public ulong AccountId { get; }
        /// <summary>是否为 AI 托管席位。</summary>
        public bool IsBot { get; }
        /// <summary>该席位是否已收到服务端身份同步。</summary>
        public bool HasData { get; }

        /// <summary>初始化席位身份信息。</summary>
        public SeatIdentity(int seat, string name, ulong accountId, bool isBot, bool hasData)
        {
            Seat = seat;
            Name = name ?? string.Empty;
            AccountId = accountId;
            IsBot = isBot;
            HasData = hasData;
        }
    }

    /// <summary>客户端本地状态镜像：仅保存公开桌面信息与本人私有手牌，完全由服务端事件驱动。</summary>
    public sealed class ClientStateMirror
    {
        private readonly List<int> _myHandIds = new List<int>(8);
        private readonly byte[] _handCounts = new byte[4];
        private readonly byte[] _aliveFlags = { 1, 1, 1, 1 };
        private readonly SeatIdentity[] _seatIdentities = new SeatIdentity[4];
        private readonly HashSet<(int TurnSeq, byte Seat)> _presentedRoulette = new HashSet<(int, byte)>();
        private readonly List<RouletteResultMsg> _pendingRoulette = new List<RouletteResultMsg>(2);
        private int _lastAppliedPlayTurnSeq = -1;
        private int _deadlineTurnSeq = -1;

        /// <summary>是否已通过服务端握手。</summary>
        public bool IsJoined { get; private set; }
        /// <summary>最近一次握手失败的原因码，握手成功时清除。</summary>
        public string? LastHelloRejectionReason { get; private set; }
        /// <summary>当前所属座位号（-1 表示未入座）。</summary>
        public int MySeat { get; private set; } = -1;
        /// <summary>服务端签发的重连令牌。</summary>
        public string ReconnectToken { get; private set; } = string.Empty;
        /// <summary>当前大厅房间码。</summary>
        public string RoomCode { get; private set; } = string.Empty;
        /// <summary>房主座位号。</summary>
        public int HostSeat { get; private set; }
        /// <summary>最近一次大厅成员列表。</summary>
        public IReadOnlyList<LobbyPlayerInfo> LobbyPlayers { get; private set; } = Array.Empty<LobbyPlayerInfo>();

        /// <summary>当前对局编号。</summary>
        public int MatchId { get; private set; }
        /// <summary>本局直连会话隔离序号（每次 MatchStartMsg 递增，防止直连临时 ID 跨局复用）。</summary>
        public int MatchSessionNonce { get; private set; }
        /// <summary>本局人数。</summary>
        public int PlayerCount { get; private set; }
        /// <summary>本局权威真实人类玩家数（由服务端 MatchStartMsg 下发，严禁客户端自行猜测）。</summary>
        public int HumanPlayerCount { get; private set; }
        /// <summary>当前对局阶段。</summary>
        public MatchPhase Phase { get; private set; } = MatchPhase.Lobby;
        /// <summary>当前回合序号。</summary>
        public int TurnSeq { get; private set; }
        /// <summary>当前行动座位号。</summary>
        public int ActiveSeat { get; private set; } = -1;
        /// <summary>本轮声明目标点数。</summary>
        public Rank TargetRank { get; private set; } = Rank.Ace;
        /// <summary>当前回合截止时间（Unix 毫秒）。</summary>
        public long DeadlineMs { get; private set; }
        /// <summary>同一回合收到更早的非零快照截止时间的次数。</summary>
        public int StaleDeadlineCount { get; private set; }
        /// <summary>当前轮次绕桌圈数。</summary>
        public int Lap { get; private set; }
        /// <summary>当前是否允许发起质疑（严格由服务端下发，UI 不自行推算）。</summary>
        public bool CanChallenge { get; private set; }

        /// <summary>上一手出牌座位号（无上一手时为 -1）。</summary>
        public int LastPlaySeat { get; private set; } = -1;
        /// <summary>上一手打出的张数。</summary>
        public int LastPlayCount { get; private set; }
        /// <summary>本人私有手牌 Id 列表。</summary>
        public IReadOnlyList<int> MyHandIds => _myHandIds;
        /// <summary>各座位公开手牌张数。</summary>
        public IReadOnlyList<byte> HandCounts => _handCounts;
        /// <summary>各座位存活状态（1 存活，0 淘汰）。</summary>
        public IReadOnlyList<byte> AliveFlags => _aliveFlags;

        /// <summary>获胜座位号（未结束时为 -1）。</summary>
        public int WinnerSeat { get; private set; } = -1;
        /// <summary>最近一次服务端错误消息。</summary>
        public ErrorMsg? LastError { get; private set; }
        /// <summary>最近一次质疑翻牌结果。</summary>
        public ChallengeResolvedMsg? LastChallenge { get; private set; }
        /// <summary>最近一次左轮轮盘结果。</summary>
        public RouletteResultMsg? LastRoulette { get; private set; }
        /// <summary>已收到但尚未播完的轮盘结果，按到达顺序保留。</summary>
        public IReadOnlyList<RouletteResultMsg> PendingRouletteResults => _pendingRoulette;
        /// <summary>已收到的消息计数。</summary>
        public int ReceivedEventSeq { get; private set; }

        /// <summary>客户端本地手牌不变量违例累计次数（修复后必须恒为 0）。</summary>
        public static int InvariantViolationCount { get; private set; }

        /// <summary>重置不变量违例计数（仅供测试使用）。</summary>
        public static void ResetInvariantViolationCountForTest() => InvariantViolationCount = 0;

        /// <summary>镜像状态更新通知事件。</summary>
        public event Action<INetMessage>? OnStateChanged;

        /// <summary>将一条服务端下发的消息应用到本地镜像。</summary>
        public void Apply(INetMessage message)
        {
            ReceivedEventSeq++;
            switch (message)
            {
                case HelloAckMsg ack:
                    IsJoined = ack.Ok;
                    LastHelloRejectionReason = ack.Ok ? null : ack.Reason;
                    if (ack.Ok)
                    {
                        MySeat = ack.Seat;
                        if (!string.IsNullOrEmpty(ack.Token)) ReconnectToken = ack.Token;
                    }
                    break;
                case LobbyStateMsg lobby:
                    LobbyPlayers = lobby.Players;
                    HostSeat = lobby.HostSeat;
                    RoomCode = lobby.RoomCode;
                    for (int i = 0; i < 4; i++) _seatIdentities[i] = default;
                    for (int i = 0; i < lobby.Players.Length; i++)
                    {
                        LobbyPlayerInfo p = lobby.Players[i];
                        if (p.Seat < 4)
                        {
                            _seatIdentities[p.Seat] = new SeatIdentity(p.Seat, p.Name, p.AccountId, p.IsBot, true);
                        }
                    }
                    break;
                case MatchStartMsg start:
                    if (start.MatchId == MatchId) return;
                    MatchId = start.MatchId;
                    MatchSessionNonce++;
                    PlayerCount = start.PlayerCount;
                    HumanPlayerCount = start.HumanPlayerCount;
                    Phase = MatchPhase.Dealing;
                    WinnerSeat = -1;
                    LastPlaySeat = -1;
                    LastPlayCount = 0;
                    DeadlineMs = 0L;
                    _deadlineTurnSeq = -1;
                    _lastAppliedPlayTurnSeq = -1;
                    LastError = null;
                    LastChallenge = null;
                    LastRoulette = null;
                    _presentedRoulette.Clear();
                    _pendingRoulette.Clear();
                    for (int i = 0; i < 4; i++)
                    {
                        _aliveFlags[i] = i < start.PlayerCount ? (byte)1 : (byte)0;
                        _handCounts[i] = i < start.PlayerCount ? (byte)5 : (byte)0;
                    }
                    break;
                case DealPrivateMsg deal:
                    if (deal.Seat == MySeat)
                    {
                        _myHandIds.Clear();
                        _myHandIds.AddRange(deal.CardIds);
                        if (MySeat >= 0 && MySeat < 4) _handCounts[MySeat] = (byte)deal.CardIds.Length;
                    }
                    break;
                case TurnStartMsg turn:
                    Phase = MatchPhase.AwaitingPlay;
                    TurnSeq = turn.TurnSeq;
                    ActiveSeat = turn.Seat;
                    TargetRank = (Rank)turn.TargetRank;
                    DeadlineMs = turn.DeadlineMs;
                    _deadlineTurnSeq = turn.TurnSeq;
                    Lap = turn.Lap;
                    CanChallenge = turn.CanChallenge;
                    break;
                case PlayAcceptedMsg play:
                    LastPlaySeat = play.Seat;
                    LastPlayCount = play.Count;
                    if (play.TurnSeq != _lastAppliedPlayTurnSeq)
                    {
                        _lastAppliedPlayTurnSeq = play.TurnSeq;
                        if (play.Seat == MySeat && MySeat >= 0 && MySeat < 4)
                        {
                            // 若本机已本地移除预测打出的牌则直接对齐 MyHandIds.Count；否则按权威张数安全扣减并同步占位裁剪（紧随其后的私有 SnapshotMsg 会覆盖精确牌面）
                            if (_handCounts[MySeat] > _myHandIds.Count)
                            {
                                _handCounts[MySeat] = (byte)_myHandIds.Count;
                            }
                            else
                            {
                                byte nextCount = _handCounts[MySeat] >= play.Count ? (byte)(_handCounts[MySeat] - play.Count) : (byte)0;
                                _handCounts[MySeat] = nextCount;
                                while (_myHandIds.Count > nextCount) _myHandIds.RemoveAt(_myHandIds.Count - 1);
                            }
                        }
                        else if (play.Seat < 4 && _handCounts[play.Seat] >= play.Count)
                        {
                            _handCounts[play.Seat] = (byte)(_handCounts[play.Seat] - play.Count);
                        }
                    }
                    break;
                case ChallengeResolvedMsg cr:
                    Phase = MatchPhase.Resolving;
                    LastChallenge = cr;
                    break;
                case RouletteResultMsg rr:
                    if (HasPresentedRoulette(rr) || FindPendingRouletteIndex(rr) >= 0) return;
                    if (Phase == MatchPhase.Resolving && TurnSeq == rr.TurnSeq) Phase = MatchPhase.Roulette;
                    LastRoulette = rr;
                    _pendingRoulette.Add(rr);
                    break;
                case PlayerEliminatedMsg elim:
                    if (elim.Seat < 4)
                    {
                        _aliveFlags[elim.Seat] = 0;
                        _handCounts[elim.Seat] = 0;
                        if (elim.Seat == MySeat)
                        {
                            _myHandIds.Clear();
                        }
                    }
                    break;
                case RoundResetMsg reset:
                    Phase = MatchPhase.RoundReset;
                    TargetRank = (Rank)reset.TargetRank;
                    LastPlaySeat = -1;
                    LastPlayCount = 0;
                    _lastAppliedPlayTurnSeq = -1;
                    for (int i = 0; i < 4 && i < reset.HandCounts.Length; i++)
                    {
                        _handCounts[i] = reset.HandCounts[i];
                    }
                    if (MySeat >= 0 && MySeat < 4 && _handCounts[MySeat] == 0)
                    {
                        _myHandIds.Clear();
                    }
                    break;
                case MatchEndedMsg ended:
                    Phase = MatchPhase.Ended;
                    WinnerSeat = ended.WinnerSeat;
                    CanChallenge = false;
                    break;
                case ErrorMsg err:
                    LastError = err;
                    break;
                case SnapshotMsg snap:
                    TurnSeq = snap.TurnSeq;
                    Phase = (MatchPhase)snap.Phase;
                    TargetRank = (Rank)snap.TargetRank;
                    ActiveSeat = snap.ActiveSeat;
                    LastPlaySeat = snap.LastPlaySeat;
                    LastPlayCount = snap.LastPlayCount;
                    if (snap.DeadlineMs > 0L)
                    {
                        if (snap.TurnSeq == _deadlineTurnSeq && snap.DeadlineMs < DeadlineMs)
                        {
                            StaleDeadlineCount++;
                            UnityEngine.Debug.LogWarning(
                                $"[INVARIANT] StaleDeadline turnSeq={snap.TurnSeq} wireDeadline={snap.DeadlineMs} currentDeadline={DeadlineMs} count={StaleDeadlineCount}");
                        }
                        else
                        {
                            DeadlineMs = snap.DeadlineMs;
                            _deadlineTurnSeq = snap.TurnSeq;
                        }
                    }
                    CanChallenge = snap.CanChallenge;
                    if (PlayerCount <= 0)
                    {
                        PlayerCount = LobbyPlayers.Count > 0 ? Math.Min(4, LobbyPlayers.Count) : 4;
                    }
                    for (int i = 0; i < 4; i++)
                    {
                        _handCounts[i] = snap.HandCounts[i];
                        _aliveFlags[i] = snap.AliveFlags[i];
                    }
                    _myHandIds.Clear();
                    _myHandIds.AddRange(snap.MyCards);
                    if (MySeat >= 0 && MySeat < 4) _handCounts[MySeat] = (byte)_myHandIds.Count;
                    break;
            }

            if ((message is PlayAcceptedMsg || message is DealPrivateMsg || message is SnapshotMsg)
                && MySeat >= 0 && MySeat < 4 && _handCounts[MySeat] != _myHandIds.Count)
            {
                InvariantViolationCount++;
                UnityEngine.Debug.LogError(
                    $"[INVARIANT] ClientMirrorHandMismatch msg={message.Type} turnSeq={TurnSeq} seat={MySeat} phase={Phase} handCounts[mySeat]={_handCounts[MySeat]} myCards={_myHandIds.Count}");
            }

            OnStateChanged?.Invoke(message);
        }

        /// <summary>同一局内是否已完整播放指定轮盘结果。</summary>
        public bool HasPresentedRoulette(RouletteResultMsg roulette) => _presentedRoulette.Contains((roulette.TurnSeq, roulette.Seat));

        /// <summary>演出完成后保存轮盘去重键，供重连请求确认。</summary>
        public void MarkRoulettePresented(RouletteResultMsg roulette)
        {
            _presentedRoulette.Add((roulette.TurnSeq, roulette.Seat));
            int pendingIndex = FindPendingRouletteIndex(roulette);
            if (pendingIndex >= 0) _pendingRoulette.RemoveAt(pendingIndex);
        }

        private int FindPendingRouletteIndex(RouletteResultMsg roulette) =>
            _pendingRoulette.FindIndex(pending => (pending.TurnSeq, pending.Seat) == (roulette.TurnSeq, roulette.Seat));

        /// <summary>在本地发起出牌受理后或重新进入大厅时辅助把已打出的牌从本地视图移除（等待服务端最终状态覆盖）。</summary>
        public void RemoveLocalPlayedCards(int[] cardIds)
        {
            if (cardIds == null) return;
            for (int i = 0; i < cardIds.Length; i++)
            {
                _myHandIds.Remove(cardIds[i]);
            }
        }

        /// <summary>查询指定座位的服务端同步身份信息（名称、真实 AccountId、IsBot）。</summary>
        public bool TryGetSeatIdentity(int seat, out SeatIdentity identity)
        {
            if (seat >= 0 && seat < 4 && _seatIdentities[seat].HasData)
            {
                identity = _seatIdentities[seat];
                return true;
            }

            identity = default;
            return false;
        }

        /// <summary>生成直连模式下当前对局、当前座位的会话内临时标识（不跨局复用、不写盘）。</summary>
        public string BuildDirectSessionId(int seat)
        {
            return "direct-m" + MatchId + "-n" + MatchSessionNonce + "-s" + seat;
        }

        /// <summary>将卡牌唯一编号（0-51）还原为 Card 结构（仅限已公开或本人持有的牌）。</summary>
        public static Card CardFromId(int id)
        {
            int suitIndex = id / 13;
            int rankValue = (id % 13) + 1;
            return new Card((Rank)rankValue, (Suit)suitIndex, id);
        }
    }
}
