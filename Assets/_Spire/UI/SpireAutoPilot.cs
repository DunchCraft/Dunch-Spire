using System;
using System.Collections;
using System.IO;
using System.Linq;
using Spire.Data;
using Spire.Engine;
using Spire.Net;
using UnityEngine;

namespace Spire.UI
{
    /// <summary>
    /// Plays the game by itself when the command line asks, to check a built game from outside:
    ///   -spireAuto solo|host|join   -spireOut folder      (where the log, the pictures and the room code go)
    ///   -spireLocal                 (host on this computer instead of online)
    ///   -spireCode code             (join: the room; without it the code is read from the folder)
    ///   -spireSeconds n             (how long to play)     -spireProfile name (a second copy on one computer)
    /// Every machine logs "sequence fingerprint" after each change, so their runs can be compared line by line.
    /// Nothing here runs without -spireAuto, and it saves into the folder, never over the player's own run.
    /// </summary>
    public sealed class SpireAutoPilot : MonoBehaviour
    {
        private SpireGameApp app;
        private string mode, folder;
        private StreamWriter log;

        public static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        private static bool Flag(string name) => Environment.GetCommandLineArgs().Contains(name);

        public static void StartIfAsked(SpireGameApp app)
        {
            var mode = Argument("-spireAuto");
            if (mode == null) return;
            var pilot = app.gameObject.AddComponent<SpireAutoPilot>();
            pilot.app = app;
            pilot.mode = mode;
            pilot.folder = Argument("-spireOut") ?? Application.temporaryCachePath;
            SpireSaveManager.Folder = Path.Combine(pilot.folder, "save-" + mode);
        }

        private void Note(string words)
        {
            log.WriteLine(words);
            log.Flush();
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            log = new StreamWriter(Path.Combine(folder, mode + ".log"), false);
            Application.logMessageReceived += OnLog;
            float seconds = float.TryParse(Argument("-spireSeconds"), out var n) ? n : 45f;
            yield return new WaitForSeconds(1.5f);
            app.SetName(mode == "join" ? "Guest" : "Host");

            var codeFile = Path.Combine(folder, "code.txt");
            if (mode == "host")
            {
                if (File.Exists(codeFile)) File.Delete(codeFile);
                var opening = app.Host(Flag("-spireLocal"));
                while (!opening.IsCompleted) yield return null;
                if (!opening.Result) { Note("FAIL could not open a room: " + app.Toasts.Last); Application.Quit(1); yield break; }
                File.WriteAllText(codeFile + ".tmp", app.Session.Code);
                File.Move(codeFile + ".tmp", codeFile);
                Note("hosting");
            }
            else if (mode == "join")
            {
                var code = Argument("-spireCode");
                for (float waited = 0; code == null && waited < 90; waited += 0.5f)
                {
                    if (File.Exists(codeFile)) code = File.ReadAllText(codeFile).Trim();
                    else yield return new WaitForSeconds(0.5f);
                }
                if (code == null) { Note("FAIL no room code"); Application.Quit(1); yield break; }
                var joining = app.Join(code);
                while (!joining.IsCompleted) yield return null;
                for (float waited = 0; joining.Result && app.Session.Joining && waited < 30; waited += 0.25f) yield return new WaitForSeconds(0.25f);
                if (!joining.Result || app.Session.Joining) { Note("FAIL could not join: " + app.Toasts.Last); Application.Quit(1); yield break; }
                Note("joined");
            }
            Shot("1-lobby");
            app.PickClass(mode == "join" ? "cleric" : "warrior");

            if (mode != "join")
            {
                // the host waits for company before starting; alone, there is none to wait for
                for (float waited = 0; mode == "host" && app.State.Players.Count < 2 && waited < 90; waited += 0.25f) yield return new WaitForSeconds(0.25f);
                yield return new WaitForSeconds(2f);
                Shot("2-party");
                app.StartRun();
                Note("started with " + app.State.Players.Count);
            }

            var dice = new SpireRng((uint)mode.GetHashCode() | 1);
            int seen = -1, shots = 0;
            float until = Time.realtimeSinceStartup + seconds, next = 0, picture = Time.realtimeSinceStartup + 6;
            bool hosted = app.Session.IsHost;
            string told = null;
            bool lost = false;
            float lostShot = 0;
            while (Time.realtimeSinceStartup < until)
            {
                if (app.Session.HostLost != lost) { lost = app.Session.HostLost; lostShot = lost ? Time.realtimeSinceStartup + 3 : 0; Note($"hostLost={lost} at {Time.realtimeSinceStartup:0}s"); }
                if (lostShot > 0 && Time.realtimeSinceStartup > lostShot) { lostShot = 0; Shot("4-host-lost"); }
                if (app.Toasts.Last != told) { told = app.Toasts.Last; Note($"note at {Time.realtimeSinceStartup:0}s: {told}"); }
                if (app.Session.IsHost != hosted) { hosted = app.Session.IsHost; Note($"host={hosted} at {Time.realtimeSinceStartup:0}s"); }
                if (app.Session.Sequence != seen && !app.Session.Joining)
                {
                    seen = app.Session.Sequence;
                    Note($"{seen} {SpireJson.Fingerprint(app.State)} {app.State.Phase}");
                }
                if (Time.realtimeSinceStartup > next && !app.Busy && app.State.Phase != SpirePhase.Lobby)
                {
                    next = Time.realtimeSinceStartup + 0.6f;
                    foreach (var hero in app.Local.ToArray())
                    {
                        var command = SpireBot.Next(app.State, hero, dice, 0);
                        if (command != null) { app.Session.Submit(command); break; }
                    }
                }
                if (Time.realtimeSinceStartup > picture && shots < 3) { Shot("3-play-" + ++shots); picture += seconds / 4; }
                yield return null;
            }
            yield return new WaitForSeconds(mode == "host" ? 4f : 1f);
            if (!app.Session.Joining) Note($"{app.Session.Sequence} {SpireJson.Fingerprint(app.State)} {app.State.Phase}");
            Note($"DONE resyncs={app.Session.Resyncs} players={app.State.Players.Count} seats={app.Session.Seats.Count} host={app.Session.IsHost}");
            yield return new WaitForSeconds(1f);
            Application.Quit(0);
        }

        private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(folder, mode + "-" + name + ".png"));

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error) Note("ERROR " + message);
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            log?.Dispose();
        }
    }
}
