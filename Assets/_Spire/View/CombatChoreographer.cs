using System;
using System.Collections;
using System.Collections.Generic;
using Spire.Data;
using UnityEngine;

namespace Spire.View
{
    /// <summary>
    /// Stages an action: plays the body's clip, moves it into range and back, and sets off effects, hit reactions,
    /// hit-stop and camera trauma on the clip's impact frames. It shows what happened; it never decides it.
    /// </summary>
    public sealed class CombatChoreographer : MonoBehaviour
    {
        private const float TowardCamera = 0.6f;

        public VfxLibrary vfx;
        public CharacterLibrary characters;
        public CameraShake shake;

        /// <summary>Totems and demons brought onto the stage by the last summons.</summary>
        public readonly List<SpireActor> Summoned = new List<SpireActor>();

        private readonly Dictionary<SpireActor, GameObject> _auras = new Dictionary<SpireActor, GameObject>();
        private readonly Dictionary<SpireActor, Vector3> _homes = new Dictionary<SpireActor, Vector3>();

        // ------------------------------------------------------------ places

        private static Vector3 Near(Vector3 p) => p + Vector3.back * TowardCamera;
        private static Vector3 Chest(SpireActor a) => Near(a.Socket("chest_fx_joint").position);
        private static Vector3 Ground(SpireActor a) => Near(a.transform.position + Vector3.up * 0.04f);
        private static Vector3 Over(SpireActor a) => Near(a.transform.position + Vector3.up * (a.Height * 1.08f));
        private static float Size(SpireActor a) => Mathf.Clamp(a.Height / 1.8f, 0.7f, 1.7f);

        /// <summary>A flash that colours a body without painting over it.</summary>
        private static Color Tinted(Color c, float mix, float bright) => Color.Lerp(Color.white, c, mix) * bright;

        /// <summary>The hand that is farther out in front: where a spell leaves the body.</summary>
        private static Transform Hand(SpireActor a)
        {
            Transform r = a.Socket("R_equip_joint"), l = a.Socket("L_equip_joint");
            return (r.position.x - l.position.x) * a.Facing >= 0f ? r : l;
        }

        private GameObject Spawn(GameObject prefab, Vector3 at, float size = 1f, Transform parent = null)
        {
            if (prefab == null) return null;
            var go = Instantiate(prefab, at, prefab.transform.rotation, parent);
            go.transform.localScale = prefab.transform.localScale * size;
            return go;
        }

        private void Shake(float amount)
        {
            if (shake != null) shake.Add(amount);
        }

        private void Fly(GameObject prefab, Vector3 from, Vector3 to, float duration, float arc, float size, Action arrived)
        {
            var go = Spawn(prefab, from, size);
            var flight = go != null ? go.GetComponent<VfxFlight>() : null;
            if (flight != null) flight.Launch(from, to, duration, arc, arrived);
            else arrived?.Invoke();
        }

        /// <summary>What happens to the one struck.</summary>
        private void Land(SpireActor source, SpireActor target, VfxElement element, bool heavy)
        {
            if (target == null) return;
            var set = vfx.Of(element);
            Spawn(set.impact, Chest(target), Size(target) * (heavy ? 1.35f : 1f));
            if (!target.Down)
            {
                target.Play(ActionClips.Hit, 0.04f);
                target.Flash(Tinted(set.color, 0.45f, 1.5f));
            }
            if (heavy)
            {
                source.Freeze(0.09f);
                target.Freeze(0.09f);
                Shake(0.55f);
            }
        }

        // ------------------------------------------------------------ timing

        /// <summary>Plays a clip and calls back on each of its hit frames. Returns when the clip is over.</summary>
        private IEnumerator Act(SpireActor source, string clip, Action<int> onHit, Action<float, float> move = null)
        {
            void Listen(SpireActor a, string name, int index)
            {
                if (name == clip) onHit?.Invoke(index);
            }

            source.Hit += Listen;
            float length = source.Play(clip);
            float waited = 0f;
            // The waited limit keeps a body that is held still (or destroyed) from stalling the fight.
            while (source != null && source.CurrentClip == clip && source.Elapsed < length && waited < length + 1.5f)
            {
                move?.Invoke(source.Elapsed, length);
                waited += Time.deltaTime;
                yield return null;
            }
            if (source != null)
            {
                move?.Invoke(length, length);
                source.Hit -= Listen;
            }
        }

        private static float FirstHit(SpireActor a, string clip, float fallback)
        {
            var found = a.definition.Find(clip);
            return found != null && found.events.Length > 0 ? found.events[0].time : fallback;
        }

        private static float LastHit(SpireActor a, string clip, float fallback)
        {
            var found = a.definition.Find(clip);
            return found != null && found.events.Length > 0 ? found.events[found.events.Length - 1].time : fallback;
        }

        /// <summary>Carries the body into reach before its first blow and home again after its last.</summary>
        private Action<float, float> Approach(SpireActor source, SpireActor target, string clip)
        {
            if (!_homes.TryGetValue(source, out var home)) _homes[source] = home = source.transform.position;
            float side = Mathf.Sign(target.transform.position.x - home.x);
            var there = target.transform.position + new Vector3(-side * (source.Height * 0.5f + target.Height * 0.3f), 0f, -0.15f);
            float arrive = Mathf.Max(0.05f, FirstHit(source, clip, 0.4f) * 0.9f), leave = LastHit(source, clip, 0.6f) + 0.16f;
            return (t, length) =>
            {
                float u = t <= leave
                    ? Mathf.SmoothStep(0f, 1f, t / arrive)
                    : 1f - Mathf.SmoothStep(0f, 1f, (t - leave) / Mathf.Max(0.05f, length - leave));
                var p = Vector3.LerpUnclamped(home, there, u);
                p.y = home.y;
                source.transform.position = p;
            };
        }

        // ------------------------------------------------------------ card verbs

        private static bool Melee(AnimVerb v) =>
            v == AnimVerb.Slash || v == AnimVerb.HeavySlam || v == AnimVerb.Whirlwind || v == AnimVerb.Thrust ||
            v == AnimVerb.ShieldBash || v == AnimVerb.MartialJab || v == AnimVerb.FlyingKick || v == AnimVerb.SpinKata;

        /// <param name="targets">Who is aimed at: enemies for attacks, allies for heals.</param>
        /// <param name="summon">Key of the totem or demon a summoning verb brings out.</param>
        /// <param name="minion">The demon a sacrifice gives up.</param>
        public Coroutine Perform(SpireActor source, IReadOnlyList<SpireActor> targets, AnimVerb verb, VfxElement element,
            bool crit = false, string summon = null, SpireActor minion = null) =>
            StartCoroutine(Verb(source, targets, verb, element, crit, summon, minion));

        private IEnumerator Verb(SpireActor source, IReadOnlyList<SpireActor> targets, AnimVerb verb, VfxElement element,
            bool crit, string summon, SpireActor minion)
        {
            string clip = ActionClips.For(verb);
            var set = vfx.Of(element);
            var first = targets != null && targets.Count > 0 ? targets[0] : null;
            var all = targets ?? Array.Empty<SpireActor>();
            float side = source.Facing;
            bool heavy = crit || verb == AnimVerb.HeavySlam;

            if (Melee(verb))
            {
                bool sweeping = verb == AnimVerb.Whirlwind || verb == AnimVerb.SpinKata;
                yield return Act(source, clip, hit =>
                {
                    var struck = sweeping ? all : first != null ? new[] { first } : all;
                    foreach (var t in struck)
                    {
                        Slash(source, t, verb, set.color, hit);
                        Land(source, t, element, heavy);
                    }
                    if (verb == AnimVerb.HeavySlam && first != null)
                    {
                        Spawn(vfx.shockwave, Ground(first), Size(first));
                        Spawn(vfx.stoneShards, Ground(first), Size(first));
                    }
                    if (verb == AnimVerb.ShieldBash && first != null) Spawn(vfx.blockSparks, Chest(first), Size(first));
                    if (crit) Shake(0.3f);
                }, first != null ? Approach(source, first, clip) : null);
                yield break;
            }

            switch (verb)
            {
                case AnimVerb.KnifeThrow:
                    yield return Act(source, clip, hit =>
                    {
                        if (first == null) return;
                        var to = Chest(first) + new Vector3(0f, (hit - 1) * 0.25f, 0f);
                        Fly(vfx.knife, Near(Hand(source).position), to, 0.2f, 0.12f * (1 - hit), Size(source), () => Land(source, first, element, crit));
                    });
                    break;

                case AnimVerb.CastProjectile:
                    Spawn(set.cast, Near(Hand(source).position), Size(source), Hand(source));
                    yield return Act(source, clip, hit =>
                    {
                        if (first != null)
                            Fly(set.projectile, Near(Hand(source).position), Chest(first), 0.26f, 0.3f, Size(source), () => Land(source, first, element, crit));
                    });
                    break;

                case AnimVerb.CastBeam:
                    Spawn(set.cast, Near(Hand(source).position), Size(source), Hand(source));
                    yield return Act(source, clip, hit =>
                    {
                        if (first == null) return;
                        if (hit == 0)
                        {
                            float held = LastHit(source, clip, 1.2f) - FirstHit(source, clip, 0.5f) + 0.2f;
                            var beam = Spawn(vfx.beam, Vector3.zero);
                            var ray = beam != null ? beam.GetComponent<VfxBeam>() : null;
                            if (ray != null)
                            {
                                if (element == VfxElement.Lightning) ray.jitter = 0.22f;
                                ray.Set(Near(Hand(source).position), Chest(first), held, set.color, Hand(source));
                            }
                        }
                        Spawn(set.impact, Chest(first), Size(first) * 0.7f);
                        first.Flash(Tinted(set.color, 0.45f, 1.4f), 0.12f);
                        if (hit == 3 && !first.Down) first.Play(ActionClips.Hit, 0.04f);
                    });
                    break;

                case AnimVerb.CastAoESky:
                    Spawn(set.cast, Over(source), Size(source) * 1.3f);
                    yield return Act(source, clip, hit =>
                    {
                        int i = 0;
                        foreach (var t in all)
                        {
                            var victim = t;
                            var sky = Chest(victim) + new Vector3(-side * 1.4f, 3.8f + 0.35f * (i++ % 3), 0f);
                            Fly(set.falling != null ? set.falling : set.projectile, sky, Chest(victim), 0.3f, 0f, Mathf.Min(Size(victim), 1.25f),
                                () => { Land(source, victim, element, true); Spawn(vfx.shockwave, Ground(victim), Size(victim)); });
                        }
                    });
                    break;

                case AnimVerb.CastCurse:
                    Spawn(set.cast, Near(Hand(source).position), Size(source), Hand(source));
                    yield return Act(source, clip, hit =>
                    {
                        foreach (var t in all)
                        {
                            Spawn(set.curse, Over(t), Size(t));
                            t.Flash(Tinted(set.color, 0.55f, 1.1f), 0.35f);
                        }
                    });
                    break;

                case AnimVerb.CastHeal:
                    yield return Act(source, clip, hit =>
                    {
                        if (all.Count == 0) Spawn(vfx.heal, Ground(source), Size(source));
                        foreach (var t in all)
                        {
                            Spawn(vfx.heal, Ground(t), Size(t));
                            t.Flash(new Color(1.1f, 1.5f, 1.05f), 0.4f);
                        }
                    });
                    break;

                case AnimVerb.GuardBrace:
                    yield return Act(source, clip, hit => Guard(source, set.color));
                    break;

                case AnimVerb.RoarBuff:
                    yield return Act(source, clip, hit => Empower(source, element, 0.25f));
                    break;

                case AnimVerb.StanceShift:
                case AnimVerb.VoidFlip:
                    yield return Act(source, clip, hit =>
                    {
                        Spawn(set.impact, Chest(source), Size(source));
                        Spawn(vfx.buff, Ground(source), Size(source));
                        source.Flash(Tinted(set.color, 0.5f, 1.6f), 0.3f);
                    });
                    break;

                case AnimVerb.SummonTotem:
                case AnimVerb.SummonDemon:
                {
                    var place = source.transform.position + new Vector3(side * (source.Height * 0.55f), 0f, -0.55f);
                    Spawn(vfx.summonCircle, Near(place + Vector3.up * 0.05f), Size(source));
                    yield return Act(source, clip, hit =>
                    {
                        var made = Summon(summon, place, source.Facing);
                        if (made == null) return;
                        made.Play(verb == AnimVerb.SummonTotem ? ActionClips.TotemSummon : "Move_Strength", 0f);
                        made.Flash(Tinted(set.color, 0.6f, 1.8f), 0.6f);
                        Spawn(set.impact, Chest(made), 0.55f);
                    });
                    break;
                }

                case AnimVerb.SacrificeDemon:
                    yield return Act(source, clip, hit =>
                    {
                        var from = minion != null ? Chest(minion) : Near(source.transform.position + Vector3.right * side);
                        Spawn(set.impact, from, 1.1f);
                        for (int i = 0; i < 5; i++)
                            Fly(set.projectile, from, Chest(source), 0.3f + i * 0.05f, (i - 2) * 0.45f, 0.55f, null);
                        if (minion != null)
                        {
                            minion.Play(ActionClips.Death, 0.05f);
                            Summoned.Remove(minion);
                            Destroy(minion.gameObject, 1.2f);
                        }
                    });
                    break;
            }
        }

        private void Slash(SpireActor source, SpireActor target, AnimVerb verb, Color color, int hit)
        {
            if (target == null || vfx.slashArc == null) return;
            // Blades leave an arc; fists and feet only the impact.
            if (verb == AnimVerb.MartialJab || verb == AnimVerb.ShieldBash || verb == AnimVerb.FlyingKick) return;
            var arc = Spawn(vfx.slashArc, Chest(target) + Vector3.back * 0.1f, Size(target));
            float angle = verb == AnimVerb.Thrust ? 0f : verb == AnimVerb.HeavySlam ? -80f : -35f + hit * 70f;
            arc.transform.rotation = Quaternion.Euler(0f, source.Facing < 0 ? 180f : 0f, angle);
            if (verb == AnimVerb.Thrust) arc.transform.localScale = Vector3.Scale(arc.transform.localScale, new Vector3(1.5f, 0.35f, 1f));
            var quad = arc.GetComponent<VfxQuad>();
            if (quad != null) quad.Tint(Color.Lerp(color, Color.white, 0.15f) * 1.35f);
        }

        private void Guard(SpireActor source, Color color)
        {
            var front = Chest(source) + Vector3.right * (source.Facing * source.Height * 0.28f);
            Spawn(vfx.blockSparks, front, Size(source));
            source.Flash(Tinted(color, 0.35f, 1.4f), 0.25f);
        }

        private void Empower(SpireActor source, VfxElement element, float tremor)
        {
            var aura = Spawn(vfx.buff, Ground(source), Size(source));
            if (aura != null)
                foreach (var particles in aura.GetComponentsInChildren<ParticleSystem>())
                {
                    var main = particles.main;
                    main.startColor = vfx.Of(element).color;
                }
            Spawn(vfx.shockwave, Ground(source), Size(source) * 1.2f);
            source.Flash(Tinted(vfx.Of(element).color, 0.4f, 1.4f), 0.45f);
            Shake(tremor);
        }

        public SpireActor Summon(string key, Vector3 at, int facing)
        {
            if (characters == null || string.IsNullOrEmpty(key)) return null;
            var made = characters.Spawn(key, at, transform);
            if (made == null) return null;
            if (made.definition.facing != facing)
                made.transform.localScale = new Vector3(-1f, 1f, 1f);
            Summoned.Add(made);
            return made;
        }

        public void ClearSummons()
        {
            foreach (var s in Summoned)
                if (s != null) Destroy(s.gameObject);
            Summoned.Clear();
        }

        // ------------------------------------------------------------ enemy moves

        public Coroutine PerformIntent(SpireActor enemy, IReadOnlyList<SpireActor> targets, string kind, VfxElement element, string summon = null) =>
            StartCoroutine(Intent(enemy, targets, kind, element, summon));

        private IEnumerator Intent(SpireActor enemy, IReadOnlyList<SpireActor> targets, string kind, VfxElement element, string summon)
        {
            string clip = ActionClips.ForIntent(kind);
            var set = vfx.Of(element);
            var first = targets != null && targets.Count > 0 ? targets[0] : null;
            var all = targets ?? Array.Empty<SpireActor>();

            switch (kind)
            {
                case "a":
                case "ab":
                case "d":
                    yield return Act(enemy, clip, hit =>
                    {
                        if (hit == 0 && first != null)
                        {
                            Slash(enemy, first, AnimVerb.Slash, set.color, hit);
                            Land(enemy, first, element, enemy.Height > 2.4f);
                        }
                        else if (kind == "ab") Guard(enemy, set.color);
                        else if (first != null) Spawn(set.curse, Over(first), Size(first));
                    }, first != null ? Approach(enemy, first, clip) : null);
                    break;

                case "A":
                    yield return Act(enemy, clip, hit =>
                    {
                        Spawn(vfx.shockwave, Ground(enemy), Size(enemy) * 2f);
                        Spawn(vfx.stoneShards, Ground(enemy) + Vector3.right * enemy.Facing, Size(enemy));
                        foreach (var t in all) Land(enemy, t, element, true);
                        Shake(0.35f);
                    });
                    break;

                case "b":
                    yield return Act(enemy, clip, hit => Guard(enemy, set.color));
                    break;
                case "bs":
                    yield return Act(enemy, clip, hit =>
                    {
                        if (hit == 0) Guard(enemy, set.color);
                        else Empower(enemy, element, 0.25f);
                    });
                    break;
                case "s":
                    yield return Act(enemy, clip, hit => Empower(enemy, element, 0.25f));
                    break;
                case "h":
                    yield return Act(enemy, clip, hit =>
                    {
                        Spawn(vfx.heal, Ground(enemy), Size(enemy));
                        enemy.Flash(new Color(1.1f, 1.5f, 1.05f), 0.4f);
                    });
                    break;

                case "x":
                case "D":
                    Spawn(set.cast, Near(Hand(enemy).position), Size(enemy), Hand(enemy));
                    yield return Act(enemy, clip, hit =>
                    {
                        foreach (var t in all)
                        {
                            Spawn(set.curse, Over(t), Size(t));
                            t.Flash(Tinted(set.color, 0.55f, 1.1f), 0.35f);
                            if (kind == "x") break;
                        }
                    });
                    break;

                case "S":
                {
                    var places = new[]
                    {
                        enemy.transform.position + new Vector3(enemy.Facing * enemy.Height * 0.6f, 0f, -0.9f),
                        enemy.transform.position + new Vector3(-enemy.Facing * enemy.Height * 0.55f, 0f, -0.7f),
                    };
                    foreach (var p in places) Spawn(vfx.summonCircle, Near(p + Vector3.up * 0.05f), 1f);
                    yield return Act(enemy, clip, hit =>
                    {
                        foreach (var p in places)
                        {
                            var made = Summon(summon, p, enemy.Facing);
                            if (made != null) made.Flash(Tinted(set.color, 0.6f, 1.8f), 0.6f);
                            Spawn(set.impact, Near(p + Vector3.up * 0.6f), 1f);
                        }
                        Shake(0.2f);
                    });
                    break;
                }

                case "C":
                case "W":
                    ClearAura(enemy);
                    if (kind == "C")
                    {
                        var head = enemy.Socket("head_joint");
                        var aura = Spawn(set.cast, Near(head.position), Size(enemy) * 1.5f, head);
                        if (aura != null)
                        {
                            var life = aura.GetComponent<VfxLife>();
                            if (life != null) life.seconds = float.PositiveInfinity;
                            foreach (var particles in aura.GetComponentsInChildren<ParticleSystem>())
                            {
                                var main = particles.main;
                                main.loop = true;
                                particles.Play();
                            }
                            _auras[enemy] = aura;
                        }
                    }
                    enemy.Play(clip, 0.2f);      // loops until it is released or broken
                    break;
            }
        }

        private void ClearAura(SpireActor actor)
        {
            if (_auras.TryGetValue(actor, out var aura) && aura != null) Destroy(aura);
            _auras.Remove(actor);
        }

        /// <summary>The charged breath goes off.</summary>
        public Coroutine Unleash(SpireActor enemy, IReadOnlyList<SpireActor> targets, VfxElement element)
        {
            ClearAura(enemy);
            var set = vfx.Of(element);
            return StartCoroutine(Act(enemy, ActionClips.ChargeUnleash, hit =>
            {
                foreach (var t in targets)
                {
                    var victim = t;
                    var mouth = Near(enemy.Socket("head_joint").position + Vector3.right * (enemy.Facing * 0.3f));
                    Fly(set.projectile, mouth, Chest(victim), 0.3f, (hit - 1) * 0.5f, Size(enemy) * 1.4f,
                        () => Land(enemy, victim, element, hit == 2));
                }
                Shake(0.3f);
            }));
        }

        /// <summary>Enough damage landed during a charge: it goes down on one knee.</summary>
        public Coroutine Interrupt(SpireActor enemy)
        {
            ClearAura(enemy);
            return StartCoroutine(Act(enemy, ActionClips.ChargeInterrupted, hit =>
            {
                Spawn(vfx.stun, Over(enemy), Size(enemy));
                Spawn(vfx.shockwave, Ground(enemy), Size(enemy) * 1.4f);
                Shake(0.6f);
            }));
        }

        public Coroutine Enrage(SpireActor enemy)
        {
            ClearAura(enemy);
            return StartCoroutine(Act(enemy, ActionClips.Enrage, hit => Empower(enemy, VfxElement.Blood, 0.7f)));
        }

        public void Stun(SpireActor actor, bool stunned)
        {
            ClearAura(actor);
            if (!stunned)
            {
                actor.PlayIdle();
                return;
            }
            actor.Play(ActionClips.Stun, 0.15f);
            var stars = Spawn(vfx.stun, Over(actor), Size(actor), actor.transform);
            if (stars == null) return;
            var life = stars.GetComponent<VfxLife>();
            if (life != null) life.seconds = float.PositiveInfinity;
            _auras[actor] = stars;
        }

        public Coroutine Die(SpireActor actor)
        {
            ClearAura(actor);
            return StartCoroutine(Act(actor, ActionClips.Death, hit =>
            {
                Spawn(vfx.death, Ground(actor), Size(actor));
                if (actor.Height > 2.4f) Shake(0.45f);
            }));
        }

        public Coroutine Raise(SpireActor actor)
        {
            Spawn(vfx.revive, Ground(actor), Size(actor));
            return StartCoroutine(Act(actor, ActionClips.Revive, hit =>
            {
                Spawn(vfx.Of(VfxElement.Holy).impact, Chest(actor), Size(actor) * 1.3f);
                actor.Flash(new Color(3f, 2.6f, 1.4f), 0.6f);
            }));
        }
    }
}
