#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Game.Art;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BluffHouse.Tools
{
    internal static class ArtPreviewSceneBuilder
    {
        internal const string ScenePath = "Assets/_Project/Scenes/ArtPreview.unity";
        private const float GroupSpacing = 1.95f;
        private const float DeckHeight = 0.16f;
        private static readonly Color Background = new Color(0.12f, 0.153f, 0.20f);

        internal static Studio BuildAndSave()
        {
            ValidateSceneSwitch();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new InvalidOperationException("找不到摄影棚使用的 URP Lit 着色器。");

            Transform studioRoot = new GameObject("Art Preview Studio").transform;
            ConfigureLighting(studioRoot);
            BuildBackdrop(studioRoot, CreateMaterial(lit, "Cyclorama Slate", Background, 0.05f, 0.36f));
            ReflectionProbe reflection = BuildProbes(studioRoot);
            BuildVolume(studioRoot);
            Camera camera = BuildCamera(studioRoot);

            Material plinth = CreateMaterial(lit, "Plinth Graphite", new Color(0.105f, 0.139f, 0.19f), 0.13f, 0.53f);
            Material rim = CreateMaterial(lit, "Plinth Rim", new Color(0.24f, 0.31f, 0.39f), 0.15f, 0.51f);
            GameObject groupPlinths = MakeChild(studioRoot, "Group Plinths");
            GameObject soloPlinth = MakeChild(studioRoot, "Solo Plinth");
            BuildPlinth(soloPlinth.transform, Vector3.zero, 2.04f, plinth, rim);

            IReadOnlyList<CharacterPreset> presets = ProceduralCharacterCatalog.Presets;
            GameObject cast = MakeChild(studioRoot, "Character Lineup");
            GameObject[] avatars = new GameObject[presets.Count];
            for (int i = 0; i < presets.Count; i++)
            {
                CharacterPreset preset = presets[i];
                BuildPlinth(groupPlinths.transform, GroupPosition(i, presets.Count), 1.76f, plinth, rim);
                GameObject avatar = MakeChild(cast.transform, preset.Id);
                avatar.transform.localPosition = GroupPosition(i, presets.Count) + Vector3.up * DeckHeight;
                avatar.AddComponent<CharacterAvatarView>().Apply(preset, preset.DefaultLoadout);
                avatars[i] = avatar;
            }

            Studio studio = new Studio(camera, reflection, groupPlinths, soloPlinth, cast, avatars);
            studio.ArrangeGroup();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("无法保存角色预览场景 " + ScenePath);
            return studio;
        }

        private static void ValidateSceneSwitch()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请先退出 Play 模式再生成角色预览。");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("当前场景有未保存编辑，请先处理后再生成角色预览。");
            }
        }

        private static void ConfigureLighting(Transform parent)
        {
            Lightmapping.lightingSettings = new LightingSettings { name = "Art Preview Lighting", realtimeGI = false, bakedGI = false };
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.49f, 0.56f);
            RenderSettings.ambientEquatorColor = new Color(0.30f, 0.33f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.18f, 0.23f);
            RenderSettings.sun = AddLight(parent, "Key", new Vector3(45f, 35f, 0f), new Color(1f, 0.96f, 0.90f), 1.4f, LightShadows.Soft);
            AddLight(parent, "Fill", new Vector3(25f, -135f, 0f), new Color(0.78f, 0.86f, 1f), 0.45f, LightShadows.None);
            AddLight(parent, "Rim", new Vector3(20f, 165f, 0f), new Color(0.90f, 0.95f, 1f), 0.65f, LightShadows.None);
        }

        private static Light AddLight(Transform parent, string name, Vector3 angles, Color color, float intensity, LightShadows shadows)
        {
            GameObject lightGo = MakeChild(parent, name);
            lightGo.transform.localRotation = Quaternion.Euler(angles);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.lightmapBakeType = LightmapBakeType.Realtime;
            light.color = color;
            light.intensity = intensity;
            light.shadows = shadows;
            return light;
        }

        private static ReflectionProbe BuildProbes(Transform parent)
        {
            LightProbeGroup group = MakeChild(parent, "Studio Light Probes").AddComponent<LightProbeGroup>();
            List<Vector3> positions = new List<Vector3>();
            foreach (float x in new[] { -5.2f, -2.6f, 0f, 2.6f, 5.2f })
            foreach (float y in new[] { 0.32f, 1.22f, 2.55f })
            foreach (float z in new[] { -1.35f, 1.35f })
                positions.Add(new Vector3(x, y, z));
            group.probePositions = positions.ToArray();

            ReflectionProbe reflection = MakeChild(parent, "Studio Reflection Probe").AddComponent<ReflectionProbe>();
            reflection.transform.localPosition = new Vector3(0, 1.55f, 0.25f);
            reflection.size = new Vector3(13f, 4.4f, 7f);
            reflection.mode = ReflectionProbeMode.Realtime;
            reflection.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            reflection.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            reflection.clearFlags = ReflectionProbeClearFlags.SolidColor;
            reflection.backgroundColor = Background;
            reflection.hdr = true;
            reflection.resolution = 128;
            reflection.farClipPlane = 24f;
            return reflection;
        }

        private static void BuildVolume(Transform parent)
        {
            Volume volume = MakeChild(parent, "Studio Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Art Preview Profile";
            volume.sharedProfile = profile;
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);

            ColorAdjustments color = profile.Add<ColorAdjustments>();
            color.postExposure.Override(0.05f);
            color.contrast.Override(8f);
            color.saturation.Override(10f);
            Bloom bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.25f);
            bloom.scatter.Override(0.60f);
            Vignette vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.45f);
            profile.Add<DepthOfField>().mode.Override(DepthOfFieldMode.Off);
        }

        private static Camera BuildCamera(Transform parent)
        {
            GameObject cameraGo = MakeChild(parent, "Studio Camera");
            cameraGo.tag = "MainCamera";
            Camera camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.allowHDR = true;
            camera.allowMSAA = false;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 60f;
            UniversalAdditionalCameraData data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.renderShadows = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.dithering = true;
            return camera;
        }

        private static void BuildBackdrop(Transform parent, Material material)
        {
            const int arcSteps = 8;
            const float radius = 4f;
            Vector3[] vertices = new Vector3[(arcSteps + 3) * 2];
            List<int> triangles = new List<int>();
            SetBackdropRow(vertices, 0, 0f, -22f);
            for (int i = 0; i <= arcSteps; i++)
            {
                float angle = i * (Mathf.PI * 0.5f) / arcSteps;
                SetBackdropRow(vertices, i + 1, radius * (1f - Mathf.Cos(angle)), 3.6f + radius * Mathf.Sin(angle));
            }

            SetBackdropRow(vertices, arcSteps + 2, 9f, 3.6f + radius);
            for (int i = 0; i < vertices.Length - 2; i += 2)
                triangles.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3 });

            Mesh surface = new Mesh { name = "Cyclorama Mesh", vertices = vertices };
            surface.SetTriangles(triangles, 0);
            surface.RecalculateNormals();
            surface.RecalculateBounds();
            GameObject backdrop = MakeChild(parent, "Cyclorama");
            backdrop.AddComponent<MeshFilter>().sharedMesh = surface;
            MeshRenderer renderer = backdrop.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void SetBackdropRow(Vector3[] vertices, int row, float y, float z)
        {
            vertices[row * 2] = new Vector3(-22f, y, z);
            vertices[row * 2 + 1] = new Vector3(22f, y, z);
        }

        private static void BuildPlinth(Transform parent, Vector3 center, float diameter, Material baseMaterial, Material rim)
        {
            AddCylinder(parent, "Plinth Base", center + Vector3.up * 0.061f, diameter, 0.122f, baseMaterial);
            AddCylinder(parent, "Plinth Rim", center + Vector3.up * 0.124f, diameter, 0.018f, rim);
            AddCylinder(parent, "Plinth Deck", center + Vector3.up * 0.145f, diameter * 0.976f, 0.030f, baseMaterial);
        }

        private static void AddCylinder(Transform parent, string name, Vector3 position, float diameter, float height, Material material)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.localPosition = position;
            cylinder.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            cylinder.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.DestroyImmediate(cylinder.GetComponent<Collider>());
        }

        private static Material CreateMaterial(Shader shader, string name, Color color, float metallic, float smoothness)
        {
            Material material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static GameObject MakeChild(Transform parent, string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child;
        }

        private static Vector3 GroupPosition(int index, int count) => new Vector3((index - (count - 1) * 0.5f) * GroupSpacing, 0f, 0f);

        internal sealed class Studio
        {
            private readonly ReflectionProbe _reflection;
            private readonly GameObject _groupPlinths;
            private readonly GameObject _soloPlinth;
            private readonly GameObject _cast;
            private readonly GameObject[] _avatars;

            internal Studio(Camera camera, ReflectionProbe reflection, GameObject groupPlinths, GameObject soloPlinth,
                GameObject cast, GameObject[] avatars)
            {
                Camera = camera;
                _reflection = reflection;
                _groupPlinths = groupPlinths;
                _soloPlinth = soloPlinth;
                _cast = cast;
                _avatars = avatars;
            }

            internal Camera Camera { get; }

            internal void SampleEnvironment()
            {
                _cast.SetActive(false);
                try { _reflection.RenderProbe(); }
                finally { _cast.SetActive(true); }
            }

            internal void ArrangeSolo(int index, float yaw)
            {
                _groupPlinths.SetActive(false);
                _soloPlinth.SetActive(true);
                for (int i = 0; i < _avatars.Length; i++) _avatars[i].SetActive(i == index);
                _avatars[index].transform.SetLocalPositionAndRotation(Vector3.up * DeckHeight, Quaternion.Euler(0f, 180f + yaw, 0f));
                Camera.orthographic = true;
                Camera.orthographicSize = 1.52f;
                Aim(new Vector3(0f, 2.66f, -7.6f), new Vector3(0, 1.29f, 0));
            }

            internal void ArrangeGroup()
            {
                _soloPlinth.SetActive(false);
                _groupPlinths.SetActive(true);
                for (int i = 0; i < _avatars.Length; i++)
                {
                    Transform avatar = _avatars[i].transform;
                    avatar.SetLocalPositionAndRotation(GroupPosition(i, _avatars.Length) + Vector3.up * DeckHeight, Quaternion.Euler(0f, 180f, 0f));
                    _avatars[i].SetActive(true);
                }

                Camera.orthographic = false;
                Camera.fieldOfView = 50f;
                Aim(new Vector3(0, 3.15f, -10.3f), new Vector3(0, 1.17f, 0));
            }

            private void Aim(Vector3 position, Vector3 target) =>
                Camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }
    }
}
