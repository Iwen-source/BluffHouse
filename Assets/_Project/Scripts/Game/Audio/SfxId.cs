#nullable enable

namespace BluffHouse.Game.Audio
{
    /// <summary>全局统一音效标识枚举（覆盖 12 交互音与 6 轮盘音）。</summary>
    public enum SfxId
    {
        /// <summary>发牌滑动音。</summary>
        Deal = 0,
        /// <summary>鼠标悬停卡牌轻擦音。</summary>
        CardHover = 1,
        /// <summary>选中手牌轻敲音。</summary>
        CardSelect = 2,
        /// <summary>卡牌落桌闷响。</summary>
        CardPlay = 3,
        /// <summary>翻牌展开音。</summary>
        CardFlip = 4,
        /// <summary>拍桌质疑重击音。</summary>
        Challenge = 5,
        /// <summary>最后 5 秒倒计时滴答音。</summary>
        TimerTick = 6,
        /// <summary>按钮点击确认音。</summary>
        ButtonClick = 7,
        /// <summary>轮次重置洗牌提示音。</summary>
        RoundReset = 8,
        /// <summary>对局胜利和弦。</summary>
        Victory = 9,
        /// <summary>对局落败低音。</summary>
        Defeat = 10,
        /// <summary>过牌轻敲音。</summary>
        Pass = 11,
        /// <summary>左轮弹巢旋转（1.8s）。</summary>
        RouletteSpin = 12,
        /// <summary>左轮开膛/合膛金属音。</summary>
        RouletteOpen = 13,
        /// <summary>扣扳机前 0.5s 静音期心跳声。</summary>
        RouletteHeartbeat = 14,
        /// <summary>左轮空枪咔哒与呼气。</summary>
        RouletteDryFire = 15,
        /// <summary>左轮实弹击发与耳鸣。</summary>
        RouletteGunshot = 16,
        /// <summary>弹壳落桌脆响。</summary>
        RouletteShell = 17
    }
}
