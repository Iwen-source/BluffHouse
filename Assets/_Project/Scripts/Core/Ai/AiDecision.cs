#nullable enable

using System;

namespace BluffHouse.Core.Ai
{
    /// <summary>AI 决策动作类型。</summary>
    public enum AiAction
    {
        /// <summary>打出手牌。</summary>
        Play = 0,

        /// <summary>质疑上一手出牌者。</summary>
        Challenge = 1,

        /// <summary>手牌为空时过牌。</summary>
        Pass = 2
    }

    /// <summary>AI 单回合决策结果。</summary>
    public readonly struct AiDecision
    {
        /// <summary>选定动作类型。</summary>
        public AiAction Action { get; }

        /// <summary>Action == Play 时要打出的牌 Id 数组。</summary>
        public int[] CardIds { get; }

        /// <summary>用于调试事件的一句话决策理由。</summary>
        public string Reason { get; }

        /// <summary>初始化 AI 决策结果。</summary>
        public AiDecision(AiAction action, int[]? cardIds, string reason)
        {
            Action = action;
            CardIds = cardIds ?? Array.Empty<int>();
            Reason = reason ?? string.Empty;
        }
    }
}
