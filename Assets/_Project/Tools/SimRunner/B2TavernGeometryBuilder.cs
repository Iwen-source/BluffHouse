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
    /// <summary>B2 酒馆几何重建入口：拼装 L 形吧厅、门与墙饰、吧台酒架、三盏吊灯、座位锚点并重烘 GI。</summary>
    public static class B2TavernGeometryBuilder
    {
        public const float SeatAnchorY = 0.48f; // 座面 y=0.46m 上方 0.02m
        public const float SeatRadius = 1.16f;  // 适配 1.60m 圆桌 + 0.03m 皮革包边
        private const string TableScenePath = "Assets/_Project/Scenes/Table.unity";

        /// <summary>菜单入口：重建 Table.unity 全部 B2 几何并重新烘焙 GI。</summary>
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

            GameObject envRoot = new GameObject("Environment_TavernRoom");
            BuildRoomShellAndBeams(envRoot.transform, mats);
            BuildDoorAndWallDecor(envRoot.transform, mats);
            BuildBarAndLiquorShelves(envRoot.transform, mats);
            BuildPendantLampsAndLights(envRoot.transform, mats);
            B2TavernFurnitureBuilder.BuildRoundTableAndChairs(envRoot.transform, mats, SeatRadius);
            B2TavernFurnitureBuilder.BuildTableProps(envRoot.transform, mats);
            BuildLightProbeGroup(envRoot.transform);

            SeatView[] seatViews = BuildSeatedCharacters(charPrefabs);
            RevolverView revolverView = B2TavernFurnitureBuilder.BuildRevolverWithMeshKit(mats);
            Transform deckOrigin = B2TavernFurnitureBuilder.BuildDeckBoxAtOrigin(mats);
            RewireTableReferences(seatViews, revolverView, deckOrigin);

            BakeSceneGi();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, TableScenePath);
            Debug.Log("[B2TavernGeometryBuilder] Rebuilt Table.unity with MeshKit geometry and baked GI.");
        }

        private static void BuildRoomShellAndBeams(Transform parent, B2Materials m)
        {
            Mesh floorMesh = B2TavernFurnitureBuilder.SaveBox("B2_Floor_7x5", new Vector3(7.0f, 0.10f, 5.0f), 0.006f, 1.44f);
            B2TavernFurnitureBuilder.AddStatic("Floor", parent, floorMesh, m.Floor, new Vector3(0f, -0.05f, 0f), Quaternion.identity, false);

            Mesh ceilMesh = B2TavernFurnitureBuilder.SaveBox("B2_Ceiling_7x5", new Vector3(7.0f, 0.10f, 5.0f), 0.006f, 1.44f);
            B2TavernFurnitureBuilder.AddStatic("Ceiling", parent, ceilMesh, m.Wood, new Vector3(0f, 3.25f, 0f), Quaternion.identity, false);

            Mesh wallBack = B2TavernFurnitureBuilder.SaveBox("B2_Wall_7x32", new Vector3(7.0f, 3.2f, 0.14f), 0.006f, 0.45f);
            B2TavernFurnitureBuilder.AddStatic("Wall_North", parent, wallBack, m.Wall, new Vector3(0f, 1.6f, 2.57f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Wall_South", parent, wallBack, m.Wall, new Vector3(0f, 1.6f, -2.57f), Quaternion.identity, false);

            Mesh wallSide = B2TavernFurnitureBuilder.SaveBox("B2_Wall_5x32", new Vector3(0.14f, 3.2f, 5.0f), 0.006f, 0.45f);
            B2TavernFurnitureBuilder.AddStatic("Wall_East", parent, wallSide, m.Wall, new Vector3(3.57f, 1.6f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Wall_West", parent, wallSide, m.Wall, new Vector3(-3.57f, 1.6f, 0f), Quaternion.identity, false);

            Mesh alcoveWall = B2TavernFurnitureBuilder.SaveBox("B2_AlcovePillar", new Vector3(0.28f, 3.2f, 0.72f), 0.008f, 0.45f);
            B2TavernFurnitureBuilder.AddStatic("AlcoveWall_Left", parent, alcoveWall, m.Wall, new Vector3(-2.02f, 1.6f, 2.16f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("AlcoveWall_Right", parent, alcoveWall, m.Wall, new Vector3(2.02f, 1.6f, 2.16f), Quaternion.identity, false);

            Mesh beamMesh = B2TavernFurnitureBuilder.SaveBox("B2_CeilingBeam", new Vector3(0.18f, 0.22f, 5.0f), 0.008f, 1.0f);
            for (int i = -1; i <= 1; i++)
            {
                B2TavernFurnitureBuilder.AddStatic("CeilingBeam_" + (i + 1), parent, beamMesh, m.Wood, new Vector3(i * 1.6f, 3.09f, 0f), Quaternion.identity, false);
            }
        }

        private static void BuildDoorAndWallDecor(Transform parent, B2Materials m)
        {
            GameObject doorRoot = new GameObject("LeftWall_Door");
            doorRoot.transform.SetParent(parent, false);
            doorRoot.transform.localPosition = new Vector3(-3.48f, 0f, -0.40f);

            Mesh jambMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorJamb", new Vector3(0.08f, 2.10f, 0.08f), 0.006f);
            Mesh headerMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorHeader", new Vector3(0.08f, 0.08f, 1.11f), 0.006f);
            Mesh panelMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorPanel", new Vector3(0.05f, 2.06f, 0.91f), 0.008f);
            Mesh knobMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_DoorKnob", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.014f, 0.00f), new Vector2(0.014f, 0.025f),
                new Vector2(0.028f, 0.045f), new Vector2(0.028f, 0.065f), new Vector2(0.00f, 0.075f)
            }, 18));

            B2TavernFurnitureBuilder.AddStatic("DoorJamb_L", doorRoot.transform, jambMesh, m.Wood, new Vector3(0f, 1.05f, -0.515f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorJamb_R", doorRoot.transform, jambMesh, m.Wood, new Vector3(0f, 1.05f, 0.515f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorHeader", doorRoot.transform, headerMesh, m.Wood, new Vector3(0f, 2.14f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorPanel", doorRoot.transform, panelMesh, m.Wood, new Vector3(0.01f, 1.03f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("DoorKnob", doorRoot.transform, knobMesh, m.Brass, new Vector3(0.04f, 1.02f, 0.34f), Quaternion.Euler(0f, 0f, -90f), false);

            Mesh signMesh = B2TavernFurnitureBuilder.SaveBox("B2_DoorSign", new Vector3(0.03f, 0.34f, 0.52f), 0.006f);
            B2TavernFurnitureBuilder.AddStatic("DoorSideSign", parent, signMesh, m.DoorSign, new Vector3(-3.48f, 1.72f, 0.52f), Quaternion.identity, false);

            Mesh posterMesh = B2TavernFurnitureBuilder.SaveBox("B2_PosterSlab", new Vector3(0.55f, 0.78f, 0.012f), 0.002f);
            B2TavernFurnitureBuilder.AddStatic("Poster_Left", parent, posterMesh, m.PosterA, new Vector3(-2.72f, 1.78f, 2.49f), Quaternion.Euler(0f, 0f, 1.5f), false);
            B2TavernFurnitureBuilder.AddStatic("Poster_Right", parent, posterMesh, m.PosterB, new Vector3(2.72f, 1.76f, 2.49f), Quaternion.Euler(0f, 0f, -1.8f), false);
        }

        private static void BuildBarAndLiquorShelves(Transform parent, B2Materials m)
        {
            GameObject bar = new GameObject("BackBar");
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = new Vector3(0f, 0f, 2.02f);

            Mesh bodyMesh = B2TavernFurnitureBuilder.SaveBox("B2_BarBody", new Vector3(3.56f, 1.04f, 0.60f), 0.006f);
            Mesh topMesh = B2TavernFurnitureBuilder.SaveBox("B2_BarTop", new Vector3(3.60f, 0.06f, 0.65f), 0.008f);
            Mesh brassTrim = B2TavernFurnitureBuilder.SaveBox("B2_BarBrassTrim", new Vector3(3.60f, 0.024f, 0.020f), 0.004f);
            Mesh slatMesh = B2TavernFurnitureBuilder.SaveBox("B2_BarSlat", new Vector3(0.055f, 1.00f, 0.030f), 0.005f);

            B2TavernFurnitureBuilder.AddStatic("BarBody", bar.transform, bodyMesh, m.Wood, new Vector3(0f, 0.52f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("BarTop", bar.transform, topMesh, m.Wood, new Vector3(0f, 1.07f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("BarBrassTrim", bar.transform, brassTrim, m.Brass, new Vector3(0f, 1.07f, -0.328f), Quaternion.identity, false);

            for (int i = 0; i < 12; i++)
            {
                float x = -1.65f + (i * 0.30f);
                B2TavernFurnitureBuilder.AddStatic("BarSlat_" + i, bar.transform, slatMesh, m.Wood, new Vector3(x, 0.52f, -0.3075f), Quaternion.identity, false);
            }

            Mesh shelfMesh = B2TavernFurnitureBuilder.SaveBox("B2_LiquorShelf", new Vector3(3.30f, 0.035f, 0.28f), 0.005f);
            Mesh[] bottleMeshes = B2TavernFurnitureBuilder.BuildBottleMeshes();
            System.Random rng = new System.Random(2026);
            float[] shelfTopYs = { 1.38f, 1.80f, 2.22f };

            for (int tier = 0; tier < shelfTopYs.Length; tier++)
            {
                float topY = shelfTopYs[tier];
                B2TavernFurnitureBuilder.AddStatic("LiquorShelf_" + tier, parent, shelfMesh, m.Wood, new Vector3(0f, topY - 0.0175f, 2.36f), Quaternion.identity, false);
                for (int b = 0; b < 9; b++)
                {
                    float bx = -1.40f + (b * 0.35f) + ((float)(rng.NextDouble() - 0.5) * 0.05f);
                    float bz = 2.36f + ((float)(rng.NextDouble() - 0.5) * 0.06f);
                    float sy = 0.85f + ((float)rng.NextDouble() * 0.30f);
                    GameObject bGo = B2TavernFurnitureBuilder.AddStatic("Bottle_T" + tier + "_" + b, parent,
                        bottleMeshes[rng.Next(bottleMeshes.Length)], m.Bottles[rng.Next(m.Bottles.Length)],
                        new Vector3(bx, topY, bz), Quaternion.identity, false);
                    bGo.transform.localScale = new Vector3(1f, sy, 1f);
                }
            }
        }

        private static void BuildPendantLampsAndLights(Transform parent, B2Materials m)
        {
            Mesh mainShade = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_MainLampShade", new[]
            {
                new Vector2(0.24f, 0.00f), new Vector2(0.23f, 0.03f), new Vector2(0.18f, 0.11f),
                new Vector2(0.10f, 0.16f), new Vector2(0.045f, 0.18f), new Vector2(0.045f, 0.22f), new Vector2(0.00f, 0.22f)
            }, 28));
            Mesh smallShade = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_BarLampShade", new[]
            {
                new Vector2(0.12f, 0.00f), new Vector2(0.11f, 0.02f), new Vector2(0.08f, 0.09f),
                new Vector2(0.035f, 0.13f), new Vector2(0.00f, 0.13f)
            }, 24));
            Mesh mainCord = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B2_MainCord", 0.008f, 0.008f, 0.62f, 0f, 1, 10));
            Mesh barCord = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B2_BarCord", 0.006f, 0.006f, 0.12f, 0f, 1, 10));

            B2TavernFurnitureBuilder.AddStatic("MainLampShade", parent, mainShade, m.LampShade, new Vector3(0f, 2.36f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("MainLampCord", parent, mainCord, m.Steel, new Vector3(0f, 2.58f, 0f), Quaternion.identity, false);

            GameObject spotGo = new GameObject("MainHangingLamp_2700K");
            spotGo.transform.SetParent(parent, false);
            spotGo.transform.position = new Vector3(0f, 2.34f, 0f);
            spotGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Light spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.intensity = 7f;
            spot.range = 8f;
            spot.spotAngle = 55f;
            spot.innerSpotAngle = 30f;
            spot.color = new Color(1.0f, 0.82f, 0.62f);
            spot.shadows = LightShadows.Soft;
            spot.shadowStrength = 0.72f;
            spot.shadowBias = 0.02f;
            spot.shadowNormalBias = 0.25f;
            spot.lightmapBakeType = LightmapBakeType.Mixed;
            spot.bounceIntensity = 2.2f;

            float[] barLampXs = { -1.10f, 1.10f };
            string[] barLightNames = { "BarSconceLight_Left", "BarSconceLight_Right" };
            for (int i = 0; i < 2; i++)
            {
                Vector3 shadePos = new Vector3(barLampXs[i], 2.95f, 1.98f);
                B2TavernFurnitureBuilder.AddStatic("BarLampShade_" + i, parent, smallShade, m.Brass, shadePos, Quaternion.identity, false);
                B2TavernFurnitureBuilder.AddStatic("BarLampCord_" + i, parent, barCord, m.Steel, shadePos + new Vector3(0f, 0.13f, 0f), Quaternion.identity, false);

                GameObject ptGo = new GameObject(barLightNames[i]);
                ptGo.transform.SetParent(parent, false);
                ptGo.transform.position = shadePos + new Vector3(0f, -0.05f, -0.05f);
                Light pt = ptGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.intensity = 2.2f;
                pt.range = 4f;
                pt.color = new Color(1.0f, 0.72f, 0.44f);
                pt.shadows = LightShadows.None;
                pt.lightmapBakeType = LightmapBakeType.Mixed;
                pt.bounceIntensity = 2.2f;
            }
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

            GameObject? handGo = GameObject.Find("HandView");
            GameObject? pileGo = GameObject.Find("TablePileAnchor");
            if (pileGo != null) pileGo.transform.position = new Vector3(0f, 0.765f, 0f);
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
            List<Vector3> probes = new List<Vector3>(27);
            float[] xs = { -1.55f, 0f, 1.55f };
            float[] ys = { 0.55f, 1.15f, 1.85f };
            float[] zs = { -1.55f, 0f, 1.55f };
            foreach (float x in xs) foreach (float y in ys) foreach (float z in zs) probes.Add(new Vector3(x, y, z));
            lpg.probePositions = probes.ToArray();
        }

        private static void BakeSceneGi()
        {
            LightingSettings? ls = AssetDatabase.LoadAssetAtPath<LightingSettings>("Assets/_Project/Settings/URP/TableLightingSettings.lighting");
            if (ls != null)
            {
                ls.bakedGI = true;
                ls.realtimeGI = false;
                ls.lightmapResolution = 6f;
                ls.lightmapMaxSize = 1024;
                ls.albedoBoost = 1.8f;
                ls.indirectScale = 1.4f;
                ls.maxBounces = 2;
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
