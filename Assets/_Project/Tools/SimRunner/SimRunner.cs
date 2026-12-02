#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using BluffHouse.Core;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>规则内核批量模拟器，提供 Editor 菜单与 -batchmode 命令行验收入口。</summary>
    public static class SimRunner
    {
        private const int DefaultSimCount = 1000;
        private const int MaxAllowedTurnSeq = 500;
        private static readonly string[] DefaultNames = { "Seat0", "Seat1", "Seat2", "Seat3" };

        /// <summary>Unity Editor 菜单入口：模拟 1000 局随机对战并校验全部不变量。</summary>
        [MenuItem("Tools/BluffHouse/Simulate 1000 Games")]
        public static void Simulate1000FromMenu()
        {
            RunInternal(DefaultSimCount, false);
        }

        /// <summary>Unity batchmode 命令行入口：读取 -simCount 参数并执行压测，失败时以退出码 1 结束。</summary>
        public static void RunBatch()
        {
            int simCount = ParseSimCountArg(Environment.GetCommandLineArgs(), DefaultSimCount);
            bool ok = RunInternal(simCount, true);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool RunInternal(int simCount, bool isBatch)
        {
            List<int> turnCounts = new List<int>(simCount);
            long totalTurns = 0;
            long totalRoulettes = 0;

            for (int i = 0; i < simCount; i++)
            {
                int matchSeed = 10000 + i;
                DeterministicRng actorRng = new DeterministicRng(matchSeed ^ 0x5F3759DF);
                EventLog log = new EventLog();
                MatchConfig config = new MatchConfig();

                try
                {
                    MatchStateMachine sm = new MatchStateMachine(config, DefaultNames, matchSeed, log);
                    sm.Start();

                    int prevAlive = CountAlive(sm);
                    if (!CheckTotalCards(sm, out int totalCards))
                    {
                        ReportFailure(i, "开局卡牌总数不守恒: " + totalCards, isBatch);
                        return false;
                    }

                    while (sm.Phase != MatchPhase.Ended)
                    {
                        if (sm.CurrentTurn.TurnSeq > MaxAllowedTurnSeq)
                        {
                            ReportFailure(i, "单局 TurnSeq 超过上限 " + MaxAllowedTurnSeq, isBatch);
                            return false;
                        }

                        CommandResult res = ExecuteRandomLegalAction(sm, actorRng);
                        if (!res.Ok)
                        {
                            ReportFailure(i, "合法策略提交失败: " + res.Code, isBatch);
                            return false;
                        }

                        int currentAlive = CountAlive(sm);
                        if (currentAlive > prevAlive)
                        {
                            ReportFailure(i, "存活人数异常增加: " + prevAlive + " -> " + currentAlive, isBatch);
                            return false;
                        }

                        prevAlive = currentAlive;

                        if (!CheckTotalCards(sm, out totalCards))
                        {
                            ReportFailure(i, "对局中卡牌总数不守恒: " + totalCards, isBatch);
                            return false;
                        }
                    }

                    int finalAlive = CountAlive(sm);
                    if (finalAlive != 1)
                    {
                        ReportFailure(i, "结束时存活人数不为 1: " + finalAlive, isBatch);
                        return false;
                    }

                    int turns = sm.CurrentTurn.TurnSeq;
                    turnCounts.Add(turns);
                    totalTurns += turns;
                    totalRoulettes += CountRouletteEvents(log);
                }
                catch (Exception ex)
                {
                    ReportFailure(i, "抛出未处理异常: " + ex.GetType().Name + " - " + ex.Message, isBatch);
                    return false;
                }
            }

            turnCounts.Sort();
            double avgTurns = simCount > 0 ? (double)totalTurns / simCount : 0.0;
            double avgRoulette = simCount > 0 ? (double)totalRoulettes / simCount : 0.0;
            int p95Index = simCount > 0 ? Math.Min(simCount - 1, (int)Math.Ceiling(simCount * 0.95) - 1) : 0;
            int p95Turns = turnCounts.Count > 0 ? turnCounts[p95Index] : 0;

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "OK games={0} avgTurns={1:F2} avgRoulette={2:F2} p95Turns={3}",
                simCount,
                avgTurns,
                avgRoulette,
                p95Turns);

            Debug.Log(summary);
            if (isBatch)
            {
                Console.WriteLine(summary);
            }

            return true;
        }

        private static CommandResult ExecuteRandomLegalAction(MatchStateMachine sm, DeterministicRng rng)
        {
            int seat = sm.CurrentTurn.Seat;
            int turnSeq = sm.CurrentTurn.TurnSeq;
            PlayerState player = sm.Players[seat];

            bool canChallenge = sm.LastPlaySeat >= 0 && sm.LastPlaySeat != seat;
            if (canChallenge && rng.Next(100) < 30)
            {
                return sm.Submit(new ChallengeCommand(turnSeq, seat));
            }

            if (player.Hand.Count == 0)
            {
                return sm.Submit(new PassCommand(turnSeq, seat));
            }

            int maxPlay = Math.Min(3, player.Hand.Count);
            int playCount = rng.Next(maxPlay) + 1;

            List<int> pool = new List<int>(player.Hand.Count);
            for (int i = 0; i < player.Hand.Count; i++)
            {
                pool.Add(player.Hand[i].Id);
            }

            rng.Shuffle(pool);
            int[] chosen = new int[playCount];
            for (int i = 0; i < playCount; i++)
            {
                chosen[i] = pool[i];
            }

            return sm.Submit(new PlayCardsCommand(turnSeq, seat, chosen));
        }

        private static bool CheckTotalCards(MatchStateMachine sm, out int total)
        {
            int hands = 0;
            for (int i = 0; i < sm.Players.Count; i++)
            {
                hands += sm.Players[i].Hand.Count;
            }

            total = hands + sm.DeckDrawCount + sm.DeckDiscardCount + sm.TableCardCount;
            return total == 52;
        }

        private static int CountAlive(MatchStateMachine sm)
        {
            int alive = 0;
            for (int i = 0; i < sm.Players.Count; i++)
            {
                if (sm.Players[i].IsAlive)
                {
                    alive++;
                }
            }

            return alive;
        }

        private static int CountRouletteEvents(EventLog log)
        {
            int count = 0;
            for (int i = 0; i < log.Entries.Count; i++)
            {
                if (log.Entries[i].Event is RouletteResult)
                {
                    count++;
                }
            }

            return count;
        }

        private static int ParseSimCountArg(string[] args, int fallback)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-simCount", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
                    parsed > 0)
                {
                    return parsed;
                }
            }

            return fallback;
        }

        private static void ReportFailure(int matchIndex, string reason, bool isBatch)
        {
            string line = "FAIL match #" + matchIndex + ": " + reason;
            Debug.LogError(line);
            if (isBatch)
            {
                Console.Error.WriteLine(line);
            }
        }
    }
}
