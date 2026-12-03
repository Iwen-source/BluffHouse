#nullable enable

using System;
using BluffHouse.Game.Art.MeshKit;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Tools
{
    /// <summary>B2.5 几何与材质资产工坊：持久化 MeshKit 网格资产、装配共享材质并重建坐姿角色 Prefab。</summary>
    public static class B2TavernAssetKit
    {
        public const string MeshDir = "Assets/_Project/Art/Meshes/B2";
        public const string EnvDir = "Assets/_Project/Art/Environment";
        public const string CharDir = "Assets/_Project/Art/Characters";

        /// <summary>持久化保存程序化网格为独立 .asset 文件，自动生成 Lightmap UV2 确保烘焙 GI 与静态合批稳定。</summary>
        public static Mesh SaveMeshAsset(Mesh mesh)
        {
            EnsureFolder(MeshDir);
            if (mesh.vertexCount > 0 && mesh.triangles.Length > 0)
            {
                Unwrapping.GenerateSecondaryUVSet(mesh);
            }

            string path = MeshDir + "/" + mesh.name + ".asset";
            Mesh? existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(mesh, path);
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>生成全部 B2.5 程序化贴图、法线与共享材质。</summary>
        public static B2Materials BuildMaterialsAndTextures()
        {
            EnsureFolder(EnvDir);
            B2TavernTextureKit.GenerateWidePlankFloorTextures(EnvDir);
            B2TavernTextureKit.GenerateBrickWallTextures(EnvDir);
            B2TavernTextureKit.GenerateCeilingPlankTextures(EnvDir);
            B2TavernTextureKit.GenerateRugTextures(EnvDir);
            B2TavernTextureKit.GeneratePosterTexture(
                EnvDir + "/Poster_A.png",
                new Color(0.62f, 0.24f, 0.16f), new Color(0.76f, 0.64f, 0.44f),
                new Color(0.24f, 0.30f, 0.28f), new Color(0.66f, 0.56f, 0.38f), 11);
            B2TavernTextureKit.GeneratePosterTexture(
                EnvDir + "/Poster_B.png",
                new Color(0.22f, 0.34f, 0.40f), new Color(0.68f, 0.52f, 0.34f),
                new Color(0.54f, 0.22f, 0.18f), new Color(0.70f, 0.62f, 0.48f), 29);
            B2TavernTextureKit.GenerateWallClockTexture(EnvDir + "/WallClock.png");
            B2TavernTextureKit.GenerateDartboardTexture(EnvDir + "/Dartboard.png");
            AssetDatabase.Refresh();

            B2TavernTextureKit.ConfigureNormalImporter(EnvDir + "/FloorPlank_Normal.png");
            B2TavernTextureKit.ConfigureNormalImporter(EnvDir + "/WallBrick_Normal.png");
            B2TavernTextureKit.ConfigureNormalImporter(EnvDir + "/CeilingPlank_Normal.png");
            B2TavernTextureKit.ConfigureNormalImporter(EnvDir + "/RugCarpet_Normal.png");

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("URP/Lit missing");
            Material woodMat = LoadMat(EnvDir + "/Mat_WoodDark.mat", urpLit);
            Material feltMat = LoadMat(EnvDir + "/Mat_TableFelt.mat", urpLit);
            Material wallMat = LoadMat(EnvDir + "/Mat_TavernWall.mat", urpLit);
            Material steelMat = LoadMat(EnvDir + "/Mat_GunSteel.mat", urpLit);

            wallMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/WallBrick.png"));
            wallMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/WallBrick_Normal.png"));
            wallMat.SetFloat("_BumpScale", 0.80f);
            wallMat.SetFloat("_Smoothness", 0.10f);
            wallMat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(wallMat);

            // A1: 唯一宽板木地板材质（哑光暖木，避免掠射角泛灰蓝）
            Material floorMat = CreateLitMat(EnvDir + "/Mat_FloorPlank.mat", urpLit, new Color(0.92f, 0.82f, 0.70f), 0f, 0.22f);
            floorMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/FloorPlank.png"));
            floorMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/FloorPlank_Normal.png"));
            floorMat.SetFloat("_BumpScale", 0.50f);
            floorMat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(floorMat);

            // A7: 深木色薄板吊顶
            Material ceilingMat = CreateLitMat(EnvDir + "/Mat_CeilingPlank.mat", urpLit, new Color(0.84f, 0.74f, 0.64f), 0f, 0.20f);
            ceilingMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/CeilingPlank.png"));
            ceilingMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/CeilingPlank_Normal.png"));
            ceilingMat.SetFloat("_BumpScale", 0.45f);
            ceilingMat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(ceilingMat);

            // A5: 桌沿皮革 #2A1A12 smoothness 0.35 + 锻铁环
            Material leatherMat = CreateLitMat(EnvDir + "/Mat_TableLeather.mat", urpLit, new Color(0.165f, 0.102f, 0.071f), 0f, 0.35f);
            Material wroughtIronMat = CreateLitMat(EnvDir + "/Mat_WroughtIron.mat", urpLit, new Color(0.12f, 0.12f, 0.13f), 0.82f, 0.38f);
            Material brassMat = CreateLitMat(EnvDir + "/Mat_BrassTrim.mat", urpLit, new Color(0.80f, 0.62f, 0.30f), 0.90f, 0.55f);
            Material shadeMat = CreateLitMat(EnvDir + "/Mat_LampShade.mat", urpLit, new Color(0.14f, 0.16f, 0.13f), 0.35f, 0.42f);

            // A6 & B6: 自发光灯泡(2700K, 3.0) / 酒架灯带(3000K, 2.2) / 烛台小球(2400K, 2.8)
            Material bulbMat = CreateEmissiveMat(EnvDir + "/Mat_BulbEmissive.mat", urpLit, new Color(1.0f, 0.88f, 0.72f), new Color(1.0f, 0.82f, 0.62f) * 3.0f);
            Material stripMat = CreateEmissiveMat(EnvDir + "/Mat_LightStripEmissive.mat", urpLit, new Color(1.0f, 0.92f, 0.80f), new Color(1.0f, 0.87f, 0.72f) * 2.2f);
            Material candleMat = CreateEmissiveMat(EnvDir + "/Mat_CandleEmissive.mat", urpLit, new Color(1.0f, 0.82f, 0.52f), new Color(1.0f, 0.72f, 0.38f) * 2.8f);

            Material ashtrayMat = CreateLitMat(EnvDir + "/Mat_Ashtray.mat", urpLit, new Color(0.24f, 0.22f, 0.21f), 0.10f, 0.48f);
            Material cardBoxMat = CreateLitMat(EnvDir + "/Mat_CardBox.mat", urpLit, new Color(0.36f, 0.10f, 0.12f), 0.05f, 0.35f);
            Material whiskeyLiquidMat = CreateLitMat(EnvDir + "/Mat_WhiskeyLiquid.mat", urpLit, new Color(0.68f, 0.32f, 0.08f), 0f, 0.85f);
            Material glassMat = CreateTransparentMat(EnvDir + "/Mat_WhiskeyGlass.mat", urpLit, new Color(0.88f, 0.93f, 0.96f, 0.32f), 0.92f);

            Material rugMat = CreateLitMat(EnvDir + "/Mat_RugCarpet.mat", urpLit, Color.white, 0f, 0.06f);
            rugMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/RugCarpet.png"));
            rugMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/RugCarpet_Normal.png"));
            rugMat.SetFloat("_BumpScale", 0.35f);
            rugMat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(rugMat);

            Material[] bottles =
            {
                CreateLitMat(EnvDir + "/Mat_Bottle_Amber.mat", urpLit, new Color(0.62f, 0.28f, 0.06f), 0.05f, 0.88f),
                CreateLitMat(EnvDir + "/Mat_Bottle_DarkGreen.mat", urpLit, new Color(0.08f, 0.28f, 0.14f), 0.05f, 0.88f),
                CreateLitMat(EnvDir + "/Mat_Bottle_DarkBrown.mat", urpLit, new Color(0.22f, 0.12f, 0.07f), 0.05f, 0.86f),
                CreateTransparentMat(EnvDir + "/Mat_Bottle_ClearBlue.mat", urpLit, new Color(0.45f, 0.72f, 0.86f, 0.48f), 0.92f)
            };

            Material[] chips =
            {
                CreateLitMat(EnvDir + "/Mat_Chip_Crimson.mat", urpLit, new Color(0.68f, 0.14f, 0.16f), 0.05f, 0.42f),
                CreateLitMat(EnvDir + "/Mat_Chip_Navy.mat", urpLit, new Color(0.14f, 0.26f, 0.56f), 0.05f, 0.42f),
                CreateLitMat(EnvDir + "/Mat_Chip_Gold.mat", urpLit, new Color(0.76f, 0.58f, 0.18f), 0.20f, 0.48f)
            };

            Material posterA = CreateTexturedMat(EnvDir + "/Mat_Poster_A.mat", urpLit, EnvDir + "/Poster_A.png", 0.10f);
            Material posterB = CreateTexturedMat(EnvDir + "/Mat_Poster_B.mat", urpLit, EnvDir + "/Poster_B.png", 0.10f);
            Material doorSign = CreateLitMat(EnvDir + "/Mat_DoorSign.mat", urpLit, new Color(0.26f, 0.17f, 0.11f), 0.10f, 0.30f);
            Material clockFace = CreateTexturedMat(EnvDir + "/Mat_WallClock.mat", urpLit, EnvDir + "/WallClock.png", 0.22f);
            Material dartboard = CreateTexturedMat(EnvDir + "/Mat_Dartboard.mat", urpLit, EnvDir + "/Dartboard.png", 0.14f);

            Material[] npcSuits =
            {
                CreateLitMat(EnvDir + "/Mat_NpcSuit_Charcoal.mat", urpLit, new Color(0.22f, 0.20f, 0.20f), 0f, 0.20f),
                CreateLitMat(EnvDir + "/Mat_NpcSuit_Olive.mat", urpLit, new Color(0.24f, 0.26f, 0.19f), 0f, 0.20f),
                CreateLitMat(EnvDir + "/Mat_NpcSuit_Burgundy.mat", urpLit, new Color(0.32f, 0.15f, 0.16f), 0f, 0.22f)
            };

            return new B2Materials(
                woodMat, floorMat, ceilingMat, feltMat, leatherMat, wallMat, brassMat, steelMat, wroughtIronMat,
                shadeMat, bulbMat, stripMat, candleMat, ashtrayMat, cardBoxMat, glassMat, whiskeyLiquidMat, rugMat,
                bottles, chips, posterA, posterB, doorSign, clockFace, dartboard, npcSuits);
        }

        /// <summary>使用 MeshKit 重建 4 个坐姿角色 Prefab：坐骨贴紧座面、小腿下垂、双脚落于世界地面 y=0。</summary>
        public static GameObject[] RebuildSeatedCharacterPrefabs(Material shoeMat)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("URP/Lit missing");
            Mesh torsoMesh = SaveMeshAsset(LatheMeshBuilder.Build("B2_Char_Torso", new[]
            {
                new Vector2(0.00f, -0.02f), new Vector2(0.17f, -0.02f), new Vector2(0.19f, 0.08f),
                new Vector2(0.17f, 0.28f), new Vector2(0.20f, 0.44f), new Vector2(0.12f, 0.50f), new Vector2(0.00f, 0.50f)
            }, 24));
            Mesh shoulderMesh = SaveMeshAsset(RoundedBoxMeshBuilder.Build("B2_Char_Shoulders", new Vector3(0.46f, 0.13f, 0.22f), 0.025f));
            Mesh headMesh = SaveMeshAsset(LatheMeshBuilder.Build("B2_Char_Head", new[]
            {
                new Vector2(0.00f, -0.12f), new Vector2(0.07f, -0.11f), new Vector2(0.11f, -0.04f),
                new Vector2(0.12f, 0.03f), new Vector2(0.10f, 0.10f), new Vector2(0.05f, 0.13f), new Vector2(0.00f, 0.14f)
            }, 24));
            Mesh hatMesh = SaveMeshAsset(LatheMeshBuilder.Build("B2_Char_Hat", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.18f, 0.00f), new Vector2(0.18f, 0.015f),
                new Vector2(0.115f, 0.02f), new Vector2(0.105f, 0.11f), new Vector2(0.00f, 0.115f)
            }, 24));
            Mesh upperArmMesh = SaveMeshAsset(TaperedTubeMeshBuilder.Build("B2_Char_UpperArm", 0.055f, 0.045f, 0.28f, 8f, 2, 14));
            Mesh forearmMesh = SaveMeshAsset(TaperedTubeMeshBuilder.Build("B2_Char_Forearm", 0.044f, 0.034f, 0.26f, 6f, 2, 14));
            Mesh thighMesh = SaveMeshAsset(TaperedTubeMeshBuilder.Build("B2_Char_Thigh", 0.072f, 0.058f, 0.36f, 0f, 1, 14));
            Mesh calfMesh = SaveMeshAsset(TaperedTubeMeshBuilder.Build("B2_Char_Calf", 0.040f, 0.055f, 0.48f, 0f, 1, 14));
            Mesh shoeMesh = SaveMeshAsset(RoundedBoxMeshBuilder.Build("B2_Char_Shoe", new Vector3(0.095f, 0.06f, 0.21f), 0.015f));

            (string id, string locKey, bool hat)[] specs =
            {
                ("Char_Bartender", "char.bartender", false),
                ("Char_Gambler", "char.gambler", true),
                ("Char_Lady", "char.lady", true),
                ("Char_Elder", "char.elder", false)
            };

            GameObject[] prefabs = new GameObject[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                Material mat = LoadMat(CharDir + "/Mat_" + specs[i].id + ".mat", urpLit);
                GameObject root = new GameObject(specs[i].id);

                GameObject torsoPivot = new GameObject("TorsoPivot");
                torsoPivot.transform.SetParent(root.transform, false);
                AddMeshPart("Torso", torsoPivot.transform, torsoMesh, mat, Vector3.zero, Quaternion.identity);
                AddMeshPart("Shoulders", torsoPivot.transform, shoulderMesh, mat, new Vector3(0f, 0.43f, 0f), Quaternion.identity);

                for (int side = -1; side <= 1; side += 2)
                {
                    string sfx = side < 0 ? "L" : "R";
                    AddMeshPart("UpperArm_" + sfx, torsoPivot.transform, upperArmMesh, mat,
                        new Vector3(side * 0.22f, 0.42f, 0.01f), Quaternion.Euler(155f, 0f, side * -8f));
                    AddMeshPart("Forearm_" + sfx, torsoPivot.transform, forearmMesh, mat,
                        new Vector3(side * 0.21f, 0.17f, 0.11f), Quaternion.Euler(78f, side * -12f, 0f));
                }

                GameObject headPivot = new GameObject("HeadPivot");
                headPivot.transform.SetParent(torsoPivot.transform, false);
                headPivot.transform.localPosition = new Vector3(0f, 0.65f, 0f);
                AddMeshPart("Head", headPivot.transform, headMesh, mat, Vector3.zero, Quaternion.identity);
                if (specs[i].hat) AddMeshPart("Hat", headPivot.transform, hatMesh, mat, new Vector3(0f, 0.09f, 0f), Quaternion.identity);

                for (int side = -1; side <= 1; side += 2)
                {
                    string sfx = side < 0 ? "L" : "R";
                    float lx = side * 0.11f;
                    AddMeshPart("Thigh_" + sfx, root.transform, thighMesh, mat, new Vector3(lx, 0.03f, 0.02f), Quaternion.Euler(90f, 0f, 0f));
                    AddMeshPart("Calf_" + sfx, root.transform, calfMesh, mat, new Vector3(lx, -0.45f, 0.34f), Quaternion.identity);
                    AddMeshPart("Shoe_" + sfx, root.transform, shoeMesh, shoeMat, new Vector3(lx, -0.45f, 0.39f), Quaternion.identity);
                }

                GameObject playOrigin = new GameObject("PlayOrigin");
                playOrigin.transform.SetParent(root.transform, false);
                playOrigin.transform.localPosition = new Vector3(0f, 0.34f, 0.36f);

                SeatView view = root.AddComponent<SeatView>();
                view.Configure(i, specs[i].locKey, torsoPivot.transform, headPivot.transform, playOrigin.transform);

                prefabs[i] = PrefabUtility.SaveAsPrefabAsset(root, CharDir + "/" + specs[i].id + ".prefab");
                UnityEngine.Object.DestroyImmediate(root);
            }

            return prefabs;
        }

        private static Material LoadMat(string path, Shader fallback)
        {
            Material? m = AssetDatabase.LoadAssetAtPath<Material>(path);
            return m != null ? m : CreateLitMat(path, fallback, Color.white, 0f, 0.3f);
        }

        private static Material CreateLitMat(string path, Shader shader, Color color, float metallic, float smoothness)
        {
            Material? m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }

            m.shader = shader;
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateTexturedMat(string path, Shader shader, string texPath, float smoothness)
        {
            Material m = CreateLitMat(path, shader, Color.white, 0f, smoothness);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateEmissiveMat(string path, Shader shader, Color baseColor, Color emissionHdr)
        {
            Material m = CreateLitMat(path, shader, baseColor, 0f, 0.2f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emissionHdr);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateTransparentMat(string path, Shader shader, Color color, float smoothness)
        {
            Material m = CreateLitMat(path, shader, color, 0f, smoothness);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void AddMeshPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>将静态环境子节点按共享材质合并为少量静态网格资产，显著降低 draw call（保留动态节点与光源）。</summary>
        public static void CombineStaticChildrenByMaterial(GameObject root)
        {
            var groups = new System.Collections.Generic.Dictionary<Material, System.Collections.Generic.List<MeshFilter>>();
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(false);
            foreach (MeshFilter mf in filters)
            {
                if (mf.sharedMesh == null || !GameObjectUtility.AreStaticEditorFlagsSet(mf.gameObject, StaticEditorFlags.BatchingStatic))
                {
                    continue;
                }

                MeshRenderer? mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mr.sharedMaterial == null) continue;
                if (!groups.TryGetValue(mr.sharedMaterial, out var list))
                {
                    list = new System.Collections.Generic.List<MeshFilter>();
                    groups[mr.sharedMaterial] = list;
                }

                list.Add(mf);
            }

            GameObject batchRoot = new GameObject("StaticBatchedMeshes");
            batchRoot.transform.SetParent(root.transform, false);
            Matrix4x4 rootInv = batchRoot.transform.worldToLocalMatrix;
            int idx = 0;

            foreach (var kv in groups)
            {
                if (kv.Value.Count <= 1) continue;
                var cis = new CombineInstance[kv.Value.Count];
                bool castShadow = false;
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    MeshFilter mf = kv.Value[i];
                    cis[i] = new CombineInstance
                    {
                        mesh = mf.sharedMesh,
                        transform = rootInv * mf.transform.localToWorldMatrix
                    };
                    MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                    if (mr != null && mr.shadowCastingMode != ShadowCastingMode.Off) castShadow = true;
                    UnityEngine.Object.DestroyImmediate(mr);
                    UnityEngine.Object.DestroyImmediate(mf);
                }

                Mesh combined = new Mesh { name = "B25_Batch_" + (idx++) + "_" + kv.Key.name, indexFormat = IndexFormat.UInt32 };
                combined.CombineMeshes(cis, true, true);
                Mesh saved = SaveMeshAsset(combined);
                B2TavernFurnitureBuilder.AddStatic(saved.name, batchRoot.transform, saved, kv.Key, Vector3.zero, Quaternion.identity, castShadow);
            }
        }

        private static void EnsureFolder(string assetDir)
        {
            string[] parts = assetDir.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
