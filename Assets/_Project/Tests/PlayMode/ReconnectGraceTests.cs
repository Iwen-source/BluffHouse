#nullable enable

using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>验证对局内重连宽限、应答及过期令牌失效。</summary>
    public sealed class ReconnectGraceTests
    {
        [TestCase(59000L, true, "reconnected")]
        [TestCase(61002L, false, "reconnect_token_expired")]
        public void Should_EnforceGraceAndInvalidateToken_When_GuestReconnectsAfterDisconnect(
            long offlineMs, bool expectedOk, string expectedReason)
        {
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609, presentationDelayScale: 0f);
            using MatchClient host = new MatchClient(new LoopbackSession(hub));
            using MatchClient guest = new MatchClient(new LoopbackSession(hub));
            using MatchClient reconnect = new MatchClient(new LoopbackSession(hub));
            using MatchClient retry = new MatchClient(new LoopbackSession(hub));
            const long disconnectedAt = 100000L;
            Assert.IsTrue(server.Start());
            Assert.IsTrue(host.Connect("127.0.0.1", 7777, "Host"));
            Assert.IsTrue(guest.Connect("127.0.0.1", 7777, "Guest"));
            server.Poll(disconnectedAt);
            Assert.IsTrue(host.State.IsJoined && guest.State.IsJoined);
            host.StartMatch();
            server.Poll(disconnectedAt);
            Assert.IsTrue(server.IsMatchRunning);

            int guestSeat = guest.State.MySeat;
            string token = guest.State.ReconnectToken;
            guest.Disconnect();
            SeatRegistration? registration = server.Registry.GetSeat(guestSeat);
            Assert.IsNotNull(registration);
            Assert.AreEqual(disconnectedAt, registration!.DisconnectedAtMs);

            long reconnectAt = disconnectedAt + offlineMs;
            HelloAckMsg ack = ReconnectAndReadAck(server, reconnect, token, reconnectAt);
            Debug.Log($"[M2c] offlineMs={offlineMs} HelloAck.Ok={ack.Ok} Reason={ack.Reason}");
            Assert.AreEqual(expectedOk, ack.Ok);
            Assert.AreEqual(expectedReason, ack.Reason);
            Assert.AreEqual(expectedOk, registration.IsConnected);

            if (!expectedOk)
            {
                HelloAckMsg retryAck = ReconnectAndReadAck(server, retry, token, reconnectAt + 1L);
                Debug.Log($"[M2c] oldTokenRetry HelloAck.Ok={retryAck.Ok} Reason={retryAck.Reason}");
                Assert.IsFalse(retryAck.Ok);
                Assert.AreEqual("invalid_token", retryAck.Reason, "过期 token 必须已从索引移除");
                server.Poll(reconnectAt + 2000L);
                Assert.IsFalse(reconnect.IsConnected);
                Assert.IsFalse(retry.IsConnected);
            }
        }

        [Test]
        public void Should_ReturnRoomNotFound_When_ReconnectingBeforeAnyRoomExists()
        {
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609);
            using MatchClient client = new MatchClient(new LoopbackSession(hub));
            Assert.IsTrue(server.Start());

            HelloAckMsg ack = ReconnectAndReadAck(server, client, "missing-room-token", 100000L);
            Debug.Log($"[M2c] missingRoom HelloAck.Ok={ack.Ok} Reason={ack.Reason}");
            Assert.IsFalse(ack.Ok);
            Assert.AreEqual("room_not_found", ack.Reason);
        }

        private static HelloAckMsg ReconnectAndReadAck(MatchServer server, MatchClient client, string token, long nowMs)
        {
            HelloAckMsg? received = null;
            client.State.OnStateChanged += message =>
            {
                if (message is HelloAckMsg ack) received = ack;
            };
            Assert.IsTrue(client.Reconnect("127.0.0.1", 7777, token));
            server.Poll(nowMs);
            client.Poll(nowMs);
            Assert.IsTrue(received.HasValue, "客户端必须实际收到服务端重连应答");
            return received.GetValueOrDefault();
        }
    }
}
