#nullable enable

using System.Collections;
using System.Collections.Generic;
using BluffHouse.Net.Client;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>断线重连恢复手牌与回合序号 PlayMode 测试。</summary>
    public sealed class ReconnectTests
    {
        /// <summary>验证客户端断线 5 秒后凭令牌重连，能精确恢复断线前的私有手牌与 TurnSeq。</summary>
        [UnityTest]
        public IEnumerator Reconnect_RestoresHandAndTurn()
        {
            LoopbackHub hub = new LoopbackHub(LoopbackNetworkProfile.Ideal, 5050);
            MatchServer server = new MatchServer(new LoopbackSession(hub), 5051, presentationDelayScale: 0f);
            server.Start(7777);

            MatchClient[] clients = new MatchClient[4];
            long nowMs = 1000L;

            for (int i = 0; i < 4; i++)
            {
                clients[i] = new MatchClient(new LoopbackSession(hub));
                clients[i].Connect("127.0.0.1", 7777, "P" + i, (ulong)(4000 + i));
            }

            for (int s = 0; s < 5; s++) { nowMs += 20L; server.Poll(nowMs); hub.Pump(nowMs); }
            clients[0].StartMatch(0);
            for (int s = 0; s < 5; s++) { nowMs += 20L; server.Poll(nowMs); hub.Pump(nowMs); }

            // 挑选一名非当前行动者的非房主座位断线 5 秒，确保不触发 AI 立即代打也不触发房主解散
            int activeSeat = clients[0].State.ActiveSeat;
            int targetSeat = (activeSeat + 2) % 4;
            if (targetSeat == 0) targetSeat = (activeSeat + 1) % 4;

            MatchClient target = clients[targetSeat];
            string savedToken = target.State.ReconnectToken;
            int turnBefore = target.State.TurnSeq;
            List<int> handBefore = new List<int>(target.State.MyHandIds);
            Assert.AreEqual(5, handBefore.Count);

            // 模拟断线并经过 5 秒（远小于 60s 宽限期）
            target.Disconnect();
            nowMs += 5000L;
            server.Poll(nowMs);
            hub.Pump(nowMs);
            yield return null;

            // 用新客户端会话凭原令牌重连
            MatchClient reconnected = new MatchClient(new LoopbackSession(hub));
            Assert.IsTrue(reconnected.Reconnect("127.0.0.1", 7777, savedToken));
            for (int s = 0; s < 5; s++)
            {
                nowMs += 20L;
                server.Poll(nowMs);
                reconnected.Poll(nowMs);
                hub.Pump(nowMs);
            }

            Assert.IsTrue(reconnected.State.IsJoined);
            Assert.AreEqual(targetSeat, reconnected.State.MySeat);
            Assert.AreEqual(turnBefore, reconnected.State.TurnSeq);
            CollectionAssert.AreEquivalent(handBefore, reconnected.State.MyHandIds);

            reconnected.Dispose();
            for (int i = 0; i < 4; i++) clients[i].Dispose();
            server.Dispose();
        }
    }
}
