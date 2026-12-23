using System;
using System.IO;
using Spire.Engine;
using UnityEngine;

namespace Spire.Net
{
    public sealed class SaveFile
    {
        public int Version;
        public string Client; // whose heroes are "this screen's" when the run is taken up again
        public SpireState State;
    }

    /// <summary>The run under way, kept on disk after everything that happens in it, so it outlasts a restart.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // only tests set Folder, and they put it back
    public static class SpireSaveManager
    {
        public const string FileName = "af_spire_run_v6.json";

        /// <summary>Where the file goes instead of the player's data folder (tests, so they never touch a real run).</summary>
        public static string Folder;

        private static string FilePath => Path.Combine(Folder ?? Application.persistentDataPath, FileName);

        public static bool Exists => File.Exists(FilePath);

        /// <summary>A run under way is written, a finished one is removed, and a lobby leaves the last one be.</summary>
        public static void Save(SpireState st, string client)
        {
            if (st == null || st.Phase == SpirePhase.Lobby) return;
            if (st.Phase == SpirePhase.Victory || st.Phase == SpirePhase.Defeat) { Delete(); return; }
            try
            {
                string path = FilePath, next = path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(next, SpireJson.Write(new SaveFile { Version = SpireState.Version, Client = client, State = st }));
                if (File.Exists(path)) File.Replace(next, path, null);
                else File.Move(next, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("SPIRE: the run could not be saved: " + e.Message);
            }
        }

        /// <summary>The saved run, or null when there is none that this version can read.</summary>
        public static SaveFile Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                var save = SpireJson.Read<SaveFile>(File.ReadAllText(FilePath));
                return save != null && save.Version == SpireState.Version && save.State != null ? save : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("SPIRE: the saved run could not be read: " + e.Message);
                return null;
            }
        }

        public static void Delete()
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("SPIRE: " + e.Message); }
        }
    }
}
