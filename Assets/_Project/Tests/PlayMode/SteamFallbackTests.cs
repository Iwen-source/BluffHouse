#nullable enable

using System;
using System.Collections;
using System.IO;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Net.Session;
using BluffHouse.Platform.Steam;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>无 Steam 环境下的优雅回落集成测试，验证不抛异常且可无缝回落直连模式。</summary>
    public sealed class SteamFallbackTests
    {
        [UnityTest]
        public IEnumerator Steam_Transport_FallsBack_WhenUnavailable()
        {
            string emptyDir = Path.Combine(Path.GetTempPath(), "BluffHouse_NoSteam_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(emptyDir);
            GameObject serviceGo = new GameObject("Test_SteamService_Fallback");

            try
            {
                SteamService service = serviceGo.AddComponent<SteamService>();
                service.SetForceUnavailableForTest(true);

                using AppFlow flow = new AppFlow();
                using SteamFlowBridge bridge = new SteamFlowBridge(flow, service);

                bool bridgeOk = false;
                Assert.DoesNotThrow(() => bridgeOk = bridge.Initialize(emptyDir));
                Assert.IsFalse(bridgeOk, "无 Steam 时桥接初始化应返回 false");
                Assert.IsFalse(service.IsAvailable, "无 Steam 时 SteamService.IsAvailable 必须为 false");
                Assert.IsFalse(flow.IsPlatformLobbyMode, "无 Steam 时 AppFlow 应处于直连回落模式");
                Assert.AreEqual("ui.mode.direct_ip", flow.PlatformModeNoticeKey);

                using (INetworkSession steamSession = SteamFlowBridge.CreateStandaloneSteamSession())
                {
                    Assert.DoesNotThrow(() =>
                    {
                        Assert.IsFalse(steamSession.StartHost(7777), "无 Steam 时 SteamTransport.StartHost 应安全返回 false");
                        Assert.IsFalse(steamSession.Connect("76561198000000001", 7777), "无 Steam 时 SteamTransport.Connect 应安全返回 false");
                        steamSession.Poll(0L);
                        steamSession.Disconnect();
                    });
                }

                // 验证回落到 M2 直连模式后仍能正常建房并完成本地 UDP 握手
                const ushort port = 17789;
                Assert.IsTrue(flow.HostRoom("FallbackHost", port, fillWithAi: false), "回落直连模式应可正常开房");
                long waitStart = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                while (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - waitStart < 4000L)
                {
                    flow.Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (flow.Client != null && flow.Client.State.IsJoined)
                    {
                        break;
                    }

                    yield return null;
                }

                Assert.IsNotNull(flow.Client);
                Assert.IsTrue(flow.Client!.State.IsJoined, "回落至直连模式后应能正常通过 127.0.0.1 握手入座");
                Assert.AreEqual(AppScreenState.Lobby, flow.CurrentScreen);
            }
            finally
            {
                UnityEngine.Object.Destroy(serviceGo);
                if (Directory.Exists(emptyDir)) Directory.Delete(emptyDir, true);
            }
        }
    }
}
