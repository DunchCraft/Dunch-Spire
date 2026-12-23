#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;
using Spire.Net;
using Spire.UI;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Spire.Tests
{
    /// <summary>
    /// Step 5 gate: a party of three plays from hero select to the end of an NPC event through the real interface. Every
    /// press is aimed at a point on screen, and fails if something else is in front of it.
    /// </summary>
    public sealed partial class GameFlowTests
    {
        private SpireGameApp app;
        private RenderTexture target;
        private int width;
        private int musicBefore;
        private float cardsBefore;
        private bool stillBefore;

        [SetUp]
        public void KeepClearOfRealRuns() => SpireSaveManager.Folder = Path.Combine(Path.GetTempPath(), "spire-play-test");

        [UnityTest]
        public IEnumerator HeroSelectToNpcEventAt1920x1080() => Walk(1920, 1080);

        [UnityTest]
        public IEnumerator HeroSelectToNpcEventAt1280x720() => Walk(1280, 720);

        [TearDown]
        public void Restore()
        {
            Time.captureDeltaTime = 0;
            SpireSaveManager.Delete();
            SpireSaveManager.Folder = null;
            if (app != null && app.Sound != null) app.Sound.Level = musicBefore;   // both are kept in the player's settings
            if (app != null && app.Hud != null && cardsBefore > 0) { app.Hud.SetCardSize(cardsBefore); app.StillCamera = stillBefore; }
            other?.Close();
            other = null;
            if (target == null) return;
            if (app != null)
            {
                app.stageCamera.targetTexture = null;
                app.uiCamera.targetTexture = null;
            }
            Object.DestroyImmediate(target);
        }

        private IEnumerator Walk(int w, int h)
        {
            yield return Load(w, h);
            app.NewLobby(12345);
            yield return Frames(5);

            yield return HeroSelect();
            yield return MapVote();
            yield return Combat();
            yield return Spoils();
            yield return Shop();
            yield return Campfire();
            yield return NpcEvent();
        }

        private IEnumerator Load(int w, int h)
        {
            width = w;
            Time.captureDeltaTime = 1f / 30f;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Spire/Scenes/SpireLaunch.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            app = Object.FindAnyObjectByType<SpireGameApp>();
            Assert.IsNotNull(app, "the game scene has no SpireGameApp");
            target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            app.stageCamera.targetTexture = target;
            app.uiCamera.targetTexture = target;
            musicBefore = app.Sound.Level;
            cardsBefore = app.Hud.CardSize;
            stillBefore = app.StillCamera;
            app.Sound.Level = 2;
        }

        /// <summary>The other tests hand events to the interface; this one goes in the way a mouse does.</summary>
        [UnityTest]
        public IEnumerator AMousePressReachesTheInterface()
        {
            yield return Load(1920, 1080);
            app.stageCamera.targetTexture = null;   // the input module works in the screen's own pixels
            app.uiCamera.targetTexture = null;
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var view = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;   // a test run has no focus
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                app.NewLobby(5);
                yield return Frames(10);
                foreach (var name in new[] { "class-warrior", "btn-start" })
                {
                    var at = ScreenOf(Find(name));
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
                    yield return Frames(3);
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(MouseButton.Left));
                    yield return Frames(3);
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
                    yield return Frames(10);
                }
                Assert.AreEqual(SpirePhase.Map, app.State.Phase, "clicking a class and Start did not begin a run");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = view;
            }
        }

        // ------------------------------------------------------------ the walk

        private IEnumerator HeroSelect()
        {
            Assert.AreEqual(SpirePhase.Lobby, app.State.Phase);
            yield return Click("class-warrior");
            yield return Click("btn-add-hero");
            yield return Click("class-cleric");
            yield return Click("btn-add-hero");
            yield return Click("class-mage");
            yield return Frames(10);
            yield return Picture("lobby");
            yield return Click("btn-start");
            yield return Frames(30);
            Assert.AreEqual(SpirePhase.Map, app.State.Phase, "the run did not start");
            CollectionAssert.AreEqual(new[] { "warrior", "cleric", "mage" }, app.Local.Select(id => app.State.Players[id].Cls).ToArray());
        }

        private IEnumerator MapVote()
        {
            var st = app.State;
            int node = st.Map.Start[0];
            st.Map.Nodes[node].Type = "fight";
            app.Refresh();
            yield return Frames(30);
            yield return Click("node-" + node);
            Assert.AreEqual(1, app.Local.Count(id => st.Votes.Has(id)), "the first vote was not counted");
            yield return Frames(15);
            yield return Picture("map", true);
            yield return Click("node-" + node);
            yield return Click("node-" + node);
            yield return Frames(60);
            Assert.AreEqual(SpirePhase.Combat, st.Phase, "three votes did not start the fight");
            Assert.AreEqual("fight", app.Sound.Playing);
        }

        private IEnumerator Combat()
        {
            var st = app.State;
            var c = st.Combat;
            string warrior = app.Local[0], priest = app.Local[1], wizard = app.Local[2];
            foreach (var e in c.Enemies) e.Hp = e.MaxHp = 400;   // nobody falls until the script says so

            // ---- the warrior: Attack (dragged onto an enemy), Stance, Buff, Potion
            yield return Click("party-" + warrior);
            Assert.AreEqual(warrior, app.Me);
            st.Players[warrior].Potions.Clear();
            st.Players[warrior].Potions.Add("p_iron");
            Deal(warrior, "w_strike", "w_bstance", "w_deepw", "w_guard");
            yield return Frames(30);
            var hero = c.Heroes[warrior];
            var foe = c.LivingEnemies().First();

            int health = foe.Hp + foe.Armor;
            yield return Drag("hand w_strike", ScreenOf(app.Hud.UnitHit(foe.TargetKey)));
            yield return Frames(4);
            Assert.Less(foe.Hp + foe.Armor, health, "the Attack did no damage");
            Assert.AreEqual("attack", app.Sound.LastEffect);
            yield return Frames(14);
            yield return Picture("attack");
            yield return Frames(30);

            yield return Click("hand w_bstance");
            yield return Click("hand w_bstance");
            Assert.AreEqual("battle", hero.Stance, "the Stance card did not change the stance");
            yield return Frames(30);

            yield return Drag("hand w_deepw", ScreenPoint(0.5f, 0.7f));
            Assert.IsFalse(hero.Hand.Any(x => x.Id == "w_deepw"), "the Buff was not played");
            Assert.Greater(hero.Buffs["w_deepw"], 0, "the Buff is not on the hero");
            yield return Frames(30);

            int armor = hero.Armor;
            yield return Click("potion-0");
            Assert.AreEqual(0, st.Players[warrior].Potions.Count, "the Potion was not used");
            Assert.AreEqual(armor + 12, hero.Armor);

            // a redraw of the hand keeps the card under the pointer as the same object
            var kept = hero.Hand.First(x => x.Id == "w_guard");
            var view = app.Hud.HandView(kept.Key);
            yield return Hover("hand w_guard");
            app.Hud.RefreshHand();
            yield return Frames(2);
            Assert.AreSame(view, app.Hud.HandView(kept.Key), "the hovered card was rebuilt");

            // ---- the Wizard: Spell (click the card, then the enemy) and Scry
            yield return Click("party-" + wizard);
            var mage = c.Heroes[wizard];
            Deal(wizard, "m_bolt", "m_scry0");
            yield return Frames(30);
            health = foe.Hp + foe.Armor;
            yield return Click("hand m_bolt");
            yield return Click("unit " + foe.TargetKey);
            yield return Frames(4);
            Assert.Less(foe.Hp + foe.Armor, health, "the Spell did no damage");
            Assert.AreEqual("spell", app.Sound.LastEffect);
            yield return Frames(60);

            yield return Click("hand m_scry0");
            yield return Click("hand m_scry0");
            yield return Frames(30);
            Assert.IsTrue(app.Grid.Visible, "Scry did not show the top of the deck");
            var top = mage.Scry.Select(x => x.Key).ToList();
            Assert.GreaterOrEqual(top.Count, 2);
            yield return Picture("scry");
            yield return Click("grid-0");
            yield return Click("btn-grid-done");
            Assert.AreEqual(0, mage.Scry.Count, "the Scry was not finished");
            Assert.IsTrue(mage.Discard.Any(x => x.Key == top[0]), "the chosen card was not discarded");
            Assert.IsFalse(mage.Discard.Any(x => x.Key == top[1]), "a card that was kept went to the discard pile");

            // ---- the Priest: the card flip, the other face on hover, a shield for an ally
            yield return Click("party-" + priest);
            var cleric = c.Heroes[priest];
            Deal(priest, "c_flip", "c_smite", "c_word");
            yield return Frames(30);
            yield return Hover("hand c_smite");
            yield return Frames(20);
            Assert.IsTrue(Shown("Shadow side"), "hovering a Priest card did not show its other face");
            yield return Picture("priest_peek");

            int insanity = cleric.Res["insanity"];
            yield return Click("hand c_flip");
            yield return Click("hand c_flip");
            Assert.Greater(cleric.Res["insanity"], insanity, "Embrace the Shadow gave no Insanity");
            yield return Frames(30);

            var smite = cleric.Hand.First(x => x.Id == "c_smite");
            smite.Dark = true;   // Insanity turns the card
            app.Hud.RefreshHand();
            yield return Frames(45);
            Assert.IsTrue(app.Hud.HandView(smite.Key).Card.State.Face.IsShadow, "the flipped card still shows its Holy face");
            yield return Picture("priest_flipped");

            var friend = c.Heroes[warrior];
            int shield = friend.Armor;
            yield return Drag("hand c_word", ScreenOf(app.Hud.UnitHit(friend.TargetKey)));
            Assert.Greater(friend.Armor, shield, "the ally got no Armor");
            yield return Frames(60);

            // ---- the piles, the log and the map
            yield return Click("btn-draw");
            Assert.IsTrue(app.Grid.Visible);
            yield return Click("btn-grid-close");
            Assert.IsFalse(app.Grid.Visible);
            yield return Click("btn-log");
            yield return Frames(5);
            yield return Picture("log");
            yield return Click("btn-log");
            yield return Click("btn-map");
            yield return Frames(20);
            Assert.IsTrue(app.Map.Peeking, "the map did not open over the fight");
            yield return Click("btn-map-close");
            Assert.IsFalse(app.Map.Peeking);

            // ---- the picture the gate asks for
            yield return Click("party-" + warrior);
            Deal(warrior, "w_strike", "w_guard", "w_slam", "w_bstance", "w_strike");
            c.Heroes[warrior].Energy = 3;   // the script's spare energy would look wrong in the picture
            app.Refresh();
            yield return Frames(45);
            yield return Hover("hand w_slam");
            yield return Frames(20);
            yield return Picture("combat", true);

            // ---- take the turn back, then everyone ends it
            foreach (var h in c.Heroes.Values) h.Hp = h.MaxHp;
            yield return Click("btn-end-turn");
            Assert.IsTrue(c.Heroes[warrior].Done);
            yield return Click("party-" + warrior);
            yield return Click("btn-unend-turn");
            Assert.IsFalse(c.Heroes[warrior].Done, "the turn was not taken back");
            int turn = c.Turn;
            for (int i = 0; i < 3 && c.Turn == turn; i++)
            {
                yield return Click("btn-end-turn");
                yield return Frames(3);
            }
            yield return Idle();
            Assert.AreEqual(turn + 1, c.Turn, "the enemies did not take their turn");
            Assert.AreEqual(SpirePhase.Combat, st.Phase);

            // ---- the last blow
            var last = c.LivingEnemies().First();
            foreach (var e in c.Enemies) if (e != last) e.Hp = 0;
            last.Hp = 1;
            last.Armor = 0;
            yield return Click("party-" + warrior);
            Deal(warrior, "w_strike");
            yield return Frames(30);
            yield return Drag("hand w_strike", ScreenOf(app.Hud.UnitHit(last.TargetKey)));
            yield return Idle();
            Assert.AreEqual(SpirePhase.Reward, st.Phase, "the fight did not end in spoils");
            Assert.IsNull(app.Sound.Playing, "the fight music went on after the fight");
        }

        private IEnumerator Spoils()
        {
            var st = app.State;
            yield return Frames(30);
            yield return Picture("spoils");
            yield return Click("btn-hide");
            Assert.IsTrue(app.Rooms.Hidden);
            yield return Frames(10);
            yield return Picture("spoils_hidden");
            yield return Click("btn-show");
            Assert.IsFalse(app.Rooms.Hidden);
            yield return Frames(10);

            for (int i = 0; i < 3 && st.Phase == SpirePhase.Reward; i++)
            {
                var me = st.Players[app.Me];
                var offer = st.Offers[app.Me];
                if (offer.Cards.Count > 0)
                {
                    int cards = me.Deck.Count;
                    yield return Click("card-0");
                    Assert.AreEqual(cards + 1, me.Deck.Count, "the card was not added to the deck");
                }
                yield return Frames(10);
                yield return Click("btn-done");
                yield return Idle();
            }
            Assert.AreEqual(SpirePhase.Map, st.Phase, "the spoils did not lead back to the map");
        }

        private IEnumerator Shop()
        {
            var st = app.State;
            yield return Travel("shop", SpirePhase.Shop);
            yield return Frames(45);
            var shopper = st.Players[app.Me];
            foreach (var id in app.Local) st.Players[id].Gold = 999;
            shopper.Potions.Clear();
            app.Refresh();
            yield return Frames(45);
            Assert.AreEqual(15, app.Shop.Laid, "the desk does not hold fifteen cards");
            yield return Picture("shop", true);

            yield return Hover("shop-card-0");
            yield return Frames(30);
            yield return Picture("shop_peek");

            int deck = shopper.Deck.Count, gold = shopper.Gold;
            yield return Click("shop-card-0");
            Assert.AreEqual(deck + 1, shopper.Deck.Count, "the card was not bought");
            Assert.Less(shopper.Gold, gold);
            Assert.AreEqual("coin", app.Sound.LastEffect);
            yield return Frames(10);

            int relics = shopper.Relics.Count;
            yield return Click("shop-relic-0");
            Assert.AreEqual(relics + 1, shopper.Relics.Count, "the relic was not bought");
            yield return Frames(10);

            yield return Click("shop-pot-0");
            Assert.AreEqual(1, shopper.Potions.Count, "the potion was not bought");
            yield return Frames(10);

            deck = shopper.Deck.Count;
            yield return Click("shop-remove");
            yield return Frames(20);
            Assert.IsTrue(app.Grid.Visible, "the shears did not open the deck");
            yield return Click("grid-" + FirstAllowed());
            yield return Frames(10);
            if (app.Grid.Visible) yield return Click("btn-grid-done");
            Assert.AreEqual(deck - 1, shopper.Deck.Count, "no card was removed");
            yield return Frames(20);
            yield return Picture("shop_bought");

            yield return Leave();
        }

        private IEnumerator Campfire()
        {
            var st = app.State;
            foreach (var id in app.Local) st.Players[id].Hp = 20;
            yield return Travel("rest", SpirePhase.Rest);
            yield return Frames(60);
            yield return Picture("camp");

            var rester = st.Players[app.Me];
            int hp = rester.Hp;
            yield return Click("btn-heal");
            Assert.Greater(rester.Hp, hp, "resting healed nothing");
            yield return Frames(10);
            yield return Click("btn-done");
            yield return Idle();

            var trainee = st.Players[app.Me];
            int upgraded = trainee.Deck.Count(x => x.Upgraded);
            yield return Click("btn-train");
            yield return Frames(20);
            Assert.IsTrue(app.Grid.Visible, "training did not open the deck");
            yield return Picture("camp_train");
            yield return Click("grid-" + FirstAllowed());
            yield return Frames(10);
            if (app.Grid.Visible) yield return Click("btn-grid-done");
            Assert.AreEqual(upgraded + 1, trainee.Deck.Count(x => x.Upgraded), "no card was upgraded");

            yield return Leave();
        }

        private IEnumerator NpcEvent()
        {
            var st = app.State;
            yield return Travel("event", SpirePhase.Event);
            yield return Frames(60);
            Assert.IsNotNull(SpireCatalog.Events.Find(st.EventId), "no event is running");
            yield return Picture("event");

            // answer with the last choice on offer: walking away, in every event
            var meet = SpireCatalog.Events.Find(st.EventId);
            string hero = app.Me;
            int choice = meet.Options.Length - 1;
            while (choice > 0 && !((Button)Find("opt-" + choice)).interactable) choice--;
            yield return Click("opt-" + choice);
            yield return Frames(20);
            Assert.IsFalse(string.IsNullOrEmpty(st.Offers[hero].Message), "the event gave no answer");
            yield return Picture("event_answered");

            for (int i = 0; i < 6 && st.Phase == SpirePhase.Event; i++)
            {
                if (!Has("btn-done")) yield break;
                if (Has("opt-0"))
                {
                    int pick = meet.Options.Length - 1;
                    while (pick > 0 && !((Button)Find("opt-" + pick)).interactable) pick--;
                    yield return Click("opt-" + pick);
                }
                yield return Click("btn-done");
                yield return Idle();
            }
            Assert.AreEqual(SpirePhase.Map, st.Phase, "the event did not lead back to the map");
        }

        // ------------------------------------------------------------ what the walk does not pass

        /// <summary>An elite, a treasure, debts, the sliders and switches, and a boss with its curses.</summary>
        [UnityTest]
        public IEnumerator EliteTreasureBossAndTheTopBar()
        {
            yield return Load(1920, 1080);
            app.NewLobby(777);
            yield return Frames(5);
            yield return Click("class-warrior");
            yield return Click("btn-add-hero");
            yield return Click("class-rogue");
            yield return Click("btn-start");
            yield return Frames(30);
            var st = app.State;
            string first = app.Local[0];

            // ---- the compass sees through a mystery room, and one vote is enough when told so
            foreach (var id in app.Local) st.Players[id].Relics.Add("rx_compass");
            int node = st.Map.Start[0];
            st.Map.Nodes[node].Type = "event";
            st.Map.Nodes[node].Roll = 0.05;   // an elite lying in wait
            app.Refresh();
            yield return Frames(30);
            yield return Hover("node-" + node);
            StringAssert.Contains("ambush: an elite", Tooltip.Current.Showing);
            yield return Click("node-" + node);
            yield return Click("btn-force");
            yield return Idle();
            Assert.AreEqual(SpirePhase.Combat, st.Phase);
            var c = st.Combat;
            Assert.AreEqual("elite", c.Kind);

            if (c.CurseChoice != null) yield return ChooseCurses(c);   // only some elites force one
            yield return Frames(30);
            yield return Picture("elite");

            yield return Hover("relic-rx_compass");
            StringAssert.Contains("Compass", Tooltip.Current.Showing);

            yield return Slide("slider-cards", 1f);
            Assert.AreEqual(1.5f, app.Hud.CardSize, 0.02f, "the slider did not enlarge the hand");
            yield return Frames(30);
            yield return Picture("cards_large");
            yield return Slide("slider-cards", 0f);
            Assert.AreEqual(0.6f, app.Hud.CardSize, 0.02f, "the slider did not shrink the hand");
            app.Hud.SetCardSize(1f);

            yield return Click("btn-music");
            Assert.AreEqual(0, app.Sound.Level);
            Assert.IsNull(app.Sound.Playing, "music switched off still plays");
            yield return Click("btn-music");
            Assert.AreEqual("fight", app.Sound.Playing);
            yield return Click("btn-music");
            Assert.AreEqual(2, app.Sound.Level);

            var last = c.LivingEnemies().First();
            foreach (var e in c.Enemies) if (e != last) e.Hp = 0;
            last.Hp = 1;
            last.Armor = 0;
            if (app.Me != first) yield return Click("party-" + first);
            Deal(first, "w_strike");
            yield return Frames(30);
            yield return Drag("hand w_strike", ScreenOf(app.Hud.UnitHit(last.TargetKey)));
            yield return Idle();
            Assert.AreEqual(SpirePhase.Reward, st.Phase);
            yield return Frames(30);
            yield return Picture("elite_spoils");
            yield return Leave();

            // ---- a treasure
            yield return Travel("chest", SpirePhase.Chest);
            yield return Frames(30);
            yield return Picture("chest");
            var finder = st.Players[app.Me];
            var relic = st.Offers[app.Me].Relics[0];
            yield return Click("relic-" + relic);
            Assert.IsTrue(finder.Has(relic), "the treasure was not taken");
            yield return Leave();

            // ---- Campfire Ember: rest and train at the same fire
            foreach (var id in app.Local)
            {
                st.Players[id].Relics.Add("rx_camp");
                st.Players[id].Hp = 20;
            }
            yield return Travel("rest", SpirePhase.Rest);
            var camper = st.Players[app.Me];   // whoever the vote left in control
            yield return Frames(30);
            yield return Click("btn-heal");
            Assert.Greater(camper.Hp, 20, "resting healed nothing");
            yield return Frames(10);
            int upgraded = camper.Deck.Count(x => x.Upgraded);
            yield return Click("btn-train");
            yield return Frames(20);
            yield return Click("grid-" + FirstAllowed());
            yield return Frames(10);
            if (app.Grid.Visible) yield return Click("btn-grid-done");
            Assert.AreEqual(upgraded + 1, camper.Deck.Count(x => x.Upgraded), "the Ember did not allow training after resting");
            yield return Leave();

            // ---- what the top bar says about money owed and lent
            var debtor = st.Players[app.Me];
            debtor.Debt = new Debt { Gold = 60, Rooms = 3 };
            debtor.Invest = new Investment { Gold = 40, Rooms = 2 };
            app.Refresh();
            yield return Frames(10);
            yield return Hover("debt");
            StringAssert.Contains("Loan Shark", Tooltip.Current.Showing);
            Assert.IsFalse(ScreenRect(Find("invest")).Overlaps(ScreenRect(Piece("Gold"))), "the debt tags run into the gold");
            yield return Picture("debts");
            Piece("node-boss").GetComponentInParent<ScrollRect>().verticalNormalizedPosition = 1;
            yield return Frames(10);
            yield return Picture("map_boss");

            // ---- the boss
            st.Bosses[0] = "plague";   // one that makes every hero choose a curse
            RunRules.Enter(st, -1, app.Local);
            app.Refresh();
            Assert.AreEqual("boss", app.Sound.Playing);
            Assert.AreEqual("horn", app.Sound.LastEffect);
            yield return Frames(15);
            Assert.IsFalse(Has("curse-0"), "the curse choice shows through the boss splash");
            yield return Picture("boss_intro", dark: true);
            yield return Click("Boss intro");
            yield return Frames(10);
            Assert.IsFalse(Has("Boss intro"), "the splash did not close");
            Assert.IsNotNull(st.Combat.CurseChoice, "the Plague Lord offered no curse");
            yield return Frames(20);
            yield return Picture("curse");
            yield return ChooseCurses(st.Combat);
            yield return Frames(45);
            yield return Picture("boss");

            // ---- the boss against a full party of ten
            app.NewLobby(99);
            var classes = SpireCatalog.Classes.All;
            for (int i = 0; i < 10; i++)
            {
                if (i > 0) app.AddHero();
                app.PickClass(classes[(i * 2 + 6) % classes.Count].Id);
            }
            Assert.IsTrue(app.StartRun(), "ten heroes could not start");
            st = app.State;
            st.Bosses[0] = "plague";
            RunRules.Enter(st, -1, app.Local);
            app.Refresh();
            yield return Frames(10);
            yield return Click("Boss intro");
            yield return Frames(10);
            yield return ChooseCurses(st.Combat);
            foreach (var hero in st.Combat.Heroes.Values)
            {
                var cls = st.Players[hero.Id].Cls;
                if (cls == "shaman") hero.Totems.Add(new Summon("searing", 3, new[] { 3, 3 }));
                if (cls == "warlock") hero.Demons.Add(new Summon("imp", 3, new[] { 3, 3 }));
                hero.Armor = 12;
            }
            app.Refresh();
            yield return Frames(90);
            var banner = ScreenRect(Find("Boss banner"));
            var warnings = app.Local.Where(h => Has("incoming h:" + h)).Select(h => ScreenRect(Find("incoming h:" + h))).ToList();
            Assert.Greater(warnings.Count, 5, "the boss should be threatening most of the party");
            for (int i = 0; i < warnings.Count; i++)
                for (int j = i + 1; j < warnings.Count; j++)
                    Assert.IsFalse(warnings[i].Overlaps(warnings[j]), "two damage warnings lie on top of each other");
            foreach (var id in app.Local)
            {
                var row = ScreenRect(Find("party-" + id));
                Assert.IsFalse(banner.Overlaps(row), "the boss's health bar covers the party list");
                foreach (var hero in app.Local)
                    if (Has("incoming h:" + hero))
                        Assert.IsFalse(ScreenRect(Find("incoming h:" + hero)).Overlaps(row), $"a damage warning slid under the party list ({hero}, {id})");
            }
            yield return Picture("boss_ten");

            // ---- the end of a run, and back to the hero select
            st.Phase = SpirePhase.Defeat;
            app.Refresh();
            yield return Frames(30);
            yield return Picture("defeat");
            yield return Click("btn-newrun");
            yield return Frames(20);
            Assert.AreEqual(SpirePhase.Lobby, app.State.Phase, "New run did not return to the hero select");
        }

        private IEnumerator ChooseCurses(CombatState c)
        {
            foreach (var id in app.Local.OrderBy(x => x != app.Me).ToList())
            {
                if (app.Me != id) yield return Click("party-" + id);
                yield return Click("curse-0");
                Assert.IsNotNull(c.Heroes[id].Curse, "the curse was not taken");
                yield return Frames(3);
            }
        }

        /// <summary>From the map, everyone votes for the same next room, which is made the given kind.</summary>
        private IEnumerator Travel(string type, SpirePhase expected)
        {
            var st = app.State;
            var choices = RunRules.Choices(st);
            foreach (var i in choices)
                if (i >= 0)
                {
                    st.Map.Nodes[i].Type = type;
                    st.Map.Nodes[i].Roll = 0.9;
                }
            app.Refresh();
            yield return Frames(30);
            int node = choices[0];
            for (int i = 0; i < 3 && st.Phase == SpirePhase.Map; i++) yield return Click("node-" + node);
            yield return Idle();
            Assert.AreEqual(expected, st.Phase, "the vote did not lead to the " + type);
        }

        private IEnumerator Leave()
        {
            for (int i = 0; i < 4 && app.State.Phase != SpirePhase.Map; i++)
            {
                yield return Click("btn-done");
                yield return Idle();
            }
            Assert.AreEqual(SpirePhase.Map, app.State.Phase, "the room was not left");
        }

        // ------------------------------------------------------------ setting the table

        private void Deal(string hero, params string[] ids)
        {
            var c = app.State.Combat;
            var h = c.Heroes[hero];
            h.Hand.Clear();
            foreach (var id in ids) h.Hand.Add(new CardInstance(id, ++c.NextCardKey));
            h.Energy = 9;
            app.Refresh();
        }

        private int FirstAllowed()
        {
            for (int i = 0; i < 60; i++)
                if (Has("grid-" + i) && app.Grid.May(i)) return i;
            Assert.Fail("no card in the grid may be picked");
            return -1;
        }

        // ------------------------------------------------------------ the pointer

        private IEnumerable<Component> Named(string name) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<RectTransform>(false))
                .Where(r => r.name == name)
                .Select(r => r.TryGetComponent<Button>(out var button) ? button : r.TryGetComponent<Slider>(out var slider) ? slider
                           : r.TryGetComponent<Pointable>(out var point) ? point : r.TryGetComponent<TipTarget>(out var tip) ? (Component)tip : null)
                .Where(x => x != null);

        private bool Has(string name) => Named(name).Any(x => x != null);

        private Component Find(string name)
        {
            var found = Named(name).FirstOrDefault();
            Assert.IsNotNull(found, $"there is nothing called '{name}' on screen ({width} wide, phase {app.State.Phase})");
            return found;
        }

        private Vector2 ScreenOf(Component c)
        {
            Assert.IsNotNull(c, "nothing to aim at");
            var rect = (RectTransform)c.transform;
            return RectTransformUtility.WorldToScreenPoint(app.uiCamera, rect.TransformPoint(rect.rect.center));
        }

        private Rect ScreenRect(Component c)
        {
            var corners = new Vector3[4];
            ((RectTransform)c.transform).GetWorldCorners(corners);
            Vector2 low = RectTransformUtility.WorldToScreenPoint(app.uiCamera, corners[0]),
                    high = RectTransformUtility.WorldToScreenPoint(app.uiCamera, corners[2]);
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private Component Piece(string name) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<RectTransform>(false))
                .First(r => r.name == name);

        /// <summary>Takes a slider to a place along it: 0 the left end, 1 the right.</summary>
        private IEnumerator Slide(string name, float to)
        {
            yield return Reach<IDragHandler>(name, (go, e) =>
            {
                e.pointerPressRaycast = e.pointerCurrentRaycast;
                ExecuteEvents.Execute(go, e, ExecuteEvents.pointerDownHandler);
                var rect = ScreenRect(go.transform);
                e.position = new Vector2(Mathf.Lerp(rect.xMin, rect.xMax, to), rect.center.y);
                ExecuteEvents.Execute(go, e, ExecuteEvents.dragHandler);
                ExecuteEvents.Execute(go, e, ExecuteEvents.pointerUpHandler);
            });
            yield return null;
        }

        private Vector2 ScreenPoint(float x, float y) => new Vector2(target.width * x, target.height * y);

        private static PointerEventData Pointer(Vector2 at) =>
            new PointerEventData(EventSystem.current) { position = at, button = PointerEventData.InputButton.Left };

        private static List<RaycastResult> Under(PointerEventData e)
        {
            var found = new List<RaycastResult>();
            EventSystem.current.RaycastAll(e, found);
            return found;
        }

        /// <summary>Move onto a thing, and check it is what the pointer meets there.</summary>
        private IEnumerator Reach<T>(string name, Action<GameObject, PointerEventData> then) where T : IEventSystemHandler
        {
            yield return null;
            var thing = Find(name);
            var go = thing.gameObject;
            var e = Pointer(ScreenOf(thing));
            ExecuteEvents.Execute(go, e, ExecuteEvents.pointerEnterHandler);
            yield return null;
            yield return null;
            Assert.IsTrue(go != null && go.activeInHierarchy, $"'{name}' went away under the pointer");
            e.position = ScreenOf(thing);   // a hovered card rises
            var hits = Under(e);
            Assert.IsNotEmpty(hits, $"'{name}' cannot be touched at {e.position} on a {target.width}x{target.height} screen");
            var front = ExecuteEvents.GetEventHandler<T>(hits[0].gameObject);
            Assert.AreSame(go, front, $"'{name}' is covered by '{hits[0].gameObject.name}' at {e.position}");
            e.pointerCurrentRaycast = hits[0];
            then(go, e);
        }

        private IEnumerator Hover(string name) => Reach<IPointerEnterHandler>(name, (go, e) => { });

        private IEnumerator Click(string name)
        {
            yield return Reach<IPointerClickHandler>(name, (go, e) =>
            {
                var button = go.GetComponent<Button>();
                if (button != null) Assert.IsTrue(button.interactable, $"'{name}' is switched off");
                ExecuteEvents.Execute(go, e, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(go, e, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(go, e, ExecuteEvents.pointerClickHandler);
                if (go != null && go.activeInHierarchy) ExecuteEvents.Execute(go, e, ExecuteEvents.pointerExitHandler);
            });
            yield return null;
            yield return null;
        }

        private IEnumerator Drag(string name, Vector2 to)
        {
            GameObject held = null;
            PointerEventData data = null;
            yield return Reach<IDragHandler>(name, (go, e) =>
            {
                held = go;
                data = e;
                e.dragging = true;
                ExecuteEvents.Execute(go, e, ExecuteEvents.beginDragHandler);
            });
            for (int i = 1; i <= 4; i++)
            {
                data.position = Vector2.Lerp(data.position, to, i / 4f);
                ExecuteEvents.Execute(held, data, ExecuteEvents.dragHandler);
                yield return null;
            }
            data.position = to;
            ExecuteEvents.Execute(held, data, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(held, data, ExecuteEvents.endDragHandler);
            yield return null;
            yield return null;
        }

        // ------------------------------------------------------------ waiting and looking

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private IEnumerator Idle()
        {
            for (int i = 0; i < 1200 && app.Busy; i++) yield return null;
            Assert.IsFalse(app.Busy, "the game stayed busy");
            yield return Frames(20);
        }

        private bool Shown(string words) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<TMP_Text>(false))
                .Any(t => t.text.Contains(words));

        /// <summary>A picture to look over. The gate's three go to Builds/Screenshots, the rest to Logs/flow.</summary>
        private IEnumerator Picture(string name, bool gate = false, bool dark = false)
        {
            yield return null;
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var shot = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            var pixels = shot.GetPixels32();
            int lit = 0;
            for (int i = 0; i < pixels.Length; i += 97)
                if (pixels[i].r + pixels[i].g + pixels[i].b > 60) lit++;
            // a splash is words on black, so it only has to show something
            Assert.Greater(lit, pixels.Length / 97 / (dark ? 200 : 10), $"the {name} picture is nearly black");

            var folder = gate ? "Builds/Screenshots" : "Logs/flow";
            Directory.CreateDirectory(folder);
            File.WriteAllBytes($"{folder}/spire_{name}_{width}.png", shot.EncodeToPNG());
            Object.Destroy(shot);
        }
    }
}
#endif
