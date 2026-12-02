#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BluffHouse.Game.Meta
{
    /// <summary>成就与统计本地存档序列化结构。</summary>
    [Serializable]
    public sealed class AchievementSaveData
    {
        /// <summary>已解锁成就 API 列表。</summary>
        public List<string> unlockedIds = new List<string>();
        /// <summary>累计完成对局数。</summary>
        public int totalMatches;
        /// <summary>累计获胜场数。</summary>
        public int totalWins;
    }

    /// <summary>成就与统计服务：追踪 8 个成就条件、本地持久化 achievements.json、Steam 同步回调与 ach_test 控制台命令。</summary>
    public sealed class AchievementService
    {
        private const string FileName = "achievements.json";

        private readonly HashSet<string> _unlocked = new HashSet<string>(StringComparer.Ordinal);
        private readonly string _savePath;

        // 单局过程状态追踪
        private bool _liedThisMatch;
        private int _challengeStreak;
        private int _rouletteSurvivedThisMatch;
        private bool _survivedLastCardChallenge;
        private int _totalMatches;
        private int _totalWins;

        /// <summary>全局唯一运行中成就服务。</summary>
        public static AchievementService Instance { get; } = new AchievementService(null);

        /// <summary>Steam 成就同步委托（由平台层挂载，无 Steam 时静默忽略）。</summary>
        public Action<string>? SteamUnlockSync { get; set; }

        /// <summary>新解锁成就事件（参数为成就 API 名）。</summary>
        public event Action<string>? OnAchievementUnlocked;

        /// <summary>累计完成局数。</summary>
        public int TotalMatches => _totalMatches;

        /// <summary>累计胜场。</summary>
        public int TotalWins => _totalWins;

        /// <summary>初始化成就服务并从本地加载进度。</summary>
        public AchievementService(string? pathOverride)
        {
            _savePath = string.IsNullOrEmpty(pathOverride)
                ? Path.Combine(Application.persistentDataPath, FileName)
                : pathOverride!;
            Load();
        }

        /// <summary>检查指定成就是否已解锁。</summary>
        public bool IsUnlocked(string apiName) => _unlocked.Contains(apiName);

        /// <summary>获取已解锁成就总数。</summary>
        public int UnlockedCount => _unlocked.Count;

        /// <summary>新对局开始时重置单局内统计。</summary>
        public void BeginMatch()
        {
            _liedThisMatch = false;
            _challengeStreak = 0;
            _rouletteSurvivedThisMatch = 0;
            _survivedLastCardChallenge = false;
        }

        /// <summary>记录本机玩家出牌是否撒谎。</summary>
        public void RecordLocalPlay(bool containedLie)
        {
            if (containedLie) _liedThisMatch = true;
        }

        /// <summary>记录质疑结果，用于判定 CALLED_THREE_IN_A_ROW 与 WIN_WITH_ONE_CARD。</summary>
        public void RecordChallenge(bool localWasChallenger, bool localWasTarget, bool lieDetected, int localRemainingHandCount)
        {
            if (localWasChallenger)
            {
                if (lieDetected)
                {
                    _challengeStreak++;
                    if (_challengeStreak >= 3) Unlock(AchievementId.CalledThreeInARow);
                }
                else
                {
                    _challengeStreak = 0;
                }
            }

            if (localWasTarget && !lieDetected && localRemainingHandCount == 0)
            {
                _survivedLastCardChallenge = true;
            }
        }

        /// <summary>记录本机玩家经历一次左轮轮盘。</summary>
        public void RecordLocalRoulette(bool survived)
        {
            if (!survived) return;
            _rouletteSurvivedThisMatch++;
            if (_rouletteSurvivedThisMatch >= 5)
            {
                Unlock(AchievementId.SurviveFiveSpins);
            }
        }

        /// <summary>对局结束时统一结算其余成就（可注入本地时间以便单元测试 NIGHT_OWL）。</summary>
        public void RecordMatchEnded(
            bool localWon,
            int humanPlayerCount,
            int aliveCountBeforeWin,
            int localFinalHandCount,
            DateTime? localNowOverride = null)
        {
            _totalMatches++;
            if (localWon)
            {
                _totalWins++;
                Unlock(AchievementId.FirstWin);
                if (!_liedThisMatch) Unlock(AchievementId.WinWithoutLying);
                if (_survivedLastCardChallenge) Unlock(AchievementId.WinWithOneCard);
                if (aliveCountBeforeWin <= 2 && localFinalHandCount == 0) Unlock(AchievementId.Comeback);
            }

            if (humanPlayerCount >= 4)
            {
                Unlock(AchievementId.FullHouse);
            }

            DateTime now = localNowOverride ?? DateTime.Now;
            if (now.Hour >= 2 && now.Hour < 5)
            {
                Unlock(AchievementId.NightOwl);
            }

            Save();
        }

        /// <summary>强制解锁指定成就并触发 Steam 同步（若已解锁则仍可重发 Steam 同步，返回是否有效）。</summary>
        public bool Unlock(string apiName)
        {
            if (!AchievementId.IsValid(apiName)) return false;
            bool newlyUnlocked = _unlocked.Add(apiName);
            Save();
            try
            {
                SteamUnlockSync?.Invoke(apiName);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Achievement] Steam sync failed silently: " + ex.Message);
            }

            if (newlyUnlocked)
            {
                OnAchievementUnlocked?.Invoke(apiName);
            }

            return true;
        }

        /// <summary>执行验收控制台命令：支持 "ach_test &lt;id&gt;" 逐个触发 8 个成就。</summary>
        public bool ExecuteConsoleCommand(string? commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine)) return false;
            string[] parts = commandLine!.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && string.Equals(parts[0], "ach_test", StringComparison.OrdinalIgnoreCase))
            {
                return Unlock(parts[1].Trim().ToUpperInvariant());
            }

            return false;
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_savePath)) return;
                string json = File.ReadAllText(_savePath);
                if (string.IsNullOrWhiteSpace(json)) return;
                AchievementSaveData data = JsonUtility.FromJson<AchievementSaveData>(json);
                if (data == null) return;
                _totalMatches = Math.Max(0, data.totalMatches);
                _totalWins = Math.Max(0, data.totalWins);
                if (data.unlockedIds != null)
                {
                    for (int i = 0; i < data.unlockedIds.Count; i++)
                    {
                        if (AchievementId.IsValid(data.unlockedIds[i])) _unlocked.Add(data.unlockedIds[i]);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Achievement] Load failed silently: " + ex.Message);
            }
        }

        private void Save()
        {
            try
            {
                string? dir = Path.GetDirectoryName(_savePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                AchievementSaveData data = new AchievementSaveData
                {
                    unlockedIds = new List<string>(_unlocked),
                    totalMatches = _totalMatches,
                    totalWins = _totalWins
                };
                File.WriteAllText(_savePath, JsonUtility.ToJson(data, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Achievement] Save failed silently: " + ex.Message);
            }
        }
    }
}
