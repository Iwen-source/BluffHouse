#nullable enable

using System;

namespace BluffHouse.Net.Server
{
    /// <summary>服务端 250ms 节拍器：驱动状态机超时检测、断线 AI 托管与 10s 快照兜底。</summary>
    public sealed class TurnTimer
    {
        /// <summary>标准检查间隔（250ms）。</summary>
        public const long CheckIntervalMs = 250L;

        /// <summary>定期状态快照下发间隔（10 秒）。</summary>
        public const long SnapshotIntervalMs = 10000L;

        private long _lastCheckMs = -1L;
        private long _lastSnapshotMs = -1L;

        /// <summary>重置计时器基准时间。</summary>
        public void Reset(long nowMs)
        {
            _lastCheckMs = nowMs;
            _lastSnapshotMs = nowMs;
        }

        /// <summary>按当前逻辑时间戳判断是否到达 250ms 节拍或 10s 快照周期并触发回调。</summary>
        public void Update(long nowMs, Action<long> onQuarterSecondTick, Action<long>? onSnapshotDue = null)
        {
            if (_lastCheckMs < 0L)
            {
                Reset(nowMs);
            }

            if (nowMs - _lastCheckMs >= CheckIntervalMs)
            {
                _lastCheckMs = nowMs;
                onQuarterSecondTick?.Invoke(nowMs);
            }

            if (onSnapshotDue != null && nowMs - _lastSnapshotMs >= SnapshotIntervalMs)
            {
                _lastSnapshotMs = nowMs;
                onSnapshotDue(nowMs);
            }
        }
    }
}
