using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.U2D;

namespace Spire.View.Cards
{
    /// <summary>Everything a card is drawn from. Built by the menu "Spire/Build Card Assets".</summary>
    public sealed class CardLibrary : ScriptableObject
    {
        /// <summary>One painted layer. Place is in fractions of the card from its top left corner.</summary>
        [Serializable]
        public struct Piece
        {
            public string Name;
            public Rect Place;       // pips and sockets: where the first of the five sits
            public Material Material;
        }

        public Piece[] Pieces;
        public Rect ArtWindow, NameBox, TextBox, TagTextBox, CostNumberBox, PipNumberBox;
        public float[] PipCentres;   // heights of the five resource slots
        public float[] RuneCentres;  // the Death Knight frame's six
        public Material ArtMaterial, BackingMaterial, RingMaterial, FiligreeMaterial;
        public TMP_FontAsset TitleFont, BodyFont;
        public Material TitleMaterial, BodyMaterial;

        [NonSerialized] private Dictionary<string, Piece> byName;
        [NonSerialized] private Dictionary<string, Sprite> art;
        [NonSerialized] private Dictionary<string, SpriteAtlas> atlases;
        [NonSerialized] private Mesh quad;

        public bool TryGet(string name, out Piece piece)
        {
            if (byName == null)
            {
                byName = new Dictionary<string, Piece>(StringComparer.Ordinal);
                foreach (var p in Pieces) byName[p.Name] = p;
            }
            return byName.TryGetValue(name, out piece);
        }

        public Piece Get(string name) =>
            TryGet(name, out var p) ? p : throw new KeyNotFoundException("no card piece called " + name);

        /// <summary>The picture of a card face. The atlas of a class is loaded the first time one of its cards is shown.</summary>
        public Sprite Illustration(string stem, string cls)
        {
            art ??= new Dictionary<string, Sprite>(StringComparer.Ordinal);
            atlases ??= new Dictionary<string, SpriteAtlas>(StringComparer.Ordinal);
            if (art.TryGetValue(stem, out var sprite) && sprite != null) return sprite;
            if (!atlases.TryGetValue(cls, out var atlas) || atlas == null) atlases[cls] = atlas = Resources.Load<SpriteAtlas>("CardArt/" + cls);
            sprite = atlas != null ? atlas.GetSprite(stem) : null;
            if (sprite != null) art[stem] = sprite;
            return sprite;
        }

        /// <summary>A unit square facing the camera (down local -Z), shared by the layers.</summary>
        public Mesh Quad
        {
            get
            {
                if (quad != null) return quad;
                quad = new Mesh { name = "CardQuad", hideFlags = HideFlags.DontSave };
                quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                quad.triangles = new[] { 0, 3, 2, 0, 2, 1 };
                quad.RecalculateBounds();
                return quad;
            }
        }
    }
}
