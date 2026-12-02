#nullable enable

using System;
using System.IO;
using UnityEngine;

namespace BluffHouse.Game.Audio
{
    /// <summary>持久化音频设置数据结构（写入 Application.persistentDataPath/settings.json）。</summary>
    [Serializable]
    public struct AudioSettingsData
    {
        /// <summary>主音量（0..1）。</summary>
        public float masterVolume;
        /// <summary>背景音乐与环境音量（0..1）。</summary>
        public float musicVolume;
        /// <summary>交互与轮盘音效音量（0..1）。</summary>
        public float sfxVolume;

        /// <summary>创建默认平衡音量配置。</summary>
        public static AudioSettingsData CreateDefault()
        {
            return new AudioSettingsData
            {
                masterVolume = 0.85f,
                musicVolume = 0.60f,
                sfxVolume = 0.90f
            };
        }
    }

    /// <summary>负责将三条音量设置安全读写到 settings.json。</summary>
    public static class AudioSettingsStore
    {
        private const string FileName = "settings.json";

        /// <summary>获取默认 settings.json 绝对路径。</summary>
        public static string DefaultPath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>从指定路径读取音量设置（缺失或损坏时回退默认值）。</summary>
        public static AudioSettingsData Load(string? pathOverride = null)
        {
            string path = string.IsNullOrEmpty(pathOverride) ? DefaultPath : pathOverride!;
            try
            {
                if (!File.Exists(path)) return AudioSettingsData.CreateDefault();
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return AudioSettingsData.CreateDefault();
                AudioSettingsData data = JsonUtility.FromJson<AudioSettingsData>(json);
                return Clamp(data);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[AudioSettingsStore] Load failed, using defaults: " + ex.Message);
                return AudioSettingsData.CreateDefault();
            }
        }

        /// <summary>将三条音量设置写入 settings.json。</summary>
        public static bool Save(AudioSettingsData data, string? pathOverride = null)
        {
            string path = string.IsNullOrEmpty(pathOverride) ? DefaultPath : pathOverride!;
            try
            {
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonUtility.ToJson(Clamp(data), true);
                File.WriteAllText(path, json);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[AudioSettingsStore] Save failed: " + ex.Message);
                return false;
            }
        }

        private static AudioSettingsData Clamp(AudioSettingsData data)
        {
            data.masterVolume = Mathf.Clamp01(data.masterVolume);
            data.musicVolume = Mathf.Clamp01(data.musicVolume);
            data.sfxVolume = Mathf.Clamp01(data.sfxVolume);
            return data;
        }
    }
}
