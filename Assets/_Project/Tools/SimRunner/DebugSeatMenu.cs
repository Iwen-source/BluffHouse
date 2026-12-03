#nullable enable

using BluffHouse.Game.Table;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>编辑器强制本机席位调试菜单（BluffHouse/Debug/Force Seat 0..3，仅 Editor 生效，正式包忽略）。</summary>
    public static class DebugSeatMenu
    {
        private const string MenuBase = "BluffHouse/Debug/";

        [MenuItem(MenuBase + "Force Seat 0")]
        private static void ForceSeat0() => SetForcedSeat(0);

        [MenuItem(MenuBase + "Force Seat 0", true)]
        private static bool ValidateForceSeat0() => CheckMenu(MenuBase + "Force Seat 0", 0);

        [MenuItem(MenuBase + "Force Seat 1")]
        private static void ForceSeat1() => SetForcedSeat(1);

        [MenuItem(MenuBase + "Force Seat 1", true)]
        private static bool ValidateForceSeat1() => CheckMenu(MenuBase + "Force Seat 1", 1);

        [MenuItem(MenuBase + "Force Seat 2")]
        private static void ForceSeat2() => SetForcedSeat(2);

        [MenuItem(MenuBase + "Force Seat 2", true)]
        private static bool ValidateForceSeat2() => CheckMenu(MenuBase + "Force Seat 2", 2);

        [MenuItem(MenuBase + "Force Seat 3")]
        private static void ForceSeat3() => SetForcedSeat(3);

        [MenuItem(MenuBase + "Force Seat 3", true)]
        private static bool ValidateForceSeat3() => CheckMenu(MenuBase + "Force Seat 3", 3);

        [MenuItem(MenuBase + "Clear Forced Seat")]
        private static void ClearForcedSeat()
        {
            EditorPrefs.DeleteKey(DebugSeatOverride.EditorPrefKey);
            if (Application.isPlaying && TableController.Active != null)
            {
                TableController.Active.ApplyLocalSeatPerspective(0);
            }

            Debug.Log("[DebugSeatMenu] Cleared forced local seat.");
        }

        private static void SetForcedSeat(int seat)
        {
            EditorPrefs.SetInt(DebugSeatOverride.EditorPrefKey, seat);
            if (Application.isPlaying && TableController.Active != null)
            {
                TableController.Active.ApplyLocalSeatPerspective(seat);
            }

            Debug.Log($"[DebugSeatMenu] Forced local seat = {seat}");
        }

        private static bool CheckMenu(string path, int seat)
        {
            Menu.SetChecked(path, EditorPrefs.GetInt(DebugSeatOverride.EditorPrefKey, -1) == seat);
            return true;
        }
    }
}
