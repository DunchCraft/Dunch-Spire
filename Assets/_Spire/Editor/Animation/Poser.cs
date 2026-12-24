using System;
using System.Collections.Generic;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>What one frame does to each bone, relative to the rest pose, in the rig's own space.</summary>
    internal sealed class Frame
    {
        public readonly float[] Z, Y, X;       // degrees: in the plane of the painting, about the vertical, and about the horizontal
        public readonly Vector3[] Move, Scale;
        private readonly Dictionary<Joint, int> _index;

        public Frame(RigModel rig)
        {
            int n = rig.Order.Count;
            Z = new float[n];
            Y = new float[n];
            X = new float[n];
            Move = new Vector3[n];
            Scale = new Vector3[n];
            for (int i = 0; i < n; i++) Scale[i] = Vector3.one;
            _index = new Dictionary<Joint, int>(n);
            for (int i = 0; i < n; i++) _index[rig.Order[i]] = i;
        }

        public int Of(Joint j) => _index[j];
        public void Turn(Joint j, float z) { if (j != null) Z[Of(j)] += z; }
        public void Spin(Joint j, float y) { if (j != null) Y[Of(j)] += y; }
        public void Roll(Joint j, float x) { if (j != null) X[Of(j)] += x; }
        public void Shift(Joint j, Vector3 by) { if (j != null) Move[Of(j)] += by; }
        public void Size(Joint j, Vector3 s) { if (j != null) Scale[Of(j)] = Vector3.Scale(Scale[Of(j)], s); }
    }

    /// <summary>Turns a recipe's channels into bone movements for one particular skeleton.</summary>
    internal sealed class Poser
    {
        private readonly RigModel _r;
        private readonly Joint _root, _hips, _torso, _chest;
        private readonly List<Joint> _bodies = new List<Joint>(), _heads = new List<Joint>();
        private readonly List<(Joint up, Joint low, Joint foot, bool front)> _legs = new List<(Joint, Joint, Joint, bool)>();

        public Poser(RigModel rig)
        {
            _r = rig;
            _root = rig.Find("Root");
            _hips = rig.Find("Hips");
            _torso = rig.Find("Torso");
            _chest = rig.Find("Chest");
            if (_torso == null && _chest == null)
                foreach (var j in rig.Starting("Body_"))
                    if (j.Name.EndsWith("_1", StringComparison.Ordinal) || j.Name.Split('_').Length == 2) _bodies.Add(j);
            foreach (var n in new[] { "Head", "Head_A", "Head_B", "Head_C" })
                if (rig.Find(n) != null) _heads.Add(rig.Find(n));

            foreach (var j in rig.Where(n => n.StartsWith("Leg_", StringComparison.Ordinal) && n.EndsWith("_Upper", StringComparison.Ordinal)))
            {
                string tag = j.Name.Substring(4, j.Name.Length - 4 - "_Upper".Length);
                var low = rig.Find("Leg_" + tag + "_Lower");
                var foot = rig.Find("Foot_" + tag);
                if (low == null || foot == null) continue;
                bool front = tag.Length == 2 ? tag[0] == 'F' : tag == rig.FrontSide;
                _legs.Add((j, low, foot, front));
            }
        }

        private static float Sign(Joint j, float facing) => j != null && j.Direction.x * facing < -0.35f ? -1f : 1f;
        private static float Side(Joint j) => j.Direction.x >= 0f ? 1f : -1f;

        /// <param name="sample">Reads the channels at a time (some bodies move their parts out of step).</param>
        public void Pose(Frame fr, float t, float[] v, float drag, Action<float, float[]> sample)
        {
            float f = _r.Facing, h = _r.Height;
            float V(C c) => v[(int)c];
            float shake = V(C.Shake);
            float Jitter(int k) => shake <= 0f ? 0f : shake * Mathf.Sin((t * 13f + k * 0.37f) * Mathf.PI * 2f);

            // ---- the whole figure
            float up = V(C.Up);
            float air = Mathf.Clamp01(up / 0.12f);
            fr.Shift(_root, new Vector3(V(C.Fwd) * h * f, Mathf.Max(up, _r.Flyer ? -1f : 0f) * h, 0f));
            fr.Turn(_root, -V(C.Tilt) * f);
            fr.Spin(_root, V(C.Turn) * f);
            float sy = Mathf.Max(0.25f, 1f + V(C.Stretch));
            float sx = Mathf.Min(1f / Mathf.Sqrt(sy), 1.14f);          // a collapse should not smear sideways
            fr.Size(_root, new Vector3(sx, sy, sx));

            // ---- crouch: the hips sink and the legs fold under them
            float sink = Mathf.Min(up, 0f) - Mathf.Max(0f, V(C.Knee)) * 0.0011f;
            if (_hips != null && !_r.Flyer) fr.Shift(_hips, new Vector3(0f, sink * h, 0f));

            // ---- spine and heads
            float lean = V(C.Lean);
            if (_chest != null && _torso != null)
            {
                fr.Turn(_torso, -lean * 0.45f * f);
                fr.Turn(_chest, -lean * 0.55f * f + Jitter(1) * 0.6f);
            }
            else if (_torso != null) fr.Turn(_torso, -lean * f + Jitter(1) * 0.6f);
            else
            {
                for (int i = 0; i < _bodies.Count; i++) fr.Turn(_bodies[i], -lean * 0.5f * f + Jitter(i) * 0.6f);
            }
            if (_r.TwoHanded)
            {
                // Both hands are on one weapon, so the arms stay locked to it and the upper body does the swinging.
                float swing = Mathf.Clamp(V(C.Main) * 0.3f + V(C.Wrist) * 0.08f, -18f, 18f);
                fr.Turn(_torso, swing * 0.4f * f);
                fr.Turn(_chest ?? _torso, swing * 0.6f * f);
                foreach (var head in _heads) fr.Turn(head, -swing * 0.6f * f);
            }

            var later = new float[(int)C.Count];
            for (int i = 0; i < _heads.Count; i++)
            {
                var head = _heads[i];
                float[] hv = v;
                if (i > 0 && sample != null) { sample(Mathf.Max(0f, t - 0.07f * i), later); hv = later; }
                // A modelled swarm can have one turned the other way: it ducks and snaps the way it looks.
                float look = _r.Find("Facing") != null && head.Direction.x * f < -0.35f ? -1f : 1f;
                fr.Turn(head, -hv[(int)C.Head] * f * look + Jitter(2 + i) * 0.7f);
                if (!_r.HasArms && _r.Attack.Contains(head.Name))
                {
                    // A body without arms strikes with its head.
                    float reach = -hv[(int)C.Main] / 60f;
                    fr.Shift(head, new Vector3(reach * 0.11f * h * f * look, -reach * 0.025f * h, 0f));
                    fr.Turn(head, -reach * 9f * f * look);
                }
            }
            fr.Turn(_r.Find("Jaw"), -V(C.Jaw) * f);

            Arms(fr, v, Jitter);
            Legs(fr, v, air, sink);
            LooseParts(fr, t, v, drag, Jitter);
        }

        private void Arms(Frame fr, float[] v, Func<int, float> jitter)
        {
            float f = _r.Facing;
            // A painted two-handed grip is drawn on the weapon, so only the body swings it. A modelled one can use its
            // arms too: turned by the same amount about their own shoulders, both hands keep their places on the weapon.
            bool together = _r.TwoHanded;
            if (together && _r.Find("Facing") == null) return;
            foreach (var side in new[] { "R", "L" })
            {
                var upper = _r.Find("Arm_" + side + "_Upper");
                if (upper == null) continue;
                var lower = _r.Find("Arm_" + side + "_Lower");
                var hand = _r.Find("Hand_" + side);
                bool main = side == "R" ? _r.MainR : _r.MainL;
                bool both = _r.MainR && _r.MainL;

                float raise, elbow, wrist;
                if (together)
                {
                    raise = v[(int)C.Main] * 0.6f;
                    elbow = wrist = 0f;
                }
                else if (main || both)
                {
                    raise = v[(int)C.Main];
                    elbow = v[(int)C.Elbow];
                    wrist = v[(int)C.Wrist];
                }
                else
                {
                    raise = v[(int)C.Off];
                    elbow = v[(int)C.OffElbow];
                    wrist = v[(int)C.OffWrist];
                }

                // The Monk's right fist is no idle free hand: it is folded at his chest and punches in turn with the left
                // palm. Held that tight, it has to open far past what a hanging arm needs, or it goes nowhere. Only his
                // jab bends the other elbow this far (casts and heals stay under 24 degrees).
                float punch = side == "R" && !main && _r.Key == "hs_monk" && v[(int)C.Off] > 0f
                    ? Mathf.Clamp01((-v[(int)C.OffElbow] - 24f) / 12f) : 0f;

                // A modelled hero is seen from the right, an enemy from the left. A free hand on that side raised as high
                // as a painted one would come between the camera and the face. A shield arm is left to come up fully.
                if (side == (f > 0f ? "R" : "L") && !main && !both && !together && _r.Find("Facing") != null
                    && _r.Find("Shield_" + side) == null)
                {
                    // The elbow does most of the work: swung much farther, the shoulder pulls his sleeve off his side.
                    raise *= Mathf.Lerp(0.55f, 0.75f, punch);
                    elbow *= Mathf.Lerp(0.45f, 1.7f, punch);
                }

                float s = together ? 1f : Sign(upper, f);
                var held = _r.Held(side) ?? hand;
                float sw = Sign(held, f);

                // A painted enemy holds its weapon out ahead, so the end of a swing (raise below zero) brings it down in
                // front. A modelled one lets its arm hang, and the same turn would carry it behind the hip: while the
                // body lunges, such an arm finishes ahead instead, and its blade stops short of the floor.
                float chop = 0f, stoop = Mathf.Max(0f, v[(int)C.Lean]);     // the lean of the lunge swings arms back
                if (f < 0f && s > 0f && !together && (main || both) && raise < 0f && lower != null && hand != null
                    && _r.Find("Facing") != null)
                {
                    Vector2 reach = hand.RestWorldPos - upper.RestWorldPos;
                    float ahead = Mathf.Atan2(reach.x * f, -reach.y) * Mathf.Rad2Deg;       // 0 hanging, 90 held out in front
                    chop = Mathf.Clamp01((55f - ahead) / 25f) * Mathf.Clamp01(v[(int)C.Fwd] / 0.15f)
                           * Mathf.Clamp01(-raise / 24f);
                    elbow = Mathf.Lerp(elbow, -raise * 0.6f, chop);
                    raise = Mathf.Lerp(raise, -raise * 0.9f + stoop, chop);
                }

                raise = Mathf.Clamp(raise, -62f, 68f);
                elbow = Mathf.Clamp(elbow, Mathf.Lerp(-40f, -90f, punch), 55f);
                wrist = Mathf.Clamp(wrist, -70f, 62f);
                if (!together && _r.WeaponAngle.TryGetValue(side, out float rest))
                {
                    // A swing may carry a weapon from over the shoulder to down ahead, and no farther: a staff that
                    // already points up needs much less wrist than a sword that hangs low.
                    float total = (raise + elbow) * s + wrist * sw;
                    float back = rest > 45f ? 118f : 140f;          // an upright pole keeps its head up
                    float lowest = Mathf.Lerp(Mathf.Min(0f, -85f - rest), stoop - 25f - rest, chop);
                    float allowed = Mathf.Clamp(total, lowest, Mathf.Max(0f, back - rest));
                    wrist += (allowed - total) * sw;
                }
                float shoulderZ = raise * f * s, elbowZ = elbow * f * s, wristZ = wrist * f * sw;

                // Only the 3D rigs have a "Facing" bone. Knocked flat on its back, a modelled body lets its arms and gear
                // fall along itself, where a painted one can keep them where they were drawn.
                bool modelled = _r.Find("Facing") != null;
                float limp = modelled ? Mathf.Clamp01((-v[(int)C.Tilt] - 30f) / 55f) : 0f;
                if (limp > 0f && lower != null && hand != null)
                {
                    float down = -90f;
                    float a = Mathf.DeltaAngle(Angle(lower.RestWorldPos - upper.RestWorldPos), down);
                    float b = Mathf.DeltaAngle(Angle(hand.RestWorldPos - lower.RestWorldPos), down) - a;
                    float c = _r.WeaponAngle.TryGetValue(side, out float point)
                        ? Mathf.DeltaAngle(f > 0f ? point : 180f - point, down) - a - b
                        : -a - b;
                    shoulderZ = Mathf.Lerp(shoulderZ, a, limp);
                    elbowZ = Mathf.Lerp(elbowZ, b, limp);
                    wristZ = Mathf.Lerp(wristZ, c, limp);
                }

                fr.Turn(upper, shoulderZ + jitter(side == "R" || together ? 5 : 6));
                fr.Turn(lower, elbowZ);
                fr.Turn(hand, wristZ);

                // A painted shield can turn with the arm. A modelled one would tip over like a lid, so it is turned
                // most of the way back upright (and all the way once the body is down).
                if (modelled)
                    fr.Turn(_r.Find("Shield_" + side), -(shoulderZ + elbowZ + wristZ) * Mathf.Lerp(0.75f, 1f, limp));
            }
        }

        // ------------------------------------------------------------ legs: feet stay planted, knees take up the slack

        private void Legs(Frame fr, float[] v, float air, float sink)
        {
            float f = _r.Facing, h = _r.Height;
            foreach (var (upper, lower, foot, front) in _legs)
            {
                float swing = v[(int)(front ? C.Front : C.Back)];
                Vector2 hip0 = upper.RestWorldPos, knee0 = lower.RestWorldPos, ankle0 = foot.RestWorldPos;

                // Where the ankle wants to be, in the figure's own space.
                var target = ankle0;
                target.x += swing / 45f * 0.16f * h * f;
                if (!front) target.x -= Mathf.Max(0f, v[(int)C.Fwd]) * 0.38f * h * f * (1f - air);   // the back foot trails a lunge
                float lift = front ? v[(int)C.Lift] : 0f;
                if (lift > 0f)
                {
                    // The foot is drawn in under the body as it rises, so a wide painted stance still reads as one leg.
                    target.x = Mathf.Lerp(target.x, upper.RestWorldPos.x + 0.07f * h * f, lift * 0.75f);
                    target.y += lift * 0.27f * h;
                }
                if (air > 0f)
                {
                    float kick = Mathf.Max(0f, swing) / 45f;
                    target.y += air * (front ? kick * 0.26f + v[(int)C.Knee] / 45f * 0.09f : 0.05f) * h;
                }

                var (hip, parentAngle) = Chain(fr, upper);
                float l1 = Vector2.Distance(hip0, knee0), l2 = Vector2.Distance(knee0, ankle0);
                var to = target - hip;
                float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 0.001f, l1 + l2 - 0.001f);

                // The knee stays on the side it is painted on; a straight leg bends forward.
                var line = ankle0 - hip0;
                float cross = line.x * (knee0.y - hip0.y) - line.y * (knee0.x - hip0.x);
                float bend = Mathf.Abs(cross) > 0.004f * h * h ? Mathf.Sign(cross) : f;

                float toAngle = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
                float inner = Mathf.Acos(Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f)) * Mathf.Rad2Deg;
                float rest = Mathf.Acos(Mathf.Clamp((l1 * l1 + line.sqrMagnitude - l2 * l2) / (2f * l1 * line.magnitude), -1f, 1f)) * Mathf.Rad2Deg;
                float restLine = Mathf.Atan2(line.y, line.x) * Mathf.Rad2Deg;

                // Changes from the painted pose, so a bend the painting already has is not counted twice.
                float upperDelta = Mathf.DeltaAngle(restLine, toAngle) + bend * (inner - rest) - parentAngle;
                var knee = hip + (Vector2)(Quaternion.Euler(0f, 0f, upperDelta + parentAngle) * (knee0 - hip0));
                var shin = target - knee;
                float lowerDelta = Mathf.DeltaAngle(Angle(ankle0 - knee0), Angle(shin)) - upperDelta - parentAngle;

                float more = 1f + 0.5f * Mathf.Clamp01(lift);          // a raised leg folds farther than a standing one
                upperDelta = Mathf.Clamp(upperDelta, -52f * more, 52f * more);
                lowerDelta = Mathf.Clamp(lowerDelta, -62f * more, 62f * more);
                fr.Turn(upper, upperDelta);
                fr.Turn(lower, lowerDelta);
                fr.Turn(foot, -(upperDelta + lowerDelta + parentAngle) * (1f - 0.6f * Mathf.Max(air, lift)));
            }
        }

        private static float Angle(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;

        /// <summary>Where a bone's head is, and how far its parents have turned, after the moves made so far.</summary>
        private (Vector2 pos, float parentAngle) Chain(Frame fr, Joint j)
        {
            var path = new List<Joint>();
            for (var k = j; k != null && k != _root; k = ParentOf(k)) path.Add(k);
            path.Reverse();
            Vector2 pos = Vector2.zero, previous = Vector2.zero;
            float angle = 0f;
            foreach (var k in path)
            {
                Vector2 rest = k.RestWorldPos;
                pos += (Vector2)(Quaternion.Euler(0f, 0f, angle) * (rest - previous)) + (Vector2)fr.Move[fr.Of(k)];
                previous = rest;
                if (k != j) angle += fr.Z[fr.Of(k)];
            }
            return (pos, angle);
        }

        private Joint ParentOf(Joint j)
        {
            int cut = j.Path.LastIndexOf('/');
            if (cut < 0) return null;
            string parent = j.Path.Substring(0, cut);
            int name = parent.LastIndexOf('/');
            var found = _r.Find(name < 0 ? parent : parent.Substring(name + 1));
            return found != null && found.Path == parent ? found : null;
        }

        // ------------------------------------------------------------ everything that hangs, flaps, floats or glows

        private void LooseParts(Frame fr, float t, float[] v, float drag, Func<int, float> jitter)
        {
            float f = _r.Facing, h = _r.Height;
            float cape = v[(int)C.Cape] + drag;
            int k = 0;
            foreach (var j in _r.Order)
            {
                string n = j.Name;
                k++;
                bool Starts(string p) => n.StartsWith(p, StringComparison.Ordinal);
                bool outer = !n.EndsWith("_1", StringComparison.Ordinal);

                if (Starts("Cape")) fr.Turn(j, -Mathf.Clamp(cape, -30f, 40f) * f * (outer ? 1.25f : 0.8f) * 0.7f);
                else if (Starts("Skirt") || Starts("Robe")) fr.Turn(j, -Mathf.Clamp(cape, -20f, 30f) * f * (outer ? 0.34f : 0.16f));
                else if (n == "Book" && _r.Find("Facing") != null && _chest != null)
                {
                    // A modelled caster's book floats ahead of the chest. Once its owner is down on their back that would
                    // leave it hanging in the air, so it drops beside them.
                    float limp = Mathf.Clamp01((-v[(int)C.Tilt] - 30f) / 55f);
                    fr.Shift(j, new Vector3((_chest.RestWorldPos.x - j.RestWorldPos.x) * limp, 0f, 0f));
                }
                else if (Starts("Wing"))
                {
                    float flap = v[(int)C.Wing] * (outer ? 0.55f : 0.9f);
                    // A painted wing lies flat in the picture. A modelled flyer's sticks out toward the viewer or away, and
                    // beats about the line the figure faces along.
                    if (_r.Flyer && Mathf.Abs(j.Direction.z) > Mathf.Max(0.15f, Mathf.Abs(j.Direction.x)))
                        fr.Roll(j, -flap * Mathf.Sign(j.Direction.z));
                    else fr.Turn(j, flap * Side(j));
                }
                else if (Starts("Tail"))
                {
                    int seg = n[n.Length - 1] - '0';
                    fr.Turn(j, v[(int)C.Tail] * Side(j) * 0.45f + Mathf.Sin(t * 5.2f + seg * 0.9f + k) * 1.4f);
                }
                else if (Starts("Fx_Tentacle")) fr.Turn(j, Mathf.Sin(t * 4.4f + k * 1.3f) * 5f + v[(int)C.Tail] * 0.3f + jitter(k));
                else if (Starts("Hair")) fr.Turn(j, -cape * f * 0.08f);
                else if (Starts("Leg_") && !n.EndsWith("_Upper", StringComparison.Ordinal) && !n.EndsWith("_Lower", StringComparison.Ordinal))
                {
                    // spiders and swarms: many small legs
                    bool first = n.EndsWith("_1", StringComparison.Ordinal);
                    float twitch = Mathf.Sin(t * 5.6f + k * 2.1f) * (1.2f + jitter(k) * 0.4f);
                    // A painted leg strikes away from whichever side of the picture it lies on. A modelled one reaches ahead,
                    // so all its joints turn the same way and the whole leg rears and stabs.
                    float ahead = _r.Find("Facing") != null ? f : Side(j);
                    float strike = _r.Attack.Contains(n) ? Mathf.Clamp(v[(int)C.Main], -40f, 55f) * (first ? 0.42f : 0.2f) * ahead : 0f;
                    fr.Turn(j, twitch + strike - Mathf.Max(0f, v[(int)C.Knee]) * (first ? 0.2f : 0f) * Side(j));
                }

                if (Starts("Fx_"))
                {
                    float s = Mathf.Max(0.05f, 1f + v[(int)C.Grow] + Mathf.Sin(t * 15f + k) * 0.025f);
                    fr.Size(j, new Vector3(s, s, s));
                }
            }
        }
    }
}
