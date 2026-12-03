#nullable enable

using System;
using BluffHouse.Game.Art.MeshKit;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Tools
{
    /// <summary>B2 几何与材质资产工坊：持久化 MeshKit 网格资产、装配共享材质并重建坐姿角色 Prefab。</summary>
    public static class B2TavernAssetKit
    {
        public const string MeshDir = "Assets/_Project/Art/Meshes/B2";
        public const string EnvDir = "Assets/_Project/Art/Environment";
        public const string CharDir = "Assets/_Project/Art/Characters";

        /// <summary>持久化保存程序化网格为独立 .asset 文件，确保场景序列化与静态合批稳定。</summary>
        public static Mesh SaveMeshAsset(Mesh mesh)
        {
            EnsureFolder(MeshDir);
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

        /// <summary>生成宽板木地板与砖墙贴图/法线，并输出全部 B2 共享材质。</summary>
        public static B2Materials BuildMaterialsAndTextures()
        {
            EnsureFolder(EnvDir);
            B2TavernTextureKit.GenerateWidePlankFloorTextures(EnvDir);
            B2TavernTextureKit.GenerateBrickWallTextures(EnvDir);
            AssetDatabase.Refresh();
            B2TavernTextureKit.ConfigureNormalImporter(EnvDir + "/FloorPlank_Normal.png");
            B2TavernTextureKit.ConfigureNormalImporter(EnvDir + "/WallBrick_Normal.png");

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("URP/Lit missing");
            Material woodMat = LoadMat(EnvDir + "/Mat_WoodDark.mat", urpLit);
            Material feltMat = LoadMat(EnvDir + "/Mat_TableFelt.mat", urpLit);
            Material wallMat = LoadMat(EnvDir + "/Mat_TavernWall.mat", urpLit);
            Material steelMat = LoadMat(EnvDir + "/Mat_GunSteel.mat", urpLit);
            Material neonMat = LoadMat(EnvDir + "/Mat_NeonSign.mat", urpLit);

            wallMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/WallBrick.png"));
            wallMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/WallBrick_Normal.png"));
            wallMat.SetFloat("_BumpScale", 0.75f);
            wallMat.SetFloat("_Smoothness", 0.12f);
            wallMat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(wallMat);

            Material floorMat = CreateLitMat(EnvDir + "/Mat_FloorPlank.mat", urpLit, new Color(0.76f, 0.66f, 0.56f), 0f, 0.46f);
            floorMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/FloorPlank.png"));
            floorMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EnvDir + "/FloorPlank_Normal.png"));
            floorMat.SetFloat("_BumpScale", 0.50f);
            floorMat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(floorMat);

            Material leatherMat = CreateLitMat(EnvDir + "/Mat_TableLeather.mat", urpLit, new Color(0.16f, 0.09f, 0.07f), 0f, 0.36f);
            Material brassMat = CreateLitMat(EnvDir + "/Mat_BrassTrim.mat", urpLit, new Color(0.80f, 0.62f, 0.30f), 0.90f, 0.55f);
            Material shadeMat = CreateLitMat(EnvDir + "/Mat_LampShade.mat", urpLit, new Color(0.14f, 0.16f, 0.13f), 0.35f, 0.42f);
            Material ashtrayMat = CreateLitMat(EnvDir + "/Mat_Ashtray.mat", urpLit, new Color(0.24f, 0.22f, 0.21f), 0.10f, 0.48f);
            Material cardBoxMat = CreateLitMat(EnvDir + "/Mat_CardBox.mat", urpLit, new Color(0.36f, 0.10f, 0.12f), 0.05f, 0.35f);
            Material whiskeyLiquidMat = CreateLitMat(EnvDir + "/Mat_WhiskeyLiquid.mat", urpLit, new Color(0.68f, 0.32f, 0.08f), 0f, 0.85f);
            Material glassMat = CreateTransparentMat(EnvDir + "/Mat_WhiskeyGlass.mat", urpLit, new Color(0.88f, 0.93f, 0.96f, 0.32f), 0.92f);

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

            Material posterA = CreateLitMat(EnvDir + "/Mat_Poster_A.mat", urpLit, new Color(0.58f, 0.48f, 0.34f), 0f, 0.12f);
            Material posterB = CreateLitMat(EnvDir + "/Mat_Poster_B.mat", urpLit, new Color(0.46f, 0.32f, 0.26f), 0f, 0.12f);
            Material doorSign = CreateLitMat(EnvDir + "/Mat_DoorSign.mat", urpLit, new Color(0.22f, 0.15f, 0.11f), 0.1f, 0.30f);

            return new B2Materials(
                woodMat, floorMat, feltMat, leatherMat, wallMat, brassMat, steelMat, shadeMat, neonMat,
                ashtrayMat, cardBoxMat, glassMat, whiskeyLiquidMat, bottles, chips, posterA, posterB, doorSign);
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
                torsoPivot.transform.localPosition = Vector3.zero;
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
                if (specs[i].hat)
                {
                    AddMeshPart("Hat", headPivot.transform, hatMesh, mat, new Vector3(0f, 0.09f, 0f), Quaternion.identity);
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    string sfx = side < 0 ? "L" : "R";
                    float lx = side * 0.11f;
                    AddMeshPart("Thigh_" + sfx, root.transform, thighMesh, mat,
                        new Vector3(lx, 0.03f, 0.02f), Quaternion.Euler(90f, 0f, 0f));
                    AddMeshPart("Calf_" + sfx, root.transform, calfMesh, mat,
                        new Vector3(lx, -0.45f, 0.34f), Quaternion.identity);
                    AddMeshPart("Shoe_" + sfx, root.transform, shoeMesh, shoeMat,
                        new Vector3(lx, -0.45f, 0.39f), Quaternion.identity);
                }

                GameObject playOrigin = new GameObject("PlayOrigin");
                playOrigin.transform.SetParent(root.transform, false);
                playOrigin.transform.localPosition = new Vector3(0f, 0.34f, 0.36f);

                SeatView view = root.AddComponent<SeatView>();
                view.Configure(i, specs[i].locKey, torsoPivot.transform, headPivot.transform, playOrigin.transform);

                string prefabPath = CharDir + "/" + specs[i].id + ".prefab";
                prefabs[i] = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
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
