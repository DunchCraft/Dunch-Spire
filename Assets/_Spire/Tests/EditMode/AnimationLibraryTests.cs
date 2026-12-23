using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.View;
using UnityEditor;
using UnityEngine;

namespace Spire.Tests
{
    /// <summary>The clips and effects are all there, and every curve finds the bone it names.</summary>
    public sealed class AnimationLibraryTests
    {
        private static CharacterLibrary Library =>
            AssetDatabase.LoadAssetAtPath<CharacterLibrary>("Assets/_Spire/Art/Definitions/CharacterLibrary.asset");

        private static VfxLibrary Effects =>
            AssetDatabase.LoadAssetAtPath<VfxLibrary>("Assets/_Spire/Art/VFX/VfxLibrary.asset");

        private static IEnumerable<CharacterDefinition> Group(params string[] groups) =>
            Library.characters.Where(c => groups.Contains(c.group));

        private static IEnumerable<string> Common => new[]
        {
            ActionClips.Idle, ActionClips.Hit, ActionClips.Stun, ActionClips.Death, ActionClips.Revive,
        };

        private static void RequireAll(CharacterDefinition c, IEnumerable<string> names, List<string> missing)
        {
            foreach (var n in names)
                if (c.Find(n) == null) missing.Add(c.key + " " + n);
        }

        [Test]
        public void EveryHeroHasEveryVerbAndStance()
        {
            var heroes = Group("Heroes").ToList();
            Assert.AreEqual(12, heroes.Count);
            var verbs = Enum.GetValues(typeof(AnimVerb)).Cast<AnimVerb>().Select(ActionClips.For).ToList();
            var missing = new List<string>();
            foreach (var h in heroes)
            {
                RequireAll(h, verbs.Concat(Common), missing);
                foreach (var s in ActionClips.StancesFor(h.key))
                    RequireAll(h, new[] { ActionClips.StanceIdle(s), ActionClips.StanceEnter(s) }, missing);
            }
            Assert.IsEmpty(missing, string.Join(", ", missing));
        }

        [Test]
        public void EveryEnemyHasEveryMove()
        {
            var enemies = Group("Bosses", "Minions", "Elites", "Mobs").ToList();
            Assert.AreEqual(39, enemies.Count);
            var moves = ActionClips.IntentKinds.Select(ActionClips.ForIntent)
                .Concat(new[] { ActionClips.ChargeUnleash, ActionClips.ChargeInterrupted, ActionClips.Enrage }).Concat(Common).ToList();
            var missing = new List<string>();
            foreach (var e in enemies) RequireAll(e, moves, missing);
            // Every move the bestiary actually names.
            foreach (var def in SpireCatalog.Enemies.All)
                foreach (var move in def.Pattern)
                    CollectionAssert.Contains(ActionClips.IntentKinds, move.Kind, def.Id);
            Assert.IsEmpty(missing, string.Join(", ", missing));
        }

        [Test]
        public void TotemsTownsfolkAndPetsCanMove()
        {
            var missing = new List<string>();
            foreach (var t in Group("Totems"))
                RequireAll(t, new[] { ActionClips.Idle, ActionClips.TotemPulse, ActionClips.TotemSummon, ActionClips.TotemShatter }, missing);
            foreach (var n in Group("NPCs"))
                RequireAll(n, new[] { ActionClips.Idle, ActionClips.GestureOffer, ActionClips.GestureNod }, missing);
            foreach (var p in Group("Pets"))
                RequireAll(p, ActionClips.IntentKinds.Select(ActionClips.ForIntent).Concat(Common), missing);
            Assert.IsEmpty(missing, string.Join(", ", missing));
            Assert.AreEqual(10, Group("Totems").Count());
            Assert.AreEqual(76, Library.characters.Length);
        }

        [Test]
        public void EveryCurveFindsItsBone()
        {
            var broken = new List<string>();
            int curves = 0;
            foreach (var c in Library.characters)
            {
                var root = c.prefab.transform;
                foreach (var clip in c.clips)
                    foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                    {
                        curves++;
                        if (root.Find(binding.path) == null) broken.Add($"{c.key} {clip.name} {binding.path}");
                    }
            }
            Assert.Greater(curves, 60000);
            Assert.IsEmpty(broken.Take(20), $"{broken.Count} curves point at nothing");
        }

        [Test]
        public void HitFramesFallInsideTheirClips()
        {
            var bad = new List<string>();
            foreach (var c in Library.characters)
                foreach (var clip in c.clips)
                {
                    var events = AnimationUtility.GetAnimationEvents(clip);
                    // Loops and the flinch strike nothing; every other action must say when it lands.
                    if (!clip.isLooping && clip.name != ActionClips.Hit && events.Length == 0) bad.Add($"{c.key} {clip.name} has no hit frame");
                    for (int i = 0; i < events.Length; i++)
                    {
                        var e = events[i];
                        if (e.time <= 0f || e.time > clip.length) bad.Add($"{c.key} {clip.name} hit at {e.time} of {clip.length}");
                        if (e.functionName != nameof(SpireActor.OnHit) || e.stringParameter != clip.name || e.intParameter != i)
                            bad.Add($"{c.key} {clip.name} event {i} is wired wrongly");
                    }
                }
            Assert.IsEmpty(bad.Take(20), $"{bad.Count} problems");
        }

        /// <summary>No action may sit in the painted rest pose: that is what a failed binding looks like.</summary>
        [Test]
        public void EveryActionLeavesTheRestPose()
        {
            var still = new List<string>();
            foreach (var c in Library.characters.Where(c => c.group != "Pets"))
            {
                var go = UnityEngine.Object.Instantiate(c.prefab);
                try
                {
                    var bones = go.GetComponentsInChildren<Transform>();
                    var rest = bones.Select(b => (b.localPosition, b.localRotation, b.localScale)).ToArray();
                    foreach (var clip in c.clips)
                    {
                        if (clip.name == ActionClips.Idle) continue;
                        var events = AnimationUtility.GetAnimationEvents(clip);
                        float at = events.Length > 0 ? events[0].time : clip.length * 0.5f;
                        for (int i = 0; i < bones.Length; i++)
                            (bones[i].localPosition, bones[i].localRotation, bones[i].localScale) = rest[i];
                        clip.SampleAnimation(go, at);
                        float turned = 0f, moved = 0f;
                        for (int i = 0; i < bones.Length; i++)
                        {
                            turned = Mathf.Max(turned, Quaternion.Angle(bones[i].localRotation, rest[i].localRotation));
                            moved = Mathf.Max(moved, (bones[i].localPosition - rest[i].localPosition).magnitude);
                            moved = Mathf.Max(moved, (bones[i].localScale - rest[i].localScale).magnitude);
                        }
                        if (turned < 2f && moved < 0.02f) still.Add($"{c.key} {clip.name} ({turned:F1} deg, {moved:F3})");
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
            Assert.IsEmpty(still.Take(20), $"{still.Count} clips barely move");
        }

        [Test]
        public void PrefabsAreDressedAndDefined()
        {
            foreach (var c in Library.characters)
            {
                Assert.IsNotNull(c.prefab, c.key);
                var actor = c.prefab.GetComponent<SpireActor>();
                Assert.AreSame(c, actor.definition, c.key);
                Assert.IsNotNull(actor.skin, c.key);
                var materials = actor.skin.sharedMaterials;
                Assert.AreEqual(actor.skin.sharedMesh.subMeshCount, materials.Length, c.key);
                foreach (var m in materials)
                {
                    Assert.IsNotNull(m, c.key);
                    Assert.AreNotEqual("Hidden/InternalErrorShader", m.shader.name, c.key);
                    Assert.IsNotNull(m.mainTexture, c.key + " " + m.name);
                }
            }
        }

        [Test]
        public void EveryElementHasItsEffects()
        {
            var library = Effects;
            var elements = Enum.GetValues(typeof(VfxElement)).Cast<VfxElement>().ToList();
            Assert.AreEqual(15, elements.Count);
            foreach (var element in elements)
            {
                var set = library.Of(element);
                foreach (var prefab in new[] { set.cast, set.projectile, set.impact, set.falling, set.curse })
                    Intact(prefab, element.ToString());
            }
            foreach (var prefab in new[]
            {
                library.slashArc, library.knife, library.beam, library.shockwave, library.blockSparks, library.summonCircle,
                library.heal, library.buff, library.stun, library.death, library.revive, library.stoneShards,
            })
                Intact(prefab, "shared");
        }

        private static void Intact(GameObject prefab, string what)
        {
            Assert.IsNotNull(prefab, what);
            Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(prefab), prefab.name);
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                var m = renderer.sharedMaterial;
                // A trail-only particle system may leave its second slot empty; the first must be drawn with something.
                Assert.IsNotNull(m, prefab.name + " " + renderer.name);
                Assert.AreEqual("Spire/VFX/Particle", m.shader.name, prefab.name + " " + renderer.name);
                Assert.IsNotNull(m.GetTexture("_MainTex"), prefab.name + " " + m.name);
            }
        }
    }
}
