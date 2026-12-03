#nullable enable

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Game.Art.MeshKit
{
    /// <summary>倒角立方体程序化网格生成器：采用 24 顶点倒角拓扑替代硬边 Cube，支持按米平铺 UV 与角度平滑法线。</summary>
    public static class RoundedBoxMeshBuilder
    {
        /// <summary>按尺寸与倒角半径生成 24 顶点法倒角立方体（32 位索引 + 角度平滑法线）。</summary>
        public static Mesh Build(
            string name,
            Vector3 size,
            float bevel = 0.006f,
            float uvMetersPerTile = 0f,
            float smoothAngleDegrees = 60f)
        {
            float hx = Mathf.Max(0.001f, size.x * 0.5f);
            float hy = Mathf.Max(0.001f, size.y * 0.5f);
            float hz = Mathf.Max(0.001f, size.z * 0.5f);
            float maxBevel = Mathf.Min(hx, Mathf.Min(hy, hz)) * 0.45f;
            float b = Mathf.Clamp(bevel, 0.0005f, maxBevel);
            float ix = hx - b;
            float iy = hy - b;
            float iz = hz - b;

            // 24 个倒角基础顶点（6 个面 × 4 角）
            Vector3[] p = new Vector3[24];
            // 0..3: +X 面 (bl, br, tr, tl) 沿 +Z->-Z, -Y->+Y
            p[0] = new Vector3(hx, -iy, iz);
            p[1] = new Vector3(hx, -iy, -iz);
            p[2] = new Vector3(hx, iy, -iz);
            p[3] = new Vector3(hx, iy, iz);
            // 4..7: -X 面
            p[4] = new Vector3(-hx, -iy, -iz);
            p[5] = new Vector3(-hx, -iy, iz);
            p[6] = new Vector3(-hx, iy, iz);
            p[7] = new Vector3(-hx, iy, -iz);
            // 8..11: +Y 面
            p[8] = new Vector3(-ix, hy, -iz);
            p[9] = new Vector3(-ix, hy, iz);
            p[10] = new Vector3(ix, hy, iz);
            p[11] = new Vector3(ix, hy, -iz);
            // 12..15: -Y 面
            p[12] = new Vector3(-ix, -hy, iz);
            p[13] = new Vector3(-ix, -hy, -iz);
            p[14] = new Vector3(ix, -hy, -iz);
            p[15] = new Vector3(ix, -hy, iz);
            // 16..19: +Z 面
            p[16] = new Vector3(-ix, -iy, hz);
            p[17] = new Vector3(ix, -iy, hz);
            p[18] = new Vector3(ix, iy, hz);
            p[19] = new Vector3(-ix, iy, hz);
            // 20..23: -Z 面
            p[20] = new Vector3(ix, -iy, -hz);
            p[21] = new Vector3(-ix, -iy, -hz);
            p[22] = new Vector3(-ix, iy, -hz);
            p[23] = new Vector3(ix, iy, -hz);

            List<Vector3> verts = new List<Vector3>(132);
            List<Vector2> uvs = new List<Vector2>(132);
            List<int> tris = new List<int>(132);

            // 6 个主平面
            AddQuad(verts, uvs, tris, p[0], p[1], p[2], p[3], Vector3.right, size, uvMetersPerTile);
            AddQuad(verts, uvs, tris, p[4], p[5], p[6], p[7], Vector3.left, size, uvMetersPerTile);
            AddQuad(verts, uvs, tris, p[8], p[9], p[10], p[11], Vector3.up, size, uvMetersPerTile);
            AddQuad(verts, uvs, tris, p[12], p[13], p[14], p[15], Vector3.down, size, uvMetersPerTile);
            AddQuad(verts, uvs, tris, p[16], p[17], p[18], p[19], Vector3.forward, size, uvMetersPerTile);
            AddQuad(verts, uvs, tris, p[20], p[21], p[22], p[23], Vector3.back, size, uvMetersPerTile);

            // 12 条倒角棱边（4 顶边 + 4 底边 + 4 竖边）
            AddQuadAuto(verts, uvs, tris, p[3], p[2], p[11], p[10], size, uvMetersPerTile); // +X/+Y
            AddQuadAuto(verts, uvs, tris, p[7], p[6], p[9], p[8], size, uvMetersPerTile);   // -X/+Y
            AddQuadAuto(verts, uvs, tris, p[19], p[18], p[10], p[9], size, uvMetersPerTile);// +Z/+Y
            AddQuadAuto(verts, uvs, tris, p[23], p[22], p[8], p[11], size, uvMetersPerTile);// -Z/+Y

            AddQuadAuto(verts, uvs, tris, p[1], p[0], p[15], p[14], size, uvMetersPerTile); // +X/-Y
            AddQuadAuto(verts, uvs, tris, p[5], p[4], p[13], p[12], size, uvMetersPerTile); // -X/-Y
            AddQuadAuto(verts, uvs, tris, p[17], p[16], p[12], p[15], size, uvMetersPerTile);// +Z/-Y
            AddQuadAuto(verts, uvs, tris, p[21], p[20], p[14], p[13], size, uvMetersPerTile);// -Z/-Y

            AddQuadAuto(verts, uvs, tris, p[17], p[0], p[3], p[18], size, uvMetersPerTile);  // +X/+Z
            AddQuadAuto(verts, uvs, tris, p[1], p[20], p[23], p[2], size, uvMetersPerTile);  // +X/-Z
            AddQuadAuto(verts, uvs, tris, p[5], p[16], p[19], p[6], size, uvMetersPerTile);  // -X/+Z
            AddQuadAuto(verts, uvs, tris, p[21], p[4], p[7], p[22], size, uvMetersPerTile);  // -X/-Z

            // 8 个倒角顶角三角面
            AddTriAuto(verts, uvs, tris, p[18], p[3], p[10], size, uvMetersPerTile);  // +X +Y +Z
            AddTriAuto(verts, uvs, tris, p[2], p[23], p[11], size, uvMetersPerTile);  // +X +Y -Z
            AddTriAuto(verts, uvs, tris, p[6], p[19], p[9], size, uvMetersPerTile);   // -X +Y +Z
            AddTriAuto(verts, uvs, tris, p[22], p[7], p[8], size, uvMetersPerTile);   // -X +Y -Z

            AddTriAuto(verts, uvs, tris, p[0], p[17], p[15], size, uvMetersPerTile);  // +X -Y +Z
            AddTriAuto(verts, uvs, tris, p[20], p[1], p[14], size, uvMetersPerTile);  // +X -Y -Z
            AddTriAuto(verts, uvs, tris, p[16], p[5], p[12], size, uvMetersPerTile);  // -X -Y +Z
            AddTriAuto(verts, uvs, tris, p[4], p[21], p[13], size, uvMetersPerTile);  // -X -Y -Z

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

        /// <summary>为倒角立方体挂接简化 BoxCollider（禁止 MeshCollider）。</summary>
        public static BoxCollider AttachBoxCollider(GameObject target, Mesh mesh) => LatheMeshBuilder.AttachBoxCollider(target, mesh);

        private static void AddQuad(
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Vector3 expectedNormal,
            Vector3 size,
            float metersPerTile)
        {
            Vector3 calc = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(calc, expectedNormal) < 0f)
            {
                Vector3 tmp = b;
                b = d;
                d = tmp;
            }

            int idx = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            verts.Add(d);

            uvs.Add(ProjectBoxUv(a, expectedNormal, size, metersPerTile));
            uvs.Add(ProjectBoxUv(b, expectedNormal, size, metersPerTile));
            uvs.Add(ProjectBoxUv(c, expectedNormal, size, metersPerTile));
            uvs.Add(ProjectBoxUv(d, expectedNormal, size, metersPerTile));

            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
            tris.Add(idx);
            tris.Add(idx + 2);
            tris.Add(idx + 3);
        }

        private static void AddQuadAuto(
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Vector3 size,
            float metersPerTile)
        {
            Vector3 outward = (a + b + c + d).normalized;
            AddQuad(verts, uvs, tris, a, b, c, d, outward, size, metersPerTile);
        }

        private static void AddTriAuto(
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 size,
            float metersPerTile)
        {
            Vector3 outward = (a + b + c).normalized;
            Vector3 calc = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(calc, outward) < 0f)
            {
                Vector3 tmp = b;
                b = c;
                c = tmp;
            }

            int idx = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            uvs.Add(ProjectBoxUv(a, outward, size, metersPerTile));
            uvs.Add(ProjectBoxUv(b, outward, size, metersPerTile));
            uvs.Add(ProjectBoxUv(c, outward, size, metersPerTile));
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }

        private static Vector2 ProjectBoxUv(Vector3 pos, Vector3 n, Vector3 size, float metersPerTile)
        {
            float ax = Mathf.Abs(n.x);
            float ay = Mathf.Abs(n.y);
            float az = Mathf.Abs(n.z);

            float u;
            float v;
            float su;
            float sv;
            if (ay >= ax && ay >= az)
            {
                u = pos.x + size.x * 0.5f;
                v = pos.z + size.z * 0.5f;
                su = size.x;
                sv = size.z;
            }
            else if (ax >= ay && ax >= az)
            {
                u = pos.z + size.z * 0.5f;
                v = pos.y + size.y * 0.5f;
                su = size.z;
                sv = size.y;
            }
            else
            {
                u = pos.x + size.x * 0.5f;
                v = pos.y + size.y * 0.5f;
                su = size.x;
                sv = size.y;
            }

            if (metersPerTile > 0.001f)
            {
                return new Vector2(u / metersPerTile, v / metersPerTile);
            }

            return new Vector2(su > 1e-4f ? u / su : 0f, sv > 1e-4f ? v / sv : 0f);
        }
    }
}
