#nullable enable

using BluffHouse.UI.Screens;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BluffHouse.Tools
{
    /// <summary>灰盒启动场景生成工具，创建包含 MainCamera 与 GreyboxAppRoot 的 Boot.unity 并写入 BuildSettings。</summary>
    public static class GreyboxSceneBuilder
    {
        private const string BootScenePath = "Assets/_Project/Scenes/Boot.unity";

        /// <summary>Editor 菜单入口：重建灰盒启动场景。</summary>
        [MenuItem("Tools/BluffHouse/Build Greybox Boot Scene")]
        public static void BuildBootScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("Main Camera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);
            camGo.tag = "MainCamera";

            GameObject rootGo = new GameObject("GreyboxAppRoot");
            rootGo.AddComponent<GreyboxAppRoot>();

            EditorSceneManager.SaveScene(scene, BootScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootScenePath, true)
            };

            AssetDatabase.SaveAssets();
            Debug.Log("OK Boot scene generated at " + BootScenePath);
        }

        /// <summary>命令行批处理入口。</summary>
        public static void BuildBootSceneBatch()
        {
            BuildBootScene();
            EditorApplication.Exit(0);
        }
    }
}
