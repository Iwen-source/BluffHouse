#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>确定性伪随机数生成器（SplitMix64），算法自包含，跨平台结果完全一致。</summary>
    public sealed class DeterministicRng
    {
        private ulong _state;

        /// <summary>初始化确定性随机数生成器。</summary>
        /// <param name="seed">随机种子。</param>
        public DeterministicRng(int seed)
        {
            Seed = seed;
            // 将 32 位有符号种子映射到非退化的 64 位初始状态
            _state = unchecked((ulong)(uint)seed) ^ 0x9E3779B97F4A7C15UL;
            if (_state == 0UL)
            {
                _state = 0xD1B54A32D192ED03UL;
            }
        }

        /// <summary>初始随机种子。</summary>
        public int Seed { get; }

        /// <summary>返回 [0, maxExclusive) 范围内的确定性随机整数。</summary>
        /// <param name="maxExclusive">上界（不含），必须大于 0。</param>
        public int Next(int maxExclusive)
        {
            if (maxExclusive <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "上界必须大于 0。");
            }

            if (maxExclusive == 1)
            {
                return 0;
            }

            ulong bound = (ulong)maxExclusive;
            ulong threshold = unchecked(0UL - bound) % bound;

            while (true)
            {
                ulong value = NextUInt64();
                if (value >= threshold)
                {
                    return (int)(value % bound);
                }
            }
        }

        /// <summary>使用 Fisher-Yates 算法就地确定性洗牌。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="list">待洗牌的可变列表。</param>
        public void Shuffle<T>(IList<T> list) => Shuffle(list, Next);

        internal static void Shuffle<T>(IList<T> list, Func<int, int> next)
        {
            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = next(i + 1);
                T temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
        }

        private ulong NextUInt64()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                ulong z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
