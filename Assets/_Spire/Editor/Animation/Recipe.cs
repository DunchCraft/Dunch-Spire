using System;
using System.Collections.Generic;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>
    /// The things a motion can do, independent of any one skeleton. Angles are in degrees, distances in body heights.
    /// "Fwd" is toward whatever the figure faces.
    /// </summary>
    internal enum C
    {
        Fwd, Up,          // whole body
        Stretch,          // vertical stretch: -0.1 is a squash
        Turn,             // about the vertical axis
        Tilt,             // whole body about the feet, positive falls forward
        Lean,             // spine, positive bends forward
        Head,             // positive drops the chin
        Jaw,              // positive opens
        Main, Elbow, Wrist,           // weapon arm: positive raises
        Off, OffElbow, OffWrist,      // other arm
        Front, Back, Knee,            // legs: positive swings forward; knee bends
        Lift,                         // the leading foot comes off the ground while the other stays planted (0..1)
        Wing, Tail, Cape,             // positive: wing up, tail up, cape blown back
        Shake,                        // tremble, degrees
        Grow,                         // swell of flames, orbs and smoke
        Count
    }

    internal enum E { Linear, InOut, In, Out, Back }

    internal sealed class Recipe
    {
        public readonly string Name;
        public readonly float Length;
        public bool Loop;
        public readonly List<float> Hits = new List<float>();
        public Action<float, float[]> Wave;                  // added on top of the keys
        private readonly List<(float t, E ease, float[] v)> _keys = new List<(float, E, float[])>();
        private bool _holdEnd;

        public Recipe(string name, float length)
        {
            Name = name;
            Length = length;
        }

        public Recipe K(float t, E ease, params (C c, float v)[] set)
        {
            var v = new float[(int)C.Count];
            foreach (var (c, value) in set) v[(int)c] = value;
            _keys.Add((t, ease, v));
            return this;
        }

        /// <summary>Repeats the last key at a later time.</summary>
        public Recipe Hold(float t)
        {
            var last = _keys[_keys.Count - 1];
            _keys.Add((t, E.Linear, (float[])last.v.Clone()));
            return this;
        }

        /// <summary>The clip ends in its last pose instead of returning to rest.</summary>
        public Recipe StayDown()
        {
            _holdEnd = true;
            return this;
        }

        public Recipe Strike(params float[] times)
        {
            Hits.AddRange(times);
            return this;
        }

        public void Sample(float t, float[] into)
        {
            Array.Clear(into, 0, into.Length);
            if (_keys.Count > 0)
            {
                float t0 = 0f;
                float[] v0 = null;
                bool found = false;
                foreach (var (kt, ease, v1) in _keys)
                {
                    if (t <= kt)
                    {
                        float u = kt > t0 ? Shape(ease, Mathf.Clamp01((t - t0) / (kt - t0))) : 1f;
                        for (int i = 0; i < into.Length; i++) into[i] = Mathf.LerpUnclamped(v0?[i] ?? 0f, v1[i], u);
                        found = true;
                        break;
                    }
                    t0 = kt;
                    v0 = v1;
                }
                if (!found)
                {
                    float u = _holdEnd || Length <= t0 ? 0f : Shape(E.InOut, Mathf.Clamp01((t - t0) / (Length - t0)));
                    for (int i = 0; i < into.Length; i++)
                    {
                        float from = v0[i];
                        // A finished spin is the same pose as no spin: don't unwind it.
                        float to = i == (int)C.Turn ? 360f * Mathf.Round(from / 360f) : 0f;
                        into[i] = Mathf.Lerp(from, to, u);
                    }
                }
            }
            Wave?.Invoke(t, into);
        }

        private static float Shape(E ease, float u)
        {
            switch (ease)
            {
                case E.InOut: return u * u * (3f - 2f * u);
                case E.In: return Mathf.Pow(u, 2.4f);
                case E.Out: return 1f - Mathf.Pow(1f - u, 2.4f);
                case E.Back: { float s = u - 1f; return 1f + s * s * (2.7f * s + 1.7f); }
                default: return u;
            }
        }
    }
}
