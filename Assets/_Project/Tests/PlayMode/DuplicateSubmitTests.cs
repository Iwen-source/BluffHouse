#nullable enable

using System.Collections.Generic;
using System.Collections;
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
    /// <summary>通过座位 0 的线帧与实际接收事件验证两层出牌去重。</summary>
    public sealed class DuplicateSubmitTests
    {
        [UnityTest]
        public IEnumerator Should_NotBroadcastTwice_When_DuplicateSubmitInSameFrame() => VerifySingleBroadcast(rawRetry: false);

        [UnityTest]
        public IEnumerator Should_AcknowledgeWithoutSecondAnimation_When_ServerReceivesIdenticalCommand() => VerifySingleBroadcast(rawRetry: true);

        private static IEnumerator VerifySingleBroadcast(bool rawRetry)
        {
            yield return SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);
            TableController controller = TableController.Active!;
            Assert.IsNotNull(controller);
            EventPlayer player = controller.EventPlayer!;
            Assert.IsNotNull(player);
            player.SetDurationScale(0.05f);
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609, presentationDelayScale: 0f);
            using LoopbackSession hostSession = new LoopbackSession(hub);
            using MatchClient host = new MatchClient(hostSession);
            using LoopbackSession guestSession = new LoopbackSession(hub);
            using MatchClient guest = new MatchClient(guestSession);
            Assert.IsTrue(server.Start());
            Assert.IsTrue(host.Connect("127.0.0.1", 7777, "Host"));
            Assert.IsTrue(guest.Connect("127.0.0.1", 7777, "Guest"));
            server.Poll(100000L);
            Assert.AreEqual(0, host.State.MySeat);
            Assert.AreEqual(1, guest.State.MySeat);
            host.StartMatch();
            server.Poll(100001L);
            host.Poll(100001L);

            MatchClient actor = host.State.ActiveSeat == 0 ? host : guest;
            int actorConnectionId = actor == host ? hostSession.LocalConnectionId : guestSession.LocalConnectionId;
            int turnSeq = actor.State.TurnSeq;
            int handBefore = actor.State.MyHandIds.Count;
            Assert.Greater(turnSeq, 0);
            Assert.Greater(handBefore, 0);
            int[] cards = { actor.State.MyHandIds[0] };
            List<int> wireSeqs = new List<int>();
            List<int> receivedSeqs = new List<int>();
            List<int> ackSeqs = new List<int>();
            int ackFrames = 0;
            int playAnimations = 0;
            void CaptureSeatZero(MessageSpyRecord frame)
            {
                if (frame.MessageType == MessageType.CommandAck)
                {
                    Assert.AreEqual(actorConnectionId, frame.TargetConnectionId);
                    Assert.IsFalse(frame.IsBroadcast);
                    ackFrames++;
                }
                if (frame.TargetConnectionId != hostSession.LocalConnectionId || frame.MessageType != MessageType.PlayAccepted) return;
                PlayAcceptedMsg accepted = (PlayAcceptedMsg)MessageCodec.Decode(frame.FrameBytes, 0, frame.FrameBytes.Length);
                wireSeqs.Add(accepted.TurnSeq);
            }

            host.State.OnStateChanged += msg =>
            {
                if (msg is PlayAcceptedMsg accepted) receivedSeqs.Add(accepted.TurnSeq);
            };
            actor.State.OnStateChanged += msg =>
            {
                if (msg is CommandAckMsg ack) ackSeqs.Add(ack.TurnSeq);
            };
            controller.BindMirror(actor.State);
            player.OnStepStarted += step =>
            {
                if (step == PresentationStepKind.PlayCardsProcess) playAnimations++;
            };
            MessageCodec.OnFrameDispatched += CaptureSeatZero;
            try
            {
                actor.SubmitPlayCards(cards);
                if (rawRetry) actor.SendRaw(new PlayCardsMsg(turnSeq, (byte)actor.State.MySeat, cards));
                else actor.SubmitPlayCards(cards);
                server.Poll(100002L);
                host.Poll(100002L);
                float waitUntil = Time.realtimeSinceStartup + 3f;
                while (player.IsPlaying && Time.realtimeSinceStartup < waitUntil) yield return null;
                Assert.IsFalse(player.IsPlaying);
                Debug.Log($"[M3b] rawRetry={rawRetry} turnSeq={turnSeq} receiver=0 wire={wireSeqs.Count} received={receivedSeqs.Count} submitterAck={ackSeqs.Count} playAnimations={playAnimations}");
                CollectionAssert.AreEqual(new[] { turnSeq }, wireSeqs);
                CollectionAssert.AreEqual(wireSeqs, receivedSeqs);
                CollectionAssert.AreEqual(rawRetry ? new[] { turnSeq } : System.Array.Empty<int>(), ackSeqs);
                Assert.AreEqual(ackSeqs.Count, ackFrames);
                Assert.AreEqual(1, playAnimations);
                Assert.AreEqual(handBefore - 1, actor.State.MyHandIds.Count);
            }
            finally
            {
                MessageCodec.OnFrameDispatched -= CaptureSeatZero;
                controller.BindMirror(null);
            }
        }
    }
}
