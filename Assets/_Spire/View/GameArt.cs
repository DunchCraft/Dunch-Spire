using System;
using Spire.View.Cards;
using UnityEngine;
using UnityEngine.Rendering;

namespace Spire.View
{
    /// <summary>Everything the game screens draw and play, gathered by the editor builder.</summary>
    public sealed class GameArt : ScriptableObject
    {
        [Serializable]
        public struct Arena
        {
            public string key;
            public Texture2D picture;
            public Color floor, accent;   // the painted floor's colour and its brightest glow
        }

        [Serializable] public struct Picture { public string key; public Texture2D texture; }
        [Serializable] public struct Sound { public string key; public AudioClip clip; }

        public Arena[] arenas = Array.Empty<Arena>();
        public Picture[] mapIcons = Array.Empty<Picture>();
        public Picture[] portraits = Array.Empty<Picture>();
        public Texture2D shopDesk, map, windowFrame;
        public AudioClip musicFight, musicBoss;
        public Sound[] sounds = Array.Empty<Sound>();
        public Font titleFont, bodyFont;
        // the screen fonts are made while the game runs and find these by name: naming them here puts them in the player
        public Shader[] textShaders = Array.Empty<Shader>();
        public Material arenaMaterial, pedestalMaterial, runeMaterial, emberMaterial;
        public CharacterLibrary characters;
        public VfxLibrary vfx;
        public CardLibrary cards;
        public VolumeProfile stageVolume;

        public bool TryArena(string key, out Arena arena)
        {
            foreach (var a in arenas)
                if (a.key == key) { arena = a; return true; }
            arena = default;
            return false;
        }

        public Texture2D MapIcon(string key) => Find(mapIcons, key);
        public Texture2D Portrait(string key) => Find(portraits, key);

        public AudioClip Clip(string key)
        {
            foreach (var s in sounds)
                if (s.key == key) return s.clip;
            return null;
        }

        private static Texture2D Find(Picture[] list, string key)
        {
            foreach (var p in list)
                if (p.key == key) return p.texture;
            return null;
        }
    }
}
