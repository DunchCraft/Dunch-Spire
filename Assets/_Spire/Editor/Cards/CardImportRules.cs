using UnityEditor;
using UnityEngine;

namespace Spire.EditorTools.Cards
{
    /// <summary>Import settings for the textures the card tools write.</summary>
    public sealed class CardImportRules : AssetPostprocessor
    {
        private const string Root = "Assets/_Spire/Art/Cards/";

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root)) return;
            var t = (TextureImporter)assetImporter;
            t.wrapMode = TextureWrapMode.Clamp;
            t.npotScale = TextureImporterNPOTScale.None;

            if (assetPath.StartsWith(Root + "Illustrations/"))
            {
                t.textureType = TextureImporterType.Sprite;
                t.spriteImportMode = SpriteImportMode.Single;
                t.mipmapEnabled = false;                 // the atlas makes its own
                t.maxTextureSize = 1024;
                var s = new TextureImporterSettings();
                t.ReadTextureSettings(s);
                s.spriteMeshType = SpriteMeshType.FullRect;
                s.spriteGenerateFallbackPhysicsOutline = false;
                t.SetTextureSettings(s);
                return;
            }

            t.maxTextureSize = 2048;
            t.mipmapEnabled = true;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
            if (assetPath.EndsWith("_Normal.png")) t.textureType = TextureImporterType.NormalMap;
            else
            {
                t.textureType = TextureImporterType.Default;
                t.sRGBTexture = !assetPath.EndsWith("_MaskMap.png");
                // the glow map's alpha is the foil band, not transparency: leave its colours alone
                t.alphaIsTransparency = assetPath.EndsWith("_Albedo.png") || assetPath.EndsWith("filigree.png") || assetPath.EndsWith("ring.png");
                t.alphaSource = TextureImporterAlphaSource.FromInput;
            }
        }
    }
}
