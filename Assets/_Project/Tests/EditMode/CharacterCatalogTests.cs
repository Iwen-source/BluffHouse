#nullable enable

using System.Linq;
using BluffHouse.Core;
using BluffHouse.Game.Art;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>验证角色目录与独立换装槽位的数据契约。</summary>
    public sealed class CharacterCatalogTests
    {
        /// <summary>验证正式角色目录的七个稳定标识和本地化键。</summary>
        [Test]
        public void Should_ProvideSevenBlenderCharacters_When_CatalogQueried()
        {
            string[] ids = { "wal", "hip", "gry", "rav", "stg", "bdg", "lnx" };
            CollectionAssert.AreEqual(ids, CharacterCatalog.Presets.Select(preset => preset.Id));
            CollectionAssert.AreEqual(ids.Select(id => "char." + id), CharacterCatalog.Presets.Select(preset => preset.DisplayKey));
        }

        /// <summary>验证正式目录仅接受精确标识，不接受预览角色或空值。</summary>
        [Test]
        public void Should_ResolveOfficialCharacter_When_ExactIdIsProvided()
        {
            foreach (CharacterDefinition expected in CharacterCatalog.Presets)
            {
                Assert.IsTrue(CharacterCatalog.TryGetPreset(expected.Id, out CharacterDefinition actual));
                Assert.AreEqual(expected.Id, actual.Id);
                Assert.AreEqual(expected.DisplayKey, actual.DisplayKey);
            }

            Assert.IsFalse(CharacterCatalog.TryGetPreset("WAL", out _));
            Assert.IsFalse(CharacterCatalog.TryGetPreset("velvet_gent", out _));
            Assert.IsFalse(CharacterCatalog.TryGetPreset("", out _));
            Assert.IsFalse(CharacterCatalog.TryGetPreset(null, out _));
        }

        /// <summary>验证正式目录的每个标识都对应可实例化的资产，并且 WAL 使用正式 Prefab。</summary>
        [Test]
        public void Should_ResolveAllOfficialPrefabs_When_RegistryAssetIsLoaded()
        {
            const string root = "Assets/_Project/";
            CharacterRegistry registry = AssetDatabase.LoadAssetAtPath<CharacterRegistry>(root + "Settings/CharacterRegistry.asset");
            Assert.IsNotNull(registry);
            foreach (CharacterDefinition character in CharacterCatalog.Presets)
                Assert.IsNotNull(registry.GetPrefab(character.Id), character.Id);

            GameObject wal = AssetDatabase.LoadAssetAtPath<GameObject>(root + "Art/Characters/CH01_WAL/PF_CH01_WAL.prefab");
            Assert.IsNotNull(wal);
            Assert.AreSame(wal, registry.GetPrefab(CharacterCatalog.WalId));
            Assert.IsNull(registry.GetPrefab("unknown"));
        }

        /// <summary>验证六个角色的标识、体型、主色、剪影和默认装配各有辨识度。</summary>
        [Test]
        public void Should_ProvideSixDistinctPresets_When_CatalogQueried()
        {
            var presets = ProceduralCharacterCatalog.Presets;
            Assert.AreEqual(6, presets.Count);
            Assert.AreEqual(6, presets.Select(p => p.Id).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.Body.Height).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.Body.ShoulderWidth / p.Body.Height).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.PrimaryColor).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.Body.SilhouetteTag).Distinct().Count());
            Assert.AreEqual(6, presets.Select(p => p.DefaultLoadout).Distinct().Count());
            Assert.IsTrue(presets.All(p => ProceduralCharacterCatalog.IsValidLoadout(p.DefaultLoadout)));
        }

        /// <summary>验证四个槽位都提供至少两种可见变体。</summary>
        [Test]
        public void Should_HaveAtLeastTwoVariantsPerSlot_When_EnumeratingLoadoutSlots()
        {
            Assert.GreaterOrEqual(ProceduralCharacterCatalog.GetAvailableVariants<HatVariant>().Count(v => v != HatVariant.None), 2);
            Assert.GreaterOrEqual(ProceduralCharacterCatalog.GetAvailableVariants<WingVariant>().Count(v => v != WingVariant.None), 2);
            Assert.GreaterOrEqual(ProceduralCharacterCatalog.GetAvailableVariants<EyeVariant>().Count, 2);
            Assert.GreaterOrEqual(ProceduralCharacterCatalog.GetAvailableVariants<TopVariant>().Count, 2);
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
            Assert.IsTrue(ProceduralCharacterCatalog.IsValidLoadout(combined));
            Assert.IsFalse(ProceduralCharacterCatalog.IsValidLoadout(combined.WithHat((HatVariant)999)));
        }

        /// <summary>验证目录使用精确标识查找，且安全拒绝空标识或未知标识。</summary>
        [Test]
        public void Should_ResolvePresetById_When_ValidIdProvided()
        {
            foreach (CharacterPreset expected in ProceduralCharacterCatalog.Presets)
            {
                Assert.IsTrue(ProceduralCharacterCatalog.TryGetPreset(expected.Id, out CharacterPreset preset));
                Assert.AreEqual(expected, preset);
            }

            Assert.IsFalse(ProceduralCharacterCatalog.TryGetPreset("unknown", out _));
            Assert.IsFalse(ProceduralCharacterCatalog.TryGetPreset("", out _));
            Assert.IsFalse(ProceduralCharacterCatalog.TryGetPreset(null, out _));
        }
    }
}
