#nullable enable

using System.Collections;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Net.Client;
using BluffHouse.Net.Protocol;
using BluffHouse.Net.Server;
using BluffHouse.Net.Session;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>验证服务器拒绝应答会在实际主菜单显示，并释放失败会话。</summary>
    public sealed class JoinRejectionUiTests
    {
        [UnityTest]
        public IEnumerator Should_ShowFiveLocalizedErrorsAndReleaseSession_When_ServerRejectsHandshake()
        {
            yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            yield return null;
            GameBootstrap boot = Object.FindFirstObjectByType<GameBootstrap>();
            MainMenuScreen menu = Object.FindFirstObjectByType<MainMenuScreen>(FindObjectsInactive.Include);
            Assert.IsNotNull(boot);
            Assert.IsNotNull(menu);
            boot.enabled = false;
            AppFlow flow = boot.Flow;
            var previousClientFactory = flow.ClientSessionFactory;
            var previousHostFactory = flow.HostSessionFactory;
            Localizer.SetLanguage(Localizer.LangZhHans);
            Transform status = menu.transform.Find("MainMenuBg/MenuCard/Status");
            Button reconnect = menu.transform.Find("MainMenuBg/MenuCard/ReconnectBtn").GetComponent<Button>();

            string[] reasons = { "protocol_mismatch", "match_in_progress", "invalid_token", "reconnect_token_expired", "room_not_found" };
            try
            {
                foreach (string reason in reasons)
                {
                    LoopbackHub hub = new LoopbackHub();
                    using MatchServer server = new MatchServer(new LoopbackSession(hub), seed: 202609, presentationDelayScale: 0f);
                    using MatchClient host = new MatchClient(new LoopbackSession(hub));
                    long now = 100000L;
                    Assert.IsTrue(server.Start());
                    Assert.IsTrue(host.Connect("127.0.0.1", 7777, "Host"));
                    server.Poll(now);

                    if (reason == "match_in_progress")
                    {
                        Assert.IsTrue(server.AddBotToLobby("Bot"));
                        host.StartMatch();
                        server.Poll(++now);
                        Assert.IsTrue(server.IsMatchRunning);
                    }

                    flow.ClientSessionFactory = () => new LoopbackSession(hub);
                    Assert.IsTrue(flow.JoinRoomWithSession("127.0.0.1", 7777, "Guest", usePlatformFactory: true));
                    MatchClient client = flow.Client!;
                    if (reason != "match_in_progress")
                    {
                        server.Poll(++now);
                        flow.Tick(now);
                        Assert.IsTrue(client.State.IsJoined);
                        if (reason == "protocol_mismatch")
                        {
                            client.SendRaw(new HelloMsg(BluffHouse.Net.Protocol.ProtocolVersion.Current - 1, 0, "Guest"));
                        }
                        else
                        {
                            if (reason == "reconnect_token_expired")
                            {
                                host.StartMatch();
                                server.Poll(++now);
                                flow.Tick(now);
                                Assert.AreEqual(AppScreenState.Table, flow.CurrentScreen);
                            }

                            client.Disconnect();
                            if (reason == "room_not_found") host.Disconnect();
                            if (reason == "invalid_token")
                            {
                                Assert.IsTrue(client.Reconnect("127.0.0.1", 7777, "wrong-token"));
                            }
                            else
                            {
                                Assert.IsTrue(reconnect.gameObject.activeInHierarchy, "断线后应有重连入口");
                                reconnect.onClick.Invoke();
                                Assert.IsTrue(client.IsConnected);
                            }

                            if (reason == "reconnect_token_expired") now += 61002L;
                        }
                    }

                    server.Poll(++now);
                    flow.Tick(now);
                    Assert.AreEqual(reason, client.State.LastHelloRejectionReason);
                    Assert.IsFalse(client.IsConnected);
                    Assert.IsNull(flow.Client);
                    Assert.AreEqual(AppScreenState.MainMenu, flow.CurrentScreen);
                    Assert.IsTrue(status.gameObject.activeInHierarchy);
                    Assert.IsFalse(reconnect.gameObject.activeSelf);
                    string key = "ui.error." + reason;
                    string visibleText = menu.CurrentNoticeText;
                    Assert.AreEqual(Localizer.Get(key), visibleText);
                    Assert.That(visibleText, Does.Not.Contain(reason));
                    Assert.AreNotEqual(key, visibleText);
                    Debug.Log($"[M3a] {reason} menu={visibleText}");
                }

                LoopbackHub retryHub = new LoopbackHub();
                flow.HostSessionFactory = () => new LoopbackSession(retryHub);
                flow.ClientSessionFactory = () => new LoopbackSession(retryHub);
                Assert.IsTrue(flow.StartHostedSession("127.0.0.1", "HostAgain", 7777, false, usePlatformFactory: true));
                flow.Tick(300000L);
                Assert.IsTrue(flow.Client!.State.IsJoined);
            }
            finally
            {
                flow.LeaveToMenu();
                flow.HostSessionFactory = previousHostFactory;
                flow.ClientSessionFactory = previousClientFactory;
                boot.enabled = true;
            }
        }
    }
}
