#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Spire.Engine;
using Spire.View;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Spire.Tests
{
    /// <summary>
    /// The enemy remake's gate: each remade enemy idles, makes its move, is hit and dies in a real fight, played through
    /// the real interface. A picture of each moment goes to Logs/flow.
    /// </summary>
    public sealed partial class GameFlowTests
    {
        private readonly Dictionary<string, HashSet<string>> played = new Dictionary<string, HashSet<string>>();

        [UnityTest]
        public IEnumerator TheRemadeCommonEnemiesFightAndFall() => FightAndFall("remake_mobs", "skel", "ghoul", "goblin", "spore");

        // the six minions of the second batch, in two groups: a fight holds five enemies at most
        [UnityTest]
        public IEnumerator TheRemadeThrallsFightAndFall() => FightAndFall("remake_thralls", "bm_blood", "bm_pox", "bm_crag");

        [UnityTest]
        public IEnumerator TheRemadeArmedMinionsFightAndFall() => FightAndFall("remake_armed", "bm_frost", "bm_ember", "bm_einherjar");

        [UnityTest]
        public IEnumerator TheRemadeImpFightsAndFalls() => FightAndFall("remake_imp", "imp");

        [UnityTest]
        public IEnumerator TheRemadeWraithFightsAndFalls() => FightAndFall("remake_wraith", "bm_wraith");

        [UnityTest]
        public IEnumerator TheRemadeWhelpAndShardFightAndFall() => FightAndFall("remake_whelp", "bm_whelp", "bm_shard");

        // the bodies that are no biped, each with a skeleton of its own
        [UnityTest]
        public IEnumerator TheRemadeCrawlersFightAndFall() => FightAndFall("remake_crawlers", "spider", "hound", "ooze");

        [UnityTest]
        public IEnumerator TheRemadeSwarmsFightAndFall() => FightAndFall("remake_swarms", "rats", "bats");

        /// <summary>The Warlock's three imps are the remade Imp in its colours, turned round to face the enemy.</summary>
        [UnityTest]
        public IEnumerator TheImpPetsStandFacingTheEnemy()
        {
            yield return StartAFight("warlock");
            var st = app.State;
            var hero = st.Combat.Heroes[app.Local[0]];
            var ids = new[] { "imp", "blight", "venom" };
            foreach (var id in ids) hero.Demons.Add(new Summon(id, 3, new[] { 4 }));
            app.Refresh();
            yield return Frames(90);

            var skins = new HashSet<Texture>();
            foreach (var id in ids)
            {
                var pet = Object.FindObjectsByType<SpireActor>(FindObjectsSortMode.None).Single(a => a.definition.key == "pet_" + id);
                var bones = pet.GetComponentsInChildren<Transform>();
                Vector3 Bone(string name) => bones.Single(t => t.name == name).position;
                Assert.IsTrue(bones.Any(t => t.name == "Facing"), pet.definition.key + " is still the painted relief");
                // an imp holds both hands out in front of it, and the enemy stands to the right
                Assert.Greater((Bone("Hand_L").x + Bone("Hand_R").x) / 2, Bone("Hips").x, pet.definition.key + " faces away");
                Assert.AreEqual(ActionClips.Idle, pet.CurrentClip, pet.definition.key);
                skins.Add(pet.skin.sharedMaterial.GetTexture("_BaseMap"));
            }
            Assert.AreEqual(3, skins.Count, "each imp has its own colour");
            yield return Picture("remake_pets");
        }

        /// <summary>The boss minions are named by their painting; the other enemies' paintings add an "m_".</summary>
        private static string ArtKey(string id) => id.StartsWith("bm_", System.StringComparison.Ordinal) ? id : "m_" + id;

        private IEnumerator StartAFight(params string[] classes)
        {
            yield return Load(1920, 1080);
            app.NewLobby(12345);
            yield return Frames(5);
            for (int i = 0; i < classes.Length; i++)
            {
                if (i > 0) yield return Click("btn-add-hero");
                yield return Click("class-" + classes[i]);
            }
            yield return Click("btn-start");
            yield return Frames(30);

            var st = app.State;
            int node = st.Map.Start[0];
            st.Map.Nodes[node].Type = "fight";
            app.Refresh();
            yield return Frames(30);
            for (int i = 0; i < 4 && st.Phase != SpirePhase.Combat; i++)
            {
                yield return Click("node-" + node);
                yield return Frames(15);
            }
            yield return Frames(60);
            Assert.AreEqual(SpirePhase.Combat, st.Phase, "the fight did not start");
        }

        private IEnumerator FightAndFall(string picture, params string[] ids)
        {
            yield return StartAFight("warrior", "cleric");
            var st = app.State;

            // the enemies of this batch in place of whoever was drawn
            var c = st.Combat;
            c.Enemies.Clear();
            var spawn = typeof(CombatRules).GetMethod("Spawn", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (var id in ids) spawn.Invoke(null, new object[] { st, c, id, 1 });
            foreach (var e in c.Enemies) e.Hp = e.MaxHp = 400;
            st.Normalize();                                   // seats each newcomer on its own pedestal
            app.Refresh();
            yield return Frames(60);

            var bodies = ids.Select(id => Object.FindObjectsByType<SpireActor>(FindObjectsSortMode.None)
                                                .Single(a => a.definition.key == ArtKey(id))).ToList();
            played.Clear();
            foreach (var body in bodies)
            {
                Assert.IsNotNull(body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Facing"),
                    body.definition.key + " on stage is still the painted relief");
                played[body.definition.key] = new HashSet<string>();
            }
            yield return WatchAll(bodies, 45);
            yield return Picture(picture);

            // ---- their moves: end turns until every one of them has made one
            string warrior = app.Local[0], priest = app.Local[1];
            for (int turn = 0; turn < 6 && bodies.Any(b => !played[b.definition.key].Any(IsMove)); turn++)
            {
                foreach (var id in app.Local) c.Heroes[id].Hp = c.Heroes[id].MaxHp = 900;
                app.Refresh();
                int number = c.Turn;
                for (int i = 0; i < 3 && c.Turn == number; i++)
                {
                    yield return Click("party-" + app.Local.First(id => !c.Heroes[id].Done));
                    yield return Click("btn-end-turn");
                    yield return WatchAll(bodies, 3);
                }
                for (int i = 0; i < 1200 && app.Busy; i++) yield return WatchAll(bodies, 1);
                yield return WatchAll(bodies, 45);
            }

            // ---- be hit, then fall, one at a time
            yield return Click("party-" + warrior);
            foreach (bool killing in new[] { false, true })
                foreach (var enemy in c.Enemies.ToList())
                {
                    enemy.Armor = 0;
                    if (killing) enemy.Hp = 1;
                    Deal(warrior, "w_strike");
                    yield return Frames(3);
                    // a pixel off centre: Unity misses the exact middle of some rectangles, on the seam between its two halves
                    yield return Drag("hand w_strike", ScreenOf(app.Hud.UnitHit(enemy.TargetKey)) + Vector2.right);
                    yield return WatchAll(bodies, 75);
                }

            foreach (var id in ids)
            {
                var clips = played[ArtKey(id)];
                string all = ArtKey(id) + " played: " + string.Join(", ", clips.OrderBy(x => x));
                Debug.Log("SPIRE " + all);
                CollectionAssert.IsSupersetOf(clips, new[] { ActionClips.Idle, ActionClips.Hit, ActionClips.Death }, all);
                Assert.IsTrue(clips.Any(IsMove), "no move of its own - " + all);
            }
        }

        private static bool IsMove(string clip) => clip.StartsWith("Move_", System.StringComparison.Ordinal);

        /// <summary>Steps frames, noting each clip each body plays and picturing it once, near its blow.</summary>
        private IEnumerator WatchAll(List<SpireActor> bodies, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                foreach (var body in bodies)
                {
                    if (body == null) continue;                      // the fallen leave the stage
                    var seenByIt = played[body.definition.key];
                    string clip = body.CurrentClip;
                    if (clip == ActionClips.Idle) { seenByIt.Add(clip); continue; }
                    var found = body.definition.Find(clip);
                    if (found == null || seenByIt.Contains(clip)) continue;
                    var events = AnimationUtility.GetAnimationEvents(found);
                    float at = clip == ActionClips.Death ? found.length * 0.35f
                             : events.Length > 0 ? events[0].time : found.length * 0.35f;
                    if (body.Elapsed < at) continue;
                    seenByIt.Add(clip);
                    yield return Picture("remake_" + body.definition.key + "_" + clip);
                }
            }
        }
    }
}
#endif
