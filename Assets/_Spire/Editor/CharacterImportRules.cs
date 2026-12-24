using System;
using UnityEditor;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>Import settings for the character art: the forge's reliefs and the remade 3D models.</summary>
    public sealed class CharacterImportRules : AssetPostprocessor
    {
        private const string Root = "Assets/_Spire/Art/Characters/";
        public const string Remade = "Assets/_Spire/Art/Characters3D/";

        public override uint GetVersion() => 2;

        private bool Ours => assetPath.StartsWith(Root, StringComparison.Ordinal)
                             || assetPath.StartsWith(Remade, StringComparison.Ordinal);

        private void OnPreprocessTexture()
        {
            if (!Ours) return;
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

            // Texture budget for a remade character: it stands a few hundred pixels tall in a fight, so 1024 for the body
            // and 512 for each piece of gear. The files keep their full size; this is what goes into the build.
            if (assetPath.StartsWith(Remade, StringComparison.Ordinal))
                t.maxTextureSize = assetPath.Contains("_Weapon_") || assetPath.Contains("_Shield_")
                                   || assetPath.Contains("_Book_") || assetPath.Contains("_Offhand_") ? 512 : 1024;
        }

        private void OnPreprocessModel()
        {
            if (!Ours) return;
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

        /// <summary>
        /// With "bake axis conversion" on, Unity gives some bones a bind pose that does not match where they import (seen on
        /// the skirt bones: the Lantern Wraith's robe folded up into its chest). The bones themselves land where the FBX has
        /// them and the FBX is exported at rest, so a bind pose that disagrees with its bone is read back from the bone.
        /// </summary>
        private void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(Remade, StringComparison.Ordinal)) return;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var bones = skin.bones;
                var bind = skin.sharedMesh.bindposes;
                bool mended = false;
                for (int i = 0; i < bones.Length; i++)
                {
                    var rest = bones[i].worldToLocalMatrix * skin.transform.localToWorldMatrix;
                    if (Same(rest, bind[i])) continue;
                    bind[i] = rest;
                    mended = true;
                }
                if (mended) skin.sharedMesh.bindposes = bind;
            }
        }

        private static bool Same(Matrix4x4 a, Matrix4x4 b)
        {
            for (int k = 0; k < 16; k++)
                if (Mathf.Abs(a[k] - b[k]) > 0.01f) return false;
            return true;
        }
    }
}
