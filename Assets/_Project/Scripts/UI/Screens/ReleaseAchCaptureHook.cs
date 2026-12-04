#nullable enable

using System;
using System.Collections;
using System.IO;
using BluffHouse.UI.Screens;
using UnityEngine;

namespace BluffHouse.UI.Screens
{
    /// <summary>Release 构建自动化校验钩子：仅当命令行传入 -c5-verify-release-ach &lt;png&gt; 时截取成就页并断言无作弊节点。</summary>
    public sealed class ReleaseAchCaptureHook : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AttachIfRequested()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-c5-verify-release-ach", StringComparison.OrdinalIgnoreCase))
                {
                    GameObject go = new GameObject("ReleaseAchCaptureHook");
                    DontDestroyOnLoad(go);
                    ReleaseAchCaptureHook hook = go.AddComponent<ReleaseAchCaptureHook>();
                    hook.StartCoroutine(hook.CoCaptureAndQuit(args[i + 1]));
                    return;
                }
            }
        }

        private IEnumerator CoCaptureAndQuit(string outputPng)
        {
            yield return null;
            yield return null;

            AchievementsPanel? ach = FindFirstObjectByType<AchievementsPanel>(FindObjectsInactive.Include);
            Canvas? canvas = FindFirstObjectByType<Canvas>();
            Camera? cam = Camera.main ?? FindFirstObjectByType<Camera>();
            if (ach == null || canvas == null || cam == null)
            {
                Debug.LogError("[C5-RELEASE] Missing AchievementsPanel/Canvas/Camera");
                Application.Quit(2);
                yield break;
            }

            ach.Show();
            yield return null;
            yield return null;

            bool hasCmdInput = FindChildRecursive(ach.transform, "CmdInput") != null;
            bool hasRunCmdBtn = FindChildRecursive(ach.transform, "RunCmdBtn") != null;
            Debug.Log($"[C5-RELEASE] isDebugBuild={Debug.isDebugBuild} hasCmdInput={hasCmdInput} hasRunCmdBtn={hasRunCmdBtn}");

            string? dir = Path.GetDirectoryName(outputPng);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            RenderMode prevMode = canvas.renderMode;
            Camera? prevCam = canvas.worldCamera;
            float prevPlane = canvas.planeDistance;
            RenderTexture rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = Mathf.Max(0.5f, cam.nearClipPlane + 0.25f);
                Canvas.ForceUpdateCanvases();
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                Texture2D tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outputPng, tex.EncodeToPNG());
                Destroy(tex);
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = null;
                canvas.renderMode = prevMode;
                canvas.worldCamera = prevCam;
                canvas.planeDistance = prevPlane;
                rt.Release();
                Destroy(rt);
            }

            Application.Quit(hasCmdInput || hasRunCmdBtn ? 3 : 0);
        }

        private static Transform? FindChildRecursive(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform? found = FindChildRecursive(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }
    }
}
