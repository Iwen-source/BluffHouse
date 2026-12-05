#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BluffHouse.Game.Meta
{
    /// <summary>账号身份来源：Steam 真实账号可跨局持久化，Direct 直连仅本局会话有效。</summary>
    public enum AccountIdSource
    {
        /// <summary>局域网/IP 直连模式（无真实平台账号，使用会话内临时 ID，不写盘、不跨局）。</summary>
        Direct = 0,
        /// <summary>Steam 平台模式（具备真实 64 位 SteamID，支持跨局持久化）。</summary>
        Steam = 1
    }

    /// <summary>单条本地举报记录（序列化写入 reports.jsonl）。</summary>
    [Serializable]
    public struct ModerationReportRecord
    {
        /// <summary>唯一举报单号。</summary>
        public string reportId;
        /// <summary>UTC ISO-8601 时间戳。</summary>
        public string timestampUtc;
        /// <summary>脱敏后的举报人 ID（仅后 4 位或直连标识）。</summary>
        public string reporterMaskedId;
        /// <summary>被举报人脱敏真实 ID（Steam 为 ****XXXX，直连为会话临时 ID）。</summary>
        public string targetMaskedId;
        /// <summary>被举报人昵称（便于人工核查溯源）。</summary>
        public string targetNickname;
        /// <summary>被举报人账号来源（steam / direct）。</summary>
        public string targetSource;
        /// <summary>举报原因代码。</summary>
        public string reason;
        [SerializeField] private int matchId;

        /// <summary>举报关联的对局编号。</summary>
        public int MatchId
        {
            get => matchId;
            internal set => matchId = value;
        }
    }

    [Serializable]
    internal sealed class ModerationSaveData
    {
        public List<ulong> blockedIds = new List<ulong>();
        public List<ulong> mutedIds = new List<ulong>();
    }

    /// <summary>玩家静音、屏蔽与举报服务：Steam 账号持久化至 moderation.json，直连账号仅本局内存有效且不写盘；举报追加至 reports.jsonl。</summary>
    public sealed class ModerationService
    {
        private const string ModerationFile = "moderation.json";
        private const string ReportsFile = "reports.jsonl";

        private readonly HashSet<ulong> _blocked = new HashSet<ulong>();
        private readonly HashSet<ulong> _muted = new HashSet<ulong>();
        private readonly HashSet<string> _sessionBlockedKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _sessionMutedKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly string _moderationPath;
        private readonly string _reportsPath;

        /// <summary>全局唯一静音/屏蔽/举报服务实例。</summary>
        public static ModerationService Instance { get; } = new ModerationService(null);

        /// <summary>举报文件路径（供测试与日志诊断使用）。</summary>
        public string ReportsFilePath => _reportsPath;

        /// <summary>持久化屏蔽文件路径（供测试校验直连不写盘）。</summary>
        public string ModerationFilePath => _moderationPath;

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

        /// <summary>开启新一局时清空直连会话内临时静音/屏蔽表，确保绝不跨局误杀新入座玩家。</summary>
        public void BeginNewMatchSession()
        {
            if (_sessionBlockedKeys.Count == 0 && _sessionMutedKeys.Count == 0) return;
            _sessionBlockedKeys.Clear();
            _sessionMutedKeys.Clear();
            OnModerationChanged?.Invoke();
        }

        /// <summary>查询 Steam 真实账号是否已被持久化屏蔽。</summary>
        public bool IsBlocked(ulong playerId) => playerId != 0UL && _blocked.Contains(playerId);

        /// <summary>查询 Steam 真实账号是否处于静音状态（屏蔽默认同时静音）。</summary>
        public bool IsMuted(ulong playerId) => playerId != 0UL && (_muted.Contains(playerId) || _blocked.Contains(playerId));

        /// <summary>查询指定席位（Steam 真实账号或直连会话临时键）是否处于屏蔽状态。</summary>
        public bool IsSeatBlocked(ulong accountId, string? directSessionKey)
        {
            if (accountId != 0UL) return IsBlocked(accountId);
            return !string.IsNullOrEmpty(directSessionKey) && _sessionBlockedKeys.Contains(directSessionKey!);
        }

        /// <summary>查询指定席位（Steam 真实账号或直连会话临时键）是否处于静音状态。</summary>
        public bool IsSeatMuted(ulong accountId, string? directSessionKey)
        {
            if (accountId != 0UL) return IsMuted(accountId);
            if (string.IsNullOrEmpty(directSessionKey)) return false;
            return _sessionMutedKeys.Contains(directSessionKey!) || _sessionBlockedKeys.Contains(directSessionKey!);
        }

        /// <summary>设置或取消静音 Steam 真实账号并持久化。</summary>
        public void SetMuted(ulong playerId, bool muted)
        {
            if (playerId == 0UL) return;
            if (muted) _muted.Add(playerId);
            else _muted.Remove(playerId);
            Save();
            OnModerationChanged?.Invoke();
        }

        /// <summary>设置或取消屏蔽 Steam 真实账号并持久化（屏蔽后屏蔽该玩家全部语音与文字显示）。</summary>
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

        /// <summary>按账号来源设置静音：Steam 持久化落盘，直连仅写本局内存不落盘。</summary>
        public void SetSeatMuted(ulong accountId, string? directSessionKey, AccountIdSource source, bool muted)
        {
            if (source == AccountIdSource.Steam && accountId != 0UL)
            {
                SetMuted(accountId, muted);
                return;
            }

            if (string.IsNullOrEmpty(directSessionKey)) return;
            if (muted) _sessionMutedKeys.Add(directSessionKey!);
            else _sessionMutedKeys.Remove(directSessionKey!);
            OnModerationChanged?.Invoke();
        }

        /// <summary>按账号来源设置屏蔽：Steam 持久化落盘，直连仅写本局内存不落盘。</summary>
        public void SetSeatBlocked(ulong accountId, string? directSessionKey, AccountIdSource source, bool blocked)
        {
            if (source == AccountIdSource.Steam && accountId != 0UL)
            {
                SetBlocked(accountId, blocked);
                return;
            }

            if (string.IsNullOrEmpty(directSessionKey)) return;
            if (blocked)
            {
                _sessionBlockedKeys.Add(directSessionKey!);
                _sessionMutedKeys.Add(directSessionKey!);
            }
            else
            {
                _sessionBlockedKeys.Remove(directSessionKey!);
            }

            OnModerationChanged?.Invoke();
        }

        /// <summary>按目标账号提交关联指定对局的举报记录。</summary>
        public string SubmitReport(ulong reporterId, ulong targetId, string reason, int matchId)
        {
            AccountIdSource src = targetId != 0UL ? AccountIdSource.Steam : AccountIdSource.Direct;
            return SubmitSeatReport(reporterId, targetId, null, string.Empty, src, reason, matchId);
        }

        /// <summary>提交一条可追溯举报记录追加写入 reports.jsonl（记录目标昵称、脱敏真实 ID 或直连会话临时 ID 及来源）。</summary>
        public string SubmitSeatReport(
            ulong reporterId,
            ulong targetAccountId,
            string? targetDirectSessionId,
            string targetNickname,
            AccountIdSource source,
            string reason,
            int matchId)
        {
            string reportId = string.Format(
                CultureInfo.InvariantCulture,
                "RPT-{0}-{1}",
                DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
                Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant());

            bool isSteam = source == AccountIdSource.Steam && targetAccountId != 0UL;
            string targetIdField = isSteam
                ? PrivacyMask.MaskSteamId(targetAccountId)
                : (string.IsNullOrWhiteSpace(targetDirectSessionId) ? "direct-unknown" : targetDirectSessionId!.Trim());

            ModerationReportRecord record = new ModerationReportRecord
            {
                reportId = reportId,
                timestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                reporterMaskedId = reporterId != 0UL ? PrivacyMask.MaskSteamId(reporterId) : "direct-local",
                targetMaskedId = targetIdField,
                targetNickname = string.IsNullOrWhiteSpace(targetNickname) ? "unknown" : targetNickname.Trim(),
                targetSource = isSteam ? "steam" : "direct",
                reason = string.IsNullOrWhiteSpace(reason) ? "unspecified" : reason.Trim(),
                MatchId = matchId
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
