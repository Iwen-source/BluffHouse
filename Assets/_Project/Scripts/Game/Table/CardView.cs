#nullable enable

using System.Collections;
using UnityEngine;

namespace BluffHouse.Game.Table
{
    /// <summary>单张 3D 扑克牌视图（1.2mm 厚度）：通过 2048x2048 图集渲染牌面/牌背，支持发牌、选牌、出牌与 180° 翻牌动画。</summary>
    public sealed class CardView : MonoBehaviour
    {
        /// <summary>图集中牌背所在的索引。</summary>
        public const int BackAtlasIndex = 52;
        /// <summary>卡牌物理宽度（米）。</summary>
        public const float CardWidth = 0.068f;
        /// <summary>卡牌物理高度（米）。</summary>
        public const float CardHeight = 0.096f;
        /// <summary>卡牌物理厚度（1.2mm）。</summary>
        public const float CardThickness = 0.0012f;
        /// <summary>牌背朝上（+Y）扣放桌面时的局部旋转；绕局部 Y 轴翻 180° 后正面朝上且字朝玩家。</summary>
        public static readonly Quaternion TableFaceDownRotation = Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 180f, 0f);

        private const int AtlasColumns = 8;
        private const float CellWidthNorm = 256f / 2048f;
        private const float CellHeightNorm = 292f / 2048f;
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");

        [SerializeField] private MeshRenderer? _faceRenderer;
        [SerializeField] private MeshRenderer? _backRenderer;
        [SerializeField] private AnimationCurve _easeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private MaterialPropertyBlock? _mpb;
        private Coroutine? _activeMotion;
        private int _cardId = -1;
        private bool _showingFace;

        /// <summary>当前绑定的牌 Id（0..51；未知暗牌为 -1）。</summary>
        public int CardId => _cardId;

        /// <summary>当前是否正面朝上显示真实牌面。</summary>
        public bool IsShowingFace => _showingFace;

        /// <summary>初始化卡牌双面网格引用与共享图集材质（背面永久锁定第 52 格牌背）。</summary>
        public void Configure(MeshRenderer faceRenderer, Material sharedAtlasMaterial, MeshRenderer? backRenderer = null)
        {
            _faceRenderer = faceRenderer;
            _backRenderer = backRenderer;
            if (_faceRenderer != null && sharedAtlasMaterial != null)
            {
                _faceRenderer.sharedMaterial = sharedAtlasMaterial;
            }

            if (_backRenderer != null && sharedAtlasMaterial != null)
            {
                _backRenderer.sharedMaterial = sharedAtlasMaterial;
                ApplyAtlasIndex(_backRenderer, BackAtlasIndex);
            }

            ApplyAtlasIndex(_faceRenderer, BackAtlasIndex);
        }

        /// <summary>绑定卡牌 Id 并决定正面显示真实牌面或牌背（背面始终锁定牌背）。</summary>
        public void Bind(int cardId, bool showFace)
        {
            _cardId = cardId;
            _showingFace = showFace && cardId >= 0 && cardId < 52;
            ApplyAtlasIndex(_faceRenderer, _showingFace ? _cardId : BackAtlasIndex);
        }

        /// <summary>平滑移动到目标局部位置与旋转（原生协程 + AnimationCurve）。</summary>
        public Coroutine AnimateLocalTo(Vector3 targetPos, Quaternion targetRot, float duration)
        {
            if (_activeMotion != null) StopCoroutine(_activeMotion);
            _activeMotion = StartCoroutine(CoMoveLocal(targetPos, targetRot, duration));
            return _activeMotion;
        }

        /// <summary>沿世界坐标抛物线飞向目标点（用于发牌 0.45s 与出牌 0.35s）。</summary>
        public Coroutine AnimateWorldArcTo(Vector3 targetWorldPos, Quaternion targetWorldRot, float duration, float arcHeight)
        {
            if (_activeMotion != null) StopCoroutine(_activeMotion);
            _activeMotion = StartCoroutine(CoMoveWorldArc(targetWorldPos, targetWorldRot, duration, arcHeight));
            return _activeMotion;
        }

        /// <summary>翻牌动画（0.35s 绕 Y 轴旋转 180°，过半瞬间切换为真实牌面）。</summary>
        public Coroutine AnimateFlipToFace(int revealCardId, float duration = 0.35f)
        {
            if (_activeMotion != null) StopCoroutine(_activeMotion);
            _cardId = revealCardId;
            _activeMotion = StartCoroutine(CoFlipReveal(revealCardId, duration));
            return _activeMotion;
        }

        private void ApplyAtlasIndex(MeshRenderer? targetRenderer, int index)
        {
            if (targetRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            int safeIndex = Mathf.Clamp(index, 0, BackAtlasIndex);
            int col = safeIndex % AtlasColumns;
            int row = safeIndex / AtlasColumns;
            float uOff = col * CellWidthNorm;
            float vOff = 1f - ((row + 1) * CellHeightNorm);
            targetRenderer.GetPropertyBlock(_mpb);
            _mpb.SetVector(BaseMapStId, new Vector4(CellWidthNorm, CellHeightNorm, uOff, vOff));
            targetRenderer.SetPropertyBlock(_mpb);
        }

        private IEnumerator CoMoveLocal(Vector3 targetPos, Quaternion targetRot, float duration)
        {
            Vector3 startPos = transform.localPosition;
            Quaternion startRot = transform.localRotation;
            if (duration <= 0.001f)
            {
                transform.localPosition = targetPos;
                transform.localRotation = targetRot;
                _activeMotion = null;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float k = _easeCurve.Evaluate(Mathf.Clamp01(elapsed / duration));
                transform.localPosition = Vector3.LerpUnclamped(startPos, targetPos, k);
                transform.localRotation = Quaternion.SlerpUnclamped(startRot, targetRot, k);
                yield return null;
            }

            transform.localPosition = targetPos;
            transform.localRotation = targetRot;
            _activeMotion = null;
        }

        private IEnumerator CoMoveWorldArc(Vector3 targetPos, Quaternion targetRot, float duration, float arcHeight)
        {
            Vector3 startPos = transform.position;
            Quaternion startRot = transform.rotation;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float k = _easeCurve.Evaluate(t);
                Vector3 pos = Vector3.Lerp(startPos, targetPos, k);
                pos.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
                transform.position = pos;
                transform.rotation = Quaternion.Slerp(startRot, targetRot, k);
                yield return null;
            }

            transform.position = targetPos;
            transform.rotation = targetRot;
            _activeMotion = null;
        }

        private IEnumerator CoFlipReveal(int revealCardId, float duration)
        {
            Quaternion startRot = transform.localRotation;
            Quaternion midRot = startRot * Quaternion.Euler(0f, 90f, 0f);
            Quaternion endRot = startRot * Quaternion.Euler(0f, 180f, 0f);
            Vector3 basePos = transform.localPosition;
            float half = Mathf.Max(0.05f, duration * 0.5f);

            float elapsed = 0f;
            while (elapsed < half)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / half);
                transform.localRotation = Quaternion.Slerp(startRot, midRot, t);
                transform.localPosition = basePos + (Vector3.up * (0.045f * t));
                yield return null;
            }

            _showingFace = revealCardId >= 0 && revealCardId < 52;
            ApplyAtlasIndex(_faceRenderer, _showingFace ? revealCardId : BackAtlasIndex);

            elapsed = 0f;
            while (elapsed < half)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / half);
                transform.localRotation = Quaternion.Slerp(midRot, endRot, t);
                transform.localPosition = basePos + (Vector3.up * (0.045f * (1f - t)));
                yield return null;
            }

            transform.localPosition = basePos;
            transform.localRotation = endRot;
            _activeMotion = null;
        }
    }
}
