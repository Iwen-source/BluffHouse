#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Game.Meta;
using Steamworks;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>Steam Voice 语音服务：使用 SteamUser.GetVoice / DecompressVoice，支持按键说话 V、自由麦降噪门限、单人音量与屏蔽拦截。</summary>
    public sealed class SteamVoiceService : IVoiceService, IDisposable
    {
        private const int CompressedBufferSize = 8192;
        private const int DecompressedBufferSize = 22050 * 2;
        private const float NoiseGateRmsThreshold = 0.015f;

        private readonly byte[] _compressedBuf = new byte[CompressedBufferSize];
        private readonly byte[] _pcmBuf = new byte[DecompressedBufferSize];
        private readonly Dictionary<int, float> _seatVolumes = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _seatSpeakExpireTime = new Dictionary<int, float>();
        private readonly Dictionary<int, ulong> _seatSteamIds = new Dictionary<int, ulong>();

        private bool _recording;
        private bool _disposed;

        /// <summary>Steam 运行时是否可用。</summary>
        public bool IsAvailable => SteamService.IsSteamAvailable;

        /// <summary>是否启用自由麦（false 为按键说话 V 键，推荐防回声）。</summary>
        public bool IsFreeMic { get; set; }

        /// <summary>当前是否处于牌桌场景中。</summary>
        public bool IsTableActive { get; private set; }

        /// <summary>本机玩家当前是否正在采集并发声。</summary>
        public bool IsLocalSpeaking { get; private set; }

        /// <summary>本机采集到压缩语音帧时触发（供外层房间广播或回环监测）。</summary>
        public event Action<byte[], int>? OnLocalVoicePacket;

        /// <summary>牌桌语音完成一帧轮询时触发。</summary>
        public event Action? OnTicked;

        /// <summary>牌桌语音启用或关闭时触发。</summary>
        public event Action<bool>? OnTableActiveChanged;

        /// <summary>绑定座位与 SteamID 映射（用于静音/屏蔽过滤）。</summary>
        public void BindSeatSteamId(int seat, ulong steamId) => _seatSteamIds[seat] = steamId;

        /// <summary>清空座位身份和对应的远端发声状态。</summary>
        public void ClearSeatBindings()
        {
            _seatSteamIds.Clear();
            _seatSpeakExpireTime.Clear();
        }

        /// <summary>仅供测试，通过采集事件注入压缩语音包以验证发送链路。</summary>
        public void EmitLocalVoicePacketForTest(byte[] packet, int length) => OnLocalVoicePacket?.Invoke(packet, length);

        /// <summary>仅在牌桌阶段启用语音采集，回主菜单自动关闭。</summary>
        public void SetTableActive(bool active)
        {
            if (IsTableActive == active || (active && _disposed)) return;
            IsTableActive = active;
            if (!active)
            {
                StopRecordingSafe();
                IsLocalSpeaking = false;
                _seatSpeakExpireTime.Clear();
            }

            OnTableActiveChanged?.Invoke(active);
        }

        /// <summary>设置指定座位收听音量（0..1）。</summary>
        public void SetSeatVolume(int seat, float volume) => _seatVolumes[seat] = Mathf.Clamp01(volume);

        /// <summary>获取指定座位收听音量（0..1）。</summary>
        public float GetSeatVolume(int seat) => _seatVolumes.TryGetValue(seat, out float v) ? v : 1f;

        /// <summary>查询指定座位是否正在说话（供 UI 头像亮绿框）。</summary>
        public bool IsSeatSpeaking(int seat)
        {
            if (_seatSteamIds.TryGetValue(seat, out ulong id) && ModerationService.Instance.IsMuted(id))
            {
                return false;
            }

            return _seatSpeakExpireTime.TryGetValue(seat, out float until) && Time.unscaledTime < until;
        }

        /// <summary>解码收到的远端 Steam 压缩语音帧，应用静音/屏蔽过滤与降噪门限，返回可播放 PCM 浮点采样。</summary>
        public bool TryDecodeRemoteVoice(int senderSeat, byte[] compressed, int length, out float[] pcmSamples, out int sampleRate)
        {
            pcmSamples = Array.Empty<float>();
            sampleRate = 24000;
            if (!IsTableActive || !IsAvailable || compressed == null || length <= 0 ||
                length > CompressedBufferSize || length > compressed.Length) return false;
            if (_seatSteamIds.TryGetValue(senderSeat, out ulong steamId) && ModerationService.Instance.IsMuted(steamId))
            {
                return false;
            }

            try
            {
                uint rate = SteamUser.GetVoiceOptimalSampleRate();
                if (rate < 11025U || rate > 48000U) rate = 24000U;
                sampleRate = (int)rate;
                EVoiceResult res = SteamUser.DecompressVoice(
                    compressed,
                    (uint)length,
                    _pcmBuf,
                    (uint)_pcmBuf.Length,
                    out uint bytesWritten,
                    rate);
                if (res != EVoiceResult.k_EVoiceResultOK || bytesWritten < 2U) return false;

                int sampleCount = (int)(bytesWritten / 2U);
                float gain = GetSeatVolume(senderSeat);
                float[] samples = new float[sampleCount];
                double sumSq = 0.0;
                for (int i = 0; i < sampleCount; i++)
                {
                    short s16 = (short)(_pcmBuf[i * 2] | (_pcmBuf[(i * 2) + 1] << 8));
                    float norm = (s16 / 32768f) * gain;
                    samples[i] = norm;
                    sumSq += norm * norm;
                }

                float rms = Mathf.Sqrt((float)(sumSq / sampleCount));
                if (rms > NoiseGateRmsThreshold)
                {
                    _seatSpeakExpireTime[senderSeat] = Time.unscaledTime + 0.35f;
                }

                pcmSamples = samples;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamVoice] DecompressVoice failed silently: " + ex.Message);
                return false;
            }
        }

        /// <summary>主线程轮询：驱动 V 键按键说话 / 自由麦采集与 SteamUser.GetVoice 拉取。</summary>
        public void Tick()
        {
            if (!IsTableActive)
            {
                if (_recording) StopRecordingSafe();
                IsLocalSpeaking = false;
                return;
            }

            TickCapture();
            if (IsTableActive) OnTicked?.Invoke();
        }

        private void TickCapture()
        {
            bool wantTalk = !Application.isBatchMode && (IsFreeMic || Input.GetKey(KeyCode.V));
            if (!IsAvailable)
            {
                IsLocalSpeaking = wantTalk;
                return;
            }

            if (wantTalk && !_recording) StartRecordingSafe();
            else if (!wantTalk && _recording) StopRecordingSafe();

            IsLocalSpeaking = wantTalk && _recording;
            if (!_recording) return;

            try
            {
                EVoiceResult avail = SteamUser.GetAvailableVoice(out uint compressedBytes);
                if (avail != EVoiceResult.k_EVoiceResultOK || compressedBytes == 0U) return;

                EVoiceResult got = SteamUser.GetVoice(true, _compressedBuf, (uint)_compressedBuf.Length, out uint written);
                if (got == EVoiceResult.k_EVoiceResultOK && written > 0U)
                {
                    byte[] packet = new byte[written];
                    Buffer.BlockCopy(_compressedBuf, 0, packet, 0, (int)written);
                    OnLocalVoicePacket?.Invoke(packet, packet.Length);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamVoice] Poll voice failed silently: " + ex.Message);
                StopRecordingSafe();
            }
        }

        /// <summary>关闭语音采集并释放状态。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SetTableActive(false);
            ClearSeatBindings();
        }

        private void StartRecordingSafe()
        {
            try
            {
                SteamUser.StartVoiceRecording();
                _recording = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamVoice] StartVoiceRecording failed silently: " + ex.Message);
                _recording = false;
            }
        }

        private void StopRecordingSafe()
        {
            if (!_recording) return;
            _recording = false;
            if (!SteamService.IsSteamAvailable) return;
            try
            {
                SteamUser.StopVoiceRecording();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamVoice] StopVoiceRecording failed silently: " + ex.Message);
            }
        }
    }
}
