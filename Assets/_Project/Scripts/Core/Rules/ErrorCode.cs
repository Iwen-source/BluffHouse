#nullable enable

namespace BluffHouse.Core
{
    /// <summary>规则校验错误码枚举。</summary>
    public enum ErrorCode
    {
        /// <summary>无错误。</summary>
        None = 0,

        /// <summary>当前不是该座位的行动回合。</summary>
        NotYourTurn = 1,

        /// <summary>提交的回合序号已过期或与当前回合不匹配。</summary>
        StaleTurn = 2,

        /// <summary>出牌张数不合法（为 0、超过上限或超过手牌数）。</summary>
        IllegalCardCount = 3,

        /// <summary>出牌中包含不在手牌中的牌或存在重复牌。</summary>
        CardNotInHand = 4,

        /// <summary>声明点数不合法。</summary>
        IllegalClaim = 5,

        /// <summary>不能质疑自己刚打出的牌。</summary>
        CannotChallengeSelf = 6,

        /// <summary>当前桌上没有上一手牌可供质疑。</summary>
        NoPreviousPlay = 7,

        /// <summary>对局已结束。</summary>
        MatchEnded = 8,

        /// <summary>内部状态错误。</summary>
        Internal = 9,

        /// <summary>当前对局阶段不允许执行该操作。</summary>
        InvalidPhase = 10
    }
}
