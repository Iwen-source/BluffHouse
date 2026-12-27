#nullable enable

using System;
using BluffHouse.Core;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using NUnit.Framework;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>2026-12-27 全仓审计确认问题的回归测试（修复前均会失败）。</summary>
    public sealed class AuditRegressionTests
    {
        [Test]
        public void Should_ThrowProtocolFrameException_When_FrameIsTruncated()
        {
            // PlayCards 声明 255 张牌但帧体被截断：修复前抛 EndOfStreamException 穿透消息处理。
            byte[] frame = { (byte)MessageType.PlayCards, 7, 0, 1, 0, 0, 0, 0, 255, 0 };
            Assert.Throws<ProtocolFrameException>(() => MessageCodec.Decode(frame, 0, frame.Length));
        }

        [Test]
        public void Should_ThrowProtocolFrameException_When_FrameHasTrailingBytes()
        {
            byte[] frame = MessageCodec.Encode(new PassMsg(1, 0));
            byte[] padded = new byte[frame.Length + 1];
            Array.Copy(frame, padded, frame.Length);
            padded[1] = (byte)(frame[1] + 1);
            Assert.Throws<ProtocolFrameException>(() => MessageCodec.Decode(padded, 0, padded.Length));
        }

        [Test]
        public void Should_ThrowProtocolFrameException_When_OffsetOutOfRange()
        {
            byte[] frame = MessageCodec.Encode(new PassMsg(1, 0));
            Assert.Throws<ProtocolFrameException>(() => MessageCodec.Decode(frame, -1, frame.Length));
            Assert.Throws<ProtocolFrameException>(() => MessageCodec.Decode(frame, 2, frame.Length));
        }

        [Test]
        public void Should_PromoteNextSeatToHost_When_HostLeavesLobby()
        {
            ClientRegistry registry = new ClientRegistry(new DeterministicRng(1));
            Assert.IsTrue(registry.TryRegister(10, 0UL, "Host", out SeatRegistration? host, out _, out _));
            Assert.IsTrue(registry.TryRegister(11, 0UL, "Guest", out SeatRegistration? guest, out _, out _));
            Assert.AreEqual(host!.Seat, registry.HostSeat);
            registry.RemoveSeat(host.Seat);
            Assert.AreEqual(guest!.Seat, registry.HostSeat, "房主离开后应由剩余玩家接任，而不是无人能开局");
        }

        [Test]
        public void Should_UseLongRandomToken_When_Registering()
        {
            ClientRegistry registry = new ClientRegistry(new DeterministicRng(1));
            Assert.IsTrue(registry.TryRegister(10, 0UL, "Host", out SeatRegistration? host, out _, out _));
            Assert.GreaterOrEqual(host!.ReconnectToken.Length, 32, "重连令牌须为高熵随机串");
        }

        [Test]
        public void Should_StripRichTextAndBidiControls_When_SanitizingName()
        {
            string cleaned = NameSanitizer.Sanitize("<color=red>ab\u202Ecd");
            Assert.IsFalse(cleaned.Contains("<"), cleaned);
            Assert.IsFalse(cleaned.Contains(">"), cleaned);
            Assert.IsFalse(cleaned.Contains("\u202E"), cleaned);
        }

        [Test]
        public void Should_RejectConfig_When_PlayerCountOrTurnSecondsOutOfRange()
        {
            string[] names5 = { "a", "b", "c", "d", "e" };
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new MatchStateMachine(new MatchConfig { PlayerCount = 5, StartingHand = 2 }, names5, 1, new EventLog()));
            string[] names2 = { "a", "b" };
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new MatchStateMachine(new MatchConfig { PlayerCount = 2, TurnSeconds = 0 }, names2, 1, new EventLog()));
        }
    }
}
