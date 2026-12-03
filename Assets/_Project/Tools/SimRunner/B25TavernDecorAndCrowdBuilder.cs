#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Game.Art.MeshKit;
using BluffHouse.Game.Presentation;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>B2.5 陈设与背景氛围构建器：带框海报、右墙挂钟/飞镖盘/相框、高脚凳、远处小圆桌、矮栏杆与 5 个低模氛围 NPC。</summary>
    public static class B25TavernDecorAndCrowdBuilder
    {
        /// <summary>构建 B1 带框做旧海报与 B2 右墙挂钟/飞镖盘/相框。</summary>
        public static void BuildWallDecor(Transform parent, B2Materials m, float eastWallX, float northWallZ)
        {
            // B1: 后墙 2 张带 0.012m 外框的倾斜 1.5° 做旧海报
            BuildFramedPoster("Poster_Left", parent, m.PosterA, m.Wood, new Vector3(1.58f, 1.56f, northWallZ - 0.08f), 1.5f);
            BuildFramedPoster("Poster_Right", parent, m.PosterB, m.Wood, new Vector3(3.32f, 1.54f, northWallZ - 0.08f), -1.5f);

            // B2: 右墙挂钟（Lathe 表盘 0.28m）、飞镖盘（Lathe 同心圆 0.42m）、2 个相框
            Mesh clockMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_WallClock_28cm", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.14f, 0.00f), new Vector2(0.14f, 0.025f), new Vector2(0.00f, 0.025f)
            }, 24));
            B2TavernFurnitureBuilder.ApplyTopPlanarUv(clockMesh, 0.14f);
            B2TavernFurnitureBuilder.AddStatic("WallClock", parent, clockMesh, m.ClockFace,
                new Vector3(eastWallX - 0.08f, 1.88f, 0.10f), Quaternion.Euler(0f, 0f, 90f), false);

            Mesh dartMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_Dartboard_42cm", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.21f, 0.00f), new Vector2(0.21f, 0.030f), new Vector2(0.00f, 0.030f)
            }, 24));
            B2TavernFurnitureBuilder.ApplyTopPlanarUv(dartMesh, 0.21f);
            B2TavernFurnitureBuilder.AddStatic("Dartboard", parent, dartMesh, m.Dartboard,
                new Vector3(eastWallX - 0.08f, 1.62f, 1.05f), Quaternion.Euler(0f, 0f, 90f), false);

            BuildRightWallFrame("RightFrame_1", parent, m.PosterA, m.Wood, new Vector3(eastWallX - 0.08f, 1.62f, -0.68f), 0.36f, 0.46f);
            BuildRightWallFrame("RightFrame_2", parent, m.PosterB, m.Wood, new Vector3(eastWallX - 0.08f, 1.58f, 2.02f), 0.34f, 0.42f);
        }

        /// <summary>构建 B4 吧台前 3 把高脚凳（座面 0.38m、座高 0.75m、4 条锥形腿、无靠背）。</summary>
        public static void BuildBarStools(Transform parent, B2Materials m, float[] xs, float z)
        {
            Mesh seatMesh = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_BarStoolSeat_38cm", new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.18f, 0.00f), new Vector2(0.19f, 0.015f),
                new Vector2(0.19f, 0.035f), new Vector2(0.18f, 0.045f), new Vector2(0.00f, 0.045f)
            }, 20));
            Mesh legMesh = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B25_BarStoolLeg", 0.015f, 0.022f, 0.72f, 0f, 1, 10));
            Mesh footRing = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_BarStoolRing", new[]
            {
                new Vector2(0.135f, -0.010f), new Vector2(0.155f, -0.010f),
                new Vector2(0.155f, 0.010f), new Vector2(0.135f, 0.010f), new Vector2(0.135f, -0.010f)
            }, 18));

            for (int i = 0; i < xs.Length; i++)
            {
                GameObject stool = new GameObject("BarStool_" + i);
                stool.transform.SetParent(parent, false);
                stool.transform.localPosition = new Vector3(xs[i], 0f, z);
                B2TavernFurnitureBuilder.AddStatic("Seat", stool.transform, seatMesh, m.Leather, new Vector3(0f, 0.705f, 0f), Quaternion.identity, false);
                B2TavernFurnitureBuilder.AddStatic("FootRing", stool.transform, footRing, m.WroughtIron, new Vector3(0f, 0.24f, 0f), Quaternion.identity, false);
                for (int lx = -1; lx <= 1; lx += 2)
                {
                    for (int lz = -1; lz <= 1; lz += 2)
                    {
                        B2TavernFurnitureBuilder.AddStatic("Leg_" + lx + "_" + lz, stool.transform, legMesh, m.Wood,
                            new Vector3(lx * 0.135f, 0f, lz * 0.135f), Quaternion.Euler(lz * -5f, 0f, lx * 5f), false);
                    }
                }
            }
        }

        /// <summary>构建 C 组背景氛围：矮栏杆隔断、右后 1.0m 小圆桌与道具、5 个低模 NPC（强校验 2.2m 边界与 ≤800 面/人）及 AmbientCrowd 驱动。</summary>
        public static void BuildAmbientCrowdAndBgTable(Transform parent, B2Materials m, Vector3 bgTableCenter, float barFrontZ)
        {
            // C3: 矮栏杆隔断（高 0.90m，3 根立柱 + 2 根横杆）
            GameObject railRoot = new GameObject("PartitionRailing");
            railRoot.transform.SetParent(parent, false);
            railRoot.transform.localPosition = new Vector3(2.45f, 0f, 0.88f);
            Mesh postMesh = B2TavernFurnitureBuilder.SaveBox("B25_RailPost", new Vector3(0.065f, 0.90f, 0.065f), 0.005f);
            Mesh barMesh = B2TavernFurnitureBuilder.SaveBox("B25_RailBar", new Vector3(1.88f, 0.045f, 0.055f), 0.005f);
            for (int i = -1; i <= 1; i++)
            {
                B2TavernFurnitureBuilder.AddStatic("Post_" + (i + 1), railRoot.transform, postMesh, m.Wood, new Vector3(i * 0.90f, 0.45f, 0f), Quaternion.identity, false);
            }

            B2TavernFurnitureBuilder.AddStatic("TopRail", railRoot.transform, barMesh, m.Wood, new Vector3(0f, 0.86f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("MidRail", railRoot.transform, barMesh, m.WroughtIron, new Vector3(0f, 0.46f, 0f), Quaternion.identity, false);

            // C2: 右后角落 1.0m 小圆桌（同款缩小）+ 6 张牌 + 1 摞筹码
            BuildMiniRoundTable(parent, m, bgTableCenter);

            // 构建共享低模 NPC 合并网格（躯干+双臂合并为单网格大幅降 draw call，每人严格 ≤ 800 三角面）
            Mesh torsoM = LatheMeshBuilder.Build("Tmp_NpcTorso", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.15f, 0f), new Vector2(0.17f, 0.25f), new Vector2(0.16f, 0.46f), new Vector2(0f, 0.48f)
            }, 8);
            Mesh headM = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_NpcHead", new[]
            {
                new Vector2(0f, -0.09f), new Vector2(0.09f, -0.02f), new Vector2(0.10f, 0.05f), new Vector2(0f, 0.12f)
            }, 8));
            Mesh armM = TaperedTubeMeshBuilder.Build("Tmp_NpcArm", 0.045f, 0.032f, 0.42f, 18f, 2, 6);
            Mesh legM = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B25_NpcLeg", 0.052f, 0.068f, 0.78f, 0f, 1, 6));
            Mesh sitLegM = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B25_NpcSitLeg", 0.045f, 0.058f, 0.44f, 0f, 1, 6));
            Mesh cupM = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_NpcCup", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.032f, 0f), new Vector2(0.038f, 0.085f), new Vector2(0f, 0.085f)
            }, 8));
            Mesh cardM = B2TavernFurnitureBuilder.SaveBox("B25_BgCard", new Vector3(0.062f, 0.002f, 0.088f), 0.0005f);

            Mesh standBodyM = CombineNpcBody("B25_NpcStandBody", torsoM, armM,
                new Vector3(-0.18f, 0.42f, 0f), Quaternion.Euler(165f, 0f, 8f),
                new Vector3(0.18f, 0.40f, 0.03f), Quaternion.Euler(112f, -15f, -6f));
            Mesh sitBodyM = CombineNpcBody("B25_NpcSitBody", torsoM, armM,
                new Vector3(-0.18f, 0.40f, 0.02f), Quaternion.Euler(115f, 12f, 5f),
                new Vector3(0.18f, 0.40f, 0.02f), Quaternion.Euler(118f, -14f, -5f));
            Mesh sitHoldBodyM = CombineNpcBody("B25_NpcSitHoldBody", torsoM, armM,
                new Vector3(-0.18f, 0.40f, 0.02f), Quaternion.Euler(115f, 12f, 5f),
                new Vector3(0.18f, 0.40f, 0.02f), Quaternion.Euler(95f, -14f, -5f));
            UnityEngine.Object.DestroyImmediate(torsoM);
            UnityEngine.Object.DestroyImmediate(armM);

            GameObject crowdRoot = new GameObject("AmbientCrowdRoot");
            crowdRoot.transform.SetParent(parent, false);
            List<AmbientCrowd.NpcRig> rigs = new List<AmbientCrowd.NpcRig>(5);
            int totalNpcTris = 0;

            // C1: 吧台前 2 个站立 NPC（彼此朝向夹角 40°，手举酒杯高 1.05m，距桌心 > 2.2m）
            Vector3 barNpc1Pos = new Vector3(-1.42f, 0f, barFrontZ - 0.24f);
            Vector3 barNpc2Pos = new Vector3(-0.88f, 0f, barFrontZ - 0.16f);
            totalNpcTris += SpawnStandingBarNpc("AmbientNPC_Bar_0", crowdRoot.transform, barNpc1Pos, Quaternion.Euler(0f, 20f, 0f),
                m.NpcSuits[0], m.Glass, standBodyM, headM, legM, cupM, 4.4f, 1.5f, 5.1f, 4.0f, 0.0f, rigs);
            totalNpcTris += SpawnStandingBarNpc("AmbientNPC_Bar_1", crowdRoot.transform, barNpc2Pos, Quaternion.Euler(0f, -20f, 0f),
                m.NpcSuits[1], m.Glass, standBodyM, headM, legM, cupM, 5.6f, 1.5f, 4.7f, 4.0f, 2.3f, rigs);

            // C2: 右后小圆桌 3 个围坐 NPC（1 人手里举 1 张牌，全部距桌心 > 2.2m）
            (Vector3 offset, int suitIdx, bool holdCard, float phase)[] sitSpecs =
            {
                (new Vector3(0.00f, 0f, 0.72f), 2, true, 0.7f),
                (new Vector3(0.70f, 0f, -0.05f), 0, false, 2.1f),
                (new Vector3(0.18f, 0f, -0.68f), 1, false, 3.8f)
            };

            for (int i = 0; i < sitSpecs.Length; i++)
            {
                Vector3 pos = bgTableCenter + sitSpecs[i].offset;
                Vector3 look = (bgTableCenter - pos);
                look.y = 0f;
                Mesh bodyM = sitSpecs[i].holdCard ? sitHoldBodyM : sitBodyM;
                totalNpcTris += SpawnSeatedBgNpc("AmbientNPC_Table_" + i, crowdRoot.transform, pos, Quaternion.LookRotation(look.normalized, Vector3.up),
                    m.NpcSuits[sitSpecs[i].suitIdx], m.CardBox, bodyM, headM, sitLegM, cardM, sitSpecs[i].holdCard, sitSpecs[i].phase, rigs);
            }

            if (totalNpcTris > 4000)
            {
                throw new InvalidOperationException($"[B2.5] Ambient NPC total tris {totalNpcTris} exceeds 4000 limit!");
            }

            AmbientCrowd crowd = crowdRoot.AddComponent<AmbientCrowd>();
            crowd.Configure(rigs.ToArray());
            Debug.Log($"[B2.5] AmbientCrowd built: 5 NPCs, totalTris={totalNpcTris} (<=4000), all distances >= 2.2m.");
        }

        private static int SpawnStandingBarNpc(
            string name, Transform parent, Vector3 pos, Quaternion rot, Material suitMat, Material cupMat,
            Mesh bodyM, Mesh headM, Mesh legM, Mesh cupM,
            float bodyPeriod, float bodyAmp, float headPeriod, float headAmp, float phase, List<AmbientCrowd.NpcRig> rigs)
        {
            ValidateNpcDistance(name, pos);
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = rot;

            int tris = 0;
            tris += AddStaticNpcPart("Leg_L", root.transform, legM, suitMat, new Vector3(-0.09f, 0f, 0f), Quaternion.identity);
            tris += AddStaticNpcPart("Leg_R", root.transform, legM, suitMat, new Vector3(0.09f, 0f, 0f), Quaternion.identity);

            GameObject bodyPivot = new GameObject("BodyPivot");
            bodyPivot.transform.SetParent(root.transform, false);
            bodyPivot.transform.localPosition = new Vector3(0f, 0.78f, 0f);
            tris += AddNpcPart("Body", bodyPivot.transform, bodyM, suitMat, Vector3.zero, Quaternion.identity);
            // 手举酒杯：世界高度 0.78 + 0.27 = 1.05m
            tris += AddNpcPart("HeldGlass", bodyPivot.transform, cupM, cupMat, new Vector3(0.12f, 0.27f, 0.36f), Quaternion.identity);

            GameObject headPivot = new GameObject("HeadPivot");
            headPivot.transform.SetParent(bodyPivot.transform, false);
            headPivot.transform.localPosition = new Vector3(0f, 0.58f, 0f);
            tris += AddNpcPart("Head", headPivot.transform, headM, suitMat, Vector3.zero, Quaternion.identity);

            ValidateNpcTris(name, tris);
            rigs.Add(new AmbientCrowd.NpcRig(bodyPivot.transform, headPivot.transform, bodyPeriod, bodyAmp, headPeriod, headAmp, phase));
            return tris;
        }

        private static int SpawnSeatedBgNpc(
            string name, Transform parent, Vector3 pos, Quaternion rot, Material suitMat, Material cardMat,
            Mesh bodyM, Mesh headM, Mesh sitLegM, Mesh cardM, bool holdCard, float phase, List<AmbientCrowd.NpcRig> rigs)
        {
            ValidateNpcDistance(name, pos);
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = rot;

            int tris = 0;
            tris += AddStaticNpcPart("Leg_L", root.transform, sitLegM, suitMat, new Vector3(-0.09f, 0f, 0.24f), Quaternion.identity);
            tris += AddStaticNpcPart("Leg_R", root.transform, sitLegM, suitMat, new Vector3(0.09f, 0f, 0.24f), Quaternion.identity);

            GameObject bodyPivot = new GameObject("BodyPivot");
            bodyPivot.transform.SetParent(root.transform, false);
            bodyPivot.transform.localPosition = new Vector3(0f, 0.44f, 0f);
            tris += AddNpcPart("Body", bodyPivot.transform, bodyM, suitMat, Vector3.zero, Quaternion.identity);
            if (holdCard)
            {
                tris += AddNpcPart("HeldCard", bodyPivot.transform, cardM, cardMat, new Vector3(0.11f, 0.36f, 0.34f), Quaternion.Euler(78f, -15f, 8f));
            }

            GameObject headPivot = new GameObject("HeadPivot");
            headPivot.transform.SetParent(bodyPivot.transform, false);
            headPivot.transform.localPosition = new Vector3(0f, 0.56f, 0f);
            tris += AddNpcPart("Head", headPivot.transform, headM, suitMat, Vector3.zero, Quaternion.identity);

            ValidateNpcTris(name, tris);
            rigs.Add(new AmbientCrowd.NpcRig(bodyPivot.transform, headPivot.transform, 5.2f, 1.2f, 5.8f, 3.2f, phase));
            return tris;
        }

        private static Mesh CombineNpcBody(string name, Mesh torso, Mesh arm, Vector3 lPos, Quaternion lRot, Vector3 rPos, Quaternion rRot)
        {
            CombineInstance[] ci =
            {
                new CombineInstance { mesh = torso, transform = Matrix4x4.identity },
                new CombineInstance { mesh = arm, transform = Matrix4x4.TRS(lPos, lRot, Vector3.one) },
                new CombineInstance { mesh = arm, transform = Matrix4x4.TRS(rPos, rRot, Vector3.one) }
            };
            Mesh combined = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            combined.CombineMeshes(ci, true, true);
            return B2TavernAssetKit.SaveMeshAsset(combined);
        }

        private static int AddStaticNpcPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot)
        {
            B2TavernFurnitureBuilder.AddStatic(name, parent, mesh, mat, pos, rot, false);
            return mesh.triangles.Length / 3;
        }

        private static void BuildMiniRoundTable(Transform parent, B2Materials m, Vector3 center)
        {
            GameObject root = new GameObject("BackgroundMiniTable");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = center;

            Mesh topM = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_MiniTableTop_1m", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.50f, 0f), new Vector2(0.50f, 0.045f), new Vector2(0f, 0.045f)
            }, 32));
            B2TavernFurnitureBuilder.ApplyTopPlanarUv(topM, 0.50f);
            Mesh rimM = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_MiniTableRim", new[]
            {
                new Vector2(0.495f, -0.004f), new Vector2(0.514f, 0.008f), new Vector2(0.514f, 0.042f), new Vector2(0.495f, 0.048f)
            }, 32));
            Mesh colM = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_MiniTableCol", new[]
            {
                new Vector2(0f, 0.22f), new Vector2(0.07f, 0.22f), new Vector2(0.055f, 0.45f), new Vector2(0.11f, 0.68f), new Vector2(0f, 0.68f)
            }, 18));
            Mesh legM = B2TavernAssetKit.SaveMeshAsset(TaperedTubeMeshBuilder.Build("B25_MiniTableLeg", 0.025f, 0.040f, 0.36f, 0f, 1, 10));

            B2TavernFurnitureBuilder.AddStatic("Top", root.transform, topM, m.Felt, new Vector3(0f, 0.68f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Rim", root.transform, rimM, m.Leather, new Vector3(0f, 0.68f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Col", root.transform, colM, m.Wood, Vector3.zero, Quaternion.identity, false);
            for (int i = 0; i < 3; i++)
            {
                Quaternion yr = Quaternion.Euler(0f, i * 120f + 15f, 0f);
                B2TavernFurnitureBuilder.AddStatic("Leg_" + i, root.transform, legM, m.Wood, yr * new Vector3(0f, 0f, 0.18f), yr * Quaternion.Euler(-22f, 0f, 0f), false);
            }

            // 6 张牌 + 1 摞筹码
            Mesh cardM = B2TavernFurnitureBuilder.SaveBox("B25_BgCard", new Vector3(0.062f, 0.002f, 0.088f), 0.0005f);
            Vector2[] cardPts = { new Vector2(-0.12f, 0.08f), new Vector2(-0.02f, 0.12f), new Vector2(0.09f, 0.05f), new Vector2(-0.06f, -0.08f), new Vector2(0.06f, -0.10f), new Vector2(0.16f, -0.02f) };
            for (int i = 0; i < cardPts.Length; i++)
            {
                B2TavernFurnitureBuilder.AddStatic("BgCard_" + i, root.transform, cardM, m.CardBox,
                    new Vector3(cardPts[i].x, 0.727f + i * 0.0008f, cardPts[i].y), Quaternion.Euler(0f, i * 37f, 0f), false);
            }

            Mesh chipM = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B2_PokerChip", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.0195f, 0f), new Vector2(0.0195f, 0.0034f), new Vector2(0f, 0.0034f)
            }, 14));
            for (int c = 0; c < 6; c++)
            {
                B2TavernFurnitureBuilder.AddStatic("BgChip_" + c, root.transform, chipM, m.Chips[c % 3],
                    new Vector3(-0.22f, 0.726f + c * 0.0034f, -0.06f), Quaternion.identity, false);
            }

            // 3 把简易圆凳供围坐 NPC 坐姿落位
            Mesh stoolTop = B2TavernAssetKit.SaveMeshAsset(LatheMeshBuilder.Build("B25_BgStoolTop", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.17f, 0f), new Vector2(0.17f, 0.04f), new Vector2(0f, 0.04f)
            }, 14));
            Vector3[] stoolOffs = { new Vector3(0.00f, 0f, 0.72f), new Vector3(0.70f, 0f, -0.05f), new Vector3(0.18f, 0f, -0.68f) };
            for (int s = 0; s < stoolOffs.Length; s++)
            {
                B2TavernFurnitureBuilder.AddStatic("BgStool_" + s, root.transform, stoolTop, m.Wood, stoolOffs[s] + new Vector3(0f, 0.40f, 0f), Quaternion.identity, false);
            }
        }

        private static void BuildFramedPoster(string name, Transform parent, Material artMat, Material frameMat, Vector3 pos, float tiltDeg)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);

            Mesh art = B2TavernFurnitureBuilder.SaveBox("B25_PosterArt", new Vector3(0.55f, 0.78f, 0.008f), 0.001f);
            Mesh fH = B2TavernFurnitureBuilder.SaveBox("B25_PosterFrameH", new Vector3(0.574f, 0.012f, 0.016f), 0.002f);
            Mesh fV = B2TavernFurnitureBuilder.SaveBox("B25_PosterFrameV", new Vector3(0.012f, 0.78f, 0.016f), 0.002f);
            B2TavernFurnitureBuilder.AddStatic("Art", root.transform, art, artMat, Vector3.zero, Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Frame_T", root.transform, fH, frameMat, new Vector3(0f, 0.396f, -0.003f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Frame_B", root.transform, fH, frameMat, new Vector3(0f, -0.396f, -0.003f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Frame_L", root.transform, fV, frameMat, new Vector3(-0.281f, 0f, -0.003f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Frame_R", root.transform, fV, frameMat, new Vector3(0.281f, 0f, -0.003f), Quaternion.identity, false);
        }

        private static void BuildRightWallFrame(string name, Transform parent, Material artMat, Material frameMat, Vector3 pos, float w, float h)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            Mesh art = B2TavernFurnitureBuilder.SaveBox("B25_FrameArt_" + name, new Vector3(0.008f, h, w), 0.001f);
            Mesh back = B2TavernFurnitureBuilder.SaveBox("B25_FrameBack_" + name, new Vector3(0.016f, h + 0.024f, w + 0.024f), 0.003f);
            B2TavernFurnitureBuilder.AddStatic("Back", root.transform, back, frameMat, new Vector3(0.004f, 0f, 0f), Quaternion.identity, false);
            B2TavernFurnitureBuilder.AddStatic("Art", root.transform, art, artMat, new Vector3(-0.004f, 0f, 0f), Quaternion.identity, false);
        }

        private static int AddNpcPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot)
        {
            B2TavernFurnitureBuilder.AddDynamic(name, parent, mesh, mat, pos, rot, false);
            return mesh.triangles.Length / 3;
        }

        private static void ValidateNpcDistance(string name, Vector3 pos)
        {
            float dist = new Vector2(pos.x, pos.z).magnitude;
            if (dist < 2.20f)
            {
                throw new InvalidOperationException($"[B2.5] NPC '{name}' distance {dist:F2}m violates >= 2.20m boundary!");
            }
        }

        private static void ValidateNpcTris(string name, int tris)
        {
            if (tris > 800)
            {
                throw new InvalidOperationException($"[B2.5] NPC '{name}' has {tris} tris, exceeding 800 limit!");
            }
        }
    }
}
