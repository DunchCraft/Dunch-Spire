#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;
using Spire.View;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Spire.Tests
{
    /// <summary>
    /// The character remake's gate: each remade hero idles, attacks, blocks, is hit and dies in a real fight, played
    /// through the real interface. A picture of each moment goes to Logs/flow.
    /// </summary>
    public sealed partial class GameFlowTests
    {
        private readonly HashSet<string> seen = new HashSet<string>();
        private string shot = "";      // put in front of each picture's clip name, so heroes do not overwrite each other

        public sealed class Remade
        {
            public string Cls, Key, Attack, Guard;
            public bool AllyGuard, Shadow;
            public override string ToString() => Key;
        }

        private static readonly Remade[] OtherHeroes =
        {
            new Remade { Cls = "mage", Key = "hs_mage", Attack = "m_bolt", Guard = "m_ward" },
            new Remade { Cls = "rogue", Key = "hs_rogue", Attack = "r_stab", Guard = "r_dodge" },
            new Remade { Cls = "cleric", Key = "hs_cleric", Attack = "c_smite", Guard = "c_word", AllyGuard = true },
            new Remade { Cls = "cleric", Key = "hs_shadow", Attack = "c_smite", Guard = "c_word", AllyGuard = true, Shadow = true },
            new Remade { Cls = "paladin", Key = "hs_paladin", Attack = "pa_strike", Guard = "pa_guard" },
            new Remade { Cls = "dk", Key = "hs_dk", Attack = "d_strike", Guard = "d_guard" },
            new Remade { Cls = "barbarian", Key = "hs_barbarian", Attack = "b_chop", Guard = "b_hide" },
            new Remade { Cls = "spellblade", Key = "hs_spellblade", Attack = "sb_slash", Guard = "sb_ward" },
            new Remade { Cls = "shaman", Key = "hs_shaman", Attack = "s_strike", Guard = "s_skin" },
            new Remade { Cls = "warlock", Key = "hs_warlock", Attack = "wl_bolt", Guard = "wl_skin" },
            new Remade { Cls = "monk", Key = "hs_monk", Attack = "mk_jab", Guard = "mk_guard" },
        };

        [UnityTest]
        public IEnumerator ARemadeHeroFightsAndFalls([ValueSource(nameof(OtherHeroes))] Remade who)
        {
            shot = who.Key + "_";
            yield return Load(1920, 1080);
            app.NewLobby(12345);
            yield return Frames(5);
            yield return Click("class-" + who.Cls);
            yield return Click("btn-add-hero");
            yield return Click("class-warrior");           // someone to carry the fight on when the hero falls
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

            var c = st.Combat;
            string me = app.Local[0], other = app.Local[1];
            var hero = c.Heroes[me];
            foreach (var e in c.Enemies) e.Hp = e.MaxHp = 400;
            if (who.Shadow) { hero.ShadowForm = true; app.Refresh(); yield return Frames(30); }
            yield return Click("party-" + me);
            var body = Object.FindObjectsByType<SpireActor>(FindObjectsSortMode.None)
                             .Single(a => a.definition.key == who.Key);
            Assert.IsNotNull(body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Facing"),
                who.Key + " on stage is still the painted relief");

            // ---- idle
            Deal(me, who.Attack, who.Guard);
            seen.Clear();
            yield return Watch(body, 45);
            yield return Picture("remake_" + shot + "idle");

            // ---- attack
            var foe = c.LivingEnemies().First();
            yield return Drag("hand " + who.Attack, ScreenOf(app.Hud.UnitHit(foe.TargetKey)));
            yield return Watch(body, 90);
            Assert.Greater(seen.Count, 1, "the attack card played no clip");

            // ---- block
            int armor = hero.Armor, clips = seen.Count;
            if (who.AllyGuard) yield return Drag("hand " + who.Guard, ScreenOf(app.Hud.UnitHit(hero.TargetKey)));
            else
            {
                yield return Click("hand " + who.Guard);
                yield return Click("hand " + who.Guard);
            }
            yield return Watch(body, 90);
            Assert.Greater(hero.Armor, armor, "the guard card gave no Armor");
            Assert.Greater(seen.Count, clips, "the guard card played no clip of its own: " + string.Join(", ", seen));

            // ---- be hit, then fall
            for (int turn = 0; turn < 8 && !seen.Contains(ActionClips.Hit); turn++) yield return EnemyTurn(body, me, other, false);
            for (int turn = 0; turn < 8 && c.Heroes[me].Hp > 0; turn++) yield return EnemyTurn(body, me, other, true);
            yield return Watch(body, 90);
            yield return Picture("remake_" + shot + "down");

            File.WriteAllText("Logs/flow/remake_" + shot + "clips.txt", string.Join("\n", seen.OrderBy(x => x)));
            CollectionAssert.IsSupersetOf(seen, new[] { ActionClips.Idle, ActionClips.Hit, ActionClips.Death },
                "seen: " + string.Join(", ", seen));
            Assert.IsTrue(body.Down, "the fallen " + who.Key + " did not stay down");
        }

        [UnityTest]
        public IEnumerator ARemadeWarriorFightsAndFalls()
        {
            shot = "";
            yield return Load(1920, 1080);
            app.NewLobby(12345);
            yield return Frames(5);
            yield return Click("class-warrior");
            yield return Click("btn-add-hero");
            yield return Click("class-cleric");            // someone to carry the fight on when the Warrior falls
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

            var c = st.Combat;
            string warrior = app.Local[0], priest = app.Local[1];
            foreach (var e in c.Enemies) e.Hp = e.MaxHp = 400;
            yield return Click("party-" + warrior);
            var body = Object.FindObjectsByType<SpireActor>(FindObjectsSortMode.None)
                             .Single(a => a.definition.key == "hs_warrior");
            Assert.IsNotNull(body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Facing"),
                "the Warrior on stage is still the painted relief");

            // ---- idle
            Deal(warrior, "w_strike", "w_guard");
            seen.Clear();
            yield return Watch(body, 45);
            yield return Picture("remake_idle");

            // ---- attack
            var foe = c.LivingEnemies().First();
            yield return Drag("hand w_strike", ScreenOf(app.Hud.UnitHit(foe.TargetKey)));
            yield return Watch(body, 75);

            // ---- block
            var hero = c.Heroes[warrior];
            int armor = hero.Armor;
            yield return Click("hand w_guard");
            yield return Click("hand w_guard");
            Assert.Greater(hero.Armor, armor, "the Defend card gave no Armor");
            yield return Watch(body, 60);

            // ---- be hit: take turns until the enemies pick him, then die the same way
            for (int turn = 0; turn < 8 && !seen.Contains(ActionClips.Hit); turn++) yield return EnemyTurn(body, warrior, priest, false);
            for (int turn = 0; turn < 8 && c.Heroes[warrior].Hp > 0; turn++) yield return EnemyTurn(body, warrior, priest, true);
            yield return Watch(body, 90);
            yield return Picture("remake_down");

            File.WriteAllText("Logs/flow/remake_clips.txt", string.Join("\n", seen.OrderBy(x => x)));
            CollectionAssert.IsSupersetOf(seen, new[]
            {
                ActionClips.Idle, ActionClips.For(AnimVerb.Slash), ActionClips.For(AnimVerb.GuardBrace),
                ActionClips.Hit, ActionClips.Death,
            }, "seen: " + string.Join(", ", seen));
            Assert.IsTrue(body.Down, "the fallen Warrior did not stay down");
        }

        private IEnumerator EnemyTurn(SpireActor body, string warrior, string priest, bool fatal)
        {
            var c = app.State.Combat;
            var hero = c.Heroes[warrior];
            var ally = c.Heroes[priest];
            ally.Hp = ally.MaxHp = 900;
            hero.Armor = 0;
            hero.Hp = fatal ? 1 : hero.MaxHp;
            app.Refresh();
            int number = c.Turn;
            for (int i = 0; i < 3 && c.Turn == number && app.State.Phase == SpirePhase.Combat; i++)
            {
                var me = app.Local.ToArray().First(id => c.Heroes[id].Hp > 0 && !c.Heroes[id].Done);
                yield return Click("party-" + me);
                yield return Click("btn-end-turn");
                yield return Watch(body, 3);
            }
            for (int i = 0; i < 1200 && app.Busy; i++) yield return Watch(body, 1);
            yield return Watch(body, 30);
        }

        /// <summary>Steps frames, noting each clip the body plays and picturing it once, near its blow.</summary>
        private IEnumerator Watch(SpireActor body, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                string clip = body.CurrentClip;
                if (clip == ActionClips.Idle) { seen.Add(clip); continue; }
                var found = body.definition.Find(clip);
                if (found == null || seen.Contains(clip)) continue;
                var events = AnimationUtility.GetAnimationEvents(found);
                float at = clip == ActionClips.Death ? found.length * 0.9f : events.Length > 0 ? events[0].time : found.length * 0.35f;
                if (body.Elapsed < at) continue;
                seen.Add(clip);
                yield return Picture("remake_" + shot + clip);
            }
        }
    }
}
#endif
