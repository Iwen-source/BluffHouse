#nullable enable

using UnityEngine;

namespace BluffHouse.Game.Localization
{
    /// <summary>双语本地化表配置资产（Assets/_Project/Settings/Localization/StringTable.settings.asset）。</summary>
    [CreateAssetMenu(fileName = "StringTable.settings", menuName = "BluffHouse/String Table Settings")]
    public sealed class StringTableSettings : ScriptableObject
    {
        [SerializeField] private TextAsset? _zhHansCsv;
        [SerializeField] private TextAsset? _enCsv;
        [SerializeField] private string _defaultLanguage = Localizer.LangZhHans;

        /// <summary>简体中文 CSV 资源。</summary>
        public TextAsset? ZhHansCsv => _zhHansCsv;

        /// <summary>英文 CSV 资源。</summary>
        public TextAsset? EnCsv => _enCsv;

        /// <summary>默认语言代码。</summary>
        public string DefaultLanguage => string.IsNullOrEmpty(_defaultLanguage) ? Localizer.LangZhHans : _defaultLanguage;

        /// <summary>由 Editor 构建工具写入双语 CSV 序列化引用。</summary>
        public void SetTables(TextAsset? zhHansCsv, TextAsset? enCsv, string defaultLanguage = Localizer.LangZhHans)
        {
            _zhHansCsv = zhHansCsv;
            _enCsv = enCsv;
            _defaultLanguage = string.IsNullOrEmpty(defaultLanguage) ? Localizer.LangZhHans : defaultLanguage;
        }
    }
}
