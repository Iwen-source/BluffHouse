#nullable enable

using System.Linq;
using BluffHouse.Core;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>验证角色目录与独立换装槽位的数据契约。</summary>
    public sealed class CharacterCatalogTests
    {
        /// <summary>验证六个角色的标识、体型、主色、剪影和默认装配各有辨识度。</summary>
        [Test]
        public void Should_ProvideSixDistinctPresets_When_CatalogQueried()
        {
            var presets = CharacterCatalog.Presets;
            Assert.AreEqual(6, presets.Count);
            Assert.AreEqual(6, presets.Select(p => p.Id).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.Body.Height).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.Body.ShoulderWidth / p.Body.Height).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.PrimaryColor).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.Body.SilhouetteTag).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.DefaultLoadout).Distinct().Count());
            Assert.IsTrue(presets.All(p => CharacterCatalog.IsValidLoadout(p.DefaultLoadout)));
        }

        /// <summary>验证四个槽位都提供至少两种可见变体。</summary>
        [Test]
        public void Should_HaveAtLeastTwoVariantsPerSlot_When_EnumeratingLoadoutSlots()
        {
            Assert.GreaterOrEqual(CharacterCatalog.GetAvailableVariants<HatVariant>().Count(v => v != HatVariant.None), 2);
            Assert.GreaterOrEqual(CharacterCatalog.GetAvailableVariants<WingVariant>().Count(v => v != WingVariant.None), 2);
            Assert.GreaterOrEqual(CharacterCatalog.GetAvailableVariants<EyeVariant>().Count, 2);
            Assert.GreaterOrEqual(CharacterCatalog.GetAvailableVariants<TopVariant>().Count, 2);
        }

        /// <summary>验证每次更新只改变目标槽位，并支持独立组合及校验。</summary>
        [Test]
        public void Should_AllowArbitrarySlotCombination_When_UpdatingLoadout()
        {
            CharacterLoadout initial = new CharacterLoadout(HatVariant.None, WingVariant.None, EyeVariant.RoundGlow, TopVariant.Vest);
            Assert.AreEqual(new CharacterLoadout(HatVariant.Crown, WingVariant.None, EyeVariant.RoundGlow, TopVariant.Vest), initial.WithHat(HatVariant.Crown));
            Assert.AreEqual(new CharacterLoadout(HatVariant.None, WingVariant.BatWings, EyeVariant.RoundGlow, TopVariant.Vest), initial.WithWing(WingVariant.BatWings));
            Assert.AreEqual(new CharacterLoadout(HatVariant.None, WingVariant.None, EyeVariant.Monocle, TopVariant.Vest), initial.WithEye(EyeVariant.Monocle));
            Assert.AreEqual(new CharacterLoadout(HatVariant.None, WingVariant.None, EyeVariant.RoundGlow, TopVariant.Hoodie), initial.WithTop(TopVariant.Hoodie));

            CharacterLoadout combined = initial.WithHat(HatVariant.Crown).WithWing(WingVariant.BatWings)
                .WithEye(EyeVariant.Monocle).WithTop(TopVariant.Hoodie);
            Assert.AreEqual(new CharacterLoadout(HatVariant.Crown, WingVariant.BatWings, EyeVariant.Monocle, TopVariant.Hoodie), combined);
            Assert.IsTrue(CharacterCatalog.IsValidLoadout(combined));
            Assert.IsFalse(CharacterCatalog.IsValidLoadout(combined.WithHat((HatVariant)999)));
        }

        /// <summary>验证目录使用精确标识查找，且安全拒绝空标识或未知标识。</summary>
        [Test]
        public void Should_ResolvePresetById_When_ValidIdProvided()
        {
            foreach (CharacterPreset expected in CharacterCatalog.Presets)
            {
                Assert.IsTrue(CharacterCatalog.TryGetPreset(expected.Id, out CharacterPreset preset));
                Assert.AreEqual(expected, preset);
            }

            Assert.IsFalse(CharacterCatalog.TryGetPreset("unknown", out _));
            Assert.IsFalse(CharacterCatalog.TryGetPreset("", out _));
            Assert.IsFalse(CharacterCatalog.TryGetPreset(null, out _));
        }
    }
}
