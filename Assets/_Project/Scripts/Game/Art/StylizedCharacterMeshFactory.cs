#nullable enable

using System.Collections.Generic;
using BluffHouse.Core;
using BluffHouse.Game.Art.MeshKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BluffHouse.Game.Art
{
    internal sealed class StylizedCharacterMeshFactory
    {
        private readonly List<Object> _resources = new List<Object>();
        private readonly Mesh _round;
        private readonly Mesh _box;
        private readonly Mesh _disk;
        private readonly Mesh _torso;
        private readonly Material _primary;
        private readonly Material _trim;
        private readonly Material _cloth;
        private readonly Material _mask;
        private readonly Material _glow;
        private Mesh? _batMembrane;

        private readonly float _height;
        private readonly float _width;
        private readonly float _depth;
        private readonly float _head;
        private readonly float _headY;
        private readonly float _hips;
        private readonly float _shoulders;
        private float Chest => (_hips + _shoulders) * 0.5f;
        private float EyeZ => _head * 0.46f;

        internal StylizedCharacterMeshFactory(CharacterPreset preset)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new System.InvalidOperationException("找不到角色预览使用的 URP Lit 着色器。");

            CharacterBodySpec body = preset.Body;
            _height = body.Height;
            _width = body.ShoulderWidth;
            _depth = body.TorsoDepth;
            _head = 0.52f * body.HeadScale;
            _headY = _height - _head * 0.5f;
            _hips = (_height - _head) * 0.53f;
            _shoulders = _height - _head * 0.93f;

            Color primary = ToColor(preset.PrimaryColor);
            Color trim = ToColor(preset.SecondaryColor);
            Color accent = ToColor(preset.AccentEmissionColor);
            _primary = Lit(shader, "Cloth", primary, 0.06f, 0.39f);
            _trim = Lit(shader, "Trim", trim, 0.15f, 0.53f);
            _cloth = Lit(shader, "Dark Cloth", Color.Lerp(primary, new Color(0.045f, 0.052f, 0.072f), 0.62f), 0.07f, 0.42f);
            _mask = Lit(shader, "Visor", new Color(0.048f, 0.064f, 0.091f), 0.12f, 0.48f);
            _glow = Lit(shader, "Eye Light", accent, 0.08f, 0.48f);
            _glow.SetColor("_EmissionColor", new Color(accent.r * 1.65f, accent.g * 1.65f, accent.b * 1.65f));
            _glow.EnableKeyword("_EMISSION");

            _round = Own(CreateRoundMesh());
            _box = Own(RoundedBoxMeshBuilder.Build("Beveled Block", Vector3.one, 0.16f));
            _disk = Own(LatheMeshBuilder.Build("Beveled Disc", new[] { new Vector2(0.43f, -0.5f),
                new Vector2(0.50f, -0.32f), new Vector2(0.50f, 0.32f), new Vector2(0.43f, 0.5f) }, 16, true, true));
            _torso = Own(LatheMeshBuilder.Build("Jacket Body", new[] { new Vector2(0.26f, -0.5f),
                new Vector2(0.42f, -0.37f), new Vector2(0.43f, -0.12f), new Vector2(0.5f, 0.32f),
                new Vector2(0.40f, 0.45f), new Vector2(0.22f, 0.5f) }, 14, true, true));
        }

        internal void BuildBody(Transform part)
        {
            Piece(part, "Torso", _torso, _primary, V(0, Chest, 0), V(_width, _shoulders - _hips, _depth));
            Ball(part, "Waist", _cloth, V(0, _hips, 0), V(_width * 0.74f, 0.24f, _depth * 0.90f));
            Piece(part, "Neck Collar", _disk, _trim, V(0, _shoulders + 0.015f, 0), V(_head * 0.53f, 0.065f, _head * 0.53f));
            Ball(part, "Head", _primary, V(0, _headY, 0), V(_head * 0.90f, _head, _head * 0.84f));
            Block(part, "Face Rim", _trim, V(0, _headY + _head * 0.007f, _head * 0.31f), V(_head * 0.72f, _head * 0.48f, _head * 0.26f));
            Block(part, "Face Mask", _mask, V(0, _headY + _head * 0.012f, _head * 0.36f), V(_head * 0.65f, _head * 0.39f, _head * 0.19f));
            Ball(part, "Rear Head Stripe", _cloth, V(0, _headY + _head * 0.022f, -_head * 0.38f), V(_head * 0.17f, _head * 0.74f, _head * 0.14f));

            foreach (int side in new[] { -1, 1 })
            {
                float arm = 0.12f + _width * 0.19f;
                float reach = (_height - _head) * 0.37f;
                float armX = side * (_width * 0.5f + arm * 0.18f);
                Ball(part, "Sleeve", _primary, V(armX, _shoulders - reach * 0.44f, 0), V(arm, reach, arm), side * 10f);
                Ball(part, "Cuff", _trim, V(armX + side * 0.037f, _shoulders - reach * 0.84f, 0), V(arm * 0.76f, 0.080f, arm * 0.85f));
                Ball(part, "Glove", _mask, V(armX + side * 0.049f, _shoulders - reach * 0.99f, 0.01f), V(arm * 0.72f, 0.17f, arm * 0.78f), side * 10f);
                float legX = side * _width * 0.225f;
                float legWidth = _width * 0.32f;
                Ball(part, "Trouser Leg", _cloth, V(legX, _hips * 0.55f, 0), V(legWidth, _hips * 1.02f, _depth * 0.50f));
                Block(part, "Boot Heel", _trim, V(legX, 0.037f, 0.036f), V(legWidth * 1.12f, 0.074f, _depth * 0.71f));
                Block(part, "Boot", _mask, V(legX, 0.10f, 0.041f), V(legWidth * 1.14f, 0.16f, _depth * 0.72f));
            }
        }

        internal void BuildHat(Transform part, HatVariant variant)
        {
            float y = _height - _head * 0.075f;
            float d = _head;
            switch (variant)
            {
                case HatVariant.TopHat:
                    Piece(part, "Hat Brim", _disk, _mask, V(0, y, 0), V(d * 1.32f, 0.06f, d * 1.14f));
                    Piece(part, "Hat Crown", _disk, _cloth, V(0, y + 0.14f, 0), V(d * 0.77f, 0.30f, d * 0.74f));
                    Piece(part, "Hat Band", _disk, _trim, V(0, y + 0.053f, 0), V(d * 0.81f, 0.05f, d * 0.78f));
                    break;
                case HatVariant.Cap:
                    Ball(part, "Cap Dome", _cloth, V(0, y - d * 0.055f, 0), V(d, d * 0.49f, d * 0.92f));
                    Ball(part, "Cap Bill", _trim, V(0, y - d * 0.12f, d * 0.39f), V(d * 0.86f, d * 0.075f, d * 0.52f));
                    break;
                case HatVariant.Beret:
                    Ball(part, "Tilted Beret", _cloth, V(d * 0.11f, y + d * 0.025f, 0), V(d * 1.17f, d * 0.29f, d * 0.95f), -15f);
                    Ball(part, "Beret Stem", _trim, V(d * 0.03f, y + d * 0.17f, 0), V(d * 0.10f, d * 0.10f, d * 0.10f));
                    break;
                case HatVariant.Horns:
                    foreach (int side in new[] { -1, 1 })
                    {
                        Ball(part, "Horn Base", _trim, V(side * d * 0.34f, y - d * 0.04f, 0), V(d * 0.27f, d * 0.55f, d * 0.23f), side * -30f);
                        Ball(part, "Horn Tip", _trim, V(side * d * 0.47f, y + d * 0.22f, 0), V(d * 0.13f, d * 0.38f, d * 0.13f), side * -13f);
                    }
                    break;
                case HatVariant.Crown:
                    Piece(part, "Crown Band", _disk, _trim, V(0, y, 0), V(d * 0.93f, d * 0.19f, d * 0.89f));
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i * 2f * Mathf.PI / 7f;
                        Block(part, "Crown Point", _trim, V(Mathf.Sin(a) * d * 0.34f, y + d * 0.09f, Mathf.Cos(a) * d * 0.33f),
                            V(d * 0.14f, d * 0.24f, d * 0.13f), 12f * Mathf.Sin(a));
                    }
                    Ball(part, "Crown Jewel", _glow, V(0, y + d * 0.03f, d * 0.45f), V(d * 0.11f, d * 0.12f, d * 0.04f));
                    break;
            }
        }

        internal void BuildWings(Transform part, WingVariant variant)
        {
            if (_batMembrane != null)
            {
                _resources.Remove(_batMembrane);
                Destroy(_batMembrane);
                _batMembrane = null;
            }

            if (variant == WingVariant.None) return;
            if (variant == WingVariant.BatWings) _batMembrane = Own(CreateBatMembrane());
            float y = _shoulders - 0.15f;
            float z = -_depth * 0.56f - 0.10f;
            foreach (int side in new[] { -1, 1 })
            {
                float anchor = side * _width * 0.33f;
                switch (variant)
                {
                    case WingVariant.BatWings:
                        Piece(part, "Scalloped Membrane", _batMembrane!, _cloth, V(anchor, y, z), Vector3.one,
                            yaw: side < 0 ? 180f : 0f);
                        Ball(part, "Wing Spar", _trim, V(anchor + side * 0.40f, y + 0.29f, z - 0.038f), V(0.045f, 0.76f, 0.044f), side * -66f);
                        break;
                    case WingVariant.AngelWings:
                        Ball(part, "Feather Shoulder", _trim, V(anchor + side * 0.22f, y + 0.04f, z), V(0.38f, 0.44f, 0.14f), side * -35f);
                        for (int i = 0; i < 5; i++)
                        {
                            float spread = i * 0.092f;
                            Ball(part, "Flight Feather", _trim, V(anchor + side * (0.17f + spread), y - 0.18f + spread * 0.92f, z - i * 0.035f),
                                V(0.12f, 0.40f + i * 0.07f, 0.085f), side * (-19f - i * 8f));
                        }
                        Ball(part, "Feather Coverts", _primary, V(anchor + side * 0.22f, y + 0.01f, z - 0.08f), V(0.31f, 0.18f, 0.09f), side * 30f);
                        break;
                    case WingVariant.MechanicalWings:
                        Block(part, "Wing Actuator", _mask, V(anchor + side * 0.17f, y, z), V(0.46f, 0.13f, 0.13f), side * 29f);
                        Block(part, "Outer Wing Plate", _trim, V(anchor + side * 0.49f, y + 0.12f, z - 0.06f), V(0.51f, 0.18f, 0.13f), side * 24f);
                        Block(part, "Lower Wing Plate", _primary, V(anchor + side * 0.38f, y - 0.13f, z - 0.10f), V(0.43f, 0.17f, 0.13f), side * -20f);
                        Ball(part, "Hinge", _trim, V(anchor + side * 0.26f, y + 0.02f, z - 0.118f), V(0.16f, 0.16f, 0.085f));
                        Ball(part, "Hinge Light", _glow, V(anchor + side * 0.26f, y + 0.02f, z - 0.163f), V(0.067f, 0.067f, 0.030f));
                        break;
                }
            }
        }

        internal void BuildEyes(Transform part, EyeVariant variant)
        {
            float x = _head * 0.16f;
            float y = _headY + _head * 0.03f;
            float z = EyeZ;
            switch (variant)
            {
                case EyeVariant.RoundGlow:
                    Eye(part, "Left Orb", -x, y, z, 0.18f, 0.18f);
                    Eye(part, "Right Orb", x, y, z, 0.18f, 0.18f);
                    break;
                case EyeVariant.VisorGlow:
                    Block(part, "Visor Housing", _cloth, V(0, y, z), V(_head * 0.59f, _head * 0.23f, _head * 0.07f));
                    Block(part, "Visor Strip", _glow, V(0, y, z + _head * 0.04f), V(_head * 0.51f, _head * 0.085f, _head * 0.038f));
                    break;
                case EyeVariant.WinkCat:
                    Eye(part, "Cat Eye", -x, y, z, 0.22f, 0.18f, -22f);
                    Ball(part, "Cat Pupil", _mask, V(-x, y, z + _head * 0.038f), V(_head * 0.045f, _head * 0.13f, _head * 0.027f), -11f);
                    Eye(part, "Wink Upper", x - _head * 0.046f, y, z, 0.12f, 0.053f, 16f);
                    Eye(part, "Wink Lower", x + _head * 0.048f, y, z, 0.12f, 0.053f, -16f);
                    break;
                case EyeVariant.Monocle:
                    Eye(part, "Bare Eye", -x, y, z, 0.15f, 0.15f);
                    Ball(part, "Monocle Rim", _trim, V(x, y, z), V(_head * 0.28f, _head * 0.28f, _head * 0.10f));
                    Ball(part, "Monocle Lens", _mask, V(x, y, z + _head * 0.047f), V(_head * 0.215f, _head * 0.215f, _head * 0.051f));
                    Eye(part, "Monocle Light", x, y, z + _head * 0.071f, 0.13f, 0.13f);
                    Ball(part, "Monocle Chain", _trim, V(x * 1.50f, y - _head * 0.17f, z - _head * 0.034f), V(_head * 0.03f, _head * 0.19f, _head * 0.036f), 25f);
                    break;
            }
        }

        internal void BuildTop(Transform part, TopVariant variant)
        {
            float front = _depth * 0.49f;
            float span = _shoulders - _hips;
            switch (variant)
            {
                case TopVariant.Vest:
                    Block(part, "Vest Inset", _cloth, V(0, Chest, front - 0.018f), V(_width * 0.49f, span * 0.73f, 0.09f));
                    AddLapels(part, front, span);
                    for (int i = 0; i < 3; i++) Ball(part, "Vest Button", _trim, V(0, Chest - i * 0.085f, front + 0.04f), V(0.050f, 0.050f, 0.03f));
                    break;
                case TopVariant.Cape:
                    foreach (int side in new[] { -1, 1 })
                    {
                        Block(part, "Cape Panel", _cloth, V(side * _width * 0.28f, Chest - 0.13f, -front - 0.12f),
                            V(_width * 0.62f, span + 0.37f, 0.08f), side * 13f, 13f);
                        Ball(part, "Cape Yoke", _trim, V(side * _width * 0.35f, _shoulders - 0.08f, 0), V(_width * 0.54f, 0.16f, _depth * 1.03f));
                    }
                    Ball(part, "Cape Clasp", _trim, V(0, _shoulders - 0.09f, front), V(0.13f, 0.11f, 0.055f));
                    break;
                case TopVariant.Hoodie:
                    Ball(part, "Folded Hood", _cloth, V(0, _shoulders + _head * 0.05f, -_head * 0.24f), V(_head * 0.91f, _head * 0.52f, _head * 0.61f));
                    Ball(part, "Hood Lining", _trim, V(0, _shoulders + _head * 0.10f, -_head * 0.47f), V(_head * 0.58f, _head * 0.22f, 0.055f));
                    Block(part, "Hoodie Pocket", _cloth, V(0, _hips + span * 0.27f, front), V(_width * 0.58f, 0.16f, 0.13f));
                    foreach (int side in new[] { -1, 1 })
                        Ball(part, "Drawstring", _trim, V(side * _width * 0.13f, Chest + span * 0.15f, front + 0.03f), V(0.027f, span * 0.57f, 0.024f), side * 9f);
                    break;
                case TopVariant.TrenchCoat:
                    AddLapels(part, front, span);
                    Block(part, "Coat Belt", _trim, V(0, _hips + 0.09f, 0), V(_width * 0.86f, 0.070f, _depth * 1.05f));
                    foreach (int side in new[] { -1, 1 })
                    {
                        Block(part, "Coat Tail", _primary, V(side * _width * 0.32f, _hips - 0.11f, -0.055f),
                            V(_width * 0.54f, _hips * 0.79f, _depth * 0.81f), side * 9f);
                        Ball(part, "Coat Button", _trim, V(side * _width * 0.14f, Chest, front + 0.04f), V(0.053f, 0.053f, 0.031f));
                    }
                    break;
            }
        }

        internal void Release()
        {
            foreach (Object resource in _resources) Destroy(resource);
            _resources.Clear();
        }

        internal static void Destroy(Object item)
        {
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }

        private void AddLapels(Transform part, float front, float span)
        {
            foreach (int side in new[] { -1, 1 })
                Block(part, "Lapel", _trim, V(side * _width * 0.13f, Chest + span * 0.26f, front + 0.01f),
                    V(_width * 0.17f, span * 0.57f, 0.075f), -side * 22f);
        }

        private void Eye(Transform part, string name, float x, float y, float z, float width, float height, float tilt = 0f) =>
            Ball(part, name, _glow, V(x, y, z), V(_head * width, _head * height, _head * 0.071f), tilt);

        private void Ball(Transform parent, string name, Material material, Vector3 pos, Vector3 size, float tilt = 0f) =>
            Piece(parent, name, _round, material, pos, size, tilt);

        private void Block(Transform parent, string name, Material material, Vector3 pos, Vector3 size, float tilt = 0f, float pitch = 0f) =>
            Piece(parent, name, _box, material, pos, size, tilt, pitch);

        private static void Piece(Transform parent, string name, Mesh mesh, Material material, Vector3 pos,
            Vector3 size, float tilt = 0f, float pitch = 0f, float yaw = 0f)
        {
            GameObject piece = new GameObject(name) { hideFlags = HideFlags.DontSave };
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = pos;
            piece.transform.localRotation = Quaternion.Euler(pitch, yaw, tilt);
            piece.transform.localScale = size;
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private Material Lit(Shader shader, string name, Color color, float metal, float smoothness)
        {
            Material material = Own(new Material(shader) { name = name });
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private T Own<T>(T resource) where T : Object
        {
            resource.hideFlags = HideFlags.HideAndDontSave;
            _resources.Add(resource);
            return resource;
        }

        private static Mesh CreateRoundMesh()
        {
            Vector2[] profile = new Vector2[11];
            for (int i = 0; i < profile.Length; i++)
            {
                float angle = Mathf.PI * (i / (float)(profile.Length - 1) - 0.5f);
                profile[i] = new Vector2(Mathf.Cos(angle) * 0.5f, Mathf.Sin(angle) * 0.5f);
            }

            return LatheMeshBuilder.Build("Rounded Form", profile, 14, smoothAngleDegrees: 75f);
        }

        private static Mesh CreateBatMembrane()
        {
            Vector2[] outline = { new Vector2(0, 0), new Vector2(0.14f, 0.20f), new Vector2(0.44f, 0.38f),
                new Vector2(0.79f, 0.44f), new Vector2(0.67f, 0.27f), new Vector2(0.59f, 0.10f),
                new Vector2(0.44f, 0.20f), new Vector2(0.30f, 0), new Vector2(0.21f, 0.10f), new Vector2(0.09f, -0.09f) };
            int[] face = { 0, 9, 8, 8, 7, 6, 6, 5, 4, 6, 4, 3, 8, 6, 3, 0, 8, 3, 0, 3, 2, 2, 1, 0 };
            int n = outline.Length;
            Vector3[] vertices = new Vector3[n * 2];
            List<int> triangles = new List<int>(face.Length * 2 + n * 6);
            for (int i = 0; i < n; i++)
            {
                Vector2 point = outline[i];
                vertices[i] = V(point.x, point.y, 0.029f);
                vertices[n + i] = V(point.x, point.y, -0.029f);
                int next = (i + 1) % n;
                triangles.AddRange(new[] { i, next, n + next, i, n + next, n + i });
            }

            triangles.AddRange(face);
            for (int i = face.Length - 1; i >= 0; i--) triangles.Add(face[i] + n);
            Mesh mesh = new Mesh { name = "Bat Wing Membrane", vertices = vertices };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Color ToColor(ColorRgba color) => new Color(color.R, color.G, color.B, color.A);
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
    }
}
