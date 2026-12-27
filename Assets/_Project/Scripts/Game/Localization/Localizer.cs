#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BluffHouse.Game.Localization
{
    /// <summary>双语 CSV 本地化字典：支持简体中文与英文即时切换并通知 UI 刷新（杜绝运行时动态资源路径加载）。</summary>
    public static class Localizer
    {
        /// <summary>简体中文语言标识。</summary>
        public const string LangZhHans = "zh-Hans";
        /// <summary>英文语言标识。</summary>
        public const string LangEn = "en";

        private static readonly Dictionary<string, Dictionary<string, string>> Tables =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static string _currentLanguage = LangZhHans;

        /// <summary>当前激活的语言代码（zh-Hans 或 en）。</summary>
        public static string CurrentLanguage => _currentLanguage;

        /// <summary>当前语言已加载的词条数量。</summary>
        public static int EntryCount => GetActiveTable().Count;

        /// <summary>语言切换通知事件（参数为新语言代码）。</summary>
        public static event Action<string>? OnLanguageChanged;

        /// <summary>当前已注册的 OnLanguageChanged 监听者数量（供防泄漏验收）。</summary>
        public static int LanguageChangedListenerCount => OnLanguageChanged?.GetInvocationList().Length ?? 0;

        /// <summary>从双语配置资产一次性装载中英两份词表并切换至目标语言。</summary>
        public static void LoadFromSettings(StringTableSettings? settings, string? preferredLanguage = null)
        {
            if (settings == null) return;
            if (settings.ZhHansCsv != null) LoadLanguageAsset(LangZhHans, settings.ZhHansCsv);
            if (settings.EnCsv != null) LoadLanguageAsset(LangEn, settings.EnCsv);
            string target = !string.IsNullOrWhiteSpace(preferredLanguage) ? preferredLanguage! : settings.DefaultLanguage;
            SetLanguage(target);
        }

        /// <summary>从单个 Unity TextAsset 装载到默认简体中文表（兼容 M4 调用，避免覆盖其他已激活语言表）。</summary>
        public static void LoadFromAsset(TextAsset? csvAsset)
        {
            if (csvAsset == null || string.IsNullOrEmpty(csvAsset.text)) return;
            LoadLanguageAsset(LangZhHans, csvAsset);
        }

        /// <summary>从指定 TextAsset 装载到目标语言表。</summary>
        public static void LoadLanguageAsset(string languageCode, TextAsset? csvAsset)
        {
            if (csvAsset == null || string.IsNullOrEmpty(csvAsset.text)) return;
            LoadLanguageCsv(languageCode, csvAsset.text);
        }

        /// <summary>向当前语言表解析并写入 CSV 纯文本。</summary>
        public static void LoadFromCsv(string csvText) => LoadLanguageCsv(_currentLanguage, csvText);

        /// <summary>向指定语言表解析并写入 CSV 纯文本。</summary>
        public static void LoadLanguageCsv(string languageCode, string csvText)
        {
            if (string.IsNullOrWhiteSpace(languageCode) || string.IsNullOrWhiteSpace(csvText)) return;
            if (!Tables.TryGetValue(languageCode, out Dictionary<string, string>? dict))
            {
                dict = new Dictionary<string, string>(StringComparer.Ordinal);
                Tables[languageCode] = dict;
            }

            string[] lines = csvText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            bool headerChecked = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                int comma = line.IndexOf(',');
                if (comma <= 0) continue;
                string key = line.Substring(0, comma).Trim();
                if (!headerChecked)
                {
                    headerChecked = true;
                    if (string.Equals(key, "key", StringComparison.OrdinalIgnoreCase)) continue;
                }
                string val = line.Substring(comma + 1).Trim();
                if (val.Length >= 2 && val[0] == '"' && val[val.Length - 1] == '"')
                {
                    val = val.Substring(1, val.Length - 2).Replace("\"\"", "\"");
                }

                dict[key] = val;
            }
        }

        /// <summary>切换当前界面语言并即时广播刷新通知。</summary>
        public static void SetLanguage(string languageCode)
        {
            string normalized = string.Equals(languageCode, LangEn, StringComparison.OrdinalIgnoreCase)
                ? LangEn
                : LangZhHans;
            if (string.Equals(_currentLanguage, normalized, StringComparison.Ordinal))
            {
                OnLanguageChanged?.Invoke(_currentLanguage);
                return;
            }

            _currentLanguage = normalized;
            OnLanguageChanged?.Invoke(_currentLanguage);
        }

        /// <summary>获取指定语言表的全部键只读集合（供双向覆盖率测试核验）。</summary>
        public static IReadOnlyCollection<string> GetKeysForLanguage(string languageCode)
        {
            return Tables.TryGetValue(languageCode, out Dictionary<string, string>? dict)
                ? (IReadOnlyCollection<string>)dict.Keys
                : Array.Empty<string>();
        }

        /// <summary>检查当前语言表是否包含指定键。</summary>
        public static bool HasKey(string key) => !string.IsNullOrEmpty(key) && GetActiveTable().ContainsKey(key);

        /// <summary>按当前语言获取本地化文本（缺键时回退中文表，再缺返回键名）。</summary>
        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            Dictionary<string, string> active = GetActiveTable();
            if (active.TryGetValue(key, out string? value)) return value;
            if (Tables.TryGetValue(LangZhHans, out Dictionary<string, string>? zh) && zh.TryGetValue(key, out string? zhVal))
            {
                return zhVal;
            }

            return key;
        }

        /// <summary>按当前语言获取模板文本并以 InvariantCulture 填充参数。</summary>
        public static string Format(string key, params object[] args)
        {
            string template = Get(key);
            if (args == null || args.Length == 0) return template;
            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        private static Dictionary<string, string> GetActiveTable()
        {
            if (!Tables.TryGetValue(_currentLanguage, out Dictionary<string, string>? dict))
            {
                dict = new Dictionary<string, string>(StringComparer.Ordinal);
                Tables[_currentLanguage] = dict;
            }

            return dict;
        }
    }
}
