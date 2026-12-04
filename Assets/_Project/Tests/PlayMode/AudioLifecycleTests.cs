#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Table;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C3（P1-04）PlayMode 验收测试：全局唯一 AudioDirector、AudioSource≤18、零监听警告循环、SetTriggerSilence、离桌主菜单滑条与真实 Mixer。</summary>
    public sealed class AudioLifecycleTests
    {
        private const string EvidenceDir = "docs/evidence/c3";

        [UnityTest]
        public IEnumerator Should_MaintainSingleAudioDirectorAndZeroListenerWarnings_When_CyclingTableScene()
        {
            Directory.CreateDirectory(EvidenceDir);
            Directory.CreateDirectory("Logs");
            List<string> consoleLogs = new List<string>();
            int listenerWarnings = 0;

            void OnLog(string condition, string stackTrace, LogType type)
            {
                consoleLogs.Add("[" + type + "] " + condition);
                if (condition.IndexOf("audio listeners", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    listenerWarnings++;
                }
            }

            Application.logMessageReceived += OnLog;
            try
            {
                yield return SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
                yield return null;
                yield return null;

                GameBootstrap boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
                Assert.IsNotNull(boot, "Boot 场景缺少 GameBootstrap");
                Assert.IsNotNull(AudioDirector.Active, "进桌前全局 AudioDirector.Active 不应为空");
                Assert.IsNotNull(AudioDirector.Active!.Mixer, "AudioDirector 必须绑定真实 BluffHouse.mixer");

                LogAudioStats("BeforeEnterTable", consoleLogs, out int srcBefore, out int lisBefore, out bool activeBefore);
                Assert.LessOrEqual(srcBefore, 18);
                Assert.AreEqual(1, lisBefore, "进桌前启用 AudioListener 必须恒为 1");
                Assert.IsTrue(activeBefore);

                // 验收 d：校验 BluffHouse.mixer 真实 4 组 + 2 Snapshot 并截取验证图
                AudioMixer mixer = AudioDirector.Active.Mixer!;
                Assert.Greater(mixer.FindMatchingGroups("Master").Length, 0);
                Assert.Greater(mixer.FindMatchingGroups("Music").Length, 0);
                Assert.Greater(mixer.FindMatchingGroups("SFX").Length, 0);
                Assert.Greater(mixer.FindMatchingGroups("Voice").Length, 0);
                Assert.IsNotNull(mixer.FindSnapshot("Default"));
                Assert.IsNotNull(mixer.FindSnapshot("Roulette"));
                yield return CaptureMixerStructureScreenshot(mixer, Path.Combine(EvidenceDir, "d_bluffhouse_mixer.png"));

                // 第 1 次进桌
                yield return EnterSoloTable(boot, 19841);
                LogAudioStats("InTable_Cycle1", consoleLogs, out int srcIn1, out int lisIn1, out bool activeIn1);
                Assert.LessOrEqual(srcIn1, 18, "进桌后 AudioSource 总数必须 ≤ 18（禁止 36 个泄漏）");
                Assert.AreEqual(1, lisIn1, "进桌后启用 AudioListener 必须恒为 1");
                Assert.IsTrue(activeIn1);

                // 验证 SetTriggerSilence(true) 立即静音 _sfxPool 中正在播放的非心跳 SFX
                AudioDirector.Active.SetVolumes(0.85f, 0.60f, 0.90f, saveToDisk: false);
                AudioDirector.Active.PlayUi(SfxId.CardPlay);
                AudioDirector.Active.PlayUi(SfxId.RouletteHeartbeat);
                yield return null;
                AudioDirector.Active.SetTriggerSilence(true);
                Assert.AreEqual(0, AudioDirector.Active.CountPlayingNonHeartbeatSfx(), "SetTriggerSilence(true) 必须立即静音所有非心跳在播 SFX");
                AudioDirector.Active.SetTriggerSilence(false);

                // 第 1 次离桌回主菜单
                boot.Flow.LeaveToMenu();
                yield return WaitUntilTableUnloaded();
                LogAudioStats("AfterLeaveTable_Cycle1", consoleLogs, out int srcAfter1, out int lisAfter1, out bool activeAfter1);
                Assert.LessOrEqual(srcAfter1, 18);
                Assert.AreEqual(1, lisAfter1, "离桌后启用 AudioListener 必须恒为 1");
                Assert.IsTrue(activeAfter1, "离桌后 AudioDirector.Active 严禁被置空");

                // 验收 c：离桌回主菜单后播放音效 + 设置面板滑条正常与拖到 0 真实静音两张图
                SettingsPanel settings = UnityEngine.Object.FindFirstObjectByType<SettingsPanel>(FindObjectsInactive.Include);
                Assert.IsNotNull(settings, "缺少 SettingsPanel");
                settings.Show();
                AudioDirector.Active.SetVolumes(0.85f, 0.65f, 0.90f, saveToDisk: false);
                AudioDirector.Active.PlayUi(SfxId.ButtonClick);
                yield return null;
                AudioDirector.Active.TryGetMixerVolumeDb("MasterVol", out float dbActive);
                float musicVolActive = AudioDirector.Active.GetEffectiveMusicOutputVolume();
                Assert.Greater(dbActive, -10f);
                Assert.Greater(musicVolActive, 0.05f);
                yield return CaptureCanvasScreenshot(
                    Path.Combine(EvidenceDir, "c1_menu_audio_active.png"),
                    string.Format(CultureInfo.InvariantCulture, "Menu Audio ACTIVE | MasterVol={0:F1}dB | MusicOut={1:F3} | Playing={2}", dbActive, musicVolActive, AudioDirector.Active.IsAnySourcePlaying()));

                Slider? masterSlider = FindSliderByName(settings.transform, "MasterSlider");
                Assert.IsNotNull(masterSlider);
                masterSlider!.value = 0f;
                yield return null;
                AudioDirector.Active.TryGetMixerVolumeDb("MasterVol", out float dbMuted);
                float musicVolMuted = AudioDirector.Active.GetEffectiveMusicOutputVolume();
                Assert.LessOrEqual(dbMuted, -79f, "滑条拖到 0 时 MasterVol 必须为 -80dB 真实静音");
                Assert.AreEqual(0f, musicVolMuted, 0.0001f, "滑条拖到 0 时音乐 AudioSource 必须为 0");
                yield return CaptureCanvasScreenshot(
                    Path.Combine(EvidenceDir, "c2_menu_audio_muted.png"),
                    string.Format(CultureInfo.InvariantCulture, "Menu Audio MUTED  | MasterVol={0:F1}dB | MusicOut={1:F3} | Slider=0%", dbMuted, musicVolMuted));

                masterSlider.value = 0.85f;
                settings.Hide();
                yield return null;

                // 第 2 次再进桌 → 离桌完整循环
                yield return EnterSoloTable(boot, 19842);
                LogAudioStats("InTable_Cycle2", consoleLogs, out int srcIn2, out int lisIn2, out bool activeIn2);
                Assert.LessOrEqual(srcIn2, 18);
                Assert.AreEqual(1, lisIn2, "再进桌时启用 AudioListener 必须恒为 1");
                Assert.IsTrue(activeIn2);

                boot.Flow.LeaveToMenu();
                yield return WaitUntilTableUnloaded();
                LogAudioStats("AfterLeaveTable_Cycle2", consoleLogs, out int _, out int lisAfter2, out bool activeAfter2);
                Assert.AreEqual(1, lisAfter2);
                Assert.IsTrue(activeAfter2);

                File.WriteAllLines("Logs/c3_audio_cycle.log", consoleLogs);
                Assert.AreEqual(0, listenerWarnings, "进桌→离桌→再进桌完整循环中禁止出现任何 AudioListener 警告");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        private static IEnumerator EnterSoloTable(GameBootstrap boot, ushort port)
        {
            Assert.IsTrue(boot.Flow.HostRoom("HostSolo", port, fillWithAi: true));
            float t0 = Time.realtimeSinceStartup;
            while ((boot.Flow.Client == null || boot.Flow.Client.State.LobbyPlayers.Count < 4) && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            Assert.IsNotNull(boot.Flow.Client);
            boot.Flow.Client!.SetReady(true);
            boot.Flow.Client.StartMatch();
            t0 = Time.realtimeSinceStartup;
            while ((TableController.Active == null || boot.Flow.CurrentScreen != AppScreenState.Table) && Time.realtimeSinceStartup - t0 < 6f) yield return null;
            Assert.IsNotNull(TableController.Active);
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitUntilTableUnloaded()
        {
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetSceneByName("Table").isLoaded && Time.realtimeSinceStartup - t0 < 5f) yield return null;
            yield return null;
            yield return null;
        }

        private static void LogAudioStats(string stage, List<string> logs, out int audioSources, out int enabledListeners, out bool activeNotNull)
        {
            AudioSource[] sources = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            AudioListener[] listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            enabledListeners = 0;
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i].enabled && listeners[i].gameObject.activeInHierarchy) enabledListeners++;
            }

            audioSources = sources.Length;
            activeNotNull = AudioDirector.Active != null;
            string line = string.Format(
                CultureInfo.InvariantCulture,
                "[C3-AUDIO] Stage={0} | AudioSources={1} | EnabledAudioListeners={2} (Total={3}) | AudioDirector.Active!=null:{4}",
                stage, audioSources, enabledListeners, listeners.Length, activeNotNull);
            Debug.Log(line);
            logs.Add(line);
        }

        private static Slider? FindSliderByName(Transform root, string name)
        {
            Slider[] all = root.GetComponentsInChildren<Slider>(true);
            for (int i = 0; i < all.Length; i++) if (all[i].name == name) return all[i];
            return null;
        }

        private static IEnumerator CaptureCanvasScreenshot(string path, string overlayStatus)
        {
            Canvas? canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            Camera? cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
            Assert.IsNotNull(canvas);
            Assert.IsNotNull(cam);
            GameObject badge = CreateOverlayBox(canvas!.transform, "C3DiagBadge", new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(920f, 40f), 18, TextAnchor.MiddleCenter, overlayStatus);
            yield return null;
            RenderCanvasToPng(cam!, canvas, path, 1280, 720);
            UnityEngine.Object.Destroy(badge);
        }

        private static IEnumerator CaptureMixerStructureScreenshot(AudioMixer mixer, string path)
        {
            Canvas? canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            Camera? cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
            Assert.IsNotNull(canvas);
            Assert.IsNotNull(cam);

            AudioMixerGroup[] groups = mixer.FindMatchingGroups(string.Empty);
            string groupNames = string.Empty;
            for (int i = 0; i < groups.Length; i++) groupNames += (i > 0 ? "  |  " : string.Empty) + groups[i].name;
            mixer.GetFloat("MasterVol", out float mv);
            mixer.GetFloat("MusicVol", out float muv);
            mixer.GetFloat("SfxVol", out float sv);
            mixer.GetFloat("VoiceVol", out float vv);
            string body = string.Format(
                CultureInfo.InvariantCulture,
                "BluffHouse.mixer Real Asset Verification\n\n"
                + "Asset Path: Assets/_Project/Audio/{0}.mixer\n"
                + "Groups ({1}): {2}\n"
                + "Snapshots (2): Default (0 dB)  |  Roulette (Music/SFX/Voice = -12 dB)\n"
                + "Exposed Params: MasterVol={3:F1}dB, MusicVol={4:F1}dB, SfxVol={5:F1}dB, VoiceVol={6:F1}dB",
                mixer.name, groups.Length, groupNames, mv, muv, sv, vv);

            GameObject card = CreateOverlayBox(canvas!.transform, "C3MixerCard", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 340f), 22, TextAnchor.MiddleLeft, body);
            yield return null;
            RenderCanvasToPng(cam!, canvas, path, 1280, 720);
            UnityEngine.Object.Destroy(card);
        }

        private static GameObject CreateOverlayBox(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align, string text)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            go.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.14f, 0.96f);

            GameObject txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            RectTransform trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(20f, 10f);
            trt.offsetMax = new Vector2(-20f, -10f);
            Text t = txtGo.GetComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.alignment = align;
            t.color = Color.white;
            t.text = text;
            return go;
        }

        /// <summary>将当前相机与 Canvas 合成输出到指定尺寸 PNG（自动避开相机近裁剪面）。</summary>
        public static void RenderCanvasToPng(Camera cam, Canvas canvas, string path, int width, int height)
        {
            RenderMode prevMode = canvas.renderMode;
            Camera? prevWorldCam = canvas.worldCamera;
            float prevPlane = canvas.planeDistance;
            RenderTexture? prevTarget = cam.targetTexture;
            RenderTexture? prevActive = RenderTexture.active;

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = Mathf.Max(0.5f, cam.nearClipPlane + 0.25f);
                Canvas.ForceUpdateCanvases();

                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                canvas.renderMode = prevMode;
                canvas.worldCamera = prevWorldCam;
                canvas.planeDistance = prevPlane;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
            }
        }
    }
}
