#nullable enable

namespace BluffHouse.Core.Ai
{
    /// <summary>可解释 AI 策略大脑接口。</summary>
    public interface IAiBrain
    {
        /// <summary>根据公开信息与自身手牌做出本回合决策。</summary>
        /// <param name="observation">不包含任何隐藏信息的观测对象。</param>
        AiDecision Decide(AiObservation observation);
    }
}
