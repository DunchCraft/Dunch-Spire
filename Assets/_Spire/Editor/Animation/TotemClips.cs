using System.Collections.Generic;
using System.Linq;
using Spire.View;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>Totems have no limbs: they breathe, pulse when they act, rise out of the ground and fall apart.</summary>
    internal static class TotemClips
    {
        private static float Ease(float u) => u * u * (3f - 2f * u);
        private static float Span(float t, float from, float to) => Ease(Mathf.Clamp01((t - from) / (to - from)));

        public static IEnumerable<AnimationClip> Bake(RigModel r)
        {
            var root = r.Find("Root");
            var body = r.Find("Body");
            var crown = r.Find("Crown");
            var floats = r.Starting("Float_").ToList();
            float h = r.Height;

            void Hover(float t, float period, Frame fr, float lift, float spread)
            {
                for (int i = 0; i < floats.Count; i++)
                {
                    var j = floats[i];
                    float w = Mathf.Sin((t / period + i * 0.31f) * Mathf.PI * 2f);
                    var out_ = new Vector3(j.RestWorldPos.x, 0f, j.RestWorldPos.z);
                    fr.Shift(j, new Vector3(out_.x * spread, w * 0.035f + lift, out_.z * spread));
                    float s = 1f + 0.08f * w;
                    fr.Size(j, new Vector3(s, s, s));
                }
            }

            yield return Baker.Bake(r, ActionClips.Idle, 2.4f, true, null, (t, fr) =>
            {
                float w = Mathf.Sin(t / 2.4f * Mathf.PI * 2f);
                fr.Size(body, new Vector3(1f - 0.006f * w, 1f + 0.012f * w, 1f - 0.006f * w));
                fr.Spin(crown, 9f * w);
                Hover(t, 1.2f, fr, 0f, 0f);
            });

            yield return Baker.Bake(r, ActionClips.TotemPulse, 1.1f, false, new[] { 0.42f }, (t, fr) =>
            {
                float wind = Span(t, 0f, 0.28f) * (1f - Span(t, 0.30f, 0.42f));
                float burst = Span(t, 0.30f, 0.42f) * (1f - Span(t, 0.52f, 1.05f));
                float squash = -0.11f * wind + 0.09f * burst;
                fr.Size(body, new Vector3(1f - squash * 0.5f, 1f + squash, 1f - squash * 0.5f));
                float s = 1f - 0.08f * wind + 0.28f * burst;
                fr.Size(crown, new Vector3(s, s, s));
                fr.Spin(crown, 360f * Span(t, 0.2f, 0.95f));
                fr.Shift(root, new Vector3(0f, 0.07f * burst, 0f));
                Hover(t, 1.1f, fr, 0.16f * burst, 0.9f * burst - 0.35f * wind);
            });

            yield return Baker.Bake(r, ActionClips.TotemSummon, 1.2f, false, new[] { 0.42f }, (t, fr) =>
            {
                float rise = Span(t, 0f, 0.55f);
                float over = Mathf.Sin(Mathf.Clamp01((t - 0.55f) / 0.45f) * Mathf.PI * 2f) * (1f - Span(t, 0.55f, 1.0f));
                fr.Shift(root, new Vector3(0f, -h * 1.05f * (1f - rise), 0f));
                fr.Spin(root, -320f * (1f - rise));
                fr.Size(body, new Vector3(1f + 0.07f * over, 1f - 0.13f * over, 1f + 0.07f * over));
                Hover(t, 1.2f, fr, 0.24f * (1f - Span(t, 0.55f, 1.0f)) * rise, 0f);
            });

            yield return Baker.Bake(r, ActionClips.TotemShatter, 1.1f, false, new[] { 0.52f }, (t, fr) =>
            {
                float shudder = Span(t, 0f, 0.08f) * (1f - Span(t, 0.24f, 0.32f));
                float fall = Mathf.Pow(Mathf.Clamp01((t - 0.28f) / 0.6f), 2f);
                fr.Turn(body, Mathf.Sin(t * 90f) * 3f * shudder + 16f * fall);
                fr.Size(body, new Vector3(1f + 0.5f * fall, 1f - 0.72f * fall, 1f + 0.5f * fall));
                fr.Turn(crown, -58f * fall);
                fr.Shift(crown, new Vector3(-0.28f * h * fall, -0.2f * h * fall, 0f));
                for (int i = 0; i < floats.Count; i++)
                {
                    var j = floats[i];
                    float a = i * 2.4f;
                    fr.Shift(j, new Vector3(Mathf.Cos(a) * 0.55f * fall, -(j.RestWorldPos.y - 0.1f) * fall * fall, Mathf.Sin(a) * 0.3f * fall));
                }
            });
        }
    }
}
