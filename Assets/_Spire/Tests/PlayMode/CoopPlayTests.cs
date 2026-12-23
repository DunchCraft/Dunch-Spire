#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;
using Spire.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Spire.Tests
{
    /// <summary>Step 6 through the real interface: a second player on the line, saves, settings and the sandbox.</summary>
    public sealed partial class GameFlowTests
    {
        private SpireSession other;   // the player who is not at this screen

        private IEnumerator Pump(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                other?.Update(Time.unscaledTimeAsDouble);
                yield return null;
            }
        }

        /// <summary>Until nothing is being acted out, keeping the other player's line moving.</summary>
        private IEnumerator Settle()
        {
            yield return Pump(10);
            for (int i = 0; i < 900 && app.Busy; i++) yield return Pump(1);
            Assert.IsFalse(app.Busy, "the game stayed busy");
            yield return Pump(20);
        }

        /// <summary>Waits for something that has to cross a slow line: headless frames are far shorter than its delay.</summary>
        private IEnumerator Until(System.Func<bool> done, string what)
        {
            double end = Time.unscaledTimeAsDouble + 15;
            while (!done() && Time.unscaledTimeAsDouble < end) yield return Pump(1);
            Assert.IsTrue(done(), what);
        }

        private static SpireCommand Command(CommandKind kind, string hero, int number = 0, string arg = null, string target = null) =>
            new SpireCommand { Kind = kind, Player = hero, Name = "Ben", Number = number, Arg = arg, Target = target };

        private bool Sandbox(string what, string target = null) =>
            app.Session.Submit(new SpireCommand { Kind = CommandKind.Dev, Arg = what, Target = target, Player = app.Me });

        private void Agreed(string when)
        {
            Assert.AreEqual(SpireJson.Fingerprint(app.State), SpireJson.Fingerprint(other.State), when + ": the two copies differ");
            Assert.AreEqual(0, app.Session.Resyncs + other.Resyncs, when + ": a copy had to be sent again");
        }

        [UnityTest]
        public IEnumerator ATeammatePlaysWhileACardIsInHand()
        {
            yield return Load(1920, 1080);
            app.NewLobby(12345);
            var hub = new InMemoryHub(3);
            app.Session.Open(hub.Host());
            other = SpireSession.Join(hub.Join(), "ben", "Ben", Application.version);
            yield return Pump(10);
            Assert.IsFalse(other.Joining, "Ben was not let in");

            yield return Click("class-warrior");
            other.Submit(Command(CommandKind.PickClass, "ben.1", 0, "mage"));
            yield return Pump(10);
            Assert.IsTrue(Shown("Ben · Wizard"), "the other player's hero is not on the roster");
            yield return Picture("lobby_coop", true);

            yield return Click("btn-start");
            yield return Pump(20);
            Assert.AreEqual(SpirePhase.Map, other.State.Phase);
            int node = RunRules.Choices(app.State)[0];
            yield return Click("node-" + node);
            Assert.IsTrue(Shown("Still to vote: Ben"), "the map does not say who it waits for");
            other.Submit(Command(CommandKind.Vote, "ben.1", node));
            yield return Settle();
            Assert.AreEqual(SpirePhase.Combat, app.State.Phase);
            if (app.State.Combat.CurseChoice != null) { app.ChooseCurse(0); other.Submit(Command(CommandKind.ChooseCurse, "ben.1")); }
            Sandbox("card", "w_strike");
            yield return Settle();
            Agreed("at the start of the fight");

            // lift a card and hold it over an enemy
            var mine = app.State.Combat.Heroes[app.Me];
            int key = mine.Hand.Last(c => c.Id == "w_strike").Key;
            var foe = app.State.Combat.LivingEnemies().First();
            var held = (app.Hud.HandHit(key)).gameObject;
            var drag = Pointer(ScreenOf(app.Hud.HandHit(key)));
            drag.dragging = true;
            ExecuteEvents.Execute(held, drag, ExecuteEvents.beginDragHandler);
            drag.position = ScreenOf(app.Hud.UnitHit(foe.TargetKey));
            ExecuteEvents.Execute(held, drag, ExecuteEvents.dragHandler);
            yield return Pump(5);
            var view = app.Hud.HandView(key);
            Assert.AreEqual(key, app.Hud.DraggedCard);

            // Ben attacks, then ends his turn, while it is held
            var theirs = other.State.Combat.Heroes["ben.1"];
            var attack = theirs.Hand.First(c => CombatRules.FaceOf(theirs, c).Target == CardTarget.Enemy && CombatRules.WhyNot(other.State, "ben.1", c, CombatRules.FindTarget(other.State.Combat, foe.TargetKey)).Length == 0);
            string seen = app.Hud.FloatLog;
            int hp = foe.Hp + foe.Armor;
            other.Submit(Command(CommandKind.PlayCard, "ben.1", attack.Key, null, foe.TargetKey));
            yield return Pump(90);
            var now = app.State.Combat.Enemies.First(e => e.TargetKey == foe.TargetKey);
            Assert.Less(now.Hp + now.Armor, hp, "Ben's attack did not land here");
            Assert.AreNotEqual(seen, app.Hud.FloatLog, "no numbers rose from Ben's attack");
            other.Submit(Command(CommandKind.EndTurn, "ben.1"));
            yield return Pump(30);
            StringAssert.Contains("✔", Find("party-ben.1").GetComponent<Button>().GetComponentsInChildren<TMPro.TMP_Text>().Last().text, "Ben's party frame does not show him ready");
            Assert.AreEqual(key, app.Hud.DraggedCard, "the other player's turn made me let go of my card");
            Assert.AreSame(view, app.Hud.HandView(key), "the held card was rebuilt");
            Assert.IsTrue(held != null && held.activeInHierarchy);
            yield return Picture("combat_coop", true);

            // and it still lands where it is dropped
            drag.position = ScreenOf(app.Hud.UnitHit(foe.TargetKey));
            ExecuteEvents.Execute(held, drag, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(held, drag, ExecuteEvents.endDragHandler);
            yield return Pump(60);
            Assert.IsFalse(app.State.Combat.Heroes[app.Me].Hand.Any(c => c.Key == key), "the held card was not played");

            int turn = app.State.Combat.Turn;
            yield return Click("btn-end-turn");
            yield return Settle();
            Assert.AreEqual(turn + 1, app.State.Combat.Turn, "the enemies did not take their turn");
            Agreed("after the enemies' turn");

            yield return Click("btn-party");
            yield return Picture("players", true);
            yield return Click("btn-remove-ben");
            yield return Pump(10);
            Assert.IsTrue(app.Session.SeatOf("ben").Away);
            Assert.IsTrue(Shown("💤 away"));
            yield return Click("btn-players-close");
            yield return Click("btn-end-turn");
            yield return Settle();
            Assert.AreEqual(turn + 2, app.State.Combat.Turn, "the party still waits for the player who was removed");
        }

        [UnityTest]
        public IEnumerator ALateJoinerPicksAClassAndComesInAtTheNextRoom()
        {
            yield return Load(1920, 1080);
            app.NewLobby(7);
            var hub = new InMemoryHub(5);
            other = new SpireSession("ann", "Ann", 11) { Build = Application.version };
            other.Open(hub.Host());
            other.Submit(Command(CommandKind.PickClass, "ann.1", 0, "warrior"));
            other.Submit(new SpireCommand { Kind = CommandKind.StartRun });
            other.Submit(Command(CommandKind.Vote, "ann.1", RunRules.Choices(other.State)[0]));
            Assert.AreEqual(SpirePhase.Combat, other.State.Phase);

            app.JoinThrough(hub.Join());
            yield return Pump(20);
            Assert.IsFalse(app.Session.Joining);
            Assert.AreEqual(SpirePhase.Lobby, app.Showing, "a newcomer should be asked for a class");
            Assert.IsTrue(Shown("A run is under way"));
            yield return Click("class-mage");
            yield return Pump(20);
            Assert.IsTrue(app.State.Players[app.Me].Waiting);
            Assert.AreEqual(1, app.State.Combat.Heroes.Count, "the newcomer inflated the fight");
            Assert.IsTrue(Shown("You join at the next room"));
            yield return Picture("late_join");

            other.Submit(new SpireCommand { Kind = CommandKind.Dev, Arg = "rest", Player = "ann.1" });
            yield return Pump(30);
            Assert.AreEqual(SpirePhase.Rest, app.State.Phase);
            Assert.IsFalse(app.State.Players[app.Me].Waiting);
            yield return Click("btn-heal");
            yield return Pump(20);
            Agreed("at the camp");
        }

        /// <summary>This screen is the guest: choices go to the host and are drawn when they come back.</summary>
        [UnityTest]
        public IEnumerator AGuestPlaysInSomeoneElsesRoom()
        {
            yield return Load(1920, 1080);
            app.NewLobby(7);
            var hub = new InMemoryHub(9) { MinDelay = 0.1, MaxDelay = 0.3 };
            other = new SpireSession("ann", "Ann", 12345) { Build = Application.version };
            other.Open(hub.Host());
            app.JoinThrough(hub.Join());
            yield return Until(() => !app.Session.Joining, "never joined");
            other.Submit(Command(CommandKind.PickClass, "ann.1", 0, "mage"));
            yield return Until(() => app.State.Players.Has("ann.1"), "the host's pick never arrived");
            yield return Click("class-warrior");
            yield return Until(() => app.State.Players.Has(app.Me), "the host did not take my pick");
            yield return Click("btn-start");   // anyone may start
            yield return Until(() => app.State.Phase == SpirePhase.Map, "the run did not start");
            yield return Settle();
            int node = RunRules.Choices(app.State)[0];
            yield return Click("node-" + node);
            other.Submit(Command(CommandKind.Vote, "ann.1", node));
            yield return Until(() => app.State.Phase == SpirePhase.Combat, "the votes did not open the room");
            yield return Settle();
            if (app.State.Combat.CurseChoice != null)
            {
                app.ChooseCurse(0);
                other.Submit(Command(CommandKind.ChooseCurse, "ann.1"));
                yield return Until(() => app.State.Combat.CurseChoice == null, "the curse was not chosen");
            }
            int held = app.State.Combat.Heroes[app.Me].Hand.Count;
            other.Submit(new SpireCommand { Kind = CommandKind.Dev, Arg = "card", Target = "w_strike", Player = app.Me });
            yield return Until(() => app.State.Combat.Heroes[app.Me].Hand.Count > held, "the gift did not arrive");
            yield return Settle();

            // the hand holds several Iron Slashes and any of them may be the one picked up: count them
            int strikes = app.State.Combat.Heroes[app.Me].Hand.Count(c => c.Id == "w_strike");
            var foe = app.State.Combat.LivingEnemies().First();
            int hp = foe.Hp + foe.Armor;
            yield return Drag("hand w_strike", ScreenOf(app.Hud.UnitHit(foe.TargetKey)));
            yield return Until(() => app.State.Combat.Heroes[app.Me].Hand.Count(c => c.Id == "w_strike") == strikes - 1, "the card did not come back played");
            var now = app.State.Combat.Enemies.First(e => e.TargetKey == foe.TargetKey);
            Assert.Less(now.Hp + now.Armor, hp);
            Assert.AreEqual("attack", app.Sound.LastEffect);
            yield return Settle();
            Agreed("after my card");

            int turn = app.State.Combat.Turn;
            yield return Click("btn-end-turn");
            yield return Until(() => app.State.Combat.Heroes[app.Me].Done, "ending the turn did not count");
            yield return Settle();
            yield return Click("btn-unend-turn");
            yield return Until(() => !app.State.Combat.Heroes[app.Me].Done, "taking the turn back did not count");
            yield return Settle();
            yield return Click("btn-end-turn");
            other.Submit(Command(CommandKind.EndTurn, "ann.1"));
            yield return Until(() => app.State.Combat.Turn == turn + 1 && app.Session.Sequence == other.Sequence, "the enemies did not take their turn");
            yield return Settle();
            Agreed("after the enemies' turn");

            // the host goes: this screen is told, takes over, and plays on
            hub.HandoverDelay = 1.5;
            other.Close();
            yield return Until(() => app.Session.HostLost, "the guest did not notice");
            yield return Pump(5);
            Assert.IsTrue(Shown("Lost the host"));
            yield return Picture("host_lost");
            yield return Until(() => app.Session.IsHost && !app.Session.HostLost, "nobody took over");
            yield return Pump(5);
            Assert.IsFalse(Shown("Lost the host"), "the message stayed up");
        }

        [UnityTest]
        public IEnumerator ARoomOverARealSocketFromTheLobby()
        {
            const ushort port = 47214;
            yield return Load(1920, 1080);
            app.NewLobby(31);
            var hosting = app.Host(true, port);
            yield return Pump(5);
            Assert.IsTrue(hosting.IsCompleted && hosting.Result, "no room: " + app.Toasts.Last);
            Assert.IsTrue(Shown("local:" + port), "the room code is not shown");

            other = SpireSession.Join(LocalLoopbackTransport.Join("local:" + port), "ben", "Ben", Application.version);
            for (int i = 0; i < 600 && other.Joining; i++) yield return Pump(1);
            Assert.IsFalse(other.Joining, "Ben could not join over the socket");
            other.Submit(Command(CommandKind.PickClass, "ben.1", 0, "paladin"));
            for (int i = 0; i < 600 && !app.State.Players.Has("ben.1"); i++) yield return Pump(1);
            Assert.AreEqual("paladin", app.State.Players["ben.1"].Cls);
            yield return Pump(20);
            yield return Picture("lobby_room", true);

            yield return Click("btn-leave");
            Assert.IsFalse(app.Session.Online);
            Assert.AreEqual(0, app.State.Players.Count);
        }

        [UnityTest]
        public IEnumerator SettingsTheSandboxAndTheSavedRun()
        {
            yield return Load(1920, 1080);
            app.NewLobby(99);
            yield return Frames(5);
            yield return Hover("class-dk");
            Assert.AreEqual("dk", app.Lobby.Looking, "hovering a class did not put it on show");
            yield return Picture("lobby", true);
            yield return Click("btn-view-deck");
            Assert.AreEqual(SpireCatalog.Classes["dk"].Deck.Length, app.Grid.Count);
            yield return Click("btn-grid-close");

            yield return Click("class-rogue");
            yield return Click("btn-start");
            yield return Frames(10);

            yield return Click("btn-settings");
            yield return Click("btn-camera-still");
            Assert.IsTrue(app.StillCamera);
            yield return Click("btn-camera-3d");
            Assert.IsFalse(app.StillCamera);
            yield return Click("btn-music-1");
            Assert.AreEqual(1, app.Sound.Level);
            yield return Picture("settings");
            yield return Click("btn-settings-close");
            Assert.IsFalse(app.Settings.Visible);

            app.ToggleSandbox();
            yield return Frames(3);
            var run = app.State.Players[app.Me];
            var relic = SpireCatalog.Relics.All.First(r => !run.Has(r.Id));
            yield return Click("dev-tab-3");
            yield return Click("dev-relic-" + relic.Id);
            Assert.IsTrue(app.State.Players[app.Me].Has(relic.Id), "the sandbox did not give the relic");
            int cards = app.State.Players[app.Me].Deck.Count;
            yield return Click("dev-tab-2");
            yield return Click("dev-cards-rogue");
            yield return Click("grid-0");
            Assert.AreEqual(cards + 1, app.State.Players[app.Me].Deck.Count, "the sandbox did not give the card");
            app.ToggleSandbox();
            yield return Click("dev-tab-0");
            yield return Picture("sandbox");
            var boss = SpireCatalog.Enemies.All.First(e => e.IsBoss);
            yield return Click("dev-boss-" + boss.Id);
            yield return Frames(120);
            Assert.AreEqual(SpirePhase.Combat, app.State.Phase);
            Assert.AreEqual("boss", app.State.Combat.Kind);

            string saved = SpireJson.Write(app.State);
            app.NewLobby(1);
            yield return Frames(5);
            Assert.IsTrue(Find("btn-resume").GetComponent<Button>().interactable, "there is no run to resume");
            yield return Click("btn-resume");
            yield return Frames(30);
            Assert.AreEqual(saved, SpireJson.Write(app.State), "the resumed run is not the one left");
            Assert.AreEqual(SpirePhase.Combat, app.Showing);
            Assert.Greater(app.Hud.HandCount, 0, "the resumed hero has no hand");
        }
    }
}
#endif
