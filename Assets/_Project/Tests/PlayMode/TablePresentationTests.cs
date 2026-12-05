#nullable enable

using System;
using System.Collections;
using System.IO;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Table;
using BluffHouse.Net.Protocol;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>M4 3D 酒吧场景与演出队列 PlayMode 集成测试：覆盖发牌→出牌→质疑翻牌→轮盘→中弹→结算与音量持久化。</summary>
    public sealed class TablePresentationTests
    {
        [UnityTest]
        public IEnumerator TableScene_PlaysFullPresentationSequence_WithoutErrors()
        {
            StringAssert.StartsWith(Path.Combine(Directory.GetCurrentDirectory(), "Temp"), AudioSettingsStore.DefaultPath);
            Assert.AreEqual(120, AudioSettingsStore.Load().targetFrameRate);
            Assert.AreEqual(120, Application.targetFrameRate);

            AsyncOperation? loadOp = SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Table.unity 未注册至 EditorBuildSettings");
            while (!loadOp!.isDone) yield return null;
            yield return null;

            TableController? controller = TableController.Active;
            Assert.IsNotNull(controller, "Table.unity 缺少 TableController");
            Assert.IsNotNull(controller!.CameraRig, "缺少第一人称 CameraRig");
            Assert.IsNotNull(controller.HandView, "缺少 3D HandView");
            Assert.IsNotNull(controller.EventPlayer, "缺少 EventPlayer");
            Assert.IsNotNull(controller.AudioDirector, "缺少 AudioDirector");

            // 验证音量设置持久化写入与生效
            string tempSettings = Path.Combine(Path.GetTempPath(), "BluffHouse_TableAudio_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                controller.AudioDirector!.Configure(null, tempSettings);
                controller.AudioDirector.SetVolumes(0.65f, 0.40f, 0.80f, saveToDisk: true);
                Assert.AreEqual(0.65f, controller.AudioDirector.MasterVolume, 0.001f);
                AudioSettingsData reloaded = AudioSettingsStore.Load(tempSettings);
                Assert.AreEqual(0.40f, reloaded.musicVolume, 0.001f);
                Assert.AreEqual(0.80f, reloaded.sfxVolume, 0.001f);
            }
            finally
            {
                if (File.Exists(tempSettings)) File.Delete(tempSettings);
            }

            // 加速演出倍率以在 1 秒内完整走完整个发牌→出牌→质疑翻牌→轮盘→中弹→结算队列
            controller.EventPlayer!.SetDurationScale(0.05f);
            float peakRedFlash = 0f;
            controller.EventPlayer.OnRedFlashChanged += alpha =>
            {
                if (alpha > peakRedFlash) peakRedFlash = alpha;
            };

            controller.SimulateMessageForTest(new MatchStartMsg(1, 4, 4), localSeat: 0);
            controller.SimulateMessageForTest(new DealPrivateMsg(0, new[] { 0, 13, 26, 39, 51 }), localSeat: 0);
            controller.SimulateMessageForTest(new PlayAcceptedMsg(1, 1, 2, 13), localSeat: 0);
            controller.SimulateMessageForTest(new ChallengeResolvedMsg(2, 1, new[] { 12, 25 }, true, 1), localSeat: 0);
            controller.SimulateMessageForTest(new RouletteResultMsg(2, 1, false, 3, 6), localSeat: 0);
            controller.SimulateMessageForTest(new RoundResetMsg(12, 2, new byte[] { 5, 0, 5, 5 }), localSeat: 0);
            controller.SimulateMessageForTest(new MatchEndedMsg(0), localSeat: 0);

            float waitStart = Time.realtimeSinceStartup;
            while (controller.EventPlayer.IsPlaying && (Time.realtimeSinceStartup - waitStart) < 6f)
            {
                yield return null;
            }

            Assert.IsFalse(controller.EventPlayer.IsPlaying, "演出队列应在超时前全部播放结束");
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "中弹慢动作结束后 Time.timeScale 必须恢复为 1");
            Assert.IsFalse(controller.AudioDirector.IsRouletteDucked, "轮盘结束后音频压低状态必须恢复");
            Assert.Greater(peakRedFlash, 0.1f, "中弹演出必须触发红闪遮罩");
        }
    }
}
