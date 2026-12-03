#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Game.Art.MeshKit
{
    /// <summary>旋转体程序化网格生成器：输入 2D 剖面（x=半径，y=高度），绕 Y 轴旋转生成带角度平滑法线的 32 位索引网格。</summary>
    public static class LatheMeshBuilder
    {
        private const float PoleRadiusEpsilon = 0.0001f;

        /// <summary>由 2D 剖面绕 Y 轴旋转生成旋转体网格（半径 ≤ 0 自动合并为极点）。</summary>
        public static Mesh Build(
            string name,
            IReadOnlyList<Vector2> profile,
            int segments = 24,
            bool closeBottom = false,
            bool closeTop = false,
            float smoothAngleDegrees = 60f)
        {
            if (profile == null || profile.Count < 2)
            {
                throw new ArgumentException("Lathe profile requires at least 2 points.", nameof(profile));
            }

            int segs = Mathf.Max(3, segments);
            List<Vector2> pts = BuildCleanProfile(profile, closeBottom, closeTop);
            float[] vCoords = ComputeProfileV(pts);

            List<Vector3> verts = new List<Vector3>(pts.Count * (segs + 1));
            List<Vector2> uvs = new List<Vector2>(pts.Count * (segs + 1));
            List<int> tris = new List<int>(pts.Count * segs * 6);

            int[] ringStart = new int[pts.Count];
            bool[] isPole = new bool[pts.Count];

            for (int r = 0; r < pts.Count; r++)
            {
                ringStart[r] = verts.Count;
                float radius = Mathf.Max(0f, pts[r].x);
                float y = pts[r].y;
                if (radius <= PoleRadiusEpsilon)
                {
                    isPole[r] = true;
                    verts.Add(new Vector3(0f, y, 0f));
                    uvs.Add(new Vector2(0.5f, vCoords[r]));
                }
                else
                {
                    isPole[r] = false;
                    for (int s = 0; s <= segs; s++)
                    {
                        float t = s / (float)segs;
                        float ang = t * Mathf.PI * 2f;
                        float cx = Mathf.Cos(ang) * radius;
                        float cz = Mathf.Sin(ang) * radius;
                        verts.Add(new Vector3(cx, y, cz));
                        uvs.Add(new Vector2(t, vCoords[r]));
                    }
                }
            }

            for (int r = 0; r < pts.Count - 1; r++)
            {
                bool p0 = isPole[r];
                bool p1 = isPole[r + 1];
                if (p0 && p1) continue;

                int r0 = ringStart[r];
                int r1 = ringStart[r + 1];

                if (p0)
                {
                    for (int s = 0; s < segs; s++)
                    {
                        tris.Add(r0);
                        tris.Add(r1 + s);
                        tris.Add(r1 + s + 1);
                    }
                }
                else if (p1)
                {
                    for (int s = 0; s < segs; s++)
                    {
                        tris.Add(r0 + s);
                        tris.Add(r1);
                        tris.Add(r0 + s + 1);
                    }
                }
                else
                {
                    for (int s = 0; s < segs; s++)
                    {
                        int a = r0 + s;
                        int b = r0 + s + 1;
                        int c = r1 + s;
                        int d = r1 + s + 1;
                        tris.Add(a);
                        tris.Add(c);
                        tris.Add(d);
                        tris.Add(a);
                        tris.Add(d);
                        tris.Add(b);
                    }
                }
            }

            Mesh mesh = new Mesh
            {
                name = name,
                indexFormat = IndexFormat.UInt32
            };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            SmoothNormalsByAngle(mesh, smoothAngleDegrees);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>按法线夹角阈值平滑共享位置的顶点法线（供 MeshKit 内部共用）。</summary>
        public static void SmoothNormalsByAngle(Mesh mesh, float smoothAngleDegrees)
        {
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            int vertCount = verts.Length;
            if (vertCount == 0 || tris.Length < 3) return;

            // 先按三角形几何法线构建每个顶点的原始贡献，保留硬边并消除缝隙
            Vector3[] rawNormals = mesh.normals;
            if (rawNormals == null || rawNormals.Length != vertCount)
            {
                mesh.RecalculateNormals();
                rawNormals = mesh.normals;
            }

            float cosThreshold = Mathf.Cos(Mathf.Clamp(smoothAngleDegrees, 0f, 180f) * Mathf.Deg2Rad);
            Dictionary<Vector3Int, List<int>> groups = new Dictionary<Vector3Int, List<int>>(vertCount);
            for (int i = 0; i < vertCount; i++)
            {
                Vector3 v = verts[i];
                Vector3Int key = new Vector3Int(
                    Mathf.RoundToInt(v.x * 10000f),
                    Mathf.RoundToInt(v.y * 10000f),
                    Mathf.RoundToInt(v.z * 10000f));
                if (!groups.TryGetValue(key, out List<int>? list))
                {
                    list = new List<int>(4);
                    groups[key] = list;
                }

                list.Add(i);
            }

            Vector3[] smoothed = new Vector3[vertCount];
            foreach (KeyValuePair<Vector3Int, List<int>> kv in groups)
            {
                List<int> idxs = kv.Value;
                for (int a = 0; a < idxs.Count; a++)
                {
                    int ia = idxs[a];
                    Vector3 na = rawNormals[ia];
                    Vector3 sum = Vector3.zero;
                    for (int b = 0; b < idxs.Count; b++)
                    {
                        Vector3 nb = rawNormals[idxs[b]];
                        if (Vector3.Dot(na, nb) >= cosThreshold)
                        {
                            sum += nb;
                        }
                    }

                    smoothed[ia] = sum.sqrMagnitude > 1e-8f ? sum.normalized : na;
                }
            }

            mesh.normals = smoothed;
        }

        /// <summary>为目标物件挂接简化 BoxCollider 近似碰撞体（禁止 MeshCollider）。</summary>
        public static BoxCollider AttachBoxCollider(GameObject target, Mesh mesh)
        {
            BoxCollider col = target.GetComponent<BoxCollider>();
            if (col == null) col = target.AddComponent<BoxCollider>();
            col.center = mesh.bounds.center;
            col.size = mesh.bounds.size;
            return col;
        }

        private static List<Vector2> BuildCleanProfile(IReadOnlyList<Vector2> profile, bool closeBottom, bool closeTop)
        {
            List<Vector2> list = new List<Vector2>(profile.Count + 2);
            if (closeBottom && profile[0].x > PoleRadiusEpsilon)
            {
                list.Add(new Vector2(0f, profile[0].y));
            }

            for (int i = 0; i < profile.Count; i++)
            {
                list.Add(profile[i]);
            }

            if (closeTop && profile[profile.Count - 1].x > PoleRadiusEpsilon)
            {
                list.Add(new Vector2(0f, profile[profile.Count - 1].y));
            }

            return list;
        }

        private static float[] ComputeProfileV(List<Vector2> pts)
        {
            float[] v = new float[pts.Count];
            float total = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                total += Vector2.Distance(pts[i - 1], pts[i]);
                v[i] = total;
            }

            if (total > 1e-5f)
            {
                for (int i = 0; i < v.Length; i++) v[i] /= total;
            }

            return v;
        }
    }
}
