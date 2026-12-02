#nullable enable

namespace BluffHouse.Game.Meta
{
    /// <summary>8 个标准成就 API 名称常量（与 Steamworks 后台 API 名严格一致）。</summary>
    public static class AchievementId
    {
        /// <summary>首次获胜。</summary>
        public const string FirstWin = "FIRST_WIN";
        /// <summary>一整局没说谎并获胜。</summary>
        public const string WinWithoutLying = "WIN_WITHOUT_LYING";
        /// <summary>连续 3 次质疑成功。</summary>
        public const string CalledThreeInARow = "CALLED_THREE_IN_A_ROW";
        /// <summary>单局存活 5 次轮盘。</summary>
        public const string SurviveFiveSpins = "SURVIVE_FIVE_SPINS";
        /// <summary>最后一张牌时被质疑并翻盘获胜。</summary>
        public const string WinWithOneCard = "WIN_WITH_ONE_CARD";
        /// <summary>4 人局全员真实玩家完成一局。</summary>
        public const string FullHouse = "FULL_HOUSE";
        /// <summary>当地时间 02:00–05:00 完成一局。</summary>
        public const string NightOwl = "NIGHT_OWL";
        /// <summary>只剩 2 人且自己 0 手牌时获胜。</summary>
        public const string Comeback = "COMEBACK";

        /// <summary>全部 8 个成就的固定顺序只读数组。</summary>
        public static readonly string[] All =
        {
            FirstWin,
            WinWithoutLying,
            CalledThreeInARow,
            SurviveFiveSpins,
            WinWithOneCard,
            FullHouse,
            NightOwl,
            Comeback
        };

        /// <summary>判断给定字符串是否为合法的 8 成就 API 名之一。</summary>
        public static bool IsValid(string? apiName)
        {
            if (string.IsNullOrEmpty(apiName)) return false;
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i] == apiName) return true;
            }

            return false;
        }
    }
}
