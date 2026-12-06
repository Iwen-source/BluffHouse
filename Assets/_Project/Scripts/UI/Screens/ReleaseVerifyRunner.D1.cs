#if UNITY_EDITOR || DEVELOPMENT_BUILD
#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BluffHouse.Core;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using BluffHouse.Net.Client;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>D1 跨启动持久化真机验收分步驱动（仅 -d1-verify=&lt;mode&gt;|&lt;dir&gt; 激活，零业务改动）。</summary>
    public sealed partial class ReleaseVerifyRunner
    {
        private IEnumerator CoRunD1Step(string mode)
        {
            yield return new WaitForSecondsRealtime(1.0f);

            if (string.Equals(mode, "step_a", StringComparison.OrdinalIgnoreCase))
            {
                yield return CoD1StepA();
            }
            else if (string.Equals(mode, "step_c", StringComparison.OrdinalIgnoreCase))
            {
                yield return CoD1StepC();
            }
            else if (string.Equals(mode, "step_ef_play", StringComparison.OrdinalIgnoreCase))
            {
                yield return CoD1StepEfPlay();
            }
            else if (string.Equals(mode, "step_ef_check", StringComparison.OrdinalIgnoreCase))
            {
                yield return CoD1StepEfCheck();
            }
            else if (string.Equals(mode, "step_g_first", StringComparison.OrdinalIgnoreCase))
            {
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[D1-G1] firstLaunch matches={0} wins={1} unlocked={2}",
                    AchievementService.Instance.TotalMatches,
                    AchievementService.Instance.TotalWins,
                    CountUnlockedAchievements()));
                yield return new WaitForSecondsRealtime(0.5f);
            }
            else if (string.Equals(mode, "step_g_second", StringComparison.OrdinalIgnoreCase))
            {
                ClickButtonByName(FindComponentInOpenScenes<MainMenuScreen>()?.transform, "AchBtn");
                yield return new WaitForSecondsRealtime(0.3f);
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[D1-G2] secondLaunch matches={0} wins={1} unlocked={2}",
                    AchievementService.Instance.TotalMatches,
                    AchievementService.Instance.TotalWins,
                    CountUnlockedAchievements()));
                yield return CaptureFrame(Path.Combine(_outDir, "d1_g_second_launch.png"));
            }

            yield return new WaitForSecondsRealtime(0.2f);
            Application.Quit(0);
        }

        private IEnumerator CoD1StepA()
        {
            yield return CaptureFrame(Path.Combine(_outDir, "d1_0_mainmenu_version.png"));

            MainMenuScreen? menu = FindComponentInOpenScenes<MainMenuScreen>();
            ClickButtonByName(menu?.transform, "SettingsBtn");
            yield return new WaitForSecondsRealtime(0.25f);

            SettingsPanel? panel = FindComponentInOpenScenes<SettingsPanel>();
            if (panel != null)
            {
                SetSliderAndRelease(panel.transform, "MasterSlider", 0.30f);
                SetSliderAndRelease(panel.transform, "MusicSlider", 0.40f);
                SetSliderAndRelease(panel.transform, "SfxSlider", 0.50f);
                ClickButtonByName(panel.transform, "LangEnBtn");
                ClickButtonByName(panel.transform, "Fps60Btn");
                yield return new WaitForSecondsRealtime(0.25f);

                LogSettingsUi("[D1-A]", panel.transform);
                yield return CaptureFrame(Path.Combine(_outDir, "d1_a_settings_modified.png"));
                ClickButtonByName(panel.transform, "CloseBtn");
                yield return new WaitForSecondsRealtime(0.2f);
            }
        }

        private IEnumerator CoD1StepC()
        {
            MainMenuScreen? menu = FindComponentInOpenScenes<MainMenuScreen>();
            ClickButtonByName(menu?.transform, "SettingsBtn");
            yield return new WaitForSecondsRealtime(0.25f);

            SettingsPanel? panel = FindComponentInOpenScenes<SettingsPanel>();
            if (panel != null)
            {
                LogSettingsUi("[D1-C]", panel.transform);
                yield return CaptureFrame(Path.Combine(_outDir, "d1_c_settings_reloaded.png"));
                ClickButtonByName(panel.transform, "CloseBtn");
                yield return new WaitForSecondsRealtime(0.2f);
            }
        }

        private IEnumerator CoD1StepEfPlay()
        {
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[D1-EF-BEFORE] matches={0} wins={1} unlocked={2}",
                AchievementService.Instance.TotalMatches,
                AchievementService.Instance.TotalWins,
                GetUnlockedIdsCsv()));

            GameBootstrap? bootstrap = FindComponentInOpenScenes<GameBootstrap>();
            if (bootstrap == null) yield break;

            AppFlow flow = bootstrap.Flow;
            TutorialService.Instance.Skip();
            flow.HostRoom("D1Player", 7792, fillWithAi: true);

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

            float matchDeadline = Time.realtimeSinceStartup + 360f;
            float nextActionAt = 0f;
            while (flow.CurrentScreen != AppScreenState.Result && Time.realtimeSinceStartup < matchDeadline)
            {
                MatchClient? client = flow.Client;
                if (client != null && Time.realtimeSinceStartup >= nextActionAt)
                {
                    ClientStateMirror st = client.State;
                    if (st.ActiveSeat == st.MySeat && st.MySeat >= 0 && st.Phase == MatchPhase.AwaitingPlay)
                    {
                        if (st.CanChallenge) client.SubmitChallenge();
                        else if (st.MyHandIds.Count > 0) client.SubmitPlayCards(new[] { st.MyHandIds[0] });
                        else client.SubmitPass();
                        nextActionAt = Time.realtimeSinceStartup + 0.5f;
                    }
                }

                yield return new WaitForSecondsRealtime(0.2f);
            }

            int winner = flow.Client != null ? flow.Client.State.WinnerSeat : -1;
            int mySeat = flow.Client != null ? flow.Client.State.MySeat : -1;
            yield return new WaitForSecondsRealtime(0.5f);

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[D1-EF-AFTER] reachedResult={0} winnerSeat={1} mySeat={2} matches={3} wins={4} unlocked={5}",
                flow.CurrentScreen == AppScreenState.Result,
                winner,
                mySeat,
                AchievementService.Instance.TotalMatches,
                AchievementService.Instance.TotalWins,
                GetUnlockedIdsCsv()));

            flow.LeaveToMenu();
            yield return new WaitForSecondsRealtime(0.5f);
        }

        private IEnumerator CoD1StepEfCheck()
        {
            MainMenuScreen? menu = FindComponentInOpenScenes<MainMenuScreen>();
            ClickButtonByName(menu?.transform, "AchBtn");
            yield return new WaitForSecondsRealtime(0.3f);

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[D1-EF-RELOAD] matches={0} wins={1} unlocked={2}",
                AchievementService.Instance.TotalMatches,
                AchievementService.Instance.TotalWins,
                GetUnlockedIdsCsv()));

            yield return CaptureFrame(Path.Combine(_outDir, "d1_ef_achievements_reloaded.png"));
        }

        private static void SetSliderAndRelease(Transform root, string sliderName, float value)
        {
            Transform? tr = FindDeepChild(root, sliderName);
            if (tr == null) return;
            Slider? slider = tr.GetComponent<Slider>();
            if (slider == null) return;
            slider.value = value;
            if (EventSystem.current != null)
            {
                PointerEventData ped = new PointerEventData(EventSystem.current);
                ExecuteEvents.Execute(slider.gameObject, ped, ExecuteEvents.pointerUpHandler);
            }
        }

        private static void ClickButtonByName(Transform? root, string btnName)
        {
            if (root == null) return;
            Transform? tr = FindDeepChild(root, btnName);
            Button? btn = tr != null ? tr.GetComponent<Button>() : null;
            btn?.onClick.Invoke();
        }

        private static void LogSettingsUi(string tag, Transform root)
        {
            float m = FindDeepChild(root, "MasterSlider")?.GetComponent<Slider>()?.value ?? -1f;
            float mu = FindDeepChild(root, "MusicSlider")?.GetComponent<Slider>()?.value ?? -1f;
            float s = FindDeepChild(root, "SfxSlider")?.GetComponent<Slider>()?.value ?? -1f;
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "{0} master={1:F2} music={2:F2} sfx={3:F2} lang={4} targetFrameRate={5} vSync={6}",
                tag,
                m,
                mu,
                s,
                Localizer.CurrentLanguage,
                Application.targetFrameRate,
                QualitySettings.vSyncCount));
        }

        private static string GetUnlockedIdsCsv()
        {
            List<string> ids = new List<string>();
            for (int i = 0; i < AchievementId.All.Length; i++)
            {
                if (AchievementService.Instance.IsUnlocked(AchievementId.All[i])) ids.Add(AchievementId.All[i]);
            }

            return ids.Count > 0 ? string.Join(",", ids) : "(none)";
        }
    }
}
#endif
