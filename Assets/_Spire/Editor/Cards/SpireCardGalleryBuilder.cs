using System.IO;
using Spire.View;
using Spire.View.Cards;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Spire.EditorTools.Cards
{
    /// <summary>Lays out CardGallery.unity: a camera square on to a table of cards.</summary>
    public static class SpireCardGalleryBuilder
    {
        public const string ScenePath = "Assets/_Spire/Scenes/CardGallery.unity";

        [MenuItem("Spire/Build Card Gallery Scene")]
        public static void Build()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.fieldOfView = 20f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.055f, 0.048f, 0.062f);
            cam.transform.position = new Vector3(0f, 0f, -26.5f);
            cam.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.gameObject.AddComponent<AudioListener>();

            var gallery = new GameObject("Gallery").AddComponent<CardGallery>();
            gallery.library = AssetDatabase.LoadAssetAtPath<CardLibrary>(SpireCardBuilder.LibraryPath);
            gallery.view = cam;
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("SPIRE built " + ScenePath);
        }
    }
}
