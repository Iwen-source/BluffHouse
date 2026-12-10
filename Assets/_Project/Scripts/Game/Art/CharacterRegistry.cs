#nullable enable

using System;
using UnityEngine;

namespace BluffHouse.Game.Art
{
    /// <summary>将正式角色标识映射到用于席位表现的 Prefab。</summary>
    [CreateAssetMenu(menuName = "BluffHouse/Character Registry")]
    public sealed class CharacterRegistry : ScriptableObject
    {
        [Serializable]
        private sealed class Entry
        {
            [SerializeField] private string _characterId = "";
            [SerializeField] private GameObject? _prefab = null;

            internal string CharacterId => _characterId;
            internal GameObject? Prefab => _prefab;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        /// <summary>读取指定标识的 Prefab。未知标识或缺失引用返回 null。</summary>
        public GameObject? GetPrefab(string? characterId)
        {
            foreach (Entry entry in _entries)
            {
                if (string.Equals(entry.CharacterId, characterId, StringComparison.Ordinal)) return entry.Prefab;
            }

            return null;
        }
    }
}
