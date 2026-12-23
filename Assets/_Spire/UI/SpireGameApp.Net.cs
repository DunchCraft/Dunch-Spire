using System;
using System.Threading.Tasks;
using Spire.Engine;
using Spire.Net;
using UnityEngine;

namespace Spire.UI
{
    /// <summary>Rooms: opening one, joining one, leaving, and taking up the saved run.</summary>
    public sealed partial class SpireGameApp
    {
        /// <summary>Keeps two copies of the game on one computer apart (the command line's -spireProfile).</summary>
        public static string Profile => SpireAutoPilot.Argument("-spireProfile");

        private static string Key(string name) => name + (Profile ?? "");

        /// <summary>Who this installation is to a host, so that coming back finds the same heroes.</summary>
        private static string ClientId
        {
            get
            {
                var id = PlayerPrefs.GetString(Key("spire.client"), "");
                if (id.Length == 0)
                {
                    id = Guid.NewGuid().ToString("N").Substring(0, 8);
                    PlayerPrefs.SetString(Key("spire.client"), id);
                    PlayerPrefs.Save();
                }
                return id;
            }
        }

        private static string SavedName => PlayerPrefs.GetString(Key("spire.name"), "");

        /// <summary>What the game is busy connecting to, or null.</summary>
        public string Connecting { get; private set; }

        public bool StillCamera
        {
            get => PlayerPrefs.GetInt("spire.camera", 0) == 1;
            set => PlayerPrefs.SetInt("spire.camera", value ? 1 : 0);
        }

        public void SetName(string name)
        {
            name = SpireSession.Clean(name);
            if (name == Session.Name || Session.Online) return;
            PlayerPrefs.SetString(Key("spire.name"), name);
            Session.Name = name;
            if (Session.Mine != null) Session.Mine.Name = name;
            if (State.Phase != SpirePhase.Lobby) return;
            var was = Me;
            foreach (var id in Local.ToArray())
            {
                var run = State.Players[id];
                if (run == null) continue;
                int n = int.TryParse(id.Substring(id.LastIndexOf('.') + 1), out var number) ? number : 1;
                Session.Submit(new SpireCommand { Kind = CommandKind.PickClass, Player = id, Arg = run.Cls, Name = name.Length == 0 ? "Hero " + n : n <= 1 ? name : name + " " + n });
            }
            Me = was;
            Refresh();
        }

        private static string Explain(Exception e)
        {
            Debug.LogWarning("SPIRE: " + e);
            var words = e.Message ?? e.GetType().Name;
            return "Could not connect: " + (words.Length > 160 ? words.Substring(0, 160) + "…" : words);
        }

        /// <summary>Opens a room with what is on this screen. local: on this computer only, for two copies side by side.</summary>
        public async Task<bool> Host(bool local = false, ushort port = LocalLoopbackTransport.DefaultPort)
        {
            if (Session.Online || Connecting != null) return false;
            var session = Session;
            Connecting = "Opening a room…";
            Refresh();
            try
            {
                ISpireTransport line = local ? LocalLoopbackTransport.Host(port) : (ISpireTransport)await UgsRelayTransport.HostAsync(Profile);
                if (this == null || session != Session) { line.Close(); return false; } // gone elsewhere meanwhile
                session.Open(line);
                return true;
            }
            catch (Exception e)
            {
                Toasts.Say(Explain(e));
                return false;
            }
            finally
            {
                Connecting = null;
                if (this != null) Refresh();
            }
        }

        public async Task<bool> Join(string code)
        {
            code = code?.Trim();
            if (string.IsNullOrEmpty(code)) { Toasts.Say("Type the host's room code first."); return false; }
            if (Session.Online || Connecting != null) return false;
            var session = Session;
            Connecting = "Joining…";
            Refresh();
            try
            {
                ISpireTransport line = code.StartsWith(LocalLoopbackTransport.CodePrefix, StringComparison.OrdinalIgnoreCase)
                    ? LocalLoopbackTransport.Join(code)
                    : (ISpireTransport)await UgsRelayTransport.JoinAsync(code, Profile);
                if (this == null || session != Session) { line.Close(); return false; }
                JoinThrough(line);
                return true;
            }
            catch (Exception e)
            {
                Toasts.Say(Explain(e));
                return false;
            }
            finally
            {
                Connecting = null;
                if (this != null) Refresh();
            }
        }

        /// <summary>Joins whoever is at the other end of this line.</summary>
        public void JoinThrough(ISpireTransport line)
        {
            var joined = SpireSession.Join(line, Session.Client, Session.Name, Application.version);
            Session.Close();
            Session = joined;
            Adopt();
        }

        public void Leave()
        {
            if (!Session.Online) return;
            NewLobby(NewSeed());
            Toasts.Say("You left the room.");
        }

        public bool Resume()
        {
            var save = SpireSaveManager.Load();
            if (save == null || !Session.IsHost) return false;
            if (!Session.Online && save.Client != Session.Client)
            {
                Session.Close();
                Session = new SpireSession(save.Client, Session.Name, 1) { Build = Application.version };
                Adopt();
            }
            Session.Load(save.State);
            return true;
        }
    }
}
