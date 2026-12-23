using System.IO;
using Spire.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Spire.EditorTools
{
    /// <summary>Lays out AnimationShowcase.unity: camera, lights, a flagged floor, a dim hall behind, and the stage.</summary>
    public static class SpireShowcaseBuilder
    {
        public const string ScenePath = "Assets/_Spire/Scenes/AnimationShowcase.unity";
        private const string Folder = "Assets/_Spire/Art/Stage/";

        [MenuItem("Spire/Build Animation Showcase Scene")]
        public static void Build()
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var floorMap = Texture("floor", 512, 512, Flagstones);
            var wallMap = Texture("hall", 1024, 512, Hall);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.fieldOfView = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.03f, 0.045f);
            cam.transform.position = new Vector3(0f, 6.7f, -15.2f);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 1.25f, 0.2f) - cam.transform.position);
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var shake = cam.gameObject.AddComponent<CameraShake>();
            cam.gameObject.AddComponent<AudioListener>();

            Sun("Key", new Color(1f, 0.93f, 0.84f), 1.35f, new Vector3(40f, 24f, 0f), true);
            Sun("Fill", new Color(0.56f, 0.68f, 1f), 0.5f, new Vector3(18f, -55f, 0f), false);
            Sun("Rim", new Color(1f, 0.6f, 0.34f), 0.55f, new Vector3(25f, 150f, 0f), false);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.40f, 0.41f, 0.50f);
            RenderSettings.skybox = null;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.02f, 1f);
            floor.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = new Vector3(34f, 16f, 1f);
            var stone = Material("floor", "Universal Render Pipeline/Lit", m =>
            {
                m.SetTexture("_BaseMap", floorMap);
                m.SetTextureScale("_BaseMap", new Vector2(6f, 3f));
                m.SetColor("_BaseColor", new Color(0.62f, 0.6f, 0.62f));
                m.SetFloat("_Smoothness", 0.18f);
            });
            floor.GetComponent<MeshRenderer>().sharedMaterial = stone;
            Object.DestroyImmediate(floor.GetComponent<Collider>());

            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.name = "Hall";
            wall.transform.position = new Vector3(0f, 2.2f, 9f);
            wall.transform.localScale = new Vector3(30f, 9.5f, 1f);
            wall.GetComponent<MeshRenderer>().sharedMaterial = Material("hall", "Universal Render Pipeline/Unlit", m => m.SetTexture("_BaseMap", wallMap));
            Object.DestroyImmediate(wall.GetComponent<Collider>());

            var volume = new GameObject("Post").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Profile();

            var stage = new GameObject("Stage");
            var choreographer = stage.AddComponent<CombatChoreographer>();
            choreographer.vfx = AssetDatabase.LoadAssetAtPath<VfxLibrary>(SpireVfxBuilder.LibraryPath);
            choreographer.characters = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(SpireAnimatorBuilder.LibraryPath);
            choreographer.shake = shake;
            var showcase = stage.AddComponent<AnimationShowcase>();
            showcase.characters = choreographer.characters;
            showcase.choreographer = choreographer;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("SPIRE built the showcase scene");
        }

        private static void Sun(string name, Color colour, float intensity, Vector3 angles, bool shadows)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = colour;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.7f;
            light.transform.rotation = Quaternion.Euler(angles);
        }

        private static Material Material(string name, string shader, System.Action<Material> set)
        {
            string path = Folder + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            if (fresh) m = new Material(Shader.Find(shader));
            set(m);
            if (fresh) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        private static VolumeProfile Profile()
        {
            string path = Folder + "showcase_volume.asset";
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null) return existing;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.value = 0.55f;
            bloom.threshold.value = 1.15f;
            bloom.scatter.value = 0.6f;
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.value = 0.27f;
            vignette.smoothness.value = 0.5f;
            foreach (var part in profile.components) AssetDatabase.AddObjectToAsset(part, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        // ------------------------------------------------------------ painted-by-numbers scenery

        private static Texture2D Texture(string name, int width, int height, System.Func<float, float, Color> pixel)
        {
            string path = Folder + name + ".png";
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            var data = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    data[y * width + x] = pixel((x + 0.5f) / width, (y + 0.5f) / height);
            tex.SetPixels(data);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static float Grain(float u, float v, float scale) =>
            Mathf.PerlinNoise(u * scale, v * scale) * 0.6f + Mathf.PerlinNoise(u * scale * 3.7f, v * scale * 3.7f) * 0.4f;

        private static Color Flagstones(float u, float v)
        {
            float row = v * 4f;
            float col = u * 4f + (Mathf.FloorToInt(row) % 2) * 0.5f;
            float edge = Mathf.Min(Mathf.Min(Mathf.Repeat(col, 1f), 1f - Mathf.Repeat(col, 1f)),
                Mathf.Min(Mathf.Repeat(row, 1f), 1f - Mathf.Repeat(row, 1f)));
            float tone = 0.20f + 0.07f * Mathf.PerlinNoise(Mathf.FloorToInt(col) % 4 * 7.3f, Mathf.FloorToInt(row) % 4 * 5.1f);
            tone += (Grain(u, v, 22f) - 0.5f) * 0.11f;
            tone *= Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(edge * 28f));
            return new Color(tone, tone * 0.97f, tone * 0.99f);
        }

        /// <summary>A dim vaulted hall: pillars, arches and two pools of torchlight.</summary>
        private static Color Hall(float u, float v)
        {
            float bay = Mathf.Repeat(u * 5f, 1f) - 0.5f;
            float brick = Mathf.Min(Mathf.Repeat(v * 14f, 1f), Mathf.Repeat(u * 22f + (Mathf.FloorToInt(v * 14f) % 2) * 0.5f, 1f));
            float tone = 0.085f + (Grain(u * 2f, v, 16f) - 0.5f) * 0.05f;
            tone *= brick < 0.06f ? 0.72f : 1f;

            float arch = v < 0.5f ? Mathf.Abs(bay) : new Vector2(bay, (v - 0.5f) * 1.25f).magnitude;
            if (arch < 0.30f) tone *= 0.38f;
            else if (arch < 0.35f) tone *= 1.35f;
            if (Mathf.Abs(bay) > 0.41f) tone *= 1.25f + 0.2f * Mathf.Cos((Mathf.Abs(bay) - 0.455f) * 60f);

            var colour = new Color(tone * 0.92f, tone * 0.94f, tone * 1.15f);
            foreach (float torch in new[] { 0.2f, 0.8f })
            {
                float d = new Vector2((u - torch) * 2f, v - 0.46f).magnitude;
                float glow = Mathf.Exp(-d * d * 55f) * 0.42f + Mathf.Exp(-d * d * 900f) * 0.9f;
                colour += new Color(1f, 0.52f, 0.18f) * glow;
            }
            return colour * Mathf.Lerp(0.55f, 1.05f, Mathf.Clamp01(v * 2.2f));
        }
    }
}
