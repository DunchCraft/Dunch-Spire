using System;
using System.Collections.Generic;
using Spire.View;
using UnityEditor;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>Samples a motion at 30 frames a second and writes it as a clip with only the keys it needs.</summary>
    internal static class Baker
    {
        private const float Fps = 30f;

        private static float[] Times(float length)
        {
            int n = Mathf.Max(2, Mathf.CeilToInt(length * Fps) + 1);
            var t = new float[n];
            for (int i = 0; i < n; i++) t[i] = i == n - 1 ? length : i / Fps;
            return t;
        }

        /// <summary>A recipe on a painted character.</summary>
        public static AnimationClip Bake(RigModel rig, Recipe recipe)
        {
            var times = Times(recipe.Length);
            var poser = new Poser(rig);
            var channels = new float[times.Length][];
            for (int i = 0; i < times.Length; i++)
            {
                channels[i] = new float[(int)C.Count];
                recipe.Sample(times[i], channels[i]);
            }

            // Cloth trails behind the body: a damped spring chasing how fast it is moving or spinning.
            var drag = new float[times.Length];
            float x = 0f, speed = 0f;
            int passes = recipe.Loop ? 3 : 1;
            for (int pass = 0; pass < passes; pass++)
            {
                for (int i = 0; i < times.Length; i++)
                {
                    int was = Mathf.Max(0, i - 1);
                    float dt = 1f / Fps;
                    float forward = (channels[i][(int)C.Fwd] - channels[was][(int)C.Fwd]) / dt;
                    float spin = Mathf.Abs(channels[i][(int)C.Turn] - channels[was][(int)C.Turn]) / dt;
                    float want = Mathf.Clamp(forward * 20f + spin * 0.02f, -22f, 28f);
                    for (int s = 0; s < 4; s++)
                    {
                        speed += ((want - x) * 90f - speed * 11f) * (dt / 4f);
                        x += speed * (dt / 4f);
                    }
                    drag[i] = x;
                }
            }
            // Loose cloth has settled again by the end of a motion that returns to rest.
            if (!recipe.Loop)
                for (int i = 0; i < times.Length; i++) drag[i] *= Mathf.Clamp01((recipe.Length - times[i]) / 0.2f);

            return Write(rig, recipe.Name, times, recipe.Loop, recipe.Hits, (i, frame) =>
                poser.Pose(frame, times[i], channels[i], drag[i], recipe.Sample));
        }

        /// <summary>A motion written straight onto the bones (the totems).</summary>
        public static AnimationClip Bake(RigModel rig, string name, float length, bool loop, IList<float> hits, Action<float, Frame> pose)
        {
            var times = Times(length);
            return Write(rig, name, times, loop, hits, (i, frame) => pose(times[i], frame));
        }

        private static AnimationClip Write(RigModel rig, string name, float[] times, bool loop, IList<float> hits, Action<int, Frame> pose)
        {
            int n = times.Length, joints = rig.Order.Count;
            var rot = new float[joints][];
            var pos = new float[joints][];
            var size = new float[joints][];
            for (int j = 0; j < joints; j++)
            {
                rot[j] = new float[n * 4];
                pos[j] = new float[n * 3];
                size[j] = new float[n * 3];
            }

            for (int i = 0; i < n; i++)
            {
                var frame = new Frame(rig);
                pose(i, frame);
                for (int j = 0; j < joints; j++)
                {
                    var joint = rig.Order[j];
                    var world = Quaternion.AngleAxis(frame.Y[j], Vector3.up) * Quaternion.AngleAxis(frame.Z[j], Vector3.forward)
                              * Quaternion.AngleAxis(frame.X[j], Vector3.right);
                    var q = Quaternion.Inverse(joint.ParentWorldRot) * world * joint.ParentWorldRot * joint.RestLocalRot;
                    if (i > 0)
                    {
                        float dot = q.x * rot[j][i * 4 - 4] + q.y * rot[j][i * 4 - 3] + q.z * rot[j][i * 4 - 2] + q.w * rot[j][i * 4 - 1];
                        if (dot < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    }
                    else if (Quaternion.Dot(q, joint.RestLocalRot) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    rot[j][i * 4] = q.x; rot[j][i * 4 + 1] = q.y; rot[j][i * 4 + 2] = q.z; rot[j][i * 4 + 3] = q.w;
                    var p = joint.ParentWorldToLocal.MultiplyPoint3x4(joint.RestWorldPos + frame.Move[j]);
                    if (frame.Move[j] == Vector3.zero) p = joint.RestLocalPos;
                    pos[j][i * 3] = p.x; pos[j][i * 3 + 1] = p.y; pos[j][i * 3 + 2] = p.z;
                    var s = Vector3.Scale(joint.RestLocalScale, frame.Scale[j]);
                    size[j][i * 3] = s.x; size[j][i * 3 + 1] = s.y; size[j][i * 3 + 2] = s.z;
                }
            }

            var clip = new AnimationClip { name = name, frameRate = Fps };
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();

            void Add(Joint joint, string property, float[] values, int width, float[] restValues, float tolerance)
            {
                bool moves = false;
                for (int i = 0; i < n && !moves; i++)
                    for (int c = 0; c < width; c++)
                        if (Mathf.Abs(values[i * width + c] - restValues[c]) > tolerance * 0.25f) { moves = true; break; }
                if (!moves) return;
                var keep = Reduce(times, values, width, tolerance);
                for (int c = 0; c < width; c++)
                {
                    var keys = new Keyframe[keep.Count];
                    for (int k = 0; k < keep.Count; k++)
                    {
                        int i = keep[k];
                        float v = values[i * width + c];
                        float into = k > 0 ? (v - values[keep[k - 1] * width + c]) / (times[i] - times[keep[k - 1]]) : 0f;
                        float outOf = k < keep.Count - 1 ? (values[keep[k + 1] * width + c] - v) / (times[keep[k + 1]] - times[i]) : 0f;
                        keys[k] = new Keyframe(times[i], v, into, outOf);
                    }
                    bindings.Add(EditorCurveBinding.FloatCurve(joint.Path, typeof(Transform), property + "." + "xyzw"[c]));
                    curves.Add(new AnimationCurve(keys));
                }
            }

            for (int j = 0; j < joints; j++)
            {
                var joint = rig.Order[j];
                var r = joint.RestLocalRot;
                Add(joint, "m_LocalRotation", rot[j], 4, new[] { r.x, r.y, r.z, r.w }, 0.004f);
                var p = joint.RestLocalPos;
                Add(joint, "m_LocalPosition", pos[j], 3, new[] { p.x, p.y, p.z }, 0.003f);
                var s = joint.RestLocalScale;
                Add(joint, "m_LocalScale", size[j], 3, new[] { s.x, s.y, s.z }, 0.006f);
            }
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());

            var events = new List<AnimationEvent>();
            if (hits != null)
                for (int i = 0; i < hits.Count; i++)
                    events.Add(new AnimationEvent { time = hits[i], functionName = nameof(SpireActor.OnHit), intParameter = i, stringParameter = name });
            AnimationUtility.SetAnimationEvents(clip, events.ToArray());

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            settings.stopTime = times[n - 1];
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        /// <summary>Keeps the frames a straight line between neighbours would get wrong by more than the tolerance.</summary>
        private static List<int> Reduce(float[] times, float[] values, int width, float tolerance)
        {
            int n = times.Length;
            var keep = new bool[n];
            keep[0] = keep[n - 1] = true;
            var spans = new Stack<(int, int)>();
            spans.Push((0, n - 1));
            while (spans.Count > 0)
            {
                var (a, b) = spans.Pop();
                float worst = 0f;
                int at = -1;
                for (int i = a + 1; i < b; i++)
                {
                    float u = (times[i] - times[a]) / (times[b] - times[a]);
                    for (int c = 0; c < width; c++)
                    {
                        float err = Mathf.Abs(values[i * width + c] - Mathf.Lerp(values[a * width + c], values[b * width + c], u));
                        if (err > worst) { worst = err; at = i; }
                    }
                }
                if (worst <= tolerance) continue;
                keep[at] = true;
                spans.Push((a, at));
                spans.Push((at, b));
            }
            var list = new List<int>();
            for (int i = 0; i < n; i++)
                if (keep[i]) list.Add(i);
            return list;
        }
    }
}
