#if UNITY_EDITOR || DEVELOPMENT_BUILD
#nullable enable

using System;
using System.Collections;
using System.Globalization;
using System.IO;
using BluffHouse.Core;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Meta;
using BluffHouse.Net.Client;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>Release 真机验收驱动器：仅在命令行显式传入 -c6-verify= 或 -d1-verify= 时激活，正常游玩零介入。</summary>
    public sealed partial class ReleaseVerifyRunner : MonoBehaviour
    {
        private string _outDir = string.Empty;
        private string _d1Mode = string.Empty;
        private Canvas? _overlayCanvas;
        private TextMeshProUGUI? _fpsText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void TryBootstrapVerifier()
        {
            string? d1Arg = ParseArg("-d1-verify=");
            if (!string.IsNullOrEmpty(d1Arg))
            {
                string[] parts = d1Arg!.Split('|');
                if (parts.Length >= 2)
                {
                    GameObject goD1 = new GameObject("D1PersistenceVerifyRunner");
                    DontDestroyOnLoad(goD1);
                    ReleaseVerifyRunner r = goD1.AddComponent<ReleaseVerifyRunner>();
                    r._d1Mode = parts[0].Trim();
                    r._outDir = parts[1].Trim().Trim('"');
                }

                return;
            }

            string? outDir = ParseArg("-c6-verify=");
            if (string.IsNullOrEmpty(outDir)) return;

            GameObject go = new GameObject("C6ReleaseVerifyRunner");
            DontDestroyOnLoad(go);
            ReleaseVerifyRunner runner = go.AddComponent<ReleaseVerifyRunner>();
            runner._outDir = outDir!;
        }

        private static string? ParseArg(string prefix)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i].Substring(prefix.Length).Trim('"');
                }
            }

            return null;
        }

        private void Start()
        {
            Directory.CreateDirectory(_outDir);
            if (!string.IsNullOrEmpty(_d1Mode))
            {
                StartCoroutine(CoRunD1Step(_d1Mode));
            }
            else
            {
                StartCoroutine(CoRunVerification());
            }
        }

        private IEnumerator CoRunVerification()
        {
            // 1. 等待 Boot 主菜单初始化稳定
            yield return new WaitForSecondsRealtime(1.5f);
            CreateFpsOverlay();

            // 2. 采样主菜单帧率（2.0s）并截图
            float menuFps = 0f;
            yield return MeasureFps(2.0f, fps => menuFps = fps);
            SetFpsOverlayText("MainMenu", menuFps);
            yield return CaptureFrame(Path.Combine(_outDir, "a1_menu_fps.png"));
            HideFpsOverlay();

            // 3. 干净存档首次启动验证：打开成就页，校验 0 局 0 胜、8 成就全灰、无调试行、无空洞
            AchievementsPanel? achPanel = FindComponentInOpenScenes<AchievementsPanel>();
            if (achPanel != null)
            {
                achPanel.Show();
                yield return new WaitForSecondsRealtime(0.25f);
                Transform? cardTr = achPanel.transform.Find("AchBackdrop/AchCard");
                bool hasCmdInput = cardTr != null && FindDeepChild(cardTr, "CmdInput") != null;
                bool hasRunCmdBtn = cardTr != null && FindDeepChild(cardTr, "RunCmdBtn") != null;
                float cardHeight = cardTr is RectTransform cardRt ? cardRt.rect.height : -1f;
                float gap = MeasureLastRowToCloseGap(cardTr);
                int unlockedCount = CountUnlockedAchievements();
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[C6-CLEAN] isDebugBuild={0} matches={1} wins={2} unlocked={3}/8 hasCmdInput={4} hasRunCmdBtn={5} cardHeight={6:F1} gapLastRowToClose={7:F1}",
                    Debug.isDebugBuild,
                    AchievementService.Instance.TotalMatches,
                    AchievementService.Instance.TotalWins,
                    unlockedCount,
                    hasCmdInput,
                    hasRunCmdBtn,
                    cardHeight,
                    gap));
                yield return CaptureFrame(Path.Combine(_outDir, "e_clean_achievements.png"));
                achPanel.Hide();
                yield return new WaitForSecondsRealtime(0.15f);
            }

            // 4. 启动单人练习进入牌桌
            GameBootstrap? bootstrap = FindComponentInOpenScenes<GameBootstrap>();
            if (bootstrap == null)
            {
                Debug.LogError("[C6-VERIFY] GameBootstrap not found.");
                Application.Quit(2);
                yield break;
            }

            AppFlow flow = bootstrap.Flow;
            TutorialService.Instance.Skip();
            flow.HostRoom("VerifyPlayer", 7791, fillWithAi: true);

            float waitDeadline = Time.realtimeSinceStartup + 12f;
            while (flow.CurrentScreen != AppScreenState.Lobby && Time.realtimeSinceStartup < waitDeadline)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.4f);
            flow.Client?.SetReady(true);
            yield return new WaitForSecondsRealtime(0.2f);
            flow.Client?.StartMatch(0);

            waitDeadline = Time.realtimeSinceStartup + 15f;
            while ((flow.CurrentScreen != AppScreenState.Table || !SceneManager.GetSceneByName("Table").isLoaded)
                && Time.realtimeSinceStartup < waitDeadline)
            {
                yield return null;
            }

            // 等待发牌稳定后采样牌桌帧率（2.0s）并截图
            yield return new WaitForSecondsRealtime(2.0f);
            float tableFps = 0f;
            yield return MeasureFps(2.0f, fps => tableFps = fps);
            SetFpsOverlayText("Table", tableFps);
            yield return CaptureFrame(Path.Combine(_outDir, "a2_table_fps.png"));
            HideFpsOverlay();

            // 5. 自动按正常协议打完一整局，验证统计累加（优先质疑加快触发轮盘淘汰流程）
            float matchStart = Time.realtimeSinceStartup;
            float matchDeadline = matchStart + 360f;
            float nextActionAt = 0f;
            float nextProgressLogAt = matchStart + 15f;
            while (flow.CurrentScreen != AppScreenState.Result && Time.realtimeSinceStartup < matchDeadline)
            {
                MatchClient? client = flow.Client;
                if (client != null)
                {
                    ClientStateMirror st = client.State;
                    if (Time.realtimeSinceStartup >= nextProgressLogAt)
                    {
                        int aliveCount = 0;
                        for (int s = 0; s < 4 && s < st.AliveFlags.Count; s++)
                        {
                            if (st.AliveFlags[s] != 0) aliveCount++;
                        }

                        Debug.Log(string.Format(
                            CultureInfo.InvariantCulture,
                            "[C6-PROGRESS] elapsed={0:F1}s screen={1} turnSeq={2} phase={3} active={4} mySeat={5} canChallenge={6} hand={7} alive={8}",
                            Time.realtimeSinceStartup - matchStart,
                            flow.CurrentScreen,
                            st.TurnSeq,
                            st.Phase,
                            st.ActiveSeat,
                            st.MySeat,
                            st.CanChallenge,
                            st.MyHandIds.Count,
                            aliveCount));
                        nextProgressLogAt = Time.realtimeSinceStartup + 15f;
                    }

                    if (Time.realtimeSinceStartup >= nextActionAt && st.ActiveSeat == st.MySeat && st.MySeat >= 0)
                    {
                        if (st.Phase == MatchPhase.AwaitingPlay)
                        {
                            if (st.CanChallenge)
                            {
                                client.SubmitChallenge();
                            }
                            else if (st.MyHandIds.Count > 0)
                            {
                                client.SubmitPlayCards(new[] { st.MyHandIds[0] });
                            }
                            else
                            {
                                client.SubmitPass();
                            }

                            nextActionAt = Time.realtimeSinceStartup + 0.5f;
                        }
                    }
                }

                yield return new WaitForSecondsRealtime(0.2f);
            }

            bool reachedResult = flow.CurrentScreen == AppScreenState.Result;
            int winnerSeat = flow.Client != null ? flow.Client.State.WinnerSeat : -1;
            int mySeat = flow.Client != null ? flow.Client.State.MySeat : -1;
            yield return new WaitForSecondsRealtime(0.5f);

            // 6. 返回主菜单并打开成就页，截图证明统计 1 局且胜负正确
            flow.LeaveToMenu();
            yield return new WaitForSecondsRealtime(0.8f);
            achPanel = FindComponentInOpenScenes<AchievementsPanel>();
            if (achPanel != null)
            {
                achPanel.Show();
                yield return new WaitForSecondsRealtime(0.25f);
                yield return CaptureFrame(Path.Combine(_outDir, "f_after_match_stats.png"));
                achPanel.Hide();
            }

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[C6-VERIFY] menuFps={0:F1} tableFps={1:F1} targetFrameRate={2} vSync={3} reachedResult={4} winnerSeat={5} mySeat={6} matchesAfter={7} winsAfter={8}",
                menuFps,
                tableFps,
                Application.targetFrameRate,
                QualitySettings.vSyncCount,
                reachedResult,
                winnerSeat,
                mySeat,
                AchievementService.Instance.TotalMatches,
                AchievementService.Instance.TotalWins));

            yield return new WaitForSecondsRealtime(0.2f);
            Application.Quit(0);
        }

        private IEnumerator MeasureFps(float durationSeconds, Action<float> onResult)
        {
            int frames = 0;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < durationSeconds)
            {
                frames++;
                yield return null;
            }

            float elapsed = Mathf.Max(0.001f, Time.realtimeSinceStartup - start);
            onResult(frames / elapsed);
        }

        private IEnumerator CaptureFrame(string path)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            byte[] png = tex.EncodeToPNG();
            Destroy(tex);
            File.WriteAllBytes(path, png);
        }

        private void CreateFpsOverlay()
        {
            GameObject go = new GameObject("C6FpsOverlay");
            DontDestroyOnLoad(go);
            _overlayCanvas = go.AddComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = 9999;
            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            RectTransform bg = GreyboxUiFactory.CreateCardPanel(
                go.transform,
                "FpsBadge",
                Vector2.zero,
                new Vector2(420f, 44f),
                new Color(0.05f, 0.05f, 0.05f, 0.85f));
            bg.anchorMin = new Vector2(1f, 1f);
            bg.anchorMax = new Vector2(1f, 1f);
            bg.pivot = new Vector2(1f, 1f);
            bg.anchoredPosition = new Vector2(-18f, -18f);

            _fpsText = GreyboxUiFactory.CreateLabel(bg, "FpsText", string.Empty, 20f, TextAlignmentOptions.Center, Vector2.zero, new Vector2(404f, 36f));
            _fpsText.color = new Color(0.45f, 0.96f, 0.55f, 1f);
            _overlayCanvas.gameObject.SetActive(false);
        }

        private void SetFpsOverlayText(string sceneTag, float fps)
        {
            if (_overlayCanvas == null || _fpsText == null) return;
            _fpsText.text = string.Format(
                CultureInfo.InvariantCulture,
                "{0} | {1:F1} FPS (Cap {2} / vSync {3})",
                sceneTag,
                fps,
                Application.targetFrameRate,
                QualitySettings.vSyncCount);
            _overlayCanvas.gameObject.SetActive(true);
        }

        private void HideFpsOverlay()
        {
            if (_overlayCanvas != null) _overlayCanvas.gameObject.SetActive(false);
        }

        private static int CountUnlockedAchievements()
        {
            int count = 0;
            for (int i = 0; i < AchievementId.All.Length; i++)
            {
                if (AchievementService.Instance.IsUnlocked(AchievementId.All[i])) count++;
            }

            return count;
        }

        private static float MeasureLastRowToCloseGap(Transform? cardTr)
        {
            if (cardTr == null) return -1f;
            Transform? lastRow = cardTr.Find("AchRow_7");
            Transform? closeBtn = cardTr.Find("CloseBtn");
            if (lastRow is RectTransform lastRt && closeBtn is RectTransform closeRt)
            {
                float lastBottom = lastRt.anchoredPosition.y - (lastRt.rect.height * 0.5f);
                float closeTop = closeRt.anchoredPosition.y + (closeRt.rect.height * 0.5f);
                return lastBottom - closeTop;
            }

            return -1f;
        }

        private static Transform? FindDeepChild(Transform root, string childName)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, childName, StringComparison.Ordinal)) return child;
                Transform? nested = FindDeepChild(child, childName);
                if (nested != null) return nested;
            }

            return null;
        }

        private static T? FindComponentInOpenScenes<T>() where T : Component
        {
            for (int s = 0; s < SceneManager.sceneCount; s++)
            {
                Scene scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    T? found = root.GetComponentInChildren<T>(true);
                    if (found != null) return found;
                }
            }

            // 也检查 DontDestroyOnLoad 场景（通过临时探测对象）
            GameObject probe = new GameObject("SceneProbeTemp");
            DontDestroyOnLoad(probe);
            Scene ddol = probe.scene;
            Destroy(probe);
            if (ddol.IsValid())
            {
                foreach (GameObject root in ddol.GetRootGameObjects())
                {
                    T? found = root.GetComponentInChildren<T>(true);
                    if (found != null) return found;
                }
            }

            return null;
        }
    }
}
#endif
