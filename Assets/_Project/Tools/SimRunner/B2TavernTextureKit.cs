#nullable enable

using System.IO;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tools
{
    /// <summary>B2.5 程序化环境贴图生成与材质载体：木地板、0.21m 砖墙、深木吊顶、海报、挂钟、飞镖盘与做旧地毯。</summary>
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
                bool isRowSeam = rowLocal < 0.042f || rowLocal > 0.958f;
                float stagger = (row % 2 == 0) ? 0f : (0.09f / 1.44f);
                for (int x = 0; x < s; x++)
                {
                    float u = (x / (float)s + stagger) % 1f;
                    bool isEndSeam = u < 0.006f || u > 0.994f;
                    float grain = Mathf.Sin((v * 115f + Mathf.Sin(u * 10f + row * 1.7f) * 0.6f)) * 0.5f + 0.5f;
                    float fine = Mathf.PerlinNoise(x * 0.06f, y * 0.015f + row * 5.3f);
                    float tone = 0.80f + ((row * 37) % 9) * 0.032f + (grain - 0.5f) * 0.14f + (fine - 0.5f) * 0.08f;
                    float seamMul = (isRowSeam || isEndSeam) ? 0.30f : 1f;
                    Color c = new Color(0.42f * tone * seamMul, 0.25f * tone * seamMul, 0.13f * tone * seamMul, 1f);
                    alb[y * s + x] = c;
                    h[y * s + x] = (isRowSeam || isEndSeam) ? 0.10f : (0.60f + grain * 0.24f);
                }
            }

            SavePng(envDir + "/FloorPlank.png", alb, s);
            SaveNormalPng(envDir + "/FloorPlank_Normal.png", h, s, 1.35f);
        }

        /// <summary>生成 0.21m × 0.065m 砖墙贴图及法线图（512×512 对应 0.42m × 0.39m，2 列 6 行，8mm 清晰砖缝）。</summary>
        public static void GenerateBrickWallTextures(string envDir)
        {
            const int s = 512;
            const int rows = 6;
            const int cols = 2;
            float hMortarFrac = (0.008f / 0.065f) * 0.5f;
            float vMortarFrac = (0.008f / 0.210f) * 0.5f;
            float[] h = new float[s * s];
            Color32[] alb = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float v = y / (float)s;
                int r = Mathf.Min(rows - 1, (int)(v * rows));
                float rv = (v * rows) - r;
                bool hMortar = rv < hMortarFrac || rv > 1f - hMortarFrac;
                float shift = (r % 2 == 1) ? 0.5f : 0f;
                for (int x = 0; x < s; x++)
                {
                    float u = (x / (float)s * cols + shift) % cols;
                    int cIdx = Mathf.Min(cols - 1, (int)u);
                    float cu = u - cIdx;
                    bool vMortar = cu < vMortarFrac || cu > 1f - vMortarFrac;
                    float noise = Mathf.PerlinNoise(x * 0.055f + r * 3.1f, y * 0.055f + cIdx * 7.3f);
                    float grime = 0.80f + Mathf.PerlinNoise(x * 0.018f, y * 0.018f) * 0.24f;
                    if (hMortar || vMortar)
                    {
                        float m = 0.26f + noise * 0.07f;
                        alb[y * s + x] = new Color(m * 1.04f, m * 0.96f, m * 0.88f, 1f);
                        h[y * s + x] = 0.12f + noise * 0.06f;
                    }
                    else
                    {
                        float tint = 0.82f + (((r * 7 + cIdx * 13) % 5) * 0.06f);
                        Color b = new Color(0.40f * tint * grime, 0.19f * tint * grime, 0.13f * tint * grime, 1f);
                        alb[y * s + x] = b * (0.88f + noise * 0.22f);
                        h[y * s + x] = 0.74f + noise * 0.22f;
                    }
                }
            }

            SavePng(envDir + "/WallBrick.png", alb, s);
            SaveNormalPng(envDir + "/WallBrick_Normal.png", h, s, 2.3f);
        }

        /// <summary>生成深木薄板吊顶贴图及法线（512×512 对应 1.80m × 1.80m，2 条 0.90m 宽条板，6mm 接缝）。</summary>
        public static void GenerateCeilingPlankTextures(string envDir)
        {
            const int s = 512;
            const int strips = 2;
            float seamFrac = (0.006f / 0.90f) * 0.5f;
            float[] h = new float[s * s];
            Color32[] alb = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float v = y / (float)s;
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s;
                    int strip = Mathf.Min(strips - 1, (int)(u * strips));
                    float su = (u * strips) - strip;
                    bool seam = su < seamFrac || su > 1f - seamFrac;
                    float grain = Mathf.Sin(u * 90f + Mathf.Sin(v * 8f) * 0.5f) * 0.5f + 0.5f;
                    float tone = (0.85f + strip * 0.06f + (grain - 0.5f) * 0.12f) * (seam ? 0.28f : 1f);
                    alb[y * s + x] = new Color(0.24f * tone, 0.16f * tone, 0.11f * tone, 1f);
                    h[y * s + x] = seam ? 0.10f : (0.64f + grain * 0.18f);
                }
            }

            SavePng(envDir + "/CeilingPlank.png", alb, s);
            SaveNormalPng(envDir + "/CeilingPlank_Normal.png", h, s, 1.2f);
        }

        /// <summary>生成做旧海报贴图（4 色块 + 抽象文字排版线条，整体明度 -15%）。</summary>
        public static void GeneratePosterTexture(string path, Color c1, Color c2, Color c3, Color c4, int seed)
        {
            const int s = 256;
            Color32[] px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float v = y / (float)s;
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s;
                    Color baseCol;
                    if (v > 0.78f) baseCol = c1;
                    else if (v > 0.34f && u < 0.58f) baseCol = c2;
                    else if (v > 0.34f) baseCol = c3;
                    else baseCol = c4;

                    // 抽象排版文字行（标题横条 + 下方三行正文横条）
                    bool titleBar = v > 0.84f && v < 0.91f && u > 0.12f && u < 0.88f && ((int)(u * 18) % 5 != 0);
                    bool bodyBar = v > 0.08f && v < 0.28f && u > 0.10f && u < 0.86f
                                   && (((int)(v * 42) % 3) == 1) && (((int)(u * 26 + (int)(v * 42)) % 7) != 0);
                    bool emblem = Mathf.Abs(u - 0.32f) < 0.12f && Mathf.Abs(v - 0.56f) < 0.12f;
                    if (titleBar || bodyBar) baseCol = Color.Lerp(baseCol, new Color(0.14f, 0.11f, 0.09f), 0.72f);
                    else if (emblem) baseCol = Color.Lerp(baseCol, c1, 0.65f);

                    float stain = 0.90f + Mathf.PerlinNoise(u * 6f + seed, v * 6f + seed) * 0.16f;
                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float vig = Mathf.Clamp01(edge / 0.08f) * 0.18f + 0.82f;
                    px[y * s + x] = baseCol * (0.85f * stain * vig);
                }
            }

            SavePng(path, px, s);
        }

        /// <summary>生成挂钟表盘贴图（256×256 米黄做旧表盘 + 12 刻度 + 时分针）。</summary>
        public static void GenerateWallClockTexture(string path)
        {
            const int s = 256;
            Color32[] px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x / (float)s - 0.5f) * 2f;
                    float dy = (y / (float)s - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    Color c = new Color(0.76f, 0.68f, 0.54f) * (1f - r * 0.18f);
                    if (r > 0.88f) c = new Color(0.18f, 0.12f, 0.08f);
                    else if (r > 0.72f && r < 0.84f && Mathf.Abs(Mathf.Sin(ang * 6f)) < 0.12f) c = new Color(0.12f, 0.10f, 0.09f);
                    // 时针指向 10 点，分针指向 2 点
                    bool hourHand = r < 0.48f && Mathf.Abs(dx * 0.5f + dy * 0.866f) < 0.035f && (dx < 0.05f && dy > -0.05f);
                    bool minHand = r < 0.68f && Mathf.Abs(dx * 0.5f - dy * 0.866f) < 0.025f && (dx > -0.05f && dy > -0.05f);
                    if (hourHand || minHand || r < 0.06f) c = new Color(0.10f, 0.08f, 0.07f);
                    px[y * s + x] = c;
                }
            }

            SavePng(path, px, s);
        }

        /// <summary>生成飞镖靶盘贴图（256×256 同心圆 + 20 扇区红绿黑米色）。</summary>
        public static void GenerateDartboardTexture(string path)
        {
            const int s = 256;
            Color32[] px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x / (float)s - 0.5f) * 2f;
                    float dy = (y / (float)s - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx) + Mathf.PI;
                    int sector = (int)(ang / (Mathf.PI * 2f) * 20f) % 20;
                    bool even = (sector % 2) == 0;
                    Color c;
                    if (r < 0.07f) c = new Color(0.68f, 0.12f, 0.10f);
                    else if (r < 0.15f) c = new Color(0.12f, 0.42f, 0.18f);
                    else if (r > 0.84f) c = new Color(0.10f, 0.10f, 0.10f);
                    else if ((r > 0.46f && r < 0.53f) || (r > 0.77f && r < 0.84f))
                        c = even ? new Color(0.66f, 0.13f, 0.11f) : new Color(0.12f, 0.40f, 0.18f);
                    else
                        c = even ? new Color(0.12f, 0.12f, 0.12f) : new Color(0.76f, 0.68f, 0.52f);
                    px[y * s + x] = c;
                }
            }

            SavePng(path, px, s);
        }

        /// <summary>生成深红 #3A1216 做旧地毯贴图与法线（含 0.02m 收边装饰带）。</summary>
        public static void GenerateRugTextures(string envDir)
        {
            const int s = 512;
            Color baseRed = new Color(0.227f, 0.071f, 0.086f);
            Color borderGold = new Color(0.32f, 0.18f, 0.10f);
            Color32[] px = new Color32[s * s];
            float[] h = new float[s * s];
            for (int y = 0; y < s; y++)
            {
                float v = y / (float)s;
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s;
                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float weave = (((x + y) % 2 == 0) ? 0.94f : 1.06f) * (0.88f + Mathf.PerlinNoise(u * 14f, v * 14f) * 0.20f);
                    Color c = baseRed;
                    if (edge < 0.012f) c = new Color(0.14f, 0.05f, 0.06f);
                    else if (edge > 0.028f && edge < 0.044f) c = borderGold;
                    px[y * s + x] = c * weave;
                    h[y * s + x] = 0.5f + ((x + y) % 2) * 0.18f;
                }
            }

            SavePng(envDir + "/RugCarpet.png", px, s);
            SaveNormalPng(envDir + "/RugCarpet_Normal.png", h, s, 0.8f);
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

    /// <summary>B2.5 共享材质集合。</summary>
    public sealed class B2Materials
    {
        public Material Wood { get; }
        public Material Floor { get; }
        public Material Ceiling { get; }
        public Material Felt { get; }
        public Material Leather { get; }
        public Material Wall { get; }
        public Material Brass { get; }
        public Material Steel { get; }
        public Material WroughtIron { get; }
        public Material LampShade { get; }
        public Material BulbEmissive { get; }
        public Material LightStripEmissive { get; }
        public Material CandleEmissive { get; }
        public Material Ashtray { get; }
        public Material CardBox { get; }
        public Material Glass { get; }
        public Material WhiskeyLiquid { get; }
        public Material Rug { get; }
        public Material[] Bottles { get; }
        public Material[] Chips { get; }
        public Material PosterA { get; }
        public Material PosterB { get; }
        public Material DoorSign { get; }
        public Material ClockFace { get; }
        public Material Dartboard { get; }
        public Material[] NpcSuits { get; }

        public B2Materials(
            Material wood, Material floor, Material ceiling, Material felt, Material leather, Material wall,
            Material brass, Material steel, Material wroughtIron, Material lampShade, Material bulbEmissive,
            Material lightStripEmissive, Material candleEmissive, Material ashtray, Material cardBox,
            Material glass, Material whiskeyLiquid, Material rug, Material[] bottles, Material[] chips,
            Material posterA, Material posterB, Material doorSign, Material clockFace, Material dartboard,
            Material[] npcSuits)
        {
            Wood = wood; Floor = floor; Ceiling = ceiling; Felt = felt; Leather = leather; Wall = wall;
            Brass = brass; Steel = steel; WroughtIron = wroughtIron; LampShade = lampShade;
            BulbEmissive = bulbEmissive; LightStripEmissive = lightStripEmissive; CandleEmissive = candleEmissive;
            Ashtray = ashtray; CardBox = cardBox; Glass = glass; WhiskeyLiquid = whiskeyLiquid; Rug = rug;
            Bottles = bottles; Chips = chips; PosterA = posterA; PosterB = posterB; DoorSign = doorSign;
            ClockFace = clockFace; Dartboard = dartboard; NpcSuits = npcSuits;
        }
    }
}
