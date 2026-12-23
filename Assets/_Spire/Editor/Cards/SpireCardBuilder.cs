using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Spire.Data;
using Spire.View.Cards;
using TMPro;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.U2D;

namespace Spire.EditorTools.Cards
{
    /// <summary>
    /// Makes the card assets from what Tools/CardTextureForge wrote: fonts, a material per painted layer, one sprite
    /// atlas of illustrations per class, and the CardLibrary that the cards are drawn from.
    /// </summary>
    public static class SpireCardBuilder
    {
        public const string Root = "Assets/_Spire/Art/Cards";
        public const string LibraryPath = Root + "/CardLibrary.asset";
        private const string Textures = Root + "/Textures", Materials = Root + "/Materials", Fonts = Root + "/Fonts",
            Atlases = Root + "/Resources/CardArt", Illustrations = Root + "/Illustrations";

        [Serializable] private sealed class Box { public string name, slot; public float x, y, width, height; }
        [Serializable] private sealed class Layout { public Box[] slots; public float[] pipCentres, runeCentres; public Box[] pieces; }

        [MenuItem("Spire/Build Card Assets")]
        public static void BuildAll()
        {
            if (TMP_Settings.instance == null)
                throw new InvalidOperationException("Import Window > TextMeshPro > Import TMP Essential Resources first.");
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            Directory.CreateDirectory(Materials);
            Directory.CreateDirectory(Atlases);
            WriteRing();
            AssetDatabase.Refresh();

            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(Root + "/card_layout.json"));
            var slots = layout.slots.ToDictionary(s => s.name, s => new Rect(s.x, s.y, s.width, s.height));
            var shader = Shader.Find("Spire/Card");
            if (shader == null) throw new InvalidOperationException("The shader Spire/Card did not compile.");

            var library = AssetDatabase.LoadAssetAtPath<CardLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<CardLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            library.Pieces = layout.pieces.Select(p =>
            {
                var slot = slots[p.slot];
                var m = MaterialAt(p.name, shader);
                m.SetTexture("_MainTex", Texture(p.name + "_Albedo"));
                m.SetTexture("_NormalMap", Texture(p.name + "_Normal"));
                m.SetTexture("_MaskMap", Texture(p.name + "_MaskMap"));
                m.SetTexture("_EmissionMap", Texture(p.name + "_Emission"));
                m.SetFloat("_Lit", 1);
                EditorUtility.SetDirty(m);
                return new CardLibrary.Piece
                {
                    Name = p.name,
                    Place = new Rect(slot.x + p.x * slot.width, slot.y + p.y * slot.height, p.width * slot.width, p.height * slot.height),
                    Material = m,
                };
            }).ToArray();

            library.ArtWindow = slots["art"];
            library.NameBox = slots["name"];
            library.TextBox = slots["text"];
            library.TagTextBox = slots["tagText"];
            library.CostNumberBox = slots["costNumber"];
            library.PipNumberBox = slots["pipNumber"];
            library.PipCentres = layout.pipCentres;
            library.RuneCentres = layout.runeCentres;

            library.ArtMaterial = Flat(shader, "art", null, Color.white, 0);
            library.BackingMaterial = Flat(shader, "backing", null, new Color(0.085f, 0.068f, 0.05f, 1f), 0);
            library.RingMaterial = Flat(shader, "ring", Texture("ring"), Color.white, 0.6f);
            library.FiligreeMaterial = Flat(shader, "filigree", Texture("filigree"), Color.white, 0.8f);
            library.FiligreeMaterial.SetFloat("_Glow", 1.2f);

            var characters = CardCharacters();
            library.TitleFont = Font("Cinzel", characters);
            library.BodyFont = Font("Alegreya", characters);
            library.TitleMaterial = TextMaterial("title", library.TitleFont, 0.10f, true);
            library.BodyMaterial = TextMaterial("body", library.BodyFont, 0.06f, false);

            var classes = BuildAtlases();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log($"SPIRE built {library.Pieces.Length} card pieces and illustration atlases for {classes} classes");
        }

        private static Texture2D Texture(string name)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Textures}/{name}.png");
            return t != null ? t : throw new FileNotFoundException("card texture missing: " + name + " (run Tools/CardTextureForge)");
        }

        private static Material MaterialAt(string name, Shader shader)
        {
            string path = $"{Materials}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            return m;
        }

        private static Material Flat(Shader shader, string name, Texture2D texture, Color tint, float pulse)
        {
            var m = MaterialAt(name, shader);
            if (texture != null) m.SetTexture("_MainTex", texture);
            m.SetColor("_Tint", tint);
            m.SetFloat("_Lit", 0);
            m.SetFloat("_Pulse", pulse);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A soft ring, laid round a pearl whose price has changed.</summary>
        private static void WriteRing()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2((x + 0.5f) / n * 2 - 1, (y + 0.5f) / n * 2 - 1).magnitude;
                    float core = Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.045f, 2)), halo = 0.55f * Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.13f, 2));
                    byte a = (byte)(Mathf.Clamp01(core + halo) * Mathf.Clamp01((1 - r) * 12) * 255);
                    pixels[y * n + x] = new Color32(255, 255, 255, a);
                }
            t.SetPixels32(pixels);
            File.WriteAllBytes(Textures + "/ring.png", t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }

        /// <summary>Every character a card can show, so the fonts can be baked ahead of time.</summary>
        private static string CardCharacters()
        {
            var set = new SortedSet<char>();
            for (char c = ' '; c <= '~'; c++) set.Add(c);
            foreach (var card in SpireCatalog.Cards.All)
                foreach (var face in new[] { card.Face, card.Shadow })
                    if (face != null)
                        foreach (var c in face.Name + face.Text + face.TextUpgraded) set.Add(c);
            var s = new StringBuilder();
            foreach (var c in set) s.Append(c);
            return s.ToString();
        }

        private static TMP_FontAsset Font(string family, string characters)
        {
            string path = $"{Fonts}/{family} SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null && existing.HasCharacters(characters)) return existing;
            if (existing != null) AssetDatabase.DeleteAsset(path);      // this builder's own output

            var source = AssetDatabase.LoadAssetAtPath<Font>($"{Fonts}/{family}-Variable.ttf");
            if (source == null) throw new FileNotFoundException($"{family}-Variable.ttf is missing from {Fonts}");
            var asset = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
            asset.name = family + " SDF";
            if (!asset.TryAddCharacters(characters, out string missing))
                Debug.LogWarning($"SPIRE {family} has no glyph for: {missing}");
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            AssetDatabase.CreateAsset(asset, path);
            foreach (var texture in asset.atlasTextures)
            {
                texture.name = asset.name + " Atlas";
                AssetDatabase.AddObjectToAsset(texture, asset);
            }
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        private static Material TextMaterial(string name, TMP_FontAsset font, float weight, bool shadowed)
        {
            string path = $"{Materials}/text_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(font.material);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("TextMeshPro/Distance Field");
            m.CopyPropertiesFromMaterial(font.material);
            m.SetFloat(ShaderUtilities.ID_FaceDilate, weight);        // the variable fonts load at their lightest
            if (shadowed)
            {
                m.EnableKeyword("UNDERLAY_ON");
                m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0, 0, 0, 0.95f));
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.25f);
                m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.45f);
                m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.45f);
                m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.35f);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static int BuildAtlases()
        {
            var folders = AssetDatabase.GetSubFolders(Illustrations);
            foreach (var folder in folders)
            {
                string path = $"{Atlases}/{Path.GetFileName(folder)}.spriteatlasv2";
                if (!File.Exists(path))
                {
                    var atlas = new SpriteAtlasAsset();
                    atlas.Add(new[] { AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folder) });
                    SpriteAtlasAsset.Save(atlas, path);
                    AssetDatabase.ImportAsset(path);
                }
                var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(path);
                importer.includeInBuild = true;
                var packing = importer.packingSettings;
                packing.enableRotation = false;
                packing.enableTightPacking = false;
                packing.padding = 8;
                importer.packingSettings = packing;
                var texture = importer.textureSettings;
                texture.generateMipMaps = true;
                texture.filterMode = FilterMode.Trilinear;
                texture.sRGB = true;
                importer.textureSettings = texture;
                var platform = importer.GetPlatformSettings("DefaultTexturePlatform");
                platform.maxTextureSize = 4096;
                platform.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SetPlatformSettings(platform);
                importer.SaveAndReimport();
            }
            SpriteAtlasUtility.PackAllAtlases(EditorUserBuildSettings.activeBuildTarget);
            return folders.Length;
        }
    }
}
