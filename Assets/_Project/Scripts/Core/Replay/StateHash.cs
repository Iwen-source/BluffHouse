#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;

namespace BluffHouse.Core.Replay
{
    /// <summary>确定性对局状态哈希计算器（64 位 FNV-1a + 稳定排序，跨进程结果完全一致）。</summary>
    public static class StateHash
    {
        private const ulong FnvOffsetBasis = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        /// <summary>计算当前状态机的确定性 64 位 FNV-1a 十六进制摘要。</summary>
        /// <param name="machine">目标对局状态机。</param>
        public static string Compute(MatchStateMachine machine)
        {
            if (machine == null)
            {
                throw new ArgumentNullException(nameof(machine));
            }

            ulong hash = FnvOffsetBasis;

            MixInt(ref hash, (int)machine.Phase);
            MixInt(ref hash, machine.CurrentTurn.TurnSeq);
            MixInt(ref hash, machine.CurrentTurn.Seat);
            MixInt(ref hash, (int)machine.CurrentTurn.TargetRank);
            MixInt(ref hash, machine.CurrentTurn.Lap);
            MixInt(ref hash, machine.DeckDrawCount);
            MixInt(ref hash, machine.DeckDiscardCount);
            MixInt(ref hash, machine.TableCardCount);

            IReadOnlyList<PlayerState> players = machine.Players;
            MixInt(ref hash, players.Count);

            for (int i = 0; i < players.Count; i++)
            {
                PlayerState player = players[i];
                MixInt(ref hash, player.Seat);
                MixInt(ref hash, player.IsAlive ? 1 : 0);

                IReadOnlyList<Card> hand = player.Hand;
                int[] sortedIds = new int[hand.Count];
                for (int c = 0; c < hand.Count; c++)
                {
                    sortedIds[c] = hand[c].Id;
                }

                Array.Sort(sortedIds);
                MixInt(ref hash, sortedIds.Length);
                for (int c = 0; c < sortedIds.Length; c++)
                {
                    MixInt(ref hash, sortedIds[c]);
                }
            }

            return hash.ToString("X16", CultureInfo.InvariantCulture);
        }

        private static void MixInt(ref ulong hash, int value)
        {
            unchecked
            {
                uint u = (uint)value;
                MixByte(ref hash, (byte)(u & 0xFFU));
                MixByte(ref hash, (byte)((u >> 8) & 0xFFU));
                MixByte(ref hash, (byte)((u >> 16) & 0xFFU));
                MixByte(ref hash, (byte)((u >> 24) & 0xFFU));
            }
        }

        private static void MixByte(ref ulong hash, byte b)
        {
            unchecked
            {
                hash ^= b;
                hash *= FnvPrime;
            }
        }
    }
}
