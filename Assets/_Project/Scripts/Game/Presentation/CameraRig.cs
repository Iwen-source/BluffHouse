#nullable enable

using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BluffHouse.Game.Presentation
{
    /// <summary>第一人称坐姿相机控制器：默认 ±8°/±5° 轻视差，按住右键拖拽或 Q/E/A/D 可 ±70°/±25° 自由环顾，松手 0.35s 回正，中键或双击右键立刻回正。</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        /// <summary>第一人称坐姿默认眼高（米）。</summary>
        public const float SeatedEyeHeight = 1.15f;
        /// <summary>默认俯视基准角（度）。</summary>
        public const float BasePitchDegrees = 14f;
        /// <summary>默认模式最大水平轻视差角（度）。</summary>
        public const float ParallaxMaxYawDegrees = 8f;
        /// <summary>默认模式最大俯仰轻视差角（度）。</summary>
        public const float ParallaxMaxPitchDegrees = 5f;
        /// <summary>自由环顾最大水平偏转角（度）。</summary>
        public const float MaxYawDegrees = 70f;
        /// <summary>自由环顾最大俯仰角（度）。</summary>
        public const float MaxPitchDegrees = 25f;
        /// <summary>松手后平滑回正耗时（秒）。</summary>
        public const float ReturnDurationSeconds = 0.35f;

        private const float DoubleClickThresholdSeconds = 0.30f;
        private const float ParallaxSensitivity = 1.8f;
        private const float ParallaxDecayRate = 5.5f;
        private const float DragSensitivity = 3.2f;
        private const float KeyTurnSpeedDegrees = 95f;

        [SerializeField] private Camera? _camera;
        [SerializeField] private float _baseFov = 58f;
        [SerializeField] private float _basePitch = BasePitchDegrees;
        [SerializeField] private float _lookSmoothing = 14f;
        [SerializeField] private AnimationCurve _easeOutCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private Vector3 _seatPosition = new Vector3(0f, SeatedEyeHeight, -0.95f);
        private Quaternion _baseRotation = Quaternion.identity;
        private float _currentYaw;
        private float _currentPitch = BasePitchDegrees;
        private float _targetYaw;
        private float _targetPitch = BasePitchDegrees;
        private float _parallaxYaw;
        private float _parallaxPitch;
        private bool _wasFreeLooking;
        private bool _returningToCenter;
        private float _returnElapsed;
        private float _returnStartYaw;
        private float _returnStartPitch = BasePitchDegrees;
        private float _lastRightClickTime = -10f;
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

        /// <summary>当前水平偏航角（度）。</summary>
        public float CurrentYaw => _currentYaw;

        /// <summary>当前俯仰角（度）。</summary>
        public float CurrentPitch => _currentPitch;

        /// <summary>当前是否允许视角转动。</summary>
        public bool IsLookEnabled => _lookEnabled;

        /// <summary>当前是否处于右键/键盘自由环顾模式。</summary>
        public bool IsFreeLooking => _wasFreeLooking;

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
            ResetViewImmediate();
            _targetFov = _baseFov;
            if (_camera != null) _camera.fieldOfView = _baseFov;
        }

        /// <summary>开关相机视角响应（模态弹窗或演出高潮时置 false）。</summary>
        public void SetLookEnabled(bool enabled)
        {
            _lookEnabled = enabled;
            if (!enabled)
            {
                _wasFreeLooking = false;
                _returningToCenter = false;
            }
        }

        /// <summary>立刻将相机回正到默认坐姿朝向（中键或双击右键触发）。</summary>
        public void ResetViewImmediate()
        {
            _currentYaw = 0f;
            _targetYaw = 0f;
            _currentPitch = _basePitch;
            _targetPitch = _basePitch;
            _parallaxYaw = 0f;
            _parallaxPitch = 0f;
            _wasFreeLooking = false;
            _returningToCenter = false;
            _returnElapsed = 0f;
            ApplyTransform();
        }

        /// <summary>推进一帧双模式视角输入（生产 Update 与自动化测试共用同一逻辑）。</summary>
        public void StepLookInput(
            float mouseDeltaX,
            float mouseDeltaY,
            bool rightHeld,
            bool rightDown,
            bool middleDown,
            float keyYawAxis,
            bool pointerOverUi,
            float deltaTime)
        {
            float dt = Mathf.Max(0f, deltaTime);
            if (_lookEnabled)
            {
                if (middleDown)
                {
                    ResetViewImmediate();
                    return;
                }

                if (rightDown && !pointerOverUi)
                {
                    float now = Time.unscaledTime;
                    if (now - _lastRightClickTime <= DoubleClickThresholdSeconds)
                    {
                        _lastRightClickTime = -10f;
                        ResetViewImmediate();
                        return;
                    }

                    _lastRightClickTime = now;
                }

                bool freeLookActive = (rightHeld && !pointerOverUi) || Mathf.Abs(keyYawAxis) > 0.01f;
                if (freeLookActive)
                {
                    _returningToCenter = false;
                    if (!_wasFreeLooking)
                    {
                        _targetYaw = _currentYaw;
                        _targetPitch = _currentPitch;
                    }

                    if (rightHeld && !pointerOverUi)
                    {
                        _targetYaw = Mathf.Clamp(_targetYaw + (mouseDeltaX * DragSensitivity), -MaxYawDegrees, MaxYawDegrees);
                        _targetPitch = Mathf.Clamp(_targetPitch - (mouseDeltaY * DragSensitivity), -MaxPitchDegrees, MaxPitchDegrees);
                    }

                    if (Mathf.Abs(keyYawAxis) > 0.01f)
                    {
                        _targetYaw = Mathf.Clamp(_targetYaw + (keyYawAxis * KeyTurnSpeedDegrees * dt), -MaxYawDegrees, MaxYawDegrees);
                    }

                    _wasFreeLooking = true;
                }
                else
                {
                    if (_wasFreeLooking)
                    {
                        _wasFreeLooking = false;
                        _returningToCenter = true;
                        _returnElapsed = 0f;
                        _returnStartYaw = _currentYaw;
                        _returnStartPitch = _currentPitch;
                        _parallaxYaw = 0f;
                        _parallaxPitch = 0f;
                    }

                    if (_returningToCenter)
                    {
                        _returnElapsed += dt;
                        float t = Mathf.Clamp01(_returnElapsed / ReturnDurationSeconds);
                        float k = _easeOutCurve.Evaluate(t);
                        _currentYaw = Mathf.Lerp(_returnStartYaw, 0f, k);
                        _currentPitch = Mathf.Lerp(_returnStartPitch, _basePitch, k);
                        _targetYaw = _currentYaw;
                        _targetPitch = _currentPitch;
                        if (t >= 1f)
                        {
                            _returningToCenter = false;
                            _currentYaw = 0f;
                            _currentPitch = _basePitch;
                        }

                        ApplyTransform();
                        return;
                    }

                    // 默认模式：基于鼠标增量的阻尼轻视差（禁止使用 Input.mousePosition 绝对坐标）
                    float decay = Mathf.Exp(-ParallaxDecayRate * dt);
                    _parallaxYaw *= decay;
                    _parallaxPitch *= decay;
                    if (!pointerOverUi)
                    {
                        _parallaxYaw = Mathf.Clamp(_parallaxYaw + (mouseDeltaX * ParallaxSensitivity), -ParallaxMaxYawDegrees, ParallaxMaxYawDegrees);
                        _parallaxPitch = Mathf.Clamp(_parallaxPitch - (mouseDeltaY * ParallaxSensitivity), -ParallaxMaxPitchDegrees, ParallaxMaxPitchDegrees);
                    }

                    _targetYaw = _parallaxYaw;
                    _targetPitch = Mathf.Clamp(_basePitch + _parallaxPitch, _basePitch - ParallaxMaxPitchDegrees, _basePitch + ParallaxMaxPitchDegrees);
                }
            }

            float lerp = 1f - Mathf.Exp(-_lookSmoothing * dt);
            _currentYaw = Mathf.Lerp(_currentYaw, _targetYaw, lerp);
            _currentPitch = Mathf.Lerp(_currentPitch, _targetPitch, lerp);
            ApplyTransform();

            if (_camera != null)
            {
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, _targetFov, lerp);
            }
        }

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
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            float keyYaw = 0f;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.A)) keyYaw -= 1f;
            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.D)) keyYaw += 1f;

            StepLookInput(
                Input.GetAxisRaw("Mouse X"),
                Input.GetAxisRaw("Mouse Y"),
                Input.GetMouseButton(1),
                Input.GetMouseButtonDown(1),
                Input.GetMouseButtonDown(2),
                keyYaw,
                overUi,
                Time.unscaledDeltaTime);
        }

        private void ApplyTransform()
        {
            // 严格锁死在坐姿位置（不允许平移），仅叠加演出微震动
            transform.position = _seatPosition + _shakeOffset;
            Quaternion localRot = Quaternion.Euler(_currentPitch - _recoilPitch, _currentYaw, 0f);
            transform.rotation = _baseRotation * localRot;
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
