#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BluffHouse.Tools
{
    /// <summary>为现有牌桌和场景重建器应用同一套灯光、探针、桌布与灰尘配置。</summary>
    public static class TavernLightingBuilder
    {
        private const string TableScenePath = "Assets/_Project/Scenes/Table.unity";
        private const string SettingsPath = "Assets/_Project/Settings/URP/TableLightingSettings.lighting";
        private const string EnvDir = "Assets/_Project/Art/Environment/";
        private const string KeyName = "MainHangingLamp_2700K";
        private const string SetupRootName = "ART1_TavernLighting";
        private const uint SeatRimLayer = 2u;
        private static readonly Color DarkAmbient = new Color32(0x0E, 0x0B, 0x0A, 0xFF);
        internal static readonly Color FeltColor = new Color32(0x1F, 0x4A, 0x33, 0xFF);
        internal const float FeltSmoothness = 0.12f;
        internal static readonly Vector3 B2BarProbeCenter = new Vector3(-0.28f, 1.37f, 2.11f);

        /// <summary>在现有 Table 场景应用并烘焙灯光，保留既有几何、座位和相机。</summary>
        [MenuItem("Tools/BluffHouse/ART-1/Bake Tavern Lighting")]
        public static void BakeCurrentTable()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.OpenScene(TableScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            Transform environment = roots.Single(root => root.name == "Environment_TavernRoom").transform;
            Transform seatsRoot = roots.Single(root => root.name == "Seats").transform;
            Light key = environment.GetComponentsInChildren<Light>(true).Single(light => light.name == KeyName);
            ApplyAndBake(scene, environment, key, seatsRoot.GetComponentsInChildren<SeatView>(true), B2BarProbeCenter);
        }

        internal static Light CreateKeyLight(Transform parent, Vector3 position)
        {
            Transform fixture = GetOrCreateChild(parent, KeyName);
            Light light = fixture.GetComponent<Light>() ?? fixture.gameObject.AddComponent<Light>();
            light.transform.SetPositionAndRotation(position, Quaternion.Euler(90f, 0f, 0f));
            return light;
        }

        internal static void ApplyAndBake(Scene scene, Transform environment, Light key, SeatView[] seats, Vector3 barCenter)
        {
            if (seats.Length != 4) throw new InvalidOperationException("酒馆灯光需要四个正式座位");
            // 替换本构建器拥有的灯光节点，保留场景内已有几何与非本批的装饰灯。
            Transform? previous = environment.Find(SetupRootName);
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            Transform? legacyProbe = environment.Find("TavernReflectionProbe");
            if (legacyProbe != null) UnityEngine.Object.DestroyImmediate(legacyProbe.gameObject);

            ConfigurePipeline();
            ConfigureAmbient();
            ConfigureKey(key);
            Material felt = AssetDatabase.LoadAssetAtPath<Material>(EnvDir + "Mat_TableFelt.mat");
            ConfigureFelt(felt);

            Transform setup = GetOrCreateChild(environment, SetupRootName);
            AddProbe(setup, "Probe_Table", new Vector3(0f, 1.43f, 0f), new Vector3(4f, 3f, 4f), 2);
            AddProbe(setup, "Probe_Bar", barCenter, new Vector3(3.8f, 2.7f, 1.65f), 1);
            AddLightProbeGroups(environment, setup, seats);
            AddFillAndRimLights(setup, key, seats);
            AddDust(setup);
            SaveAndBake(scene);
        }

        internal static void ConfigureFelt(Material material)
        {
            Texture2D ao = AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "TableFelt_AO.png");
            if (ao == null) throw new InvalidOperationException("缺少已有桌布 AO");
            material.SetColor("_BaseColor", FeltColor);
            Texture2D feltMap = LoadNeutralFelt();
            material.SetTexture("_BaseMap", feltMap);
            material.SetTexture("_MainTex", feltMap);
            material.SetFloat("_Smoothness", FeltSmoothness);
            material.SetTexture("_OcclusionMap", ao);
            material.SetFloat("_OcclusionStrength", .55f);
            material.EnableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(material);
        }

        private static Texture2D LoadNeutralFelt()
        {
            string path = EnvDir + "TableFelt_Neutral.png";
            Texture2D map = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (map != null) return map;

            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!source.LoadImage(File.ReadAllBytes(EnvDir + "TableFelt.png")))
                    throw new InvalidOperationException("无法读取现有桌布底图");
                Color32[] pixels = source.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    // 保留原织纹的明暗起伏，色相完全交给材质底色。
                    byte value = (byte)Mathf.Clamp(108 + (pixels[i].g - 44), 82, 139);
                    pixels[i] = new Color32(value, value, value, 255);
                }

                source.SetPixels32(pixels);
                source.Apply(false);
                File.WriteAllBytes(path, source.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void ConfigurePipeline()
        {
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset
                ?? throw new InvalidOperationException("酒馆需要活动的 URP 资产");
            if ((RenderingLayerMask.GetDefinedRenderingLayersCombinedMaskValue() & SeatRimLayer) == 0)
                throw new InvalidOperationException("缺少座位轮廓光渲染层");
            var settings = new SerializedObject(pipeline);
            settings.FindProperty("m_ReflectionProbeBoxProjection").boolValue = true;
            settings.FindProperty("m_SupportsLightLayers").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureAmbient()
        {
            // 上半球稍亮，地面方向仍保留暖暗部，以原场景后处理输出为准。
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.27f, .24f, .23f);
            RenderSettings.ambientEquatorColor = new Color(.205f, .178f, .165f);
            RenderSettings.ambientGroundColor = DarkAmbient;
            RenderSettings.ambientIntensity = 1f;
            Lightmapping.lightingSettings = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
        }

        private static void ConfigureKey(Light key)
        {
            key.type = LightType.Spot;
            key.color = new Color(1f, .82f, .62f);
            key.intensity = 5.2f;
            key.range = 8f;
            key.spotAngle = 72f;
            key.innerSpotAngle = 43f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = .68f;
            key.shadowBias = .02f;
            key.shadowNormalBias = .25f;
            key.lightmapBakeType = LightmapBakeType.Mixed;
            key.bounceIntensity = 2f;
        }

        private static void AddProbe(Transform parent, string name, Vector3 center, Vector3 size, int importance)
        {
            Transform point = GetOrCreateChild(parent, name);
            point.position = center;
            ReflectionProbe probe = point.gameObject.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Baked;
            probe.resolution = 256;
            probe.boxProjection = true;
            probe.size = size;
            probe.importance = importance;
            probe.nearClipPlane = .06f;
            probe.farClipPlane = 12f;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = DarkAmbient;
        }

        private static void AddLightProbeGroups(Transform environment, Transform setup, SeatView[] seats)
        {
            Transform grid = GetOrCreateChild(environment, "TableLightProbeGroup");
            if (!grid.TryGetComponent(out LightProbeGroup baseGroup))
            {
                baseGroup = grid.gameObject.AddComponent<LightProbeGroup>();
                var lattice = new List<Vector3>(36);
                foreach (float x in new[] { -1.95f, -.50f, 1.10f, 3.20f })
                foreach (float y in new[] { .50f, 1.25f, 2.15f })
                foreach (float z in new[] { -1.10f, .65f, 2.35f })
                    lattice.Add(new Vector3(x, y, z));
                baseGroup.probePositions = lattice.ToArray();
            }

            foreach (SeatView seat in seats)
            {
                Transform cluster = GetOrCreateChild(setup, "LightProbes_Seat_" + seat.SeatIndex);
                cluster.position = HeadCenter(seat);
                var points = new List<Vector3>(8);
                foreach (float x in new[] { -.18f, .18f })
                foreach (float y in new[] { -.18f, .18f })
                foreach (float z in new[] { -.18f, .18f })
                    points.Add(new Vector3(x, y, z));
                cluster.gameObject.AddComponent<LightProbeGroup>().probePositions = points.ToArray();
            }
        }

        private static void AddFillAndRimLights(Transform setup, Light key, SeatView[] seats)
        {
            Light fill = AddLight(setup, "ART1_CoolFill_6800K", new Vector3(2.62f, 2.02f, 2.41f),
                4.1f, key.intensity * .15f, 6800f, new Color(.76f, .88f, 1f));
            fill.type = LightType.Point;
            fill.lightmapBakeType = LightmapBakeType.Mixed;
            fill.bounceIntensity = 1f;

            foreach (SeatView seat in seats)
            {
                Vector3 head = HeadCenter(seat);
                Vector3 outward = new Vector3(head.x, 0f, head.z).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                Vector3 position = head + outward * .32f + side * .38f + Vector3.up * .48f;
                Light rim = AddLight(setup, $"ART1_SeatRim_{seat.SeatIndex}_3200K", position,
                    1.35f, key.intensity * .39f, 3200f, new Color(1f, .74f, .45f));
                rim.type = LightType.Spot;
                rim.transform.rotation = Quaternion.LookRotation(head - Vector3.up * .15f - position);
                rim.spotAngle = 66f;
                rim.innerSpotAngle = 40f;
                rim.GetUniversalAdditionalLightData().renderingLayers = SeatRimLayer;
                foreach (Renderer renderer in seat.GetComponentsInChildren<Renderer>(true))
                {
                    uint mask = renderer.renderingLayerMask | SeatRimLayer;
                    if (renderer.renderingLayerMask == mask) continue;
                    renderer.renderingLayerMask = mask;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }
        }

        private static Light AddLight(Transform parent, string name, Vector3 position,
            float range, float intensity, float kelvin, Color fallbackColor)
        {
            Transform fixture = GetOrCreateChild(parent, name);
            fixture.position = position;
            Light light = fixture.gameObject.AddComponent<Light>();
            light.lightmapBakeType = LightmapBakeType.Realtime;
            light.shadows = LightShadows.None;
            light.range = range;
            light.intensity = intensity;
            light.colorTemperature = kelvin;
            light.useColorTemperature = true;
            // 项目使用现有的 Gamma 灯光配置，显式保留对应色偏。
            light.color = GraphicsSettings.lightsUseLinearIntensity ? Color.white : fallbackColor;
            return light;
        }

        private static void AddDust(Transform setup)
        {
            Transform volume = GetOrCreateChild(setup, "TableDust");
            volume.position = new Vector3(0f, 1.53f, 0f);
            ParticleSystem particles = volume.gameObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.useAutoRandomSeed = false;
            particles.randomSeed = 5521;
            var main = particles.main;
            main.loop = true;
            main.duration = 8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.012f, .042f);
            main.startSize = new ParticleSystem.MinMaxCurve(.010f, .026f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.93f, .78f, .59f, .18f), new Color(1f, .89f, .75f, .40f));
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true;
            var emission = particles.emission;
            emission.rateOverTime = 9f;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.72f, .84f, 1.45f);
            var lifetime = particles.colorOverLifetime;
            lifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .3f), new GradientAlphaKey(0f, 1f) });
            lifetime.color = fade;
            var renderer = volume.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GetDustMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Material GetDustMaterial()
        {
            string path = EnvDir + "Mat_TavernDust.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? throw new InvalidOperationException("找不到 URP 粒子着色器");
            material = new Material(shader);
            var texture = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            if (texture != null) material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void SaveAndBake(Scene scene)
        {
            int shadowLights = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Light>())
                .Count(light => light.enabled && light.lightmapBakeType != LightmapBakeType.Baked && light.shadows != LightShadows.None);
            if (shadowLights > 2) throw new InvalidOperationException($"酒馆实时阴影光数量超出预算：{shadowLights}");
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, TableScenePath);
            if (!Lightmapping.Bake()) throw new InvalidOperationException("酒馆烘焙失败");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        private static Vector3 HeadCenter(SeatView seat) => new Vector3(seat.transform.position.x,
            Mathf.Max(CameraEyeHeight, seat.transform.position.y + .75f), seat.transform.position.z);

        private const float CameraEyeHeight = 1.15f;

        private static Transform GetOrCreateChild(Transform parent, string name)
        {
            Transform? existing = parent.Find(name);
            if (existing != null) return existing;
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child.transform;
        }
    }
}
