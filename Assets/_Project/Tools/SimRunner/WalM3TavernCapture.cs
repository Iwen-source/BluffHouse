#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BluffHouse.Game.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace BluffHouse.Tools
{
    /// <summary>在原牌桌和原灯光中临时挂载 CH01，量测坐姿并拍摄固定验收机位。</summary>
    public static class WalM3TavernCapture
    {
        private const string ScenePath = "Assets/_Project/Scenes/Table.unity";
        private const string DefaultOutput = "Art/Characters/audit_reports/renders/CH01_WAL_M3_unity";

        /// <summary>打开实际酒馆场景、验证坐姿动作并输出三张图。验证实例只存在于临时打开的场景内。</summary>
        [MenuItem("Tools/BluffHouse/CH01 WAL/Capture Tavern Review")]
        public static void Capture()
        {
            var original = EditorSceneManager.GetSceneManagerSetup();
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Run();
            }
            finally
            {
                if (!Application.isBatchMode) EditorSceneManager.RestoreSceneManagerSetup(original);
            }
        }

        private static void Run()
        {
            Light warmLamp = Require("MainHangingLamp_2700K").GetComponent<Light>();
            Camera tableCamera = Require("TableMainCamera").GetComponent<Camera>();
            Transform tabletop = Require("TableTop_Felt").transform;
            Transform rim = Require("TableRim_Leather").transform;
            Transform chair = Require("Chair_2").transform;
            Transform seatDisc = chair.Find("SeatDisc");
            if (seatDisc == null) throw new InvalidOperationException("找不到 2 号椅面");
            Transform originalSeat = Require("Seats").transform.Cast<Transform>()
                .Single(seat => seat.name.StartsWith("Seat_2_", StringComparison.Ordinal));
            originalSeat.gameObject.SetActive(false);
            Vector3 anchor = originalSeat.position;
            if (Mathf.Abs(anchor.y - B2TavernGeometryBuilder.SeatAnchorY) > .001f)
                throw new InvalidOperationException("实际席位高度与规范不匹配");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalM3Import.Prefab);
            var wal = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            wal.transform.SetPositionAndRotation(anchor, originalSeat.rotation);
            var animator = wal.GetComponentInChildren<Animator>(true);
            GameObject model = animator.gameObject;
            var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(WalM3Import.Idle);
            var turn = AssetDatabase.LoadAssetAtPath<AnimationClip>(WalM3Import.Turn);

            Bounds felt = ObjectBounds(tabletop, "B2_TableFeltDisc_48");
            Bounds leather = ObjectBounds(rim, "B25_TableLeatherRim_18mm");
            Bounds woodSeat = ObjectBounds(seatDisc, "B2_ChairSeat");
            Bounds floor = ObjectBounds(Require("Floor").transform, "B25_Floor_64x44");
            Bounds rug = ObjectBounds(Require("TableRug").transform, "B25_TableRug");

            idle.SampleAnimation(model, 0f);
            Vector3 eyes = Eyes(wal);
            Transform head = Named(wal, "JNT_Head");
            Vector3 face = Vector3.ProjectOnPlane(eyes - head.position, Vector3.up).normalized;
            Vector3 toward = Vector3.ProjectOnPlane(felt.center - anchor, Vector3.up).normalized;
            float faceDot = Vector3.Dot(face, toward);
            if (faceDot < .94f) throw new InvalidOperationException("角色正面未朝向桌心 " + faceDot.ToString("F4"));
            Vector3 camPosition = tableCamera.transform.position;
            if (Mathf.Abs(camPosition.y - CameraRig.SeatedEyeHeight) > .005f)
                throw new InvalidOperationException("主相机未使用实际坐姿眼高");

            var frames = new List<Fit>();
            Quaternion neutralHead = head.localRotation;
            Transform spine = Named(wal, "JNT_Spine");
            Quaternion neutralSpine = spine.localRotation;
            float peakTurn = 0f, peakBreath = 0f;
            foreach (AnimationClip clip in new[] { idle, turn })
            {
                for (int i = 0; i <= 24; i++)
                {
                    clip.SampleAnimation(model, clip.length * i / 24f);
                    frames.Add(Measure(wal, tableCamera, felt, leather, woodSeat));
                    if (clip == turn) peakTurn = Mathf.Max(peakTurn, Quaternion.Angle(neutralHead, head.localRotation));
                    else peakBreath = Mathf.Max(peakBreath, Quaternion.Angle(neutralSpine, spine.localRotation));
                }
            }
            idle.SampleAnimation(model, 0f);
            Fit first = Measure(wal, tableCamera, felt, leather, woodSeat);
            float highestSole = frames.Max(f => Mathf.Max(f.LeftSole, f.RightSole));
            float lowestSole = frames.Min(f => Mathf.Min(f.LeftSole, f.RightSole));
            float minKnee = frames.Min(f => f.KneeGap);
            float minRim = frames.Min(f => f.RimGap);
            int deskHits = frames.Sum(f => f.DeskHits);
            int chairHits = frames.Sum(f => f.ChairHits);
            float headNear = frames.Min(f => f.HeadDepth);
            float minSeatY = frames.Min(f => f.SeatContact);
            float maxSeatY = frames.Max(f => f.SeatContact);

            Log($"world seatAnchorY={anchor.y:F6} seatDiscY={woodSeat.max.y:F6} floorY={floor.max.y:F6} rugY={rug.max.y:F6} " +
                $"tableBottomY={felt.min.y:F6} rimBottomY={leather.min.y:F6} tableTopY={leather.max.y:F6} rimRadius={leather.extents.x:F6}");
            Log($"fit leftSoleY={first.LeftSole:F6} rightSoleY={first.RightSole:F6} seatContactY={first.SeatContact:F6} raisedSeatMinY={minSeatY:F6} raisedSeatMaxY={maxSeatY:F6} " +
                $"kneeToTableBottom={first.KneeGap:F6} kneeToRim={first.RimGap:F6} eyeY={eyes.y:F6} eyeToCenterXZ={Vector2.Distance(new Vector2(eyes.x, eyes.z), new Vector2(felt.center.x, felt.center.z)):F6} " +
                $"seatToCenterXZ={Vector2.Distance(new Vector2(anchor.x, anchor.z),new Vector2(felt.center.x,felt.center.z)):F6} faceDot={faceDot:F6}");
            Log($"motion idleSeconds={idle.length:F3} turnSeconds={turn.length:F3} breathDegrees={peakBreath:F4} headTurnDegrees={peakTurn:F4}");
            Log($"frames={frames.Count} deskVertices={deskHits} chairCoreVertices={chairHits} minimumSoleY={lowestSole:F6} maximumSoleY={highestSole:F6} minimumKneeGap={minKnee:F6} minimumRimGap={minRim:F6} " +
                $"minHeadDepth={headNear:F6} cameraX={camPosition.x:F6} cameraY={camPosition.y:F6} cameraZ={camPosition.z:F6} near={tableCamera.nearClipPlane:F6} fov={tableCamera.fieldOfView:F3} " +
                $"warmLamp={warmLamp.name} keyColor={warmLamp.color.r:F2},{warmLamp.color.g:F2},{warmLamp.color.b:F2}|colorTemperatureEnabled={warmLamp.useColorTemperature}|kelvinSetting={warmLamp.colorTemperature:F1} keyIntensity={warmLamp.intensity:F3} graphics={SystemInfo.graphicsDeviceType}");
            foreach (Material m in wal.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                         .SelectMany(r => r.sharedMaterials).Distinct().OrderBy(m => m.name))
            {
                Log($"material={m.name}|shader={m.shader.name}|base={m.GetTexture("_BaseMap").name}|metalGloss={m.GetTexture("_MetallicGlossMap").name}|ao={m.GetTexture("_OcclusionMap").name}|normal={m.GetTexture("_BumpMap").name}|" +
                    $"metal={m.GetFloat("_Metallic"):F2}|smooth={m.GetFloat("_Smoothness"):F2}|occ={m.GetFloat("_OcclusionStrength"):F2}|alpha={m.GetFloat("_AlphaClip"):F2}|cutoff={m.GetFloat("_Cutoff"):F2}|cull={m.GetFloat("_Cull"):F0}|" +
                    $"specularWorkflow={m.IsKeywordEnabled("_SPECULAR_SETUP")}|spec={m.GetColor("_SpecColor").r:F2}|clearCoat={m.IsKeywordEnabled("_CLEARCOAT")}");
            }

            string? overrideOutput = Environment.GetEnvironmentVariable("BLUFFHOUSE_WAL_M3_RENDER_DIR");
            string folder = string.IsNullOrEmpty(overrideOutput) ? DefaultOutput : overrideOutput;
            Directory.CreateDirectory(folder);
            SaveAngles(tableCamera, folder, eyes, toward, anchor);
            if (lowestSole < -.003f || highestSole > rug.max.y + .008f || minSeatY < woodSeat.max.y - .018f ||
                maxSeatY > woodSeat.max.y + .018f || minKnee < 0f || deskHits != 0 || chairHits != 0 ||
                headNear <= tableCamera.nearClipPlane || peakTurn < 8f || peakBreath < .20f)
            {
                throw new InvalidOperationException("坐姿或相机间隙超界，详见 [WAL_M3_TAVERN] 数值");
            }
        }

        private readonly struct Fit
        {
            internal Fit(float leftSole, float rightSole, float seatContact,
                         float kneeGap, float rimGap, float headDepth, int deskHits, int chairHits)
            {
                LeftSole = leftSole;
                RightSole = rightSole;
                SeatContact = seatContact;
                KneeGap = kneeGap;
                RimGap = rimGap;
                HeadDepth = headDepth;
                DeskHits = deskHits;
                ChairHits = chairHits;
            }

            internal float LeftSole { get; }
            internal float RightSole { get; }
            internal float SeatContact { get; }
            internal float KneeGap { get; }
            internal float RimGap { get; }
            internal float HeadDepth { get; }
            internal int DeskHits { get; }
            internal int ChairHits { get; }
        }

        private static Fit Measure(GameObject wal, Camera camera, Bounds felt, Bounds leather, Bounds seat)
        {
            float left = float.PositiveInfinity, right = float.PositiveInfinity, seatY = float.PositiveInfinity;
            float kneeGap = float.PositiveInfinity, rimGap = float.PositiveInfinity, headDepth = float.PositiveInfinity;
            int deskHits = 0, chairHits = 0;
            float headMinY = Named(wal, "JNT_Head").position.y - .08f;
            var baked = new Mesh();
            try
            {
                foreach (SkinnedMeshRenderer renderer in wal.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    renderer.BakeMesh(baked);
                    Vector3[] verts = baked.vertices;
                    bool body = renderer.sharedMesh.blendShapeCount == 8;
                    bool leftBoot = renderer.name == "WAL_Boot_Sole_L";
                    bool rightBoot = renderer.name == "WAL_Boot_Sole_R";
                    BoneWeight[] weights = body ? renderer.sharedMesh.boneWeights : Array.Empty<BoneWeight>();
                    int hips = body ? Array.FindIndex(renderer.bones, b => b.name == "JNT_Hips") : -1;
                    bool[] kneeBones = body ? renderer.bones.Select(b => b.name.StartsWith("JNT_Thigh_", StringComparison.Ordinal) ||
                        b.name.StartsWith("JNT_Calf_", StringComparison.Ordinal)).ToArray() : Array.Empty<bool>();
                    for (int i = 0; i < verts.Length; i++)
                    {
                        // BakeMesh 已带入模型上层的等比缩放，只合并剩余世界旋转和平移。
                        Vector3 p = renderer.transform.position + renderer.transform.rotation * verts[i];
                        float radial = XZDistance(p, leather.center);
                        bool insideDesk = p.y > leather.min.y && p.y < leather.max.y && radial < leather.extents.x;
                        if (insideDesk) deskHits++;
                        if (leftBoot) left = Mathf.Min(left, p.y);
                        if (rightBoot) right = Mathf.Min(right, p.y);
                        if (p.y > headMinY) headDepth = Mathf.Min(headDepth, camera.transform.InverseTransformPoint(p).z);
                        if (!body) continue;
                        float chairRadius = XZDistance(p, seat.center);
                        // 座面承托来自臀部和仍受骨盆控制的大腿近端。
                        if (BoneInfluence(weights[i], hips) >= .20f && chairRadius < .201f && p.y < seatY)
                            seatY = p.y;
                        if (chairRadius < .201f && p.y > seat.min.y + .003f && p.y < seat.max.y - .003f)
                            chairHits++;
                        if (!OnKnee(weights[i], kneeBones) || p.y < .29f) continue;
                        kneeGap = Mathf.Min(kneeGap, felt.min.y - p.y);
                        float side = Mathf.Max(0f, radial - leather.extents.x);
                        float vertical = Mathf.Max(leather.min.y - p.y, p.y - leather.max.y, 0f);
                        float edge = Mathf.Sqrt(side * side + vertical * vertical);
                        rimGap = Mathf.Min(rimGap, insideDesk ? -edge - .0001f : edge);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(baked);
            }
            if (new[] { left, right, seatY, kneeGap, rimGap, headDepth }.Any(float.IsInfinity))
                throw new InvalidOperationException($"坐姿量测缺少网格候选 soles={left},{right} seat={seatY} knee={kneeGap} rim={rimGap} head={headDepth}");
            return new Fit(left, right, seatY, kneeGap, rimGap, headDepth, deskHits, chairHits);
        }

        private static float BoneInfluence(BoneWeight weight, int bone) =>
            (weight.boneIndex0 == bone ? weight.weight0 : 0f) + (weight.boneIndex1 == bone ? weight.weight1 : 0f) +
            (weight.boneIndex2 == bone ? weight.weight2 : 0f) + (weight.boneIndex3 == bone ? weight.weight3 : 0f);

        private static bool OnKnee(BoneWeight w, bool[] knees) =>
            ((knees[w.boneIndex0] ? w.weight0 : 0f) + (knees[w.boneIndex1] ? w.weight1 : 0f) +
             (knees[w.boneIndex2] ? w.weight2 : 0f) + (knees[w.boneIndex3] ? w.weight3 : 0f)) >= .4f;

        private static void SaveAngles(Camera tableCamera, string folder, Vector3 eyes, Vector3 facing, Vector3 anchor)
        {
            var copy = Object.Instantiate(tableCamera.gameObject);
            var camera = copy.GetComponent<Camera>();
            camera.enabled = false;
            var extras = camera.GetUniversalAdditionalCameraData();
            // 保持原酒馆灯光和实时阴影，验收相机绕开后处理叠加产生的黑块。
            extras.renderPostProcessing = false;
            AudioListener? listener = copy.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = false;
            copy.transform.SetPositionAndRotation(tableCamera.transform.position, tableCamera.transform.rotation);
            Save(camera, folder, "tavern_fpv");
            Vector3 right = Vector3.Cross(Vector3.up, facing).normalized;
            // 验收机位取原酒馆内可用位置，保留桌、木椅和地毯同框。
            camera.fieldOfView = 59f;
            PointCamera(camera, anchor + right * 2.02f + facing * .24f + Vector3.up * .41f,
                        anchor + facing * .29f + Vector3.up * .29f);
            Save(camera, folder, "tavern_seated_side");
            camera.fieldOfView = 35f;
            PointCamera(camera, eyes + facing * 1.72f - right * .38f + Vector3.up * .06f,
                        eyes + Vector3.down * .105f);
            Save(camera, folder, "tavern_closeup");
            Object.DestroyImmediate(copy);
        }

        private static void PointCamera(Camera camera, Vector3 point, Vector3 target)
        {
            camera.transform.SetPositionAndRotation(point, Quaternion.LookRotation(target - point, Vector3.up));
        }

        private static void Save(Camera camera, string folder, string name)
        {
            const int width = 1600, height = 1000;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var png = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture old = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                // 首帧让 URP 生成该机位的阴影与渲染目标。
                camera.Render();
                camera.Render();
                RenderTexture.active = target;
                png.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                png.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), png.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = old;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(png);
            }
        }

        private static Bounds ObjectBounds(Transform target, string meshName)
        {
            MeshFilter filter = target.GetComponent<MeshFilter>();
            Mesh? mesh = filter == null ? null : filter.sharedMesh;
            if (mesh == null)
            {
                string asset = AssetDatabase.FindAssets(meshName + " t:Mesh", new[] { B2TavernAssetKit.MeshDir })
                    .Select(AssetDatabase.GUIDToAssetPath).Single(p => Path.GetFileNameWithoutExtension(p) == meshName);
                mesh = AssetDatabase.LoadAssetAtPath<Mesh>(asset);
            }
            Bounds bounds = new Bounds(target.TransformPoint(mesh.vertices[0]), Vector3.zero);
            foreach (Vector3 point in mesh.vertices) bounds.Encapsulate(target.TransformPoint(point));
            return bounds;
        }

        private static GameObject Require(string name) =>
            GameObject.Find(name) ?? throw new InvalidOperationException("酒馆缺少对象 " + name);

        private static Transform Named(GameObject root, string name) =>
            root.GetComponentsInChildren<Transform>(true).Single(t => t.name == name);

        private static Vector3 Eyes(GameObject root) =>
            (Named(root, "JNT_Eye_L").position + Named(root, "JNT_Eye_R").position) * .5f;

        private static float XZDistance(Vector3 a, Vector3 b) =>
            Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        private static void Log(string value) => Debug.Log("[WAL_M3_TAVERN] " + value);
    }
}
