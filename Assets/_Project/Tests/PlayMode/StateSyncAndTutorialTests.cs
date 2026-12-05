#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C2(P1-06/P1-07/P1-10) 事件横幅抢占与错误Toast、超时防幽灵牌、单多人教程与Seat-1兜底测试。</summary>
    public sealed class StateSyncAndTutorialTests
    {
        [Test]
        public void Should_KeepAuthoritativeDeadline_When_PeriodicSnapshotCrossesTheCountdown()
        {
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609);
            using MatchClient host = new MatchClient(new LoopbackSession(hub));
            using MatchClient guest = new MatchClient(new LoopbackSession(hub));
            using MatchClient reconnected = new MatchClient(new LoopbackSession(hub));
            Assert.IsTrue(server.Start());
            Assert.IsTrue(host.Connect("127.0.0.1", 7777, "Host"));
            Assert.IsTrue(guest.Connect("127.0.0.1", 7777, "Guest"));
            const long startedAt = 100000L;
            server.Poll(startedAt);
            Assert.IsTrue(host.State.IsJoined && guest.State.IsJoined);

            List<SnapshotMsg> wireSnapshots = new List<SnapshotMsg>();
            TurnStartMsg? firstTurn = null;
            void CaptureWire(MessageSpyRecord record)
            {
                if (record.MessageType == MessageType.Snapshot)
                    wireSnapshots.Add((SnapshotMsg)MessageCodec.Decode(record.FrameBytes, 0, record.FrameBytes.Length));
                if (record.MessageType == MessageType.TurnStart && !firstTurn.HasValue)
                    firstTurn = (TurnStartMsg)MessageCodec.Decode(record.FrameBytes, 0, record.FrameBytes.Length);
            }

            MessageCodec.OnFrameDispatched += CaptureWire;
            try
            {
                host.StartMatch();
                server.Poll(startedAt);
                Assert.IsFalse(firstTurn.HasValue, "发牌门控中不得收到 TurnStart");
                Assert.AreEqual(2, wireSnapshots.Count);
                Assert.IsTrue(wireSnapshots.TrueForAll(snap => snap.DeadlineMs == 0L));
                Debug.Log($"[M2b] OpeningGate wireDeadline={wireSnapshots[0].DeadlineMs}");

                string token = guest.State.ReconnectToken;
                guest.Disconnect();
                wireSnapshots.Clear();
                Assert.IsTrue(reconnected.Reconnect("127.0.0.1", 7777, token));
                server.Poll(startedAt + 50L);
                Assert.IsTrue(reconnected.State.IsJoined);
                Assert.AreEqual(1, wireSnapshots.Count);
                Assert.AreEqual(0L, wireSnapshots[0].DeadlineMs, "门控期间重连首帧截止时间必须为 0");
                Assert.IsFalse(firstTurn.HasValue);
                Debug.Log($"[M2b] ReconnectGate wireDeadline={wireSnapshots[0].DeadlineMs}");

                long secondAt = startedAt + TurnTimer.SnapshotIntervalMs;
                long firstAt = secondAt - 2000L;
                server.Poll(firstAt);
                host.Poll(firstAt);
                Assert.IsTrue(firstTurn.HasValue);
                TurnStartMsg turn = firstTurn.GetValueOrDefault();
                long firstDeadline = host.State.DeadlineMs;
                Assert.AreEqual(turn.DeadlineMs, firstDeadline);

                wireSnapshots.Clear();
                server.Poll(secondAt);
                host.Poll(secondAt);
                long secondDeadline = host.State.DeadlineMs;
                long remainingDrop = (firstDeadline - firstAt) - (secondDeadline - secondAt);
                Assert.AreEqual(2, wireSnapshots.Count, "周期快照应单播给两名在线玩家");
                Assert.IsTrue(wireSnapshots.TrueForAll(snap =>
                    snap.TurnSeq == turn.TurnSeq && snap.DeadlineMs == turn.DeadlineMs));
                Assert.AreEqual(turn.TurnSeq, host.State.TurnSeq);
                Assert.AreEqual(firstDeadline, secondDeadline);
                Assert.AreEqual(2000L, remainingDrop);
                Debug.Log($"[M2b] Periodic turnSeq={turn.TurnSeq} wireDeadline={wireSnapshots[0].DeadlineMs} " +
                          $"turnDeadline={turn.DeadlineMs} mirror={firstDeadline}/{secondDeadline} remainingDrop={remainingDrop}ms");

                reconnected.Disconnect();
                wireSnapshots.Clear();
                Assert.IsTrue(guest.Reconnect("127.0.0.1", 7777, token));
                server.Poll(secondAt + 50L);
                Assert.IsTrue(guest.State.IsJoined);
                Assert.AreEqual(1, wireSnapshots.Count);
                Assert.AreEqual(turn.DeadlineMs, wireSnapshots[0].DeadlineMs);
                Debug.Log($"[M2b] ReconnectActive wireDeadline={wireSnapshots[0].DeadlineMs}");
            }
            finally
            {
                MessageCodec.OnFrameDispatched -= CaptureWire;
            }
        }

        [Test]
        public void Should_KeepCurrentDeadlineAndCountViolation_When_SameTurnSnapshotIsOlder()
        {
            ClientStateMirror mirror = new ClientStateMirror();
            SnapshotMsg Snapshot(int seq, long deadline) => new SnapshotMsg(seq, (byte)MatchPhase.AwaitingPlay,
                (byte)Rank.Ace, 0, 0, false, new byte[4], new byte[4], System.Array.Empty<int>(), -1, deadline);

            mirror.Apply(new TurnStartMsg(4, 0, (byte)Rank.Ace, 25000L, 0, false));
            mirror.Apply(Snapshot(4, 0L));
            Assert.AreEqual(25000L, mirror.DeadlineMs);
            const string expected = "[INVARIANT] StaleDeadline turnSeq=4 wireDeadline=10000 currentDeadline=25000 count=1";
            LogAssert.Expect(LogType.Warning, expected);
            mirror.Apply(Snapshot(4, 10000L));
            Assert.AreEqual(25000L, mirror.DeadlineMs);
            Assert.AreEqual(1, mirror.StaleDeadlineCount);

            mirror.Apply(Snapshot(5, 0L));
            mirror.Apply(Snapshot(5, 20000L));
            Assert.AreEqual(20000L, mirror.DeadlineMs, "新回合可建立自己的截止时间");
            Assert.AreEqual(1, mirror.StaleDeadlineCount);
        }

        [Test]
        public void Should_SyncHandImmediatelyAndBlockStalePlay_When_TurnTimesOut()
        {
            LoopbackHub hub = new LoopbackHub();
            using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609, presentationDelayScale: 0f);
            server.TurnSecondsOverride = 2;
            Assert.IsTrue(server.Start());

            using MatchClient human = new MatchClient(new LoopbackSession(hub));
            long now = 100000L;
            human.Connect("127.0.0.1", 7777, "HumanHost", 5001UL);
            Pump(server, human, ref now, 5, 50L);
            Assert.IsTrue(server.AddBotToLobby("Bot1"));
            Assert.IsTrue(server.AddBotToLobby("Bot2"));
            Assert.IsTrue(server.AddBotToLobby("Bot3"));
            Pump(server, human, ref now, 3, 50L);

            bool receivedTimeoutSnapshot = false;
            int serverErrorCount = 0;
            human.State.OnStateChanged += msg =>
            {
                if (msg is SnapshotMsg) receivedTimeoutSnapshot = true;
                if (msg is ErrorMsg) serverErrorCount++;
            };

            human.StartMatch();
            // 推进直到轮到 Seat 0 人类回合（AI 无延迟快速通过）
            for (int i = 0; i < 60 && !(human.State.Phase == MatchPhase.AwaitingPlay && human.State.ActiveSeat == human.State.MySeat); i++)
            {
                now += 300L;
                server.Poll(now);
                human.Poll(now);
            }

            Assert.AreEqual(human.State.MySeat, human.State.ActiveSeat, "应轮到人类回合");
            List<int> handBefore = new List<int>(human.State.MyHandIds);
            Assert.GreaterOrEqual(handBefore.Count, 2);

            // 触发 2s 超时自动出牌，并在 0.3s 内验证立即收到私有 Snapshot 同步
            receivedTimeoutSnapshot = false;
            now += 2300L;
            server.Poll(now);
            human.Poll(now);
            now += 50L;
            server.Poll(now);
            human.Poll(now);

            Assert.IsTrue(receivedTimeoutSnapshot, "超时自动出牌后服务端必须立即单播私有 SnapshotMsg");
            Assert.Less(human.State.MyHandIds.Count, handBefore.Count, "客户端 MyHandIds 必须立即减少，不残留幽灵手牌");

            int staleCard = -1;
            for (int i = 0; i < handBefore.Count; i++)
            {
                bool stillHas = false;
                for (int j = 0; j < human.State.MyHandIds.Count; j++)
                {
                    if (human.State.MyHandIds[j] == handBefore[i]) { stillHas = true; break; }
                }

                if (!stillHas) { staleCard = handBefore[i]; break; }
            }

            Assert.GreaterOrEqual(staleCard, 0, "应能定位被超时自动打出的原手牌");

            string blockedLog = string.Empty;
            human.OnLocalPlayBlocked += reason => blockedLog = reason;
            human.SubmitPlayCards(new[] { staleCard });
            Pump(server, human, ref now, 3, 50L);

            Assert.IsNotEmpty(blockedLog, "点击原幽灵牌位必须被客户端本地拦截");
            Assert.AreEqual(0, serverErrorCount, "本地拦截后不得发包到服务端触发 CardNotInHand");
        }

        [Test]
        public void Should_PreemptBannerFadeOutAndIsolateErrorToast_When_EventsArrive()
        {
            LoadZhCsv();
            using AppFlow flow = new AppFlow();
            GameObject canvasGo = CreateTestCanvas();
            try
            {
                TableHud hud = CreateHud(canvasGo.transform, flow);

                hud.HandleNetMessageForBanner(new PlayAcceptedMsg(1, 0, 2, 1), 10f);
                string t1 = hud.CurrentBannerText;
                Assert.IsNotEmpty(t1);

                // 新事件即时抢占，不排队等待
                hud.HandleNetMessageForBanner(new ChallengeResolvedMsg(1, 0, new[] { 5, 6 }, true, 0), 11f);
                string t2 = hud.CurrentBannerText;
                Assert.AreNotEqual(t1, t2, "质疑事件必须立刻抢占上一条出牌横幅");

                hud.HandleNetMessageForBanner(new RouletteResultMsg(1, 0, true, 1, 6), 12f);
                string t3 = hud.CurrentBannerText;
                Assert.AreNotEqual(t2, t3, "轮盘事件必须立刻抢占质疑横幅");

                // 错误消息独立 Toast 显示，绝不覆盖战局横幅
                hud.HandleNetMessageForBanner(new ErrorMsg(1, 1, "InvalidCard"), 12.5f);
                Assert.IsTrue(hud.IsErrorToastVisible, "ErrorMsg 应弹出独立 Toast");
                Assert.AreEqual(t3, hud.CurrentBannerText, "ErrorMsg 不得覆盖战局横幅");

                // 2.5s 后 Toast 自动消失，此时战局横幅仍在（12 + 3.5 = 15.5 > 15.1）
                hud.UpdateBannerAndToastTimers(15.1f);
                Assert.IsFalse(hud.IsErrorToastVisible, "ErrorToast 应在 2.5s 后自动消失");
                Assert.AreEqual(t3, hud.CurrentBannerText, "Toast 消失不应提前清空战局横幅");

                // 3.5s 后战局横幅自动淡出清空
                hud.UpdateBannerAndToastTimers(15.6f);
                Assert.IsEmpty(hud.CurrentBannerText, "战局横幅应在 3.5s 后自动清空");
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void Should_ClearBannerImmediately_When_RoundResets()
        {
            LoadZhCsv();
            using AppFlow flow = new AppFlow();
            GameObject canvasGo = CreateTestCanvas();
            try
            {
                TableHud hud = CreateHud(canvasGo.transform, flow);
                hud.HandleNetMessageForBanner(new RouletteResultMsg(1, 0, false, 1, 6), 20f);
                Assert.IsNotEmpty(hud.CurrentBannerText);

                hud.HandleNetMessageForBanner(new RoundResetMsg(2, 13, new byte[] { 0, 5, 5, 5 }), 20.5f);
                Assert.IsEmpty(hud.CurrentBannerText, "RoundResetMsg 到达时必须强制清空上一轮横幅残留");
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void Should_PauseServerInSoloAndStayNonBlockingInMultiplayer_When_TutorialActive()
        {
            // 1. 单人模式（1 人类 + 3 AI）：教程暂停服务端推进，绝不修改 Time.timeScale
            LoopbackHub soloHub = new LoopbackHub();
            using MatchServer soloServer = new MatchServer(new LoopbackSession(soloHub), seed: 202609, presentationDelayScale: 0f);
            soloServer.TurnSecondsOverride = 2;
            Assert.IsTrue(soloServer.Start());
            using MatchClient soloClient = new MatchClient(new LoopbackSession(soloHub));
            long now = 200000L;
            soloClient.Connect("127.0.0.1", 7777, "Solo", 6001UL);
            Pump(soloServer, soloClient, ref now, 5, 50L);
            Assert.IsTrue(soloServer.AddBotToLobby("B1"));
            Assert.IsTrue(soloServer.AddBotToLobby("B2"));
            Assert.IsTrue(soloServer.AddBotToLobby("B3"));
            Pump(soloServer, soloClient, ref now, 3, 50L);
            Assert.IsTrue(soloServer.IsSoloVsBots);

            soloClient.StartMatch();
            Pump(soloServer, soloClient, ref now, 2, 50L);
            int turnBeforePause = soloClient.State.TurnSeq;

            soloServer.SetPaused(true, now);
            Assert.IsTrue(soloServer.IsPaused);
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "禁止修改全局 Time.timeScale");

            for (int i = 0; i < 20; i++)
            {
                now += 300L;
                soloServer.Poll(now);
                soloClient.Poll(now);
            }

            Assert.AreEqual(turnBeforePause, soloClient.State.TurnSeq, "单人教程暂停期间回合数不得推进");

            soloServer.SetPaused(false, now);
            Assert.IsFalse(soloServer.IsPaused);
            long expectedMinDeadline = now + 1500L;
            Pump(soloServer, soloClient, ref now, 2, 50L);
            Assert.GreaterOrEqual(soloClient.State.DeadlineMs, expectedMinDeadline, "解除暂停后必须重新起算 deadline");

            // 2. 多人模式（2 人类 + 2 AI）：SetPaused(true) 必须被拒绝，且 TutorialOverlay 切换为角落非阻塞形态
            LoopbackHub multiHub = new LoopbackHub();
            using MatchServer multiServer = new MatchServer(new LoopbackSession(multiHub), seed: 202609, presentationDelayScale: 0f);
            Assert.IsTrue(multiServer.Start());
            using MatchClient p1 = new MatchClient(new LoopbackSession(multiHub));
            using MatchClient p2 = new MatchClient(new LoopbackSession(multiHub));
            long mNow = 300000L;
            p1.Connect("127.0.0.1", 7777, "P1", 7001UL);
            p2.Connect("127.0.0.1", 7777, "P2", 7002UL);
            for (int i = 0; i < 6; i++) { mNow += 50L; multiServer.Poll(mNow); p1.Poll(mNow); p2.Poll(mNow); }
            Assert.IsTrue(multiServer.AddBotToLobby("BotA"));
            Assert.IsTrue(multiServer.AddBotToLobby("BotB"));
            Assert.IsFalse(multiServer.IsSoloVsBots, "2 名人类玩家的房间不得判定为单人模式");

            multiServer.SetPaused(true, mNow);
            Assert.IsFalse(multiServer.IsPaused, "多人联机模式严禁暂停对局");

            GameObject canvasGo = CreateTestCanvas();
            try
            {
                GameObject tutGo = new GameObject("TutorialOverlay", typeof(RectTransform));
                tutGo.transform.SetParent(canvasGo.transform, false);
                TutorialOverlay overlay = tutGo.AddComponent<TutorialOverlay>();
                overlay.Initialize();
                overlay.SetCompactCornerMode(true);
                Assert.IsTrue(overlay.IsCompactCornerMode);
                Assert.IsFalse(overlay.IsBlockingModal, "多人角落提示条不得阻塞交互或锁定相机");
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void Should_FallbackToUnknownPlayer_And_UseEscInControlHints()
        {
            LoadZhCsv();
            string invalidNeg = TableHud.ResolveSeatLabel(-1);
            string invalidHigh = TableHud.ResolveSeatLabel(99);
            Assert.AreEqual("未知玩家", invalidNeg, "无效座位 -1 必须兜底为「未知玩家」");
            Assert.AreEqual("未知玩家", invalidHigh);
            StringAssert.DoesNotContain("-1", invalidNeg);

            string hintZh = Localizer.Get("ui.table.hint_controls");
            StringAssert.DoesNotContain("右键取消", hintZh);
            StringAssert.Contains("Esc", hintZh);
            StringAssert.Contains("Esc", Localizer.Get("ui.tut.step2"));
        }

        private static void LoadZhCsv()
        {
            string csvPath = System.IO.Path.Combine(Application.dataPath, "_Project", "Settings", "Localization", "Loc_zh-Hans.csv");
            Localizer.LoadLanguageCsv(Localizer.LangZhHans, System.IO.File.ReadAllText(csvPath));
            Localizer.SetLanguage(Localizer.LangZhHans);
        }

        private static void Pump(MatchServer server, MatchClient client, ref long now, int steps, long deltaMs)
        {
            for (int i = 0; i < steps; i++)
            {
                now += deltaMs;
                server.Poll(now);
                client.Poll(now);
            }
        }

        private static GameObject CreateTestCanvas()
        {
            GameObject go = new GameObject("C2_TestCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            return go;
        }

        private static TableHud CreateHud(Transform parent, AppFlow flow)
        {
            GameObject go = new GameObject("TableHud", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            TableHud hud = go.AddComponent<TableHud>();
            hud.Initialize(flow);
            return hud;
        }
    }
}
