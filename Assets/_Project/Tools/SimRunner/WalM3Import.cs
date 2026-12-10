#nullable enable

using System;
using System.IO;
using System.Linq;
using BluffHouse.Game.Art;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluffHouse.Tools
{
    /// <summary>生成 CH01 的贴图导入设置、URP 材质、动画控制器与牌桌席位预制体。</summary>
    public static class WalM3Import
    {
        internal const string Root = "Assets/_Project/Art/Characters/CH01_WAL";
        internal const string Prefab = Root + "/PF_CH01_WAL.prefab";
        internal const string Idle = Root + "/Animations/Anim_CH01_WAL_SeatedIdle.anim";
        internal const string Turn = Root + "/Animations/Anim_CH01_WAL_TurnLook.anim";
        private const string Fbx = Root + "/SK_CH01_WAL.fbx";
        private const string Controller = Root + "/Animations/AC_CH01_WAL.controller";
        private static readonly string[] Sets = { "HeadHand", "BodyOutfit", "Eye", "FurCard" };
        private static readonly string[] Shapes =
        {
            "SK_Blink_L", "SK_Blink_R", "SK_BrowRaise_L", "SK_BrowRaise_R",
            "SK_Smile", "SK_Viseme_AA", "SK_Viseme_EE", "SK_Viseme_OO"
        };

        /// <summary>从已导入的 CH01 FBX 与贴图重建可复用预制体。</summary>
        [MenuItem("Tools/BluffHouse/CH01 WAL/Generate Unity Assets")]
        public static void Generate()
        {
            EnsureFolder("Materials");
            EnsureFolder("Animations");
            Material[] materials = Sets.Select(WriteMaterial).ToArray();
            ConfigureFbx(materials);
            AnimationClip idle = SaveClip("Idle_Breath", Idle);
            AnimationClip turn = SaveClip("TurnLook", Turn);
            AnimatorController controller = WriteController(idle, turn);
            WritePrefab(controller, idle);
            AssetDatabase.SaveAssets();
            Debug.Log("[WAL_M3_IMPORT] prefab=" + Prefab);
        }

        private static void EnsureFolder(string name)
        {
            if (!AssetDatabase.IsValidFolder(Root + "/" + name)) AssetDatabase.CreateFolder(Root, name);
        }

        private static Texture2D ImportTexture(string set, string kind)
        {
            string path = Root + "/Textures/T_CHR_WAL_" + set + "_" + kind + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter
                ?? throw new InvalidOperationException("贴图不存在 " + path);
            bool normal = kind == "Normal";
            bool color = kind == "BaseColor";
            bool cutout = color && set == "FurCard";
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = color;
            importer.flipGreenChannel = false;
            importer.convertToNormalmap = false;
            importer.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = cutout;
            importer.mipmapEnabled = true;
            importer.mipMapsPreserveCoverage = cutout;
            importer.alphaTestReferenceValue = 0.45f;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = set == "HeadHand" ? 4096 : set == "BodyOutfit" ? 2048 : 1024;
            importer.textureCompression = kind == "Mask"
                ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material WriteMaterial(string set)
        {
            bool eye = set == "Eye";
            bool cutout = set == "FurCard";
            string path = Root + "/Materials/M_CHR_WAL_" + set + ".mat";
            const string shaderName = "Universal Render Pipeline/Lit";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException("缺少 URP Shader " + shaderName);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", ImportTexture(set, "BaseColor"));
            Texture2D mask = ImportTexture(set, "Mask");
            // URP LitInput 使用 R/A 读金属/光滑度，独立 AO 槽读取同一线性贴图的 G。
            material.SetTexture("_MetallicGlossMap", mask);
            material.SetTexture("_OcclusionMap", mask);
            material.SetTexture("_BumpMap", ImportTexture(set, "Normal"));
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_WorkflowMode", eye ? 0f : 1f);
            material.SetFloat("_Metallic", set == "BodyOutfit" ? 1f : 0f);
            material.SetFloat("_Smoothness", eye ? .95f : 1f);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.SetFloat("_OcclusionStrength", 1f);
            material.SetFloat("_BumpScale", 1f);
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            material.SetFloat("_Cutoff", 0.45f);
            material.SetFloat("_Cull", cutout ? (float)CullMode.Off : (float)CullMode.Back);
            material.SetFloat("_SrcBlend", (float)BlendMode.One);
            material.SetFloat("_DstBlend", (float)BlendMode.Zero);
            material.SetFloat("_ZWrite", 1f);
            material.doubleSidedGI = cutout;
            material.SetOverrideTag("RenderType", cutout ? "TransparentCutout" : "Opaque");
            material.renderQueue = cutout ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            if (eye)
            {
                // 眼睛用标准 Lit 的镜面工作流复刻角膜，AO 仍取原 Mask 的 G。
                material.SetColor("_SpecColor", new Color(.16f, .16f, .16f));
                material.EnableKeyword("_SPECULAR_SETUP");
                material.DisableKeyword("_METALLICSPECGLOSSMAP");
                material.DisableKeyword("_CLEARCOAT");
                if (material.HasProperty("_ClearCoatMask")) material.SetFloat("_ClearCoatMask", 0f);
                if (material.HasProperty("_ClearCoatSmoothness")) material.SetFloat("_ClearCoatSmoothness", 0f);
            }
            else
            {
                material.DisableKeyword("_SPECULAR_SETUP");
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            material.EnableKeyword("_OCCLUSIONMAP");
            material.EnableKeyword("_NORMALMAP");
            if (cutout) material.EnableKeyword("_ALPHATEST_ON");
            else material.DisableKeyword("_ALPHATEST_ON");
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ConfigureFbx(Material[] materials)
        {
            var importer = AssetImporter.GetAtPath(Fbx) as ModelImporter
                ?? throw new InvalidOperationException("缺少 CH01 FBX");
            // Generic 保留贴椅坐姿所需的关节平移与尺度曲线。
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = true;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.importBlendShapes = true;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.Import;
            importer.importBlendShapeNormals = ModelImporterNormals.Calculate;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            for (int i = 0; i < Sets.Length; i++)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "MAT_CHR_WAL_" + Sets[i]),
                                  materials[i]);
            }
            importer.SaveAndReimport();
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation anim in clips)
            {
                anim.name = anim.takeName.Split('|').Last();
                anim.loopTime = anim.name == "Idle_Breath";
                anim.lockRootRotation = true;
                anim.lockRootHeightY = true;
                anim.lockRootPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        private static AnimationClip SaveClip(string name, string path)
        {
            AnimationClip imported = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>()
                .Single(clip => clip.name == name);
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(clip, path);
            }
            clip.ClearCurves();
            clip.frameRate = imported.frameRate;
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(imported)
                .Where(b => b.type == typeof(Transform) && b.path.Contains("/JNT_")).ToArray();
            if (bindings.Length == 0) throw new InvalidOperationException("导入片段没有 JNT_ 关键帧 " + name);
            var curves = bindings.Select(b => CompactCurve(AnimationUtility.GetEditorCurve(imported, b))).ToArray();
            AnimationUtility.SetEditorCurves(clip, bindings, curves);
            AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(imported));
            clip.EnsureQuaternionContinuity();
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static AnimationCurve CompactCurve(AnimationCurve source)
        {
            if (source.length < 3) return source;
            Keyframe first = source[0];
            Keyframe last = source[source.length - 1];
            return source.keys.All(key => Mathf.Abs(key.value - first.value) < .000001f)
                ? AnimationCurve.Linear(first.time, first.value, last.time, first.value)
                : source;
        }

        private static AnimatorController WriteController(AnimationClip idle, AnimationClip turn)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(Controller);
            if (!controller.parameters.Any(p => p.name == "TurnLook"))
                controller.AddParameter("TurnLook", AnimatorControllerParameterType.Trigger);
            AnimatorStateMachine graph = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState child in graph.states) graph.RemoveState(child.state);
            AnimatorState seated = graph.AddState("SeatedIdle");
            AnimatorState look = graph.AddState("TurnLook");
            seated.motion = idle;
            look.motion = turn;
            graph.defaultState = seated;
            AnimatorStateTransition outbound = seated.AddTransition(look);
            outbound.hasExitTime = false;
            outbound.hasFixedDuration = true;
            outbound.duration = .15f;
            outbound.AddCondition(AnimatorConditionMode.If, 0f, "TurnLook");
            AnimatorStateTransition inbound = look.AddTransition(seated);
            inbound.hasExitTime = true;
            inbound.exitTime = .96f;
            inbound.hasFixedDuration = true;
            inbound.duration = .12f;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void WritePrefab(AnimatorController controller, AnimationClip idle)
        {
            GameObject wrapper = new GameObject("PF_CH01_WAL");
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(Fbx), wrapper.transform);
                Animator animator = model.GetComponent<Animator>();
                if (animator == null || animator.avatar == null || !animator.avatar.isValid)
                    throw new InvalidOperationException("缺少有效 Generic Avatar");
                Transform TransformOf(string name) => model.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == name);
                Vector3 eyes = (TransformOf("JNT_Eye_L").position + TransformOf("JNT_Eye_R").position) * .5f;
                Vector3 front = eyes - TransformOf("JNT_Head").position;
                if (front.z < 0f) model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                SkinnedMeshRenderer[] renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                int bones = model.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith("JNT_", StringComparison.Ordinal));
                int tris = renderers.Sum(r => (int)r.sharedMesh.GetIndexCountSum() / 3);
                int charTris = renderers.Where(r => !r.name.Contains("_Tankard_") || r.name.Contains("_Hanger"))
                    .Sum(r => (int)r.sharedMesh.GetIndexCountSum() / 3);
                SkinnedMeshRenderer face = renderers.Single(r => r.sharedMesh.blendShapeCount == 8);
                string[] names = Enumerable.Range(0, face.sharedMesh.blendShapeCount).Select(face.sharedMesh.GetBlendShapeName).ToArray();
                if (bones != 62 || charTris != 22364 || tris != 24378 || !names.SequenceEqual(Shapes))
                    throw new InvalidOperationException($"导入计数不符 bones={bones} tris={tris} keys={string.Join(",", names)}");
                var used = renderers.SelectMany(r => r.sharedMaterials).Select(m => m.name).Distinct().OrderBy(s => s).ToArray();
                if (!used.SequenceEqual(Sets.Select(s => "M_CHR_WAL_" + s).OrderBy(s => s)))
                    throw new InvalidOperationException("FBX 实际材质映射不符 " + string.Join(",", used));

                float sourceHeight = MeasureRestHeight(renderers);
                float scale = 1.50f / sourceHeight;
                model.transform.localScale = Vector3.one * scale;
                model.transform.localPosition = new Vector3(0f, -B2TavernGeometryBuilder.SeatAnchorY, 0f);
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                idle.SampleAnimation(model, 0f);
                wrapper.AddComponent<CharacterExpressionDriver>().Bind(face);
                PrefabUtility.SaveAsPrefabAsset(wrapper, Prefab);
                Debug.Log(FormattableString.Invariant(
                    $"[WAL_M3_IMPORT] characterTris={charTris} totalTris={tris} bones={bones} sourceHeight={sourceHeight:F6} standHeight={sourceHeight*scale:F6} prefabScale={scale:F6} shapes={string.Join(",", names)}"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wrapper);
            }
        }

        private static float MeasureRestHeight(SkinnedMeshRenderer[] renderers)
        {
            float minimum = float.PositiveInfinity;
            float maximum = float.NegativeInfinity;
            // sharedMesh 保留审批站姿。导入器的默认骨姿可能来自第一段 FBX 动作。
            foreach (SkinnedMeshRenderer renderer in renderers)
            {
                foreach (Vector3 point in renderer.sharedMesh.vertices)
                {
                    float y = renderer.transform.TransformPoint(point).y;
                    minimum = Mathf.Min(minimum, y);
                    maximum = Mathf.Max(maximum, y);
                }
            }
            return maximum - minimum;
        }

        private static uint GetIndexCountSum(this Mesh mesh)
        {
            uint sum = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) sum += mesh.GetIndexCount(i);
            return sum;
        }
    }
}
