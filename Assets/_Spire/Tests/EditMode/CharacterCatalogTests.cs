using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using UnityEditor;
using UnityEngine;

namespace Spire.Tests
{
    /// <summary>Every character in the forge's catalog must arrive in Unity whole.</summary>
    public sealed class CharacterCatalogTests
    {
        private const string Root = "Assets/_Spire/Art/Characters/";

        [Serializable] private sealed class Catalog { public Entry[] characters; }
        [Serializable] private sealed class Entry
        {
            public string key, kind, group, model;
            public Textures textures;
            public string[] materials;
            public float height, scale;
            public Bone[] bones;
        }
        [Serializable] private sealed class Textures { public string albedo, normal, mask, emission; }
        [Serializable] private sealed class Bone { public string name, parent; }

        private Entry[] _entries;

        private Entry[] Entries => _entries ??=
            JsonUtility.FromJson<Catalog>(File.ReadAllText(Root + "character-catalog.json")).characters;

        private Dictionary<string, Entry> ByKey => Entries.ToDictionary(e => e.key, StringComparer.Ordinal);

        [Test]
        public void HoldsEveryPaintingTotemAndPet()
        {
            Assert.AreEqual(59, Entries.Count(e => e.kind == "painted-relief"));
            Assert.AreEqual(10, Entries.Count(e => e.group == "Totems"));
            Assert.AreEqual(7, Entries.Count(e => e.group == "Pets"));
            var keys = ByKey;
            var wanted = new List<string>();
            wanted.AddRange(SpireCatalog.Totems.All.Select(t => "totem_" + t.Id));
            wanted.AddRange(SpireCatalog.Demons.All.Select(d => "pet_" + d.Id));
            wanted.AddRange(SpireCatalog.Demons.All.Select(d => d.ArtKey));
            wanted.AddRange(SpireCatalog.Enemies.All.Select(e => e.ArtKey));
            wanted.AddRange(SpireCatalog.Events.All.Select(e => e.ArtKey));
            wanted.AddRange(SpireCatalog.Classes.All.Select(c => "hs_" + c.Id));
            var missing = wanted.Where(k => !string.IsNullOrEmpty(k) && !keys.ContainsKey(k)).Distinct().ToList();
            Assert.IsEmpty(missing, "not in the catalog: " + string.Join(", ", missing));
        }

        [Test]
        public void TexturesImportWithTheRightSettings()
        {
            var bad = new List<string>();
            foreach (var e in Entries)
            {
                Check(e.textures.albedo, TextureImporterType.Default, true);
                Check(e.textures.normal, TextureImporterType.NormalMap, false);
                Check(e.textures.mask, TextureImporterType.Default, false);
                Check(e.textures.emission, TextureImporterType.Default, true);

                void Check(string rel, TextureImporterType type, bool srgb)
                {
                    var t = AssetImporter.GetAtPath(Root + rel) as TextureImporter;
                    if (t == null || AssetDatabase.LoadAssetAtPath<Texture2D>(Root + rel) == null) bad.Add(e.key + ": no " + rel);
                    else if (t.textureType != type || t.sRGBTexture != srgb) bad.Add(e.key + ": wrong settings on " + rel);
                }
            }
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(20)));
        }

        [Test]
        public void ModelsImportSkinnedWithEverySocket()
        {
            var bad = new List<string>();
            foreach (var e in Entries)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + e.model);
                if (prefab == null) { bad.Add(e.key + ": model did not import"); continue; }
                var go = UnityEngine.Object.Instantiate(prefab);
                var baked = new Mesh();
                try
                {
                    var names = new HashSet<string>(go.GetComponentsInChildren<Transform>(true).Select(t => t.name), StringComparer.Ordinal);
                    var lost = e.bones.Select(b => b.name).Where(n => !names.Contains(n)).ToList();
                    if (lost.Count > 0) bad.Add(e.key + ": bones missing " + string.Join(",", lost));

                    var skins = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (skins.Length != 1) { bad.Add(e.key + ": " + skins.Length + " skinned meshes"); continue; }
                    var skin = skins[0];
                    if (skin.sharedMesh.boneWeights.Length != skin.sharedMesh.vertexCount) bad.Add(e.key + ": not fully weighted");
                    if (skin.sharedMesh.subMeshCount != e.materials.Length)
                        bad.Add(e.key + ": " + skin.sharedMesh.subMeshCount + " sub-meshes, catalog lists " + e.materials.Length);

                    skin.BakeMesh(baked, true);
                    var m = skin.transform.localToWorldMatrix;
                    var v = baked.vertices.Select(p => m.MultiplyPoint3x4(p)).ToArray();
                    var box = new Bounds(v[0], Vector3.zero);
                    foreach (var p in v) box.Encapsulate(p);

                    // height runs from the ground to the top of the head: horns, weapons and wings may reach higher, and
                    // flyers hover. A pet shares its source's mesh and is scaled by the game.
                    float scale = e.group == "Pets" ? e.scale : 1f;
                    float top = box.max.y * scale, bottom = box.min.y * scale;
                    if (top < e.height * 0.85f || top > e.height * 1.35f) bad.Add($"{e.key}: reaches {top:F2} m, height {e.height:F2}");
                    if (bottom < -e.height * 0.1f || bottom > e.height * 0.3f) bad.Add($"{e.key}: lowest point at {bottom:F2} m");

                    // Not mirrored: the Warrior's shield is painted on the right of the canvas.
                    if (e.key == "hs_warrior" && go.GetComponentsInChildren<Transform>(true).First(t => t.name == "Shield_L").position.x <= 0f)
                        bad.Add(e.key + ": mirrored");

                    if (e.group != "Totems")
                    {
                        // The painted side must face -Z, toward Unity's default camera.
                        var tri = baked.GetTriangles(0);
                        var facing = Vector3.zero;
                        for (int i = 0; i < tri.Length; i += 3)
                            facing += Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]);
                        if (facing.normalized.z > -0.7f) bad.Add($"{e.key}: faces {facing.normalized}");
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(baked);
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(40)));
        }
    }
}
