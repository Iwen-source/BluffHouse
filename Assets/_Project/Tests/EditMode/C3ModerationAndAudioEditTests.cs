#nullable enable

using System;
using System.IO;
using BluffHouse.Game.Meta;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>C3（P1-09）EditMode 单元测试：校验 Steam 持久化屏蔽、reports.jsonl 溯源与直连单局降级隔离。</summary>
    public sealed class C3ModerationAndAudioEditTests
    {
        [Test]
        public void Should_PersistSteamBlockAndWriteTraceableReport_When_SteamAndDirectReported()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BluffHouse_C3_Mod_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                ModerationService mod = new ModerationService(tempDir);
                const ulong reporterSteam = 76561198011112222UL;
                const ulong targetSteam = 76561198099998888UL;

                mod.SetSeatBlocked(targetSteam, null, AccountIdSource.Steam, true);
                Assert.IsTrue(mod.IsSeatBlocked(targetSteam, null));
                Assert.IsTrue(File.Exists(mod.ModerationFilePath), "Steam 屏蔽必须写盘持久化");

                string rptSteam = mod.SubmitSeatReport(
                    reporterSteam, targetSteam, null, "GuestBob", AccountIdSource.Steam, "verbal_abuse", 9);
                string rptDirect = mod.SubmitSeatReport(
                    0UL, 0UL, "direct-m1-n1-s1", "DirectGuest", AccountIdSource.Direct, "griefing", 10);

                string[] lines = File.ReadAllLines(mod.ReportsFilePath);
                Assert.AreEqual(2, lines.Length, "应写入两条举报记录");
                Assert.IsTrue(lines[0].Contains(rptSteam) && lines[0].Contains("\"targetNickname\":\"GuestBob\"")
                    && lines[0].Contains("\"targetMaskedId\":\"****8888\"") && lines[0].Contains("\"targetSource\":\"steam\""));
                Assert.IsTrue(lines[1].Contains(rptDirect) && lines[1].Contains("\"targetNickname\":\"DirectGuest\"")
                    && lines[1].Contains("\"targetMaskedId\":\"direct-m1-n1-s1\"") && lines[1].Contains("\"targetSource\":\"direct\""));
                Assert.IsFalse(lines[0].Contains("90000"), "严禁出现 900000+seat 伪 ID");
                Assert.IsFalse(lines[1].Contains("90000"), "严禁出现 900000+seat 伪 ID");
                Assert.AreEqual(9, UnityEngine.JsonUtility.FromJson<ModerationReportRecord>(lines[0]).MatchId);
                Assert.AreEqual(10, UnityEngine.JsonUtility.FromJson<ModerationReportRecord>(lines[1]).MatchId);
                StringAssert.DoesNotContain("matchSeed", lines[0]);
                StringAssert.DoesNotContain("matchSeed", lines[1]);

                ModerationService reloaded = new ModerationService(tempDir);
                Assert.IsTrue(reloaded.IsSeatBlocked(targetSteam, null));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void Should_KeepDirectBlockSessionOnlyAndNotLeakToNextMatch_When_DirectModeUsed()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BluffHouse_C3_Direct_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                ModerationService mod = new ModerationService(tempDir);

                // 第 1 局：直连模式屏蔽座位 1 的会话临时键
                const string match1Seat1Key = "direct-m1-n1-s1";
                mod.SetSeatBlocked(0UL, match1Seat1Key, AccountIdSource.Direct, true);

                Assert.IsTrue(mod.IsSeatBlocked(0UL, match1Seat1Key), "本局内直连屏蔽应生效");
                Assert.IsFalse(File.Exists(mod.ModerationFilePath), "直连模式屏蔽绝不可写入磁盘 moderation.json");

                // 第 2 局：开启下一局，新玩家坐到座位 1
                mod.BeginNewMatchSession();
                const string match2Seat1Key = "direct-m2-n2-s1";

                Assert.IsFalse(mod.IsSeatBlocked(0UL, match2Seat1Key), "下一局新坐座位 1 的玩家绝不可被误屏蔽");
                Assert.IsFalse(mod.IsSeatBlocked(0UL, match1Seat1Key), "上一局内存临时屏蔽记录应已清空");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
