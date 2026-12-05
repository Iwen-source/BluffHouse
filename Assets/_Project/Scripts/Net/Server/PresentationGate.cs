#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Core;

namespace BluffHouse.Net.Server
{
    /// <summary>服务端权威演出冷却门控：基于时间戳非阻塞推进，禁止任何 Thread.Sleep / Task.Delay。</summary>
    public sealed class PresentationGate
    {
        /// <summary>发牌演出冷却（1.0s）。</summary>
        public const long DealWindowMs = 1000L;

        /// <summary>出牌演出冷却（0.5s）。</summary>
        public const long PlayWindowMs = 500L;

        /// <summary>质疑翻牌演出冷却（1.55s）。</summary>
        public const long ChallengeRevealWindowMs = 1550L;

        /// <summary>轮盘转膛演出冷却（1.39s）。</summary>
        public const long RouletteSpinWindowMs = 1390L;

        /// <summary>轮盘开枪结算演出冷却（1.85s）。</summary>
        public const long RouletteShotWindowMs = 1850L;

        /// <summary>回合重开演出冷却（1.0s）。</summary>
        public const long RoundResetWindowMs = 1000L;

        /// <summary>AI 最小思考延迟（1.0s）。</summary>
        public const long AiThinkMinMs = 1000L;

        /// <summary>AI 最大思考延迟（1.8s）。</summary>
        public const long AiThinkMaxMs = 1800L;

        private long _releaseUnixMs;

        /// <summary>下一次允许推进的权威时间戳（Unix 毫秒）。</summary>
        public long ReleaseUnixMs => _releaseUnixMs;

        /// <summary>当前时刻是否仍处于演出冷却窗口内。</summary>
        public bool IsLocked(long nowMs) => nowMs < _releaseUnixMs;

        /// <summary>重置门控到指定基准时刻。</summary>
        public void Reset(long nowMs)
        {
            _releaseUnixMs = nowMs;
        }

        /// <summary>根据本批领域事件计算并累加演出冷却窗口，返回新的释放时刻。</summary>
        public long ExtendForEvents(long nowMs, IReadOnlyList<DomainEvent> events, float delayScale, out long addedWindowMs)
        {
            long rawMs = ComputeRawWindowMs(events);
            addedWindowMs = ScaleDuration(rawMs, delayScale);
            if (addedWindowMs <= 0L)
            {
                if (_releaseUnixMs < nowMs) _releaseUnixMs = nowMs;
                return _releaseUnixMs;
            }

            long baseMs = _releaseUnixMs > nowMs ? _releaseUnixMs : nowMs;
            _releaseUnixMs = baseMs + addedWindowMs;
            return _releaseUnixMs;
        }

        /// <summary>计算确定性 AI 思考延迟（1.0s ~ 1.8s，仅依赖 roundIndex 与 seat 的确定性哈希，重放一致）。</summary>
        public static long ComputeAiThinkDelayMs(int roundIndex, int seat, float delayScale)
        {
            if (delayScale <= 0f) return 0L;
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)roundIndex) * 16777619u;
                h = (h ^ (uint)(seat + 17)) * 16777619u;
                h ^= h >> 16;
                h *= 0x85ebca6bu;
                h ^= h >> 13;
                long span = AiThinkMaxMs - AiThinkMinMs + 1L;
                long raw = AiThinkMinMs + (long)(h % (ulong)span);
                return ScaleDuration(raw, delayScale);
            }
        }

        /// <summary>汇总一批领域事件对应的权威演出冷却原始时长（毫秒）。</summary>
        public static long ComputeRawWindowMs(IReadOnlyList<DomainEvent> events)
        {
            long total = 0L;
            bool hasDeal = false;
            for (int i = 0; i < events.Count; i++)
            {
                switch (events[i])
                {
                    case CardsDealt _:
                        if (!hasDeal)
                        {
                            hasDeal = true;
                            total += DealWindowMs;
                        }

                        break;
                    case PlayAccepted _:
                        total += PlayWindowMs;
                        break;
                    case ChallengeResolved _:
                        total += ChallengeRevealWindowMs;
                        break;
                    case RouletteResult _:
                        total += RouletteSpinWindowMs + RouletteShotWindowMs;
                        break;
                    case RoundReset _:
                        total += RoundResetWindowMs;
                        break;
                }
            }

            return total;
        }

        private static long ScaleDuration(long rawMs, float scale)
        {
            if (scale <= 0f || rawMs <= 0L) return 0L;
            return (long)Math.Round(rawMs * (double)scale);
        }
    }
}
