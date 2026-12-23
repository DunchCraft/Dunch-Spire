using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Spire.EditorTools.Cards;
using Spire.UI;
using Spire.View;
using Spire.View.Cards;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Spire.EditorTools
{
    /// <summary>
    /// Sets the game up from the imported art: import settings, the GameArt asset with its stage materials and look,
    /// 4x anti-aliasing, and the SpireLaunch scene the game starts in. Safe to run again.
    /// </summary>
    public static class SpireGameBuilder
    {
        private const string Art = "Assets/_Spire/Art/", Game = Art + "Game/";
        public const string ArtPath = Game + "GameArt.asset";
        public const string ScenePath = "Assets/_Spire/Scenes/SpireLaunch.unity";
        private const string PipelinePath = "Assets/Settings/PC_RPAsset.asset";

        [Serializable] private sealed class ArenaInfo { public string key; public float[] floor, accent; }
        [Serializable] private sealed class ArenaList { public ArenaInfo[] arenas; }

        [MenuItem("Spire/Build Game Scene")]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            Imports();
            Directory.CreateDirectory(Game);
            var art = Gather();
            Quality();
            Scene(art);
            AssetDatabase.SaveAssets();
            Debug.Log($"SPIRE game scene built: {art.arenas.Length} arenas, {art.mapIcons.Length} map icons, {art.sounds.Length} sounds.");
        }

        // ------------------------------------------------------------ import settings

        private static IEnumerable<string> Files(string folder, string pattern) =>
            Directory.GetFiles(Art + folder, pattern).Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal);

        private static void Picture(string path, int size, bool mips, bool alpha)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            bool right = settings.npotScale == TextureImporterNPOTScale.None && settings.mipmapEnabled == mips && importer.maxTextureSize == size
                         && settings.wrapMode == TextureWrapMode.Clamp && settings.alphaIsTransparency == alpha
                         && importer.textureCompression == TextureImporterCompression.CompressedHQ;
            if (right) return;
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = mips;
            importer.maxTextureSize = size;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = alpha;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        private static void Sound(string path, AudioCompressionFormat format)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var settings = importer.defaultSampleSettings;
            if (settings.loadType == AudioClipLoadType.DecompressOnLoad && settings.compressionFormat == format && !importer.loadInBackground) return;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;   // the loops are scheduled to the sample
            settings.compressionFormat = format;
            settings.quality = 0.8f;
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = false;
            importer.SaveAndReimport();
        }

        private static void Imports()
        {
            foreach (var p in Files("Arenas", "*.jpg")) Picture(p, 2048, false, false);
            foreach (var p in Files("Screens", "*.jpg")) Picture(p, 4096, false, false);
            foreach (var p in Files("MapIcons", "*.png")) Picture(p, 256, true, true);
            foreach (var p in Files("Portraits", "*.png")) Picture(p, 1024, true, true);
            foreach (var p in Files("Audio", "*.mp3")) Sound(p, AudioCompressionFormat.Vorbis);
            foreach (var p in Files("Audio", "*.wav")) Sound(p, AudioCompressionFormat.ADPCM);
        }

        // ------------------------------------------------------------ the art asset

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new FileNotFoundException($"SPIRE: no {typeof(T).Name} at {path}");
            return asset;
        }

        private static Material Mat(string name, string shader, Action<Material> set)
        {
            string path = Game + name + ".mat";
            var found = Shader.Find(shader);
            if (found == null) throw new FileNotFoundException("SPIRE: no shader " + shader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(found);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = found;
            set(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static VolumeProfile Look()
        {
            const string path = Game + "StageLook.asset";
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);   // made only here
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.6f);
            bloom.scatter.Override(0.62f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.24f);
            vignette.smoothness.Override(0.45f);
            foreach (var part in profile.components) AssetDatabase.AddObjectToAsset(part, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static GameArt Gather()
        {
            var art = AssetDatabase.LoadAssetAtPath<GameArt>(ArtPath);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<GameArt>();
                AssetDatabase.CreateAsset(art, ArtPath);
            }

            var list = JsonUtility.FromJson<ArenaList>(File.ReadAllText(Art + "Arenas/arenas.json"));
            art.arenas = list.arenas.Select(a => new GameArt.Arena
            {
                key = a.key,
                picture = Load<Texture2D>(Art + "Arenas/" + a.key + ".jpg"),
                floor = new Color(a.floor[0], a.floor[1], a.floor[2]),
                accent = new Color(a.accent[0], a.accent[1], a.accent[2])
            }).ToArray();
            GameArt.Picture[] Pictures(string folder) => Files(folder, "*.png")
                .Select(p => new GameArt.Picture { key = Path.GetFileNameWithoutExtension(p), texture = Load<Texture2D>(p) }).ToArray();
            art.mapIcons = Pictures("MapIcons");
            art.portraits = Pictures("Portraits");
            art.shopDesk = Load<Texture2D>(Art + "Screens/shop_desk.jpg");
            art.map = Load<Texture2D>(Art + "Screens/map.jpg");
            art.windowFrame = Load<Texture2D>(Art + "Screens/window_frame.jpg");
            art.musicFight = Load<AudioClip>(Art + "Audio/spire_fight.mp3");
            art.musicBoss = Load<AudioClip>(Art + "Audio/spire_boss.mp3");
            art.sounds = Files("Audio", "sfx_*.wav")
                .Select(p => new GameArt.Sound { key = Path.GetFileNameWithoutExtension(p).Substring(4), clip = Load<AudioClip>(p) }).ToArray();
            art.titleFont = Load<Font>(SpireCardBuilder.Root + "/Fonts/Cinzel-Variable.ttf");
            art.bodyFont = Load<Font>(SpireCardBuilder.Root + "/Fonts/Alegreya-Variable.ttf");
            art.textShaders = new[] { "TextMeshPro/Mobile/Distance Field", "TextMeshPro/Sprite" }
                .Select(name => Shader.Find(name) ?? throw new FileNotFoundException("SPIRE: no shader " + name)).ToArray();

            art.arenaMaterial = Mat("Arena", "Spire/Arena", m =>
            {
                m.SetFloat("_Exposure", 1.35f);
                m.SetFloat("_Gamma", 1.12f);
            });
            art.pedestalMaterial = Mat("Pedestal", "Universal Render Pipeline/Lit", m =>
            {
                m.SetFloat("_Smoothness", 0.12f);
                m.SetFloat("_Metallic", 0f);
            });
            art.runeMaterial = Mat("Rune", "Universal Render Pipeline/Lit", m =>
            {
                m.SetFloat("_Smoothness", 0.1f);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            });
            art.emberMaterial = Mat("Ember", "Spire/VFX/Particle", m =>
            {
                m.SetTexture("_MainTex", Load<Texture2D>(Art + "VFX/Textures/glow.png"));
                m.SetFloat("_SrcBlend", 5);
                m.SetFloat("_DstBlend", 1);
            });

            art.characters = Load<CharacterLibrary>(SpireAnimatorBuilder.LibraryPath);
            art.vfx = Load<VfxLibrary>(SpireVfxBuilder.LibraryPath);
            art.cards = Load<CardLibrary>(SpireCardBuilder.LibraryPath);
            art.stageVolume = Look();
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            return art;
        }

        // ------------------------------------------------------------ settings and scene

        private static void Quality()
        {
            var pipeline = Load<UniversalRenderPipelineAsset>(PipelinePath);
            pipeline.msaaSampleCount = 4;
            pipeline.supportsHDR = true;
            EditorUtility.SetDirty(pipeline);
        }

        private static void Scene(GameArt art)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = new GameObject("Spire").AddComponent<SpireGameApp>();
            app.art = AssetDatabase.LoadAssetAtPath<GameArt>(ArtPath);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            scenes.AddRange(EditorBuildSettings.scenes.Where(s => s.path != ScenePath));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
