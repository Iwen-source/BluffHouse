#nullable enable

using System.Text;

namespace BluffHouse.Core
{
    /// <summary>玩家昵称清洗纯函数工具（对应边界规则 R18）。</summary>
    public static class NameSanitizer
    {
        /// <summary>允许的最大昵称字符数。</summary>
        public const int MaxLength = 16;

        /// <summary>昵称清洗为空时的默认兜底名称。</summary>
        public const string DefaultFallback = "Player";

        /// <summary>过滤控制字符与零宽字符、去除首尾空白并截断至 16 字符。</summary>
        /// <param name="rawName">原始输入昵称。</param>
        /// <returns>清洗后的安全昵称。</returns>
        public static string Sanitize(string? rawName)
        {
            if (string.IsNullOrEmpty(rawName))
            {
                return DefaultFallback;
            }

            StringBuilder sb = new StringBuilder(MaxLength);
            for (int i = 0; i < rawName!.Length; i++)
            {
                char ch = rawName[i];
                if (char.IsControl(ch) || ch == '\u200B' || ch == '\u200C' || ch == '\u200D' || ch == '\uFEFF')
                {
                    continue;
                }

                sb.Append(ch);
            }

            string trimmed = sb.ToString().Trim();
            if (trimmed.Length == 0)
            {
                return DefaultFallback;
            }

            if (trimmed.Length > MaxLength)
            {
                return trimmed.Substring(0, MaxLength);
            }

            return trimmed;
        }
    }
}
