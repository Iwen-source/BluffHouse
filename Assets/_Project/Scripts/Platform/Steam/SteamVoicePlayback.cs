#nullable enable

using System;
using BluffHouse.Game.Audio;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BluffHouse.Platform.Steam
{
    /// <summary>在主线程管理四个远端席位的空间语音播放，音频线程从各自的 PCM 缓冲读取。</summary>
    public sealed class SteamVoicePlayback : IDisposable
    {
        internal const int SeatCount = 4;

        private readonly SeatStream?[] _streams = new SeatStream?[SeatCount];
        private readonly Vector3[] _positions = new Vector3[SeatCount];
        private GameObject? _root;
        private bool _disposed;

        /// <summary>将单声道 PCM 加入席位的流式音频缓冲，并在首次收到数据时开始播放。</summary>
        public void EnqueuePcm(int seat, float[] samples, int sampleRate)
        {
            if (_disposed || (uint)seat >= SeatCount || samples.Length == 0 || sampleRate <= 0) return;

            SeatStream stream = _streams[seat] ?? CreateStream(seat);
            int frameRate = Application.targetFrameRate;
            PcmRingBuffer? buffer = stream.Buffer;
            if (buffer == null || stream.SampleRate != sampleRate || stream.FrameRate != frameRate)
            {
                stream.StopClip();
                buffer = new PcmRingBuffer(sampleRate);
                stream.Buffer = buffer;
                stream.SampleRate = sampleRate;
                stream.FrameRate = frameRate;
                buffer.Write(samples);
                stream.Source.clip = AudioClip.Create("SteamVoice", sampleRate, 1, sampleRate, true, buffer.Read);
            }
            else
            {
                buffer.Write(samples);
            }

            if (!stream.Source.isPlaying) stream.Source.Play();
        }

        /// <summary>更新指定席位的世界坐标，零坐标或无效坐标使用二维播放。</summary>
        public void SetSeatPosition(int seat, Vector3 worldPos)
        {
            if (_disposed || (uint)seat >= SeatCount) return;
            if (!float.IsFinite(worldPos.x) || !float.IsFinite(worldPos.y) || !float.IsFinite(worldPos.z))
            {
                worldPos = Vector3.zero;
            }

            _positions[seat] = worldPos;
            SeatStream? stream = _streams[seat];
            if (stream != null) ApplyPosition(stream.Source, worldPos);
        }

        /// <summary>停止指定席位的语音，清空缓冲并销毁播放对象。</summary>
        public void StopSeat(int seat)
        {
            if ((uint)seat >= SeatCount) return;
            SeatStream? stream = _streams[seat];
            if (stream == null) return;

            _streams[seat] = null;
            stream.StopClip();
            Object.Destroy(stream.Source.gameObject);
        }

        /// <summary>停止全部席位的播放并清空各自的缓冲。</summary>
        public void StopAll()
        {
            for (int seat = 0; seat < _streams.Length; seat++) StopSeat(seat);
        }

        /// <summary>读取指定席位当前等待消费的 PCM 采样数。</summary>
        public int GetQueuedSampleCount(int seat) =>
            (uint)seat < SeatCount ? _streams[seat]?.Buffer?.Count ?? 0 : 0;

        /// <summary>查询指定席位是否已创建流式播放源。</summary>
        public bool HasPlaybackSource(int seat) => (uint)seat < SeatCount && _streams[seat] != null;

        /// <summary>停止全部席位并销毁跨场景的播放根节点。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopAll();
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        private SeatStream CreateStream(int seat)
        {
            if (_root == null)
            {
                _root = new GameObject("BluffHouse_SteamVoicePlayback");
                Object.DontDestroyOnLoad(_root);
            }

            GameObject child = new GameObject("SteamVoiceSeat" + seat);
            child.transform.SetParent(_root.transform, false);
            AudioSource source = child.AddComponent<AudioSource>();
            source.outputAudioMixerGroup = AudioDirector.Active?.VoiceMixerGroup;
            source.loop = true;
            source.playOnAwake = false;
            ApplyPosition(source, _positions[seat]);

            SeatStream stream = new SeatStream(source);
            _streams[seat] = stream;
            return stream;
        }

        private static void ApplyPosition(AudioSource source, Vector3 position)
        {
            source.transform.position = position;
            source.spatialBlend = position.Equals(Vector3.zero) ? 0f : 0.65f;
        }

        private sealed class SeatStream
        {
            internal SeatStream(AudioSource source) => Source = source;

            internal AudioSource Source { get; }
            internal PcmRingBuffer? Buffer { get; set; }
            internal int SampleRate { get; set; }
            internal int FrameRate { get; set; }

            internal void StopClip()
            {
                Source.Stop();
                Buffer?.Clear();
                Buffer = null;
                AudioClip? clip = Source.clip;
                Source.clip = null;
                if (clip != null) Object.Destroy(clip);
            }
        }

        private sealed class PcmRingBuffer
        {
            private readonly object _gate = new object();
            private readonly float[] _samples;
            private int _readIndex;
            private int _count;

            internal PcmRingBuffer(int capacity) => _samples = new float[capacity];

            internal int Count
            {
                get { lock (_gate) return _count; }
            }

            internal void Write(float[] samples)
            {
                lock (_gate)
                {
                    int capacity = _samples.Length;
                    int length = Math.Min(samples.Length, capacity);
                    int writeIndex = (_readIndex + _count) % capacity;
                    int overflow = Math.Max(0, _count + length - capacity);
                    _readIndex = (_readIndex + overflow) % capacity;
                    _count += length - overflow;

                    int first = Math.Min(length, capacity - writeIndex);
                    int offset = samples.Length - length;
                    Array.Copy(samples, offset, _samples, writeIndex, first);
                    Array.Copy(samples, offset + first, _samples, 0, length - first);
                }
            }

            internal void Read(float[] output)
            {
                lock (_gate)
                {
                    int length = Math.Min(output.Length, _count);
                    int first = Math.Min(length, _samples.Length - _readIndex);
                    Array.Copy(_samples, _readIndex, output, 0, first);
                    Array.Copy(_samples, 0, output, first, length - first);
                    Array.Clear(output, length, output.Length - length);
                    _readIndex = (_readIndex + length) % _samples.Length;
                    _count -= length;
                }
            }

            internal void Clear()
            {
                lock (_gate)
                {
                    _readIndex = 0;
                    _count = 0;
                }
            }
        }
    }
}
