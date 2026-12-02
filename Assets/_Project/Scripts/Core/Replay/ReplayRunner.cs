#nullable enable

using System;

namespace BluffHouse.Core.Replay
{
    /// <summary>确定性回放重演器，验证任意录制对局能否精确复现相同终局状态。</summary>
    public static class ReplayRunner
    {
        /// <summary>重演回放记录并返回终局哈希；与 record.FinalStateHash 不一致时抛出 ReplayMismatchException。</summary>
        /// <param name="record">待重演的回放记录。</param>
        public static string ReplayAndVerify(ReplayRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            EventLog sink = new EventLog();
            MatchStateMachine machine = new MatchStateMachine(record.Config, record.Names, record.Seed, sink);
            machine.Start();

            for (int i = 0; i < record.Commands.Count; i++)
            {
                LoggedCommand cmd = record.Commands[i];
                CommandResult res;
                switch (cmd.Type)
                {
                    case LoggedCommandType.PlayCards:
                        res = machine.Submit(new PlayCardsCommand(cmd.TurnSeq, cmd.Seat, cmd.CardIds));
                        break;
                    case LoggedCommandType.Challenge:
                        res = machine.Submit(new ChallengeCommand(cmd.TurnSeq, cmd.Seat));
                        break;
                    case LoggedCommandType.Pass:
                        res = machine.Submit(new PassCommand(cmd.TurnSeq, cmd.Seat));
                        break;
                    default:
                        throw new InvalidOperationException("未知回放命令类型: " + cmd.Type);
                }

                if (!res.Ok)
                {
                    throw new InvalidOperationException(
                        "回放第 " + i + " 条命令执行失败: " + res.Code + " (TurnSeq=" + cmd.TurnSeq + ", Seat=" + cmd.Seat + ")");
                }
            }

            string actualHash = StateHash.Compute(machine);
            if (!string.Equals(actualHash, record.FinalStateHash, StringComparison.Ordinal))
            {
                throw new ReplayMismatchException(record.FinalStateHash, actualHash);
            }

            return actualHash;
        }
    }
}
