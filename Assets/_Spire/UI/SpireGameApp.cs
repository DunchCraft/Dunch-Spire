using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;
using Spire.Engine;
using Spire.Net;
using Spire.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Spire.UI
{
    /// <summary>
    /// The game on screen. Every choice goes to the session, which applies it here (alone, or as the host) or sends it to
    /// the host; what comes back is played on the stage and the screens are kept in step. Several heroes can share one
    /// screen: the one in control passes on by itself. Other players' doings are drawn in without disturbing what this
    /// player has in hand.
    /// </summary>
    public sealed partial class SpireGameApp : MonoBehaviour, ISessionView
    {
        public GameArt art;
        /// <summary>0: a new run every time.</summary>
        public uint seed;

        public Camera stageCamera { get; private set; }
        public Camera uiCamera { get; private set; }
        public ArenaStageController Stage { get; private set; }
        public SpireAudioController Sound { get; private set; }
        public CombatChoreographer Actions { get; private set; }
        public CardSpace Cards { get; private set; }

        public LobbyScreen Lobby { get; private set; }
        public CombatHudController Hud { get; private set; }
        public MapScreenController Map { get; private set; }
        public ShopDeskController Shop { get; private set; }
        public RoomScreens Rooms { get; private set; }
        public CardGridModal Grid { get; private set; }
        public TopBar Bar { get; private set; }
        public DevSandbox Sandbox { get; private set; }
        public PlayersModal Players { get; private set; }
        public SettingsModal Settings { get; private set; }
        public Toasts Toasts { get; private set; }

        public SpireSession Session { get; private set; }
        public SpireState State => Session.State;
        /// <summary>The heroes played at this screen, in the order they joined.</summary>
        public readonly List<string> Local = new List<string>();
        /// <summary>The one whose hand is showing.</summary>
        public string Me { get; private set; }
        /// <summary>True while the enemies act or a fight's last blows are shown: nothing can be chosen.</summary>
        public bool Busy { get; private set; }
        /// <summary>What the last room choice answered.</summary>
        public string LastMessage { get; private set; }

        public PlayerRun MyRun => Me != null ? State.Players[Me] : null;

        /// <summary>A run is under way that this player has no hero in yet: they pick one and join at the next room.</summary>
        public bool Picking => State.Phase != SpirePhase.Lobby && State.Phase != SpirePhase.Victory && State.Phase != SpirePhase.Defeat && MyRun == null;
        /// <summary>Which screen is up: the run's own, or the hero picker.</summary>
        public SpirePhase Showing => Session.Joining || Picking ? SpirePhase.Lobby : State.Phase;

        private readonly List<string> pending = new List<string>();   // heroes at this screen with no class yet
        private readonly HashSet<int> inFlight = new HashSet<int>();  // cards sent to the host and not yet back
        private readonly Queue<IEnumerator> shows = new Queue<IEnumerator>();
        private bool showing;
        private string sceneKey, drawn;
        private CameraShake shake;
        private float shakeReach, shakeRoll;
        private SpirePhase? sceneWas;

        // ------------------------------------------------------------ set up

        private void Awake()
        {
            Application.runInBackground = true; // the others go on playing while this window is behind another
            UiKit.Init(art);
            BuildCameras();
            BuildStage();
            BuildScreens();
            NewLobby(seed != 0 ? seed : NewSeed());
            SpireAutoPilot.StartIfAsked(this);
        }

        private void OnDestroy() => Session?.Close();

        private void OnEnable() => Application.wantsToQuit += MayQuit;
        private void OnDisable() => Application.wantsToQuit -= MayQuit;

        /// <summary>Closing the game leaves the room first: without that the others wait a long while for a new host.</summary>
        private bool MayQuit()
        {
            if (Session == null || !Session.Online) return true;
            StartCoroutine(QuitAfter(Session.Close()));
            return false;
        }

        private static IEnumerator QuitAfter(System.Threading.Tasks.Task leaving)
        {
            float latest = Time.realtimeSinceStartup + 3;
            // always a frame first: asking to quit again while this request is still being refused does nothing
            do yield return null;
            while (!leaving.IsCompleted && Time.realtimeSinceStartup < latest);
            Application.Quit();
        }

        private void BuildCameras()
        {
            var bars = new GameObject("Bars").AddComponent<Camera>();   // black outside the 16:9 picture
            bars.transform.SetParent(transform, false);
            bars.depth = -10;
            bars.clearFlags = CameraClearFlags.SolidColor;
            bars.backgroundColor = Color.black;
            bars.cullingMask = 0;

            int ui = LayerMask.NameToLayer("UI");
            stageCamera = new GameObject("Stage camera") { tag = "MainCamera" }.AddComponent<Camera>();
            stageCamera.transform.SetParent(transform, false);
            stageCamera.clearFlags = CameraClearFlags.SolidColor;
            stageCamera.backgroundColor = Color.black;
            stageCamera.nearClipPlane = 0.3f;
            stageCamera.farClipPlane = 80f;
            stageCamera.cullingMask = ~(1 << ui);
            stageCamera.gameObject.AddComponent<AudioListener>();
            var data = stageCamera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;

            uiCamera = new GameObject("Interface camera").AddComponent<Camera>();
            uiCamera.transform.SetParent(transform, false);
            uiCamera.fieldOfView = 30f;
            uiCamera.nearClipPlane = 0.1f;
            uiCamera.farClipPlane = 40f;
            uiCamera.cullingMask = 1 << ui;
            uiCamera.clearFlags = CameraClearFlags.Depth;
            var over = uiCamera.GetUniversalAdditionalCameraData();
            over.renderType = CameraRenderType.Overlay;
            over.renderPostProcessing = false;
            data.cameraStack.Add(uiCamera);

            var volume = new GameObject("Stage look").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.sharedProfile = art.stageVolume;

            if (EventSystem.current == null)
            {
                var events = new GameObject("Events");
                events.transform.SetParent(transform, false);
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
        }

        private Light Lamp(string name, Color colour, float intensity, Vector3 euler, bool shadows)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.rotation = Quaternion.Euler(euler);
            light.type = LightType.Directional;
            light.color = colour;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.75f;
            return light;
        }

        private void BuildStage()
        {
            var key = Lamp("Key light", new Color(1f, 0.93f, 0.84f), 1.35f, new Vector3(40, 24, 0), true);
            Lamp("Fill light", new Color(0.56f, 0.68f, 1f), 0.5f, new Vector3(18, -55, 0), false);
            Lamp("Rim light", new Color(1f, 0.6f, 0.34f), 0.55f, new Vector3(25, 150, 0), false);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.40f, 0.41f, 0.50f);
            RenderSettings.fog = false;

            shake = stageCamera.gameObject.AddComponent<CameraShake>();
            shakeReach = shake.maxOffset;
            shakeRoll = shake.maxRoll;
            Actions = new GameObject("Choreographer").AddComponent<CombatChoreographer>();
            Actions.transform.SetParent(transform, false);
            Actions.vfx = art.vfx;
            Actions.characters = art.characters;
            Actions.shake = shake;

            Stage = new GameObject("Arena").AddComponent<ArenaStageController>();
            Stage.transform.SetParent(transform, false);
            Stage.art = art;
            Stage.cam = stageCamera;
            Stage.choreographer = Actions;
            Stage.keyLight = key;
            Stage.Build();

            Sound = new GameObject("Audio").AddComponent<SpireAudioController>();
            Sound.transform.SetParent(transform, false);
            Sound.art = art;

            Cards = new GameObject("Cards").AddComponent<CardSpace>();
            Cards.transform.SetParent(transform, false);
            Cards.cam = uiCamera;
            Cards.library = art.cards;
        }

        private T Screen_<T>(string name, int order) where T : SpireScreen
        {
            var screen = new GameObject(name).AddComponent<T>();
            screen.transform.SetParent(transform, false);
            screen.Init(this, name, order);
            return screen;
        }

        private void BuildScreens()
        {
            Tooltip.Current = new Tooltip(transform, uiCamera);
            Lobby = Screen_<LobbyScreen>("Lobby", 4);
            Hud = Screen_<CombatHudController>("Combat", 2);
            Rooms = Screen_<RoomScreens>("Room", 6);
            Shop = Screen_<ShopDeskController>("Shop", 3);
            Map = Screen_<MapScreenController>("Map", 100);
            Bar = Screen_<TopBar>("Top bar", 120);
            Grid = Screen_<CardGridModal>("Card grid", 300);
            Sandbox = Screen_<DevSandbox>("Sandbox", 380);
            Players = Screen_<PlayersModal>("Players", 390);
            Settings = Screen_<SettingsModal>("Settings", 400);
            Toasts = Screen_<Toasts>("Notices", 500);
            Toasts.Show(true);
        }

        private void Update()
        {
            Session.Update(Time.unscaledTimeAsDouble);

            // keep the picture 16:9, with bars on other screens
            var rect = new Rect(0, 0, 1, 1);
            if (stageCamera.targetTexture == null && Screen.height > 0)
            {
                const float want = 16f / 9f;
                float have = (float)Screen.width / Screen.height;
                rect = have > want ? new Rect((1 - want / have) / 2, 0, want / have, 1) : new Rect(0, (1 - have / want) / 2, 1, have / want);
            }
            stageCamera.rect = rect;
            uiCamera.rect = rect;

            bool still = StillCamera;
            shake.maxOffset = still ? 0 : shakeReach;
            shake.maxRoll = still ? 0 : shakeRoll;
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            if (still || Showing == SpirePhase.Shop) Stage.Pointer = Vector2.zero;   // the desk must not slide under its goods
            else if (mouse != null)
            {
                var at = mouse.position.ReadValue();
                Stage.Pointer = new Vector2(at.x / Mathf.Max(1, Screen.width) * 2 - 1, at.y / Mathf.Max(1, Screen.height) * 2 - 1);
            }

            if (keys != null)
            {
                if (keys.f3Key.wasPressedThisFrame) ToggleSandbox();
                if (keys.escapeKey.wasPressedThisFrame) Escape();
            }
            // someone the party stopped waiting for is back as soon as they touch anything
            if (Session.Online && Session.Mine?.Away == true &&
                ((mouse != null && mouse.leftButton.wasPressedThisFrame) || (keys != null && keys.anyKey.wasPressedThisFrame)))
                Session.Here();
        }

        private void Escape()
        {
            if (Settings.Visible) Settings.Show(false);
            else if (Players.Visible) Players.Show(false);
            else if (Sandbox.Visible) Sandbox.Show(false);
            else if (Grid.Visible && State.Combat?.Heroes[Me]?.Scry.Count > 0) return;
            else if (Grid.Visible) Grid.Close();
            else Settings.Show(true);
        }

        public void ToggleSandbox()
        {
            if (!Sandbox.Visible && !Session.IsHost) { Toasts.Say("Only the host can open the sandbox."); return; }
            Sandbox.Show(!Sandbox.Visible);
        }

        // ------------------------------------------------------------ heroes at this screen

        public static uint NewSeed() => (uint)DateTime.Now.Ticks;

        private bool IsMine(string hero) => SpireSession.Owner(hero) == Session.Client;
        private static int Number(string hero) => int.TryParse(hero.Substring(hero.LastIndexOf('.') + 1), out var n) ? n : 0;

        private string FreeHero()
        {
            for (int n = 1; ; n++)
            {
                var id = Session.Client + "." + n;
                if (!State.Players.Has(id) && !pending.Contains(id)) return id;
            }
        }

        /// <summary>Who plays at this screen: this player's heroes in the run, and any still choosing.</summary>
        private void SyncLocal()
        {
            pending.RemoveAll(id => State.Players.Has(id) || !IsMine(id));
            Local.Clear();
            Local.AddRange(State.Players.Keys.Where(IsMine));
            Local.AddRange(pending);
            if (Local.Count == 0)
            {
                var id = FreeHero();
                pending.Add(id);
                Local.Add(id);
            }
            Local.Sort((a, b) => Number(a).CompareTo(Number(b)));
            if (!Local.Contains(Me) || (!State.Players.Has(Me) && State.Players.Keys.Any(IsMine) && State.Phase != SpirePhase.Lobby))
                Me = Local.FirstOrDefault(State.Players.Has) ?? Local[0];
        }

        /// <summary>What a hero is called: the one picked, or what it would be if picked now.</summary>
        public string NameFor(string hero)
        {
            var run = State.Players[hero];
            if (run != null) return run.Name;
            string name = Session.Name;
            if (string.IsNullOrEmpty(name) && Session.Online && Session.Mine != null) name = "Player " + Session.Mine.Order;
            if (string.IsNullOrEmpty(name)) return "Hero " + Number(hero);
            return Number(hero) <= 1 ? name : name + " " + Number(hero);
        }

        // ------------------------------------------------------------ commands

        private void Adopt()
        {
            Session.View = this;
            Session.Persist = st => SpireSaveManager.Save(st, Session.Client);
            StopShows();
            pending.Clear();
            inFlight.Clear();
            Me = null;
            LastMessage = null;
            SyncLocal();
            Stage.Clear();
            Hud.Forget();
            sceneWas = null;
            Refresh();
        }

        /// <summary>A fresh lobby of one's own. Any room is left first.</summary>
        public void NewLobby(uint newSeed)
        {
            Session?.Close();
            Session = new SpireSession(ClientId, SavedName, newSeed) { Build = Application.version };
            Adopt();
        }

        /// <summary>A further hero at this screen. They join the run once they have picked a class.</summary>
        public void AddHero()
        {
            var id = FreeHero();
            pending.Add(id);
            SyncLocal();
            Me = id;
            if (Visible(Lobby)) Refresh();
        }

        public void RemoveHero(string id)
        {
            if (Local.Count <= 1 || State.Phase != SpirePhase.Lobby) return;
            if (!pending.Remove(id)) Session.Submit(new SpireCommand { Kind = CommandKind.LeaveLobby, Target = id });
            SyncLocal();
            Refresh();
        }

        public void Control(string id)
        {
            if (Busy || !Local.Contains(id) || Me == id) return;
            Me = id;
            LastMessage = null;
            Hud.Forget();
            Refresh();
        }

        private bool Submit(CommandKind kind, int number = 0, string arg = null, string target = null) =>
            Session.Submit(new SpireCommand { Kind = kind, Player = Me, Number = number, Arg = arg, Target = target });

        public void PickClass(string cls)
        {
            if (Busy) return;
            Session.Submit(new SpireCommand { Kind = CommandKind.PickClass, Player = Me, Name = NameFor(Me), Arg = cls });
        }

        public bool StartRun() => Session.Submit(new SpireCommand { Kind = CommandKind.StartRun });
        public void NewRun() => Session.Submit(new SpireCommand { Kind = CommandKind.NewRun });
        public void Vote(int node) { if (!Busy) Submit(CommandKind.Vote, node); }
        public void GoWithVotes() => Session.Submit(new SpireCommand { Kind = CommandKind.GoWithVotes });
        public void EndTurn() { if (!Busy) Submit(CommandKind.EndTurn); }
        public void TakeBackTurn() { if (!Busy) Submit(CommandKind.TakeBackTurn); }
        public void ChooseCurse(int which) => Submit(CommandKind.ChooseCurse, which);
        public void FinishScry(int[] discard) => Session.Submit(new SpireCommand { Kind = CommandKind.FinishScry, Player = Me, Numbers = discard });
        public void UsePotion(int slot) { if (!Busy && State.Combat != null) Submit(CommandKind.UsePotion, slot); }

        /// <summary>Plays the card with this key from the hand in control. target is "e:uid", "h:id" or null.</summary>
        public bool PlayCard(int key, string target)
        {
            var c = State.Combat;
            if (Busy || c == null || State.Phase != SpirePhase.Combat || inFlight.Contains(key)) return false;
            if (c.Heroes[Me]?.Hand.Find(x => x.Key == key) == null) return false;
            bool sent = Submit(CommandKind.PlayCard, key, null, target);
            if (sent && !Session.IsHost) inFlight.Add(key);
            return sent;
        }

        /// <summary>A choice in a room (see CommandKind.Room). Returns the room's answer, or null when nothing changed.</summary>
        public string Room(string what, string arg = null)
        {
            if (Busy || !Submit(CommandKind.Room, 0, what, arg)) return null;
            return LastMessage ?? "";
        }

        // ------------------------------------------------------------ what happened

        private sealed class Snapshot
        {
            public SpirePhase Phase;
            public CombatState Fight;
            public CardFace Face;
            public List<string> Living, Demons;
            public List<Move> Moves;
        }

        object ISessionView.Before(SpireCommand command)
        {
            var was = new Snapshot { Phase = State.Phase, Fight = State.Combat };
            var c = State.Combat;
            if (c == null) return was;
            if (command.Kind == CommandKind.PlayCard)
            {
                var h = c.Heroes[command.Player];
                var card = h?.Hand.Find(x => x.Key == command.Number);
                if (card == null) return was;
                was.Face = CombatRules.FaceOf(h, card);
                was.Living = c.LivingEnemies().Select(e => e.TargetKey).ToList();
                was.Demons = h.Demons.Select((d, i) => h.TargetKey + "/d" + i + "/" + d.Id).ToList();
            }
            else if (command.Kind == CommandKind.Advance && State.Phase == SpirePhase.Combat) was.Moves = Moves(c);
            return was;
        }

        private string Next(Func<string, bool> needs) => Local.Contains(Me) && needs(Me) ? Me : Local.FirstOrDefault(needs) ?? Me;

        void ISessionView.After(SpireCommand command, object before, string message)
        {
            var was = (Snapshot)before;
            bool mine = command.Player != null && IsMine(command.Player);
            var kind = command.Kind;
            SyncLocal();

            switch (kind)
            {
                case CommandKind.PickClass:
                    if (mine) Sound.Effect("click");
                    break;
                case CommandKind.StartRun:
                    if (State.Players.Keys.Any(IsMine)) pending.Clear();
                    SyncLocal();
                    Me = Local[0];
                    Sound.Effect("horn", 0.5f);
                    break;
                case CommandKind.NewRun:
                    SyncLocal();
                    Me = Local[0];
                    Stage.Clear();
                    Hud.Forget();
                    break;
                case CommandKind.Vote:
                    if (!mine) break;
                    Sound.Effect("click");
                    Me = Next(id => State.Players.Has(id) && !State.Votes.Has(id));
                    break;
                case CommandKind.EndTurn:
                    if (!mine) break;
                    Sound.Effect("click");
                    Me = Next(id => { var h = State.Combat?.Heroes[id]; return h != null && h.Hp > 0 && !h.Done; });
                    break;
                case CommandKind.TakeBackTurn:
                    if (mine) Sound.Effect("click");
                    break;
                case CommandKind.PlayCard:
                    if (mine) inFlight.Remove(command.Number);
                    ShowCard(command, was, mine);
                    return;
                case CommandKind.UsePotion:
                    if (mine) Sound.Effect("heal");
                    if (State.Phase != SpirePhase.Combat) Show(FinishFight(was.Fight, 0.2f));
                    else
                    {
                        if (mine) Refresh(); else Redraw();
                        if (!Busy) Hud.Floats(was.Fight);
                    }
                    return;
                case CommandKind.Room:
                    if (!mine) break;
                    var what = command.Arg ?? "";
                    Sound.Effect(what.StartsWith("buy", StringComparison.Ordinal) || what == "remove" ? "coin" : what == "heal" ? "heal" : "click");
                    LastMessage = message;
                    if (what == "done") Me = Next(id => State.Players.Has(id) && !State.Players[id].Waiting && !State.Done[id]);
                    break;
                case CommandKind.Advance:
                    if (was.Phase == SpirePhase.Combat)
                    {
                        Show(EnemyTurn(was.Fight, was.Moves));
                        return;
                    }
                    Me = Next(id => State.Players.Has(id) && !State.Players[id].Waiting);
                    LastMessage = null;
                    Hud.Forget();
                    break;
            }
            if (Busy) return;   // what is being shown draws everything when it ends
            if (mine || kind == CommandKind.StartRun || kind == CommandKind.NewRun || kind == CommandKind.Advance || kind == CommandKind.Dev) Refresh();
            else Redraw();
        }

        private void ShowCard(SpireCommand command, Snapshot was, bool mine)
        {
            var c = was.Fight;
            var face = was.Face;
            if (c == null || face == null) return;
            Sound.Effect(face.Type == CardType.Attack ? "attack" : face.Type == CardType.Spell ? "spell" : face.HealsOrShields ? "block" : "click", mine ? 1f : 0.7f);
            string minion = face.Anim == AnimVerb.SacrificeDemon && was.Demons.Count > 0 ? was.Demons[0] : null;
            if (mine && command.Player == Me) Hud.Played(command.Number);
            float wait = Stage.PlayCard("h:" + command.Player, face, command.Target, was.Living, minion);
            if (State.Phase != SpirePhase.Combat) Show(FinishFight(c, wait));
            else
            {
                if (mine && !Busy) Hud.RefreshHand();
                StartCoroutine(Impact(c, minion != null ? wait + 0.6f : wait));
            }
        }

        private IEnumerator Impact(CombatState c, float wait)
        {
            yield return new WaitForSeconds(wait);
            if (State.Combat != c || Busy || Showing != SpirePhase.Combat) yield break;
            Hud.Refresh();
            Bar.Refresh();
            Hud.Floats(c);
        }

        /// <summary>Things that must be seen through before anything else is drawn, one after another.</summary>
        private void Show(IEnumerator show)
        {
            shows.Enqueue(show);
            Busy = true;
            if (!showing) StartCoroutine(RunShows());
        }

        private IEnumerator RunShows()
        {
            showing = true;
            while (shows.Count > 0) yield return shows.Dequeue();
            showing = false;
            Busy = false;
            var c = State.Combat;
            if (State.Phase == SpirePhase.Combat && c != null) Me = Next(id => { var h = c.Heroes[id]; return h != null && h.Hp > 0 && !h.Done; });
            else Me = Next(id => State.Players.Has(id));
            SyncLocal();
            Refresh();
        }

        private void StopShows()
        {
            StopAllCoroutines();
            shows.Clear();
            showing = false;
            Busy = false;
        }

        private IEnumerator FinishFight(CombatState c, float wait)
        {
            Hud.RefreshHand();
            yield return new WaitForSeconds(wait);
            Stage.Sync(State, c, Me);
            Hud.Refresh();
            Hud.Floats(c);
            yield return new WaitForSeconds(1.6f);
            Sound.Effect(State.Phase == SpirePhase.Defeat ? "defeat" : "victory");
        }

        private struct Move
        {
            public string Key, Kind;
            public List<string> Targets;
            public bool Charged, Broken, Enraged, Skip;
        }

        private List<Move> Moves(CombatState c) => c.LivingEnemies().Where(e => e.Intent != null).Select(e =>
        {
            bool breath = e.Intent.Kind == "C", broken = breath && e.DamageThisTurn >= e.Intent.Threshold;
            return new Move
            {
                Key = e.TargetKey, Kind = e.Intent.Kind,
                Targets = CombatRules.IntentTargets(State, e).Select(h => h.TargetKey).ToList(),
                Charged = breath && !broken, Broken = broken,
                Enraged = e.Intent.Kind == "W" && e.Intent.TurnsLeft <= 1,
                Skip = e.Status["stun"] != 0 || e.Status["poison"] + e.Status["burn"] + e.Status["pain"] + e.Status["bleed"] >= e.Hp
            };
        }).ToList();

        private IEnumerator EnemyTurn(CombatState c, List<Move> moves)
        {
            Hud.EnemyTurn();
            yield return new WaitForSeconds(0.3f);
            bool shown = false;
            foreach (var move in moves)
            {
                if (move.Skip) continue;
                float hit = Stage.PlayIntent(move.Key, move.Kind, move.Targets, move.Charged, move.Broken, move.Enraged);
                yield return new WaitForSeconds(Mathf.Clamp(hit, 0.15f, 1f));
                Sound.Effect(move.Kind == "b" || move.Kind == "bs" || move.Kind == "W" ? "block" : move.Targets.Count > 0 && (move.Kind == "a" || move.Kind == "A" || move.Kind == "ab" || move.Kind == "d" || move.Charged) ? "attack" : "spell", 0.7f);
                if (!shown) { Hud.Floats(c); shown = true; }
                yield return new WaitForSeconds(0.25f);
            }
            if (!shown) Hud.Floats(c);
            if (State.Combat != c || State.Phase != SpirePhase.Combat) yield return FinishFight(c, 0.2f);
            else Sound.Effect("draw");
        }

        // ------------------------------------------------------------ from the room

        void ISessionView.Replaced()
        {
            StopShows();
            inFlight.Clear();
            LastMessage = null;
            SyncLocal();
            Stage.Clear();
            Hud.Forget();
            sceneWas = null;
            Refresh();
        }

        void ISessionView.SeatsChanged()
        {
            if (Session.IsHost) inFlight.Clear();   // just taken over: what was sent to the old host never arrived
            Redraw();
        }
        void ISessionView.Notice(string words) => Toasts.Say(words);

        void ISessionView.Refused(string why)
        {
            inFlight.Clear();
            Toasts.Say(why);
            if (!Busy && Showing == SpirePhase.Combat) Hud.Refresh();   // the card goes back to the hand
        }

        void ISessionView.Closed(string why)
        {
            NewLobby(NewSeed());
            Toasts.Say(why);
        }

        // ------------------------------------------------------------ screens

        private static bool Visible(SpireScreen s) => s != null && s.Visible;

        /// <summary>Whoever plays this hero is at their screen, as far as the room knows.</summary>
        public bool Present(string hero) => Session.Present(SpireSession.Owner(hero));

        /// <summary>Heroes in the order their players arrived, and as each player added them.</summary>
        public IEnumerable<string> InOrder(IEnumerable<string> ids) => ids.OrderBy(id => Session.SeatOf(SpireSession.Owner(id))?.Order ?? int.MaxValue).ThenBy(Number);

        /// <summary>The party is still waiting for this hero to do something.</summary>
        public bool Waits(string hero) => Session.Present(SpireSession.Owner(hero)) && State.Players.Has(hero) && !State.Players[hero].Waiting && !State.Done[hero];

        /// <summary>The arena for where the party is, as the web game picks it.</summary>
        public static string ArenaKey(SpireState st)
        {
            var c = st.Combat;
            if (c != null && c.Kind == "boss")
            {
                var boss = c.Enemies.Find(e => e.Def.IsBoss);
                if (boss != null) return "boss_" + boss.Id;
            }
            if (c != null && c.Kind == "elite")
            {
                var elite = c.Enemies.Find(e => e.Def.IsElite);
                if (elite != null) return "elite_" + elite.Id.Replace("el_", "");
            }
            int row = Mathf.Max(0, st.Pos != null ? st.Pos.Row : 0), i = Mathf.Max(0, st.Pos != null ? st.Pos.Node : 0);
            return "general_" + (st.Act * 3 + row * 2 + i) % 10;
        }

        private void SetScene()
        {
            var phase = Showing;
            // the shop's picture has to match the table drawn over it, so no grading there
            stageCamera.GetUniversalAdditionalCameraData().renderPostProcessing = phase != SpirePhase.Shop;
            if (phase != SpirePhase.Rest) Stage.ClearFire();
            if (phase != SpirePhase.Shop && phase != SpirePhase.Event && phase != SpirePhase.Lobby) Stage.NoGuest();
            switch (phase)
            {
                case SpirePhase.Lobby:
                    if (sceneWas != SpirePhase.Lobby) Stage.Clear();   // the hero being looked at stays put
                    Stage.SetArena("general_0", 0.55f, false);
                    break;
                case SpirePhase.Map:
                    Stage.Clear();
                    Stage.SetArena("general_0", 0.55f, false);
                    break;
                case SpirePhase.Combat:
                    Stage.SetArena(ArenaKey(State));
                    Stage.Sync(State, State.Combat, Me);
                    break;
                case SpirePhase.Shop:
                    Stage.Clear();
                    Stage.SetPicture(art.shopDesk);
                    // the Fence stands behind the table, which is drawn again in front of him
                    Stage.Guest("n_fence", new Vector2(0.638f, 0.36f), 0.83f);
                    break;
                case SpirePhase.Rest:
                    Stage.SetArena(ArenaKey(State), 0.12f);
                    Stage.Party(State, Me);
                    Stage.Campfire(new Vector2(0.56f, 0.34f));
                    break;
                case SpirePhase.Event:
                    Stage.SetArena(ArenaKey(State), 0.1f);
                    Stage.Party(State, Me);
                    var meet = SpireCatalog.Events.Find(State.EventId);
                    if (meet != null) Stage.Guest(meet.ArtKey, new Vector2(0.86f, 0.32f), 0.80f);   // clear of the party and the panel
                    break;
                default:
                    Stage.SetArena(Stage.ArenaKey ?? ArenaKey(State), 0.2f);
                    break;
            }
            sceneWas = phase;
        }

        /// <summary>Changes when the party is somewhere else.</summary>
        private string SceneKey() => $"{Showing}|{State.Phase}|{State.Act}|{State.Pos?.Row}|{State.Pos?.Node}|{State.EventId}|{(State.Combat != null ? State.Combat.GetHashCode() : 0)}";

        /// <summary>Changes when anything a room screen or the top bar shows has changed.</summary>
        private string Look()
        {
            var run = MyRun;
            var offer = State.Offers[Me];
            var party = State.Players.Keys.Select(id => $"{id}:{State.Done[id]}:{Waits(id)}:{State.Players[id].Hp}:{State.Players[id].Waiting}");
            return $"{Me}|{LastMessage}|{Session.IsHost}|{Session.Seats.Count}|{(run != null ? SpireJson.Write(run) : "")}|{(offer != null ? SpireJson.Write(offer) : "")}|" +
                   $"{string.Join(",", party)}|{string.Join(",", State.Votes.Keys.Select(id => id + State.Votes[id]))}|{State.ForceVote}";
        }

        /// <summary>Everything, from the start: a new place, or this player's own doing.</summary>
        public void Refresh()
        {
            var phase = Showing;
            Tooltip.Current?.Clear();
            Grid.Show(false);
            SetScene();
            Lobby.Show(phase == SpirePhase.Lobby);
            Hud.Show(phase == SpirePhase.Combat);
            Map.Show(phase == SpirePhase.Map);
            Shop.Show(phase == SpirePhase.Shop);
            Rooms.Show(phase == SpirePhase.Reward || phase == SpirePhase.Chest || phase == SpirePhase.Rest || phase == SpirePhase.Event
                       || phase == SpirePhase.Victory || phase == SpirePhase.Defeat);
            Bar.Show(phase != SpirePhase.Lobby);
            Sound.Want(phase == SpirePhase.Combat ? (State.Combat.Kind == "boss" ? "boss" : "fight") : null);
            sceneKey = SceneKey();
            drawn = Look();
            RefreshModals();
        }

        /// <summary>
        /// Draws in what someone else did. Only what changed is redrawn: a card being dragged, an open pile and the thing
        /// being looked at stay as they are.
        /// </summary>
        public void Redraw()
        {
            if (Busy) return;
            if (SceneKey() != sceneKey) { Refresh(); return; }
            var phase = Showing;
            if (phase == SpirePhase.Lobby) Lobby.Refresh();
            else if (phase == SpirePhase.Combat)
            {
                Hud.Refresh();
                Bar.Refresh();
                if (Map.Visible) Map.Refresh();
            }
            else
            {
                if (phase == SpirePhase.Rest || phase == SpirePhase.Event) Stage.Party(State, Me);
                var look = Look();
                if (look != drawn)
                {
                    drawn = look;
                    if (Map.Visible) Map.Refresh();
                    if (Shop.Visible) Shop.Refresh();
                    if (Rooms.Visible) Rooms.Refresh();
                    Bar.Refresh();
                }
            }
            RefreshModals();
        }

        private void RefreshModals()
        {
            if (Players.Visible) Players.Refresh();
            if (Sandbox.Visible) Sandbox.Refresh();
        }
    }
}
