#nullable enable

using System;
using Steamworks;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam 成就同步封装：将本地解锁的 8 个成就同步到 Steamworks（无 Steam 或异常时静默降级）。</summary>
    public static class SteamAchievementSync
    {
        /// <summary>向 Steam 服务端标记指定成就为已解锁并提交存储。</summary>
        public static bool TrySyncUnlock(string apiName)
        {
            if (!SteamService.IsSteamAvailable || string.IsNullOrWhiteSpace(apiName)) return false;
            try
            {
                if (SteamUserStats.GetAchievement(apiName, out bool already) && already)
                {
                    return true;
                }

                if (!SteamUserStats.SetAchievement(apiName))
                {
                    return false;
                }

                return SteamUserStats.StoreStats();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamAchievement] Sync failed silently: " + ex.Message);
                return false;
            }
        }
    }
}
