#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BluffHouse.Game.Meta;
using Steamworks;

namespace BluffHouse.Platform.Steam
{
    /// <summary>在主线程收发不可靠语音包的传输接口。</summary>
    public interface ISteamVoiceTransport : IDisposable
    {
        /// <summary>向对端发送指定长度的压缩语音包。</summary>
        void SendUnreliable(ulong targetSteamId, int channel, byte[] payload, int length);

        /// <summary>轮询指定通道并同步处理收到的语音包，数据仅在回调期间有效。</summary>
        void PollIncoming(int channel, Action<ulong, byte[], int> onPacket);
    }

    /// <summary>使用 Steam Networking Messages 收发独立语音通道的数据。</summary>
    public sealed class SteamNetworkingVoiceTransport : ISteamVoiceTransport
    {
        internal const int MaxPacketBytes = 8192;

        internal const int VoiceChannel = 7;

        private readonly Func<ulong, bool> _isAllowedPeer;
        private readonly Func<bool> _isSteamAvailable;
        private readonly IntPtr[] _messages = new IntPtr[32];
        private readonly byte[] _incoming = new byte[MaxPacketBytes];
        private readonly HashSet<ulong> _openPeers = new HashSet<ulong>();
        private Callback<SteamNetworkingMessagesSessionRequest_t>? _sessionRequest;
        private bool _disposed;

        /// <summary>注册会话请求回调，可注入 Steam 可用性判断以测试静默降级。</summary>
        public SteamNetworkingVoiceTransport(Func<ulong, bool> isAllowedPeer, Func<bool>? isSteamAvailable = null)
        {
            _isAllowedPeer = isAllowedPeer;
            _isSteamAvailable = isSteamAvailable ?? (() => SteamService.IsSteamAvailable);
            if (!_isSteamAvailable()) return;

            try
            {
                _sessionRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(HandleSessionRequest);
            }
            catch (Exception)
            {
                // Steam 回调不可用时让语音传输保持关闭。
            }
        }

        /// <summary>在 Steam 语音通道发送不排队重传的压缩帧。</summary>
        public void SendUnreliable(ulong targetSteamId, int channel, byte[] payload, int length)
        {
            if (!CanUseSteam(channel) || targetSteamId == 0UL || !IsValidLength(payload, length) ||
                !_isAllowedPeer(targetSteamId)) return;

            GCHandle pinned = GCHandle.Alloc(payload, GCHandleType.Pinned);
            try
            {
                SteamNetworkingIdentity remote = default;
                remote.SetSteamID64(targetSteamId);
                const int flags = Constants.k_nSteamNetworkingSend_UnreliableNoDelay |
                    Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession;
                EResult result = SteamNetworkingMessages.SendMessageToUser(ref remote, pinned.AddrOfPinnedObject(),
                    (uint)length, flags, channel);
                if (result == EResult.k_EResultOK || result == EResult.k_EResultIgnored) _openPeers.Add(targetSteamId);
            }
            catch (Exception)
            {
                // 传输不可用时丢弃当前语音帧。
            }
            finally
            {
                pinned.Free();
            }
        }

        /// <summary>轮询一批 Steam 消息，转发允许的压缩帧并释放原生消息。</summary>
        public void PollIncoming(int channel, Action<ulong, byte[], int> onPacket)
        {
            if (!CanUseSteam(channel)) return;

            try
            {
                int count = ReceiveBatch(channel);
                for (int i = 0; i < count; i++)
                {
                    if (TryCopyPacket(_messages[i], out ulong sender, out int length))
                    {
                        onPacket(sender, _incoming, length);
                    }
                }
            }
            finally
            {
                for (int i = 0; i < _messages.Length; i++)
                {
                    IntPtr message = _messages[i];
                    if (message == IntPtr.Zero) continue;
                    _messages[i] = IntPtr.Zero;
                    try
                    {
                        SteamNetworkingMessage_t.Release(message);
                    }
                    catch (Exception)
                    {
                        // Steam 关闭过程中原生释放入口可能已不可用。
                    }
                }
            }
        }

        /// <summary>注销会话回调，并关闭本传输建立的语音会话。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _sessionRequest?.Dispose();
            _sessionRequest = null;

            if (_isSteamAvailable())
            {
                foreach (ulong peer in _openPeers)
                {
                    try
                    {
                        SteamNetworkingIdentity identity = default;
                        identity.SetSteamID64(peer);
                        SteamNetworkingMessages.CloseSessionWithUser(ref identity);
                    }
                    catch (Exception)
                    {
                        // Steam 已关闭时无需再清理原生通道。
                    }
                }
            }

            _openPeers.Clear();
        }

        internal static bool IsValidLength(byte[] payload, int length) =>
            length > 0 && length <= MaxPacketBytes && length <= payload.Length;

        private bool CanUseSteam(int channel) =>
            !_disposed && _sessionRequest != null && channel == VoiceChannel && _isSteamAvailable();

        private int ReceiveBatch(int channel)
        {
            try
            {
                return SteamNetworkingMessages.ReceiveMessagesOnChannel(channel, _messages, _messages.Length);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private bool TryCopyPacket(IntPtr handle, out ulong sender, out int length)
        {
            sender = 0UL;
            length = 0;
            try
            {
                SteamNetworkingMessage_t message = SteamNetworkingMessage_t.FromIntPtr(handle);
                length = message.m_cbSize;
                if (length <= 0 || length > MaxPacketBytes || message.m_pData == IntPtr.Zero) return false;

                sender = message.m_identityPeer.GetSteamID64();
                if (sender == 0UL || !_isAllowedPeer(sender)) return false;
                Marshal.Copy(message.m_pData, _incoming, 0, length);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void HandleSessionRequest(SteamNetworkingMessagesSessionRequest_t request)
        {
            if (!CanUseSteam(VoiceChannel)) return;

            try
            {
                SteamNetworkingIdentity remote = request.m_identityRemote;
                ulong sender = remote.GetSteamID64();
                if (sender != 0UL && _isAllowedPeer(sender) && SteamNetworkingMessages.AcceptSessionWithUser(ref remote))
                {
                    _openPeers.Add(sender);
                }
            }
            catch (Exception)
            {
                // 会话不可用时忽略请求。
            }
        }
    }

    /// <summary>按同桌席位转发本机语音，并解码允许播放的远端语音。</summary>
    public sealed class SteamVoiceRelay : IDisposable
    {
        /// <summary>将一个远端压缩语音包解码为单声道 PCM，返回采样及其采样率。</summary>
        public delegate bool RemoteVoiceDecoder(int senderSeat, byte[] packet, int length, out float[] pcm, out int sampleRate);

        private readonly SteamVoiceService _voice;
        private readonly SteamVoicePlayback _playback;
        private readonly ISteamVoiceTransport _transport;
        private readonly RemoteVoiceDecoder _decode;
        private readonly Action<ulong, byte[], int> _onPacket;
        private readonly ulong[] _seatSteamIds = new ulong[SteamVoicePlayback.SeatCount];
        private readonly Dictionary<ulong, int> _steamIdSeats = new Dictionary<ulong, int>();
        private ulong _localSteamId;
        private bool _disposed;

        /// <summary>绑定语音采集与播放端，默认使用 Steam 解码器，也可注入测试解码器。</summary>
        public SteamVoiceRelay(SteamVoiceService voice, SteamVoicePlayback playback, ISteamVoiceTransport transport,
            RemoteVoiceDecoder? decode = null)
        {
            _voice = voice;
            _playback = playback;
            _transport = transport;
            _decode = decode ?? voice.TryDecodeRemoteVoice;
            _onPacket = DispatchPacket;
            _voice.OnLocalVoicePacket += SendLocalPacket;
        }

        /// <summary>设置本机 SteamID，排除发往本机或来自本机的语音。</summary>
        public void SetLocalSteamId(ulong steamId) => _localSteamId = steamId;

        /// <summary>将真人席位绑定到非零 SteamID，绑定发生变化时清除旧席位的音频。</summary>
        public void BindSeat(int seat, ulong steamId)
        {
            if (_disposed || (uint)seat >= _seatSteamIds.Length || steamId == 0UL || _seatSteamIds[seat] == steamId) return;
            if (_seatSteamIds[seat] != 0UL)
            {
                _steamIdSeats.Remove(_seatSteamIds[seat]);
                _playback.StopSeat(seat);
            }

            if (_steamIdSeats.TryGetValue(steamId, out int previousSeat))
            {
                _seatSteamIds[previousSeat] = 0UL;
                _playback.StopSeat(previousSeat);
            }

            _seatSteamIds[seat] = steamId;
            _steamIdSeats[steamId] = seat;
        }

        /// <summary>清空已有的席位绑定及其排队语音。</summary>
        public void ClearSeats()
        {
            Array.Clear(_seatSteamIds, 0, _seatSteamIds.Length);
            _steamIdSeats.Clear();
            _playback.StopAll();
        }

        /// <summary>仅在牌桌语音启用时读取并分发远端语音。</summary>
        public void PollAndDispatch()
        {
            if (_disposed || !_voice.IsTableActive) return;
            _transport.PollIncoming(SteamNetworkingVoiceTransport.VoiceChannel, _onPacket);
        }

        /// <summary>退订本机语音帧、关闭传输并停止远端播放。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _voice.OnLocalVoicePacket -= SendLocalPacket;
            ClearSeats();
            _transport.Dispose();
        }

        internal bool IsBoundRemotePeer(ulong steamId) =>
            !_disposed && steamId != _localSteamId && _steamIdSeats.ContainsKey(steamId);

        private void SendLocalPacket(byte[] packet, int length)
        {
            if (_disposed || !_voice.IsTableActive || !SteamNetworkingVoiceTransport.IsValidLength(packet, length)) return;
            foreach (ulong steamId in _seatSteamIds)
            {
                if (steamId != 0UL && steamId != _localSteamId)
                {
                    _transport.SendUnreliable(steamId, SteamNetworkingVoiceTransport.VoiceChannel, packet, length);
                }
            }
        }

        private void DispatchPacket(ulong sender, byte[] packet, int length)
        {
            if (_disposed || !_voice.IsTableActive || sender == _localSteamId ||
                !_steamIdSeats.TryGetValue(sender, out int seat) || ModerationService.Instance.IsMuted(sender) ||
                !SteamNetworkingVoiceTransport.IsValidLength(packet, length)) return;

            if (_decode(seat, packet, length, out float[] pcm, out int sampleRate))
            {
                _playback.EnqueuePcm(seat, pcm, sampleRate);
            }
        }
    }
}
