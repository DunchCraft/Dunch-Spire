using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Spire.Data;
using Spire.View;
using UnityEditor;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>
    /// Builds, from the forge's catalog, everything a character needs in Unity: materials, a prefab, every clip and a
    /// definition that ties them together. Safe to run again at any time.
    /// </summary>
    public static class SpireAnimatorBuilder
    {
        private const string Art = "Assets/_Spire/Art/";
        private const string Characters = Art + "Characters/";
        private const string Remade = Art + "Characters3D/";
        public const string Definitions = Art + "Definitions/";
        private const string Prefabs = Art + "Prefabs/";
        private const string Materials = Art + "Materials/";
        public const string LibraryPath = Definitions + "CharacterLibrary.asset";

        [Serializable] internal sealed class Catalog { public Entry[] characters; }
        [Serializable] internal sealed class Entry
        {
            public string key, name, kind, group, model, source;
            public Textures textures;
            public string[] materials, attack;
            public float height, scale;
        }
        [Serializable] internal sealed class Textures { public string albedo, normal, mask, emission; }

        internal static Entry[] ReadCatalog() =>
            JsonUtility.FromJson<Catalog>(File.ReadAllText(Characters + "character-catalog.json")).characters;

        [Serializable] internal sealed class RemakeList { public Remake[] characters; }
        /// <summary>A 3D model that stands in for a painted relief under the same key, on the same bone names.</summary>
        [Serializable] internal sealed class Remake
        {
            public string key, model;
            public bool live;               // false: the game keeps the relief
            public float yaw;               // degrees turned from side-on toward the camera
            public Textures[] parts;        // one per sub-mesh
        }

        private static Dictionary<string, Remake> ReadRemakes()
        {
            string path = Remade + "remake-catalog.json";
            var found = File.Exists(path)
                ? JsonUtility.FromJson<RemakeList>(File.ReadAllText(path)).characters
                : Array.Empty<Remake>();
            return found.ToDictionary(r => r.key, StringComparer.Ordinal);
        }

        private static Remake Live(Dictionary<string, Remake> remakes, string key) =>
            remakes.TryGetValue(key, out var r) && r.live ? r : null;

        /// <summary>Rebuilds only the characters on the remake list, live or not, leaving every other one untouched.</summary>
        [MenuItem("Spire/Build Remade Characters")]
        public static void BuildRemakes()
        {
            AssetDatabase.Refresh();
            // again from the files, so that a change to the import rules (the texture budget) takes effect
            AssetDatabase.ImportAsset(CharacterImportRules.Remade.TrimEnd('/'),
                                      ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            var remakes = ReadRemakes();
            var built = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            var entries = ReadCatalog();
            // Pets come last, as in BuildAll. One whose painting's owner is not on the list borrows what is on disk.
            foreach (var e in entries.Where(x => remakes.ContainsKey(x.key)).OrderBy(x => x.group == "Pets" ? 1 : 0))
            {
                if (e.group == "Pets" && !built.ContainsKey(e.source))
                    built[e.source] = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(Definitions + e.source + ".asset");
                var remake = Live(remakes, e.key);
                var prefab = Prefab(e, remake);
                var def = Definition(e, prefab, built);
                built[e.key] = def;
                Link(prefab, def, remake);
                Debug.Log($"SPIRE rebuilt {e.key} as {(remake != null ? "3D model" : "relief")} with {def.clips.Length} clips");
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Spire/Build Characters and Animations")]
        public static void BuildAll()
        {
            foreach (var dir in new[] { Definitions, Prefabs, Materials })
                Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();

            var entries = ReadCatalog();
            var remakes = ReadRemakes();
            var built = new Dictionary<string, CharacterDefinition>(StringComparer.Ordinal);
            int clips = 0;
            // Pets come last: they borrow the clips of the painting they share.
            foreach (var e in entries.OrderBy(x => x.group == "Pets" ? 1 : 0))
            {
                var remake = Live(remakes, e.key);
                var prefab = Prefab(e, remake);
                var def = Definition(e, prefab, built);
                built[e.key] = def;
                if (e.group != "Pets") clips += def.clips.Length;
                Link(prefab, def, remake);
            }

            var library = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<CharacterLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }
            library.characters = entries.Select(e => built[e.key]).ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log($"SPIRE built {built.Count} characters and {clips} clips");
        }

        // ------------------------------------------------------------ materials

        private static Texture2D Tex(string relative) => AssetDatabase.LoadAssetAtPath<Texture2D>(Characters + relative);

        private static Material Save(Material m, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(m, path);
                return m;
            }
            existing.shader = m.shader;
            existing.CopyPropertiesFromMaterial(m);
            existing.shaderKeywords = m.shaderKeywords;
            existing.renderQueue = m.renderQueue;
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(m);
            return existing;
        }

        private static Material Body(Entry e, bool cutout)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = e.key + "_Body" };
            m.SetTexture("_BaseMap", Tex(e.textures.albedo));
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", Tex(e.textures.normal));
            m.EnableKeyword("_NORMALMAP");
            // The mask map follows URP's packing: metallic in red, occlusion in green, smoothness in alpha.
            m.SetTexture("_MetallicGlossMap", Tex(e.textures.mask));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f);
            m.SetTexture("_OcclusionMap", Tex(e.textures.mask));
            m.EnableKeyword("_OCCLUSIONMAP");
            m.SetFloat("_OcclusionStrength", 0.55f);
            m.SetTexture("_EmissionMap", Tex(e.textures.emission));
            m.SetColor("_EmissionColor", new Color(2.0f, 2.0f, 2.0f, 1f));
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            if (cutout)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.45f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                m.SetFloat("_Cull", 0f);          // a spin shows the back of the relief
                m.doubleSidedGI = true;
            }
            return Save(m, Materials + e.key + "_Body.mat");
        }

        private static Material Wisps(Entry e)
        {
            var m = new Material(Shader.Find("Spire/VFX/Particle")) { name = e.key + "_Fx" };
            m.SetTexture("_MainTex", Tex(e.textures.emission));
            m.SetColor("_Tint", new Color(1.35f, 1.35f, 1.35f, 1f));
            m.SetFloat("_VertexColour", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            return Save(m, Materials + e.key + "_Fx.mat");
        }

        // ------------------------------------------------------------ prefabs

        /// <summary>The generator's own colour, bumps and metal, with nothing added: the look picked for the remake.</summary>
        private static Material Modelled(Entry e, Textures t, int part)
        {
            Texture2D Load(string relative) => AssetDatabase.LoadAssetAtPath<Texture2D>(Remade + relative);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = $"{e.key}_3D{part}" };
            m.SetTexture("_BaseMap", Load(t.albedo));
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", Load(t.normal));
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", Load(t.mask));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f);
            return Save(m, Materials + m.name + ".mat");
        }

        private static GameObject Prefab(Entry e, Remake remake)
        {
            string path = remake != null ? Remade + remake.model : Characters + e.model;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null) throw new InvalidOperationException(e.key + ": no model at " + path);
            var root = new GameObject("Actor_" + e.key);
            try
            {
                var animator = root.AddComponent<Animator>();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var actor = root.AddComponent<SpireActor>();

                var body = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                body.name = "Model";
                if (e.group == "Pets")
                {
                    // Pets fight beside the heroes, so the enemy they borrow faces right: a relief is mirrored, and a
                    // 3D model is turned round, clips and all.
                    body.transform.localScale = new Vector3(remake != null ? e.scale : -e.scale, e.scale, e.scale);
                    if (remake != null) body.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * body.transform.localRotation;
                }

                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
                if (remake != null)
                {
                    skin.sharedMaterials = remake.parts.Select((t, i) => Modelled(e, t, i)).ToArray();
                }
                else
                {
                    var mats = new List<Material> { Body(e, e.group != "Totems") };
                    if (skin.sharedMesh.subMeshCount > 1) mats.Add(Wisps(e));
                    skin.sharedMaterials = mats.ToArray();
                }
                skin.updateWhenOffscreen = true;     // bones swing well outside the rest bounds
                actor.skin = skin;

                return PrefabUtility.SaveAsPrefabAsset(root, Prefabs + e.key + ".prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Link(GameObject prefab, CharacterDefinition def, Remake remake)
        {
            var actor = prefab.GetComponent<SpireActor>();
            actor.definition = def;
            if (remake != null)
            {
                // The clips were baked with the figure side-on, as the recipes expect. No clip moves this bone, so it
                // can now turn the finished body to its 3/4 view.
                var facing = prefab.GetComponentsInChildren<Transform>(true).First(t => t.name == "Facing");
                facing.rotation = Quaternion.AngleAxis(remake.yaw, Vector3.up) * facing.rotation;
            }
            EditorUtility.SetDirty(prefab);
            PrefabUtility.SavePrefabAsset(prefab);
        }

        // ------------------------------------------------------------ clips and definitions

        private static int FacingOf(Entry e) => e.group == "Heroes" || e.group == "Totems" || e.group == "Pets" ? 1 : -1;

        private static CharacterDefinition Definition(Entry e, GameObject prefab, Dictionary<string, CharacterDefinition> built)
        {
            string path = Definitions + e.key + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<CharacterDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }
            foreach (var old in AssetDatabase.LoadAllAssetsAtPath(path))
                if (old is AnimationClip) UnityEngine.Object.DestroyImmediate(old, true);

            def.key = e.key;
            def.displayName = e.name;
            def.group = e.group;
            def.height = e.height;
            def.facing = FacingOf(e);
            def.prefab = prefab;

            if (e.group == "Pets")
            {
                def.clips = built[e.source].clips;
            }
            else
            {
                var clips = Clips(e, prefab).ToArray();
                foreach (var clip in clips) AssetDatabase.AddObjectToAsset(clip, def);
                def.clips = clips;
            }
            EditorUtility.SetDirty(def);
            return def;
        }

        internal static RigModel Rig(Entry e, Transform actor) =>
            RigModel.Read(actor, e.key, e.group, e.height, FacingOf(e), e.attack);

        private static IEnumerable<AnimationClip> Clips(Entry e, GameObject prefab)
        {
            var go = (GameObject)UnityEngine.Object.Instantiate(prefab);
            try
            {
                var rig = Rig(e, go.transform);
                if (rig.TwoHanded) Debug.Log("SPIRE two-handed: " + e.key);
                if (e.group == "Totems")
                {
                    foreach (var c in TotemClips.Bake(rig)) yield return c;
                    yield break;
                }
                yield return Baker.Bake(rig, Recipes.Idle(rig));
                if (e.group == "NPCs")
                {
                    yield return Baker.Bake(rig, Recipes.GestureOffer());
                    yield return Baker.Bake(rig, Recipes.GestureNod());
                    yield break;
                }
                if (e.group == "Heroes")
                {
                    foreach (AnimVerb verb in Enum.GetValues(typeof(AnimVerb))) yield return Baker.Bake(rig, Recipes.Verb(verb));
                    foreach (var stance in ActionClips.StancesFor(e.key))
                    {
                        yield return Baker.Bake(rig, Recipes.StanceIdle(rig, stance));
                        yield return Baker.Bake(rig, Recipes.StanceEnter(rig, stance));
                    }
                }
                else
                {
                    foreach (var kind in ActionClips.IntentKinds) yield return Baker.Bake(rig, Recipes.Move(kind));
                    yield return Baker.Bake(rig, Recipes.ChargeUnleash());
                    yield return Baker.Bake(rig, Recipes.ChargeInterrupted());
                    yield return Baker.Bake(rig, Recipes.Enrage());
                }
                yield return Baker.Bake(rig, Recipes.HitStagger(rig));
                yield return Baker.Bake(rig, Recipes.StunLoop(rig));
                yield return Baker.Bake(rig, Recipes.Death(rig));
                yield return Baker.Bake(rig, Recipes.ReviveClip(rig));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
