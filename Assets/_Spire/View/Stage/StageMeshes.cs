using System.Collections.Generic;
using UnityEngine;

namespace Spire.View
{
    /// <summary>The carved stone pedestal and the stone it is cut from, made in code.</summary>
    public static class StageMeshes
    {
        private const int Sides = 56;

        /// <summary>
        /// A round slab of radius 1 whose top is at y = 0 and whose foot is at y = -1. Sub-mesh 0 is stone;
        /// sub-mesh 1 is the groove with the rune marks, which glows.
        /// </summary>
        public static Mesh Pedestal()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var stone = new List<int>();
            var glow = new List<int>();

            // (radius, height) rings from the middle of the top to the foot; every step gets its own vertices: hard edges
            var profile = new[]
            {
                new Vector2(0f, 0f), new Vector2(0.66f, 0f), new Vector2(0.69f, -0.16f), new Vector2(0.73f, 0f),
                new Vector2(0.93f, 0f), new Vector2(1f, -0.2f), new Vector2(1.03f, -1f)
            };
            for (int ring = 0; ring < profile.Length - 1; ring++)
            {
                Vector2 a = profile[ring], b = profile[ring + 1];
                for (int i = 0; i < Sides; i++)
                {
                    float t0 = i * Mathf.PI * 2 / Sides, t1 = (i + 1) * Mathf.PI * 2 / Sides;
                    int at = vertices.Count;
                    foreach (var (r, t) in new[] { (a, t0), (a, t1), (b, t1), (b, t0) })
                    {
                        var v = new Vector3(Mathf.Cos(t) * r.x, r.y, Mathf.Sin(t) * r.x);
                        vertices.Add(v);
                        uvs.Add(ring >= 5 ? new Vector2(t * 0.8f, v.y * 0.3f) : new Vector2(v.x, v.z) * 0.5f);
                    }
                    stone.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
                }
            }
            // rune marks: short glowing strokes set into the rim
            for (int i = 0; i < 24; i++)
            {
                float mid = i * Mathf.PI * 2 / 24, half = 0.018f + 0.012f * ((i * 5) % 3);
                float inner = 0.77f, outer = 0.89f - 0.03f * (i % 2);
                int at = vertices.Count;
                foreach (var (r, t) in new[] { (inner, mid - half), (inner, mid + half), (outer, mid + half * 0.6f), (outer, mid - half * 0.6f) })
                {
                    vertices.Add(new Vector3(Mathf.Cos(t) * r, 0.012f, Mathf.Sin(t) * r));
                    uvs.Add(Vector2.zero);
                }
                glow.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
            }

            var mesh = new Mesh { name = "Pedestal", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(stone, 0);
            mesh.SetTriangles(glow, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Speckled, cracked grey stone, light enough to take a tint.</summary>
        public static Texture2D Stone(int size = 256)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGB24, true) { name = "Stone", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    float n = Mathf.PerlinNoise(u * 7f, v * 7f) * 0.55f + Mathf.PerlinNoise(u * 23f + 5, v * 23f) * 0.3f + Mathf.PerlinNoise(u * 71f, v * 71f + 9) * 0.15f;
                    float crack = Mathf.Abs(Mathf.PerlinNoise(u * 5f + 40, v * 5f + 17) - 0.5f);
                    float tone = 0.55f + n * 0.55f - (crack < 0.012f ? 0.22f : 0f);
                    byte g = (byte)(Mathf.Clamp01(tone) * 255);
                    pixels[y * size + x] = new Color32(g, g, g, 255);
                }
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }
    }
}
