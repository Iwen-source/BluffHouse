#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BluffHouse.Core;
using BluffHouse.Core.Ai;
using BluffHouse.Core.Replay;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>规则内核批量模拟器，支持多 AI 组合压测、回放一致性校验与平衡报告生成。</summary>
    public static class SimRunner
    {
        private const int DefaultSimCount = 1000;
        private const int MaxAllowedTurnSeq = 500;
        private const int ReplayCheckCount = 100;
        private static readonly string[] DefaultNames = { "Seat0", "Seat1", "Seat2", "Seat3" };

        /// <summary>Unity Editor 菜单入口：模拟 1000 局随机对战并校验全部不变量。</summary>
        [MenuItem("Tools/BluffHouse/Simulate 1000 Games")]
        public static void Simulate1000FromMenu()
        {
            RunInternal(DefaultSimCount, "random", null, false);
        }

        /// <summary>Unity Editor 菜单入口：模拟 10000 局混合 AI 对战并生成平衡报告。</summary>
        [MenuItem("Tools/BluffHouse/Simulate 10000 Mixed Games")]
        public static void Simulate10000MixedFromMenu()
        {
            RunInternal(10000, "mixed", "Logs/balance.csv", false);
        }

        /// <summary>Unity batchmode 命令行入口：支持 -simCount、-brains、-out 参数。</summary>
        public static void RunBatch()
        {
            string[] args = Environment.GetCommandLineArgs();
            int simCount = ParseIntArg(args, "-simCount", DefaultSimCount);
            string brainsMode = ParseStringArg(args, "-brains", "random");
            string? outCsv = ParseStringArgOrNull(args, "-out");

            bool ok = RunInternal(simCount, brainsMode, outCsv, true);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool RunInternal(int simCount, string brainsMode, string? outCsv, bool isBatch)
        {
            List<int> turnCounts = new List<int>(simCount);
            int[] seatWins = new int[4];
            int firstMoverWins = 0;
            long totalTurns = 0;
            long totalRoulettes = 0;
            long totalChallenges = 0;
            int replayVerified = 0;
            int fails = 0;
            string[] brainLabels = GetBrainLabels(brainsMode);

            StringBuilder? csv = !string.IsNullOrEmpty(outCsv) ? new StringBuilder(simCount * 36) : null;
            csv?.AppendLine("match_index,seed,start_seat,winner_seat,winner_brain,turns,challenges,roulettes,final_hash");

            for (int i = 0; i < simCount; i++)
            {
                int matchSeed = 10000 + i;
                MatchConfig config = new MatchConfig();
                EventLog log = new EventLog();
                AiPlayer[] players = CreateAiPlayers(brainsMode, matchSeed);
                bool recordReplay = i < ReplayCheckCount;
                List<LoggedCommand>? commands = recordReplay ? new List<LoggedCommand>(128) : null;

                try
                {
                    MatchStateMachine sm = new MatchStateMachine(config, DefaultNames, matchSeed, log);
                    sm.Start();
                    int startSeat = sm.CurrentTurn.Seat;
                    int prevAlive = CountAlive(sm);

                    if (!CheckTotalCards(sm, out int totalCards))
                    {
                        fails++;
                        ReportFailure(i, "开局卡牌总数不守恒: " + totalCards, isBatch);
                        return false;
                    }

                    while (sm.Phase != MatchPhase.Ended)
                    {
                        if (sm.CurrentTurn.TurnSeq > MaxAllowedTurnSeq)
                        {
                            fails++;
                            ReportFailure(i, "单局 TurnSeq 超过上限 " + MaxAllowedTurnSeq, isBatch);
                            return false;
                        }

                        int seat = sm.CurrentTurn.Seat;
                        CommandResult res = players[seat].Act(sm, null, out LoggedCommand cmd);
                        if (!res.Ok)
                        {
                            fails++;
                            ReportFailure(i, "AI 合法策略提交失败: " + res.Code, isBatch);
                            return false;
                        }

                        commands?.Add(cmd);
                        for (int p = 0; p < players.Length; p++)
                        {
                            players[p].NotifyPublicEvents(res.Events);
                        }

                        int currentAlive = CountAlive(sm);
                        if (currentAlive > prevAlive)
                        {
                            fails++;
                            ReportFailure(i, "存活人数异常增加: " + prevAlive + " -> " + currentAlive, isBatch);
                            return false;
                        }

                        prevAlive = currentAlive;
                        if (!CheckTotalCards(sm, out totalCards))
                        {
                            fails++;
                            ReportFailure(i, "对局中卡牌总数不守恒: " + totalCards, isBatch);
                            return false;
                        }
                    }

                    int finalAlive = CountAlive(sm);
                    if (finalAlive != 1)
                    {
                        fails++;
                        ReportFailure(i, "结束时存活人数不为 1: " + finalAlive, isBatch);
                        return false;
                    }

                    int winnerSeat = FindWinnerSeat(sm);
                    seatWins[winnerSeat]++;
                    if (winnerSeat == startSeat)
                    {
                        firstMoverWins++;
                    }

                    int turns = sm.CurrentTurn.TurnSeq;
                    CountLogMetrics(log, out int roulettes, out int challenges);
                    turnCounts.Add(turns);
                    totalTurns += turns;
                    totalRoulettes += roulettes;
                    totalChallenges += challenges;

                    string finalHash = StateHash.Compute(sm);
                    if (recordReplay && commands != null)
                    {
                        ReplayRecord rec = new ReplayRecord(matchSeed, config, DefaultNames, commands, finalHash);
                        ReplayRunner.ReplayAndVerify(rec);
                        replayVerified++;
                    }

                    csv?.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "{0},{1},{2},{3},{4},{5},{6},{7},{8}\n",
                        i, matchSeed, startSeat, winnerSeat, brainLabels[winnerSeat], turns, challenges, roulettes, finalHash);
                }
                catch (Exception ex)
                {
                    fails++;
                    ReportFailure(i, "抛出异常: " + ex.GetType().Name + " - " + ex.Message, isBatch);
                    return false;
                }
            }

            turnCounts.Sort();
            double avgTurns = simCount > 0 ? (double)totalTurns / simCount : 0.0;
            double avgRoulette = simCount > 0 ? (double)totalRoulettes / simCount : 0.0;
            double avgChallenges = simCount > 0 ? (double)totalChallenges / simCount : 0.0;
            double firstMoverRate = simCount > 0 ? (firstMoverWins * 100.0) / simCount : 0.0;
            int p95Turns = turnCounts.Count > 0 ? turnCounts[Math.Min(simCount - 1, (int)Math.Ceiling(simCount * 0.95) - 1)] : 0;

            if (csv != null && !string.IsNullOrEmpty(outCsv))
            {
                WriteFileRelativeToProject(outCsv!, csv.ToString());
                WriteBalanceReport(simCount, fails, brainsMode, brainLabels, seatWins, firstMoverRate, avgTurns, avgRoulette, avgChallenges, p95Turns, replayVerified);
            }

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "OK games={0} fails={1} brains={2} avgTurns={3:F2} avgRoulette={4:F2} avgChallenges={5:F2} p95Turns={6} firstWin={7:F2}% replayOk={8}/{9}",
                simCount, fails, brainsMode, avgTurns, avgRoulette, avgChallenges, p95Turns, firstMoverRate, replayVerified, Math.Min(simCount, ReplayCheckCount));

            Debug.Log(summary);
            if (isBatch)
            {
                Console.WriteLine(summary);
            }

            return fails == 0;
        }

        private static void WriteBalanceReport(
            int simCount,
            int fails,
            string brainsMode,
            string[] brainLabels,
            int[] seatWins,
            double firstMoverRate,
            double avgTurns,
            double avgRoulette,
            double avgChallenges,
            int p95Turns,
            int replayVerified)
        {
            Dictionary<string, int> brainWinSums = new Dictionary<string, int>();
            Dictionary<string, int> brainSeatCounts = new Dictionary<string, int>();
            for (int s = 0; s < 4; s++)
            {
                string label = brainLabels[s];
                brainWinSums[label] = (brainWinSums.ContainsKey(label) ? brainWinSums[label] : 0) + seatWins[s];
                brainSeatCounts[label] = (brainSeatCounts.ContainsKey(label) ? brainSeatCounts[label] : 0) + 1;
            }

            double maxRate = 0.0;
            double minRate = 100.0;
            StringBuilder md = new StringBuilder();
            md.AppendLine("# BluffHouse 压测与平衡性报告");
            md.AppendLine();
            md.AppendLine("## 1. 总体指标");
            md.AppendLine();
            md.AppendLine("| 指标 | 数值 |");
            md.AppendLine("|---|---|");
            md.AppendFormat(CultureInfo.InvariantCulture, "| 模拟模式 | `{0}` |\n", brainsMode);
            md.AppendFormat(CultureInfo.InvariantCulture, "| 总局数 | {0} |\n", simCount);
            md.AppendFormat(CultureInfo.InvariantCulture, "| 异常/死锁数 | {0} |\n", fails);
            md.AppendFormat(CultureInfo.InvariantCulture, "| 平均局长（TurnSeq） | {0:F2}（P95 = {1}） |\n", avgTurns, p95Turns);
            md.AppendFormat(CultureInfo.InvariantCulture, "| 平均每局轮盘次数 | {0:F2} |\n", avgRoulette);
            md.AppendFormat(CultureInfo.InvariantCulture, "| 平均每局质疑次数 | {0:F2} |\n", avgChallenges);
            md.AppendFormat(CultureInfo.InvariantCulture, "| 先手胜率 | {0:F2}%（合格线 20%-35%） |\n", firstMoverRate);
            md.AppendFormat(CultureInfo.InvariantCulture, "| 随机回放校验 | {0}/{1} 哈希 100% 一致 |\n", replayVerified, Math.Min(simCount, ReplayCheckCount));
            md.AppendLine();
            md.AppendLine("## 2. 座位与大脑胜率");
            md.AppendLine();
            md.AppendLine("| 座位 | 大脑 | 胜场 | 胜率 |");
            md.AppendLine("|---|---|---|---|");
            for (int s = 0; s < 4; s++)
            {
                double rate = simCount > 0 ? (seatWins[s] * 100.0) / simCount : 0.0;
                md.AppendFormat(CultureInfo.InvariantCulture, "| Seat {0} | {1} | {2} | {3:F2}% |\n", s, brainLabels[s], seatWins[s], rate);
            }

            md.AppendLine();
            md.AppendLine("| 大脑类型 | 平均单席胜率 |");
            md.AppendLine("|---|---|");
            foreach (KeyValuePair<string, int> kv in brainWinSums)
            {
                double perSeatRate = simCount > 0 ? (kv.Value * 100.0) / (simCount * brainSeatCounts[kv.Key]) : 0.0;
                if (perSeatRate > maxRate) maxRate = perSeatRate;
                if (perSeatRate < minRate) minRate = perSeatRate;
                md.AppendFormat(CultureInfo.InvariantCulture, "| {0} | {1:F2}% |\n", kv.Key, perSeatRate);
            }

            md.AppendLine();
            md.AppendFormat(CultureInfo.InvariantCulture, "- 最强与最弱大脑单席胜率差：**{0:F2} 个百分点**（合格线 < 25 个百分点）。\n", maxRate - minRate);

            WriteFileRelativeToProject("docs/BALANCE.md", md.ToString());
        }

        private static AiPlayer[] CreateAiPlayers(string mode, int seed)
        {
            string[] labels = GetBrainLabels(mode);
            AiPlayer[] players = new AiPlayer[4];
            for (int i = 0; i < 4; i++)
            {
                DeterministicRng rng = new DeterministicRng(seed ^ (0x5F3759DF + (i * 7919)));
                IAiBrain brain;
                if (labels[i] == "Bayesian")
                {
                    brain = new BayesianBrain(rng);
                }
                else if (labels[i] == "Greedy")
                {
                    brain = new GreedyBrain(rng);
                }
                else
                {
                    brain = new RandomBrain(rng);
                }

                players[i] = new AiPlayer(i, labels[i], brain);
            }

            return players;
        }

        private static string[] GetBrainLabels(string mode)
        {
            string normalized = (mode ?? "random").ToLowerInvariant();
            if (normalized == "mixed") return new[] { "Bayesian", "Greedy", "Greedy", "Random" };
            if (normalized == "greedy") return new[] { "Greedy", "Greedy", "Greedy", "Greedy" };
            if (normalized == "bayes") return new[] { "Bayesian", "Bayesian", "Bayesian", "Bayesian" };
            return new[] { "Random", "Random", "Random", "Random" };
        }

        private static void WriteFileRelativeToProject(string relativePath, string content)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.IsPathRooted(relativePath) ? relativePath : Path.Combine(projectRoot, relativePath);
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(fullPath, content, new UTF8Encoding(false));
        }

        private static bool CheckTotalCards(MatchStateMachine sm, out int total)
        {
            int hands = 0;
            for (int i = 0; i < sm.Players.Count; i++) hands += sm.Players[i].Hand.Count;
            total = hands + sm.DeckDrawCount + sm.DeckDiscardCount + sm.TableCardCount;
            return total == 52;
        }

        private static int CountAlive(MatchStateMachine sm)
        {
            int alive = 0;
            for (int i = 0; i < sm.Players.Count; i++)
            {
                if (sm.Players[i].IsAlive) alive++;
            }

            return alive;
        }

        private static int FindWinnerSeat(MatchStateMachine sm)
        {
            for (int i = 0; i < sm.Players.Count; i++)
            {
                if (sm.Players[i].IsAlive) return i;
            }

            return -1;
        }

        private static void CountLogMetrics(EventLog log, out int roulettes, out int challenges)
        {
            roulettes = 0;
            challenges = 0;
            for (int i = 0; i < log.Entries.Count; i++)
            {
                DomainEvent evt = log.Entries[i].Event;
                if (evt is RouletteResult) roulettes++;
                else if (evt is ChallengeResolved) challenges++;
            }
        }

        private static int ParseIntArg(string[] args, string flag, int fallback)
        {
            string? raw = ParseStringArgOrNull(args, flag);
            if (raw != null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed > 0)
            {
                return parsed;
            }

            return fallback;
        }

        private static string ParseStringArg(string[] args, string flag, string fallback)
        {
            return ParseStringArgOrNull(args, flag) ?? fallback;
        }

        private static string? ParseStringArgOrNull(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private static void ReportFailure(int matchIndex, string reason, bool isBatch)
        {
            string line = "FAIL match #" + matchIndex + ": " + reason;
            Debug.LogError(line);
            if (isBatch) Console.Error.WriteLine(line);
        }
    }
}
