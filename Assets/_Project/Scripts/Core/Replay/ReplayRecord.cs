#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core.Replay
{
    /// <summary>回放日志中的命令类型。</summary>
    public enum LoggedCommandType
    {
        /// <summary>出牌命令。</summary>
        PlayCards = 0,

        /// <summary>质疑命令。</summary>
        Challenge = 1,

        /// <summary>过牌命令。</summary>
        Pass = 2
    }

    /// <summary>已记录的一条玩家或 AI 提交命令。</summary>
    public readonly struct LoggedCommand
    {
        /// <summary>提交时的回合序号。</summary>
        public int TurnSeq { get; }

        /// <summary>提交者座位号。</summary>
        public int Seat { get; }

        /// <summary>命令类型。</summary>
        public LoggedCommandType Type { get; }

        /// <summary>出牌时的牌 Id 数组（非出牌命令为空数组）。</summary>
        public int[] CardIds { get; }

        /// <summary>初始化回放命令记录。</summary>
        public LoggedCommand(int turnSeq, int seat, LoggedCommandType type, int[]? cardIds)
        {
            TurnSeq = turnSeq;
            Seat = seat;
            Type = type;
            CardIds = cardIds != null ? (int[])cardIds.Clone() : Array.Empty<int>();
        }
    }

    /// <summary>完整对局回放记录，包含种子、配置、命令序列与终局状态哈希。</summary>
    public sealed class ReplayRecord
    {
        /// <summary>对局随机种子。</summary>
        public int Seed { get; }

        /// <summary>对局规则配置。</summary>
        public MatchConfig Config { get; }

        /// <summary>玩家昵称数组。</summary>
        public string[] Names { get; }

        /// <summary>按执行顺序记录的全部命令列表。</summary>
        public IReadOnlyList<LoggedCommand> Commands { get; }

        /// <summary>录制结束时的确定性状态哈希。</summary>
        public string FinalStateHash { get; }

        /// <summary>初始化对局回放记录。</summary>
        public ReplayRecord(
            int seed,
            MatchConfig config,
            string[] names,
            IReadOnlyList<LoggedCommand> commands,
            string finalStateHash)
        {
            Seed = seed;
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Names = names != null ? (string[])names.Clone() : throw new ArgumentNullException(nameof(names));
            Commands = commands ?? throw new ArgumentNullException(nameof(commands));
            FinalStateHash = finalStateHash ?? string.Empty;
        }
    }

    /// <summary>回放重演后的状态哈希与预期不一致时抛出的异常。</summary>
    public sealed class ReplayMismatchException : Exception
    {
        /// <summary>预期终局哈希。</summary>
        public string ExpectedHash { get; }

        /// <summary>重演实际得到的终局哈希。</summary>
        public string ActualHash { get; }

        /// <summary>初始化回放不匹配异常。</summary>
        public ReplayMismatchException(string expectedHash, string actualHash)
            : base("回放哈希不一致：预期 " + expectedHash + "，实际 " + actualHash + "。")
        {
            ExpectedHash = expectedHash;
            ActualHash = actualHash;
        }
    }
}
