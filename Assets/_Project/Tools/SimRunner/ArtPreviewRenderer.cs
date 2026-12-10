#nullable enable

using System;
using System.Globalization;
using System.IO;
using BluffHouse.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace BluffHouse.Tools
{
    /// <summary>生成独立角色预览场景，并输出六个角色的转面图和合影。</summary>
    public static class ArtPreviewRenderer
    {
        private const int Width = 1280;
        private const int Height = 960;
        private const int ExpectedImageCount = 19;
        private static readonly (string Name, float Yaw)[] Angles =
        {
            ("front", 0f), ("side", 90f), ("back", 180f)
        };

        /// <summary>供 Unity 命令行和编辑器菜单调用，批处理完成时以结果状态码退出。</summary>
        [MenuItem("Tools/BluffHouse/Render Art Preview")]
        public static void RenderAllFromCommandLine()
        {
            int exitCode = 0;
            try
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                    throw new InvalidOperationException("角色预览渲染需要图形设备，请使用带图形设备的 Unity 进程。");
                if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
                    throw new InvalidOperationException("角色预览需要项目当前启用的 URP 渲染管线。");

                ArtPreviewSceneBuilder.Studio studio = ArtPreviewSceneBuilder.BuildAndSave();
                string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "art-preview"));
                Directory.CreateDirectory(output);
                int count = RenderShots(studio, output);
                if (count != ExpectedImageCount)
                    throw new InvalidOperationException($"预览截图数量不符，预期 {ExpectedImageCount} 张，实际 {count} 张。");

                if (!Application.isBatchMode)
                    EditorSceneManager.OpenScene(ArtPreviewSceneBuilder.ScenePath, OpenSceneMode.Single);
                Debug.Log($"角色预览完成，共输出 {count} 张 PNG，目录 {output}");
            }
            catch (Exception exception)
            {
                exitCode = 1;
                Debug.LogException(exception);
            }

            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        }

        private static int RenderShots(ArtPreviewSceneBuilder.Studio studio, string output)
        {
            Camera camera = studio.Camera;
            RenderTexture? oldTarget = camera.targetTexture;
            RenderTexture? oldActive = RenderTexture.active;
            bool oldSrgbWrite = GL.sRGBWrite;
            RenderTexture? hdr = null;
            RenderTexture? srgb = null;
            Texture2D? readback = null;
            try
            {
                hdr = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                srgb = RenderTexture.GetTemporary(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                readback = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = hdr };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    // 命令行首次渲染可能发生在编辑器首帧之前，此时先初始化当前管线。
                    camera.targetTexture = hdr;
                    camera.Render();
                    camera.targetTexture = oldTarget;
                    if (!RenderPipeline.SupportsRenderRequest(camera, request))
                        throw new InvalidOperationException("当前 URP 渲染器不支持单相机渲染请求。");
                }

                studio.SampleEnvironment();
                int count = 0;
                for (int i = 0; i < ProceduralCharacterCatalog.Presets.Count; i++)
                {
                    string index = (i + 1).ToString("00", CultureInfo.InvariantCulture);
                    string id = ProceduralCharacterCatalog.Presets[i].Id;
                    foreach ((string name, float yaw) in Angles)
                    {
                        studio.ArrangeSolo(i, yaw);
                        SavePng(camera, request, srgb, readback, Path.Combine(output, $"char_{index}_{id}_{name}.png"));
                        count++;
                    }
                }

                studio.ArrangeGroup();
                SavePng(camera, request, srgb, readback, Path.Combine(output, "group_all.png"));
                return count + 1;
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                GL.sRGBWrite = oldSrgbWrite;
                if (hdr != null) RenderTexture.ReleaseTemporary(hdr);
                if (srgb != null) RenderTexture.ReleaseTemporary(srgb);
                if (readback != null) Object.DestroyImmediate(readback);
                studio.ArrangeGroup();
            }
        }

        private static void SavePng(Camera camera, UniversalRenderPipeline.SingleCameraRequest request,
            RenderTexture srgb, Texture2D readback, string path)
        {
            RenderPipeline.SubmitRenderRequest(camera, request);
            GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Graphics.Blit(request.destination, srgb);
            RenderTexture.active = srgb;
            readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            File.WriteAllBytes(path, readback.EncodeToPNG());
        }
    }
}
