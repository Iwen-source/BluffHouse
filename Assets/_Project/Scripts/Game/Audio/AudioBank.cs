#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

namespace BluffHouse.Game.Audio
{
    /// <summary>单条音效映射条目（供 ScriptableObject 序列化）。</summary>
    [Serializable]
    public struct SfxEntry
    {
        [SerializeField] private SfxId _id;
        [SerializeField] private AudioClip? _clip;
        [SerializeField] private float _volumeScale;

        /// <summary>音效标识。</summary>
        public SfxId Id => _id;
        /// <summary>对应音频剪辑。</summary>
        public AudioClip? Clip => _clip;
        /// <summary>单条音量微调系数。</summary>
        public float VolumeScale => _volumeScale > 0f ? _volumeScale : 1f;

        /// <summary>初始化序列化条目。</summary>
        public SfxEntry(SfxId id, AudioClip? clip, float volumeScale = 1f)
        {
            _id = id;
            _clip = clip;
            _volumeScale = volumeScale;
        }
    }

    /// <summary>集中序列化音频资源库（杜绝运行时 Resources.Load）。</summary>
    [CreateAssetMenu(fileName = "AudioBank", menuName = "BluffHouse/Audio Bank")]
    public sealed class AudioBank : ScriptableObject
    {
        [SerializeField] private List<SfxEntry> _sfxEntries = new List<SfxEntry>();
        [SerializeField] private AudioClip? _ambientClip;
        [SerializeField] private AudioClip? _musicClip;

        private Dictionary<SfxId, SfxEntry>? _lookup;

        /// <summary>酒吧包间环境底噪循环剪辑。</summary>
        public AudioClip? AmbientClip => _ambientClip;

        /// <summary>对局低音提琴循环背景音乐剪辑。</summary>
        public AudioClip? MusicClip => _musicClip;

        /// <summary>已配置的交互与轮盘音效条目只读列表。</summary>
        public IReadOnlyList<SfxEntry> Entries => _sfxEntries;

        /// <summary>通过 Editor 构建工具批量写入音效与音乐引用。</summary>
        public void SetAssets(List<SfxEntry> entries, AudioClip? ambient, AudioClip? music)
        {
            _sfxEntries = entries ?? new List<SfxEntry>();
            _ambientClip = ambient;
            _musicClip = music;
            _lookup = null;
        }

        /// <summary>按 SfxId 查询对应音效条目。</summary>
        public bool TryGet(SfxId id, out SfxEntry entry)
        {
            if (_lookup == null)
            {
                _lookup = new Dictionary<SfxId, SfxEntry>(_sfxEntries.Count);
                for (int i = 0; i < _sfxEntries.Count; i++)
                {
                    _lookup[_sfxEntries[i].Id] = _sfxEntries[i];
                }
            }

            return _lookup.TryGetValue(id, out entry);
        }
    }
}
