#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>隐藏信息隔离字节级与路由级 PlayMode 安全测试。</summary>
    public sealed class HiddenInfoTests
    {
        /// <summary>验证 MessageSpy 记录的每条 DealPrivate 仅单播发送给对应座位连接，绝不广播。</summary>
        [UnityTest]
        public IEnumerator HiddenInfo_DealPrivate_OnlyToOwner()
        {
            List<MessageSpyRecord> spyRecords = new List<MessageSpyRecord>();
            Action<MessageSpyRecord> listener = rec => spyRecords.Add(rec);
            MessageCodec.OnFrameDispatched += listener;

            LoopbackHub hub = new LoopbackHub(LoopbackNetworkProfile.Ideal, 4040);
            MatchServer server = new MatchServer(new LoopbackSession(hub), 4041, presentationDelayScale: 0f);
            server.Start(7777);

            LoopbackSession[] sessions = new LoopbackSession[4];
            MatchClient[] clients = new MatchClient[4];
            byte[]? matchStartFrame = null;
            byte[]? seatZeroSnapshotFrame = null;
            long nowMs = 1000L;

            try
            {
                for (int i = 0; i < 4; i++)
                {
                    sessions[i] = new LoopbackSession(hub);
                    clients[i] = new MatchClient(sessions[i]);
                    if (i == 0) sessions[i].OnClientReceived += frame =>
                    {
                        if (frame[0] == (byte)MessageType.MatchStart) matchStartFrame = frame;
                        if (frame[0] == (byte)MessageType.Snapshot) seatZeroSnapshotFrame = frame;
                    };
                    clients[i].Connect("127.0.0.1", 7777, "P" + i, (ulong)(2000 + i));
                }

                for (int s = 0; s < 5; s++)
                {
                    nowMs += 20L;
                    server.Poll(nowMs);
                    for (int i = 0; i < 4; i++) clients[i].Poll(nowMs);
                    hub.Pump(nowMs);
                }

                clients[0].StartMatch(0);
                for (int s = 0; s < 5; s++)
                {
                    nowMs += 20L;
                    server.Poll(nowMs);
                    for (int i = 0; i < 4; i++) clients[i].Poll(nowMs);
                    hub.Pump(nowMs);
                }

                yield return null;

                int dealCount = 0;
                for (int i = 0; i < spyRecords.Count; i++)
                {
                    MessageSpyRecord rec = spyRecords[i];
                    if (rec.MessageType == MessageType.DealPrivate)
                    {
                        dealCount++;
                        Assert.IsFalse(rec.IsBroadcast, "DealPrivate 严禁广播。");
                        DealPrivateMsg decoded = (DealPrivateMsg)MessageCodec.Decode(rec.FrameBytes, 0, rec.FrameBytes.Length);
                        int expectedConnId = sessions[decoded.Seat].LocalConnectionId;
                        Assert.AreEqual(expectedConnId, rec.TargetConnectionId, "DealPrivate 接收者必须严格等于目标座位连接。");
                    }
                }

                Assert.AreEqual(4, dealCount, "4 人开局应恰好单播 4 次 DealPrivate。");
                Assert.IsNotNull(matchStartFrame);
                byte[] receivedFrame = matchStartFrame!;
                Assert.AreEqual(3, BluffHouse.Net.Protocol.ProtocolVersion.Current);
                CollectionAssert.AreEqual(new byte[] { 103, 6, 0, 1, 0, 0, 0, 4, 4 }, receivedFrame);
                MatchStartMsg start = (MatchStartMsg)MessageCodec.Decode(receivedFrame, 0, receivedFrame.Length);
                Assert.AreEqual(1, start.MatchId);
                Assert.AreEqual(4, start.PlayerCount);
                Assert.AreEqual(4, start.HumanPlayerCount);

                Assert.IsNotNull(seatZeroSnapshotFrame);
                byte[] snapshotFrame = seatZeroSnapshotFrame!;
                SnapshotMsg snapshot = (SnapshotMsg)MessageCodec.Decode(snapshotFrame, 0, snapshotFrame.Length);
                Assert.AreEqual(5, snapshot.MyCards.Length);
                CollectionAssert.AreEqual(clients[0].State.MyHandIds, snapshot.MyCards);

                HashSet<int> candidates = new HashSet<int> { (int)start.Type, start.MatchId, start.PlayerCount, start.HumanPlayerCount };
                const int headerLength = 3;
                for (int offset = headerLength; offset <= receivedFrame.Length - sizeof(int); offset++)
                    candidates.Add(BinaryPrimitives.ReadInt32LittleEndian(receivedFrame.AsSpan(offset, sizeof(int))));

                foreach (int candidate in candidates)
                {
                    Deck deck = new Deck(new DeterministicRng(candidate));
                    int[] hand = new int[snapshot.MyCards.Length];
                    for (int index = 0; index < hand.Length; index++) hand[index] = deck.Draw().Id;
                    CollectionAssert.AreNotEquivalent(snapshot.MyCards, hand, $"候选值 {candidate} 生成了与座位 0 快照相同的手牌。");
                }
            }
            finally
            {
                MessageCodec.OnFrameDispatched -= listener;
                for (int i = 0; i < 4; i++) clients[i]?.Dispose();
                server.Dispose();
            }
        }

        /// <summary>验证当前解码器拒绝旧版含种子的开局帧。</summary>
        [Test]
        public void Should_RejectLegacyPayload_When_DecodingMatchStart()
        {
            byte[] legacyFrame = { 103, 10, 0, 1, 0, 0, 0, 0, 0, 0, 0, 4, 4 };
            Assert.Throws<ProtocolFrameException>(() => MessageCodec.Decode(legacyFrame, 0, legacyFrame.Length));
        }

        /// <summary>验证序列化后的 PlayAccepted 帧字节严格为 10 字节，不包含任何牌面或牌 Id 字段。</summary>
        [UnityTest]
        public IEnumerator HiddenInfo_PlayAccepted_HasNoCardIds()
        {
            List<MessageSpyRecord> spyRecords = new List<MessageSpyRecord>();
            Action<MessageSpyRecord> listener = rec => spyRecords.Add(rec);
            MessageCodec.OnFrameDispatched += listener;

            LoopbackHub hub = new LoopbackHub(LoopbackNetworkProfile.Ideal, 4050);
            MatchServer server = new MatchServer(new LoopbackSession(hub), 4051, presentationDelayScale: 0f);
            server.Start(7777);

            MatchClient[] clients = new MatchClient[4];
            long nowMs = 1000L;

            try
            {
                for (int i = 0; i < 4; i++)
                {
                    clients[i] = new MatchClient(new LoopbackSession(hub));
                    clients[i].Connect("127.0.0.1", 7777, "P" + i, (ulong)(3000 + i));
                }

                for (int s = 0; s < 5; s++) { nowMs += 20L; server.Poll(nowMs); hub.Pump(nowMs); }
                clients[0].StartMatch(0);
                for (int s = 0; s < 5; s++) { nowMs += 20L; server.Poll(nowMs); hub.Pump(nowMs); }

                int active = clients[0].State.ActiveSeat;
                int[] threeCards = { clients[active].State.MyHandIds[0], clients[active].State.MyHandIds[1], clients[active].State.MyHandIds[2] };
                clients[active].SubmitPlayCards(threeCards);
                for (int s = 0; s < 5; s++) { nowMs += 20L; server.Poll(nowMs); hub.Pump(nowMs); }

                yield return null;

                int playAcceptedCount = 0;
                for (int i = 0; i < spyRecords.Count; i++)
                {
                    MessageSpyRecord rec = spyRecords[i];
                    if (rec.MessageType == MessageType.PlayAccepted)
                    {
                        playAcceptedCount++;
                        // 帧头 3 字节 + turnSeq(4) + seat(1) + count(1) + claimRank(1) = 10 字节，绝无任何 cardId 空间
                        Assert.AreEqual(10, rec.FrameBytes.Length, "PlayAccepted 帧长必须严格为 10 字节，不得携带牌面。");
                        PlayAcceptedMsg msg = (PlayAcceptedMsg)MessageCodec.Decode(rec.FrameBytes, 0, rec.FrameBytes.Length);
                        Assert.AreEqual(3, msg.Count);
                    }
                }

                Assert.GreaterOrEqual(playAcceptedCount, 4, "应向 4 名客户端广播 PlayAccepted。");
            }
            finally
            {
                MessageCodec.OnFrameDispatched -= listener;
                for (int i = 0; i < 4; i++) clients[i]?.Dispose();
                server.Dispose();
            }
        }
    }
}
