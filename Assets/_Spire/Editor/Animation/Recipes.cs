using System.Collections.Generic;
using Spire.Data;
using Spire.View;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>
    /// Every motion, keyed by hand: wind-up, fast strike, a held beat on the hit, follow-through, settle.
    /// </summary>
    internal static class Recipes
    {
        private static float Sin(float t, float period, float phase = 0f) => Mathf.Sin((t / period + phase) * Mathf.PI * 2f);
        private static void Add(float[] v, C c, float value) => v[(int)c] += value;

        // ------------------------------------------------------------ standing

        private static void Breathe(RigModel r, float t, float[] v, float period, float phase, float amount = 1f)
        {
            float a = Sin(t, period, phase), b = Sin(t, period, phase + 0.18f);
            Add(v, C.Stretch, 0.008f * a * amount);
            Add(v, C.Lean, 1.6f * b * amount);
            Add(v, C.Head, -1.4f * Sin(t, period, phase + 0.3f) * amount);
            Add(v, C.Main, 2.4f * b * amount);
            Add(v, C.Off, -2.0f * a * amount);
            Add(v, C.Elbow, 1.6f * a * amount);
            Add(v, C.OffElbow, 1.6f * b * amount);
            Add(v, C.Cape, 3.5f * Sin(t, period, phase + 0.45f) * amount);
            Add(v, C.Tail, 6f * Sin(t, period, phase + 0.2f) * amount);
            Add(v, C.Jaw, 2f * (a + 1f) * amount);
            Add(v, C.Grow, 0.05f * Sin(t, period / 3f, phase) * amount);
            Add(v, C.Wing, (r.Flyer ? 22f * Sin(t, period / 4f, phase) : 6f * a) * amount);
            if (r.Flyer) Add(v, C.Up, 0.035f * Sin(t, period / 2f, phase));
        }

        private static float Phase(RigModel r)
        {
            int h = 0;
            foreach (char c in r.Key) h = h * 31 + c;
            return (Mathf.Abs(h) % 100) / 100f;
        }

        private static Recipe Loop(string name, float length, RigModel r, System.Action<float, float[]> wave) =>
            new Recipe(name, length) { Loop = true, Wave = wave };

        public static Recipe Idle(RigModel r)
        {
            float p = Phase(r);
            return Loop(ActionClips.Idle, 2.4f, r, (t, v) => Breathe(r, t, v, 2.4f, p));
        }

        private static (C, float)[] Posture(string stance)
        {
            switch (stance)
            {
                case "defensive": return new[] { (C.Up, -0.03f), (C.Stretch, -0.03f), (C.Lean, 7f), (C.Off, 24f), (C.OffElbow, 12f), (C.Main, -12f), (C.Front, 9f), (C.Back, -9f), (C.Knee, 8f), (C.Turn, -10f) };
                case "battle": return new[] { (C.Lean, 2f), (C.Main, 20f), (C.Wrist, 18f), (C.Off, 6f), (C.Front, 6f), (C.Back, -6f) };
                case "berserker": return new[] { (C.Up, -0.025f), (C.Lean, 15f), (C.Head, -10f), (C.Main, 30f), (C.Off, 30f), (C.Elbow, 14f), (C.Front, 12f), (C.Back, -10f), (C.Knee, 12f) };
                case "tiger": return new[] { (C.Up, -0.02f), (C.Lean, 7f), (C.Head, -8f), (C.Main, 40f), (C.Elbow, 36f), (C.Wrist, 36f), (C.Off, 48f), (C.OffElbow, 32f), (C.OffWrist, 36f), (C.Front, 9f), (C.Back, -9f), (C.Knee, 8f) };
                case "crane": return new[] { (C.Up, 0.02f), (C.Lean, -4f), (C.Main, 52f), (C.Elbow, -14f), (C.Off, 56f), (C.OffElbow, -14f), (C.Lift, 1f) };
                case "serpent": return new[] { (C.Up, -0.09f), (C.Stretch, -0.05f), (C.Lean, 18f), (C.Head, -14f), (C.Main, 14f), (C.Elbow, 40f), (C.Wrist, -44f), (C.Off, -30f), (C.OffElbow, 18f), (C.Front, 18f), (C.Back, -18f), (C.Knee, 30f) };
                case "voidform": return new[] { (C.Up, 0.11f), (C.Lean, -7f), (C.Head, -8f), (C.Main, 40f), (C.Off, 46f), (C.OffElbow, -12f), (C.Cape, 16f), (C.Front, -6f), (C.Back, 4f), (C.Grow, 0.16f) };
                default: return new[] { (C.Lean, -2f), (C.Head, -4f), (C.Main, 8f), (C.Off, 14f), (C.OffElbow, 16f) };   // light
            }
        }

        public static Recipe StanceIdle(RigModel r, string stance)
        {
            var pose = Posture(stance);
            float period = stance == "berserker" ? 1.2f : stance == "serpent" || stance == "voidform" ? 3.0f : 2.4f;
            return Loop(ActionClips.StanceIdle(stance), period, r, (t, v) =>
            {
                foreach (var (c, value) in pose) v[(int)c] += value;
                Breathe(r, t, v, period, 0f, stance == "berserker" ? 2f : 1f);
                if (stance == "serpent") { Add(v, C.Turn, 14f * Sin(t, period)); Add(v, C.Tilt, 4f * Sin(t, period, 0.25f)); }
                if (stance == "voidform") { Add(v, C.Up, 0.03f * Sin(t, period)); Add(v, C.Cape, 7f * Sin(t, period / 2f)); }
            });
        }

        public static Recipe StanceEnter(RigModel r, string stance)
        {
            var pose = new List<(C, float)>(Posture(stance));
            var breathe = new float[(int)C.Count];
            Breathe(r, 0f, breathe, 2.4f, 0f, stance == "berserker" ? 2f : 1f);
            for (int i = 0; i < pose.Count; i++) pose[i] = (pose[i].Item1, pose[i].Item2 + breathe[(int)pose[i].Item1]);
            return new Recipe(ActionClips.StanceEnter(stance), 0.5f)
                .K(0.12f, E.Out, (C.Stretch, -0.09f), (C.Lean, 6f))
                .K(0.34f, E.Back, pose.ToArray())
                .Hold(0.5f).StayDown().Strike(0.34f);
        }

        // ------------------------------------------------------------ card verbs

        public static Recipe Verb(AnimVerb verb)
        {
            string n = ActionClips.For(verb);
            switch (verb)
            {
                case AnimVerb.Slash:
                    return new Recipe(n, 1.0f)
                        .K(0.24f, E.InOut, (C.Main, 46f), (C.Elbow, 22f), (C.Wrist, 48f), (C.Lean, -10f), (C.Head, -4f), (C.Fwd, -0.06f), (C.Turn, -16f), (C.Stretch, -0.03f), (C.Off, 10f))
                        .K(0.30f, E.Out, (C.Main, 54f), (C.Elbow, 26f), (C.Wrist, 56f), (C.Lean, -12f), (C.Head, -5f), (C.Fwd, -0.07f), (C.Turn, -19f), (C.Stretch, -0.04f), (C.Off, 12f))
                        .K(0.39f, E.In, (C.Main, -30f), (C.Elbow, -12f), (C.Wrist, -58f), (C.Lean, 17f), (C.Head, 7f), (C.Fwd, 0.24f), (C.Turn, 14f), (C.Stretch, -0.04f), (C.Off, -18f), (C.Front, 16f), (C.Back, -12f))
                        .K(0.50f, E.Out, (C.Main, -40f), (C.Elbow, -16f), (C.Wrist, -72f), (C.Lean, 19f), (C.Head, 8f), (C.Fwd, 0.26f), (C.Turn, 18f), (C.Off, -22f), (C.Front, 16f), (C.Back, -12f))
                        .Hold(0.62f).Strike(0.39f);
                case AnimVerb.HeavySlam:
                    return new Recipe(n, 1.35f)
                        .K(0.22f, E.InOut, (C.Up, -0.05f), (C.Stretch, -0.11f), (C.Lean, 9f), (C.Main, 16f), (C.Off, 14f), (C.Knee, 16f))
                        .K(0.46f, E.Out, (C.Up, 0.27f), (C.Fwd, 0.10f), (C.Stretch, 0.09f), (C.Main, 68f), (C.Elbow, 26f), (C.Wrist, 62f), (C.Off, 62f), (C.OffElbow, 16f), (C.Lean, -17f), (C.Head, -10f), (C.Front, 22f), (C.Back, -10f), (C.Knee, 24f))
                        .Hold(0.52f)
                        .K(0.63f, E.In, (C.Up, -0.045f), (C.Fwd, 0.30f), (C.Stretch, -0.14f), (C.Main, -36f), (C.Elbow, -14f), (C.Wrist, -70f), (C.Off, -20f), (C.Lean, 27f), (C.Head, 13f), (C.Front, 18f), (C.Back, -16f), (C.Knee, 14f))
                        .K(0.72f, E.Out, (C.Up, -0.03f), (C.Fwd, 0.31f), (C.Stretch, -0.07f), (C.Main, -34f), (C.Wrist, -66f), (C.Off, -18f), (C.Lean, 23f), (C.Head, 10f), (C.Front, 18f), (C.Back, -16f))
                        .Hold(0.92f).Strike(0.63f);
                case AnimVerb.Whirlwind:
                    return new Recipe(n, 1.25f)
                        .K(0.20f, E.InOut, (C.Turn, -40f), (C.Main, 34f), (C.Off, 36f), (C.Stretch, -0.07f), (C.Lean, 6f), (C.Knee, 10f))
                        .K(0.84f, E.Linear, (C.Turn, 720f), (C.Main, 30f), (C.Off, 52f), (C.Wrist, -22f), (C.Fwd, 0.22f), (C.Up, 0.05f), (C.Lean, 9f), (C.Cape, 24f))
                        .K(0.98f, E.Out, (C.Turn, 720f), (C.Main, 8f), (C.Off, 10f), (C.Fwd, 0.18f), (C.Stretch, -0.05f))
                        .Strike(0.54f, 0.84f);          // both land face-on
                case AnimVerb.Thrust:
                    return new Recipe(n, 1.05f)
                        .K(0.26f, E.InOut, (C.Fwd, -0.11f), (C.Main, -22f), (C.Elbow, 40f), (C.Lean, -7f), (C.Turn, -22f), (C.Stretch, -0.04f), (C.Off, 16f), (C.Knee, 8f))
                        .Hold(0.31f)
                        .K(0.40f, E.In, (C.Fwd, 0.36f), (C.Main, 34f), (C.Elbow, -26f), (C.Wrist, -14f), (C.Lean, 15f), (C.Turn, 12f), (C.Stretch, -0.03f), (C.Off, -26f), (C.Front, 24f), (C.Back, -20f))
                        .K(0.48f, E.Out, (C.Fwd, 0.39f), (C.Main, 36f), (C.Elbow, -28f), (C.Wrist, -14f), (C.Lean, 16f), (C.Turn, 14f), (C.Off, -28f), (C.Front, 24f), (C.Back, -20f))
                        .Hold(0.64f).Strike(0.40f);
                case AnimVerb.ShieldBash:
                    return new Recipe(n, 1.05f)
                        .K(0.24f, E.InOut, (C.Fwd, -0.09f), (C.Off, -18f), (C.OffElbow, 30f), (C.Lean, -5f), (C.Turn, -24f), (C.Stretch, -0.05f), (C.Main, 14f), (C.Knee, 8f))
                        .K(0.38f, E.In, (C.Fwd, 0.31f), (C.Off, 52f), (C.OffElbow, -18f), (C.Lean, 17f), (C.Turn, 20f), (C.Head, 8f), (C.Main, -16f), (C.Front, 20f), (C.Back, -16f))
                        .K(0.44f, E.Out, (C.Fwd, 0.34f), (C.Off, 55f), (C.OffElbow, -18f), (C.Lean, 18f), (C.Turn, 22f), (C.Head, 8f), (C.Main, -18f), (C.Front, 20f), (C.Back, -16f))
                        .Hold(0.60f).Strike(0.38f);
                case AnimVerb.GuardBrace:
                    return new Recipe(n, 1.15f)
                        .K(0.22f, E.In, (C.Up, -0.05f), (C.Fwd, -0.03f), (C.Stretch, -0.10f), (C.Off, 46f), (C.OffElbow, 28f), (C.Main, 14f), (C.Elbow, 30f), (C.Lean, 11f), (C.Head, 10f), (C.Turn, -12f), (C.Front, 11f), (C.Back, -11f), (C.Knee, 16f))
                        .K(0.32f, E.Out, (C.Up, -0.04f), (C.Fwd, -0.06f), (C.Stretch, -0.07f), (C.Off, 42f), (C.OffElbow, 26f), (C.Main, 12f), (C.Elbow, 28f), (C.Lean, 8f), (C.Head, 8f), (C.Turn, -10f), (C.Front, 11f), (C.Back, -11f), (C.Knee, 14f))
                        .Hold(0.80f).Strike(0.24f);
                case AnimVerb.KnifeThrow:
                    return new Recipe(n, 1.05f)
                        .K(0.18f, E.InOut, (C.Main, 46f), (C.Elbow, 46f), (C.Lean, -7f), (C.Turn, -18f), (C.Fwd, -0.04f), (C.Off, 12f))
                        .K(0.28f, E.In, (C.Main, -8f), (C.Elbow, -30f), (C.Wrist, -30f), (C.Lean, 9f), (C.Turn, 10f), (C.Fwd, 0.05f))
                        .K(0.36f, E.Out, (C.Main, 32f), (C.Elbow, 36f), (C.Off, 40f), (C.OffElbow, 34f), (C.Lean, -2f), (C.Turn, -12f))
                        .K(0.43f, E.In, (C.Main, -4f), (C.Elbow, -22f), (C.Off, -6f), (C.OffElbow, -26f), (C.Lean, 8f), (C.Turn, 12f), (C.Fwd, 0.07f))
                        .K(0.50f, E.Out, (C.Main, 30f), (C.Elbow, 34f), (C.Off, 6f), (C.Lean, -2f), (C.Turn, -10f), (C.Fwd, 0.05f))
                        .K(0.57f, E.In, (C.Main, -12f), (C.Elbow, -32f), (C.Wrist, -34f), (C.Lean, 11f), (C.Turn, 14f), (C.Fwd, 0.09f))
                        .Hold(0.70f).Strike(0.28f, 0.43f, 0.57f);
                case AnimVerb.MartialJab:
                    return new Recipe(n, 1.15f)
                        .K(0.14f, E.InOut, (C.Main, -14f), (C.Elbow, 46f), (C.Off, 22f), (C.OffElbow, 24f), (C.Lean, 2f), (C.Turn, -16f), (C.Knee, 10f), (C.Stretch, -0.04f))
                        .K(0.22f, E.In, (C.Main, 46f), (C.Elbow, -34f), (C.Off, -8f), (C.OffElbow, 40f), (C.Lean, 9f), (C.Turn, 14f), (C.Fwd, 0.10f), (C.Front, 14f), (C.Back, -10f))
                        .K(0.36f, E.In, (C.Main, -10f), (C.Elbow, 44f), (C.Off, 52f), (C.OffElbow, -36f), (C.Lean, 9f), (C.Turn, -14f), (C.Fwd, 0.14f), (C.Front, 14f), (C.Back, -10f))
                        .K(0.50f, E.In, (C.Main, 50f), (C.Elbow, -36f), (C.Off, -8f), (C.OffElbow, 42f), (C.Lean, 10f), (C.Turn, 14f), (C.Fwd, 0.18f), (C.Front, 16f), (C.Back, -12f))
                        .K(0.64f, E.InOut, (C.Main, -24f), (C.Elbow, 50f), (C.Off, -16f), (C.OffElbow, 46f), (C.Lean, -8f), (C.Turn, -22f), (C.Fwd, 0.13f), (C.Stretch, -0.07f), (C.Knee, 14f))
                        .K(0.74f, E.In, (C.Main, 54f), (C.Elbow, -38f), (C.Off, 50f), (C.OffElbow, -36f), (C.Lean, 16f), (C.Turn, 12f), (C.Fwd, 0.27f), (C.Stretch, 0.02f), (C.Front, 22f), (C.Back, -18f))
                        .Hold(0.90f).Strike(0.22f, 0.36f, 0.50f, 0.74f);
                case AnimVerb.FlyingKick:
                    return new Recipe(n, 1.25f)
                        .K(0.22f, E.InOut, (C.Up, -0.06f), (C.Stretch, -0.12f), (C.Lean, 10f), (C.Knee, 22f), (C.Main, -10f), (C.Off, 10f))
                        .K(0.42f, E.Out, (C.Up, 0.34f), (C.Fwd, 0.14f), (C.Stretch, 0.10f), (C.Front, 26f), (C.Knee, 40f), (C.Tilt, -10f), (C.Main, 30f), (C.Off, 40f))
                        .K(0.52f, E.In, (C.Up, 0.30f), (C.Fwd, 0.46f), (C.Front, 44f), (C.Back, -26f), (C.Knee, -6f), (C.Tilt, -20f), (C.Lean, -6f), (C.Main, -24f), (C.Off, 46f), (C.Turn, 14f))
                        .K(0.66f, E.Linear, (C.Up, 0.24f), (C.Fwd, 0.52f), (C.Front, 44f), (C.Back, -26f), (C.Tilt, -18f), (C.Main, -24f), (C.Off, 46f), (C.Turn, 14f))
                        .K(0.88f, E.In, (C.Up, -0.04f), (C.Fwd, 0.32f), (C.Stretch, -0.11f), (C.Knee, 20f), (C.Lean, 10f))
                        .Strike(0.52f);
                case AnimVerb.SpinKata:
                    return new Recipe(n, 1.4f)
                        .K(0.22f, E.InOut, (C.Turn, -46f), (C.Stretch, -0.10f), (C.Main, 20f), (C.Off, 20f), (C.Knee, 16f))
                        .K(0.56f, E.Linear, (C.Turn, 540f), (C.Up, 0.18f), (C.Main, 54f), (C.Off, 58f), (C.Front, 34f), (C.Knee, 20f), (C.Fwd, 0.16f), (C.Cape, 24f))
                        .K(0.94f, E.Linear, (C.Turn, 1080f), (C.Up, 0.14f), (C.Main, 54f), (C.Off, 58f), (C.Front, 34f), (C.Knee, 20f), (C.Fwd, 0.30f), (C.Cape, 24f))
                        .K(1.12f, E.Out, (C.Turn, 1080f), (C.Fwd, 0.24f), (C.Stretch, -0.08f), (C.Knee, 14f))
                        .Strike(0.46f, 0.69f, 0.94f);   // each lands face-on
                case AnimVerb.CastProjectile:
                    return new Recipe(n, 1.2f)
                        .K(0.32f, E.InOut, (C.Off, 30f), (C.OffElbow, 42f), (C.Main, 14f), (C.Lean, -9f), (C.Head, -5f), (C.Turn, -14f), (C.Fwd, -0.05f), (C.Stretch, -0.03f), (C.Grow, 0.22f), (C.Shake, 1f))
                        .Hold(0.42f)
                        .K(0.52f, E.In, (C.Off, 60f), (C.OffElbow, -24f), (C.Main, 46f), (C.Elbow, -18f), (C.Lean, 11f), (C.Turn, 10f), (C.Fwd, 0.11f), (C.Grow, 0.35f), (C.Cape, -8f), (C.Front, 8f), (C.Back, -8f))
                        .K(0.62f, E.Out, (C.Off, 56f), (C.OffElbow, -22f), (C.Main, 42f), (C.Lean, 9f), (C.Turn, 8f), (C.Fwd, 0.08f), (C.Cape, 6f))
                        .Hold(0.74f).Strike(0.52f);
                case AnimVerb.CastBeam:
                    return new Recipe(n, 1.9f)
                        .K(0.34f, E.InOut, (C.Off, 16f), (C.OffElbow, 44f), (C.Main, 18f), (C.Lean, -7f), (C.Turn, -12f), (C.Fwd, -0.04f), (C.Grow, 0.2f))
                        .K(0.50f, E.In, (C.Off, 58f), (C.OffElbow, -20f), (C.Main, 46f), (C.Elbow, -20f), (C.Lean, 8f), (C.Turn, 8f), (C.Fwd, 0.04f), (C.Grow, 0.35f), (C.Shake, 1.6f), (C.Cape, 12f), (C.Knee, 8f))
                        .Hold(1.45f).Strike(0.50f, 0.75f, 1.00f, 1.25f);
                case AnimVerb.CastAoESky:
                    return new Recipe(n, 1.6f)
                        .K(0.30f, E.InOut, (C.Stretch, -0.07f), (C.Lean, 8f), (C.Main, -12f), (C.Off, -10f), (C.Head, 8f), (C.Knee, 10f))
                        .K(0.62f, E.Out, (C.Main, 70f), (C.Elbow, 20f), (C.Wrist, 22f), (C.Off, 74f), (C.OffElbow, 10f), (C.Lean, -15f), (C.Head, -18f), (C.Up, 0.09f), (C.Stretch, 0.06f), (C.Grow, 0.3f), (C.Shake, 1.2f), (C.Cape, -10f))
                        .Hold(0.82f)
                        .K(0.94f, E.In, (C.Main, 24f), (C.Elbow, -20f), (C.Off, 22f), (C.OffElbow, -18f), (C.Lean, 13f), (C.Head, 8f), (C.Stretch, -0.07f), (C.Fwd, 0.06f), (C.Cape, 16f))
                        .Hold(1.12f).Strike(0.94f);
                case AnimVerb.CastCurse:
                    return new Recipe(n, 1.3f)
                        .K(0.32f, E.InOut, (C.Off, 36f), (C.OffElbow, 54f), (C.Head, 11f), (C.Lean, 8f), (C.Turn, 12f), (C.Main, -6f), (C.Stretch, -0.03f))
                        .K(0.56f, E.In, (C.Off, 62f), (C.OffElbow, -12f), (C.OffWrist, 22f), (C.Head, 6f), (C.Lean, 14f), (C.Fwd, 0.07f), (C.Turn, -6f), (C.Shake, 2.4f), (C.Grow, 0.25f))
                        .Hold(0.90f).Strike(0.56f);
                case AnimVerb.CastHeal:
                    return new Recipe(n, 1.4f)
                        .K(0.34f, E.InOut, (C.Main, 8f), (C.Off, 16f), (C.OffElbow, 34f), (C.Lean, 7f), (C.Head, 10f), (C.Stretch, -0.03f))
                        .K(0.68f, E.InOut, (C.Main, 54f), (C.Off, 62f), (C.OffElbow, -10f), (C.Lean, -8f), (C.Head, -13f), (C.Up, 0.06f), (C.Stretch, 0.04f), (C.Grow, 0.25f), (C.Cape, -6f))
                        .Hold(1.0f).Strike(0.68f);
                case AnimVerb.RoarBuff:
                    return new Recipe(n, 1.25f)
                        .K(0.26f, E.InOut, (C.Stretch, -0.10f), (C.Lean, 15f), (C.Head, 13f), (C.Main, -18f), (C.Off, -16f), (C.Elbow, 26f), (C.OffElbow, 26f), (C.Knee, 14f))
                        .K(0.46f, E.Back, (C.Stretch, 0.08f), (C.Lean, -13f), (C.Head, -17f), (C.Jaw, 22f), (C.Main, 44f), (C.Off, 44f), (C.Elbow, 18f), (C.OffElbow, 18f), (C.Shake, 2.2f), (C.Grow, 0.2f), (C.Cape, 14f))
                        .Hold(0.88f).Strike(0.46f);
                case AnimVerb.StanceShift:
                    return new Recipe(n, 0.85f)
                        .K(0.16f, E.InOut, (C.Stretch, -0.11f), (C.Lean, 8f), (C.Knee, 14f))
                        .K(0.34f, E.Linear, (C.Turn, 180f), (C.Up, 0.09f), (C.Stretch, 0.07f), (C.Main, 30f), (C.Off, 30f))
                        .K(0.54f, E.Out, (C.Turn, 360f), (C.Stretch, -0.07f), (C.Main, 10f), (C.Off, 10f))
                        .Strike(0.34f);
                case AnimVerb.SummonTotem:
                    return new Recipe(n, 1.4f)
                        .K(0.42f, E.InOut, (C.Main, 68f), (C.Off, 66f), (C.Up, 0.06f), (C.Lean, -10f), (C.Head, -8f), (C.Stretch, 0.05f))
                        .Hold(0.60f)
                        .K(0.76f, E.In, (C.Up, -0.06f), (C.Stretch, -0.16f), (C.Lean, 25f), (C.Head, 12f), (C.Main, -22f), (C.Off, -18f), (C.Fwd, 0.07f), (C.Knee, 26f), (C.Front, 12f), (C.Back, -10f))
                        .Hold(1.04f).Strike(0.76f);
                case AnimVerb.SummonDemon:
                    return new Recipe(n, 1.5f)
                        .K(0.45f, E.InOut, (C.Main, 58f), (C.Off, 64f), (C.Elbow, -18f), (C.OffElbow, -18f), (C.Lean, -11f), (C.Head, -11f), (C.Up, 0.10f), (C.Shake, 1.4f), (C.Grow, 0.3f), (C.Cape, 14f))
                        .Hold(0.72f)
                        .K(0.86f, E.In, (C.Main, 36f), (C.Off, 40f), (C.OffElbow, -28f), (C.Lean, 12f), (C.Fwd, 0.08f), (C.Stretch, -0.06f), (C.Grow, 0.1f))
                        .Hold(1.10f).Strike(0.86f);
                case AnimVerb.SacrificeDemon:
                    return new Recipe(n, 1.3f)
                        .K(0.34f, E.InOut, (C.Off, 56f), (C.OffElbow, -18f), (C.OffWrist, 26f), (C.Lean, 8f), (C.Fwd, 0.05f))
                        .K(0.60f, E.In, (C.Off, 16f), (C.OffElbow, 62f), (C.OffWrist, -20f), (C.Lean, -9f), (C.Head, -6f), (C.Fwd, -0.05f), (C.Stretch, -0.09f), (C.Shake, 3f), (C.Main, 20f))
                        .K(0.74f, E.Back, (C.Off, 34f), (C.OffElbow, 40f), (C.Lean, -12f), (C.Head, -10f), (C.Stretch, 0.07f), (C.Main, 42f), (C.Grow, 0.35f))
                        .Hold(0.96f).Strike(0.62f);
                default:   // VoidFlip
                    return new Recipe(n, 1.1f)
                        .K(0.24f, E.InOut, (C.Stretch, -0.18f), (C.Lean, 10f), (C.Main, -10f), (C.Off, -10f), (C.Grow, -0.2f))
                        .K(0.46f, E.Linear, (C.Turn, 180f), (C.Up, 0.15f), (C.Stretch, 0.15f), (C.Main, 46f), (C.Off, 52f), (C.Grow, 0.4f), (C.Cape, 20f))
                        .K(0.68f, E.Out, (C.Turn, 360f), (C.Up, 0.08f), (C.Main, 30f), (C.Off, 34f), (C.Grow, 0.2f))
                        .Strike(0.46f);
            }
        }

        // ------------------------------------------------------------ taking it

        public static Recipe HitStagger(RigModel r) => new Recipe(ActionClips.Hit, 0.62f)
            .K(0.07f, E.Out, (C.Fwd, -0.12f), (C.Lean, -14f), (C.Head, -14f), (C.Stretch, -0.05f), (C.Main, 12f), (C.Off, 14f), (C.Tilt, -5f), (C.Jaw, 16f), (C.Wing, 18f))
            .K(0.20f, E.Out, (C.Fwd, -0.14f), (C.Lean, -10f), (C.Head, -8f), (C.Main, 8f), (C.Off, 10f), (C.Tilt, -4f), (C.Wing, -8f));

        public static Recipe StunLoop(RigModel r) => Loop(ActionClips.Stun, 1.7f, r, (t, v) =>
        {
            Add(v, C.Head, 14f + 5f * Sin(t, 0.85f));
            Add(v, C.Lean, 8f);
            Add(v, C.Tilt, 5f * Sin(t, 1.7f));
            Add(v, C.Turn, 8f * Sin(t, 1.7f, 0.25f));
            Add(v, C.Main, -9f);
            Add(v, C.Off, -9f);
            Add(v, C.Knee, 8f);
            Add(v, C.Wing, -14f);
            Add(v, C.Tail, 8f * Sin(t, 1.7f, 0.5f));
        });

        public static Recipe Death(RigModel r)
        {
            if (r.Upright && !r.Flyer)
                return new Recipe(ActionClips.Death, 1.5f)
                    .K(0.16f, E.Out, (C.Fwd, -0.07f), (C.Lean, -17f), (C.Head, -20f), (C.Main, 22f), (C.Off, 26f), (C.Jaw, 20f))
                    .K(0.52f, E.InOut, (C.Up, -0.08f), (C.Stretch, -0.13f), (C.Lean, 14f), (C.Head, 18f), (C.Knee, 30f), (C.Main, -12f), (C.Off, -10f))
                    .K(1.04f, E.In, (C.Fwd, -0.10f), (C.Up, 0.02f), (C.Tilt, -86f), (C.Lean, -6f), (C.Head, -10f), (C.Main, 30f), (C.Off, 40f), (C.Front, 14f), (C.Knee, 12f))
                    .K(1.14f, E.Out, (C.Fwd, -0.10f), (C.Up, 0.05f), (C.Tilt, -81f), (C.Head, -6f), (C.Main, 26f), (C.Off, 34f), (C.Front, 14f), (C.Knee, 12f))
                    .K(1.26f, E.In, (C.Fwd, -0.10f), (C.Up, 0.03f), (C.Tilt, -85f), (C.Head, -12f), (C.Main, 24f), (C.Off, 32f), (C.Front, 14f), (C.Knee, 12f))
                    .Hold(1.5f).StayDown().Strike(1.04f);
            float fall = r.Flyer ? -0.22f : 0f;
            return new Recipe(ActionClips.Death, 1.4f)
                .K(0.16f, E.Out, (C.Fwd, -0.06f), (C.Stretch, 0.08f), (C.Lean, -10f), (C.Head, -16f), (C.Jaw, 24f), (C.Wing, 26f))
                .K(0.70f, E.In, (C.Up, fall), (C.Stretch, -0.56f), (C.Tilt, -13f), (C.Lean, 20f), (C.Head, 26f), (C.Knee, 34f), (C.Wing, -44f), (C.Tail, -22f), (C.Grow, -0.7f))
                .K(0.82f, E.Out, (C.Up, fall), (C.Stretch, -0.50f), (C.Tilt, -11f), (C.Lean, 18f), (C.Head, 22f), (C.Knee, 32f), (C.Wing, -38f), (C.Tail, -20f), (C.Grow, -0.8f))
                .K(0.96f, E.In, (C.Up, fall), (C.Stretch, -0.56f), (C.Tilt, -13f), (C.Lean, 20f), (C.Head, 28f), (C.Knee, 34f), (C.Wing, -42f), (C.Tail, -22f), (C.Grow, -0.85f))
                .Hold(1.4f).StayDown().Strike(0.70f);
        }

        public static Recipe ReviveClip(RigModel r)
        {
            var down = new float[(int)C.Count];
            var death = Death(r);
            death.Sample(death.Length, down);
            var pose = new List<(C, float)>();
            for (int i = 0; i < down.Length; i++)
                if (down[i] != 0f) pose.Add(((C)i, down[i]));
            return new Recipe(ActionClips.Revive, 1.7f)
                .K(0.0001f, E.Linear, pose.ToArray())
                .Hold(0.20f)
                .K(0.86f, E.InOut, (C.Up, 0.16f), (C.Stretch, 0.06f), (C.Lean, -12f), (C.Head, -16f), (C.Main, 46f), (C.Off, 52f), (C.Grow, 0.4f), (C.Wing, 30f), (C.Cape, 18f))
                .K(1.20f, E.InOut, (C.Up, 0.13f), (C.Lean, -8f), (C.Head, -8f), (C.Main, 36f), (C.Off, 40f), (C.Grow, 0.25f), (C.Wing, -12f))
                .Strike(0.86f);
        }

        // ------------------------------------------------------------ enemy moves

        public static Recipe Move(string kind)
        {
            string n = ActionClips.ForIntent(kind);
            switch (kind)
            {
                case "a":
                    return new Recipe(n, 1.15f)
                        .K(0.30f, E.InOut, (C.Main, 52f), (C.Elbow, 24f), (C.Wrist, 46f), (C.Lean, -12f), (C.Head, -6f), (C.Fwd, -0.09f), (C.Turn, -16f), (C.Stretch, 0.03f), (C.Jaw, 8f), (C.Wing, 26f), (C.Off, 14f))
                        .Hold(0.36f)
                        .K(0.46f, E.In, (C.Main, -38f), (C.Elbow, -14f), (C.Wrist, -58f), (C.Lean, 19f), (C.Head, 6f), (C.Fwd, 0.30f), (C.Turn, 14f), (C.Stretch, -0.07f), (C.Jaw, 26f), (C.Wing, -24f), (C.Off, -18f), (C.Front, 14f), (C.Back, -12f))
                        .K(0.54f, E.Out, (C.Main, -42f), (C.Wrist, -66f), (C.Lean, 20f), (C.Head, 7f), (C.Fwd, 0.32f), (C.Turn, 16f), (C.Jaw, 18f), (C.Wing, -18f), (C.Off, -20f), (C.Front, 14f), (C.Back, -12f))
                        .Hold(0.70f).Strike(0.46f);
                case "A":
                    return new Recipe(n, 1.6f)
                        .K(0.34f, E.InOut, (C.Turn, -44f), (C.Stretch, -0.12f), (C.Lean, 10f), (C.Main, 40f), (C.Off, 36f), (C.Knee, 18f), (C.Wing, -20f), (C.Jaw, 10f))
                        .K(0.60f, E.Out, (C.Turn, -30f), (C.Up, 0.24f), (C.Stretch, 0.10f), (C.Lean, -15f), (C.Head, -10f), (C.Main, 64f), (C.Off, 60f), (C.Elbow, 22f), (C.OffElbow, 22f), (C.Wrist, 50f), (C.Wing, 36f), (C.Jaw, 24f))
                        .Hold(0.68f)
                        .K(0.80f, E.In, (C.Turn, 26f), (C.Up, -0.04f), (C.Stretch, -0.16f), (C.Fwd, 0.22f), (C.Lean, 26f), (C.Head, 12f), (C.Main, -40f), (C.Off, -34f), (C.Wrist, -66f), (C.Wing, -32f), (C.Jaw, 30f), (C.Front, 14f), (C.Back, -14f))
                        .K(0.90f, E.Out, (C.Turn, 30f), (C.Stretch, -0.08f), (C.Fwd, 0.23f), (C.Lean, 22f), (C.Head, 10f), (C.Main, -38f), (C.Off, -32f), (C.Wrist, -62f), (C.Wing, -22f), (C.Jaw, 20f), (C.Front, 14f), (C.Back, -14f))
                        .Hold(1.12f).Strike(0.80f);
                case "ab":
                    return new Recipe(n, 1.55f)
                        .K(0.28f, E.InOut, (C.Main, 50f), (C.Wrist, 44f), (C.Lean, -11f), (C.Fwd, -0.08f), (C.Turn, -15f), (C.Jaw, 8f), (C.Wing, 24f))
                        .K(0.44f, E.In, (C.Main, -36f), (C.Wrist, -56f), (C.Lean, 18f), (C.Fwd, 0.28f), (C.Turn, 13f), (C.Jaw, 24f), (C.Wing, -22f), (C.Front, 14f), (C.Back, -12f))
                        .Hold(0.62f)
                        .K(0.92f, E.In, (C.Up, -0.05f), (C.Stretch, -0.11f), (C.Off, 46f), (C.OffElbow, 28f), (C.Main, 16f), (C.Elbow, 30f), (C.Lean, 11f), (C.Head, 10f), (C.Turn, -12f), (C.Knee, 14f), (C.Wing, -36f))
                        .Hold(1.22f).Strike(0.44f, 0.94f);
                case "d":
                    return new Recipe(n, 1.45f)
                        .K(0.28f, E.InOut, (C.Main, 50f), (C.Wrist, 44f), (C.Lean, -11f), (C.Fwd, -0.08f), (C.Turn, -15f), (C.Jaw, 8f), (C.Wing, 24f))
                        .K(0.44f, E.In, (C.Main, -36f), (C.Wrist, -56f), (C.Lean, 18f), (C.Fwd, 0.28f), (C.Turn, 13f), (C.Jaw, 24f), (C.Wing, -22f), (C.Front, 14f), (C.Back, -12f))
                        .Hold(0.62f)
                        .K(0.90f, E.InOut, (C.Off, 62f), (C.OffElbow, -10f), (C.Head, -8f), (C.Lean, 6f), (C.Fwd, 0.08f), (C.Shake, 2.6f), (C.Jaw, 22f), (C.Grow, 0.3f), (C.Wing, 20f))
                        .Hold(1.12f).Strike(0.44f, 0.90f);
                case "b":
                    return new Recipe(n, 1.15f)
                        .K(0.24f, E.In, (C.Up, -0.05f), (C.Fwd, -0.05f), (C.Stretch, -0.11f), (C.Off, 46f), (C.OffElbow, 28f), (C.Main, 18f), (C.Elbow, 32f), (C.Lean, 12f), (C.Head, 12f), (C.Turn, -13f), (C.Knee, 16f), (C.Wing, -36f), (C.Tail, -10f))
                        .K(0.36f, E.Out, (C.Up, -0.04f), (C.Fwd, -0.07f), (C.Stretch, -0.07f), (C.Off, 42f), (C.OffElbow, 26f), (C.Main, 16f), (C.Elbow, 30f), (C.Lean, 9f), (C.Head, 9f), (C.Turn, -10f), (C.Knee, 14f), (C.Wing, -30f), (C.Tail, -10f))
                        .Hold(0.82f).Strike(0.26f);
                case "bs":
                    return new Recipe(n, 1.6f)
                        .K(0.24f, E.In, (C.Up, -0.05f), (C.Stretch, -0.11f), (C.Off, 44f), (C.OffElbow, 26f), (C.Main, 16f), (C.Lean, 12f), (C.Head, 12f), (C.Turn, -12f), (C.Knee, 16f), (C.Wing, -34f))
                        .Hold(0.62f)
                        .K(0.88f, E.Back, (C.Stretch, 0.09f), (C.Lean, -13f), (C.Head, -16f), (C.Jaw, 24f), (C.Main, 44f), (C.Off, 44f), (C.Shake, 2.2f), (C.Grow, 0.25f), (C.Wing, 34f))
                        .Hold(1.22f).Strike(0.26f, 0.88f);
                case "s":
                    return new Recipe(n, 1.35f)
                        .K(0.30f, E.InOut, (C.Stretch, -0.11f), (C.Lean, 16f), (C.Head, 14f), (C.Main, -18f), (C.Off, -16f), (C.Elbow, 28f), (C.OffElbow, 28f), (C.Knee, 14f), (C.Wing, -20f))
                        .K(0.52f, E.Back, (C.Stretch, 0.10f), (C.Lean, -14f), (C.Head, -18f), (C.Jaw, 28f), (C.Main, 46f), (C.Off, 46f), (C.Elbow, 18f), (C.OffElbow, 18f), (C.Shake, 2.6f), (C.Grow, 0.28f), (C.Wing, 38f), (C.Tail, 16f))
                        .Hold(0.98f).Strike(0.52f);
                case "h":
                    return new Recipe(n, 1.4f)
                        .K(0.36f, E.InOut, (C.Stretch, -0.06f), (C.Lean, 10f), (C.Head, 14f), (C.Main, -8f), (C.Off, 30f), (C.OffElbow, 46f), (C.Wing, -22f))
                        .K(0.72f, E.InOut, (C.Stretch, 0.07f), (C.Lean, -8f), (C.Head, -10f), (C.Main, 24f), (C.Off, 34f), (C.OffElbow, 20f), (C.Grow, 0.3f), (C.Wing, 22f), (C.Up, 0.04f))
                        .Hold(1.0f).Strike(0.72f);
                case "x":
                    return new Recipe(n, 1.35f)
                        .K(0.34f, E.InOut, (C.Off, 36f), (C.OffElbow, 50f), (C.Head, 10f), (C.Lean, 8f), (C.Turn, 12f), (C.Jaw, 6f), (C.Wing, 10f))
                        .K(0.58f, E.In, (C.Off, 62f), (C.OffElbow, -12f), (C.OffWrist, 22f), (C.Main, 14f), (C.Head, -4f), (C.Lean, 14f), (C.Fwd, 0.09f), (C.Turn, -6f), (C.Shake, 2.6f), (C.Jaw, 24f), (C.Grow, 0.25f), (C.Wing, 24f))
                        .Hold(0.92f).Strike(0.58f);
                case "D":
                    return new Recipe(n, 1.55f)
                        .K(0.34f, E.InOut, (C.Stretch, -0.09f), (C.Lean, 12f), (C.Main, -8f), (C.Off, -8f), (C.Elbow, 40f), (C.OffElbow, 40f), (C.Turn, -30f), (C.Wing, -22f))
                        .K(0.70f, E.InOut, (C.Main, 58f), (C.Off, 62f), (C.Elbow, -14f), (C.OffElbow, -14f), (C.Lean, -12f), (C.Head, -12f), (C.Turn, 30f), (C.Up, 0.07f), (C.Jaw, 26f), (C.Shake, 1.8f), (C.Grow, 0.35f), (C.Wing, 36f), (C.Cape, 12f))
                        .Hold(1.02f).Strike(0.70f);
                case "S":
                    return new Recipe(n, 1.9f)
                        .K(0.50f, E.InOut, (C.Main, 66f), (C.Off, 68f), (C.Elbow, 12f), (C.OffElbow, 12f), (C.Lean, -12f), (C.Head, -15f), (C.Up, 0.09f), (C.Shake, 1.6f), (C.Grow, 0.3f), (C.Jaw, 16f), (C.Wing, 34f))
                        .Hold(0.95f)
                        .K(1.14f, E.In, (C.Up, -0.05f), (C.Stretch, -0.13f), (C.Lean, 22f), (C.Head, 10f), (C.Main, -16f), (C.Off, -14f), (C.Knee, 20f), (C.Jaw, 28f), (C.Wing, -28f))
                        .Hold(1.42f).Strike(1.14f);
                case "C":
                    return new Recipe(n, 1.4f)
                    {
                        Loop = true,
                        Wave = (t, v) =>
                        {
                            Add(v, C.Lean, -15f - 2f * Sin(t, 1.4f));
                            Add(v, C.Head, -20f);
                            Add(v, C.Jaw, 24f + 5f * Sin(t, 0.7f));
                            Add(v, C.Stretch, 0.035f + 0.015f * Sin(t, 1.4f));
                            Add(v, C.Main, 24f);
                            Add(v, C.Off, 24f);
                            Add(v, C.Wing, 30f + 7f * Sin(t, 0.7f));
                            Add(v, C.Tail, 14f);
                            Add(v, C.Shake, 1.7f);
                            Add(v, C.Grow, 0.25f + 0.12f * Sin(t, 0.35f));
                            Add(v, C.Fwd, -0.05f);
                        },
                    };
                default:   // W
                    return new Recipe(n, 1.2f)
                    {
                        Loop = true,
                        Wave = (t, v) =>
                        {
                            Add(v, C.Up, -0.055f);
                            Add(v, C.Stretch, -0.10f - 0.012f * Sin(t, 0.6f));
                            Add(v, C.Lean, 17f);
                            Add(v, C.Head, 6f);
                            Add(v, C.Main, -6f);
                            Add(v, C.Off, -6f);
                            Add(v, C.Elbow, 36f);
                            Add(v, C.OffElbow, 36f);
                            Add(v, C.Knee, 20f);
                            Add(v, C.Jaw, 6f);
                            Add(v, C.Wing, -26f);
                            Add(v, C.Shake, 1.4f);
                        },
                    };
            }
        }

        public static Recipe ChargeUnleash() => new Recipe(ActionClips.ChargeUnleash, 1.7f)
            .K(0.30f, E.InOut, (C.Lean, -20f), (C.Head, -24f), (C.Jaw, 14f), (C.Stretch, 0.07f), (C.Fwd, -0.11f), (C.Main, 34f), (C.Off, 34f), (C.Wing, 40f), (C.Grow, 0.4f))
            .K(0.46f, E.In, (C.Lean, 20f), (C.Head, 8f), (C.Jaw, 34f), (C.Stretch, -0.08f), (C.Fwd, 0.17f), (C.Main, -10f), (C.Off, -10f), (C.Wing, -18f), (C.Shake, 2.8f), (C.Front, 16f), (C.Back, -16f), (C.Cape, 18f))
            .Hold(1.24f).Strike(0.46f, 0.72f, 0.98f);

        public static Recipe ChargeInterrupted() => new Recipe(ActionClips.ChargeInterrupted, 1.8f)
            .K(0.12f, E.Out, (C.Fwd, -0.14f), (C.Lean, -20f), (C.Head, -24f), (C.Jaw, 26f), (C.Main, 34f), (C.Off, 34f), (C.Tilt, -9f), (C.Wing, 30f))
            .K(0.50f, E.In, (C.Up, -0.10f), (C.Stretch, -0.15f), (C.Lean, 30f), (C.Head, 26f), (C.Main, -16f), (C.Off, -14f), (C.Knee, 30f), (C.Wing, -36f), (C.Tail, -16f), (C.Fwd, -0.08f))
            .Hold(1.34f).Strike(0.12f);

        public static Recipe Enrage() => new Recipe(ActionClips.Enrage, 1.7f)
            .K(0.34f, E.InOut, (C.Stretch, -0.15f), (C.Lean, 20f), (C.Head, 18f), (C.Main, -20f), (C.Off, -20f), (C.Elbow, 40f), (C.OffElbow, 40f), (C.Knee, 22f), (C.Wing, -30f))
            .K(0.54f, E.Back, (C.Stretch, 0.13f), (C.Lean, -18f), (C.Head, -22f), (C.Jaw, 34f), (C.Main, 58f), (C.Off, 58f), (C.Elbow, 20f), (C.OffElbow, 20f), (C.Shake, 4f), (C.Grow, 0.4f), (C.Wing, 44f), (C.Tail, 20f), (C.Cape, 20f), (C.Up, 0.06f))
            .Hold(1.28f).Strike(0.54f);

        // ------------------------------------------------------------ townsfolk

        public static Recipe GestureOffer() => new Recipe("Gesture_Offer", 1.8f)
            .K(0.45f, E.InOut, (C.Main, 22f), (C.Elbow, -12f), (C.Head, 7f), (C.Lean, 7f), (C.Turn, 9f), (C.Off, 8f))
            .Hold(1.25f).Strike(0.45f);

        public static Recipe GestureNod() => new Recipe("Gesture_Nod", 1.2f)
            .K(0.26f, E.InOut, (C.Head, 13f), (C.Lean, 4f))
            .K(0.50f, E.InOut, (C.Head, -3f))
            .K(0.74f, E.InOut, (C.Head, 10f), (C.Lean, 3f))
            .Strike(0.26f);
    }
}
