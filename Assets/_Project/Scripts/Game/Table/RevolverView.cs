#nullable enable

using System.Collections;
using UnityEngine;

namespace BluffHouse.Game.Table
{
    /// <summary>桌面 3D 左轮手枪道具：负责转膛加速→减速（1.8s）、指向受罚座位与击发后坐动画。</summary>
    public sealed class RevolverView : MonoBehaviour
    {
        [SerializeField] private Transform? _gunPivot;
        [SerializeField] private Transform? _cylinderPivot;
        [SerializeField] private AnimationCurve _spinCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 2.2f),
            new Keyframe(0.35f, 0.55f, 1.4f, 1.4f),
            new Keyframe(1f, 1f, 0f, 0f));

        private Vector3 _restPosition;
        private Quaternion _restRotation = Quaternion.identity;
        private bool _poseCaptured;

        /// <summary>显式绑定枪身与弹巢节点。</summary>
        public void Configure(Transform gunPivot, Transform cylinderPivot)
        {
            _gunPivot = gunPivot;
            _cylinderPivot = cylinderPivot;
            CaptureRestPose();
        }

        /// <summary>按本机相机前向与右向对齐左轮静止姿态（枪口横向朝向本机右侧，绝不默认指向本机玩家）。</summary>
        public void AlignRestToCamera(Vector3 localForward, Vector3 localRight)
        {
            CaptureRestPose();
            if (_gunPivot == null) return;
            Vector3 safeDir = localRight;
            safeDir.y = 0f;
            if (safeDir.sqrMagnitude < 0.0001f) safeDir = localForward;
            safeDir.y = 0f;
            if (safeDir.sqrMagnitude > 0.0001f)
            {
                _restRotation = Quaternion.LookRotation(safeDir.normalized, Vector3.up);
                _gunPivot.rotation = _restRotation;
            }
        }

        /// <summary>当前枪口水平朝向（用于测试与视角验收）。</summary>
        public Vector3 BarrelForward => _gunPivot != null ? _gunPivot.forward : transform.forward;

        /// <summary>将左轮抬起并对准受罚席位，同时执行 1.8s 弹巢加速→减速旋转。</summary>
        public IEnumerator CoAimAndSpin(Vector3 targetWorldPos, float spinDuration = 1.8f, Vector3? fallbackForward = null)
        {
            CaptureRestPose();
            if (_gunPivot == null) yield break;

            Vector3 dir = targetWorldPos - _gunPivot.position;
            dir.y = 0f;
            Quaternion targetAim = dir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(dir.normalized, Vector3.up)
                : (fallbackForward.HasValue && fallbackForward.Value.sqrMagnitude > 0.001f
                    ? Quaternion.LookRotation(new Vector3(fallbackForward.Value.x, 0f, fallbackForward.Value.z).normalized, Vector3.up)
                    : _restRotation);

            Vector3 liftPos = _restPosition + (Vector3.up * 0.10f);
            Quaternion startRot = _gunPivot.rotation;
            Vector3 startPos = _gunPivot.position;
            float startCylAngle = _cylinderPivot != null ? _cylinderPivot.localEulerAngles.z : 0f;

            float elapsed = 0f;
            while (elapsed < spinDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / spinDuration);
                float aimT = Mathf.Clamp01(t * 3.5f);
                _gunPivot.position = Vector3.Lerp(startPos, liftPos, Mathf.SmoothStep(0f, 1f, aimT));
                _gunPivot.rotation = Quaternion.Slerp(startRot, targetAim, Mathf.SmoothStep(0f, 1f, aimT));

                if (_cylinderPivot != null)
                {
                    float totalDeg = 1440f * _spinCurve.Evaluate(t);
                    _cylinderPivot.localRotation = Quaternion.Euler(0f, 0f, startCylAngle + totalDeg);
                }

                yield return null;
            }
        }

        /// <summary>播放击发后坐（实弹剧烈上扬 / 空枪轻微抖动）并落回桌面。</summary>
        public IEnumerator CoFireFeedback(bool lethal, float duration = 0.5f)
        {
            if (_gunPivot == null) yield break;
            Quaternion baseRot = _gunPivot.rotation;
            Quaternion kickRot = baseRot * Quaternion.Euler(lethal ? -28f : -5f, 0f, 0f);
            float kickTime = 0.10f;
            float elapsed = 0f;
            while (elapsed < kickTime)
            {
                elapsed += Time.unscaledDeltaTime;
                _gunPivot.rotation = Quaternion.Slerp(baseRot, kickRot, elapsed / kickTime);
                yield return null;
            }

            elapsed = 0f;
            float recover = Mathf.Max(0.15f, duration - kickTime);
            while (elapsed < recover)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, elapsed / recover);
                _gunPivot.rotation = Quaternion.Slerp(kickRot, _restRotation, k);
                _gunPivot.position = Vector3.Lerp(_gunPivot.position, _restPosition, k);
                yield return null;
            }

            _gunPivot.position = _restPosition;
            _gunPivot.rotation = _restRotation;
        }

        private void Awake() => CaptureRestPose();

        private void CaptureRestPose()
        {
            if (_poseCaptured || _gunPivot == null) return;
            _poseCaptured = true;
            _restPosition = _gunPivot.position;
            _restRotation = _gunPivot.rotation;
        }
    }
}
