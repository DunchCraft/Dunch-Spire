using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Spire.EditorTools
{
    /// <summary>The Windows player. From a command line: -executeMethod Spire.EditorTools.SpireBuild.Windows</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // the flag is only up inside one call
    public static class SpireBuild
    {
        public const string Folder = "Builds/Windows", Player = Folder + "/DunchSpire.exe";
        private const string Fonts = "Assets/_Spire/Art/Cards/Fonts";

        /// <summary>
        /// Set while Windows() builds. The template's inference package keeps shaders under Resources, so they would
        /// ship (and warn) although the game never calls it.
        /// </summary>
        internal static bool Building => building;
        private static bool building;

        /// <summary>The scene the game starts in was called Game before it had a lobby; renaming keeps its identity.</summary>
        public static void RenameScene()
        {
            const string was = "Assets/_Spire/Scenes/Game.unity";
            if (File.Exists(was) && !File.Exists(SpireGameBuilder.ScenePath))
            {
                var failed = AssetDatabase.MoveAsset(was, SpireGameBuilder.ScenePath);
                if (failed.Length > 0) throw new IOException(failed);
            }
            SpireGameBuilder.BuildAll();
        }

        [MenuItem("Spire/Build Windows Player")]
        public static void Windows()
        {
            PlayerSettings.runInBackground = true;   // a room goes on while the window is behind another
            PlayerSettings.resizableWindow = true;
            Directory.CreateDirectory(Folder);
            BuildReport report;
            building = true;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { SpireGameBuilder.ScenePath },
                    locationPathName = Player,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                });
            }
            finally { building = false; }
            var summary = report.summary;

            // the fonts' licences travel with them
            var licences = Directory.CreateDirectory(Path.Combine(Folder, "Licenses"));
            foreach (var file in Directory.GetFiles(Fonts, "*-OFL.txt"))
                File.Copy(file, Path.Combine(licences.FullName, Path.GetFileName(file)), true);

            Debug.Log($"SPIRE build {summary.result}: {summary.totalErrors} errors, {summary.totalWarnings} warnings, {summary.totalSize / (1024 * 1024)} MB, {Player}");
            foreach (var step in report.steps)
                foreach (var message in step.messages)
                    if (message.type == LogType.Warning || message.type == LogType.Error || message.type == LogType.Exception)
                        Debug.Log($"SPIRE build {message.type} in {step.name}: {message.content}");
            if (Application.isBatchMode) EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }

    /// <summary>Leaves the unused inference package's shaders out of the game's player.</summary>
    internal sealed class SpireUnusedShaders : IPreprocessShaders, IPreprocessComputeShaders
    {
        private const string Unused = "Packages/com.unity.ai.inference/";

        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data) => Strip(shader, data);

        public void OnProcessComputeShader(ComputeShader shader, string kernelName, IList<ShaderCompilerData> data) => Strip(shader, data);

        private static void Strip(Object shader, IList<ShaderCompilerData> data)
        {
            if (SpireBuild.Building && AssetDatabase.GetAssetPath(shader).StartsWith(Unused)) data.Clear();
        }
    }
}
