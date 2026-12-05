#nullable enable

using System.Collections;
using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Game.Presentation;
using BluffHouse.Game.Table;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>验证 v3 帧及断线期间轮盘结果的补发与表现去重。</summary>
    public sealed class RouletteReconnectTests
    {
        [Test]
        public void Should_UseVersionThreeByteVectors_When_EncodingReconnectAndRoulette()
        {
            Assert.AreEqual(3, BluffHouse.Net.Protocol.ProtocolVersion.Current);
            byte[] roulette = MessageCodec.Encode(new RouletteResultMsg(7, 2, true, 3, 6));
            CollectionAssert.AreEqual(new byte[] { 108, 8, 0, 7, 0, 0, 0, 2, 1, 3, 6 }, roulette);
            Assert.AreEqual(7, ((RouletteResultMsg)MessageCodec.Decode(roulette, 0, roulette.Length)).TurnSeq);

            byte[] reconnect = MessageCodec.Encode(new ReconnectMsg("r", 3, 9));
            CollectionAssert.AreEqual(new byte[] { 8, 11, 0, 1, 0, 114, 3, 0, 0, 0, 9, 0, 0, 0 }, reconnect);
            Assert.AreEqual(3, ((ReconnectMsg)MessageCodec.Decode(reconnect, 0, reconnect.Length)).ProtocolVersion);

            byte[] ack = MessageCodec.Encode(new CommandAckMsg(7));
            CollectionAssert.AreEqual(new byte[] { 115, 4, 0, 7, 0, 0, 0 }, ack);
            byte[] v2Roulette = { 108, 4, 0, 2, 1, 3, 6 };
            byte[] v2Reconnect = { 8, 7, 0, 1, 0, 114, 9, 0, 0, 0 };
            Assert.Throws<ProtocolFrameException>(() => MessageCodec.Decode(v2Roulette, 0, v2Roulette.Length));
            Assert.Throws<ProtocolFrameException>(() => MessageCodec.Decode(v2Reconnect, 0, v2Reconnect.Length));
            Debug.Log($"[M3c] v3 RouletteResult={System.BitConverter.ToString(roulette)} Reconnect={System.BitConverter.ToString(reconnect)} CommandAck={System.BitConverter.ToString(ack)}");
        }

        [UnityTest]
        public IEnumerator Should_PlayMissedRouletteOnceWithoutStoppingCountdown_When_Reconnecting()
        {
            yield return SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);
            TableController controller = TableController.Active!;
            Assert.IsNotNull(controller);
            EventPlayer player = controller.EventPlayer!;
            Assert.IsNotNull(player);
            player.SetDurationScale(0.25f);

            LoopbackHub hub = new LoopbackHub();
            using LoopbackSession wireServer = new LoopbackSession(hub);
            using MatchServer server = new MatchServer(wireServer, seed: 202609, presentationDelayScale: 0f);
            using MatchClient host = new MatchClient(new LoopbackSession(hub));
            using MatchClient guest = new MatchClient(new LoopbackSession(hub));
            using MatchClient guestTwo = new MatchClient(new LoopbackSession(hub));
            using LoopbackSession freshWire = new LoopbackSession(hub);
            using MatchClient fresh = new MatchClient(freshWire);
            MatchClient[] players = { host, guest, guestTwo };
            long now = 100000L;
            Assert.IsTrue(server.Start());
            for (int i = 0; i < players.Length; i++)
                Assert.IsTrue(players[i].Connect("127.0.0.1", 7777, "Player" + i));
            Pump(server, host, now);
            host.StartMatch();
            Pump(server, host, ++now);
            MatchClient firstActor = players[host.State.ActiveSeat];
            firstActor.SubmitPlayCards(new[] { firstActor.State.MyHandIds[0] });
            Pump(server, host, ++now);

            MatchClient challenger = players[host.State.ActiveSeat];
            int challengeTurn = challenger.State.TurnSeq;
            MatchClient offline = challenger == guest ? guestTwo : guest;
            string savedToken = offline.State.ReconnectToken;
            offline.Disconnect();
            challenger.SubmitChallenge();
            Pump(server, host, ++now);
            Assert.IsFalse(offline.State.LastRoulette.HasValue);
            Assert.IsTrue(host.State.LastRoulette.HasValue);
            RouletteResultMsg resolved = host.State.LastRoulette.GetValueOrDefault();
            Assert.AreEqual(challengeTurn, resolved.TurnSeq);

            List<MessageType> received = new List<MessageType>();
            int rouletteFrames = 0;
            int rouletteStarts = 0;
            fresh.State.OnStateChanged += msg => received.Add(msg.Type);
            player.OnStepStarted += step =>
            {
                if (step == PresentationStepKind.RouletteOutcome) rouletteStarts++;
            };
            void CountReplayFrames(MessageSpyRecord frame)
            {
                if (frame.TargetConnectionId == freshWire.LocalConnectionId && frame.MessageType == MessageType.RouletteResult)
                    rouletteFrames++;
            }

            MessageCodec.OnFrameDispatched += CountReplayFrames;
            try
            {
                Assert.IsTrue(fresh.Reconnect("127.0.0.1", 7777, savedToken));
                Pump(server, fresh, ++now);
                Assert.IsTrue(fresh.State.IsJoined);
                Assert.AreEqual(1, rouletteFrames);
                Assert.AreEqual(MatchPhase.AwaitingPlay, fresh.State.Phase);
                int snapshotIndex = received.IndexOf(MessageType.Snapshot);
                int rouletteIndex = received.IndexOf(MessageType.RouletteResult);
                Assert.GreaterOrEqual(snapshotIndex, 0);
                Assert.Greater(rouletteIndex, snapshotIndex);
                Assert.AreEqual(resolved.TurnSeq, fresh.State.LastRoulette?.TurnSeq);
                Assert.AreEqual(resolved.Seat, fresh.State.LastRoulette?.Seat);

                controller.BindMirror(fresh.State);
                Assert.AreEqual(1, rouletteStarts);
                Assert.IsTrue(player.IsPlaying);
                long before = fresh.State.DeadlineMs - now;
                wireServer.SendToClient(freshWire.LocalConnectionId, MessageCodec.Encode(resolved));
                now += 1000L;
                Pump(server, fresh, now);
                long after = fresh.State.DeadlineMs - now;
                Assert.AreEqual(1000L, before - after);
                Assert.AreEqual(MatchPhase.AwaitingPlay, fresh.State.Phase);
                Assert.AreEqual(1, rouletteStarts);
                Debug.Log($"[M3c] snapshotIndex={snapshotIndex} rouletteIndex={rouletteIndex} turnSeq={resolved.TurnSeq} seat={resolved.Seat} countdownWhilePlaying={before}->{after}");

                float timeout = Time.realtimeSinceStartup + 4f;
                while (player.IsPlaying && Time.realtimeSinceStartup < timeout) yield return null;
                Assert.IsFalse(player.IsPlaying);
                Assert.IsTrue(fresh.State.HasPresentedRoulette(resolved));
                Assert.AreEqual(1, rouletteStarts);

                fresh.Disconnect();
                Assert.IsTrue(fresh.Reconnect("127.0.0.1", 7777, savedToken));
                Pump(server, fresh, ++now);
                controller.BindMirror(fresh.State);
                Assert.IsTrue(fresh.State.IsJoined);
                Assert.AreEqual(3, rouletteFrames, "服务端再次补发，接收端按本局键去重");
                Assert.AreEqual(1, rouletteStarts);
                Assert.IsFalse(player.IsPlaying);
                Debug.Log($"[M3c] wireRouletteFrames={rouletteFrames} presentationStarts={rouletteStarts} presented={fresh.State.HasPresentedRoulette(resolved)}");
            }
            finally
            {
                MessageCodec.OnFrameDispatched -= CountReplayFrames;
                controller.BindMirror(null);
            }
        }

        private static void Pump(MatchServer server, MatchClient client, long nowMs)
        {
            server.Poll(nowMs);
            client.Poll(nowMs);
        }
    }
}
