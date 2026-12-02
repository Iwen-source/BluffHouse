#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FishNet.Transporting;
using Steamworks;
using UnityEngine;

namespace BluffHouse.Platform.Steam
{
    /// <summary>SteamNetworkingSockets 底层套接字驱动器（隔离 P2P 句柄表、SDR 中继配置、原始收发与回调）。</summary>
    internal sealed class SteamSocketDriver : IDisposable
    {
        private const int MaxBatchMessages = 64;

        private readonly Dictionary<int, HSteamNetConnection> _connIdToHandle = new Dictionary<int, HSteamNetConnection>();
        private readonly Dictionary<HSteamNetConnection, int> _handleToConnId = new Dictionary<HSteamNetConnection, int>();
        private readonly Dictionary<int, ulong> _connIdToSteamId = new Dictionary<int, ulong>();
        private readonly IntPtr[] _receiveBuffer = new IntPtr[MaxBatchMessages];

        private Callback<SteamNetConnectionStatusChangedCallback_t>? _statusChangedCb;
        private Callback<SteamNetworkingMessagesSessionFailed_t>? _sessionFailedCb;
        private HSteamListenSocket _listenSocket = HSteamListenSocket.Invalid;
        private HSteamNetConnection _clientConnection = HSteamNetConnection.Invalid;
        private ulong _targetHostSteamId;
        private int _maximumClients = 8;
        private int _nextConnId = 2;

        internal event Action<int>? OnRemoteConnected;
        internal event Action<int>? OnRemoteDisconnected;
        internal event Action? OnClientConnected;
        internal event Action? OnClientDisconnected;
        internal event Action<int, byte[]>? OnServerMessage;
        internal event Action<byte[]>? OnClientMessage;

        internal void SetMaximumClients(int maxClients) => _maximumClients = Math.Max(1, maxClients);
        internal int GetMaximumClients() => _maximumClients;

        internal bool HasRemote(int connectionId) => _connIdToHandle.ContainsKey(connectionId);

        internal ulong GetRemoteSteamId(int connectionId) =>
            _connIdToSteamId.TryGetValue(connectionId, out ulong id) ? id : 0UL;

        internal bool StartServer(int virtualPort)
        {
            EnsureCallbacks();
            try
            {
                SteamNetworkingUtils.InitRelayNetworkAccess();
                SteamNetworkingConfigValue_t[] options = BuildRelayFallbackOptions();
                _listenSocket = SteamNetworkingSockets.CreateListenSocketP2P(virtualPort, options.Length, options);
                return _listenSocket != HSteamListenSocket.Invalid;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] StartServer failed: " + ex.Message);
                return false;
            }
        }

        internal bool StartClient(ulong hostSteamId, int virtualPort)
        {
            EnsureCallbacks();
            try
            {
                _targetHostSteamId = hostSteamId;
                SteamNetworkingUtils.InitRelayNetworkAccess();
                SteamNetworkingIdentity identity = new SteamNetworkingIdentity();
                identity.SetSteamID(new CSteamID(hostSteamId));
                SteamNetworkingConfigValue_t[] options = BuildRelayFallbackOptions();
                _clientConnection = SteamNetworkingSockets.ConnectP2P(ref identity, virtualPort, options.Length, options);
                return _clientConnection != HSteamNetConnection.Invalid;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] StartClient failed: " + ex.Message);
                return false;
            }
        }

        internal void StopServer()
        {
            List<KeyValuePair<int, HSteamNetConnection>> copy = new List<KeyValuePair<int, HSteamNetConnection>>(_connIdToHandle);
            for (int i = 0; i < copy.Count; i++)
            {
                RemoveRemoteHandle(copy[i].Key, copy[i].Value, closeSocket: true);
            }

            if (SteamService.IsSteamAvailable && _listenSocket != HSteamListenSocket.Invalid)
            {
                try { SteamNetworkingSockets.CloseListenSocket(_listenSocket); } catch { }
            }

            _listenSocket = HSteamListenSocket.Invalid;
        }

        internal bool StopClient()
        {
            if (_clientConnection == HSteamNetConnection.Invalid) return false;
            if (SteamService.IsSteamAvailable)
            {
                try { SteamNetworkingSockets.CloseConnection(_clientConnection, 0, "client_stop", false); } catch { }
            }

            _clientConnection = HSteamNetConnection.Invalid;
            _targetHostSteamId = 0UL;
            return true;
        }

        internal bool DisconnectRemote(int connectionId)
        {
            if (!_connIdToHandle.TryGetValue(connectionId, out HSteamNetConnection handle)) return false;
            RemoveRemoteHandle(connectionId, handle, closeSocket: true);
            return true;
        }

        internal void SendToServer(byte channelId, ArraySegment<byte> segment)
        {
            if (_clientConnection != HSteamNetConnection.Invalid) SendRaw(_clientConnection, channelId, segment);
        }

        internal void SendToClient(byte channelId, ArraySegment<byte> segment, int connectionId)
        {
            if (_connIdToHandle.TryGetValue(connectionId, out HSteamNetConnection handle)) SendRaw(handle, channelId, segment);
        }

        internal void PollIncoming(bool asServer)
        {
            if (!SteamService.IsSteamAvailable) return;
            if (asServer)
            {
                List<KeyValuePair<int, HSteamNetConnection>> snapshot = new List<KeyValuePair<int, HSteamNetConnection>>(_connIdToHandle);
                for (int i = 0; i < snapshot.Count; i++)
                {
                    DrainConnection(snapshot[i].Value, asServer: true, snapshot[i].Key);
                }
            }
            else if (_clientConnection != HSteamNetConnection.Invalid)
            {
                DrainConnection(_clientConnection, asServer: false, 0);
            }
        }

        internal void FlushOutgoing(bool asServer)
        {
            if (!SteamService.IsSteamAvailable) return;
            try
            {
                if (asServer)
                {
                    foreach (HSteamNetConnection handle in _connIdToHandle.Values)
                    {
                        SteamNetworkingSockets.FlushMessagesOnConnection(handle);
                    }
                }
                else if (_clientConnection != HSteamNetConnection.Invalid)
                {
                    SteamNetworkingSockets.FlushMessagesOnConnection(_clientConnection);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] Flush warning: " + ex.Message);
            }
        }

        public void Dispose()
        {
            StopClient();
            StopServer();
            _statusChangedCb?.Dispose();
            _statusChangedCb = null;
            _sessionFailedCb?.Dispose();
            _sessionFailedCb = null;
        }

        private void EnsureCallbacks()
        {
            try
            {
                if (_statusChangedCb == null)
                {
                    _statusChangedCb = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(HandleConnectionStatusChanged);
                }

                if (_sessionFailedCb == null)
                {
                    _sessionFailedCb = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(HandleSessionFailed);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] Callback registration failed: " + ex.Message);
            }
        }

        private void HandleConnectionStatusChanged(SteamNetConnectionStatusChangedCallback_t cb)
        {
            try
            {
                HSteamNetConnection conn = cb.m_hConn;
                ESteamNetworkingConnectionState state = cb.m_info.m_eState;
                bool isServerConn = _listenSocket != HSteamListenSocket.Invalid && cb.m_info.m_hListenSocket == _listenSocket;
                if (isServerConn) HandleServerStatus(conn, cb.m_info, state);
                else if (conn == _clientConnection) HandleClientStatus(conn, state);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] Status callback exception: " + ex.Message);
            }
        }

        private void HandleServerStatus(HSteamNetConnection conn, SteamNetConnectionInfo_t info, ESteamNetworkingConnectionState state)
        {
            if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting)
            {
                if (_connIdToHandle.Count >= _maximumClients || SteamNetworkingSockets.AcceptConnection(conn) != EResult.k_EResultOK)
                {
                    SteamNetworkingSockets.CloseConnection(conn, 0, "reject", false);
                }
            }
            else if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected)
            {
                if (!_handleToConnId.ContainsKey(conn))
                {
                    int connId = _nextConnId++;
                    _handleToConnId[conn] = connId;
                    _connIdToHandle[connId] = conn;
                    _connIdToSteamId[connId] = info.m_identityRemote.GetSteamID64();
                    OnRemoteConnected?.Invoke(connId);
                }
            }
            else if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer ||
                     state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally)
            {
                if (_handleToConnId.TryGetValue(conn, out int connId)) RemoveRemoteHandle(connId, conn, closeSocket: true);
                else SteamNetworkingSockets.CloseConnection(conn, 0, "closed", false);
            }
        }

        private void HandleClientStatus(HSteamNetConnection conn, ESteamNetworkingConnectionState state)
        {
            if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected)
            {
                OnClientConnected?.Invoke();
            }
            else if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer ||
                     state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally)
            {
                SteamNetworkingSockets.CloseConnection(conn, 0, "disconnected", false);
                _clientConnection = HSteamNetConnection.Invalid;
                OnClientDisconnected?.Invoke();
            }
        }

        private void HandleSessionFailed(SteamNetworkingMessagesSessionFailed_t cb)
        {
            try
            {
                ulong failedId = cb.m_info.m_identityRemote.GetSteamID64();
                if (_clientConnection != HSteamNetConnection.Invalid && (failedId == 0UL || failedId == _targetHostSteamId))
                {
                    StopClient();
                    OnClientDisconnected?.Invoke();
                    return;
                }

                foreach (KeyValuePair<int, ulong> kv in new List<KeyValuePair<int, ulong>>(_connIdToSteamId))
                {
                    if (kv.Value == failedId && _connIdToHandle.TryGetValue(kv.Key, out HSteamNetConnection handle))
                    {
                        RemoveRemoteHandle(kv.Key, handle, closeSocket: true);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] HandleSessionFailed exception: " + ex.Message);
            }
        }

        private void RemoveRemoteHandle(int connId, HSteamNetConnection handle, bool closeSocket)
        {
            _connIdToHandle.Remove(connId);
            _handleToConnId.Remove(handle);
            _connIdToSteamId.Remove(connId);
            if (closeSocket && SteamService.IsSteamAvailable && handle != HSteamNetConnection.Invalid)
            {
                try { SteamNetworkingSockets.CloseConnection(handle, 0, "disconnect", false); } catch { }
            }

            OnRemoteDisconnected?.Invoke(connId);
        }

        private void DrainConnection(HSteamNetConnection handle, bool asServer, int connId)
        {
            try
            {
                int count = SteamNetworkingSockets.ReceiveMessagesOnConnection(handle, _receiveBuffer, MaxBatchMessages);
                for (int i = 0; i < count; i++)
                {
                    IntPtr ptr = _receiveBuffer[i];
                    try
                    {
                        SteamNetworkingMessage_t msg = SteamNetworkingMessage_t.FromIntPtr(ptr);
                        if (msg.m_cbSize > 0 && msg.m_pData != IntPtr.Zero)
                        {
                            byte[] data = new byte[msg.m_cbSize];
                            Marshal.Copy(msg.m_pData, data, 0, msg.m_cbSize);
                            if (asServer) OnServerMessage?.Invoke(connId, data);
                            else OnClientMessage?.Invoke(data);
                        }
                    }
                    finally
                    {
                        SteamNetworkingMessage_t.Release(ptr);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] DrainConnection exception: " + ex.Message);
            }
        }

        private static void SendRaw(HSteamNetConnection handle, byte channelId, ArraySegment<byte> segment)
        {
            int flags = channelId == (byte)Channel.Unreliable
                ? Constants.k_nSteamNetworkingSend_UnreliableNoNagle
                : Constants.k_nSteamNetworkingSend_Reliable;

            GCHandle pin = GCHandle.Alloc(segment.Array, GCHandleType.Pinned);
            try
            {
                IntPtr ptr = IntPtr.Add(pin.AddrOfPinnedObject(), segment.Offset);
                SteamNetworkingSockets.SendMessageToConnection(handle, ptr, (uint)segment.Count, flags, out _);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SteamSocketDriver] SendRaw exception: " + ex.Message);
            }
            finally
            {
                pin.Free();
            }
        }

        private static SteamNetworkingConfigValue_t[] BuildRelayFallbackOptions()
        {
            SteamNetworkingConfigValue_t iceFallback = new SteamNetworkingConfigValue_t
            {
                m_eValue = ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable,
                m_eDataType = ESteamNetworkingConfigDataType.k_ESteamNetworkingConfig_Int32
            };
            iceFallback.m_val.m_int32 = 1;
            return new[] { iceFallback };
        }
    }
}
