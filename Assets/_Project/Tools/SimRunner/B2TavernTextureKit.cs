#nullable enable

using System.IO;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>B2 程序化环境贴图生成与材质载体：生成宽板木地板（0.18m / 0.09m 错缝）与 0.45m 砖墙（8mm 缝）贴图及法线。</summary>
    public static class B2TavernTextureKit
    {
        /// <summary>生成宽板木地板贴图及法线图（512×512 对应 1.44m × 1.44m，8 条 0.18m 木板，相邻行错缝 0.09m）。</summary>
        public static void GenerateWidePlankFloorTextures(string envDir)
        {
            const int s = 512;
            const int plankCount = 8;
            float[] h = new float[s * s];
            Color32[] alb = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float v = y / (float)s;
                int row = Mathf.Min(plankCount - 1, (int)(v * plankCount));
                float rowLocal = (v * plankCount) - row;
                bool isRowSeam = rowLocal < 0.035f || rowLocal > 0.965f;
                float stagger = (row % 2 == 0) ? 0f : (0.09f / 1.44f);
                for (int x = 0; x < s; x++)
                {
                    float u = (x / (float)s + stagger) % 1f;
                    bool isEndSeam = u < 0.008f || u > 0.992f || Mathf.Abs(u - 0.5f) < 0.006f;
                    float grain = Mathf.Sin((v * 95f + Mathf.Sin(u * 12f + row) * 0.4f)) * 0.5f + 0.5f;
                    float tone = 0.84f + ((row * 37) % 11) * 0.018f + (grain - 0.5f) * 0.10f;
                    float seamMul = (isRowSeam || isEndSeam) ? 0.38f : 1f;
                    Color c = new Color(0.32f * tone * seamMul, 0.21f * tone * seamMul, 0.14f * tone * seamMul, 1f);
                    alb[y * s + x] = c;
                    h[y * s + x] = (isRowSeam || isEndSeam) ? 0.12f : (0.62f + grain * 0.22f);
                }
            }

            SavePng(envDir + "/FloorPlank.png", alb, s);
            SaveNormalPng(envDir + "/FloorPlank_Normal.png", h, s, 1.35f);
        }

        /// <summary>生成砖墙贴图及法线图（512×512 对应 0.45m × 0.45m，8mm 砖缝 + 轻微酒馆污渍）。</summary>
        public static void GenerateBrickWallTextures(string envDir)
        {
            const int s = 512;
            const int rows = 4;
            const int cols = 2;
            float mortar = 0.008f / 0.45f;
            float[] h = new float[s * s];
            Color32[] alb = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float v = y / (float)s;
                int r = Mathf.Min(rows - 1, (int)(v * rows));
                float rv = (v * rows) - r;
                bool hMortar = rv < mortar * rows || rv > 1f - mortar * rows;
                float shift = (r % 2 == 1) ? 0.5f : 0f;
                for (int x = 0; x < s; x++)
                {
                    float u = (x / (float)s * cols + shift) % cols;
                    int cIdx = Mathf.Min(cols - 1, (int)u);
                    float cu = u - cIdx;
                    bool vMortar = cu < mortar * cols || cu > 1f - mortar * cols;
                    float noise = Mathf.PerlinNoise(x * 0.045f + r * 3.1f, y * 0.045f + cIdx * 7.3f);
                    float grime = 0.82f + Mathf.PerlinNoise(x * 0.015f, y * 0.015f) * 0.22f;
                    if (hMortar || vMortar)
                    {
                        float m = 0.22f + noise * 0.06f;
                        alb[y * s + x] = new Color(m * 1.05f, m * 0.96f, m * 0.88f, 1f);
                        h[y * s + x] = 0.15f + noise * 0.08f;
                    }
                    else
                    {
                        float tint = 0.86f + (((r * 7 + cIdx * 13) % 5) * 0.045f);
                        Color b = new Color(0.42f * tint * grime, 0.21f * tint * grime, 0.15f * tint * grime, 1f);
                        alb[y * s + x] = b * (0.90f + noise * 0.20f);
                        h[y * s + x] = 0.72f + noise * 0.24f;
                    }
                }
            }

            SavePng(envDir + "/WallBrick.png", alb, s);
            SaveNormalPng(envDir + "/WallBrick_Normal.png", h, s, 2.2f);
        }

        /// <summary>将指定路径贴图导入器配置为法线贴图。</summary>
        public static void ConfigureNormalImporter(string path)
        {
            TextureImporter? imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = TextureImporterType.NormalMap;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = 512;
            imp.SaveAndReimport();
        }

        private static void SavePng(string path, Color32[] pixels, int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void SaveNormalPng(string path, float[] hMap, int size, float strength)
        {
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float dx = (hMap[yp * size + xp] + 2f * hMap[y * size + xp] + hMap[ym * size + xp]
                              - hMap[yp * size + xm] - 2f * hMap[y * size + xm] - hMap[ym * size + xm]) * strength;
                    float dy = (hMap[yp * size + xm] + 2f * hMap[yp * size + x] + hMap[yp * size + xp]
                              - hMap[ym * size + xm] - 2f * hMap[ym * size + x] - hMap[ym * size + xp]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * size + x] = new Color32(
                        (byte)Mathf.Clamp((n.x * 0.5f + 0.5f) * 255f, 0f, 255f),
                        (byte)Mathf.Clamp((n.y * 0.5f + 0.5f) * 255f, 0f, 255f),
                        (byte)Mathf.Clamp((n.z * 0.5f + 0.5f) * 255f, 0f, 255f), 255);
                }
            }

            SavePng(path, px, size);
        }
    }

    /// <summary>B2 共享材质集合。</summary>
    public sealed class B2Materials
    {
        public Material Wood { get; }
        public Material Floor { get; }
        public Material Felt { get; }
        public Material Leather { get; }
        public Material Wall { get; }
        public Material Brass { get; }
        public Material Steel { get; }
        public Material LampShade { get; }
        public Material Neon { get; }
        public Material Ashtray { get; }
        public Material CardBox { get; }
        public Material Glass { get; }
        public Material WhiskeyLiquid { get; }
        public Material[] Bottles { get; }
        public Material[] Chips { get; }
        public Material PosterA { get; }
        public Material PosterB { get; }
        public Material DoorSign { get; }

        public B2Materials(
            Material wood, Material floor, Material felt, Material leather, Material wall, Material brass,
            Material steel, Material lampShade, Material neon, Material ashtray, Material cardBox,
            Material glass, Material whiskeyLiquid, Material[] bottles, Material[] chips,
            Material posterA, Material posterB, Material doorSign)
        {
            Wood = wood; Floor = floor; Felt = felt; Leather = leather; Wall = wall; Brass = brass;
            Steel = steel; LampShade = lampShade; Neon = neon; Ashtray = ashtray; CardBox = cardBox;
            Glass = glass; WhiskeyLiquid = whiskeyLiquid; Bottles = bottles; Chips = chips;
            PosterA = posterA; PosterB = posterB; DoorSign = doorSign;
        }
    }
}
