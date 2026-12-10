#nullable enable

using System;
using UnityEngine;

namespace BluffHouse.Game.Art
{
    /// <summary>通过角色蒙皮网格的形态键表现自动眨眼、挑眉、微笑和说话口型。</summary>
    [DisallowMultipleComponent]
    public sealed class CharacterExpressionDriver : MonoBehaviour
    {
        private const float BlinkDuration = 0.16f;
        private static readonly string[] ShapeNames =
        {
            "SK_Blink_L", "SK_Blink_R", "SK_BrowRaise_L", "SK_BrowRaise_R",
            "SK_Smile", "SK_Viseme_AA", "SK_Viseme_EE", "SK_Viseme_OO"
        };

        [SerializeField] private SkinnedMeshRenderer? _face;
        [SerializeField] private bool _automaticBlink = true;

        private readonly int[] _indices = new int[ShapeNames.Length];
        private Mesh? _mappedMesh;
        private float _nextBlink;
        private float _blinkStart = -1f;

        /// <summary>绑定包含表情形态键的蒙皮网格，并刷新形态键索引。</summary>
        public void Bind(SkinnedMeshRenderer face)
        {
            _face = face;
            _mappedMesh = null;
            ResolveIndices();
        }

        /// <summary>立即设置双眼闭合程度。参数按 0 到 1 解释。</summary>
        public void SetBlink(float left, float right)
        {
            SetWeight(0, left);
            SetWeight(1, right);
        }

        /// <summary>设置左右眉毛的上挑程度。参数按 0 到 1 解释。</summary>
        public void SetBrows(float left, float right)
        {
            SetWeight(2, left);
            SetWeight(3, right);
        }

        /// <summary>设置微笑程度。参数按 0 到 1 解释。</summary>
        public void SetSmile(float value) => SetWeight(4, value);

        /// <summary>设置 AA、EE、OO 的说话口型。各参数按 0 到 1 解释。</summary>
        public void SetVisemes(float aa, float ee, float oo)
        {
            SetWeight(5, aa);
            SetWeight(6, ee);
            SetWeight(7, oo);
        }

        /// <summary>开启或关闭随机自动眨眼。关闭时恢复睁眼。</summary>
        public void SetAutomaticBlink(bool enabled)
        {
            _automaticBlink = enabled;
            ScheduleBlink();
            if (!enabled) SetBlink(0f, 0f);
        }

        /// <summary>返回一次眨眼在归一化时间下的闭合程度。闭合快于睁开。</summary>
        public static float BlinkAmount(float progress)
        {
            float t = Unit(progress);
            const float closedAt = 0.38f;
            return t < closedAt
                ? Mathf.SmoothStep(0f, 1f, t / closedAt)
                : Mathf.SmoothStep(1f, 0f, (t - closedAt) / (1f - closedAt));
        }

        private void OnEnable() => ScheduleBlink();

        private void Update()
        {
            if (!_automaticBlink) return;
            if (_blinkStart < 0f)
            {
                if (Time.time < _nextBlink) return;
                _blinkStart = Time.time;
            }

            float elapsed = Time.time - _blinkStart;
            float amount = BlinkAmount(elapsed / BlinkDuration);
            SetBlink(amount, amount);
            if (elapsed >= BlinkDuration) ScheduleBlink();
        }

        private void ScheduleBlink()
        {
            _nextBlink = Time.time + UnityEngine.Random.Range(2.3f, 5.6f);
            _blinkStart = -1f;
        }

        private static float Unit(float value) => float.IsNaN(value) ? 0f : Mathf.Clamp01(value);

        private void SetWeight(int slot, float value)
        {
            if (_face == null || _face.sharedMesh == null) return;
            if (_mappedMesh != _face.sharedMesh) ResolveIndices();
            int index = _indices[slot];
            if (index >= 0) _face.SetBlendShapeWeight(index, Unit(value) * 100f);
        }

        private void ResolveIndices()
        {
            _mappedMesh = _face == null ? null : _face.sharedMesh;
            for (int i = 0; i < _indices.Length; i++) _indices[i] = -1;
            if (_mappedMesh == null) return;

            for (int i = 0; i < _mappedMesh.blendShapeCount; i++)
            {
                string importedName = _mappedMesh.GetBlendShapeName(i);
                for (int slot = 0; slot < ShapeNames.Length; slot++)
                {
                    string name = ShapeNames[slot];
                    if (importedName == name || importedName.EndsWith("." + name, StringComparison.Ordinal))
                        _indices[slot] = i;
                }
            }
        }
    }
}
