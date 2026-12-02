#nullable enable

using System;

namespace BluffHouse.Net.Session
{
    /// <summary>统一传输层抽象接口：支持进程内 Loopback、LAN/UDP（FishNet）及后续 Steam SDR 替换。</summary>
    public interface INetworkSession : IDisposable
    {
        /// <summary>当前会话角色。</summary>
        SessionRole Role { get; }

        /// <summary>当前是否作为权威主机运行。</summary>
        bool IsHost { get; }

        /// <summary>当前是否处于已连接或已开服状态。</summary>
        bool IsActive { get; }

        /// <summary>主机侧事件：有客户端建立传输连接。</summary>
        event Action<int>? OnClientConnected;

        /// <summary>主机侧事件：有客户端断开传输连接。</summary>
        event Action<int>? OnClientDisconnected;

        /// <summary>主机侧事件：收到来自指定客户端连接的原始协议帧。</summary>
        event Action<int, byte[]>? OnServerReceived;

        /// <summary>客户端侧事件：已成功连接至主机。</summary>
        event Action? OnConnectedToServer;

        /// <summary>客户端侧事件：与主机断开连接。</summary>
        event Action<string>? OnDisconnectedFromServer;

        /// <summary>客户端侧事件：收到主机下发的原始协议帧。</summary>
        event Action<byte[]>? OnClientReceived;

        /// <summary>以主机身份启动监听。</summary>
        bool StartHost(ushort port);

        /// <summary>以客户端身份连接到指定地址与端口。</summary>
        bool Connect(string address, ushort port);

        /// <summary>断开当前会话（主机停服或客户端断开）。</summary>
        void Disconnect();

        /// <summary>主机主动断开指定客户端连接。</summary>
        void DisconnectClient(int connectionId);

        /// <summary>客户端向主机发送一帧数据。</summary>
        void SendToServer(byte[] frame);

        /// <summary>主机向指定客户端单播发送一帧数据。</summary>
        void SendToClient(int connectionId, byte[] frame);

        /// <summary>主机向所有当前已连接客户端广播发送一帧数据。</summary>
        void BroadcastToClients(byte[] frame);

        /// <summary>轮询收发队列并按当前时钟推进延迟投递。</summary>
        /// <param name="nowMs">当前逻辑毫秒时间戳。</param>
        void Poll(long nowMs);
    }
}
