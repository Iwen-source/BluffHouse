#nullable enable

using System;
using BluffHouse.Core;
using BluffHouse.Game.Art;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BluffHouse.Tools
{
    internal static class TableCharacterBuilder
    {
        internal const string RegistryPath = "Assets/_Project/Settings/CharacterRegistry.asset";

        internal static void BindWal(TableController controller, SeatView[] seats)
        {
            var registry = AssetDatabase.LoadAssetAtPath<CharacterRegistry>(RegistryPath);
            if (registry == null || registry.GetPrefab(CharacterCatalog.WalId) == null ||
                !CharacterCatalog.TryGetPreset(CharacterCatalog.WalId, out CharacterDefinition wal))
                throw new InvalidOperationException("找不到牌桌角色 Registry 或 WAL Prefab");

            const int oppositeSeat = 2;
            SeatView previous = seats[oppositeSeat];
            if (previous.CharacterId != CharacterCatalog.WalId)
            {
                Transform anchor = new GameObject("Seat_2_WAL").transform;
                anchor.SetParent(previous.transform.parent, false);
                anchor.SetPositionAndRotation(previous.transform.position, previous.transform.rotation);
                anchor.SetSiblingIndex(previous.transform.GetSiblingIndex());
                Transform playOrigin = new GameObject("PlayOrigin").transform;
                playOrigin.SetParent(anchor, false);
                playOrigin.position = previous.PlayOriginWorldPos;
                SeatView seat = anchor.gameObject.AddComponent<SeatView>();
                seat.Configure(oppositeSeat, wal.DisplayKey, null, null, playOrigin, wal.Id);
                seats[oppositeSeat] = seat;
                Object.DestroyImmediate(previous.gameObject);
            }

            var serialized = new SerializedObject(controller);
            serialized.FindProperty("_characterRegistry").objectReferenceValue = registry;
            SerializedProperty views = serialized.FindProperty("_seatViews");
            views.arraySize = seats.Length;
            for (int i = 0; i < seats.Length; i++)
                views.GetArrayElementAtIndex(i).objectReferenceValue = seats[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
