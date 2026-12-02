#nullable enable

using System;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Presentation;
using BluffHouse.Game.Table;
using BluffHouse.UI.Screens;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BluffHouse.Tools
{
    /// <summary>M4 3D 酒吧包间场景构建器：严格按规格构建 6x6x3m 封闭包间、1.2m 圆桌、4 角色、吊灯、Volume 与 Table.unity。</summary>
    public static class M4TableSceneBuilder
    {
        private const string BootScenePath = "Assets/_Project/Scenes/Boot.unity";
        private const string TableScenePath = "Assets/_Project/Scenes/Table.unity";

        /// <summary>Editor 菜单与命令行一键入口：重建 M4 全部资产、Table.unity 并刷新 Boot.unity 主题引用。</summary>
        [MenuItem("Tools/BluffHouse/Build M4 3D Table Scene")]
        public static void BuildAll()
        {
            M4BuiltAssets assets = M4AssetBuilder.BuildAllAssets();
            BuildTableScene(assets);
            UpdateBootScene(assets);
            RegisterBuildScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[M4TableSceneBuilder] Built Assets/_Project/Scenes/Table.unity & updated Boot.unity.");
        }

        private static void BuildTableScene(M4BuiltAssets assets)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.14f, 0.11f, 0.09f, 1f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.06f, 0.04f, 0.04f, 1f);
            RenderSettings.fogDensity = 0.045f;

            // 1. 封闭 6m x 6m x 3m 酒吧包间（静态合批对象）
            GameObject envRoot = new GameObject("Environment_TavernRoom");
            BuildRoomShell(envRoot.transform, assets);
            BuildRoundTableAndChairs(envRoot.transform, assets);
            BuildLightingAndProbe(envRoot.transform, assets);

            // 2. URP 后处理 Global Volume（Bloom / Vignette / ColorAdjustments）
            GameObject volGo = new GameObject("GlobalVolume");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = assets.PostProcessProfile;

            // 3. 4 个席位角色（0=本机玩家隐身占位/手牌，1=左、2=对面、3=右）
            SeatView[] seats = BuildSeats(assets);

            // 4. 第一人称坐姿相机（眼高 1.15m 朝向桌心，开启 URP 后处理）
            GameObject rigGo = new GameObject("CameraRig");
            CameraRig cameraRig = rigGo.AddComponent<CameraRig>();
            GameObject camGo = new GameObject("TableMainCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rigGo.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.04f, 0.04f, 1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 30f;
            camGo.AddComponent<AudioListener>();
            UniversalAdditionalCameraData urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            cameraRig.Configure(cam, new Vector3(0f, CameraRig.SeatedEyeHeight, -0.98f), new Vector3(0f, 0.78f, 0f));

            // 5. 3D 手牌与桌面牌堆
            GameObject handAnchor = new GameObject("HandAnchor");
            handAnchor.transform.SetParent(rigGo.transform, false);
            handAnchor.transform.localPosition = new Vector3(0f, -0.22f, 0.44f);
            handAnchor.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

            GameObject deckOrigin = new GameObject("DeckOrigin");
            deckOrigin.transform.position = new Vector3(0.24f, 0.78f, 0.08f);
            BuildDeckProp(deckOrigin.transform, assets.CardAtlasMaterial);

            GameObject pileAnchor = new GameObject("TablePileAnchor");
            pileAnchor.transform.position = new Vector3(0f, 0.77f, 0f);

            GameObject handGo = new GameObject("HandView");
            HandView handView = handGo.AddComponent<HandView>();
            handView.Configure(handAnchor.transform, deckOrigin.transform, pileAnchor.transform, assets.CardAtlasMaterial);

            // 6. 3D 左轮手枪道具
            RevolverView revolverView = BuildRevolverProp(assets.SteelMaterial, assets.WoodMaterial);

            // 7. 音频导演、演出队列与唯一场景总控 TableController
            GameObject controllerGo = new GameObject("TableController");
            AudioDirector audioDir = controllerGo.AddComponent<AudioDirector>();
            audioDir.Configure(assets.AudioBank);
            EventPlayer eventPlayer = controllerGo.AddComponent<EventPlayer>();
            TableController controller = controllerGo.AddComponent<TableController>();
            controller.Configure(assets.LocalizationCsv, cameraRig, handView, revolverView, audioDir, eventPlayer, seats);

            EditorSceneManager.SaveScene(scene, TableScenePath);
        }

        private static void BuildRoomShell(Transform parent, M4BuiltAssets assets)
        {
            // 6m x 6m x 3m 封闭房间（无窗洞）
            CreateStaticBox("Floor", parent, new Vector3(0f, -0.05f, 0f), new Vector3(6f, 0.1f, 6f), assets.WoodMaterial);
            CreateStaticBox("Ceiling", parent, new Vector3(0f, 3.05f, 0f), new Vector3(6f, 0.1f, 6f), assets.WoodMaterial);
            CreateStaticBox("Wall_North", parent, new Vector3(0f, 1.5f, 3.0f), new Vector3(6f, 3f, 0.12f), assets.WallMaterial);
            CreateStaticBox("Wall_South", parent, new Vector3(0f, 1.5f, -3.0f), new Vector3(6f, 3f, 0.12f), assets.WallMaterial);
            CreateStaticBox("Wall_East", parent, new Vector3(3.0f, 1.5f, 0f), new Vector3(0.12f, 3f, 6f), assets.WallMaterial);
            CreateStaticBox("Wall_West", parent, new Vector3(-3.0f, 1.5f, 0f), new Vector3(0.12f, 3f, 6f), assets.WallMaterial);

            // 后景吧台、酒架与霓虹牌
            CreateStaticBox("BarCounter", parent, new Vector3(0f, 0.55f, 2.35f), new Vector3(3.4f, 1.1f, 0.65f), assets.WoodMaterial);
            CreateStaticBox("BarShelf", parent, new Vector3(0f, 1.65f, 2.86f), new Vector3(2.8f, 0.08f, 0.24f), assets.WoodMaterial);
            for (int i = -4; i <= 4; i++)
            {
                CreateStaticCylinder("Bottle_" + (i + 4), parent, new Vector3(i * 0.26f, 1.82f, 2.84f), new Vector3(0.07f, 0.14f, 0.07f), i % 2 == 0 ? assets.BrassMaterial : assets.TableFeltMaterial);
            }

            CreateStaticBox("NeonSign", parent, new Vector3(0f, 2.28f, 2.90f), new Vector3(1.5f, 0.72f, 0.04f), assets.NeonMaterial);
        }

        private static void BuildRoundTableAndChairs(Transform parent, M4BuiltAssets assets)
        {
            // 直径 1.2m 圆桌（高 0.76m）
            CreateStaticCylinder("TableTop_Felt", parent, new Vector3(0f, 0.755f, 0f), new Vector3(1.16f, 0.015f, 1.16f), assets.TableFeltMaterial);
            CreateStaticCylinder("TableRim_Wood", parent, new Vector3(0f, 0.73f, 0f), new Vector3(1.24f, 0.032f, 1.24f), assets.WoodMaterial);
            CreateStaticCylinder("TablePedestal", parent, new Vector3(0f, 0.36f, 0f), new Vector3(0.22f, 0.36f, 0.22f), assets.WoodMaterial);
            CreateStaticCylinder("TableBase", parent, new Vector3(0f, 0.04f, 0f), new Vector3(0.62f, 0.04f, 0.62f), assets.WoodMaterial);

            // 4 把木椅
            Vector3[] chairDirs = { Vector3.back, Vector3.left, Vector3.forward, Vector3.right };
            for (int i = 0; i < 4; i++)
            {
                GameObject chair = new GameObject("Chair_" + i);
                chair.transform.SetParent(parent, false);
                chair.transform.position = chairDirs[i] * 0.96f;
                chair.transform.rotation = Quaternion.LookRotation(-chairDirs[i], Vector3.up);
                CreateStaticBox("Seat", chair.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.46f, 0.06f, 0.46f), assets.WoodMaterial);
                CreateStaticBox("Backrest", chair.transform, new Vector3(0f, 0.76f, -0.20f), new Vector3(0.46f, 0.56f, 0.06f), assets.WoodMaterial);
                CreateStaticBox("LegBase", chair.transform, new Vector3(0f, 0.22f, 0f), new Vector3(0.38f, 0.42f, 0.38f), assets.WoodMaterial);
            }
        }

        private static void BuildLightingAndProbe(Transform parent, M4BuiltAssets assets)
        {
            // 1 盏悬挂吊灯（主光，Spot，暖色 2700K，0 实时阴影灯）
            CreateStaticCylinder("LampCord", parent, new Vector3(0f, 2.55f, 0f), new Vector3(0.02f, 0.45f, 0.02f), assets.SteelMaterial);
            CreateStaticCylinder("LampShade", parent, new Vector3(0f, 2.10f, 0f), new Vector3(0.48f, 0.14f, 0.48f), assets.BrassMaterial);

            GameObject spotGo = new GameObject("MainHangingLamp_2700K");
            spotGo.transform.SetParent(parent, false);
            spotGo.transform.position = new Vector3(0f, 2.04f, 0f);
            spotGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Light spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1.0f, 0.78f, 0.52f);
            spot.intensity = 18f;
            spot.range = 6.5f;
            spot.spotAngle = 78f;
            spot.shadows = LightShadows.None;
            spot.lightmapBakeType = LightmapBakeType.Mixed;

            // 2 盏装饰壁灯（点光，无实时阴影）
            Vector3[] sconces = { new Vector3(-2.75f, 1.95f, 1.4f), new Vector3(2.75f, 1.95f, 1.4f) };
            for (int i = 0; i < sconces.Length; i++)
            {
                CreateStaticBox("WallSconceMesh_" + i, parent, sconces[i], new Vector3(0.14f, 0.24f, 0.14f), assets.BrassMaterial);
                GameObject ptGo = new GameObject("WallSconceLight_" + i);
                ptGo.transform.SetParent(parent, false);
                ptGo.transform.position = sconces[i] + new Vector3(i == 0 ? 0.2f : -0.2f, 0f, 0f);
                Light pt = ptGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = new Color(1.0f, 0.66f, 0.36f);
                pt.intensity = 5.5f;
                pt.range = 4.8f;
                pt.shadows = LightShadows.None;
                pt.lightmapBakeType = LightmapBakeType.Baked;
            }

            // 1 个 Reflection Probe
            GameObject probeGo = new GameObject("TavernReflectionProbe");
            probeGo.transform.SetParent(parent, false);
            probeGo.transform.position = new Vector3(0f, 1.4f, 0f);
            ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Baked;
            probe.size = new Vector3(6f, 3f, 6f);
        }

        private static SeatView[] BuildSeats(M4BuiltAssets assets)
        {
            GameObject seatsRoot = new GameObject("Seats");
            Vector3[] positions =
            {
                new Vector3(0f, 0f, -0.96f),
                new Vector3(-0.96f, 0f, 0f),
                new Vector3(0f, 0f, 0.96f),
                new Vector3(0.96f, 0f, 0f)
            };

            SeatView[] views = new SeatView[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(assets.CharacterPrefabs[i], seatsRoot.transform);
                instance.name = "Seat_" + i + "_" + assets.CharacterPrefabs[i].name;
                instance.transform.position = positions[i];
                Vector3 lookTarget = new Vector3(0f, 0f, 0f) - positions[i];
                instance.transform.rotation = Quaternion.LookRotation(lookTarget.normalized, Vector3.up);

                // 0 号位是第一人称玩家自身，隐藏头身避免穿相机
                if (i == 0)
                {
                    foreach (MeshRenderer mr in instance.GetComponentsInChildren<MeshRenderer>())
                    {
                        mr.enabled = false;
                    }
                }

                views[i] = instance.GetComponent<SeatView>();
            }

            return views;
        }

        private static void BuildDeckProp(Transform deckOrigin, Material cardMat)
        {
            GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "DeckStack";
            deck.transform.SetParent(deckOrigin, false);
            deck.transform.localScale = new Vector3(CardView.CardWidth, 0.022f, CardView.CardHeight);
            UnityEngine.Object.DestroyImmediate(deck.GetComponent<Collider>());
            MeshRenderer mr = deck.GetComponent<MeshRenderer>();
            mr.sharedMaterial = cardMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static RevolverView BuildRevolverProp(Material steelMat, Material woodMat)
        {
            GameObject root = new GameObject("RevolverProp");
            root.transform.position = new Vector3(-0.22f, 0.785f, 0.06f);
            GameObject gunPivot = new GameObject("GunPivot");
            gunPivot.transform.SetParent(root.transform, false);

            CreatePropPart(PrimitiveType.Cube, "Barrel", gunPivot.transform, new Vector3(0f, 0.025f, 0.11f), new Vector3(0.024f, 0.028f, 0.18f), steelMat);
            CreatePropPart(PrimitiveType.Cube, "Frame", gunPivot.transform, new Vector3(0f, 0.015f, -0.01f), new Vector3(0.032f, 0.045f, 0.08f), steelMat);
            CreatePropPart(PrimitiveType.Cube, "Grip", gunPivot.transform, new Vector3(0f, -0.035f, -0.06f), new Vector3(0.028f, 0.09f, 0.042f), woodMat, Quaternion.Euler(24f, 0f, 0f));

            GameObject cylPivot = new GameObject("CylinderPivot");
            cylPivot.transform.SetParent(gunPivot.transform, false);
            cylPivot.transform.localPosition = new Vector3(0f, 0.022f, 0.01f);
            CreatePropPart(PrimitiveType.Cylinder, "Cylinder", cylPivot.transform, Vector3.zero, new Vector3(0.048f, 0.028f, 0.048f), steelMat, Quaternion.Euler(90f, 0f, 0f));

            RevolverView view = root.AddComponent<RevolverView>();
            view.Configure(gunPivot.transform, cylPivot.transform);
            return view;
        }

        private static void UpdateBootScene(M4BuiltAssets assets)
        {
            Scene bootScene = EditorSceneManager.OpenScene(BootScenePath, OpenSceneMode.Single);
            foreach (GameObject rootObj in bootScene.GetRootGameObjects())
            {
                GreyboxAppRoot? appRoot = rootObj.GetComponentInChildren<GreyboxAppRoot>(true);
                if (appRoot != null)
                {
                    appRoot.ConfigureAssets(assets.LocalizationCsv, assets.RoundedUiSprite, assets.AudioBank);
                    EditorUtility.SetDirty(appRoot);
                }

                Camera? cam = rootObj.GetComponentInChildren<Camera>(true);
                if (cam != null && cam.GetComponent<UniversalAdditionalCameraData>() == null)
                {
                    cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                }
            }

            EditorSceneManager.SaveScene(bootScene, BootScenePath);
        }

        private static void RegisterBuildScenes()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootScenePath, true),
                new EditorBuildSettingsScene(TableScenePath, true)
            };
        }

        private static void CreateStaticBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
        }

        private static void CreateStaticCylinder(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
        }

        private static void CreatePropPart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
