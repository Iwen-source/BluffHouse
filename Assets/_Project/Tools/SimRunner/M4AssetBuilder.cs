#nullable enable

using System;
using System.Collections.Generic;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BluffHouse.Tools
{
    /// <summary>M4 美术/音频/URP 管线资产构建器：配置纹理规范、创建 URP 资产、VolumeProfile、AudioBank 与 4 角色 Prefab。</summary>
    public static class M4AssetBuilder
    {
        private const string UrpDir = "Assets/_Project/Settings/URP";
        private const string CardsDir = "Assets/_Project/Art/Cards";
        private const string EnvDir = "Assets/_Project/Art/Environment";
        private const string CharDir = "Assets/_Project/Art/Characters";
        private const string UiDir = "Assets/_Project/Art/UI";
        private const string AudioDir = "Assets/_Project/Audio";

        /// <summary>构建并保存全部 M4 共享资产，返回构建结果集供 TableSceneBuilder 直接序列化引用。</summary>
        public static M4BuiltAssets BuildAllAssets()
        {
            ConfigureTextureImporters();
            EnsureUrpPipelineAssigned();
            VolumeProfile profile = BuildPostProcessProfile();
            AudioBank audioBank = BuildAudioBank();
            AudioMixer audioMixer = AudioMixerAssetBuilder.BuildOrRebuildMixer();

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("找不到 URP/Lit 着色器");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit") ?? throw new InvalidOperationException("找不到 URP/Unlit 着色器");

            Material cardMat = CreateOrUpdateMaterial(CardsDir + "/Mat_CardAtlas.mat", urpUnlit, LoadTex(CardsDir + "/CardAtlas.png"), Color.white, 0f, 0f);
            Material feltMat = CreateOrUpdateMaterial(EnvDir + "/Mat_TableFelt.mat", urpLit, LoadTex(EnvDir + "/TableFelt.png"), TavernLightingBuilder.FeltColor, TavernLightingBuilder.FeltSmoothness, 0f);
            TavernLightingBuilder.ConfigureFelt(feltMat);
            Material woodMat = CreateOrUpdateMaterial(EnvDir + "/Mat_WoodDark.mat", urpLit, LoadTex(EnvDir + "/WoodGrain.png"), new Color(0.75f, 0.65f, 0.58f), 0.35f, 0.05f);
            Material wallMat = CreateOrUpdateMaterial(EnvDir + "/Mat_TavernWall.mat", urpLit, LoadTex(EnvDir + "/WallBrick.png"), new Color(0.85f, 0.78f, 0.72f), 0.18f, 0f);
            Material neonMat = CreateOrUpdateMaterial(EnvDir + "/Mat_NeonSign.mat", urpUnlit, LoadTex(EnvDir + "/NeonSign.png"), new Color(1.6f, 1.35f, 1.25f, 1f), 0f, 0f);
            Material brassMat = CreateOrUpdateMaterial(EnvDir + "/Mat_BrassLamp.mat", urpLit, null, new Color(0.78f, 0.58f, 0.24f), 0.72f, 0.85f);
            Material steelMat = CreateOrUpdateMaterial(EnvDir + "/Mat_GunSteel.mat", urpLit, null, new Color(0.24f, 0.25f, 0.28f), 0.78f, 0.90f);

            GameObject[] charPrefabs = BuildCharacterPrefabs(urpLit);
            TextAsset? locCsv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Settings/Localization/Loc_zh-Hans.csv");
            Sprite? roundedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(UiDir + "/RoundedPanel.png");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return new M4BuiltAssets(profile, audioBank, audioMixer, cardMat, feltMat, woodMat, wallMat, neonMat, brassMat, steelMat, charPrefabs, locCsv, roundedSprite);
        }

        private static void ConfigureTextureImporters()
        {
            ConfigureDefaultTex(CardsDir + "/CardAtlas.png", 2048);
            ConfigureDefaultTex(EnvDir + "/TableFelt.png", 512);
            ConfigureDefaultTex(EnvDir + "/WoodGrain.png", 512);
            ConfigureDefaultTex(EnvDir + "/WallBrick.png", 512);
            ConfigureDefaultTex(EnvDir + "/NeonSign.png", 512);
            ConfigureDefaultTex(CharDir + "/Tex_Bartender.png", 1024);
            ConfigureDefaultTex(CharDir + "/Tex_Gambler.png", 1024);
            ConfigureDefaultTex(CharDir + "/Tex_Lady.png", 1024);
            ConfigureDefaultTex(CharDir + "/Tex_Elder.png", 1024);

            TextureImporter? uiImp = AssetImporter.GetAtPath(UiDir + "/RoundedPanel.png") as TextureImporter;
            if (uiImp != null)
            {
                uiImp.textureType = TextureImporterType.Sprite;
                uiImp.spriteImportMode = SpriteImportMode.Single;
                uiImp.spriteBorder = new Vector4(12f, 12f, 12f, 12f);
                uiImp.mipmapEnabled = false;
                uiImp.maxTextureSize = 256;
                uiImp.SaveAndReimport();
            }
        }

        private static void ConfigureDefaultTex(string assetPath, int maxSize)
        {
            TextureImporter? imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp == null) return;
            imp.textureType = TextureImporterType.Default;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = maxSize;
            imp.SaveAndReimport();
        }

        private static void EnsureUrpPipelineAssigned()
        {
            EnsureFolder(UrpDir);
            string rendererPath = UrpDir + "/BluffHouse_URP_Renderer.asset";
            string pipelinePath = UrpDir + "/BluffHouse_URP_Asset.asset";

            UniversalRendererData? rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, rendererPath);
            }

            UniversalRenderPipelineAsset? pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(rendererData);
                pipeline.supportsHDR = true;
                pipeline.msaaSampleCount = 2;
                pipeline.shadowDistance = 12f;
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int currentLevel = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }

            QualitySettings.SetQualityLevel(currentLevel, false);
            EditorUtility.SetDirty(pipeline);
        }

        private static VolumeProfile BuildPostProcessProfile()
        {
            EnsureFolder(UrpDir);
            string path = UrpDir + "/TablePostProcessProfile.asset";
            VolumeProfile? profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 0.95f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.45f;

            if (!profile.TryGet(out Vignette vignette)) vignette = profile.Add<Vignette>(true);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.38f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.35f;

            if (!profile.TryGet(out ColorAdjustments colorAdj)) colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = 0.15f;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 14f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = -6f;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static AudioBank BuildAudioBank()
        {
            EnsureFolder(AudioDir);
            string path = AudioDir + "/AudioBank.asset";
            AudioBank? bank = AssetDatabase.LoadAssetAtPath<AudioBank>(path);
            if (bank == null)
            {
                bank = ScriptableObject.CreateInstance<AudioBank>();
                AssetDatabase.CreateAsset(bank, path);
            }

            List<SfxEntry> entries = new List<SfxEntry>
            {
                MakeEntry(SfxId.Deal, "sfx_deal.wav", 0.75f),
                MakeEntry(SfxId.CardHover, "sfx_card_hover.wav", 0.45f),
                MakeEntry(SfxId.CardSelect, "sfx_card_select.wav", 0.75f),
                MakeEntry(SfxId.CardPlay, "sfx_card_play.wav", 0.90f),
                MakeEntry(SfxId.CardFlip, "sfx_card_flip.wav", 0.85f),
                MakeEntry(SfxId.Challenge, "sfx_challenge.wav", 1.00f),
                MakeEntry(SfxId.TimerTick, "sfx_timer_tick.wav", 0.65f),
                MakeEntry(SfxId.ButtonClick, "sfx_button_click.wav", 0.55f),
                MakeEntry(SfxId.RoundReset, "sfx_round_reset.wav", 0.70f),
                MakeEntry(SfxId.Victory, "sfx_victory.wav", 0.90f),
                MakeEntry(SfxId.Defeat, "sfx_defeat.wav", 0.90f),
                MakeEntry(SfxId.Pass, "sfx_pass.wav", 0.70f),
                MakeEntry(SfxId.RouletteSpin, "sfx_roulette_spin.wav", 0.95f),
                MakeEntry(SfxId.RouletteOpen, "sfx_roulette_open.wav", 0.85f),
                MakeEntry(SfxId.RouletteHeartbeat, "sfx_roulette_heartbeat.wav", 1.00f),
                MakeEntry(SfxId.RouletteDryFire, "sfx_roulette_dryfire.wav", 0.95f),
                MakeEntry(SfxId.RouletteGunshot, "sfx_roulette_gunshot.wav", 1.00f),
                MakeEntry(SfxId.RouletteShell, "sfx_roulette_shell.wav", 0.80f)
            };

            AudioClip? ambient = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/Ambient/amb_bar.wav");
            AudioClip? music = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/Music/bgm_table_bass.wav");
            bank.SetAssets(entries, ambient, music);
            EditorUtility.SetDirty(bank);
            return bank;
        }

        private static GameObject[] BuildCharacterPrefabs(Shader urpLit)
        {
            (string id, string tex, string locKey, Color tint, bool hat)[] specs =
            {
                ("Char_Bartender", "Tex_Bartender.png", "char.bartender", new Color(0.90f, 0.88f, 0.86f), false),
                ("Char_Gambler", "Tex_Gambler.png", "char.gambler", new Color(0.98f, 0.90f, 0.82f), true),
                ("Char_Lady", "Tex_Lady.png", "char.lady", new Color(0.98f, 0.88f, 0.90f), true),
                ("Char_Elder", "Tex_Elder.png", "char.elder", new Color(0.92f, 0.90f, 0.84f), false)
            };

            GameObject[] prefabs = new GameObject[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                Material mat = CreateOrUpdateMaterial(CharDir + "/Mat_" + specs[i].id + ".mat", urpLit, LoadTex(CharDir + "/" + specs[i].tex), specs[i].tint, 0.25f, 0.05f);
                GameObject root = new GameObject(specs[i].id);
                GameObject torsoPivot = new GameObject("TorsoPivot");
                torsoPivot.transform.SetParent(root.transform, false);
                torsoPivot.transform.localPosition = new Vector3(0f, 0.62f, 0f);

                CreateStyledPart(PrimitiveType.Capsule, "Torso", torsoPivot.transform, new Vector3(0f, 0.22f, 0f), new Vector3(0.42f, 0.28f, 0.26f), mat);
                CreateStyledPart(PrimitiveType.Cube, "Shoulders", torsoPivot.transform, new Vector3(0f, 0.36f, 0f), new Vector3(0.50f, 0.14f, 0.24f), mat);

                GameObject headPivot = new GameObject("HeadPivot");
                headPivot.transform.SetParent(torsoPivot.transform, false);
                headPivot.transform.localPosition = new Vector3(0f, 0.54f, 0f);
                CreateStyledPart(PrimitiveType.Sphere, "Head", headPivot.transform, Vector3.zero, new Vector3(0.24f, 0.27f, 0.24f), mat);
                if (specs[i].hat)
                {
                    CreateStyledPart(PrimitiveType.Cylinder, "HatBrim", headPivot.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.34f, 0.018f, 0.34f), mat);
                    CreateStyledPart(PrimitiveType.Cylinder, "HatCrown", headPivot.transform, new Vector3(0f, 0.18f, 0f), new Vector3(0.22f, 0.07f, 0.22f), mat);
                }

                GameObject playOrigin = new GameObject("PlayOrigin");
                playOrigin.transform.SetParent(root.transform, false);
                playOrigin.transform.localPosition = new Vector3(0f, 0.84f, 0.34f);

                SeatView view = root.AddComponent<SeatView>();
                view.Configure(i, specs[i].locKey, torsoPivot.transform, headPivot.transform, playOrigin.transform);

                string prefabPath = CharDir + "/" + specs[i].id + ".prefab";
                prefabs[i] = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                UnityEngine.Object.DestroyImmediate(root);
            }

            return prefabs;
        }

        private static SfxEntry MakeEntry(SfxId id, string wavName, float scale)
        {
            AudioClip? clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/Sfx/" + wavName);
            return new SfxEntry(id, clip, scale);
        }

        private static Material CreateOrUpdateMaterial(string path, Shader shader, Texture2D? mainTex, Color color, float smoothness, float metallic)
        {
            Material? mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", color);
            if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void CreateStyledPart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Collider? col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Texture2D? LoadTex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        private static void EnsureFolder(string assetDir)
        {
            string[] parts = assetDir.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }

    /// <summary>M4 构建产物引用集合。</summary>
    public sealed class M4BuiltAssets
    {
        public VolumeProfile PostProcessProfile { get; }
        public AudioBank AudioBank { get; }
        public AudioMixer AudioMixer { get; }
        public Material CardAtlasMaterial { get; }
        public Material TableFeltMaterial { get; }
        public Material WoodMaterial { get; }
        public Material WallMaterial { get; }
        public Material NeonMaterial { get; }
        public Material BrassMaterial { get; }
        public Material SteelMaterial { get; }
        public GameObject[] CharacterPrefabs { get; }
        public TextAsset? LocalizationCsv { get; }
        public Sprite? RoundedUiSprite { get; }

        public M4BuiltAssets(
            VolumeProfile profile, AudioBank bank, AudioMixer mixer, Material cardMat, Material feltMat, Material woodMat,
            Material wallMat, Material neonMat, Material brassMat, Material steelMat,
            GameObject[] charPrefabs, TextAsset? locCsv, Sprite? roundedSprite)
        {
            PostProcessProfile = profile; AudioBank = bank; AudioMixer = mixer; CardAtlasMaterial = cardMat;
            TableFeltMaterial = feltMat; WoodMaterial = woodMat; WallMaterial = wallMat;
            NeonMaterial = neonMat; BrassMaterial = brassMat; SteelMaterial = steelMat;
            CharacterPrefabs = charPrefabs; LocalizationCsv = locCsv; RoundedUiSprite = roundedSprite;
        }
    }
}
