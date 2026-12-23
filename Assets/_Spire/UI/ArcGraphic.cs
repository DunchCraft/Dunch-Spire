using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>Curved arrows: enemy intents, and the line from a dragged card to its target.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArcGraphic : Graphic
    {
        public struct Arc
        {
            public Vector2 From, To;
            public Color Colour;
            public float Width;
            public bool Dashed;
        }

        public readonly List<Arc> Arcs = new List<Arc>();

        public static Vector2 Control(Vector2 a, Vector2 b) => new Vector2((a.x + b.x) / 2f, Mathf.Max(a.y, b.y) + 100f);

        private static Vector2 At(Vector2 a, Vector2 c, Vector2 b, float t) => (1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b;

        private void Update()
        {
            if (Arcs.Count > 0) SetVerticesDirty();   // the dashes march
        }

        public void Redraw() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var centre = rectTransform.rect.center;
            foreach (var arc in Arcs)
            {
                var c = Control(arc.From, arc.To);
                const int steps = 48;
                float run = -Time.unscaledTime * 40f;
                var last = arc.From;
                for (int i = 1; i <= steps; i++)
                {
                    var p = At(arc.From, c, arc.To, i / (float)steps);
                    float length = Vector2.Distance(last, p);
                    bool gap = arc.Dashed && Mathf.Repeat(run, 28f) > 17f;
                    run += length;
                    if (!gap && i < steps)
                    {
                        float fade = Mathf.Lerp(0.35f, 1f, i / (float)steps);
                        Segment(vh, last + centre, p + centre, arc.Width, arc.Colour, fade);
                    }
                    last = p;
                }
                var dir = (arc.To - At(arc.From, c, arc.To, 0.94f)).normalized;
                var side = new Vector2(-dir.y, dir.x);
                float head = arc.Width * 2.6f;
                Triangle(vh, arc.To + centre, arc.To - dir * head * 1.5f + side * head * 0.8f + centre,
                         arc.To - dir * head * 1.5f - side * head * 0.8f + centre, arc.Colour);
            }
        }

        private static void Segment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color colour, float fade)
        {
            var d = (b - a).normalized;
            var n = new Vector2(-d.y, d.x) * (width / 2f);
            var c = colour;
            c.a *= fade;
            int at = vh.currentVertCount;
            vh.AddVert(a + n, c, Vector2.zero);
            vh.AddVert(b + n, c, Vector2.zero);
            vh.AddVert(b - n, c, Vector2.zero);
            vh.AddVert(a - n, c, Vector2.zero);
            vh.AddTriangle(at, at + 1, at + 2);
            vh.AddTriangle(at, at + 2, at + 3);
        }

        private static void Triangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color colour)
        {
            int at = vh.currentVertCount;
            vh.AddVert(a, colour, Vector2.zero);
            vh.AddVert(b, colour, Vector2.zero);
            vh.AddVert(c, colour, Vector2.zero);
            vh.AddTriangle(at, at + 1, at + 2);
        }
    }
}
