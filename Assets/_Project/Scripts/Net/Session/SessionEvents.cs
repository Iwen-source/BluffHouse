#nullable enable

namespace BluffHouse.Net.Session
{
    /// <summary>会话连接端点角色枚举。</summary>
    public enum SessionRole
    {
        /// <summary>尚未启动。</summary>
        None = 0,

        /// <summary>权威主机（可同时包含本地客户端连接）。</summary>
        Host = 1,

        /// <summary>远端客户端。</summary>
        Client = 2
    }

    /// <summary>会话延迟与丢包模拟参数（仅用于 LoopbackSession 测试与压测）。</summary>
    public readonly struct LoopbackNetworkProfile
    {
        /// <summary>最小单向延迟毫秒数。</summary>
        public int MinDelayMs { get; }

        /// <summary>最大单向延迟毫秒数。</summary>
        public int MaxDelayMs { get; }

        /// <summary>丢包概率（0.0 到 1.0，例如 0.01 表示 1% 丢包）。</summary>
        public double DropRate { get; }

        /// <summary>初始化网络模拟配置。</summary>
        public LoopbackNetworkProfile(int minDelayMs, int maxDelayMs, double dropRate)
        {
            MinDelayMs = minDelayMs < 0 ? 0 : minDelayMs;
            MaxDelayMs = maxDelayMs < MinDelayMs ? MinDelayMs : maxDelayMs;
            DropRate = dropRate < 0.0 ? 0.0 : (dropRate > 1.0 ? 1.0 : dropRate);
        }

        /// <summary>零延迟零丢包默认配置。</summary>
        public static LoopbackNetworkProfile Ideal => new LoopbackNetworkProfile(0, 0, 0.0);
    }
}
