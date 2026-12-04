#nullable enable

using System;
using UnityEngine;
using UnityEngine.Audio;

namespace BluffHouse.Game.Audio
{
    /// <summary>全局唯一常驻音频导演：统一经 Play(SfxId, position) 发声，绑定 BluffHouse.mixer，支持轮盘 12dB 压低、静音窗口与离桌恢复。</summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        private const float RouletteDuckLinear = 0.2511886f; // -12 dB
        private const int SfxPoolSize = 10;

        [SerializeField] private AudioBank? _bank;
        [SerializeField] private AudioMixer? _mixer;
        [SerializeField] private AudioMixerSnapshot? _defaultSnapshot;
        [SerializeField] private AudioMixerSnapshot? _rouletteSnapshot;

        private readonly AudioSource[] _sfxPool = new AudioSource[SfxPoolSize];
        private readonly SfxId[] _sfxPoolIds = new SfxId[SfxPoolSize];
        private readonly float[] _sfxPoolBaseScales = new float[SfxPoolSize];
        private AudioSource? _ambientSource;
        private AudioSource? _musicSource;
        private AudioMixerGroup? _musicGroup;
        private AudioMixerGroup? _sfxGroup;
        private AudioMixerGroup? _voiceGroup;
        private AudioSettingsData _settings = AudioSettingsData.CreateDefault();
        private string? _settingsPathOverride;
        private int _poolCursor;
        private float _duckMultiplier = 1f;
        private bool _hardSilenceNonHeartbeat;
        private bool _initialized;
        private static bool _applicationQuitting;

        /// <summary>当前生效的主音量（0..1）。</summary>
        public float MasterVolume => _settings.masterVolume;

        /// <summary>当前生效的音乐/环境音量（0..1）。</summary>
        public float MusicVolume => _settings.musicVolume;

        /// <summary>当前生效的音效音量（0..1）。</summary>
        public float SfxVolume => _settings.sfxVolume;

        /// <summary>当前是否处于轮盘压低声场模式。</summary>
        public bool IsRouletteDucked => _duckMultiplier < 0.99f;

        /// <summary>当前是否处于扣扳机非心跳绝对静音窗口。</summary>
        public bool IsTriggerSilenced => _hardSilenceNonHeartbeat;

        /// <summary>当前绑定的全局 AudioMixer 资产。</summary>
        public AudioMixer? Mixer => _mixer;

        /// <summary>供语音模块使用的 Voice 混音组。</summary>
        public AudioMixerGroup? VoiceMixerGroup => _voiceGroup;

        /// <summary>全局唯一运行中音频导演引用（DontDestroyOnLoad 常驻）。</summary>
        public static AudioDirector? Active { get; private set; }

        /// <summary>确保存在全局唯一常驻 AudioDirector 单例，并按需补绑资源库与混音器。</summary>
        public static AudioDirector EnsureGlobalInstance(
            AudioBank? bank,
            AudioMixer? mixer = null,
            string? settingsPathOverride = null)
        {
            if (Active != null)
            {
                Active.Configure(bank ?? Active._bank, settingsPathOverride ?? Active._settingsPathOverride, mixer ?? Active._mixer);
                return Active;
            }

            GameObject go = new GameObject("AudioDirector");
            DontDestroyOnLoad(go);
            AudioDirector dir = go.AddComponent<AudioDirector>();
            dir.Configure(bank, settingsPathOverride, mixer);
            return dir;
        }

        /// <summary>显式配置音频资源库、可选设置路径与混音器（供启动入口与单元测试调用）。</summary>
        public void Configure(AudioBank? bank, string? settingsPathOverride = null, AudioMixer? mixer = null)
        {
            if (bank != null) _bank = bank;
            if (mixer != null) _mixer = mixer;
            if (settingsPathOverride != null) _settingsPathOverride = settingsPathOverride;
            EnsureInitialized();
            BindMixerReferences();
            ApplyVolumes();
        }

        /// <summary>播放指定音效（支持 3D 空间位置，禁止在业务代码中直接调用 AudioSource.Play）。</summary>
        public void Play(SfxId id, Vector3 position)
        {
            EnsureInitialized();
            if (_bank == null || !_bank.TryGet(id, out SfxEntry entry) || entry.Clip == null) return;
            if (_hardSilenceNonHeartbeat && id != SfxId.RouletteHeartbeat) return;

            int slot = _poolCursor;
            _poolCursor = (_poolCursor + 1) % SfxPoolSize;
            AudioSource src = _sfxPool[slot];
            if (src == null) return;

            _sfxPoolIds[slot] = id;
            _sfxPoolBaseScales[slot] = entry.VolumeScale;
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

        /// <summary>扣扳机 0.5s 绝对静音窗口（立即静音 _sfxPool 中全部非心跳在播音效，只保留心跳声）。</summary>
        public void SetTriggerSilence(bool silent)
        {
            EnsureInitialized();
            _hardSilenceNonHeartbeat = silent;
            if (silent)
            {
                for (int i = 0; i < SfxPoolSize; i++)
                {
                    AudioSource? src = _sfxPool[i];
                    if (src == null) continue;
                    if (_sfxPoolIds[i] != SfxId.RouletteHeartbeat)
                    {
                        src.Stop();
                        src.volume = 0f;
                    }
                }
            }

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

        /// <summary>读取指定混音器暴露参数的当前分贝值（供验收与诊断读取）。</summary>
        public bool TryGetMixerVolumeDb(string paramName, out float db)
        {
            if (_mixer != null && _mixer.GetFloat(paramName, out db)) return true;
            db = -80f;
            return false;
        }

        /// <summary>统计当前仍在播放中的非心跳 SFX 槽位数量（供 SetTriggerSilence 验收断言）。</summary>
        public int CountPlayingNonHeartbeatSfx()
        {
            int count = 0;
            for (int i = 0; i < SfxPoolSize; i++)
            {
                AudioSource? src = _sfxPool[i];
                if (src != null && src.isPlaying && _sfxPoolIds[i] != SfxId.RouletteHeartbeat) count++;
            }

            return count;
        }

        /// <summary>查询当前主菜单/牌桌背景乐或环境音的实时输出音量（供静音验收）。</summary>
        public float GetEffectiveMusicOutputVolume()
        {
            float amb = _ambientSource != null ? _ambientSource.volume : 0f;
            float mus = _musicSource != null ? _musicSource.volume : 0f;
            return Mathf.Max(amb, mus);
        }

        /// <summary>查询当前是否有任意内部音源正在播放（供主菜单音效验收）。</summary>
        public bool IsAnySourcePlaying()
        {
            if (_ambientSource != null && _ambientSource.isPlaying) return true;
            if (_musicSource != null && _musicSource.isPlaying) return true;
            for (int i = 0; i < SfxPoolSize; i++)
            {
                if (_sfxPool[i] != null && _sfxPool[i].isPlaying) return true;
            }

            return false;
        }

        /// <summary>开启主菜单背景乐（不依赖 Table.unity，确保进桌前与离桌后主菜单均有声）。</summary>
        public void StartMenuAmbience()
        {
            EnsureInitialized();
            _hardSilenceNonHeartbeat = false;
            _duckMultiplier = 1f;
            if (_defaultSnapshot != null) _defaultSnapshot.TransitionTo(0.1f);
            if (_bank != null && _musicSource != null && _bank.MusicClip != null && !_musicSource.isPlaying)
            {
                _musicSource.clip = _bank.MusicClip;
                _musicSource.Play();
            }

            ApplyVolumes();
        }

        /// <summary>离桌返回主菜单时恢复主菜单音频状态（停止酒吧环境噪、保留菜单 BGM、解除压低与静音窗口）。</summary>
        public void RestoreMenuAudio()
        {
            EnsureInitialized();
            _hardSilenceNonHeartbeat = false;
            _duckMultiplier = 1f;
            if (_defaultSnapshot != null) _defaultSnapshot.TransitionTo(0.15f);
            if (_ambientSource != null && _ambientSource.isPlaying) _ambientSource.Stop();
            StartMenuAmbience();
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
            if (Active != null && Active != this)
            {
                Destroy(gameObject);
                return;
            }

            Active = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
            EnsureInitialized();
        }

        private void OnApplicationQuit()
        {
            _applicationQuitting = true;
        }

        private void OnDestroy()
        {
            if (Active == this && (_applicationQuitting || !Application.isPlaying))
            {
                Active = null;
            }
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _settings = AudioSettingsStore.Load(_settingsPathOverride);

            _ambientSource = GetOrCreateChildSource("AmbientSource", loop: true);
            _musicSource = GetOrCreateChildSource("MusicSource", loop: true);
            for (int i = 0; i < SfxPoolSize; i++)
            {
                _sfxPool[i] = GetOrCreateChildSource("SfxVoice_" + i, loop: false);
                _sfxPoolBaseScales[i] = 1f;
            }

            BindMixerReferences();
            ApplyVolumes();
        }

        private void BindMixerReferences()
        {
            if (_mixer == null) return;

            AudioMixerGroup[] musicGroups = _mixer.FindMatchingGroups("Music");
            _musicGroup = musicGroups.Length > 0 ? musicGroups[0] : null;
            AudioMixerGroup[] sfxGroups = _mixer.FindMatchingGroups("SFX");
            _sfxGroup = sfxGroups.Length > 0 ? sfxGroups[0] : null;
            AudioMixerGroup[] voiceGroups = _mixer.FindMatchingGroups("Voice");
            _voiceGroup = voiceGroups.Length > 0 ? voiceGroups[0] : null;

            if (_defaultSnapshot == null) _defaultSnapshot = _mixer.FindSnapshot("Default");
            if (_rouletteSnapshot == null) _rouletteSnapshot = _mixer.FindSnapshot("Roulette");

            if (_ambientSource != null && _musicGroup != null) _ambientSource.outputAudioMixerGroup = _musicGroup;
            if (_musicSource != null && _musicGroup != null) _musicSource.outputAudioMixerGroup = _musicGroup;
            for (int i = 0; i < SfxPoolSize; i++)
            {
                if (_sfxPool[i] != null && _sfxGroup != null) _sfxPool[i].outputAudioMixerGroup = _sfxGroup;
            }
        }

        private AudioSource GetOrCreateChildSource(string childName, bool loop)
        {
            Transform? existing = transform.Find(childName);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(childName);
                go.transform.SetParent(transform, false);
            }

            AudioSource src = go.GetComponent<AudioSource>();
            if (src == null) src = go.AddComponent<AudioSource>();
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

            for (int i = 0; i < SfxPoolSize; i++)
            {
                AudioSource? src = _sfxPool[i];
                if (src == null) continue;
                bool isHeartbeat = _sfxPoolIds[i] == SfxId.RouletteHeartbeat;
                if (_hardSilenceNonHeartbeat && !isHeartbeat)
                {
                    src.volume = 0f;
                    continue;
                }

                bool isRouletteSfx = _sfxPoolIds[i] >= SfxId.RouletteSpin;
                float duck = isRouletteSfx ? 1f : _duckMultiplier;
                src.volume = Mathf.Clamp01(_settings.masterVolume * _settings.sfxVolume * _sfxPoolBaseScales[i] * duck);
            }

            if (_mixer != null)
            {
                SetMixerDb("MasterVol", _settings.masterVolume);
                SetMixerDb("MusicVol", _settings.musicVolume);
                SetMixerDb("SfxVol", _settings.sfxVolume);
                SetMixerDb("VoiceVol", _settings.masterVolume);
            }
        }

        private void SetMixerDb(string paramName, float linear)
        {
            float db = linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;
            _mixer?.SetFloat(paramName, db);
        }
    }
}
