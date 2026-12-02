#nullable enable

using System.Collections.Generic;
using System.IO;
using BluffHouse.Platform.Steam;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>Steam 大厅键名、元数据往返序列化、命令行邀请与 AppID 文件解析纯函数单元测试。</summary>
    public sealed class SteamLobbyKeyTests
    {
        [Test]
        public void Steam_LobbyKeys_AreStable()
        {
            Assert.AreEqual("mode", SteamConfig.KeyMode);
            Assert.AreEqual("ver", SteamConfig.KeyVersion);
            Assert.AreEqual("state", SteamConfig.KeyState);
            Assert.AreEqual("host", SteamConfig.KeyHost);
            Assert.AreEqual("ready", SteamConfig.MemberKeyReady);
            Assert.AreEqual("seat", SteamConfig.MemberKeySeat);
            Assert.AreEqual("liars_deck", SteamConfig.ValueModeLiarsDeck);
            Assert.AreEqual("1", SteamConfig.CurrentVersionString);
            Assert.AreEqual(4, SteamConfig.MaxLobbyMembers);

            const ulong hostId = 76561198012345678UL;
            IReadOnlyDictionary<string, string> built = SteamConfig.BuildLobbyMetadata(hostId, isPlaying: false);
            Assert.IsTrue(SteamConfig.TryParseLobbyMetadata(built, out SteamLobbyMetadata parsed));
            Assert.AreEqual(SteamConfig.ValueModeLiarsDeck, parsed.Mode);
            Assert.AreEqual(SteamConfig.CurrentVersionString, parsed.Version);
            Assert.AreEqual(SteamConfig.ValueStateLobby, parsed.State);
            Assert.AreEqual(hostId, parsed.HostSteamId);
            Assert.IsTrue(SteamConfig.IsJoinableLobby(parsed, memberCount: 3));
            Assert.IsFalse(SteamConfig.IsJoinableLobby(parsed, memberCount: 4));

            IReadOnlyDictionary<string, string> playing = SteamConfig.BuildLobbyMetadata(hostId, isPlaying: true);
            Assert.IsTrue(SteamConfig.TryParseLobbyMetadata(playing, out SteamLobbyMetadata playingMeta));
            Assert.AreEqual(SteamConfig.ValueStatePlaying, playingMeta.State);
            Assert.IsFalse(SteamConfig.IsJoinableLobby(playingMeta, memberCount: 2));

            Assert.AreEqual("1", SteamConfig.FormatReadyValue(true));
            Assert.AreEqual("0", SteamConfig.FormatReadyValue(false));
            Assert.IsTrue(SteamConfig.ParseReadyValue("1"));
            Assert.IsFalse(SteamConfig.ParseReadyValue("0"));
            Assert.IsFalse(SteamConfig.ParseReadyValue(null));

            for (int seat = 0; seat < 4; seat++)
            {
                string raw = SteamConfig.FormatSeatValue(seat);
                Assert.AreEqual(seat, SteamConfig.ParseSeatValue(raw));
            }

            Assert.AreEqual(-1, SteamConfig.ParseSeatValue("4"));
            Assert.AreEqual(-1, SteamConfig.ParseSeatValue("-1"));
            Assert.AreEqual(string.Empty, SteamConfig.FormatSeatValue(9));

            const ulong lobbyId = 109775241098765432UL;
            string connectStr = SteamConfig.BuildConnectString(lobbyId);
            Assert.IsTrue(SteamConfig.TryParseConnectString(connectStr, out ulong parsedLobby));
            Assert.AreEqual(lobbyId, parsedLobby);
            Assert.IsTrue(SteamConfig.TryParseConnectArgs(new[] { "BluffHouse.exe", "+connect_lobby", lobbyId.ToString() }, out ulong argLobby));
            Assert.AreEqual(lobbyId, argLobby);
            Assert.IsFalse(SteamConfig.TryParseConnectArgs(new[] { "BluffHouse.exe", "-batchmode" }, out _));
        }

        [Test]
        public void Should_ReadAppIdFromFile_And_RejectMissing()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BluffHouse_SteamConfigTest_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                Assert.IsFalse(SteamConfig.TryReadAppIdFromDirectory(tempDir, out uint missingId));
                Assert.AreEqual(0U, missingId);

                string filePath = Path.Combine(tempDir, SteamConfig.AppIdFileName);
                File.WriteAllText(filePath, "123456\n");
                Assert.IsTrue(SteamConfig.TryReadAppIdFromDirectory(tempDir, out uint validId));
                Assert.AreEqual(123456U, validId);

                File.WriteAllText(filePath, "not_a_number");
                Assert.IsFalse(SteamConfig.TryReadAppIdFromFile(filePath, out uint badId));
                Assert.AreEqual(0U, badId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void Should_CapturePendingLobby_When_CommandLineHasConnectArg()
        {
            const ulong expectedLobby = 109775241000112233UL;
            ulong received = 0UL;
            using SteamInviteHandler handler = new SteamInviteHandler();
            handler.OnJoinLobbyRequested += id => received = id;

            Assert.IsTrue(handler.CheckCommandLineArgs(new[] { "game.exe", "+connect_lobby", expectedLobby.ToString() }));
            Assert.AreEqual(expectedLobby, received);
            Assert.IsTrue(handler.TryConsumePendingLobby(out ulong consumed));
            Assert.AreEqual(expectedLobby, consumed);
            Assert.IsFalse(handler.TryConsumePendingLobby(out _));
        }
    }
}
