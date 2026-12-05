#nullable enable

using System;
using System.IO;
using UnityEngine;

namespace BluffHouse.Game.Audio
{
    /// <summary>持久化用户设置数据结构（写入 Application.persistentDataPath/settings.json）。</summary>
    [Serializable]
    public struct AudioSettingsData
    {
        /// <summary>主音量（0..1）。</summary>
        public float masterVolume;
        /// <summary>背景音乐与环境音量（0..1）。</summary>
        public float musicVolume;
        /// <summary>交互与轮盘音效音量（0..1）。</summary>
        public float sfxVolume;
        /// <summary>界面语言代码（zh-Hans 或 en）。</summary>
        public string languageCode;
        /// <summary>语音是否为自由麦（false 表示默认按键说话 V）。</summary>
        public bool voiceFreeMic;
        /// <summary>新手引导是否已完成或跳过。</summary>
        public bool tutorialCompleted;
        /// <summary>全局帧率上限（仅支持 60 / 120 / 144，默认 120）。</summary>
        public int targetFrameRate;

        /// <summary>创建默认平衡配置。</summary>
        public static AudioSettingsData CreateDefault()
        {
            return new AudioSettingsData
            {
                masterVolume = 0.85f,
                musicVolume = 0.60f,
                sfxVolume = 0.90f,
                languageCode = "zh-Hans",
                voiceFreeMic = false,
                tutorialCompleted = false,
                targetFrameRate = 120
            };
        }
    }

    /// <summary>负责将音量、语言、语音模式与新手引导状态安全读写到 settings.json。</summary>
    public static class AudioSettingsStore
    {
        private const string FileName = "settings.json";

        /// <summary>累计落盘写文件次数（供设置滑条防高频写盘验收）。</summary>
        public static int SaveCallCount { get; private set; }

        /// <summary>重置写盘次数统计（仅供测试使用）。</summary>
        public static void ResetSaveCallCountForTest() => SaveCallCount = 0;

#if UNITY_INCLUDE_TESTS
        /// <summary>供 PlayMode 测试临时替换默认设置文件路径。</summary>
        public static string? SettingsPathOverrideForTests { get; set; }
#endif

        /// <summary>获取默认 settings.json 绝对路径。</summary>
        public static string DefaultPath =>
#if UNITY_INCLUDE_TESTS
            SettingsPathOverrideForTests ??
#endif
            Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>从指定路径读取用户设置（缺失或损坏时回退默认值）。</summary>
        public static AudioSettingsData Load(string? pathOverride = null)
        {
            string path = string.IsNullOrEmpty(pathOverride) ? DefaultPath : pathOverride!;
            try
            {
                if (!File.Exists(path)) return AudioSettingsData.CreateDefault();
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return AudioSettingsData.CreateDefault();
                AudioSettingsData data = JsonUtility.FromJson<AudioSettingsData>(json);
                return Sanitize(data);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[AudioSettingsStore] Load failed, using defaults: " + ex.Message);
                return AudioSettingsData.CreateDefault();
            }
        }

        /// <summary>将用户设置写入 settings.json。</summary>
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

                string json = JsonUtility.ToJson(Sanitize(data), true);
                File.WriteAllText(path, json);
                SaveCallCount++;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[AudioSettingsStore] Save failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>将帧率上限归一化至合法档位（60 / 120 / 144，非法或未设置一律回退 120）。</summary>
        public static int NormalizeFrameRate(int fps)
        {
            if (fps == 60 || fps == 120 || fps == 144) return fps;
            return 120;
        }

        private static AudioSettingsData Sanitize(AudioSettingsData data)
        {
            data.masterVolume = Mathf.Clamp01(data.masterVolume);
            data.musicVolume = Mathf.Clamp01(data.musicVolume);
            data.sfxVolume = Mathf.Clamp01(data.sfxVolume);
            if (string.IsNullOrWhiteSpace(data.languageCode)) data.languageCode = "zh-Hans";
            data.targetFrameRate = NormalizeFrameRate(data.targetFrameRate);
            return data;
        }
    }
}
