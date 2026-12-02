#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BluffHouse.Game.Meta
{
    /// <summary>单条本地举报记录（序列化写入 reports.jsonl）。</summary>
    [Serializable]
    public struct ModerationReportRecord
    {
        /// <summary>唯一举报单号。</summary>
        public string reportId;
        /// <summary>UTC ISO-8601 时间戳。</summary>
        public string timestampUtc;
        /// <summary>脱敏后的举报人 ID（仅后 4 位）。</summary>
        public string reporterMaskedId;
        /// <summary>脱敏后的被举报人 ID（仅后 4 位）。</summary>
        public string targetMaskedId;
        /// <summary>举报原因代码。</summary>
        public string reason;
        /// <summary>对局随机种子。</summary>
        public int matchSeed;
    }

    [Serializable]
    internal sealed class ModerationSaveData
    {
        public List<ulong> blockedIds = new List<ulong>();
        public List<ulong> mutedIds = new List<ulong>();
    }

    /// <summary>玩家静音、屏蔽与举报服务：屏蔽持久化至 moderation.json，举报追加至 reports.jsonl 并支持复制举报 ID。</summary>
    public sealed class ModerationService
    {
        private const string ModerationFile = "moderation.json";
        private const string ReportsFile = "reports.jsonl";

        private readonly HashSet<ulong> _blocked = new HashSet<ulong>();
        private readonly HashSet<ulong> _muted = new HashSet<ulong>();
        private readonly string _moderationPath;
        private readonly string _reportsPath;

        /// <summary>全局唯一静音/屏蔽/举报服务实例。</summary>
        public static ModerationService Instance { get; } = new ModerationService(null);

        /// <summary>举报文件路径（供测试与日志诊断使用）。</summary>
        public string ReportsFilePath => _reportsPath;

        /// <summary>最近一次生成的举报单号。</summary>
        public string LastReportId { get; private set; } = string.Empty;

        /// <summary>屏蔽或静音状态变更事件。</summary>
        public event Action? OnModerationChanged;

        /// <summary>初始化举报屏蔽服务（可传入自定义目录供测试隔离）。</summary>
        public ModerationService(string? directoryOverride)
        {
            string dir = string.IsNullOrEmpty(directoryOverride) ? Application.persistentDataPath : directoryOverride!;
            _moderationPath = Path.Combine(dir, ModerationFile);
            _reportsPath = Path.Combine(dir, ReportsFile);
            Load();
        }

        /// <summary>查询目标玩家是否已被屏蔽。</summary>
        public bool IsBlocked(ulong playerId) => playerId != 0UL && _blocked.Contains(playerId);

        /// <summary>查询目标玩家是否处于静音状态（屏蔽默认同时静音）。</summary>
        public bool IsMuted(ulong playerId) => playerId != 0UL && (_muted.Contains(playerId) || _blocked.Contains(playerId));

        /// <summary>设置或取消静音目标玩家并持久化。</summary>
        public void SetMuted(ulong playerId, bool muted)
        {
            if (playerId == 0UL) return;
            if (muted) _muted.Add(playerId);
            else _muted.Remove(playerId);
            Save();
            OnModerationChanged?.Invoke();
        }

        /// <summary>设置或取消屏蔽目标玩家并持久化（屏蔽后屏蔽该玩家全部语音与文字显示）。</summary>
        public void SetBlocked(ulong playerId, bool blocked)
        {
            if (playerId == 0UL) return;
            if (blocked)
            {
                _blocked.Add(playerId);
                _muted.Add(playerId);
            }
            else
            {
                _blocked.Remove(playerId);
            }

            Save();
            OnModerationChanged?.Invoke();
        }

        /// <summary>提交一条举报记录追加写入 reports.jsonl，返回生成的举报单号（仅记录脱敏后 4 位 ID）。</summary>
        public string SubmitReport(ulong reporterId, ulong targetId, string reason, int matchSeed)
        {
            string reportId = string.Format(
                CultureInfo.InvariantCulture,
                "RPT-{0}-{1}",
                DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
                Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant());

            ModerationReportRecord record = new ModerationReportRecord
            {
                reportId = reportId,
                timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                reporterMaskedId = PrivacyMask.MaskSteamId(reporterId),
                targetMaskedId = PrivacyMask.MaskSteamId(targetId),
                reason = string.IsNullOrWhiteSpace(reason) ? "unspecified" : reason.Trim(),
                matchSeed = matchSeed
            };

            try
            {
                string? dir = Path.GetDirectoryName(_reportsPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string jsonLine = JsonUtility.ToJson(record, false);
                File.AppendAllText(_reportsPath, jsonLine + "\n");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Moderation] Failed to write report silently: " + ex.Message);
            }

            LastReportId = reportId;
            return reportId;
        }

        /// <summary>将指定举报单号复制到系统剪贴板。</summary>
        public static void CopyReportIdToClipboard(string reportId)
        {
            if (string.IsNullOrEmpty(reportId)) return;
            try
            {
                GUIUtility.systemCopyBuffer = reportId;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Moderation] Clipboard copy skipped: " + ex.Message);
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_moderationPath)) return;
                string json = File.ReadAllText(_moderationPath);
                if (string.IsNullOrWhiteSpace(json)) return;
                ModerationSaveData data = JsonUtility.FromJson<ModerationSaveData>(json);
                if (data == null) return;
                if (data.blockedIds != null)
                {
                    for (int i = 0; i < data.blockedIds.Count; i++) _blocked.Add(data.blockedIds[i]);
                }

                if (data.mutedIds != null)
                {
                    for (int i = 0; i < data.mutedIds.Count; i++) _muted.Add(data.mutedIds[i]);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Moderation] Load failed silently: " + ex.Message);
            }
        }

        private void Save()
        {
            try
            {
                string? dir = Path.GetDirectoryName(_moderationPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                ModerationSaveData data = new ModerationSaveData
                {
                    blockedIds = new List<ulong>(_blocked),
                    mutedIds = new List<ulong>(_muted)
                };
                File.WriteAllText(_moderationPath, JsonUtility.ToJson(data, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Moderation] Save failed silently: " + ex.Message);
            }
        }
    }
}
