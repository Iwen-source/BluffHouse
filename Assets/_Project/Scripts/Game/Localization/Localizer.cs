#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BluffHouse.Game.Localization
{
    /// <summary>轻量化 CSV 本地化字典：由序列化 TextAsset 装载（严禁使用 Resources.Load）。</summary>
    public static class Localizer
    {
        private static readonly Dictionary<string, string> Entries = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>当前已加载的词条数量。</summary>
        public static int EntryCount => Entries.Count;

        /// <summary>从 Unity TextAsset 装载 CSV 本地化表。</summary>
        public static void LoadFromAsset(TextAsset? csvAsset)
        {
            if (csvAsset == null || string.IsNullOrEmpty(csvAsset.text)) return;
            LoadFromCsv(csvAsset.text);
        }

        /// <summary>从 CSV 纯文本解析 key,value 词条并覆盖更新内存字典。</summary>
        public static void LoadFromCsv(string csvText)
        {
            if (string.IsNullOrWhiteSpace(csvText)) return;
            string[] lines = csvText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                int comma = line.IndexOf(',');
                if (comma <= 0) continue;
                string key = line.Substring(0, comma).Trim();
                if (i == 0 && string.Equals(key, "key", StringComparison.OrdinalIgnoreCase)) continue;
                string val = line.Substring(comma + 1).Trim();
                if (val.Length >= 2 && val[0] == '"' && val[val.Length - 1] == '"')
                {
                    val = val.Substring(1, val.Length - 2).Replace("\"\"", "\"");
                }

                Entries[key] = val;
            }
        }

        /// <summary>检查本地化表是否包含指定键。</summary>
        public static bool HasKey(string key) => !string.IsNullOrEmpty(key) && Entries.ContainsKey(key);

        /// <summary>按键获取本地化文本（缺键时原样返回键名以便一眼排查遗漏）。</summary>
        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            return Entries.TryGetValue(key, out string? value) ? value : key;
        }

        /// <summary>按键获取模板文本并按 InvariantCulture 填充占位参数。</summary>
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
    }
}
