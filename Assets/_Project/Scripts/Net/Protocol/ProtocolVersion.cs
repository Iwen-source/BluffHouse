#nullable enable

namespace BluffHouse.Net.Protocol
{
    /// <summary>网络层协议版本常量（与 Core 保持单一真相）。</summary>
    public static class ProtocolVersion
    {
        /// <summary>当前联机协议版本号。</summary>
        public const int Current = BluffHouse.Core.ProtocolVersion.Current;

        /// <summary>单帧最大允许总字节数（8KB），超限应直接断开连接。</summary>
        public const int MaxFrameBytes = 8192;

        /// <summary>校验客户端协议版本是否兼容。</summary>
        public static bool IsCompatible(int clientVersion)
        {
            return BluffHouse.Core.ProtocolVersion.IsCompatible(clientVersion, Current);
        }
    }
}
