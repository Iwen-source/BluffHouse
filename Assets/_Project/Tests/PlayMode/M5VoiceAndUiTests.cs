#nullable enable

using System.Collections;
using BluffHouse.Game.Meta;
using BluffHouse.Platform.Steam;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>M5 语音服务静默降级、牌桌生命周期开关与单人音量控制 PlayMode 集成测试。</summary>
    public sealed class M5VoiceAndUiTests
    {
        [UnityTest]
        public IEnumerator SteamVoice_DegradesSilently_AndOnlyEnablesAtTable()
        {
            using SteamVoiceService voice = new SteamVoiceService();
            Assert.IsFalse(voice.IsTableActive);

            voice.SetSeatVolume(1, 0.35f);
            Assert.AreEqual(0.35f, voice.GetSeatVolume(1), 0.001f);

            voice.SetTableActive(true);
            Assert.IsTrue(voice.IsTableActive);
            Assert.DoesNotThrow(() => voice.Tick());

            // 无 Steam 或空包解码时必须静默返回 false 不抛异常
            Assert.IsFalse(voice.TryDecodeRemoteVoice(1, new byte[] { 1, 2, 3 }, 3, out _, out _));

            yield return null;

            // 回主菜单自动关闭语音
            voice.SetTableActive(false);
            Assert.IsFalse(voice.IsTableActive);
            Assert.IsFalse(voice.IsLocalSpeaking);
        }
    }
}
