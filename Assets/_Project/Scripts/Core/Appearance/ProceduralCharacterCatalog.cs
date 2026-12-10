#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>提供独立预览角色的稳定顺序、默认外观与槽位校验。</summary>
    public static class ProceduralCharacterCatalog
    {
        /// <summary>按预览和截图顺序排列的六个角色。</summary>
        public static IReadOnlyList<CharacterPreset> Presets { get; } = Array.AsReadOnly(new[]
        {
            new CharacterPreset("velvet_gent", "char.preview.velvet_gent",
                new ColorRgba(0.12f, 0.48f, 0.45f), new ColorRgba(0.83f, 0.64f, 0.34f), new ColorRgba(0.36f, 0.96f, 0.76f),
                new CharacterBodySpec(2.12f, 0.54f, 0.35f, 0.89f, "tall_slim"),
                new CharacterLoadout(HatVariant.TopHat, WingVariant.None, EyeVariant.Monocle, TopVariant.TrenchCoat)),
            new CharacterPreset("amber_barkeep", "char.preview.amber_barkeep",
                new ColorRgba(0.78f, 0.33f, 0.13f), new ColorRgba(0.97f, 0.75f, 0.47f), new ColorRgba(0.96f, 0.84f, 0.48f),
                new CharacterBodySpec(1.53f, 0.78f, 0.56f, 1.13f, "short_round"),
                new CharacterLoadout(HatVariant.Cap, WingVariant.None, EyeVariant.RoundGlow, TopVariant.Vest)),
            new CharacterPreset("cobalt_guard", "char.preview.cobalt_guard",
                new ColorRgba(0.17f, 0.37f, 0.73f), new ColorRgba(0.51f, 0.72f, 0.89f), new ColorRgba(1.0f, 0.42f, 0.26f),
                new CharacterBodySpec(1.94f, 0.96f, 0.58f, 0.96f, "wide_armored"),
                new CharacterLoadout(HatVariant.None, WingVariant.MechanicalWings, EyeVariant.VisorGlow, TopVariant.Vest)),
            new CharacterPreset("orchid_ace", "char.preview.orchid_ace",
                new ColorRgba(0.83f, 0.25f, 0.42f), new ColorRgba(0.95f, 0.78f, 0.78f), new ColorRgba(0.54f, 0.87f, 1.0f),
                new CharacterBodySpec(1.77f, 0.50f, 0.30f, 1.04f, "light_taper"),
                new CharacterLoadout(HatVariant.Beret, WingVariant.AngelWings, EyeVariant.WinkCat, TopVariant.Cape)),
            new CharacterPreset("indigo_magus", "char.preview.indigo_magus",
                new ColorRgba(0.42f, 0.25f, 0.66f), new ColorRgba(0.71f, 0.58f, 0.88f), new ColorRgba(0.95f, 0.42f, 0.93f),
                new CharacterBodySpec(2.02f, 0.66f, 0.40f, 0.79f, "narrow_pointed"),
                new CharacterLoadout(HatVariant.Horns, WingVariant.BatWings, EyeVariant.RoundGlow, TopVariant.Cape)),
            new CharacterPreset("brass_automaton", "char.preview.brass_automaton",
                new ColorRgba(0.45f, 0.58f, 0.21f), new ColorRgba(0.89f, 0.78f, 0.44f), new ColorRgba(0.68f, 1.0f, 0.36f),
                new CharacterBodySpec(1.66f, 0.68f, 0.47f, 1.27f, "large_head"),
                new CharacterLoadout(HatVariant.Crown, WingVariant.MechanicalWings, EyeVariant.Monocle, TopVariant.Hoodie))
        });

        /// <summary>根据区分大小写的稳定标识查找预设。</summary>
        public static bool TryGetPreset(string? id, out CharacterPreset preset)
        {
            foreach (CharacterPreset candidate in Presets)
            {
                if (!string.Equals(candidate.Id, id, StringComparison.Ordinal)) continue;
                preset = candidate;
                return true;
            }

            preset = default;
            return false;
        }

        /// <summary>列出指定槽位枚举声明的全部合法变体。</summary>
        public static IReadOnlyList<TVariant> GetAvailableVariants<TVariant>() where TVariant : struct, Enum =>
            Array.AsReadOnly((TVariant[])Enum.GetValues(typeof(TVariant)));

        /// <summary>确认装配中的每个槽位均使用已声明的样式。</summary>
        public static bool IsValidLoadout(CharacterLoadout loadout) =>
            Enum.IsDefined(typeof(HatVariant), loadout.Hat) && Enum.IsDefined(typeof(WingVariant), loadout.Wing) &&
            Enum.IsDefined(typeof(EyeVariant), loadout.Eye) && Enum.IsDefined(typeof(TopVariant), loadout.Top);
    }
}
