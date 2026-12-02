#nullable enable

using System;
using Steamworks;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam Rich Presence 封装：将大厅连接串写入好友状态，支持好友列表一键加入。</summary>
    public static class SteamPresence
    {
        /// <summary>设置主菜单状态的 Rich Presence。</summary>
        public static void SetInMenu()
        {
            if (!SteamService.IsSteamAvailable) return;
            TryRun(() =>
            {
                SteamFriends.ClearRichPresence();
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyDisplay, SteamConfig.PresenceDisplayMenu);
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyStatus, "menu");
            });
        }

        /// <summary>设置大厅等待状态并写入可加入的 +connect_lobby 连接串。</summary>
        /// <param name="lobbyId">当前 Steam 大厅 64 位 ID。</param>
        /// <param name="memberCount">当前大厅成员人数。</param>
        public static void SetInLobby(ulong lobbyId, int memberCount)
        {
            if (!SteamService.IsSteamAvailable || lobbyId == 0UL) return;
            TryRun(() =>
            {
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyDisplay, SteamConfig.PresenceDisplayLobby);
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyConnect, SteamConfig.BuildConnectString(lobbyId));
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyStatus, "lobby:" + memberCount + "/" + SteamConfig.MaxLobbyMembers);
            });
        }

        /// <summary>设置对局进行中状态并移除可加入连接串（防止中途加入）。</summary>
        public static void SetInMatch()
        {
            if (!SteamService.IsSteamAvailable) return;
            TryRun(() =>
            {
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyDisplay, SteamConfig.PresenceDisplayMatch);
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyConnect, string.Empty);
                SteamFriends.SetRichPresence(SteamConfig.PresenceKeyStatus, "playing");
            });
        }

        /// <summary>清空本机 Steam Rich Presence 数据。</summary>
        public static void Clear()
        {
            if (!SteamService.IsSteamAvailable) return;
            TryRun(SteamFriends.ClearRichPresence);
        }

        private static void TryRun(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamPresence] RichPresence update failed: " + ex.Message);
            }
        }
    }
}
