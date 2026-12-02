#nullable enable

namespace BluffHouse.Net.Protocol
{
    /// <summary>消息间谍抓包记录，供测试断言隐藏信息隔离与开发期排查使用。</summary>
    public readonly struct MessageSpyRecord
    {
        /// <summary>目标连接编号（-1 表示广播）。</summary>
        public int TargetConnectionId { get; }

        /// <summary>是否为广播发送。</summary>
        public bool IsBroadcast { get; }

        /// <summary>协议消息类型。</summary>
        public MessageType MessageType { get; }

        /// <summary>完整序列化后的帧字节副本。</summary>
        public byte[] FrameBytes { get; }

        /// <summary>初始化抓包记录。</summary>
        public MessageSpyRecord(int targetConnectionId, bool isBroadcast, MessageType messageType, byte[] frameBytes)
        {
            TargetConnectionId = targetConnectionId;
            IsBroadcast = isBroadcast;
            MessageType = messageType;
            FrameBytes = frameBytes;
        }
    }

    /// <summary>协议消息接收器接口。</summary>
    public interface IMessageSink
    {
        /// <summary>收到一条解码后的协议消息。</summary>
        /// <param name="connectionId">来源连接编号（客户端收到服务端消息时为 0）。</param>
        /// <param name="message">解码后的消息对象。</param>
        void OnMessage(int connectionId, INetMessage message);
    }
}
