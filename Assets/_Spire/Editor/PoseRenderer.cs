using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// Renders single frames of clips for inspection. Reads Logs/pose_request.txt, one "key clip time" per line (time in
    /// seconds, or hit0 / hit1 ... for an impact frame), and writes one tile per line to Logs/poses/.
    /// </summary>
    public static class PoseRenderer
    {
        public static void Run()
        {
            ShaderUtil.allowAsyncCompilation = false;      // otherwise the first frames are drawn with stand-in shaders
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var library = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(SpireAnimatorBuilder.LibraryPath);
            Directory.CreateDirectory("Logs/poses");

            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.17f, 0.21f);
            cam.nearClipPlane = 0.1f;
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.intensity = 1.35f;
            sun.transform.rotation = Quaternion.Euler(38f, 24f, 0f);
            var fill = new GameObject("fill").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.6f, 0.72f, 1f);
            fill.intensity = 0.45f;
            fill.transform.rotation = Quaternion.Euler(20f, -55f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.43f, 0.50f);

            const int size = 384;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            int line = 0, done = 0;
            foreach (var row in File.ReadAllLines("Logs/pose_request.txt"))
            {
                var parts = row.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3) continue;
                var def = library.Find(parts[0]);
                var clip = def != null ? def.Find(parts[1]) : null;
                int index = line++;
                if (clip == null) { Debug.LogError("SPIRE no clip " + row); continue; }

                float time;
                if (parts[2].StartsWith("hit", StringComparison.Ordinal))
                {
                    var events = AnimationUtility.GetAnimationEvents(clip);
                    int n = int.Parse(parts[2].Substring(3), CultureInfo.InvariantCulture);
                    time = events.Length > 0 ? events[Mathf.Min(n, events.Length - 1)].time : clip.length * 0.5f;
                }
                else time = float.Parse(parts[2], CultureInfo.InvariantCulture);

                var go = UnityEngine.Object.Instantiate(def.prefab);
                clip.SampleAnimation(go, time);
                float h = def.height;
                float zoom = parts.Length > 3 ? float.Parse(parts[3], CultureInfo.InvariantCulture) : 1f;
                cam.orthographicSize = h * 0.82f * zoom;
                cam.transform.position = new Vector3(def.facing * h * 0.12f, h * (0.62f + 0.2f * (zoom - 1f)), -20f);

                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                if (done == 0) RenderPipeline.SubmitRenderRequest(cam, request);      // the very first draw can be wrong
                RenderPipeline.SubmitRenderRequest(cam, request);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes($"Logs/poses/{index:D4}.png", tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(go);
                done++;
            }
            Debug.Log($"SPIRE rendered {done} poses");
        }
    }
}
