#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam Lobby 业务服务：封装创建、好友搜索、加入、离开、准备同步、邀请与对局锁定。</summary>
    public sealed class SteamLobbyService : IDisposable
    {
        private readonly List<SteamLobbyMember> _members = new List<SteamLobbyMember>(SteamConfig.MaxLobbyMembers);
        private CallResult<LobbyCreated_t>? _lobbyCreatedCall;
        private CallResult<LobbyEnter_t>? _lobbyEnteredCall;
        private CallResult<LobbyMatchList_t>? _lobbyListCall;
        private Callback<LobbyDataUpdate_t>? _lobbyDataUpdateCb;
        private Callback<LobbyChatUpdate_t>? _lobbyChatUpdateCb;
        private Callback<PersonaStateChange_t>? _personaChangeCb;
        private bool _disposed;

        /// <summary>当前所在 Steam 大厅 ID（未在大厅时为 0）。</summary>
        public ulong CurrentLobbyId { get; private set; }
        /// <summary>当前大厅房主 SteamID（未在大厅时为 0）。</summary>
        public ulong HostSteamId { get; private set; }
        /// <summary>当前本机玩家是否为房主。</summary>
        public bool IsHost => CurrentLobbyId != 0UL && SteamService.IsSteamAvailable && HostSteamId == SteamService.Instance!.LocalSteamId;
        /// <summary>当前是否处于 Steam 大厅中。</summary>
        public bool IsInLobby => CurrentLobbyId != 0UL;
        /// <summary>当前大厅是否已进入对局状态。</summary>
        public bool IsPlaying { get; private set; }
        /// <summary>当前大厅成员只读列表。</summary>
        public IReadOnlyList<SteamLobbyMember> Members => _members;

        /// <summary>进入大厅完成事件（参数：是否成功、大厅 ID、房主 SteamID、错误键）。</summary>
        public event Action<bool, ulong, ulong, string>? OnLobbyJoined;
        /// <summary>大厅成员或元数据变更事件。</summary>
        public event Action<IReadOnlyList<SteamLobbyMember>>? OnMembersChanged;
        /// <summary>搜索好友大厅返回事件。</summary>
        public event Action<IReadOnlyList<SteamLobbySummary>>? OnLobbiesFound;
        /// <summary>房主离开导致大厅解散事件。</summary>
        public event Action? OnHostLeft;
        /// <summary>离开大厅事件。</summary>
        public event Action? OnLobbyLeft;

        /// <summary>注册全部 Steam 大厅回调监听（不可用时安全跳过）。</summary>
        public void Initialize()
        {
            if (!SteamService.IsSteamAvailable) return;
            SafeRun("Callback init", () =>
            {
                _lobbyCreatedCall = CallResult<LobbyCreated_t>.Create(HandleLobbyCreated);
                _lobbyEnteredCall = CallResult<LobbyEnter_t>.Create(HandleLobbyEntered);
                _lobbyListCall = CallResult<LobbyMatchList_t>.Create(HandleLobbyMatchList);
                _lobbyDataUpdateCb = Callback<LobbyDataUpdate_t>.Create(HandleLobbyDataUpdate);
                _lobbyChatUpdateCb = Callback<LobbyChatUpdate_t>.Create(HandleLobbyChatUpdate);
                _personaChangeCb = Callback<PersonaStateChange_t>.Create(HandlePersonaStateChange);
            });
        }

        /// <summary>创建 4 人 Steam 大厅（默认 FriendsOnly，可选 Private 仅邀请）。</summary>
        public bool CreateLobby(bool privateOnly = false)
        {
            if (!SteamService.IsSteamAvailable || _lobbyCreatedCall == null) return false;
            return SafeRunBool("CreateLobby", () =>
            {
                LeaveLobby();
                ELobbyType type = privateOnly ? ELobbyType.k_ELobbyTypePrivate : ELobbyType.k_ELobbyTypeFriendsOnly;
                _lobbyCreatedCall.Set(SteamMatchmaking.CreateLobby(type, SteamConfig.MaxLobbyMembers));
                return true;
            });
        }

        /// <summary>按规则搜索可加入的好友大厅（mode=liars_deck、ver=1、state=lobby、未满员）。</summary>
        public bool SearchFriendsLobbies()
        {
            if (!SteamService.IsSteamAvailable || _lobbyListCall == null) return false;
            return SafeRunBool("SearchFriendsLobbies", () =>
            {
                SteamMatchmaking.AddRequestLobbyListStringFilter(SteamConfig.KeyMode, SteamConfig.ValueModeLiarsDeck, ELobbyComparison.k_ELobbyComparisonEqual);
                SteamMatchmaking.AddRequestLobbyListStringFilter(SteamConfig.KeyVersion, SteamConfig.CurrentVersionString, ELobbyComparison.k_ELobbyComparisonEqual);
                SteamMatchmaking.AddRequestLobbyListStringFilter(SteamConfig.KeyState, SteamConfig.ValueStateLobby, ELobbyComparison.k_ELobbyComparisonEqual);
                SteamMatchmaking.AddRequestLobbyListFilterSlotsAvailable(1);
                _lobbyListCall.Set(SteamMatchmaking.RequestLobbyList());
                return true;
            });
        }

        /// <summary>加入指定 64 位 ID 的 Steam 大厅。</summary>
        public bool JoinLobby(ulong lobbyId)
        {
            if (!SteamService.IsSteamAvailable || lobbyId == 0UL || _lobbyEnteredCall == null) return false;
            return SafeRunBool("JoinLobby", () =>
            {
                if (CurrentLobbyId != 0UL && CurrentLobbyId != lobbyId) LeaveLobby();
                _lobbyEnteredCall.Set(SteamMatchmaking.JoinLobby(new CSteamID(lobbyId)));
                return true;
            });
        }

        /// <summary>离开当前大厅并恢复主菜单 Rich Presence。</summary>
        public void LeaveLobby()
        {
            if (CurrentLobbyId == 0UL) return;
            ulong prevLobby = CurrentLobbyId;
            CurrentLobbyId = 0UL;
            HostSteamId = 0UL;
            IsPlaying = false;
            _members.Clear();

            if (SteamService.IsSteamAvailable)
            {
                SafeRun("LeaveLobby", () =>
                {
                    SteamMatchmaking.LeaveLobby(new CSteamID(prevLobby));
                    SteamPresence.SetInMenu();
                });
            }

            OnLobbyLeft?.Invoke();
        }

        /// <summary>同步本机成员准备状态到 Steam 大厅成员元数据。</summary>
        public void SetReady(bool ready)
        {
            if (!IsInLobby || !SteamService.IsSteamAvailable) return;
            SafeRun("SetReady", () => SteamMatchmaking.SetLobbyMemberData(new CSteamID(CurrentLobbyId), SteamConfig.MemberKeyReady, SteamConfig.FormatReadyValue(ready)));
        }

        /// <summary>同步本机成员座位号到 Steam 大厅成员元数据。</summary>
        public void SetSeat(int seat)
        {
            if (!IsInLobby || !SteamService.IsSteamAvailable) return;
            SafeRun("SetSeat", () => SteamMatchmaking.SetLobbyMemberData(new CSteamID(CurrentLobbyId), SteamConfig.MemberKeySeat, SteamConfig.FormatSeatValue(seat)));
        }

        /// <summary>仅房主可调用：更新大厅状态为对局中或等待中，并控制是否允许新成员加入。</summary>
        public void SetMatchState(bool playing)
        {
            if (!IsHost || !SteamService.IsSteamAvailable) return;
            SafeRun("SetMatchState", () =>
            {
                CSteamID lobby = new CSteamID(CurrentLobbyId);
                IsPlaying = playing;
                SteamMatchmaking.SetLobbyData(lobby, SteamConfig.KeyState, playing ? SteamConfig.ValueStatePlaying : SteamConfig.ValueStateLobby);
                SteamMatchmaking.SetLobbyJoinable(lobby, !playing);
                if (playing) SteamPresence.SetInMatch();
                else SteamPresence.SetInLobby(CurrentLobbyId, _members.Count);
            });
        }

        /// <summary>打开 Steam 覆盖层好友邀请窗口。</summary>
        public bool OpenInviteOverlay()
        {
            if (!IsInLobby || !SteamService.IsSteamAvailable) return false;
            return SafeRunBool("OpenInviteOverlay", () =>
            {
                SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(CurrentLobbyId));
                return true;
            });
        }

        /// <summary>释放所有 Steam 回调句柄并退出当前大厅。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            LeaveLobby();
            _lobbyCreatedCall?.Dispose();
            _lobbyEnteredCall?.Dispose();
            _lobbyListCall?.Dispose();
            _lobbyDataUpdateCb?.Dispose();
            _lobbyChatUpdateCb?.Dispose();
            _personaChangeCb?.Dispose();
        }

        private void HandleLobbyCreated(LobbyCreated_t result, bool ioFailure)
        {
            SafeRun("HandleLobbyCreated", () =>
            {
                if (ioFailure || result.m_eResult != EResult.k_EResultOK || result.m_ulSteamIDLobby == 0UL)
                {
                    OnLobbyJoined?.Invoke(false, 0UL, 0UL, "ui.steam.create_failed");
                    return;
                }

                CSteamID lobby = new CSteamID(result.m_ulSteamIDLobby);
                ulong selfId = SteamService.Instance != null ? SteamService.Instance.LocalSteamId : 0UL;
                foreach (KeyValuePair<string, string> kv in SteamConfig.BuildLobbyMetadata(selfId, false))
                {
                    SteamMatchmaking.SetLobbyData(lobby, kv.Key, kv.Value);
                }

                SteamMatchmaking.SetLobbyJoinable(lobby, true);
                CurrentLobbyId = result.m_ulSteamIDLobby;
                HostSteamId = selfId;
                IsPlaying = false;
                RefreshMembers();
                SteamPresence.SetInLobby(CurrentLobbyId, _members.Count);
                OnLobbyJoined?.Invoke(true, CurrentLobbyId, HostSteamId, string.Empty);
            });
        }

        private void HandleLobbyEntered(LobbyEnter_t result, bool ioFailure)
        {
            SafeRun("HandleLobbyEntered", () =>
            {
                EChatRoomEnterResponse resp = (EChatRoomEnterResponse)result.m_EChatRoomEnterResponse;
                if (ioFailure || resp != EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                {
                    string key = resp == EChatRoomEnterResponse.k_EChatRoomEnterResponseFull ? "ui.steam.room_full" : "ui.steam.join_failed";
                    OnLobbyJoined?.Invoke(false, 0UL, 0UL, key);
                    return;
                }

                CSteamID lobby = new CSteamID(result.m_ulSteamIDLobby);
                if (string.Equals(SteamMatchmaking.GetLobbyData(lobby, SteamConfig.KeyState), SteamConfig.ValueStatePlaying, StringComparison.Ordinal))
                {
                    SteamMatchmaking.LeaveLobby(lobby);
                    OnLobbyJoined?.Invoke(false, 0UL, 0UL, "ui.steam.match_in_progress");
                    return;
                }

                CurrentLobbyId = result.m_ulSteamIDLobby;
                string hostRaw = SteamMatchmaking.GetLobbyData(lobby, SteamConfig.KeyHost);
                if (!ulong.TryParse(hostRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong hostId) || hostId == 0UL)
                {
                    hostId = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
                }

                HostSteamId = hostId;
                IsPlaying = false;
                RefreshMembers();
                SteamPresence.SetInLobby(CurrentLobbyId, _members.Count);
                OnLobbyJoined?.Invoke(true, CurrentLobbyId, HostSteamId, string.Empty);
            });
        }

        private void HandleLobbyMatchList(LobbyMatchList_t result, bool ioFailure)
        {
            SafeRun("HandleLobbyMatchList", () =>
            {
                List<SteamLobbySummary> found = new List<SteamLobbySummary>();
                if (!ioFailure)
                {
                    for (int i = 0; i < (int)result.m_nLobbiesMatching; i++)
                    {
                        CSteamID lobby = SteamMatchmaking.GetLobbyByIndex(i);
                        int count = SteamMatchmaking.GetNumLobbyMembers(lobby);
                        int max = SteamMatchmaking.GetLobbyMemberLimit(lobby);
                        if (SteamConfig.TryParseLobbyMetadata(ReadLobbyData(lobby), out SteamLobbyMetadata meta) &&
                            SteamConfig.IsJoinableLobby(meta, count))
                        {
                            found.Add(new SteamLobbySummary(lobby.m_SteamID, meta.HostSteamId, count, max));
                        }
                    }
                }

                OnLobbiesFound?.Invoke(found);
            });
        }

        private void HandleLobbyDataUpdate(LobbyDataUpdate_t cb)
        {
            SafeRun("HandleLobbyDataUpdate", () =>
            {
                if (CurrentLobbyId == 0UL || cb.m_ulSteamIDLobby != CurrentLobbyId) return;
                CSteamID lobby = new CSteamID(CurrentLobbyId);
                IsPlaying = string.Equals(SteamMatchmaking.GetLobbyData(lobby, SteamConfig.KeyState), SteamConfig.ValueStatePlaying, StringComparison.Ordinal);
                RefreshMembers();
            });
        }

        private void HandleLobbyChatUpdate(LobbyChatUpdate_t cb)
        {
            SafeRun("HandleLobbyChatUpdate", () =>
            {
                if (CurrentLobbyId == 0UL || cb.m_ulSteamIDLobby != CurrentLobbyId) return;
                uint leftMask = (uint)EChatMemberStateChange.k_EChatMemberStateChangeLeft |
                                (uint)EChatMemberStateChange.k_EChatMemberStateChangeDisconnected |
                                (uint)EChatMemberStateChange.k_EChatMemberStateChangeKicked;
                if ((cb.m_rgfChatMemberStateChange & leftMask) != 0U && HostSteamId != 0UL && cb.m_ulSteamIDUserChanged == HostSteamId)
                {
                    LeaveLobby();
                    OnHostLeft?.Invoke();
                    return;
                }

                RefreshMembers();
                if (!IsPlaying) SteamPresence.SetInLobby(CurrentLobbyId, _members.Count);
            });
        }

        private void HandlePersonaStateChange(PersonaStateChange_t cb)
        {
            SafeRun("HandlePersonaStateChange", () =>
            {
                if (CurrentLobbyId == 0UL) return;
                for (int i = 0; i < _members.Count; i++)
                {
                    if (_members[i].SteamId == cb.m_ulSteamID)
                    {
                        RefreshMembers();
                        return;
                    }
                }
            });
        }

        private void RefreshMembers()
        {
            _members.Clear();
            if (CurrentLobbyId == 0UL || !SteamService.IsSteamAvailable) return;
            CSteamID lobby = new CSteamID(CurrentLobbyId);
            int count = SteamMatchmaking.GetNumLobbyMembers(lobby);
            for (int i = 0; i < count; i++)
            {
                CSteamID memberId = SteamMatchmaking.GetLobbyMemberByIndex(lobby, i);
                string name = SteamFriends.GetFriendPersonaName(memberId) ?? "Player";
                bool ready = SteamConfig.ParseReadyValue(SteamMatchmaking.GetLobbyMemberData(lobby, memberId, SteamConfig.MemberKeyReady));
                int seat = SteamConfig.ParseSeatValue(SteamMatchmaking.GetLobbyMemberData(lobby, memberId, SteamConfig.MemberKeySeat));
                _members.Add(new SteamLobbyMember(memberId.m_SteamID, name, seat, ready, memberId.m_SteamID == HostSteamId));
            }

            OnMembersChanged?.Invoke(_members);
        }

        private static Dictionary<string, string> ReadLobbyData(CSteamID lobby)
        {
            return new Dictionary<string, string>(4)
            {
                { SteamConfig.KeyMode, SteamMatchmaking.GetLobbyData(lobby, SteamConfig.KeyMode) ?? string.Empty },
                { SteamConfig.KeyVersion, SteamMatchmaking.GetLobbyData(lobby, SteamConfig.KeyVersion) ?? string.Empty },
                { SteamConfig.KeyState, SteamMatchmaking.GetLobbyData(lobby, SteamConfig.KeyState) ?? string.Empty },
                { SteamConfig.KeyHost, SteamMatchmaking.GetLobbyData(lobby, SteamConfig.KeyHost) ?? string.Empty }
            };
        }

        private static void SafeRun(string tag, Action action)
        {
            try { action(); }
            catch (Exception ex) { Debug.LogWarning("[SteamLobby] " + tag + " exception: " + ex.Message); }
        }

        private static bool SafeRunBool(string tag, Func<bool> func)
        {
            try { return func(); }
            catch (Exception ex) { Debug.LogWarning("[SteamLobby] " + tag + " exception: " + ex.Message); return false; }
        }
    }
}
