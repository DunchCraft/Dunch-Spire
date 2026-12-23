#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.View;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Spire.Tests
{
    /// <summary>Runs the showcase: every verb on every hero, every move on every enemy, then the group picture.</summary>
    public sealed class ShowcasePlayTests
    {
        private const string Scene = "Assets/_Spire/Scenes/AnimationShowcase.unity";
        private const float Frame = 1f / 30f;

        private AnimationShowcase _show;
        private CombatChoreographer _stage;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.captureDeltaTime = Frame;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _show = UnityEngine.Object.FindAnyObjectByType<AnimationShowcase>();
            _stage = _show.choreographer;
            _show.autoPlay = false;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.captureDeltaTime = 0f;
            yield return null;
        }

        /// <summary>Watches one body: which hits arrived, when, and how far from rest it was at the time.</summary>
        private sealed class Watch : IDisposable
        {
            public readonly SpireActor Actor;
            public string Clip;
            public int Hits;
            public float Latest, Furthest;
            private readonly Transform[] _bones;
            private readonly (Vector3 p, Quaternion r, Vector3 s)[] _rest;
            private bool _measure;

            public Watch(SpireActor actor)
            {
                Actor = actor;
                _bones = actor.transform.GetChild(0).GetComponentsInChildren<Transform>();
                var model = actor.definition.prefab.transform.GetChild(0).GetComponentsInChildren<Transform>();
                _rest = model.Select(b => (b.localPosition, b.localRotation, b.localScale)).ToArray();
                actor.Hit += OnHit;
            }

            public void Expect(string clip)
            {
                Clip = clip;
                Hits = 0;
                Latest = Furthest = 0f;
                _measure = false;
            }

            private void OnHit(SpireActor a, string clip, int index)
            {
                if (clip != Clip) return;
                Hits++;
                Latest = Mathf.Max(Latest, a.Elapsed);
                _measure = true;
            }

            /// <summary>Call once a frame, after the pose for the frame has been applied.</summary>
            public void Look()
            {
                if (!_measure || Actor == null) return;
                _measure = false;
                for (int i = 1; i < _bones.Length; i++)
                {
                    Furthest = Mathf.Max(Furthest, Quaternion.Angle(_bones[i].localRotation, _rest[i].r) / 2f);
                    Furthest = Mathf.Max(Furthest, (_bones[i].localPosition - _rest[i].p).magnitude * 50f);
                    Furthest = Mathf.Max(Furthest, (_bones[i].localScale - _rest[i].s).magnitude * 50f);
                }
            }

            public void Dispose()
            {
                if (Actor != null) Actor.Hit -= OnHit;
            }
        }

        private static IEnumerator Run(IReadOnlyList<Watch> watches, float seconds)
        {
            for (float t = 0f; t < seconds; t += Frame)
            {
                yield return new WaitForEndOfFrameOrNext();
                foreach (var w in watches) w.Look();
            }
        }

        /// <summary>WaitForEndOfFrame never returns in a batch run, so wait one frame instead.</summary>
        private sealed class WaitForEndOfFrameOrNext : CustomYieldInstruction
        {
            private readonly int _frame = Time.frameCount;
            public override bool keepWaiting => Time.frameCount == _frame;
        }

        private static void Check(Watch w, List<string> problems)
        {
            var clip = w.Actor.definition.Find(w.Clip);
            string who = w.Actor.definition.key + " " + w.Clip;
            if (clip == null) { problems.Add(who + ": no clip"); return; }
            if (clip.events.Length == 0) return;
            if (w.Hits < clip.events.Length) problems.Add($"{who}: {w.Hits} of {clip.events.Length} hits fired");
            if (w.Latest > clip.length + Frame) problems.Add($"{who}: a hit fired at {w.Latest} of {clip.length}");
            if (w.Furthest < 1f) problems.Add($"{who}: still in the rest pose at its hit");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EveryVerbPlaysOnEveryHero()
        {
            Assert.AreEqual(12, _show.Heroes.Count);
            var watches = _show.Heroes.Select(h => new Watch(h)).ToList();
            var problems = new List<string>();
            var verbs = (AnimVerb[])Enum.GetValues(typeof(AnimVerb));
            Assert.AreEqual(21, verbs.Length);
            int plays = 0, summons = 0;

            foreach (var verb in verbs)
            {
                for (int i = 0; i < watches.Count; i++)
                {
                    watches[i].Expect(ActionClips.For(verb));
                    _show.PlayVerb(i, verb, i % _show.Enemies.Count);
                    plays++;
                }
                yield return Run(watches, watches.Max(w => w.Actor.definition.Find(w.Clip).length) + 0.6f);
                foreach (var w in watches) Check(w, problems);
                if (verb == AnimVerb.SummonTotem || verb == AnimVerb.SummonDemon) summons += _stage.Summoned.Count;
            }
            foreach (var w in watches) w.Dispose();

            Assert.AreEqual(12 * 21, plays);
            Assert.Greater(summons, 0, "totems and demons should have appeared");
            Assert.IsEmpty(problems, string.Join("\n", problems.Take(30)));
            // Everyone is back on their own spot.
            for (int i = 0; i < _show.Heroes.Count; i++)
                Assert.Less(Mathf.Abs(_show.Heroes[i].transform.position.y), 0.01f);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EveryMovePlaysOnEveryEnemy()
        {
            var library = _show.characters;
            var keys = library.characters.Where(c => c.group == "Bosses" || c.group == "Minions" || c.group == "Elites" || c.group == "Mobs")
                .Select(c => c.key).ToList();
            Assert.AreEqual(39, keys.Count);
            foreach (var e in _show.Enemies) e.gameObject.SetActive(false);

            var problems = new List<string>();
            var targets = _show.Heroes;
            int plays = 0;
            for (int from = 0; from < keys.Count; from += 13)
            {
                var bodies = keys.Skip(from).Take(13)
                    .Select((k, i) => library.Spawn(k, new Vector3(0.5f + i % 7 * 1.3f, 0f, i / 7 * 3f - 1f))).ToList();
                yield return null;
                var watches = bodies.Select(b => new Watch(b)).ToList();

                foreach (var kind in ActionClips.IntentKinds)
                {
                    string clip = ActionClips.ForIntent(kind);
                    foreach (var w in watches)
                    {
                        w.Expect(clip);
                        _stage.PerformIntent(w.Actor, targets, kind, AnimationShowcase.EnemyElement(w.Actor.definition.key), "m_skel");
                        plays++;
                    }
                    yield return Run(watches, watches.Max(w => w.Actor.definition.Find(clip).length) + 0.25f);
                    foreach (var w in watches)
                    {
                        Check(w, problems);
                        if ((kind == "C" || kind == "W") && w.Actor.CurrentClip != clip) problems.Add($"{w.Actor.definition.key}: {clip} did not keep looping");
                    }
                    _stage.ClearSummons();
                }

                var states = new (string clip, Action<SpireActor> go)[]
                {
                    (ActionClips.ChargeUnleash, a => _stage.Unleash(a, targets, VfxElement.Fire)),
                    (ActionClips.ChargeInterrupted, a => _stage.Interrupt(a)),
                    (ActionClips.Enrage, a => _stage.Enrage(a)),
                    (ActionClips.Stun, a => _stage.Stun(a, true)),
                    (ActionClips.Hit, a => { _stage.Stun(a, false); a.Play(ActionClips.Hit); }),
                    (ActionClips.Death, a => _stage.Die(a)),
                    (ActionClips.Revive, a => _stage.Raise(a)),
                };
                foreach (var (clip, go) in states)
                {
                    foreach (var w in watches)
                    {
                        w.Expect(clip);
                        go(w.Actor);
                        plays++;
                    }
                    yield return Run(watches, watches.Max(w => w.Actor.definition.Find(clip).length) + 0.25f);
                    // A looping stun has no hit frame of its own; everything else must land one.
                    if (clip != ActionClips.Stun) foreach (var w in watches) Check(w, problems);
                    if (clip == ActionClips.Death)
                        foreach (var w in watches)
                            if (!w.Actor.Down || w.Actor.CurrentClip != ActionClips.Death) problems.Add(w.Actor.definition.key + ": did not stay down");
                }

                foreach (var w in watches) w.Dispose();
                foreach (var b in bodies) UnityEngine.Object.Destroy(b.gameObject);
                yield return null;
            }
            Assert.AreEqual(39 * (ActionClips.IntentKinds.Length + 7), plays);
            Assert.IsEmpty(problems, string.Join("\n", problems.Take(30)));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator TotemsTownsfolkAndPetsPlay()
        {
            var problems = new List<string>();
            var bodies = new List<SpireActor>();
            int n = 0;
            foreach (var c in _show.characters.characters.Where(c => c.group == "Totems" || c.group == "NPCs" || c.group == "Pets"))
                bodies.Add(_show.characters.Spawn(c.key, new Vector3(n++ % 11 * 1.3f - 6f, 0f, -3f)));
            yield return null;
            var watches = bodies.Select(b => new Watch(b)).ToList();

            foreach (var pick in new[] { 0, 1, 2 })
            {
                foreach (var w in watches)
                {
                    string g = w.Actor.definition.group;
                    string clip = g == "Totems" ? new[] { ActionClips.TotemSummon, ActionClips.TotemPulse, ActionClips.TotemShatter }[pick]
                        : g == "NPCs" ? new[] { ActionClips.GestureOffer, ActionClips.GestureNod, ActionClips.Idle }[pick]
                        : new[] { "Move_Attack", "Move_Strength", ActionClips.Death }[pick];
                    w.Expect(clip);
                    if (w.Actor.Play(clip) <= 0f) problems.Add(w.Actor.definition.key + " " + clip + ": no clip");
                }
                yield return Run(watches, 2.4f);
                foreach (var w in watches) Check(w, problems);
            }
            foreach (var w in watches) w.Dispose();
            Assert.IsEmpty(problems, string.Join("\n", problems.Take(30)));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator GroupPicture()
        {
            for (int i = 0; i < 20; i++) yield return null;      // let everyone settle into their idle
            yield return _show.Portrait();

            var cam = Camera.main;
            const int width = 1920, height = 1080;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(cam, request);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var shot = new Texture2D(width, height, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            Directory.CreateDirectory("Builds/Screenshots");
            File.WriteAllBytes("Builds/Screenshots/spire_anim_showcase.png", shot.EncodeToPNG());

            var pixels = shot.GetPixels32();
            var seen = new HashSet<int>();
            for (int i = 0; i < pixels.Length; i += 97) seen.Add(pixels[i].r / 8 * 1024 + pixels[i].g / 8 * 32 + pixels[i].b / 8);
            UnityEngine.Object.Destroy(shot);
            target.Release();
            Assert.Greater(seen.Count, 500, "the picture is close to blank");
        }
    }
}
#endif
