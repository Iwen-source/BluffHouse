#nullable enable

using System;
using BluffHouse.Core;
using UnityEngine;

namespace BluffHouse.Game.Art
{
    /// <summary>以程序化网格呈现角色体型和四个可独立替换的换装槽位。</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class CharacterAvatarView : MonoBehaviour
    {
        [SerializeField] private string _presetId = string.Empty;
        [SerializeField] private HatVariant _hat;
        [SerializeField] private WingVariant _wing;
        [SerializeField] private EyeVariant _eye;
        [SerializeField] private TopVariant _top;

        private CharacterPreset _preset;
        private StylizedCharacterMeshFactory? _factory;
        private Transform? _geometry;
        private Transform? _hatPart;
        private Transform? _wingPart;
        private Transform? _eyePart;
        private Transform? _topPart;

        /// <summary>应用指定体型、调色及槽位组合，替换当前角色的完整表现。</summary>
        public void Apply(CharacterPreset preset, CharacterLoadout loadout)
        {
            if (string.IsNullOrEmpty(preset.Id) || preset.Body.Height <= 0f)
                throw new ArgumentException("需要包含有效标识和体型的角色预设。", nameof(preset));
            ValidateLoadout(loadout);

            ClearVisuals();
            _preset = preset;
            _presetId = preset.Id;
            RememberLoadout(loadout);
            if (isActiveAndEnabled) BuildVisuals(loadout);
        }

        /// <summary>按需替换已变更的槽位，保留其它槽位和当前体型。</summary>
        public void ApplyLoadout(CharacterLoadout loadout)
        {
            ValidateLoadout(loadout);
            if (string.IsNullOrEmpty(_preset.Id) && !ProceduralCharacterCatalog.TryGetPreset(_presetId, out _preset))
                throw new InvalidOperationException("应用换装前需要先应用角色预设。");

            if (_factory != null)
            {
                if (_hat != loadout.Hat) _factory.BuildHat(ReplacePart(ref _hatPart, "Hat"), loadout.Hat);
                if (_wing != loadout.Wing) _factory.BuildWings(ReplacePart(ref _wingPart, "Wings"), loadout.Wing);
                if (_eye != loadout.Eye) _factory.BuildEyes(ReplacePart(ref _eyePart, "Eyes"), loadout.Eye);
                if (_top != loadout.Top) _factory.BuildTop(ReplacePart(ref _topPart, "Top"), loadout.Top);
            }
            else if (isActiveAndEnabled)
            {
                BuildVisuals(loadout);
            }

            RememberLoadout(loadout);
        }

        private void OnEnable()
        {
            if (string.IsNullOrEmpty(_preset.Id) && !ProceduralCharacterCatalog.TryGetPreset(_presetId, out _preset)) return;
            CharacterLoadout loadout = new CharacterLoadout(_hat, _wing, _eye, _top);
            if (!ProceduralCharacterCatalog.IsValidLoadout(loadout))
            {
                loadout = _preset.DefaultLoadout;
                RememberLoadout(loadout);
            }

            BuildVisuals(loadout);
        }

        private void OnDisable() => ClearVisuals();

        private void BuildVisuals(CharacterLoadout loadout)
        {
            _factory = new StylizedCharacterMeshFactory(_preset);
            try
            {
                _geometry = CreatePart(transform, "Generated Appearance");
                _factory.BuildBody(CreatePart(_geometry, "Body"));
                _factory.BuildHat(ReplacePart(ref _hatPart, "Hat"), loadout.Hat);
                _factory.BuildWings(ReplacePart(ref _wingPart, "Wings"), loadout.Wing);
                _factory.BuildEyes(ReplacePart(ref _eyePart, "Eyes"), loadout.Eye);
                _factory.BuildTop(ReplacePart(ref _topPart, "Top"), loadout.Top);
            }
            catch
            {
                ClearVisuals();
                throw;
            }
        }

        private Transform ReplacePart(ref Transform? part, string name)
        {
            DestroyPart(part);
            part = CreatePart(_geometry!, name);
            return part;
        }

        private static Transform CreatePart(Transform parent, string name)
        {
            GameObject part = new GameObject(name) { hideFlags = HideFlags.DontSave };
            part.transform.SetParent(parent, false);
            return part.transform;
        }

        private static void DestroyPart(Transform? part)
        {
            if (part == null) return;
            part.gameObject.SetActive(false);
            StylizedCharacterMeshFactory.Destroy(part.gameObject);
        }

        private void ClearVisuals()
        {
            DestroyPart(_geometry);
            _geometry = _hatPart = _wingPart = _eyePart = _topPart = null;
            _factory?.Release();
            _factory = null;
        }

        private void RememberLoadout(CharacterLoadout loadout)
        {
            _hat = loadout.Hat;
            _wing = loadout.Wing;
            _eye = loadout.Eye;
            _top = loadout.Top;
        }

        private static void ValidateLoadout(CharacterLoadout loadout)
        {
            if (!ProceduralCharacterCatalog.IsValidLoadout(loadout))
                throw new ArgumentOutOfRangeException(nameof(loadout), "换装组合包含未声明的槽位样式。");
        }
    }
}
