#nullable enable

using System.Collections;
using BluffHouse.Core;
using BluffHouse.Game.Art;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Game.Table
{
    /// <summary>单个牌桌席位的半身角色表现：支持呼吸/看牌/环顾三种待机动画、出局倒伏动画与胜者起身庆祝。</summary>
    public sealed class SeatView : MonoBehaviour
    {
        private enum IdlePattern { Breathe = 0, PeekCards = 1, LookAround = 2 }

        [SerializeField] private int _seatIndex;
        [SerializeField] private string _characterId = "";
        [SerializeField] private string _characterLocKey = "char.bartender";
        [SerializeField] private Transform? _torsoPivot;
        [SerializeField] private Transform? _headPivot;
        [SerializeField] private Transform? _playOrigin;

        private Vector3 _baseTorsoLocalPos;
        private Quaternion _baseTorsoLocalRot = Quaternion.identity;
        private Quaternion _baseHeadLocalRot = Quaternion.identity;
        private IdlePattern _idlePattern = IdlePattern.Breathe;
        private float _patternTimer;
        private float _phaseSeed;
        private bool _isAlive = true;
        private bool _isWinner;
        private bool _poseCaptured;
        private bool _isVisible = true;
        private CharacterExpressionDriver? _expression;
        private (Renderer Renderer, bool Enabled, ShadowCastingMode Shadow)[]? _rendererStates;

        /// <summary>该视图绑定的逻辑座位号（0..3）。</summary>
        public int SeatIndex => _seatIndex;

        /// <summary>该席位配置的正式角色标识。旧占位席位为空。</summary>
        public string CharacterId => _characterId;

        /// <summary>该席位角色名称本地化键。</summary>
        public string CharacterLocKey => _characterLocKey;

        /// <summary>该席位出牌起飞的世界坐标。</summary>
        public Vector3 PlayOriginWorldPos => _playOrigin != null ? _playOrigin.position : transform.position + (Vector3.up * 0.9f);

        /// <summary>配置席位锚点、出牌点与可选的注册角色标识。</summary>
        public void Configure(int seatIndex, string characterLocKey, Transform? torsoPivot, Transform? headPivot,
            Transform playOrigin, string characterId = "")
        {
            _seatIndex = seatIndex;
            _characterId = characterId;
            _characterLocKey = characterLocKey;
            _torsoPivot = torsoPivot;
            _headPivot = headPivot;
            _playOrigin = playOrigin;
            CaptureBasePose();
        }

        internal void MountCharacter(CharacterRegistry? registry)
        {
            if (!CharacterCatalog.TryGetPreset(_characterId, out CharacterDefinition definition)) return;
            GameObject? prefab = registry?.GetPrefab(definition.Id);
            if (prefab == null) return;

            GameObject model = Instantiate(prefab, transform, false);
            _characterLocKey = definition.DisplayKey;

            // 旧占位 Prefab 自带席位组件，只复用其模型和姿态节点。
            SeatView? placeholder = model.GetComponent<SeatView>();
            if (placeholder != null) placeholder.enabled = false;
            _torsoPivot = placeholder?._torsoPivot ?? model.transform;
            _headPivot = placeholder?._headPivot;
            _poseCaptured = false;
            CaptureBasePose();

            uint rimLayer = RenderingLayerMask.GetMask("Tavern Seat Rim");
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.renderingLayerMask |= rimLayer;
            }

            _expression = model.GetComponentInChildren<CharacterExpressionDriver>(true);
        }

        /// <summary>隐藏本机席位的全部渲染器及阴影，恢复时使用各渲染器的原始设置。</summary>
        public void SetLocalPlayerVisible(bool visible)
        {
            if (_isVisible == visible) return;
            if (_rendererStates == null)
            {
                Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
                _rendererStates = new (Renderer, bool, ShadowCastingMode)[renderers.Length];
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    _rendererStates[i] = (renderer, renderer.enabled, renderer.shadowCastingMode);
                }
            }

            foreach (var (renderer, enabled, shadow) in _rendererStates)
            {
                renderer.enabled = visible && enabled;
                renderer.shadowCastingMode = visible ? shadow : ShadowCastingMode.Off;
            }

            _isVisible = visible;
            _expression?.SetAutomaticBlink(visible && _isAlive);
        }

        /// <summary>设置角色存活状态（从存活变为出局时自动触发出局动画）。</summary>
        public void SetAlive(bool alive)
        {
            if (_isAlive == alive) return;
            _isAlive = alive;
            _expression?.SetAutomaticBlink(alive && _isVisible);
            if (!alive)
            {
                StartCoroutine(CoEliminateFall());
            }
            else
            {
                RestoreStandingPose();
            }
        }

        /// <summary>重置为新一局初始坐姿。</summary>
        public void ResetForNewMatch()
        {
            StopAllCoroutines();
            _isAlive = true;
            _isWinner = false;
            _expression?.SetAutomaticBlink(_isVisible);
            RestoreStandingPose();
        }

        /// <summary>结算演出：胜者起身欢呼，其余人低头致意。</summary>
        public void PlaySettlementPose(bool isWinner)
        {
            _isWinner = isWinner;
            if (!_isAlive) return;
            StartCoroutine(CoSettlementPose(isWinner));
        }

        private void Awake()
        {
            _phaseSeed = (_seatIndex * 1.73f) + 0.5f;
            CaptureBasePose();
        }

        private void Update()
        {
            if (!_isAlive || _isWinner || _torsoPivot == null || _headPivot == null) return;

            float t = Time.time + _phaseSeed;
            _patternTimer -= Time.deltaTime;
            if (_patternTimer <= 0f)
            {
                _idlePattern = (IdlePattern)(((int)_idlePattern + 1) % 3);
                _patternTimer = 2.6f + ((_seatIndex + (int)_idlePattern) % 3) * 0.9f;
            }

            // 1. 呼吸微起伏
            float breathe = Mathf.Sin(t * 2.1f) * 0.012f;
            _torsoPivot.localPosition = _baseTorsoLocalPos + (Vector3.up * breathe);

            // 2. 按当前待机段切换头部姿态（呼吸 / 低头看牌 / 左右环顾）
            Quaternion targetHead = _baseHeadLocalRot;
            if (_idlePattern == IdlePattern.PeekCards)
            {
                targetHead = _baseHeadLocalRot * Quaternion.Euler(16f, Mathf.Sin(t * 1.4f) * 6f, 0f);
            }
            else if (_idlePattern == IdlePattern.LookAround)
            {
                targetHead = _baseHeadLocalRot * Quaternion.Euler(2f, Mathf.Sin(t * 1.1f) * 24f, 0f);
            }
            else
            {
                targetHead = _baseHeadLocalRot * Quaternion.Euler(Mathf.Sin(t * 1.5f) * 3f, 0f, 0f);
            }

            _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, targetHead, Time.deltaTime * 4.5f);
        }

        private void CaptureBasePose()
        {
            if (_poseCaptured) return;
            _poseCaptured = true;
            if (_torsoPivot != null)
            {
                _baseTorsoLocalPos = _torsoPivot.localPosition;
                _baseTorsoLocalRot = _torsoPivot.localRotation;
            }

            if (_headPivot != null)
            {
                _baseHeadLocalRot = _headPivot.localRotation;
            }
        }

        private void RestoreStandingPose()
        {
            CaptureBasePose();
            if (_torsoPivot != null)
            {
                _torsoPivot.localPosition = _baseTorsoLocalPos;
                _torsoPivot.localRotation = _baseTorsoLocalRot;
            }

            if (_headPivot != null)
            {
                _headPivot.localRotation = _baseHeadLocalRot;
            }
        }

        private IEnumerator CoEliminateFall()
        {
            if (_torsoPivot == null) yield break;
            Quaternion startRot = _torsoPivot.localRotation;
            Quaternion endRot = _baseTorsoLocalRot * Quaternion.Euler(52f, 0f, 18f);
            Vector3 startPos = _torsoPivot.localPosition;
            Vector3 endPos = _baseTorsoLocalPos + new Vector3(0f, -0.14f, 0.08f);
            float elapsed = 0f;
            const float dur = 0.65f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, elapsed / dur);
                _torsoPivot.localRotation = Quaternion.Slerp(startRot, endRot, k);
                _torsoPivot.localPosition = Vector3.Lerp(startPos, endPos, k);
                yield return null;
            }
        }

        private IEnumerator CoSettlementPose(bool isWinner)
        {
            if (_torsoPivot == null) yield break;
            Vector3 startPos = _torsoPivot.localPosition;
            Vector3 targetPos = isWinner ? _baseTorsoLocalPos + (Vector3.up * 0.22f) : _baseTorsoLocalPos;
            Quaternion startHead = _headPivot != null ? _headPivot.localRotation : _baseHeadLocalRot;
            Quaternion targetHead = isWinner ? _baseHeadLocalRot * Quaternion.Euler(-8f, 0f, 0f) : _baseHeadLocalRot * Quaternion.Euler(22f, 0f, 0f);
            float elapsed = 0f;
            const float dur = 0.6f;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, elapsed / dur);
                _torsoPivot.localPosition = Vector3.Lerp(startPos, targetPos, k);
                if (_headPivot != null) _headPivot.localRotation = Quaternion.Slerp(startHead, targetHead, k);
                yield return null;
            }
        }
    }
}
