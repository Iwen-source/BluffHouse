#nullable enable

using System;
using UnityEngine;

namespace BluffHouse.Game.Presentation
{
    /// <summary>背景氛围人群驱动器：无骨骼、无 Animator，仅在 Update 中用正弦波驱动吧台与远处牌桌 NPC 的轻微动作。</summary>
    public sealed class AmbientCrowd : MonoBehaviour
    {
        /// <summary>单个氛围 NPC 的驱动配置（纯视觉表现，不参与任何游戏规则或交互）。</summary>
        [Serializable]
        public struct NpcRig
        {
            [SerializeField] private Transform? _bodyPivot;
            [SerializeField] private Transform? _headPivot;
            [SerializeField] private float _bodyPeriodSeconds;
            [SerializeField] private float _bodyAmplitudeDeg;
            [SerializeField] private float _headPeriodSeconds;
            [SerializeField] private float _headAmplitudeDeg;
            [SerializeField] private float _phaseOffset;

            /// <summary>躯干旋转枢轴。</summary>
            public Transform? BodyPivot => _bodyPivot;

            /// <summary>头部旋转枢轴。</summary>
            public Transform? HeadPivot => _headPivot;

            /// <summary>躯干前后微晃周期（秒）。</summary>
            public float BodyPeriodSeconds => _bodyPeriodSeconds;

            /// <summary>躯干前后微晃幅度（度）。</summary>
            public float BodyAmplitudeDeg => _bodyAmplitudeDeg;

            /// <summary>头部摆动周期（秒）。</summary>
            public float HeadPeriodSeconds => _headPeriodSeconds;

            /// <summary>头部摆动幅度（度）。</summary>
            public float HeadAmplitudeDeg => _headAmplitudeDeg;

            /// <summary>相位偏移（弧度）。</summary>
            public float PhaseOffset => _phaseOffset;

            /// <summary>创建 NPC 驱动配置。</summary>
            public NpcRig(
                Transform bodyPivot,
                Transform headPivot,
                float bodyPeriodSeconds,
                float bodyAmplitudeDeg,
                float headPeriodSeconds,
                float headAmplitudeDeg,
                float phaseOffset)
            {
                _bodyPivot = bodyPivot;
                _headPivot = headPivot;
                _bodyPeriodSeconds = bodyPeriodSeconds;
                _bodyAmplitudeDeg = bodyAmplitudeDeg;
                _headPeriodSeconds = headPeriodSeconds;
                _headAmplitudeDeg = headAmplitudeDeg;
                _phaseOffset = phaseOffset;
            }
        }

        [SerializeField] private NpcRig[] _rigs = Array.Empty<NpcRig>();

        private Quaternion[] _baseBodyRotations = Array.Empty<Quaternion>();
        private Quaternion[] _baseHeadRotations = Array.Empty<Quaternion>();

        /// <summary>配置背景人群驱动列表（由场景构建脚本在编辑期写入）。</summary>
        public void Configure(NpcRig[] rigs)
        {
            _rigs = rigs ?? Array.Empty<NpcRig>();
            CacheBaseRotations();
        }

        private void Awake()
        {
            CacheBaseRotations();
        }

        private void Update()
        {
            if (_rigs.Length == 0)
            {
                return;
            }

            if (_baseBodyRotations.Length != _rigs.Length)
            {
                CacheBaseRotations();
            }

            float t = Time.time;
            const float twoPi = Mathf.PI * 2f;
            for (int i = 0; i < _rigs.Length; i++)
            {
                NpcRig rig = _rigs[i];
                if (rig.BodyPivot != null && rig.BodyPeriodSeconds > 0.01f)
                {
                    float pitch = Mathf.Sin((t / rig.BodyPeriodSeconds) * twoPi + rig.PhaseOffset) * rig.BodyAmplitudeDeg;
                    rig.BodyPivot.localRotation = _baseBodyRotations[i] * Quaternion.Euler(pitch, 0f, 0f);
                }

                if (rig.HeadPivot != null && rig.HeadPeriodSeconds > 0.01f)
                {
                    float yaw = Mathf.Sin((t / rig.HeadPeriodSeconds) * twoPi + rig.PhaseOffset * 1.37f) * rig.HeadAmplitudeDeg;
                    rig.HeadPivot.localRotation = _baseHeadRotations[i] * Quaternion.Euler(0f, yaw, 0f);
                }
            }
        }

        private void CacheBaseRotations()
        {
            _baseBodyRotations = new Quaternion[_rigs.Length];
            _baseHeadRotations = new Quaternion[_rigs.Length];
            for (int i = 0; i < _rigs.Length; i++)
            {
                _baseBodyRotations[i] = _rigs[i].BodyPivot != null ? _rigs[i].BodyPivot!.localRotation : Quaternion.identity;
                _baseHeadRotations[i] = _rigs[i].HeadPivot != null ? _rigs[i].HeadPivot!.localRotation : Quaternion.identity;
            }
        }
    }
}
