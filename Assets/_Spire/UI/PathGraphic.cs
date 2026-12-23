using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>Straight lines, solid or dashed: the paths between the rooms on the map.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PathGraphic : MaskableGraphic
    {
        public struct Line
        {
            public Vector2 From, To;   // from this rect's pivot
            public Color Colour;
            public float Width, Dash, Gap;   // Dash 0: solid
        }

        public readonly List<Line> Lines = new List<Line>();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var line in Lines)
            {
                float length = Vector2.Distance(line.From, line.To);
                if (length < 0.01f) continue;
                var along = (line.To - line.From) / length;
                var side = new Vector2(-along.y, along.x) * (line.Width / 2f);
                float step = line.Dash > 0 ? line.Dash + line.Gap : length;
                for (float from = 0; from < length; from += step)
                {
                    var a = line.From + along * from;
                    var b = line.From + along * Mathf.Min(length, from + (line.Dash > 0 ? line.Dash : length));
                    int at = vh.currentVertCount;
                    vh.AddVert(a + side, line.Colour, Vector2.zero);
                    vh.AddVert(b + side, line.Colour, Vector2.zero);
                    vh.AddVert(b - side, line.Colour, Vector2.zero);
                    vh.AddVert(a - side, line.Colour, Vector2.zero);
                    vh.AddTriangle(at, at + 1, at + 2);
                    vh.AddTriangle(at, at + 2, at + 3);
                }
            }
        }
    }
}
