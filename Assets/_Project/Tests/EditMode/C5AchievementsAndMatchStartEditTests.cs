#nullable enable

using System;
using System.IO;
using BluffHouse.Game.Meta;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>C5（P2-02）EditMode 单元测试：校验 FULL_HOUSE 仅 4 真人解锁与统计持久化，全部使用临时目录零污染真实存档。</summary>
    public sealed class C5AchievementsAndMatchStartEditTests
    {
        [Test]
        public void Should_UnlockFullHouseOnlyWhenFourHumans_And_NeverPolluteRealSave()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BluffHouse_C5_Ach_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string tempFile = Path.Combine(tempDir, "achievements.json");
            try
            {
                // 1 真人 + 3 AI 打完一局：绝不可解锁 FULL_HOUSE
                AchievementService svc = new AchievementService(tempFile);
                svc.BeginMatch();
                svc.RecordMatchEnded(localWon: true, humanPlayerCount: 1, aliveCountBeforeWin: 2, localFinalHandCount: 1, localNowOverride: new DateTime(2026, 12, 4, 14, 0, 0));
                Assert.IsFalse(svc.IsUnlocked(AchievementId.FullHouse), "1 真人 + 3 AI 局绝不可解锁 FULL_HOUSE");
                Assert.AreEqual(1, svc.TotalMatches);
                Assert.AreEqual(1, svc.TotalWins);

                // 真实 4 人局打完一局：必须解锁 FULL_HOUSE
                svc.BeginMatch();
                svc.RecordMatchEnded(localWon: false, humanPlayerCount: 4, aliveCountBeforeWin: 2, localFinalHandCount: 2, localNowOverride: new DateTime(2026, 12, 4, 15, 0, 0));
                Assert.IsTrue(svc.IsUnlocked(AchievementId.FullHouse), "真实 4 人类玩家局必须解锁 FULL_HOUSE");
                Assert.AreEqual(2, svc.TotalMatches);
                Assert.AreEqual(1, svc.TotalWins);

                // 重读验证统计持久化
                AchievementService reloaded = new AchievementService(tempFile);
                Assert.AreEqual(2, reloaded.TotalMatches);
                Assert.AreEqual(1, reloaded.TotalWins);
                Assert.IsTrue(reloaded.IsUnlocked(AchievementId.FullHouse));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
