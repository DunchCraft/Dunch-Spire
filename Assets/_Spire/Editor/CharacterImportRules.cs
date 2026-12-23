using System;
using UnityEditor;

namespace Spire.EditorTools
{
    /// <summary>Import settings for everything the Blender forge writes under Art/Characters.</summary>
    public sealed class CharacterImportRules : AssetPostprocessor
    {
        private const string Root = "Assets/_Spire/Art/Characters/";

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal)) return;
            var t = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_Normal.png", StringComparison.Ordinal);
            bool mask = assetPath.EndsWith("_MaskMap.png", StringComparison.Ordinal);

            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.sRGBTexture = !normal && !mask;
            // Alpha is data here: cut-out in the albedo, smoothness in the mask, glow coverage in the emission.
            t.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            t.alphaIsTransparency = assetPath.EndsWith("_Albedo.png", StringComparison.Ordinal);
            t.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            t.mipmapEnabled = true;
            t.maxTextureSize = 2048;
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal)) return;
            var m = (ModelImporter)assetImporter;
            m.materialImportMode = ModelImporterMaterialImportMode.None; // materials are built from the catalog
            m.animationType = ModelImporterAnimationType.Generic;
            m.importAnimation = false;
            m.bakeAxisConversion = true;
            m.importCameras = false;
            m.importLights = false;
            m.optimizeGameObjects = false; // sockets must stay reachable as transforms
            m.isReadable = false;
        }
    }
}
