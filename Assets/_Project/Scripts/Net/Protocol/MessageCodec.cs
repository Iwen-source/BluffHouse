#nullable enable

using System;
using System.IO;
using System.Text;

namespace BluffHouse.Net.Protocol
{
    /// <summary>二进制帧编解码异常（帧头损坏、超 8KB 或未知消息类型）。</summary>
    public sealed class ProtocolFrameException : Exception
    {
        /// <summary>初始化帧异常。</summary>
        public ProtocolFrameException(string message) : base(message) { }
    }

    /// <summary>手写 BinaryWriter/BinaryReader 编解码器。帧格式：[byte type][ushort length][payload]，小端，最大 8KB。</summary>
    public static class MessageCodec
    {
        private const int HeaderSize = 3;

        /// <summary>消息间谍事件（每次发送帧时通知，供 HiddenInfoTests 与开发期抓包使用）。</summary>
        public static event Action<MessageSpyRecord>? OnFrameDispatched;

        /// <summary>记录一次帧发送，触发 MessageSpy 观察者。</summary>
        public static void NotifySpy(int targetConnectionId, bool isBroadcast, MessageType type, byte[] frameBytes)
        {
            Action<MessageSpyRecord>? handler = OnFrameDispatched;
            if (handler != null)
            {
                handler(new MessageSpyRecord(targetConnectionId, isBroadcast, type, frameBytes));
            }
        }

        /// <summary>将任意协议消息编码为带 3 字节帧头的二进制数组。</summary>
        public static byte[] Encode(INetMessage message)
        {
            if (message == null) throw new ArgumentNullException(nameof(message));

            using (MemoryStream payloadStream = new MemoryStream(128))
            using (BinaryWriter w = new BinaryWriter(payloadStream, Encoding.UTF8, true))
            {
                WritePayload(w, message);
                w.Flush();

                int payloadLen = (int)payloadStream.Length;
                if (payloadLen + HeaderSize > ProtocolVersion.MaxFrameBytes)
                {
                    throw new ProtocolFrameException("消息帧长度超出 8KB 上限: " + (payloadLen + HeaderSize));
                }

                byte[] frame = new byte[HeaderSize + payloadLen];
                frame[0] = (byte)message.Type;
                frame[1] = (byte)(payloadLen & 0xFF);
                frame[2] = (byte)((payloadLen >> 8) & 0xFF);
                Buffer.BlockCopy(payloadStream.GetBuffer(), 0, frame, HeaderSize, payloadLen);
                return frame;
            }
        }

        /// <summary>将二进制帧解码为强类型协议消息；长度非法或格式损坏时抛出 ProtocolFrameException。</summary>
        public static INetMessage Decode(byte[] frame, int offset, int count)
        {
            if (frame == null || offset < 0 || count < HeaderSize || count > ProtocolVersion.MaxFrameBytes
                || offset > frame.Length - count)
            {
                throw new ProtocolFrameException("非法帧长度: " + count);
            }

            MessageType type = (MessageType)frame[offset];
            ushort payloadLen = (ushort)(frame[offset + 1] | (frame[offset + 2] << 8));
            if (HeaderSize + payloadLen != count)
            {
                throw new ProtocolFrameException("帧长度与包头声明不一致。");
            }

            using (MemoryStream ms = new MemoryStream(frame, offset + HeaderSize, payloadLen, false))
            using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8, false))
            {
                INetMessage message;
                try
                {
                    message = ReadPayload(r, type);
                }
                catch (ProtocolFrameException)
                {
                    throw;
                }
                catch (Exception ex) when (ex is EndOfStreamException || ex is IOException || ex is FormatException)
                {
                    // 畸形帧（截断/长度谎报）统一归为协议异常，调用方只需处理这一种并断开连接，
                    // 不能让 EndOfStreamException 穿透到服务器/客户端消息处理里。
                    throw new ProtocolFrameException("帧内容截断或损坏: " + ex.GetType().Name);
                }

                if (ms.Position != ms.Length)
                {
                    throw new ProtocolFrameException("帧包含多余尾部字节。");
                }

                return message;
            }
        }

        private static void WritePayload(BinaryWriter w, INetMessage msg)
        {
            switch (msg)
            {
                case HelloMsg m:
                    w.Write(m.ProtocolVersion); w.Write(m.SteamId); WriteStr(w, m.Nickname, 32); break;
                case SetReadyMsg m:
                    w.Write(m.Ready); break;
                case StartMatchMsg m:
                    w.Write(m.ConfigId); break;
                case PlayCardsMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Seat); WriteIntArray(w, m.CardIds); break;
                case ChallengeMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Seat); w.Write(m.TargetSeat); break;
                case PassMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Seat); break;
                case EmoteMsg m:
                    w.Write(m.EmoteId); break;
                case ReconnectMsg m:
                    WriteStr(w, m.Token, 64); w.Write(m.ProtocolVersion); w.Write(m.LastEventSeq); break;
                case KickPlayerMsg m:
                    w.Write(m.TargetSeat); break;
                case HelloAckMsg m:
                    w.Write(m.Ok); w.Write(m.Seat); WriteStr(w, m.Token, 64); WriteStr(w, m.Reason, 64); break;
                case LobbyStateMsg m:
                    if (m.Players.Length > byte.MaxValue) throw new ProtocolFrameException("大厅玩家数超长。");
                    w.Write((byte)m.Players.Length);
                    for (int i = 0; i < m.Players.Length; i++)
                    {
                        w.Write(m.Players[i].Seat); WriteStr(w, m.Players[i].Name, 32);
                        w.Write(m.Players[i].Ready); w.Write(m.Players[i].Connected);
                        w.Write(m.Players[i].AccountId); w.Write(m.Players[i].IsBot);
                    }
                    w.Write(m.HostSeat); WriteStr(w, m.RoomCode, 16); break;
                case MatchStartMsg m:
                    w.Write(m.MatchId); w.Write(m.PlayerCount); w.Write(m.HumanPlayerCount); break;
                case DealPrivateMsg m:
                    w.Write(m.Seat); WriteIntArray(w, m.CardIds); break;
                case TurnStartMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Seat); w.Write(m.TargetRank);
                    w.Write(m.DeadlineMs); w.Write(m.Lap); w.Write(m.CanChallenge); break;
                case PlayAcceptedMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Seat); w.Write(m.Count); w.Write(m.ClaimRank); break;
                case ChallengeResolvedMsg m:
                    w.Write(m.Challenger); w.Write(m.Target); WriteIntArray(w, m.CardIds);
                    w.Write(m.Lie); w.Write(m.LoserSeat); break;
                case RouletteResultMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Seat); w.Write(m.Survived); w.Write(m.ChamberIndex); w.Write(m.Chambers); break;
                case PlayerEliminatedMsg m:
                    w.Write(m.Seat); w.Write(m.Reason); break;
                case RoundResetMsg m:
                    w.Write(m.TargetRank); w.Write(m.StartSeat); WriteFixedBytes(w, m.HandCounts, 4); break;
                case MatchEndedMsg m:
                    w.Write(m.WinnerSeat); break;
                case ErrorMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Code); WriteStr(w, m.Message, 128); break;
                case CommandAckMsg m:
                    w.Write(m.TurnSeq); break;
                case PongMsg m:
                    w.Write(m.ClientTimeMs); w.Write(m.ServerTimeMs); break;
                case SnapshotMsg m:
                    w.Write(m.TurnSeq); w.Write(m.Phase); w.Write(m.TargetRank); w.Write(m.ActiveSeat);
                    w.Write(m.LastPlayCount); w.Write(m.CanChallenge);
                    WriteFixedBytes(w, m.HandCounts, 4); WriteFixedBytes(w, m.AliveFlags, 4);
                    WriteIntArray(w, m.MyCards);
                    w.Write(m.LastPlaySeat); w.Write(m.DeadlineMs); break;
                default:
                    throw new ProtocolFrameException("未注册编码类型: " + msg.Type);
            }
        }

        private static INetMessage ReadPayload(BinaryReader r, MessageType type)
        {
            switch (type)
            {
                case MessageType.Hello:
                    return new HelloMsg(r.ReadInt32(), r.ReadUInt64(), ReadStr(r, 32));
                case MessageType.SetReady:
                    return new SetReadyMsg(r.ReadBoolean());
                case MessageType.StartMatch:
                    return new StartMatchMsg(r.ReadByte());
                case MessageType.PlayCards:
                    return new PlayCardsMsg(r.ReadInt32(), r.ReadByte(), ReadIntArray(r));
                case MessageType.Challenge:
                    return new ChallengeMsg(r.ReadInt32(), r.ReadByte(), r.ReadByte());
                case MessageType.Pass:
                    return new PassMsg(r.ReadInt32(), r.ReadByte());
                case MessageType.Emote:
                    return new EmoteMsg(r.ReadByte());
                case MessageType.Reconnect:
                    return ReadReconnect(r);
                case MessageType.KickPlayer:
                    return new KickPlayerMsg(r.ReadByte());
                case MessageType.HelloAck:
                    return new HelloAckMsg(r.ReadBoolean(), r.ReadByte(), ReadStr(r, 64), ReadStr(r, 64));
                case MessageType.LobbyState:
                    byte pCount = r.ReadByte();
                    LobbyPlayerInfo[] list = new LobbyPlayerInfo[pCount];
                    for (int i = 0; i < pCount; i++)
                    {
                        list[i] = new LobbyPlayerInfo(
                            r.ReadByte(),
                            ReadStr(r, 32),
                            r.ReadBoolean(),
                            r.ReadBoolean(),
                            r.ReadUInt64(),
                            r.ReadBoolean());
                    }
                    return new LobbyStateMsg(list, r.ReadByte(), ReadStr(r, 16));
                case MessageType.MatchStart:
                    if (r.BaseStream.Length != sizeof(int) + 2 * sizeof(byte))
                        throw new ProtocolFrameException("MatchStart 消息体长度不符合当前协议。");
                    return new MatchStartMsg(r.ReadInt32(), r.ReadByte(), r.ReadByte());
                case MessageType.DealPrivate:
                    return new DealPrivateMsg(r.ReadByte(), ReadIntArray(r));
                case MessageType.TurnStart:
                    return new TurnStartMsg(r.ReadInt32(), r.ReadByte(), r.ReadByte(), r.ReadInt64(), r.ReadByte(), r.ReadBoolean());
                case MessageType.PlayAccepted:
                    return new PlayAcceptedMsg(r.ReadInt32(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                case MessageType.ChallengeResolved:
                    return new ChallengeResolvedMsg(r.ReadByte(), r.ReadByte(), ReadIntArray(r), r.ReadBoolean(), r.ReadByte());
                case MessageType.RouletteResult:
                    if (r.BaseStream.Length != sizeof(int) + 4 * sizeof(byte))
                        throw new ProtocolFrameException("RouletteResult 消息体长度不符合当前协议。");
                    return new RouletteResultMsg(r.ReadInt32(), r.ReadByte(), r.ReadBoolean(), r.ReadByte(), r.ReadByte());
                case MessageType.PlayerEliminated:
                    return new PlayerEliminatedMsg(r.ReadByte(), r.ReadByte());
                case MessageType.RoundReset:
                    return new RoundResetMsg(r.ReadByte(), r.ReadByte(), ReadFixedBytes(r, 4));
                case MessageType.MatchEnded:
                    return new MatchEndedMsg(r.ReadByte());
                case MessageType.Error:
                    return new ErrorMsg(r.ReadInt32(), r.ReadByte(), ReadStr(r, 128));
                case MessageType.CommandAck:
                    if (r.BaseStream.Length != sizeof(int)) throw new ProtocolFrameException("CommandAck 消息体长度不符合当前协议。");
                    return new CommandAckMsg(r.ReadInt32());
                case MessageType.Pong:
                    return new PongMsg(r.ReadInt64(), r.ReadInt64());
                case MessageType.Snapshot:
                    return new SnapshotMsg(
                        r.ReadInt32(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadBoolean(),
                        ReadFixedBytes(r, 4), ReadFixedBytes(r, 4), ReadIntArray(r), r.ReadSByte(), r.ReadInt64());
                default:
                    throw new ProtocolFrameException("未知消息类型: " + (byte)type);
            }
        }

        private static ReconnectMsg ReadReconnect(BinaryReader reader)
        {
            const int suffixSize = 2 * sizeof(int);
            if (reader.BaseStream.Length < sizeof(ushort) + suffixSize)
                throw new ProtocolFrameException("Reconnect 消息体长度不符合当前协议。");
            string token = ReadStr(reader, 64);
            if (reader.BaseStream.Length - reader.BaseStream.Position != suffixSize)
                throw new ProtocolFrameException("Reconnect 消息体长度不符合当前协议。");
            return new ReconnectMsg(token, reader.ReadInt32(), reader.ReadInt32());
        }

        private static void WriteIntArray(BinaryWriter w, int[] arr)
        {
            if (arr == null) throw new ProtocolFrameException("整型数组为空。");
            if (arr.Length > byte.MaxValue) throw new ProtocolFrameException("整型数组超长: " + arr.Length);
            int len = arr.Length;
            w.Write((byte)len);
            for (int i = 0; i < len; i++) w.Write(arr[i]);
        }

        private static int[] ReadIntArray(BinaryReader r)
        {
            byte len = r.ReadByte();
            int[] arr = new int[len];
            for (int i = 0; i < len; i++) arr[i] = r.ReadInt32();
            return arr;
        }

        private static void WriteFixedBytes(BinaryWriter w, byte[] arr, int size)
        {
            for (int i = 0; i < size; i++) w.Write(arr != null && i < arr.Length ? arr[i] : (byte)0);
        }

        private static byte[] ReadFixedBytes(BinaryReader r, int size)
        {
            byte[] arr = new byte[size];
            for (int i = 0; i < size; i++) arr[i] = r.ReadByte();
            return arr;
        }

        private static void WriteStr(BinaryWriter w, string value, int maxChars)
        {
            string safe = value ?? string.Empty;
            if (safe.Length > maxChars)
            {
                int cut = maxChars;
                if (cut > 0 && char.IsHighSurrogate(safe[cut - 1])) cut--;
                safe = safe.Substring(0, cut);
            }
            byte[] bytes = Encoding.UTF8.GetBytes(safe);
            w.Write((ushort)bytes.Length);
            w.Write(bytes);
        }

        private static string ReadStr(BinaryReader r, int maxChars)
        {
            ushort byteLen = r.ReadUInt16();
            if (byteLen > maxChars * 4) throw new ProtocolFrameException("字符串字节超长: " + byteLen);
            byte[] bytes = r.ReadBytes(byteLen);
            if (bytes.Length != byteLen) throw new ProtocolFrameException("字符串字节截断。");
            string s = Encoding.UTF8.GetString(bytes);
            if (s.Length > maxChars)
            {
                int cut = maxChars;
                if (cut > 0 && char.IsHighSurrogate(s[cut - 1])) cut--;
                s = s.Substring(0, cut);
            }

            return s;
        }
    }
}
