#nullable enable

using System;
using UnityEngine;
using UnityEngine.Audio;

namespace BluffHouse.Game.Audio
{
    /// <summary>全局音频导演：统一经 Play(SfxId, position) 发声，支持轮盘 12dB 压低、静音窗口与 settings.json 持久化。</summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        private const float RouletteDuckLinear = 0.2511886f; // -12 dB
        private const int SfxPoolSize = 10;

        [SerializeField] private AudioBank? _bank;
        [SerializeField] private AudioMixer? _mixer;
        [SerializeField] private AudioMixerSnapshot? _defaultSnapshot;
        [SerializeField] private AudioMixerSnapshot? _rouletteSnapshot;

        private readonly AudioSource[] _sfxPool = new AudioSource[SfxPoolSize];
        private AudioSource? _ambientSource;
        private AudioSource? _musicSource;
        private AudioSettingsData _settings = AudioSettingsData.CreateDefault();
        private string? _settingsPathOverride;
        private int _poolCursor;
        private float _duckMultiplier = 1f;
        private bool _hardSilenceNonHeartbeat;
        private bool _initialized;

        /// <summary>当前生效的主音量（0..1）。</summary>
        public float MasterVolume => _settings.masterVolume;
        /// <summary>当前生效的音乐/环境音量（0..1）。</summary>
        public float MusicVolume => _settings.musicVolume;
        /// <summary>当前生效的音效音量（0..1）。</summary>
        public float SfxVolume => _settings.sfxVolume;
        /// <summary>当前是否处于轮盘压低声场模式。</summary>
        public bool IsRouletteDucked => _duckMultiplier < 0.99f;

        /// <summary>全局唯一运行中音频导演引用（由场景总控显式绑定）。</summary>
        public static AudioDirector? Active { get; private set; }

        /// <summary>显式配置音频资源库与可选设置路径（供场景构建与单元测试调用）。</summary>
        public void Configure(AudioBank? bank, string? settingsPathOverride = null)
        {
            _bank = bank;
            _settingsPathOverride = settingsPathOverride;
            EnsureInitialized();
        }

        /// <summary>播放指定音效（支持 3D 空间位置，禁止在业务代码中直接调用 AudioSource.Play）。</summary>
        public void Play(SfxId id, Vector3 position)
        {
            EnsureInitialized();
            if (_bank == null || !_bank.TryGet(id, out SfxEntry entry) || entry.Clip == null) return;
            if (_hardSilenceNonHeartbeat && id != SfxId.RouletteHeartbeat) return;

            AudioSource src = _sfxPool[_poolCursor];
            _poolCursor = (_poolCursor + 1) % SfxPoolSize;
            src.transform.position = position;
            bool isRouletteSfx = id >= SfxId.RouletteSpin;
            float duck = isRouletteSfx ? 1f : _duckMultiplier;
            src.spatialBlend = position.sqrMagnitude > 0.001f ? 0.65f : 0f;
            src.volume = Mathf.Clamp01(_settings.masterVolume * _settings.sfxVolume * entry.VolumeScale * duck);
            src.pitch = id == SfxId.CardHover || id == SfxId.Deal ? 0.96f + ((_poolCursor % 5) * 0.02f) : 1f;
            src.PlayOneShot(entry.Clip);
        }

        /// <summary>以 2D 方式播放界面或全局音效。</summary>
        public void PlayUi(SfxId id) => Play(id, Vector3.zero);

        /// <summary>进入或退出轮盘压低状态（非轮盘音源压低 12dB，同时切换 AudioMixer Snapshot）。</summary>
        public void SetRouletteDucking(bool active, float transitionSeconds = 0.25f)
        {
            EnsureInitialized();
            _duckMultiplier = active ? RouletteDuckLinear : 1f;
            if (active && _rouletteSnapshot != null) _rouletteSnapshot.TransitionTo(transitionSeconds);
            else if (!active && _defaultSnapshot != null) _defaultSnapshot.TransitionTo(transitionSeconds);
            ApplyVolumes();
        }

        /// <summary>扣扳机 0.5s 绝对静音窗口（只保留心跳声）。</summary>
        public void SetTriggerSilence(bool silent)
        {
            EnsureInitialized();
            _hardSilenceNonHeartbeat = silent;
            ApplyVolumes();
        }

        /// <summary>设置三条音量并即时生效，持久化写入 settings.json。</summary>
        public void SetVolumes(float master, float music, float sfx, bool saveToDisk = true)
        {
            EnsureInitialized();
            _settings.masterVolume = Mathf.Clamp01(master);
            _settings.musicVolume = Mathf.Clamp01(music);
            _settings.sfxVolume = Mathf.Clamp01(sfx);
            ApplyVolumes();
            if (saveToDisk) AudioSettingsStore.Save(_settings, _settingsPathOverride);
        }

        /// <summary>开启酒吧环境音与低音提琴循环背景乐。</summary>
        public void StartTableAmbience()
        {
            EnsureInitialized();
            if (_bank == null) return;
            if (_ambientSource != null && _bank.AmbientClip != null && !_ambientSource.isPlaying)
            {
                _ambientSource.clip = _bank.AmbientClip;
                _ambientSource.Play();
            }

            if (_musicSource != null && _bank.MusicClip != null && !_musicSource.isPlaying)
            {
                _musicSource.clip = _bank.MusicClip;
                _musicSource.Play();
            }

            ApplyVolumes();
        }

        /// <summary>停止环境与循环背景乐。</summary>
        public void StopTableAmbience()
        {
            if (_ambientSource != null) _ambientSource.Stop();
            if (_musicSource != null) _musicSource.Stop();
        }

        private void Awake()
        {
            Active = this;
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _settings = AudioSettingsStore.Load(_settingsPathOverride);

            _ambientSource = CreateChildSource("AmbientSource", loop: true);
            _musicSource = CreateChildSource("MusicSource", loop: true);
            for (int i = 0; i < SfxPoolSize; i++)
            {
                _sfxPool[i] = CreateChildSource("SfxVoice_" + i, loop: false);
            }

            ApplyVolumes();
        }

        private AudioSource CreateChildSource(string childName, bool loop)
        {
            GameObject go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.minDistance = 0.8f;
            src.maxDistance = 8f;
            return src;
        }

        private void ApplyVolumes()
        {
            float silenceFactor = _hardSilenceNonHeartbeat ? 0f : 1f;
            if (_ambientSource != null)
            {
                _ambientSource.volume = _settings.masterVolume * _settings.musicVolume * 0.45f * _duckMultiplier * silenceFactor;
            }

            if (_musicSource != null)
            {
                _musicSource.volume = _settings.masterVolume * _settings.musicVolume * 0.55f * _duckMultiplier * silenceFactor;
            }

            if (_mixer != null)
            {
                SetMixerDb("MasterVol", _settings.masterVolume);
                SetMixerDb("MusicVol", _settings.musicVolume);
                SetMixerDb("SfxVol", _settings.sfxVolume);
            }
        }

        private void SetMixerDb(string paramName, float linear)
        {
            float db = linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;
            _mixer?.SetFloat(paramName, db);
        }
    }
}
