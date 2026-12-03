#nullable enable

using BluffHouse.Game.Art.MeshKit;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Tools
{
    /// <summary>B2.5 家具与桌面道具构建器：三腿车木圆桌、地毯、木椅、烛台、筹码/烟灰缸/威士忌杯、左轮与酒瓶。</summary>
    public static class B2TavernFurnitureBuilder
    {
        /// <summary>构建直径 1.60m 正圆桌（0.018m 皮革包边 + 经典三腿外撇 22° + 0.06m 锻铁环）、桌下地毯及 4 把木椅。</summary>
        public static void BuildRoundTableAndChairs(Transform parent, B2Materials m, float seatRadius)
        {
            // B5: 桌下地毯 3.2 × 2.6m，厚 0.008m，边缘 0.02m 收边
            Mesh rugMesh = SaveBox("B25_TableRug", new Vector3(3.20f, 0.008f, 2.60f), 0.003f);
            AddStatic("TableRug", parent, rugMesh, m.Rug, new Vector3(0f, 0.004f, 0f), Quaternion.identity, false);
            Mesh rugTrimX = SaveBox("B25_RugTrimX", new Vector3(3.22f, 0.009f, 0.020f), 0.002f);
            Mesh rugTrimZ = SaveBox("B25_RugTrimZ", new Vector3(0.020f, 0.009f, 2.62f), 0.002f);
            AddStatic("RugTrim_N", parent, rugTrimX, m.Leather, new Vector3(0f, 0.0045f, 1.30f), Quaternion.identity, false);
            AddStatic("RugTrim_S", parent, rugTrimX, m.Leather, new Vector3(0f, 0.0045f, -1.30f), Quaternion.identity, false);
            AddStatic("RugTrim_E", parent, rugTrimZ, m.Leather, new Vector3(1.60f, 0.0045f, 0f), Quaternion.identity, false);
            AddStatic("RugTrim_W", parent, rugTrimZ, m.Leather, new Vector3(-1.60f, 0.0045f, 0f), Quaternion.identity, false);

            // A5: 正圆桌 + 0.018m 皮革包边 + 三腿车木底座 + 0.06m 锻铁环（无中球）
            Mesh feltDisc = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_TableFeltDisc_48", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.80f, 0.00f), new Vector2(0.80f, 0.05f), new Vector2(0.00f, 0.05f)
            }, 48));
            ApplyTopPlanarUv(feltDisc, 0.80f);

            Mesh leatherRim = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_TableLeatherRim_18mm", new[]
            {
                new Vector2(0.796f, -0.004f), new Vector2(0.812f, -0.004f), new Vector2(0.818f, 0.010f),
                new Vector2(0.818f, 0.044f), new Vector2(0.812f, 0.054f), new Vector2(0.796f, 0.052f)
            }, 48));

            Mesh turnedColumn = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_TablePedestal_Column", new[]
            {
                new Vector2(0.00f, 0.24f), new Vector2(0.095f, 0.24f), new Vector2(0.082f, 0.34f),
                new Vector2(0.072f, 0.46f), new Vector2(0.088f, 0.58f), new Vector2(0.145f, 0.71f), new Vector2(0.00f, 0.71f)
            }, 24));

            // 3 条外撇腿：根部 0.055 收到 0.035，长 0.42m，外撇角 22°
            Mesh splayLeg = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B25_TableSplayLeg", 0.035f, 0.055f, 0.42f, 0f, 1, 14));

            // 0.06m 粗锻铁环
            Mesh ironRing = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_TableIronRing", new[]
            {
                new Vector2(0.145f, -0.030f), new Vector2(0.205f, -0.030f),
                new Vector2(0.205f, 0.030f), new Vector2(0.145f, 0.030f), new Vector2(0.145f, -0.030f)
            }, 28));

            AddStatic("TableTop_Felt", parent, feltDisc, m.Felt, new Vector3(0f, 0.71f, 0f), Quaternion.identity, false);
            AddStatic("TableRim_Leather", parent, leatherRim, m.Leather, new Vector3(0f, 0.71f, 0f), Quaternion.identity, true);
            AddStatic("TablePedestal_Column", parent, turnedColumn, m.Wood, Vector3.zero, Quaternion.identity, true);
            AddStatic("TableIronRing", parent, ironRing, m.WroughtIron, new Vector3(0f, 0.19f, 0f), Quaternion.identity, false);

            for (int i = 0; i < 3; i++)
            {
                float yaw = i * 120f + 30f;
                Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
                Vector3 footPos = yawRot * new Vector3(0f, 0f, 0.235f);
                Quaternion legRot = yawRot * Quaternion.Euler(-22f, 0f, 0f);
                AddStatic("TableSplayLeg_" + i, parent, splayLeg, m.Wood, footPos, legRot, true);
            }

            // 4 把木椅
            Mesh chairSeat = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_ChairSeat", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.205f, 0.00f), new Vector2(0.220f, 0.015f),
                new Vector2(0.220f, 0.035f), new Vector2(0.205f, 0.050f), new Vector2(0.00f, 0.050f)
            }, 24));
            Mesh chairLeg = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B2_ChairLeg", 0.018f, 0.024f, 0.42f, 0f, 1, 12));
            Mesh backPost = SaveBox("B2_ChairBackPost", new Vector3(0.036f, 0.46f, 0.036f), 0.005f);
            Mesh backRail = SaveBox("B2_ChairBackRail", new Vector3(0.36f, 0.085f, 0.032f), 0.006f);

            Vector3[] dirs = { Vector3.back, Vector3.left, Vector3.forward, Vector3.right };
            for (int i = 0; i < 4; i++)
            {
                GameObject chair = new GameObject("Chair_" + i);
                chair.transform.SetParent(parent, false);
                chair.transform.position = dirs[i] * seatRadius;
                chair.transform.rotation = Quaternion.LookRotation(-dirs[i], Vector3.up);

                AddStatic("SeatDisc", chair.transform, chairSeat, m.Wood, new Vector3(0f, 0.41f, 0f), Quaternion.identity, false);
                for (int lx = -1; lx <= 1; lx += 2)
                {
                    for (int lz = -1; lz <= 1; lz += 2)
                    {
                        AddStatic("Leg_" + lx + "_" + lz, chair.transform, chairLeg, m.Wood,
                            new Vector3(lx * 0.145f, 0f, lz * 0.145f), Quaternion.Euler(lz * -5f, 0f, lx * 5f), false);
                    }
                }

                AddStatic("BackPost_L", chair.transform, backPost, m.Wood, new Vector3(-0.15f, 0.68f, -0.19f), Quaternion.Euler(-6f, 0f, 0f), false);
                AddStatic("BackPost_R", chair.transform, backPost, m.Wood, new Vector3(0.15f, 0.68f, -0.19f), Quaternion.Euler(-6f, 0f, 0f), false);
                AddStatic("BackRail", chair.transform, backRail, m.Wood, new Vector3(0f, 0.87f, -0.21f), Quaternion.Euler(-6f, 0f, 0f), false);
            }
        }

        /// <summary>构建桌面道具：筹码、烟灰缸、威士忌杯与 2 个烛台（0.03m 自发光小球）。</summary>
        public static void BuildTableProps(Transform parent, B2Materials m)
        {
            GameObject props = new GameObject("TableProps");
            props.transform.SetParent(parent, false);
            const float tableY = 0.76f;

            Mesh chipMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_PokerChip", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.0195f, 0.00f), new Vector2(0.0195f, 0.0034f), new Vector2(0.00f, 0.0034f)
            }, 16));
            Vector3[] stackOrigins = { new Vector3(-0.42f, tableY, -0.22f), new Vector3(-0.36f, tableY, -0.27f), new Vector3(-0.46f, tableY, -0.28f) };
            int[] stackCounts = { 8, 10, 6 };
            for (int s = 0; s < 3; s++)
            {
                for (int c = 0; c < stackCounts[s]; c++)
                {
                    Vector3 p = stackOrigins[s] + new Vector3(((c % 2) - 0.5f) * 0.0012f, c * 0.0034f, 0f);
                    AddStatic("Chip_S" + s + "_" + c, props.transform, chipMesh, m.Chips[s], p, Quaternion.identity, false);
                }
            }

            Mesh ashtrayMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_Ashtray", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.055f, 0.00f), new Vector2(0.062f, 0.024f),
                new Vector2(0.052f, 0.026f), new Vector2(0.045f, 0.008f), new Vector2(0.00f, 0.008f)
            }, 20));
            AddStatic("Ashtray", props.transform, ashtrayMesh, m.Ashtray, new Vector3(0.42f, tableY, -0.18f), Quaternion.identity, false);

            Mesh glassMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_WhiskeyGlass", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.036f, 0.00f), new Vector2(0.041f, 0.088f),
                new Vector2(0.038f, 0.088f), new Vector2(0.033f, 0.012f), new Vector2(0.00f, 0.012f)
            }, 20));
            Mesh liquidMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_WhiskeyLiquid", new[]
            {
                new Vector2(0.00f, 0.013f), new Vector2(0.032f, 0.013f), new Vector2(0.035f, 0.042f), new Vector2(0.00f, 0.042f)
            }, 16));
            Vector3 glassPos = new Vector3(0.36f, tableY, -0.32f);
            AddStatic("WhiskeyLiquid", props.transform, liquidMesh, m.WhiskeyLiquid, glassPos, Quaternion.identity, false);
            AddStatic("WhiskeyGlass", props.transform, glassMesh, m.Glass, glassPos, Quaternion.identity, false);

            // B6: 桌面 2 个烛台（黄铜座 + 0.03m 自发光小球）
            Mesh holderMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_CandleHolder", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.038f, 0.00f), new Vector2(0.032f, 0.014f),
                new Vector2(0.014f, 0.025f), new Vector2(0.014f, 0.070f), new Vector2(0.024f, 0.080f), new Vector2(0.00f, 0.080f)
            }, 16));
            Mesh flameOrb = BuildSphereMesh("B25_CandleOrb_30mm", 0.015f, 12);
            Vector3[] candlePos = { new Vector3(-0.46f, tableY, 0.28f), new Vector3(0.46f, tableY, 0.28f) };
            for (int i = 0; i < 2; i++)
            {
                AddStatic("CandleHolder_" + i, props.transform, holderMesh, m.Brass, candlePos[i], Quaternion.identity, false);
                AddStatic("CandleOrb_" + i, props.transform, flameOrb, m.CandleEmissive, candlePos[i] + new Vector3(0f, 0.095f, 0f), Quaternion.identity, false);
            }
        }

        /// <summary>构建牌盒（RoundedBox）并作为 DeckOrigin 供发牌动画引用。</summary>
        public static Transform BuildDeckBoxAtOrigin(B2Materials m)
        {
            GameObject deckOrigin = new GameObject("DeckOrigin");
            deckOrigin.transform.position = new Vector3(0.28f, 0.76f, 0.08f);
            Mesh boxMesh = SaveBox("B2_CardBox", new Vector3(0.076f, 0.028f, 0.104f), 0.004f);
            AddStatic("CardBox", deckOrigin.transform, boxMesh, m.CardBox, new Vector3(0f, 0.014f, 0f), Quaternion.identity, false);
            return deckOrigin.transform;
        }

        /// <summary>使用 MeshKit 重建左轮手枪道具（杜绝硬边 Cube）。</summary>
        public static RevolverView BuildRevolverWithMeshKit(B2Materials m)
        {
            GameObject root = new GameObject("RevolverProp");
            root.transform.position = new Vector3(-0.26f, 0.788f, 0.06f);
            GameObject gunPivot = new GameObject("GunPivot");
            gunPivot.transform.SetParent(root.transform, false);

            Mesh barrel = SaveBox("B2_RevBarrel", new Vector3(0.024f, 0.028f, 0.18f), 0.004f);
            Mesh frame = SaveBox("B2_RevFrame", new Vector3(0.032f, 0.045f, 0.08f), 0.005f);
            Mesh grip = SaveBox("B2_RevGrip", new Vector3(0.028f, 0.09f, 0.042f), 0.006f);
            Mesh cyl = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_RevCylinder", new[]
            {
                new Vector2(0.00f, -0.026f), new Vector2(0.024f, -0.026f), new Vector2(0.024f, 0.026f), new Vector2(0.00f, 0.026f)
            }, 18));

            AddDynamic("Barrel", gunPivot.transform, barrel, m.Steel, new Vector3(0f, 0.025f, 0.11f), Quaternion.identity, true);
            AddDynamic("Frame", gunPivot.transform, frame, m.Steel, new Vector3(0f, 0.015f, -0.01f), Quaternion.identity, true);
            AddDynamic("Grip", gunPivot.transform, grip, m.Wood, new Vector3(0f, -0.022f, -0.06f), Quaternion.Euler(24f, 0f, 0f), true);

            GameObject cylPivot = new GameObject("CylinderPivot");
            cylPivot.transform.SetParent(gunPivot.transform, false);
            cylPivot.transform.localPosition = new Vector3(0f, 0.022f, 0.01f);
            AddDynamic("Cylinder", cylPivot.transform, cyl, m.Steel, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), true);

            RevolverView view = root.AddComponent<RevolverView>();
            view.Configure(gunPivot.transform, cylPivot.transform);
            return view;
        }

        /// <summary>构建高瘦/矮胖/方肩三种 Lathe 酒瓶网格。</summary>
        public static Mesh[] BuildBottleMeshes()
        {
            Mesh tallSlim = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_Bottle_TallSlim", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.036f, 0.00f), new Vector2(0.037f, 0.17f),
                new Vector2(0.015f, 0.22f), new Vector2(0.014f, 0.29f), new Vector2(0.017f, 0.30f), new Vector2(0.00f, 0.30f)
            }, 14));
            Mesh shortStout = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_Bottle_ShortStout", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.052f, 0.00f), new Vector2(0.055f, 0.12f),
                new Vector2(0.020f, 0.16f), new Vector2(0.018f, 0.21f), new Vector2(0.021f, 0.22f), new Vector2(0.00f, 0.22f)
            }, 14));
            Mesh squareShoulder = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_Bottle_SquareShoulder", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.044f, 0.00f), new Vector2(0.045f, 0.17f),
                new Vector2(0.043f, 0.19f), new Vector2(0.016f, 0.20f), new Vector2(0.016f, 0.26f), new Vector2(0.00f, 0.26f)
            }, 14));
            return new[] { tallSlim, shortStout, squareShoulder };
        }

        /// <summary>生成 Lathe 球体网格（用于灯泡/烛光自发光球）。</summary>
        public static Mesh BuildSphereMesh(string name, float radius, int segments)
        {
            const int rings = 8;
            Vector2[] profile = new Vector2[rings + 1];
            for (int i = 0; i <= rings; i++)
            {
                float a = -Mathf.PI * 0.5f + (i / (float)rings) * Mathf.PI;
                float r = (i == 0 || i == rings) ? 0f : Mathf.Cos(a) * radius;
                profile[i] = new Vector2(r, Mathf.Sin(a) * radius);
            }

            return B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build(name, profile, segments));
        }

        /// <summary>生成并保存倒角盒网格。</summary>
        public static Mesh SaveBox(string name, Vector3 size, float bevel, float uvMeters = 0f)
        {
            return B2TavernAssetKit.SaveMeshAsset(RoundedBoxMeshBuilder.Build(name, size, bevel, uvMeters));
        }

        /// <summary>创建静态环境网格物件（自动标记 BatchingStatic / ContributeGI / ReflectionProbeStatic）。</summary>
        public static GameObject AddStatic(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, bool castShadow)
        {
            GameObject go = AddDynamic(name, parent, mesh, mat, pos, rot, castShadow);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
            return go;
        }

        /// <summary>创建动态网格物件。</summary>
        public static GameObject AddDynamic(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, bool castShadow)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>将圆形顶面投影为 [0,1] 平面 UV。</summary>
        public static void ApplyTopPlanarUv(Mesh mesh, float radius)
        {
            Vector3[] verts = mesh.vertices;
            Vector2[] uvs = new Vector2[verts.Length];
            float inv = 1f / (radius * 2f);
            for (int i = 0; i < verts.Length; i++)
            {
                uvs[i] = new Vector2((verts[i].x + radius) * inv, (verts[i].z + radius) * inv);
            }

            mesh.uv = uvs;
            EditorUtility.SetDirty(mesh);
        }
    }
}
