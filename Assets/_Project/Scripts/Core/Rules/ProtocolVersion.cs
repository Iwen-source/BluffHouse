#nullable enable

namespace BluffHouse.Core
{
    /// <summary>联机协议版本与基础会话策略纯函数校验（对应边界规则 R17、R19、R20）。</summary>
    public static class ProtocolVersion
    {
        /// <summary>当前支持的协议版本号。</summary>
        public const int Current = 1;

        /// <summary>校验客户端协议版本是否与服务端兼容（必须完全一致）。</summary>
        /// <param name="clientVersion">客户端上报的协议版本。</param>
        /// <param name="serverVersion">服务端要求的协议版本。</param>
        public static bool IsCompatible(int clientVersion, int serverVersion = Current)
        {
            return clientVersion == serverVersion;
        }

        /// <summary>判断同一账号重复加入时是否应踢掉旧连接并保留新连接（R19）。</summary>
        /// <param name="existingAccountId">已在线连接的账号标识。</param>
        /// <param name="incomingAccountId">新接入连接的账号标识。</param>
        public static bool ShouldKickExistingOnDuplicateJoin(ulong existingAccountId, ulong incomingAccountId)
        {
            return existingAccountId != 0UL && existingAccountId == incomingAccountId;
        }

        /// <summary>判断某座位离开时是否应触发解散房间（R17：v1 房主离开即解散）。</summary>
        /// <param name="leavingSeat">离开的座位号。</param>
        /// <param name="hostSeat">房主座位号。</param>
        public static bool ShouldDisbandRoomOnLeave(int leavingSeat, int hostSeat)
        {
            return leavingSeat >= 0 && leavingSeat == hostSeat;
        }
    }
}
