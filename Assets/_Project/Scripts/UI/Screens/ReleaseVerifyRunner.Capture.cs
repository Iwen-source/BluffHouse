#if UNITY_EDITOR || DEVELOPMENT_BUILD
#nullable enable

using System;
using System.Collections;
using System.Globalization;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    public sealed partial class ReleaseVerifyRunner
    {
        private Canvas? _overlayCanvas;
        private TextMeshProUGUI? _fpsText;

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
    }
}
#endif
