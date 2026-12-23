using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>Draws the effect sprites. They are plain shapes in alpha; colour comes from whoever uses them.</summary>
    internal static class VfxTextures
    {
        public const string Folder = "Assets/_Spire/Art/VFX/Textures/";

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        private static float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx), Mathf.Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx), fy);
        }

        private static float Fbm(float x, float y) => Noise(x, y) * 0.55f + Noise(x * 2.1f, y * 2.1f) * 0.3f + Noise(x * 4.3f, y * 4.3f) * 0.15f;

        private static float Soft(float edge, float value, float width = 0.02f) => Mathf.Clamp01((edge - value) / width + 0.5f);

        /// <summary>Distance inside a polygon, positive inside.</summary>
        private static float Inside(Vector2 p, Vector2[] shape)
        {
            bool inside = false;
            float nearest = float.MaxValue;
            for (int i = 0, j = shape.Length - 1; i < shape.Length; j = i++)
            {
                Vector2 a = shape[i], b = shape[j], ab = b - a;
                float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                nearest = Mathf.Min(nearest, (p - a - ab * u).magnitude);
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside ? nearest : -nearest;
        }

        private static float Line(Vector2 p, Vector2 a, Vector2 b, float half)
        {
            var ab = b - a;
            float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Soft(half, (p - a - ab * u).magnitude, 0.018f);
        }

        /// <param name="pixel">Point in -1..1 (y up) to colour.</param>
        private static void Draw(string name, int size, Func<Vector2, Color> pixel)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var data = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    data[y * size + x] = pixel(new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f));
            tex.SetPixels32(data);
            File.WriteAllBytes(Folder + name + ".png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static Color White(float alpha) => new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        private static Color Shade(float value, float alpha) => new Color(value, value, value, Mathf.Clamp01(alpha));

        public static void Build()
        {
            Directory.CreateDirectory(Folder);

            Draw("glow", 128, p => White(Mathf.Pow(Mathf.Clamp01(1f - p.magnitude), 2.2f)));
            Draw("spark", 128, p => White(Mathf.Exp(-Mathf.Pow(p.y / 0.09f, 2f)) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(p.x)), 1.4f)));
            Draw("ring", 256, p => White(Mathf.Exp(-Mathf.Pow((p.magnitude - 0.82f) / 0.07f, 2f)) + 0.25f * Mathf.Exp(-Mathf.Pow((p.magnitude - 0.68f) / 0.12f, 2f))));
            Draw("star", 128, p =>
            {
                float rays = Mathf.Exp(-Mathf.Abs(p.x * p.y) * 55f) * Mathf.Clamp01(1f - p.magnitude);
                return White(rays + Mathf.Pow(Mathf.Clamp01(1f - p.magnitude * 2.4f), 2f));
            });
            Draw("smoke", 192, p =>
            {
                float n = Fbm(p.x * 2.6f + 7f, p.y * 2.6f + 3f);
                float fall = Mathf.Clamp01(1f - p.magnitude);
                return White(Mathf.SmoothStep(0f, 1f, fall * 1.9f) * Mathf.Clamp01(n * 1.7f - 0.28f));
            });
            Draw("flame", 128, p =>
            {
                // A tongue of fire: round below, drawn out to a ragged point above.
                float n = Fbm(p.x * 3f + 11f, p.y * 2.4f) - 0.5f;
                float t = (p.y + 1f) * 0.5f;
                float half = 0.62f * Mathf.Sqrt(Mathf.Clamp01(t * 3f)) * Mathf.Pow(Mathf.Clamp01(1f - t), 0.8f);
                float d = half - Mathf.Abs(p.x + n * 0.35f * t);
                return White(Mathf.Clamp01(d * 4.5f) * (1f - t * 0.35f));
            });
            Draw("slash", 256, p =>
            {
                // A crescent that is bright along its outer edge and thins to both tips.
                float outer = 0.95f - p.magnitude;
                float inner = (p - new Vector2(-0.36f, 0f)).magnitude - 0.82f;
                float body = Mathf.Min(outer, inner);
                float angle = Mathf.Abs(Mathf.Atan2(p.y, p.x)) / (Mathf.PI * 0.62f);
                float taper = Mathf.Clamp01(1f - angle * angle);
                float edge = Mathf.Exp(-Mathf.Pow(outer / 0.07f, 2f));
                float streak = 0.65f + 0.35f * Noise(Mathf.Atan2(p.y, p.x) * 4f, p.magnitude * 26f);
                return White(Mathf.Clamp01(body * 14f) * taper * streak * (0.55f + 0.45f * edge) + edge * taper * Soft(0f, -outer) * 0.6f);
            });
            Draw("shard", 128, p =>
            {
                var shape = new[] { new Vector2(0f, 0.95f), new Vector2(0.3f, 0.1f), new Vector2(0.1f, -0.95f), new Vector2(-0.26f, -0.1f) };
                float d = Inside(p, shape);
                float facet = p.x > 0f ? 0.75f : 1f;
                return Shade(facet, Soft(0f, -d, 0.03f) * (0.72f + 0.28f * Mathf.Exp(-Mathf.Abs(d) * 18f)));
            });
            Draw("rock", 128, p =>
            {
                var shape = new[] { new Vector2(-0.25f, 0.85f), new Vector2(0.5f, 0.66f), new Vector2(0.86f, 0.05f), new Vector2(0.52f, -0.72f),
                    new Vector2(-0.2f, -0.86f), new Vector2(-0.82f, -0.3f), new Vector2(-0.72f, 0.4f) };
                float d = Inside(p, shape);
                float light = Mathf.Clamp01(0.62f + p.y * 0.28f - p.x * 0.14f + (Fbm(p.x * 4f, p.y * 4f) - 0.5f) * 0.55f);
                return Shade(light, Soft(0f, -d, 0.03f));
            });
            Draw("drop", 128, p =>
            {
                float head = 0.34f - (p - new Vector2(0.35f, 0f)).magnitude;
                float t = Mathf.Clamp01((p.x + 0.9f) / 1.25f);
                float tail = p.x <= 0.35f ? 0.34f * t * t - Mathf.Abs(p.y) : -1f;
                return White(Soft(0f, -Mathf.Max(head, tail), 0.05f));
            });
            Draw("bubble", 128, p =>
            {
                float r = p.magnitude;
                float rim = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.1f, 2f));
                float shine = Soft(0.17f, (p - new Vector2(-0.3f, 0.3f)).magnitude, 0.1f);
                return White(rim + shine + Soft(0.72f, r) * 0.22f);
            });
            Draw("rune", 256, p =>
            {
                float r = p.magnitude, a = Mathf.Atan2(p.y, p.x);
                float alpha = Mathf.Exp(-Mathf.Pow((r - 0.92f) / 0.025f, 2f)) + Mathf.Exp(-Mathf.Pow((r - 0.70f) / 0.018f, 2f));
                int tick = Mathf.FloorToInt((a + Mathf.PI) / (Mathf.PI * 2f) * 16f);
                float centre = (tick + 0.5f) / 16f * Mathf.PI * 2f - Mathf.PI;
                var o = new Vector2(Mathf.Cos(centre), Mathf.Sin(centre));
                var s = new Vector2(-o.y, o.x);
                var q = new Vector2(Vector2.Dot(p, s), Vector2.Dot(p, o) - 0.81f);     // glyph space: across, outward
                float lean = (Hash(tick, 3) - 0.5f) * 0.08f;
                alpha += Line(q, new Vector2(lean, -0.06f), new Vector2(-lean, 0.06f), 0.012f);
                alpha += Line(q, new Vector2(-0.045f, (Hash(tick, 7) - 0.5f) * 0.09f), new Vector2(0.045f, (Hash(tick, 9) - 0.5f) * 0.09f), 0.01f);
                for (int i = 0; i < 6; i++)
                {
                    float a0 = i / 6f * Mathf.PI * 2f, a1 = (i + 2) / 6f * Mathf.PI * 2f;
                    alpha += Line(p, new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * 0.68f, new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * 0.68f, 0.009f) * 0.7f;
                }
                return White(alpha);
            });
            Draw("bolt", 128, p =>
            {
                var points = new[] { new Vector2(0.05f, 0.95f), new Vector2(-0.22f, 0.45f), new Vector2(0.14f, 0.3f), new Vector2(-0.16f, -0.18f),
                    new Vector2(0.2f, -0.34f), new Vector2(-0.06f, -0.95f) };
                float core = 0f, halo = 0f;
                for (int i = 0; i + 1 < points.Length; i++)
                {
                    core = Mathf.Max(core, Line(p, points[i], points[i + 1], 0.045f));
                    halo = Mathf.Max(halo, Line(p, points[i], points[i + 1], 0.14f) * 0.35f);
                }
                return White(core + halo);
            });
            Draw("knife", 128, p =>
            {
                // Point to the right.
                var blade = new[] { new Vector2(0.96f, 0f), new Vector2(0.45f, 0.17f), new Vector2(-0.18f, 0.14f), new Vector2(-0.18f, -0.12f), new Vector2(0.5f, -0.13f) };
                var guard = new[] { new Vector2(-0.18f, 0.28f), new Vector2(-0.06f, 0.28f), new Vector2(-0.06f, -0.28f), new Vector2(-0.18f, -0.28f) };
                var grip = new[] { new Vector2(-0.18f, 0.09f), new Vector2(-0.78f, 0.09f), new Vector2(-0.78f, -0.09f), new Vector2(-0.18f, -0.09f) };
                float b = Inside(p, blade), g = Inside(p, guard), h = Inside(p, grip);
                float inside = Mathf.Max(b, Mathf.Max(g, h));
                float value = b >= g && b >= h ? (p.y > 0.01f ? 1f : 0.7f) : g >= h ? 0.55f : 0.34f;
                return Shade(inside < 0.028f ? 0.1f : value, Soft(0f, -inside, 0.03f));
            });
            Draw("hammer", 256, p =>
            {
                // A war hammer, head down: two flared striking faces, a waist, a long haft and a round pommel.
                var head = new[] { new Vector2(-0.78f, -0.84f), new Vector2(-0.5f, -0.76f), new Vector2(0.5f, -0.76f), new Vector2(0.78f, -0.84f),
                    new Vector2(0.78f, -0.28f), new Vector2(0.5f, -0.36f), new Vector2(0.17f, -0.3f), new Vector2(-0.17f, -0.3f),
                    new Vector2(-0.5f, -0.36f), new Vector2(-0.78f, -0.28f) };
                var haft = new[] { new Vector2(-0.065f, -0.32f), new Vector2(0.065f, -0.32f), new Vector2(0.065f, 0.76f), new Vector2(-0.065f, 0.76f) };
                float h = Inside(p, head), s = Inside(p, haft);
                float pommel = 0.13f - (p - new Vector2(0f, 0.82f)).magnitude;
                float inside = Mathf.Max(h, Mathf.Max(s, pommel));
                float value = Mathf.Clamp01(0.7f - p.x * 0.24f + (h > s ? (p.y + 0.56f) * 0.45f : 0.05f));
                // a sun cut into the middle of the head, and bound faces
                float sun = (p - new Vector2(0f, -0.55f)).magnitude;
                if (h > 0f && (Mathf.Abs(sun - 0.13f) < 0.022f || sun < 0.055f)) value = 1f;
                if (h > 0f && Mathf.Abs(Mathf.Abs(p.x) - 0.56f) < 0.028f) value *= 0.5f;
                if (h <= 0f && s > 0f && Mathf.Repeat(p.y * 11f - p.x * 4f, 1f) < 0.3f) value *= 0.6f;
                float body = Soft(0f, -inside, 0.02f);
                float aura = Mathf.Exp(-Mathf.Max(0f, -inside) * 34f) * 0.35f;
                return Shade(inside < 0.022f && inside > 0f ? 0.42f : body > 0.5f ? value : 1f, Mathf.Max(body, aura));
            });
            Draw("skull", 128, p =>
            {
                float crown = 0.58f - new Vector2(p.x, (p.y - 0.18f) * 1.1f).magnitude;
                var jaw = new[] { new Vector2(-0.3f, -0.18f), new Vector2(0.3f, -0.18f), new Vector2(0.22f, -0.7f), new Vector2(-0.22f, -0.7f) };
                float inside = Mathf.Max(crown, Inside(p, jaw));
                float eyes = Mathf.Max(0.17f - (p - new Vector2(-0.22f, 0.08f)).magnitude, 0.17f - (p - new Vector2(0.22f, 0.08f)).magnitude);
                float nose = Inside(p, new[] { new Vector2(0f, -0.04f), new Vector2(0.09f, -0.24f), new Vector2(-0.09f, -0.24f) });
                float teeth = p.y < -0.44f && Mathf.Abs(Mathf.Repeat(p.x + 0.055f, 0.11f) - 0.055f) < 0.014f ? 1f : 0f;
                float hole = Mathf.Max(Soft(0f, -Mathf.Max(eyes, nose), 0.03f), teeth);
                return White(Soft(0f, -inside, 0.03f) * (1f - hole));
            });
            Draw("beam", 64, p => White(Mathf.Exp(-Mathf.Pow(p.y / 0.4f, 2f)) * 0.7f + Mathf.Exp(-Mathf.Pow(p.y / 0.12f, 2f))));
            Draw("shaft", 128, p =>
            {
                // A column of light, brightest at its foot.
                float across = Mathf.Exp(-Mathf.Pow(p.x / 0.42f, 2f));
                float streak = 0.7f + 0.3f * Noise(p.x * 14f, 0.5f);
                return White(across * streak * Mathf.Clamp01((1f - p.y) * 0.62f) * Mathf.Clamp01((p.y + 1f) * 8f));
            });

            AssetDatabase.Refresh();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Folder.TrimEnd('/') }))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (importer.alphaIsTransparency && importer.wrapMode == TextureWrapMode.Clamp) continue;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
        }
    }
}
