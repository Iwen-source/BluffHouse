#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Core.Ai;
using BluffHouse.Core.Replay;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>确定性回放与 FNV-1a 状态哈希单元测试。</summary>
    public sealed class ReplayTests
    {
        private static readonly string[] Names = { "Bayes", "GreedyA", "GreedyB", "Random" };

        private static ReplayRecord RecordOneMatch(int seed)
        {
            MatchConfig cfg = new MatchConfig();
            EventLog log = new EventLog();
            MatchStateMachine sm = new MatchStateMachine(cfg, Names, seed, log);
            sm.Start();

            AiPlayer[] players =
            {
                new AiPlayer(0, "Bayesian", new BayesianBrain(new DeterministicRng(seed ^ 0x111))),
                new AiPlayer(1, "Greedy", new GreedyBrain(new DeterministicRng(seed ^ 0x222))),
                new AiPlayer(2, "Greedy", new GreedyBrain(new DeterministicRng(seed ^ 0x333))),
                new AiPlayer(3, "Random", new RandomBrain(new DeterministicRng(seed ^ 0x444)))
            };

            List<LoggedCommand> commands = new List<LoggedCommand>(128);
            while (sm.Phase != MatchPhase.Ended)
            {
                int seat = sm.CurrentTurn.Seat;
                CommandResult res = players[seat].Act(sm, null, out LoggedCommand cmd);
                Assert.IsTrue(res.Ok);
                commands.Add(cmd);
                for (int i = 0; i < players.Length; i++)
                {
                    players[i].NotifyPublicEvents(res.Events);
                }
            }

            return new ReplayRecord(seed, cfg, Names, commands, StateHash.Compute(sm));
        }

        /// <summary>随机抽取 100 局完整对局进行回放重演，断言终局 FNV-1a 哈希 100% 一致。</summary>
        [Test]
        public void Replay_100_Matches_Should_Match_FinalStateHash_100Percent()
        {
            for (int i = 0; i < 100; i++)
            {
                int seed = 50000 + i;
                ReplayRecord record = RecordOneMatch(seed);
                string replayedHash = ReplayRunner.ReplayAndVerify(record);
                Assert.AreEqual(record.FinalStateHash, replayedHash, "第 " + i + " 局回放哈希不一致。");
            }
        }

        /// <summary>验证当预期哈希被篡改时，ReplayRunner 准确抛出 ReplayMismatchException。</summary>
        [Test]
        public void Replay_Should_Throw_When_FinalHash_Tampered()
        {
            ReplayRecord original = RecordOneMatch(60001);
            ReplayRecord tampered = new ReplayRecord(
                original.Seed,
                original.Config,
                original.Names,
                original.Commands,
                "0000000000000000");

            Assert.Throws<ReplayMismatchException>(() => ReplayRunner.ReplayAndVerify(tampered));
        }

        /// <summary>验证相同状态重复计算 StateHash 返回稳定 16 位十六进制摘要。</summary>
        [Test]
        public void StateHash_Should_Be_Stable_Hex16()
        {
            MatchStateMachine a = new MatchStateMachine(new MatchConfig(), Names, 777, new EventLog());
            MatchStateMachine b = new MatchStateMachine(new MatchConfig(), Names, 777, new EventLog());
            a.Start();
            b.Start();

            string hashA = StateHash.Compute(a);
            string hashB = StateHash.Compute(b);
            Assert.AreEqual(16, hashA.Length);
            Assert.AreEqual(hashA, hashB);
        }
    }
}
