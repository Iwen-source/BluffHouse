#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>正式角色的稳定标识和显示名本地化键。</summary>
    public readonly struct CharacterDefinition
    {
        internal CharacterDefinition(string id)
        {
            Id = id;
            DisplayKey = "char." + id;
        }

        /// <summary>用于目录和座位绑定的稳定角色标识。</summary>
        public string Id { get; }

        /// <summary>角色显示名的本地化键。</summary>
        public string DisplayKey { get; }
    }

    /// <summary>定义牌桌正式角色及其稳定顺序。</summary>
    public static class CharacterCatalog
    {
        /// <summary>海象的稳定标识。</summary>
        public const string WalId = "wal";

        /// <summary>按美术角色编号排列的七款正式角色。</summary>
        public static IReadOnlyList<CharacterDefinition> Presets { get; } = Array.AsReadOnly(new[]
        {
            new CharacterDefinition(WalId),
            new CharacterDefinition("hip"),
            new CharacterDefinition("gry"),
            new CharacterDefinition("rav"),
            new CharacterDefinition("stg"),
            new CharacterDefinition("bdg"),
            new CharacterDefinition("lnx")
        });

        /// <summary>根据区分大小写的标识读取正式角色定义。</summary>
        public static bool TryGetPreset(string? id, out CharacterDefinition preset)
        {
            foreach (CharacterDefinition candidate in Presets)
            {
                if (!string.Equals(candidate.Id, id, StringComparison.Ordinal)) continue;
                preset = candidate;
                return true;
            }

            preset = default;
            return false;
        }
    }
}
