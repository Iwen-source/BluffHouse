#nullable enable

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Game.Art.MeshKit
{
    /// <summary>锥形管程序化网格生成器：支持起止半径线性锥变与 0–3 段平滑弯曲，用于桌腿、椅腿、肢体与栏杆。</summary>
    public static class TaperedTubeMeshBuilder
    {
        /// <summary>沿 +Y 方向生成锥形管网格（bendSegments 支持 0–3 段，32 位索引 + 角度平滑法线）。</summary>
        public static Mesh Build(
            string name,
            float startRadius,
            float endRadius,
            float length,
            float bendAngleDegrees = 0f,
            int bendSegments = 1,
            int radialSegments = 16,
            bool capEnds = true,
            float smoothAngleDegrees = 60f)
        {
            float r0 = Mathf.Max(0.0005f, startRadius);
            float r1 = Mathf.Max(0.0005f, endRadius);
            float len = Mathf.Max(0.002f, length);
            int rings = Mathf.Clamp(bendSegments, 0, 3) + 1;
            if (rings < 2) rings = 2;
            int radSegs = Mathf.Max(6, radialSegments);

            Vector3[] centers = new Vector3[rings];
            Quaternion[] frames = new Quaternion[rings];
            float totalRad = bendAngleDegrees * Mathf.Deg2Rad;
            bool hasBend = Mathf.Abs(totalRad) > 0.001f;

            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                if (!hasBend)
                {
                    centers[i] = new Vector3(0f, t * len, 0f);
                    frames[i] = Quaternion.identity;
                }
                else
                {
                    float arcRadius = len / totalRad;
                    float theta = t * totalRad;
                    float y = Mathf.Sin(theta) * arcRadius;
                    float z = (1f - Mathf.Cos(theta)) * arcRadius;
                    centers[i] = new Vector3(0f, y, z);
                    frames[i] = Quaternion.Euler(theta * Mathf.Rad2Deg, 0f, 0f);
                }
            }

            List<Vector3> verts = new List<Vector3>(rings * (radSegs + 1) + 2);
            List<Vector2> uvs = new List<Vector2>(rings * (radSegs + 1) + 2);
            List<int> tris = new List<int>(rings * radSegs * 6);

            int stride = radSegs + 1;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                float radius = Mathf.Lerp(r0, r1, t);
                Vector3 center = centers[i];
                Quaternion rot = frames[i];
                for (int s = 0; s <= radSegs; s++)
                {
                    float u = s / (float)radSegs;
                    float ang = u * Mathf.PI * 2f;
                    Vector3 local = new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                    verts.Add(center + (rot * local));
                    uvs.Add(new Vector2(u, t));
                }
            }

            for (int i = 0; i < rings - 1; i++)
            {
                int rowA = i * stride;
                int rowB = (i + 1) * stride;
                for (int s = 0; s < radSegs; s++)
                {
                    int a = rowA + s;
                    int b = rowA + s + 1;
                    int c = rowB + s;
                    int d = rowB + s + 1;
                    tris.Add(a);
                    tris.Add(c);
                    tris.Add(d);
                    tris.Add(a);
                    tris.Add(d);
                    tris.Add(b);
                }
            }

            if (capEnds)
            {
                AddCap(verts, uvs, tris, centers[0], frames[0], r0, radSegs, flip: true);
                AddCap(verts, uvs, tris, centers[rings - 1], frames[rings - 1], r1, radSegs, flip: false);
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
            LatheMeshBuilder.SmoothNormalsByAngle(mesh, smoothAngleDegrees);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>为锥形管挂接简化 BoxCollider（禁止 MeshCollider）。</summary>
        public static BoxCollider AttachBoxCollider(GameObject target, Mesh mesh) => LatheMeshBuilder.AttachBoxCollider(target, mesh);

        private static void AddCap(
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 center,
            Quaternion rot,
            float radius,
            int radSegs,
            bool flip)
        {
            int centerIdx = verts.Count;
            verts.Add(center);
            uvs.Add(new Vector2(0.5f, 0.5f));

            int ringStart = verts.Count;
            for (int s = 0; s <= radSegs; s++)
            {
                float ang = (s / (float)radSegs) * Mathf.PI * 2f;
                float cx = Mathf.Cos(ang);
                float cz = Mathf.Sin(ang);
                verts.Add(center + (rot * new Vector3(cx * radius, 0f, cz * radius)));
                uvs.Add(new Vector2(0.5f + cx * 0.5f, 0.5f + cz * 0.5f));
            }

            for (int s = 0; s < radSegs; s++)
            {
                if (flip)
                {
                    tris.Add(centerIdx);
                    tris.Add(ringStart + s);
                    tris.Add(ringStart + s + 1);
                }
                else
                {
                    tris.Add(centerIdx);
                    tris.Add(ringStart + s + 1);
                    tris.Add(ringStart + s);
                }
            }
        }
    }
}
