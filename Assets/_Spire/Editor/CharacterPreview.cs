using System;
using System.IO;
using Spire.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Spire.EditorTools
{
    /// <summary>
    /// Look test: stands a remade model from Assets/_Spire/Preview/ in a real arena beside the current one and renders
    /// it to Logs/preview/arena.png. Nothing here reaches the game.
    /// </summary>
    public static class CharacterPreview
    {
        private const string Folder = "Assets/_Spire/Preview/";
        private const string Name = "Warrior3D";
        private const string Hero = "hs_warrior";
        private const string ArenaKey = "general_0";
        private const float Yaw = -35f;      // three quarters on, turned toward the enemy's side
        private const float Tilt = -12f;     // the lean ArenaStageController gives every figure

        public static void Run()
        {
            ShaderUtil.allowAsyncCompilation = false;   // a stand-in shader would otherwise get photographed
            Import();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var art = AssetDatabase.LoadAssetAtPath<GameArt>(SpireGameBuilder.ArtPath);

            // camera, lights and look as SpireGameApp sets them up
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 80f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var volume = new GameObject("look").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = art.stageVolume;
            var key = Lamp(new Color(1f, 0.93f, 0.84f), 1.35f, new Vector3(40, 24, 0), true);
            Lamp(new Color(0.56f, 0.68f, 1f), 0.5f, new Vector3(18, -55, 0), false);
            Lamp(new Color(1f, 0.6f, 0.34f), 0.55f, new Vector3(25, 150, 0), false);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.fog = false;

            var stage = new GameObject("arena").AddComponent<ArenaStageController>();
            stage.art = art;
            stage.cam = cam;
            stage.keyLight = key;
            stage.Build();
            stage.SetArena(ArenaKey);

            var def = art.characters.Find(Hero);
            var now = UnityEngine.Object.Instantiate(def.prefab);
            def.clips[0].SampleAnimation(now, 0f);
            Stand(now, stage.PadPosition(ArenaStageController.LeftPads[3]));

            var pads = new[] { ArenaStageController.LeftPads[0], ArenaStageController.RightPads[0] };
            for (int i = 0; i < 2; i++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + Name + ".fbx"));
                var renderer = model.GetComponentInChildren<MeshRenderer>();
                renderer.sharedMaterial = Skin(i == 1);
                model.transform.localScale *= def.height / renderer.bounds.size.y;
                model.transform.rotation = Quaternion.Euler(0, Yaw, 0) * model.transform.rotation;
                Stand(model, stage.PadPosition(pads[i]));
            }

            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            int projectSamples = QualitySettings.antiAliasing;
            RenderPipeline.SubmitRenderRequest(cam, request);
            QualitySettings.antiAliasing = projectSamples;   // the render request leaves the project's setting changed
            RenderTexture.active = rt;
            var shot = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            shot.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory("Logs/preview");
            File.WriteAllBytes("Logs/preview/arena.png", shot.EncodeToPNG());
            Debug.Log("SPIRE preview rendered");
        }

        private static void Stand(GameObject figure, Vector3 at)
        {
            var holder = new GameObject("holder").transform;
            holder.SetPositionAndRotation(at, Quaternion.Euler(Tilt, 0, 0));
            figure.transform.SetParent(holder, false);
        }

        private static Light Lamp(Color colour, float intensity, Vector3 euler, bool shadows)
        {
            var light = new GameObject("lamp").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = colour;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.75f;
            light.transform.rotation = Quaternion.Euler(euler);
            return light;
        }

        private static Texture2D Map(string suffix) => AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + Name + suffix + ".png");

        /// <summary>painted: matte, with some of the colour showing whatever the light does, instead of shiny metal.</summary>
        private static Material Skin(bool painted)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetTexture("_BaseMap", Map("_Albedo"));
            m.SetTexture("_BumpMap", Map("_Normal"));
            m.EnableKeyword("_NORMALMAP");
            if (!painted)
            {
                m.SetTexture("_MetallicGlossMap", Map("_MaskMap"));
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", 1f);
                return m;
            }
            m.SetFloat("_Metallic", 0.2f);
            m.SetFloat("_Smoothness", 0.25f);
            m.SetTexture("_EmissionMap", Map("_Albedo"));
            m.SetColor("_EmissionColor", new Color(0.22f, 0.22f, 0.22f, 1f));
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        private static void Import()
        {
            AssetDatabase.Refresh();
            Texture("_Albedo", t => { });
            Texture("_Normal", t => t.textureType = TextureImporterType.NormalMap);
            Texture("_MaskMap", t =>
            {
                t.sRGBTexture = false;
                t.alphaSource = TextureImporterAlphaSource.FromInput;
                t.alphaIsTransparency = false;
            });
            var model = (ModelImporter)AssetImporter.GetAtPath(Folder + Name + ".fbx");
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.animationType = ModelImporterAnimationType.None;
            model.bakeAxisConversion = true;
            model.importCameras = false;
            model.importLights = false;
            model.SaveAndReimport();
        }

        private static void Texture(string suffix, Action<TextureImporter> set)
        {
            var t = (TextureImporter)AssetImporter.GetAtPath(Folder + Name + suffix + ".png");
            set(t);
            t.SaveAndReimport();
        }
    }
}
