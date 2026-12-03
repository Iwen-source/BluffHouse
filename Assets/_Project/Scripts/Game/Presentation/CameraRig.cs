#nullable enable

using System.Collections;
using UnityEngine;

namespace BluffHouse.Game.Presentation
{
    /// <summary>第一人称坐姿相机控制器：高度 1.15m 朝向桌心，支持鼠标 ±70° 水平 / ±25° 俯仰，禁止位移，提供质疑震动与轮盘镜头演出。</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        /// <summary>第一人称坐姿默认眼高（米）。</summary>
        public const float SeatedEyeHeight = 1.15f;
        /// <summary>最大水平偏转角（度）。</summary>
        public const float MaxYawDegrees = 70f;
        /// <summary>最大俯仰角（度）。</summary>
        public const float MaxPitchDegrees = 25f;

        [SerializeField] private Camera? _camera;
        [SerializeField] private float _baseFov = 58f;
        [SerializeField] private float _lookSmoothing = 10f;
        [SerializeField] private AnimationCurve _easeOutCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private Vector3 _seatPosition = new Vector3(0f, SeatedEyeHeight, -0.95f);
        private Quaternion _baseRotation = Quaternion.identity;
        private float _currentYaw;
        private float _currentPitch = 14f;
        private float _targetYaw;
        private float _targetPitch = 14f;
        private Vector3 _shakeOffset;
        private float _recoilPitch;
        private float _targetFov = 58f;
        private bool _lookEnabled = true;

        /// <summary>绑定的主相机组件。</summary>
        public Camera? MainCamera => _camera;

        /// <summary>当前席位朝向桌心的水平基准旋转。</summary>
        public Quaternion BaseRotation => _baseRotation;

        /// <summary>当前席位指向桌心的水平前向向量（替代世界 Vector3.forward）。</summary>
        public Vector3 LocalForward => _baseRotation * Vector3.forward;

        /// <summary>当前席位水平右向向量（替代世界 Vector3.right）。</summary>
        public Vector3 LocalRight => _baseRotation * Vector3.right;

        /// <summary>显式绑定相机与座位原点，立即朝向桌心并复位偏航角。</summary>
        public void Configure(Camera cam, Vector3 seatPosition, Vector3 tableCenter)
        {
            _camera = cam;
            _seatPosition = new Vector3(seatPosition.x, SeatedEyeHeight, seatPosition.z);
            transform.position = _seatPosition;
            Vector3 flatDir = tableCenter - _seatPosition;
            flatDir.y = 0f;
            _baseRotation = flatDir.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(flatDir.normalized, Vector3.up)
                : Quaternion.identity;
            _currentYaw = 0f;
            _targetYaw = 0f;
            _currentPitch = 14f;
            _targetPitch = 14f;
            transform.rotation = _baseRotation * Quaternion.Euler(_currentPitch, 0f, 0f);
            _targetFov = _baseFov;
            if (_camera != null) _camera.fieldOfView = _baseFov;
        }

        /// <summary>开关鼠标自由环顾（演出高潮时可临时锁定）。</summary>
        public void SetLookEnabled(bool enabled) => _lookEnabled = enabled;

        /// <summary>播放质疑拍桌震动（0.25s）。</summary>
        public Coroutine PlayTableShake(float duration = 0.25f, float amplitude = 0.028f)
        {
            return StartCoroutine(CoShake(duration, amplitude));
        }

        /// <summary>轮盘聚焦拉近或恢复默认视野。</summary>
        public Coroutine PlayRouletteZoom(bool zoomIn, float duration = 0.45f)
        {
            return StartCoroutine(CoFovBlend(zoomIn ? 42f : _baseFov, duration));
        }

        /// <summary>中弹瞬间镜头剧烈后仰与复位演出（1.2s）。</summary>
        public Coroutine PlayShotRecoil(float duration = 1.2f)
        {
            return StartCoroutine(CoShotRecoil(duration));
        }

        private void Awake()
        {
            if (_camera == null) _camera = GetComponentInChildren<Camera>();
            _targetFov = _baseFov;
        }

        private void Update()
        {
            if (_lookEnabled && Screen.width > 0 && Screen.height > 0)
            {
                float nx = Mathf.Clamp((Input.mousePosition.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((Input.mousePosition.y / Screen.height) * 2f - 1f, -1f, 1f);
                _targetYaw = nx * MaxYawDegrees;
                _targetPitch = Mathf.Clamp(14f - (ny * MaxPitchDegrees), -MaxPitchDegrees, MaxPitchDegrees);
            }

            float lerp = 1f - Mathf.Exp(-_lookSmoothing * Time.unscaledDeltaTime);
            _currentYaw = Mathf.Lerp(_currentYaw, _targetYaw, lerp);
            _currentPitch = Mathf.Lerp(_currentPitch, _targetPitch, lerp);

            // 严格锁死在坐姿位置（不允许平移），仅叠加演出微震动
            transform.position = _seatPosition + _shakeOffset;
            Quaternion localRot = Quaternion.Euler(_currentPitch - _recoilPitch, _currentYaw, 0f);
            transform.rotation = _baseRotation * localRot;

            if (_camera != null)
            {
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, _targetFov, lerp);
            }
        }

        private IEnumerator CoShake(float duration, float amplitude)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float decay = 1f - _easeOutCurve.Evaluate(t);
                _shakeOffset = new Vector3(
                    Mathf.Sin(elapsed * 58f) * amplitude * decay,
                    Mathf.Cos(elapsed * 73f) * amplitude * 0.8f * decay,
                    0f);
                yield return null;
            }

            _shakeOffset = Vector3.zero;
        }

        private IEnumerator CoFovBlend(float fov, float duration)
        {
            float start = _targetFov;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = _easeOutCurve.Evaluate(Mathf.Clamp01(elapsed / duration));
                _targetFov = Mathf.Lerp(start, fov, k);
                yield return null;
            }

            _targetFov = fov;
        }

        private IEnumerator CoShotRecoil(float duration)
        {
            float upTime = duration * 0.28f;
            float elapsed = 0f;
            while (elapsed < upTime)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = _easeOutCurve.Evaluate(Mathf.Clamp01(elapsed / upTime));
                _recoilPitch = Mathf.Lerp(0f, 34f, k);
                _shakeOffset = new Vector3(Mathf.Sin(elapsed * 85f) * 0.045f, Mathf.Cos(elapsed * 92f) * 0.045f, 0f);
                yield return null;
            }

            elapsed = 0f;
            float downTime = Mathf.Max(0.1f, duration - upTime);
            while (elapsed < downTime)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = _easeOutCurve.Evaluate(Mathf.Clamp01(elapsed / downTime));
                _recoilPitch = Mathf.Lerp(34f, 0f, k);
                _shakeOffset = Vector3.Lerp(_shakeOffset, Vector3.zero, k);
                yield return null;
            }

            _recoilPitch = 0f;
            _shakeOffset = Vector3.zero;
        }
    }
}
