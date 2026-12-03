#nullable enable

using System.Collections.Generic;
using BluffHouse.Game.Art.MeshKit;
using BluffHouse.Game.Presentation;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BluffHouse.Tools
{
    /// <summary>B2.5 酒馆几何重建入口：6.4×4.4×2.75 酒馆比例、多点暖光、陈设与背景氛围人群并重烘 GI。</summary>
    public static class B2TavernGeometryBuilder
    {
        public const float SeatAnchorY = 0.48f;
        public const float SeatRadius = 1.12f;
        public const float RoomWidth = 6.40f;
        public const float RoomDepth = 4.40f;
        public const float RoomHeight = 2.75f;
        private static readonly Vector3 RoomCenter = new Vector3(0.85f, 0f, 0.70f);
        private static readonly Vector3 BgTableCenter = new Vector3(2.35f, 0f, 1.88f);
        private const string TableScenePath = "Assets/_Project/Scenes/Table.unity";

        /// <summary>菜单入口：重建 Table.unity 全部 B2.5 几何、灯光与背景人群并重新烘焙 GI。</summary>
        [MenuItem("Tools/BluffHouse/Build B2 Tavern Geometry")]
        public static void BuildB2Tavern()
        {
            B2Materials mats = B2TavernAssetKit.BuildMaterialsAndTextures();
            GameObject[] charPrefabs = B2TavernAssetKit.RebuildSeatedCharacterPrefabs(mats.Leather);

            Scene scene = EditorSceneManager.OpenScene(TableScenePath, OpenSceneMode.Single);

            DestroyIfFound("Environment_TavernRoom");
            DestroyIfFound("Seats");
            DestroyIfFound("DeckOrigin");
            DestroyIfFound("RevolverProp");
            DestroyIfFound("TableProps");

            float westX = RoomCenter.x - RoomWidth * 0.5f;   // -2.35
            float eastX = RoomCenter.x + RoomWidth * 0.5f;   // +4.05
            float southZ = RoomCenter.z - RoomDepth * 0.5f;  // -1.50
            float northZ = RoomCenter.z + RoomDepth * 0.5f;  // +2.90
            float barFrontZ = northZ - 0.64f;                // +2.26

            GameObject envRoot = new GameObject("Environment_TavernRoom");
            BuildRoomShellAndBeams(envRoot.transform, mats, westX, eastX, southZ, northZ);
            BuildDoorAndLeftWall(envRoot.transform, mats, westX);
            BuildBarAndLiquorShelves(envRoot.transform, mats, northZ);
            B25TavernDecorAndCrowdBuilder.BuildWallDecor(envRoot.transform, mats, eastX, northZ);
            B25TavernDecorAndCrowdBuilder.BuildBarStools(envRoot.transform, mats, new[] { -0.18f, 0.38f, 0.94f }, barFrontZ - 0.24f);
            B25TavernDecorAndCrowdBuilder.BuildAmbientCrowdAndBgTable(envRoot.transform, mats, BgTableCenter, barFrontZ);
            BuildPendantLampsAndLights(envRoot.transform, mats, westX, northZ);
            B2TavernFurnitureBuilder.BuildRoundTableAndChairs(envRoot.transform, mats, SeatRadius);
            B2TavernFurnitureBuilder.BuildTableProps(envRoot.transform, mats);
            B2TavernAssetKit.CombineStaticChildrenByMaterial(envRoot);
            BuildLightProbeGroup(envRoot.transform);

            SeatView[] seatViews = BuildSeatedCharacters(charPrefabs);
            RevolverView revolverView = B2TavernFurnitureBuilder.BuildRevolverWithMeshKit(mats);
            Transform deckOrigin = B2TavernFurnitureBuilder.BuildDeckBoxAtOrigin(mats);
            RewireTableReferences(seatViews, revolverView, deckOrigin);

            ConfigureAmbientAndBakeGi();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, TableScenePath);
            Debug.Log("[B2TavernGeometryBuilder] Rebuilt Table.unity (B2.5: 6.4x4.4x2.75, decor, crowd, GI baked).");
        }

        private static void BuildRoomShellAndBeams(Transform parent, B2Materials m, float westX, float eastX, float southZ, float northZ)
        {
            // A1: 全房间唯一一套宽板木地板（0.18m 宽板，0.09m 错缝）
            Mesh floorMesh = B2TavernFurnitureBuilder.SaveBox("B25_Floor_64x44", new Vector3(RoomWidth, 0.10f, RoomDepth), 0.006f, 1.44f);
            B2TavernFurnitureBuilder.AddStatic("Floor", parent, floorMesh, m.Floor, new Vector3(RoomCenter.x, -0.05f, RoomCenter.z), Quaternion.identity, false);

            // A7: 深木色薄板吊顶（0.9m 宽条板，6mm 缝）
            Mesh ceilMesh = B2TavernFurnitureBuilder.SaveBox("B25_Ceiling_64x44", new Vector3(RoomWidth, 0.10f, RoomDepth), 0.006f, 1.80f);
            B2TavernFurnitureBuilder.AddStatic("Ceiling", parent, ceilMesh, m.Ceiling, new Vector3(RoomCenter.x, RoomHeight + 0.05f, RoomCenter.z), Quaternion.identity, false);

            // A2: 0.21m × 0.065m 砖墙（uvMeters = 0.42f）
            Mesh wallNS = B2TavernFurnitureBuilder.SaveBox("B25_Wall_NS", new Vector3(RoomWidth, RoomHeight, 0.14f), 0.006f, 0.42f);
            B2TavernFurnitureBuilder.AddStatic("Wall_North", parent, wallNS, m.Wall, new Vector3(RoomCenter.x, RoomHeight * 0.5f, northZ + 0.07f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Wall_South", parent, wallNS, m.Wall, new Vector3(RoomCenter.x, RoomHeight * 0.5f, southZ - 0.07f), Quaternion.identity, false);

            Mesh wallEW = B2TavernFurnitureBuilder.SaveBox("B25_Wall_EW", new Vector3(0.14f, RoomHeight, RoomDepth), 0.006f, 0.42f);
            B2TavernFurnitureBuilder.AddStatic("Wall_East", parent, wallEW, m.Wall, new Vector3(eastX + 0.07f, RoomHeight * 0.5f, RoomCenter.z), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Wall_West", parent, wallEW, m.Wall, new Vector3(westX - 0.07f, RoomHeight * 0.5f, RoomCenter.z), Quaternion.identity, false);

            // 3 根天花板横梁（适配 2.75m 层高）
            Mesh beamMesh = B2TavernFurnitureBuilder.SaveBox("B25_CeilingBeam", new Vector3(0.18f, 0.20f, RoomDepth), 0.008f, 1.0f);
            for (int i = -1; i <= 1; i++)
            {
                B2TavernFurnitureBuilder.AddStatic("CeilingBeam_" + (i + 1), parent, beamMesh, m.Wood,
                    new Vector3(RoomCenter.x + i * 1.60f, RoomHeight - 0.10f, RoomCenter.z), Quaternion.identity, false);
            }
        }

        private static void BuildDoorAndLeftWall(Transform parent, B2Materials m, float westX)
        {
            GameObject doorRoot = new GameObject("LeftWall_Door");
            doorRoot.transform.SetParent(parent, false);
            doorRoot.transform.localPosition = new Vector3(westX + 0.02f, 0f, 0.35f);

            Mesh jambMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorJamb", new Vector3(0.08f, 2.08f, 0.08f), 0.006f);
            Mesh headerMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorHeader", new Vector3(0.08f, 0.08f, 1.10f), 0.006f);
            Mesh panelMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorPanel", new Vector3(0.05f, 2.04f, 0.90f), 0.008f);
            Mesh knobMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_DoorKnob", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.014f, 0.00f), new Vector2(0.014f, 0.025f),
                new Vector2(0.028f, 0.045f), new Vector2(0.028f, 0.065f), new Vector2(0.00f, 0.075f)
            }, 16));

            B2TavernFurnitureBuilder.AddStatic("DoorJamb_L", doorRoot.transform, jambMesh, m.Wood, new Vector3(0f, 1.04f, -0.51f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorJamb_R", doorRoot.transform, jambMesh, m.Wood, new Vector3(0f, 1.04f, 0.51f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorHeader", doorRoot.transform, headerMesh, m.Wood, new Vector3(0f, 2.12f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorPanel", doorRoot.transform, panelMesh, m.Wood, new Vector3(0.01f, 1.02f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorKnob", doorRoot.transform, knobMesh, m.Brass, new Vector3(0.04f, 1.00f, 0.34f), Quaternion.Euler(0f, 0f, -90f), false);

            Mesh signMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorSign", new Vector3(0.03f, 0.32f, 0.50f), 0.006f);
            B2TavernFurnitureBuilder.AddStatic("DoorSideSign", parent, signMesh, m.DoorSign, new Vector3(westX + 0.03f, 1.62f, 1.28f), Quaternion.identity, false);
        }

        private static void BuildBarAndLiquorShelves(Transform parent, B2Materials m, float northZ)
        {
            const float barCenterX = -0.32f;
            const float barLen = 3.12f;
            GameObject bar = new GameObject("BackBar");
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = new Vector3(barCenterX, 0f, northZ - 0.34f);

            Mesh bodyMesh = B2TavernFurnitureBuilder.SaveBox("B25_BarBody", new Vector3(barLen - 0.04f, 1.04f, 0.56f), 0.006f);
            Mesh topMesh = B2TavernFurnitureBuilder.SaveBox("B25_BarTop", new Vector3(barLen, 0.06f, 0.62f), 0.008f);
            Mesh brassTrim = B2TavernFurnitureBuilder.SaveBox("B25_BarBrassTrim", new Vector3(barLen, 0.024f, 0.020f), 0.004f);
            Mesh slatMesh = B2TavernFurnitureBuilder.SaveBox("B2_BarSlat", new Vector3(0.055f, 1.00f, 0.030f), 0.005f);

            B2TavernFurnitureBuilder.AddStatic("BarBody", bar.transform, bodyMesh, m.Wood, new Vector3(0f, 0.52f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("BarTop", bar.transform, topMesh, m.Wood, new Vector3(0f, 1.07f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("BarBrassTrim", bar.transform, brassTrim, m.Brass, new Vector3(0f, 1.07f, -0.312f), Quaternion.identity, false);

            for (int i = 0; i < 11; i++)
            {
                float x = -1.42f + (i * 0.284f);
                B2TavernFurnitureBuilder.AddStatic("BarSlat_" + i, bar.transform, slatMesh, m.Wood, new Vector3(x, 0.52f, -0.287f), Quaternion.identity, false);
            }

            // B3: 后墙酒架两侧竖向木立柱（0.09 × 0.09）框住酒架
            Mesh pillarMesh = B2TavernFurnitureBuilder.SaveBox("B25_ShelfPillar", new Vector3(0.09f, 1.65f, 0.09f), 0.005f);
            B2TavernFurnitureBuilder.AddStatic("ShelfPillar_L", parent, pillarMesh, m.Wood, new Vector3(barCenterX - 1.42f, 1.92f, northZ - 0.14f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("ShelfPillar_R", parent, pillarMesh, m.Wood, new Vector3(barCenterX + 1.42f, 1.92f, northZ - 0.14f), Quaternion.identity, false);

            // B6: 酒架后 2.4m 暖白背光灯带实体
            Mesh stripMesh = B2TavernFurnitureBuilder.SaveBox("B25_ShelfLightStrip", new Vector3(2.40f, 0.025f, 0.020f), 0.004f);
            B2TavernFurnitureBuilder.AddStatic("ShelfBacklightStrip", parent, stripMesh, m.LightStripEmissive, new Vector3(barCenterX, 1.32f, northZ - 0.02f), Quaternion.identity, false);

            Mesh shelfMesh = B2TavernFurnitureBuilder.SaveBox("B25_LiquorShelf", new Vector3(2.78f, 0.035f, 0.26f), 0.005f);
            Mesh[] bottleMeshes = B2TavernFurnitureBuilder.BuildBottleMeshes();
            System.Random rng = new System.Random(2026);
            float[] shelfTopYs = { 1.38f, 1.78f, 2.18f };

            for (int tier = 0; tier < shelfTopYs.Length; tier++)
            {
                float topY = shelfTopYs[tier];
                B2TavernFurnitureBuilder.AddStatic("LiquorShelf_" + tier, parent, shelfMesh, m.Wood, new Vector3(barCenterX, topY - 0.0175f, northZ - 0.14f), Quaternion.identity, false);
                for (int b = 0; b < 8; b++)
                {
                    float bx = barCenterX - 1.15f + (b * 0.33f) + ((float)(rng.NextDouble() - 0.5) * 0.04f);
                    float bz = northZ - 0.14f + ((float)(rng.NextDouble() - 0.5) * 0.05f);
                    float sy = 0.85f + ((float)rng.NextDouble() * 0.28f);
                    GameObject bGo = B2TavernFurnitureBuilder.AddStatic("Bottle_T" + tier + "_" + b, parent,
                        bottleMeshes[rng.Next(bottleMeshes.Length)], m.Bottles[rng.Next(m.Bottles.Length)],
                        new Vector3(bx, topY, bz), Quaternion.identity, false);
                    bGo.transform.localScale = new Vector3(1f, sy, 1f);
                }
            }
        }

        private static void BuildPendantLampsAndLights(Transform parent, B2Materials m, float westX, float northZ)
        {
            Mesh mainShade = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_MainLampShade", new[]
            {
                new Vector2(0.24f, 0.00f), new Vector2(0.23f, 0.03f), new Vector2(0.18f, 0.11f),
                new Vector2(0.10f, 0.16f), new Vector2(0.045f, 0.18f), new Vector2(0.045f, 0.22f), new Vector2(0.00f, 0.22f)
            }, 24));
            Mesh smallShade = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_BarLampShade", new[]
            {
                new Vector2(0.12f, 0.00f), new Vector2(0.11f, 0.02f), new Vector2(0.08f, 0.09f),
                new Vector2(0.035f, 0.13f), new Vector2(0.00f, 0.13f)
            }, 20));
            Mesh bulb60mm = B2TavernFurnitureBuilder.BuildSphereMesh("B25_Bulb_60mm", 0.030f, 14);
            Mesh cordMesh = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B25_LampCord", 0.007f, 0.007f, 0.42f, 0f, 1, 8));

            // 1. 中央主吊灯 + A6 0.06m 暖白自发光球 + 主桌 SpotLight (intensity=7.0)
            B2TavernFurnitureBuilder.AddStatic("MainLampShade", parent, mainShade, m.LampShade, new Vector3(0f, 2.16f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("MainLampBulb", parent, bulb60mm, m.BulbEmissive, new Vector3(0f, 2.20f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("MainLampCord", parent, cordMesh, m.Steel, new Vector3(0f, 2.36f, 0f), Quaternion.identity, false);
            AddSpotLight("MainHangingLamp_2700K", parent, new Vector3(0f, 2.14f, 0f), 7.0f, 8.0f, 55f, 30f, new Color(1.0f, 0.82f, 0.62f), true);

            // 2. C5 背景小圆桌吊灯（主桌 40% 强度 = 2.8）+ 自发光球
            Vector3 bgShadePos = new Vector3(BgTableCenter.x, 2.22f, BgTableCenter.z);
            B2TavernFurnitureBuilder.AddStatic("BgTableLampShade", parent, smallShade, m.LampShade, bgShadePos, Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("BgTableLampBulb", parent, bulb60mm, m.BulbEmissive, bgShadePos + new Vector3(0f, 0.03f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("BgTableLampCord", parent, cordMesh, m.Steel, bgShadePos + new Vector3(0f, 0.12f, 0f), Quaternion.identity, false);
            AddSpotLight("BgTableLamp_40Pct", parent, bgShadePos + new Vector3(0f, -0.02f, 0f), 2.8f, 4.5f, 52f, 26f, new Color(1.0f, 0.80f, 0.58f), false);

            // 3. 吧台上方 2 盏小吊灯（柔和光，避免后墙火红）+ A6 0.06m 自发光球
            float[] barLampXs = { -1.18f, 0.54f };
            for (int i = 0; i < 2; i++)
            {
                Vector3 sp = new Vector3(barLampXs[i], 2.34f, northZ - 0.36f);
                B2TavernFurnitureBuilder.AddStatic("BarLampShade_" + i, parent, smallShade, m.Brass, sp, Quaternion.identity, false);
                B2TavernFurnitureBuilder.AddStatic("BarLampBulb_" + i, parent, bulb60mm, m.BulbEmissive, sp + new Vector3(0f, 0.03f, 0f), Quaternion.identity, false);
                B2TavernFurnitureBuilder.AddStatic("BarLampCord_" + i, parent, cordMesh, m.Steel, sp + new Vector3(0f, 0.10f, 0f), Quaternion.identity, false);
                AddPointLight("BarPendantLight_" + i, parent, sp + new Vector3(0f, -0.06f, -0.04f), 0.9f, 3.0f, new Color(1.0f, 0.82f, 0.62f));
            }

            // 4. B6 酒架 2.4m 暖白背光灯带光源（3000K, intensity=0.8，离墙 0.36m 避免局部热点）
            AddPointLight("ShelfBacklight_3000K", parent, new Vector3(-0.32f, 1.56f, northZ - 0.36f), 0.8f, 3.6f, new Color(1.0f, 0.87f, 0.72f), LightmapBakeType.Baked);

            // 5. A3 & B6 左墙门框上方壁灯（2200K, intensity=1.8, range=3.5）+ 实体灯泡
            Vector3 sconcePos = new Vector3(westX + 0.14f, 2.26f, 0.35f);
            B2TavernFurnitureBuilder.AddStatic("LeftWallSconceBulb", parent, bulb60mm, m.BulbEmissive, sconcePos, Quaternion.identity, false);
            AddPointLight("LeftWallSconce_2200K", parent, sconcePos + new Vector3(0.32f, -0.08f, 0f), 1.8f, 3.5f, new Color(1.0f, 0.65f, 0.34f), LightmapBakeType.Mixed);

            // 6. A3 门外走廊弱光（intensity=0.8，离西墙 0.48m 柔和补亮门与西南角）
            AddPointLight("HallwaySpillLight", parent, new Vector3(westX + 0.48f, 1.35f, -0.72f), 0.8f, 3.8f, new Color(0.95f, 0.78f, 0.56f), LightmapBakeType.Baked);

            // 7. A3 天花板 2 盏筒灯（intensity=0.6，Baked 补亮暗角）
            AddPointLight("CeilingDownlight_0", parent, new Vector3(-1.35f, RoomHeight - 0.16f, -0.65f), 0.6f, 5.5f, new Color(0.96f, 0.84f, 0.68f), LightmapBakeType.Baked);
            AddPointLight("CeilingDownlight_1", parent, new Vector3(2.85f, RoomHeight - 0.16f, -0.55f), 0.6f, 5.5f, new Color(0.96f, 0.84f, 0.68f), LightmapBakeType.Baked);
        }

        private static void AddSpotLight(string name, Transform parent, Vector3 pos, float intensity, float range, float spotAngle, float innerAngle, Color color, bool softShadow)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.intensity = intensity; l.range = range;
            l.spotAngle = spotAngle; l.innerSpotAngle = innerAngle; l.color = color;
            l.shadows = softShadow ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.68f; l.shadowBias = 0.02f; l.shadowNormalBias = 0.25f;
            l.lightmapBakeType = LightmapBakeType.Mixed; l.bounceIntensity = 2.0f;
        }

        private static void AddPointLight(string name, Transform parent, Vector3 pos, float intensity, float range, Color color, LightmapBakeType bakeType = LightmapBakeType.Mixed)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point; l.intensity = intensity; l.range = range; l.color = color;
            l.shadows = LightShadows.None; l.lightmapBakeType = bakeType; l.bounceIntensity = 1.6f;
        }

        private static SeatView[] BuildSeatedCharacters(GameObject[] prefabs)
        {
            GameObject seatsRoot = new GameObject("Seats");
            Vector3[] positions =
            {
                new Vector3(0f, SeatAnchorY, -SeatRadius),
                new Vector3(-SeatRadius, SeatAnchorY, 0f),
                new Vector3(0f, SeatAnchorY, SeatRadius),
                new Vector3(SeatRadius, SeatAnchorY, 0f)
            };

            SeatView[] views = new SeatView[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i], seatsRoot.transform);
                inst.name = "Seat_" + i + "_" + prefabs[i].name;
                inst.transform.position = positions[i];
                Vector3 lookDir = new Vector3(-positions[i].x, 0f, -positions[i].z).normalized;
                inst.transform.rotation = Quaternion.LookRotation(lookDir, Vector3.up);
                if (i == 0)
                {
                    foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>()) mr.enabled = false;
                }

                views[i] = inst.GetComponent<SeatView>();
            }

            return views;
        }

        private static void RewireTableReferences(SeatView[] seats, RevolverView revolver, Transform deckOrigin)
        {
            GameObject? rigGo = GameObject.Find("CameraRig");
            if (rigGo != null)
            {
                CameraRig rig = rigGo.GetComponent<CameraRig>();
                Camera? cam = rigGo.GetComponentInChildren<Camera>();
                if (cam != null)
                {
                    rig.Configure(cam, new Vector3(0f, CameraRig.SeatedEyeHeight, -SeatRadius), new Vector3(0f, 0.76f, 0f));
                    cam.fieldOfView = 52f;
                    cam.transform.localRotation = Quaternion.Euler(3f, 0f, 0f);
                }

                SerializedObject rso = new SerializedObject(rig);
                SerializedProperty fovProp = rso.FindProperty("_baseFov");
                if (fovProp != null) fovProp.floatValue = 52f;
                rso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rig);
            }

            VolumeProfile? profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Settings/URP/TableVolumeProfile.asset");
            if (profile != null && profile.TryGet(out DepthOfField dof))
            {
                dof.focusDistance.overrideState = true;
                dof.focusDistance.value = Vector3.Distance(new Vector3(0f, 1.15f, -SeatRadius), new Vector3(0f, 0.76f, 0f));
                EditorUtility.SetDirty(profile);
            }

            GameObject? pileGo = GameObject.Find("TablePileAnchor");
            if (pileGo != null) pileGo.transform.position = new Vector3(0f, 0.765f, 0f);
            GameObject? handGo = GameObject.Find("HandView");
            if (handGo != null)
            {
                HandView hv = handGo.GetComponent<HandView>();
                SerializedObject hso = new SerializedObject(hv);
                hso.FindProperty("_deckOrigin").objectReferenceValue = deckOrigin;
                hso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(hv);
            }

            TableController? tc = Object.FindFirstObjectByType<TableController>();
            if (tc != null)
            {
                SerializedObject tso = new SerializedObject(tc);
                tso.FindProperty("_revolverView").objectReferenceValue = revolver;
                SerializedProperty seatsProp = tso.FindProperty("_seatViews");
                seatsProp.arraySize = seats.Length;
                for (int i = 0; i < seats.Length; i++) seatsProp.GetArrayElementAtIndex(i).objectReferenceValue = seats[i];
                tso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(tc);
            }
        }

        private static void BuildLightProbeGroup(Transform parent)
        {
            GameObject lpgGo = new GameObject("TableLightProbeGroup");
            lpgGo.transform.SetParent(parent, false);
            LightProbeGroup lpg = lpgGo.AddComponent<LightProbeGroup>();
            List<Vector3> probes = new List<Vector3>(36);
            float[] xs = { -1.95f, -0.50f, 1.10f, 3.20f };
            float[] ys = { 0.50f, 1.25f, 2.15f };
            float[] zs = { -1.10f, 0.65f, 2.35f };
            foreach (float x in xs) foreach (float y in ys) foreach (float z in zs) probes.Add(new Vector3(x, y, z));
            lpg.probePositions = probes.ToArray();
        }

        private static void ConfigureAmbientAndBakeGi()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.11f, 0.10f, 0.11f);
            RenderSettings.ambientEquatorColor = new Color(0.10f, 0.085f, 0.075f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.07f, 0.06f);
            RenderSettings.ambientIntensity = 1.0f;

            LightingSettings? ls = AssetDatabase.LoadAssetAtPath<LightingSettings>("Assets/_Project/Settings/URP/TableLightingSettings.lighting");
            if (ls != null)
            {
                ls.bakedGI = true; ls.realtimeGI = false; ls.lightmapResolution = 6f; ls.lightmapMaxSize = 1024;
                ls.albedoBoost = 1.8f; ls.indirectScale = 1.5f; ls.maxBounces = 2;
                Lightmapping.lightingSettings = ls;
            }
            Lightmapping.Bake();
        }

        private static void DestroyIfFound(string name)
        {
            GameObject? go = GameObject.Find(name);
            if (go != null) Object.DestroyImmediate(go);
        }
    }
}
