#nullable enable

using System;
using System.IO;
using System.Reflection;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Localization;
using BluffHouse.UI.Screens;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace BluffHouse.Tools
{
    /// <summary>生成真实 BluffHouse.mixer 资产（Master / Music / SFX / Voice 四组 + Default / Roulette 双 Snapshot + 四暴露参数）。</summary>
    public static class AudioMixerAssetBuilder
    {
        /// <summary>全局混音器资产路径。</summary>
        public const string MixerAssetPath = "Assets/_Project/Audio/BluffHouse.mixer";
        private const string TableScenePath = "Assets/_Project/Scenes/Table.unity";
        private const string BootScenePath = "Assets/_Project/Scenes/Boot.unity";

        /// <summary>CLI 一键入口：生成 BluffHouse.mixer、清理 Table.unity 冗余 AudioDirector/AudioSource、绑定 Boot.unity。</summary>
        public static void BuildMixerAndPatchScenesFromCli()
        {
            AudioMixer mixer = BuildOrRebuildMixer();

            // 1. 精准清理 Table.unity 上的 AudioDirector 与序列化子 AudioSource（完整保留 B2.5 美术场景）
            Scene tableScene = EditorSceneManager.OpenScene(TableScenePath, OpenSceneMode.Single);
            int removedDirectors = 0;
            int removedSources = 0;
            foreach (GameObject root in tableScene.GetRootGameObjects())
            {
                AudioDirector[] dirs = root.GetComponentsInChildren<AudioDirector>(true);
                for (int i = 0; i < dirs.Length; i++)
                {
                    UnityEngine.Object.DestroyImmediate(dirs[i]);
                    removedDirectors++;
                }

                AudioSource[] sources = root.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < sources.Length; i++)
                {
                    GameObject srcGo = sources[i].gameObject;
                    if (srcGo.name == "AmbientSource" || srcGo.name == "MusicSource" || srcGo.name.StartsWith("SfxVoice_", StringComparison.Ordinal))
                    {
                        UnityEngine.Object.DestroyImmediate(srcGo);
                        removedSources++;
                    }
                }
            }

            EditorSceneManager.SaveScene(tableScene, TableScenePath);

            // 2. 绑定 Boot.unity 的 GreyboxAppRoot 使用 BluffHouse.mixer
            Scene bootScene = EditorSceneManager.OpenScene(BootScenePath, OpenSceneMode.Single);
            TextAsset? zh = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Settings/Localization/Loc_zh-Hans.csv");
            Sprite? rounded = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/UI/RoundedPanel.png");
            AudioBank? bank = AssetDatabase.LoadAssetAtPath<AudioBank>("Assets/_Project/Audio/AudioBank.asset");
            StringTableSettings? tableSettings = AssetDatabase.LoadAssetAtPath<StringTableSettings>("Assets/_Project/Settings/Localization/StringTable.settings.asset");
            foreach (GameObject root in bootScene.GetRootGameObjects())
            {
                GreyboxAppRoot? appRoot = root.GetComponentInChildren<GreyboxAppRoot>(true);
                if (appRoot != null)
                {
                    appRoot.ConfigureAssets(zh, rounded, bank, tableSettings, mixer);
                    EditorUtility.SetDirty(appRoot);
                }
            }

            EditorSceneManager.SaveScene(bootScene, BootScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[C3] Built BluffHouse.mixer (4 groups, 2 snapshots, 4 exposed params); patched Table.unity (removed AudioDirector="
                + removedDirectors + ", childAudioSources=" + removedSources + "); bound Boot.unity.");
        }

        /// <summary>创建或重建真实 BluffHouse.mixer 并返回加载后的 AudioMixer 引用。</summary>
        public static AudioMixer BuildOrRebuildMixer()
        {
            EnsureAudioFolder();

            if (File.Exists(MixerAssetPath))
            {
                AssetDatabase.DeleteAsset(MixerAssetPath);
            }

            Assembly editorAsm = typeof(Editor).Assembly;
            Type? controllerType = editorAsm.GetType("UnityEditor.Audio.AudioMixerController");
            Type? groupType = editorAsm.GetType("UnityEditor.Audio.AudioMixerGroupController");
            Type? snapshotType = editorAsm.GetType("UnityEditor.Audio.AudioMixerSnapshotController");
            if (controllerType == null || groupType == null || snapshotType == null)
            {
                throw new InvalidOperationException("无法定位 UnityEditor.Audio.AudioMixerController 内部类型。");
            }

            MethodInfo? createMethod = controllerType.GetMethod(
                "CreateMixerControllerAtPath",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(string) },
                null);
            if (createMethod == null)
            {
                throw new InvalidOperationException("找不到 AudioMixerController.CreateMixerControllerAtPath。");
            }

            object controller = createMethod.Invoke(null, new object[] { MixerAssetPath })
                ?? throw new InvalidOperationException("CreateMixerControllerAtPath 返回 null。");

            PropertyInfo masterGroupProp = controllerType.GetProperty("masterGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("找不到 masterGroup 属性。");
            object masterGroup = masterGroupProp.GetValue(controller)
                ?? throw new InvalidOperationException("masterGroup 为 null。");

            object musicGroup = CreateChildGroup(controllerType, controller, masterGroup, "Music");
            object sfxGroup = CreateChildGroup(controllerType, controller, masterGroup, "SFX");
            object voiceGroup = CreateChildGroup(controllerType, controller, masterGroup, "Voice");

            // 配置 Default 与 Roulette 两个 Snapshot
            PropertyInfo startSnapshotProp = controllerType.GetProperty("startSnapshot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo snapshotsProp = controllerType.GetProperty("snapshots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            object? defaultSnap = startSnapshotProp?.GetValue(controller);
            if (defaultSnap == null && snapshotsProp != null)
            {
                Array? snaps = snapshotsProp.GetValue(controller) as Array;
                if (snaps != null && snaps.Length > 0) defaultSnap = snaps.GetValue(0);
            }

            if (defaultSnap == null)
            {
                throw new InvalidOperationException("AudioMixer 未包含默认 Snapshot。");
            }

            ((UnityEngine.Object)defaultSnap).name = "Default";
            SetGroupVolumeInSnapshot(groupType, masterGroup, controller, defaultSnap, 0f);
            SetGroupVolumeInSnapshot(groupType, musicGroup, controller, defaultSnap, 0f);
            SetGroupVolumeInSnapshot(groupType, sfxGroup, controller, defaultSnap, 0f);
            SetGroupVolumeInSnapshot(groupType, voiceGroup, controller, defaultSnap, 0f);

            object rouletteSnap = CreateSnapshot(controllerType, controller, defaultSnap, "Roulette");
            SetGroupVolumeInSnapshot(groupType, masterGroup, controller, rouletteSnap, 0f);
            SetGroupVolumeInSnapshot(groupType, musicGroup, controller, rouletteSnap, -12f);
            SetGroupVolumeInSnapshot(groupType, sfxGroup, controller, rouletteSnap, -12f);
            SetGroupVolumeInSnapshot(groupType, voiceGroup, controller, rouletteSnap, -12f);

            // 暴露 MasterVol / MusicVol / SfxVol / VoiceVol 四个音量参数
            ExposeGroupVolume(controllerType, groupType, controller, masterGroup, "MasterVol");
            ExposeGroupVolume(controllerType, groupType, controller, musicGroup, "MusicVol");
            ExposeGroupVolume(controllerType, groupType, controller, sfxGroup, "SfxVol");
            ExposeGroupVolume(controllerType, groupType, controller, voiceGroup, "VoiceVol");

            EditorUtility.SetDirty((UnityEngine.Object)controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(MixerAssetPath, ImportAssetOptions.ForceUpdate);

            AudioMixer? loaded = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            if (loaded == null)
            {
                throw new InvalidOperationException("保存后无法加载 " + MixerAssetPath);
            }

            VerifyMixerStructure(loaded);
            return loaded;
        }

        /// <summary>校验混音器是否具备 4 个组与 2 个 Snapshot。</summary>
        public static void VerifyMixerStructure(AudioMixer mixer)
        {
            string[] expectedGroups = { "Master", "Music", "SFX", "Voice" };
            for (int i = 0; i < expectedGroups.Length; i++)
            {
                AudioMixerGroup[] found = mixer.FindMatchingGroups(expectedGroups[i]);
                if (found == null || found.Length == 0)
                {
                    throw new InvalidOperationException("BluffHouse.mixer 缺少组: " + expectedGroups[i]);
                }
            }

            if (mixer.FindSnapshot("Default") == null) throw new InvalidOperationException("BluffHouse.mixer 缺少 Default Snapshot。");
            if (mixer.FindSnapshot("Roulette") == null) throw new InvalidOperationException("BluffHouse.mixer 缺少 Roulette Snapshot。");
        }

        private static object CreateChildGroup(Type controllerType, object controller, object parentGroup, string groupName)
        {
            MethodInfo? createGroup = controllerType.GetMethod(
                "CreateNewGroup",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { typeof(string), typeof(bool) },
                null);
            if (createGroup == null) throw new InvalidOperationException("找不到 CreateNewGroup。");

            object child = createGroup.Invoke(controller, new object[] { groupName, false })
                ?? throw new InvalidOperationException("CreateNewGroup 返回 null: " + groupName);

            MethodInfo? addChild = controllerType.GetMethod(
                "AddChildToParent",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (addChild == null) throw new InvalidOperationException("找不到 AddChildToParent。");
            addChild.Invoke(controller, new[] { child, parentGroup });
            return child;
        }

        private static object CreateSnapshot(Type controllerType, object controller, object baseSnapshot, string name)
        {
            PropertyInfo? targetSnapProp = controllerType.GetProperty("TargetSnapshot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            targetSnapProp?.SetValue(controller, baseSnapshot);

            PropertyInfo snapshotsProp = controllerType.GetProperty("snapshots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("找不到 AudioMixerController.snapshots 属性。");

            MethodInfo? cloneMethod = controllerType.GetMethod(
                "CloneNewSnapshotFromTarget",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (cloneMethod != null)
            {
                ParameterInfo[] ps = cloneMethod.GetParameters();
                object? ret = ps.Length == 1
                    ? cloneMethod.Invoke(controller, new object[] { false })
                    : cloneMethod.Invoke(controller, Array.Empty<object>());
                if (ret != null)
                {
                    ((UnityEngine.Object)ret).name = name;
                    return ret;
                }

                Array? snaps = snapshotsProp.GetValue(controller) as Array;
                if (snaps != null && snaps.Length > 0)
                {
                    object last = snaps.GetValue(snaps.Length - 1)!;
                    ((UnityEngine.Object)last).name = name;
                    return last;
                }
            }

            throw new InvalidOperationException("无法克隆新 Snapshot: " + name);
        }

        private static void SetGroupVolumeInSnapshot(Type groupType, object group, object controller, object snapshot, float volumeDb)
        {
            MethodInfo? setVol = groupType.GetMethod(
                "SetValueForVolume",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (setVol == null) throw new InvalidOperationException("找不到 AudioMixerGroupController.SetValueForVolume。");
            setVol.Invoke(group, new[] { controller, snapshot, (object)volumeDb });
        }

        private static void ExposeGroupVolume(Type controllerType, Type groupType, object controller, object group, string exposedName)
        {
            MethodInfo? getGuid = groupType.GetMethod(
                "GetGUIDForVolume",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (getGuid == null) throw new InvalidOperationException("找不到 GetGUIDForVolume。");
            object guid = getGuid.Invoke(group, Array.Empty<object>())
                ?? throw new InvalidOperationException("GetGUIDForVolume 返回 null。");

            Type? exposedParamType = typeof(Editor).Assembly.GetType("UnityEditor.Audio.ExposedAudioParameter");
            if (exposedParamType == null) throw new InvalidOperationException("找不到 ExposedAudioParameter 类型。");
            object param = Activator.CreateInstance(exposedParamType)!;
            exposedParamType.GetField("guid", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(param, guid);
            exposedParamType.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(param, exposedName);

            PropertyInfo? exposedProp = controllerType.GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (exposedProp == null) throw new InvalidOperationException("找不到 exposedParameters 属性。");
            Array? existing = exposedProp.GetValue(controller) as Array;
            int len = existing != null ? existing.Length : 0;
            Array next = Array.CreateInstance(exposedParamType, len + 1);
            if (existing != null && len > 0) Array.Copy(existing, next, len);
            next.SetValue(param, len);
            exposedProp.SetValue(controller, next);
        }

        private static void EnsureAudioFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project")) AssetDatabase.CreateFolder("Assets", "_Project");
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Audio")) AssetDatabase.CreateFolder("Assets/_Project", "Audio");
        }
    }
}
