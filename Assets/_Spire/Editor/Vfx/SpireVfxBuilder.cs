using System;
using System.Collections.Generic;
using System.IO;
using Spire.Data;
using Spire.View;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Shape = UnityEngine.ParticleSystemShapeType;

namespace Spire.EditorTools
{
    /// <summary>Builds the effect materials, prefabs and library for all fifteen elements. Safe to run again.</summary>
    public static class SpireVfxBuilder
    {
        private const string Root = "Assets/_Spire/Art/VFX/";
        private const string Materials = Root + "Materials/";
        private const string Prefabs = Root + "Prefabs/";
        public const string LibraryPath = Root + "VfxLibrary.asset";

        private sealed class Style
        {
            public VfxElement Element;
            public Color Colour, Accent;
            public string Mote;                    // the sprite this element is made of
            public bool Solid;                     // drawn over the scene instead of added to it
            public float Gravity;
        }

        private static Style S(VfxElement e, Color colour, Color accent, string mote, float gravity = 0f, bool solid = false) =>
            new Style { Element = e, Colour = colour, Accent = accent, Mote = mote, Gravity = gravity, Solid = solid };

        private static Color Rgb(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);

        private static Style[] Styles() => new[]
        {
            S(VfxElement.Physical, Rgb(1f, 0.86f, 0.62f), Rgb(1f, 0.97f, 0.88f), "spark", 0.8f),
            S(VfxElement.Bleed, Rgb(0.78f, 0.03f, 0.05f), Rgb(0.45f, 0f, 0.02f), "drop", 1.4f, true),
            S(VfxElement.Blood, Rgb(1f, 0.07f, 0.2f), Rgb(0.55f, 0f, 0.12f), "drop", 0.6f),
            S(VfxElement.Fire, Rgb(1f, 0.42f, 0.06f), Rgb(1f, 0.8f, 0.22f), "flame", -0.35f),
            S(VfxElement.Frost, Rgb(0.45f, 0.82f, 1f), Rgb(0.86f, 0.97f, 1f), "shard", 0.9f),
            S(VfxElement.Frostfire, Rgb(0.4f, 0.6f, 1f), Rgb(1f, 0.5f, 0.14f), "flame", -0.2f),
            S(VfxElement.Arcane, Rgb(0.68f, 0.38f, 1f), Rgb(0.46f, 0.72f, 1f), "star"),
            S(VfxElement.Lightning, Rgb(0.55f, 0.78f, 1f), Rgb(1f, 1f, 0.82f), "bolt"),
            S(VfxElement.Earth, Rgb(0.66f, 0.5f, 0.32f), Rgb(0.82f, 0.68f, 0.46f), "rock", 1.8f, true),
            S(VfxElement.Poison, Rgb(0.46f, 0.92f, 0.16f), Rgb(0.2f, 0.56f, 0.06f), "bubble", -0.2f),
            S(VfxElement.Shadow, Rgb(0.56f, 0.2f, 0.86f), Rgb(0.16f, 0.03f, 0.26f), "smoke", -0.1f),
            S(VfxElement.Holy, Rgb(1f, 0.82f, 0.34f), Rgb(1f, 0.96f, 0.74f), "star", -0.2f),
            S(VfxElement.Fel, Rgb(0.34f, 1f, 0.16f), Rgb(0.78f, 1f, 0.3f), "flame", -0.35f),
            S(VfxElement.Chi, Rgb(0.22f, 1f, 0.7f), Rgb(0.76f, 1f, 0.9f), "ring"),
            S(VfxElement.Death, Rgb(0.62f, 0.86f, 0.72f), Rgb(0.28f, 0.4f, 0.36f), "skull", -0.25f, true),
        };

        [MenuItem("Spire/Build Combat Effects")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(Materials);
            Directory.CreateDirectory(Prefabs);
            VfxTextures.Build();

            var library = AssetDatabase.LoadAssetAtPath<VfxLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<VfxLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }
            var elements = new List<VfxLibrary.Element>();
            foreach (var s in Styles())
                elements.Add(new VfxLibrary.Element
                {
                    element = s.Element,
                    color = s.Colour,
                    cast = Cast(s),
                    projectile = Projectile(s),
                    impact = Impact(s),
                    falling = Falling(s),
                    curse = Curse(s),
                });
            library.elements = elements.ToArray();
            library.slashArc = SlashArc();
            library.knife = Knife();
            library.beam = Beam();
            library.shockwave = Shockwave();
            library.blockSparks = BlockSparks();
            library.summonCircle = SummonCircle();
            library.heal = Heal();
            library.buff = Buff();
            library.stun = Stun();
            library.death = DeathWisps();
            library.revive = ReviveLight();
            library.stoneShards = StoneShards();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log($"SPIRE built effects for {elements.Count} elements");
        }

        // ------------------------------------------------------------ materials

        private static Material Mat(string name, string texture, bool solid, Color tint, bool vertexColour, float pull = 0f)
        {
            string path = Materials + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            if (fresh) m = new Material(Shader.Find("Spire/VFX/Particle"));
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(VfxTextures.Folder + texture + ".png"));
            m.SetColor("_Tint", tint);
            m.SetFloat("_VertexColour", vertexColour ? 1f : 0f);
            m.SetFloat("_Pull", pull);
            m.SetFloat("_NoiseScale", 13f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(solid ? BlendMode.OneMinusSrcAlpha : BlendMode.One));
            if (fresh) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>For particles, whose colour comes from the system that emits them.</summary>
        private static Material Lit(string texture, bool solid = false) =>
            Mat((solid ? "solid_" : "add_") + texture, texture, solid, solid ? Color.white : Rgb(1.6f, 1.6f, 1.6f), true, 1.0f);

        /// <summary>For flat quads, which carry their own colour.</summary>
        private static Material Flat(string name, string texture, Color colour, float strength = 2.2f, bool solid = false) =>
            Mat("q_" + name, texture, solid, new Color(colour.r * strength, colour.g * strength, colour.b * strength, colour.a), false);

        // ------------------------------------------------------------ parts

        private static GameObject Prefab(string name, float life, Action<GameObject> fill)
        {
            var go = new GameObject(name);
            try
            {
                fill(go);
                if (life > 0f) go.AddComponent<VfxLife>().seconds = life;
                return PrefabUtility.SaveAsPrefabAsset(go, Prefabs + name + ".prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static GameObject Child(GameObject parent, string name, Vector3 at = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = at;
            return go;
        }

        private static Renderer Quad(GameObject parent, string name, Material material, Vector3 size, Vector3 at = default,
            Vector3 angles = default, int order = 1)
        {
            var go = Child(parent, name, at);
            go.transform.localEulerAngles = angles;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingOrder = order;
            return r;
        }

        private static void Animate(Renderer quad, float duration, float from, float to, float turn = 0f, float fadeFrom = 0.45f)
        {
            var q = quad.gameObject.AddComponent<VfxQuad>();
            q.duration = duration;
            q.startScale = from;
            q.endScale = to;
            q.turn = turn;
            q.fadeFrom = fadeFrom;
        }

        private static ParticleSystem Emit(GameObject parent, string name, Material material, Color colour,
            (float, float) life, (float, float) speed, (float, float) size,
            int burst = 0, float rate = 0f, float duration = 0.5f, float gravity = 0f,
            Shape shape = Shape.Sphere, float radius = 0.1f, float angle = 20f, float stretch = 0f,
            bool tumble = true, float grow = 0.35f, Vector3 at = default, Vector3 angles = default, int order = 2,
            float perUnit = 0f)
        {
            var go = Child(parent, name, at);
            go.transform.localEulerAngles = angles;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.Item1, life.Item2);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.Item1, speed.Item2);
            main.startSize = new ParticleSystem.MinMaxCurve(size.Item1, size.Item2);
            main.startColor = colour;
            main.startRotation = tumble ? new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f) : new ParticleSystem.MinMaxCurve(0f);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 200;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.rateOverTime = rate;
            emission.rateOverDistance = perUnit;
            if (burst > 0) emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burst) });
            else emission.SetBursts(Array.Empty<ParticleSystem.Burst>());

            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = shape;
            sh.radius = radius;
            sh.angle = angle;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var shrink = ps.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, grow));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingOrder = order;
            if (stretch > 0f)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.lengthScale = stretch;
                r.velocityScale = 0.04f;
            }
            return ps;
        }

        private static void Trail(GameObject parent, Color head, Color tail, float width, float time)
        {
            var go = Child(parent, "trail");
            var t = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = Lit("beam");
            t.time = time;
            t.widthCurve = AnimationCurve.Linear(0f, width, 1f, 0f);
            t.minVertexDistance = 0.04f;
            t.numCapVertices = 2;
            t.shadowCastingMode = ShadowCastingMode.Off;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(head, 0f), new GradientColorKey(tail, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            t.colorGradient = g;
        }

        private static Color A(Color c, float alpha) => new Color(c.r, c.g, c.b, alpha);

        // ------------------------------------------------------------ per element

        private static bool Smoky(VfxElement e) =>
            e == VfxElement.Fire || e == VfxElement.Shadow || e == VfxElement.Poison || e == VfxElement.Earth ||
            e == VfxElement.Death || e == VfxElement.Frost || e == VfxElement.Frostfire || e == VfxElement.Fel;

        private static GameObject Impact(Style s) => Prefab("impact_" + s.Element, 1.4f, go =>
        {
            Emit(go, "flash", Lit("glow"), A(s.Colour, 0.5f), (0.12f, 0.14f), (0f, 0f), (1.2f, 1.35f), burst: 1, radius: 0.01f, grow: 1.5f, order: 3);
            var ring = Quad(go, "ring", Flat("ring_" + s.Element, "ring", A(s.Colour, 0.6f), 1.25f), Vector3.one * 1.25f, order: 3);
            Animate(ring, 0.3f, 0.25f, 1.25f, 0f, 0.3f);
            bool streaks = s.Mote == "spark" || s.Mote == "drop";
            Emit(go, "core", Lit(s.Mote, s.Solid), s.Colour, (0.3f, 0.6f), (1.6f, 4.6f), s.Mote == "bolt" ? (0.6f, 1.1f) : (0.2f, 0.48f),
                burst: s.Mote == "ring" ? 6 : 18, gravity: s.Gravity, radius: 0.18f, tumble: !streaks, stretch: streaks ? 2.2f : 0f, order: 4);
            Emit(go, "sparks", Lit("spark"), s.Accent, (0.18f, 0.34f), (4f, 8.5f), (0.12f, 0.22f), burst: 12, radius: 0.1f,
                stretch: 3f, tumble: false, order: 4);
            if (Smoky(s.Element))
                Emit(go, "smoke", Lit("smoke", true), A(s.Element == VfxElement.Frost ? s.Accent : s.Colour * 0.45f, 0.6f), (0.55f, 0.95f),
                    (0.3f, 1.1f), (0.7f, 1.3f), burst: 7, gravity: -0.05f, radius: 0.25f, grow: 1.7f, order: 1);
            if (s.Element == VfxElement.Lightning)
                Emit(go, "arcs", Lit("bolt"), A(s.Colour, 0.85f), (0.08f, 0.2f), (0f, 0.6f), (0.55f, 1.0f), burst: 4, radius: 0.35f, grow: 1f, order: 5);
            if (s.Element == VfxElement.Holy)
            {
                var light = Quad(go, "pillar", Flat("pillar_Holy", "shaft", s.Colour, 0.8f), new Vector3(1.1f, 3.8f, 1f), new Vector3(0f, 1.2f, 0.05f), order: 2);
                Animate(light, 0.5f, 0.85f, 1f, 0f, 0.35f);
                var seal = Quad(go, "seal", Flat("seal_Holy", "rune", s.Colour, 1.5f), Vector3.one * 1.5f, new Vector3(0f, -0.1f, -0.05f), order: 3);
                Animate(seal, 0.6f, 0.5f, 1.05f, 60f, 0.45f);
            }
            if (s.Element == VfxElement.Chi)
            {
                var second = Quad(go, "ring2", Flat("ring2_Chi", "ring", s.Accent), Vector3.one * 1.1f, order: 3);
                Animate(second, 0.42f, 0.2f, 1.4f, 0f, 0.3f);
            }
            if (s.Element == VfxElement.Bleed)
            {
                var cut = Quad(go, "cut", Flat("cut_Bleed", "slash", s.Colour, 1.4f, true), Vector3.one * 1.5f, angles: new Vector3(0f, 0f, 35f), order: 4);
                Animate(cut, 0.3f, 0.7f, 1.2f, 0f, 0.35f);
            }
        });

        private static GameObject Cast(Style s) => Prefab("cast_" + s.Element, 1.1f, go =>
        {
            Emit(go, "gather", Lit(s.Mote == "bolt" || s.Mote == "drop" ? "glow" : s.Mote, s.Solid), s.Colour, (0.28f, 0.34f),
                (-2.2f, -1.6f), (0.08f, 0.2f), rate: 55f, duration: 0.5f, radius: 0.62f, grow: 0.8f);
            Emit(go, "heart", Lit("glow"), A(s.Colour, 0.4f), (0.55f, 0.6f), (0f, 0f), (0.55f, 0.65f), burst: 1, radius: 0.01f, grow: 1.35f);
            if (s.Element == VfxElement.Lightning)
                Emit(go, "arcs", Lit("bolt"), s.Accent, (0.07f, 0.14f), (0f, 0.2f), (0.4f, 0.8f), rate: 30f, duration: 0.55f, radius: 0.25f, grow: 1f);
        });

        private static GameObject Projectile(Style s) => Prefab("proj_" + s.Element, 0f, go =>
        {
            go.AddComponent<VfxFlight>().pointAlongPath = s.Mote == "drop" || s.Mote == "shard" || s.Mote == "spark";
            Quad(go, "halo", Flat("halo_" + s.Element, "glow", s.Colour, 1.2f), Vector3.one * 0.9f, new Vector3(0f, 0f, 0.02f), order: 3);
            string head = s.Mote == "drop" || s.Mote == "spark" ? "glow" : s.Mote == "smoke" ? "ring" : s.Mote;
            var angles = head == "shard" || head == "flame" ? new Vector3(0f, 0f, -90f) : Vector3.zero;   // drawn point-up, flies point-first
            Quad(go, "head", Flat("head_" + s.Element, head, s.Solid ? s.Colour : Color.Lerp(s.Colour, s.Accent, 0.4f), s.Solid ? 1.1f : 2.6f, s.Solid),
                Vector3.one * 0.62f, angles: angles, order: 5);
            Trail(go, s.Colour, s.Accent, 0.36f, 0.16f);
            Emit(go, "wake", Lit(s.Mote == "bolt" || s.Mote == "ring" ? "glow" : s.Mote, s.Solid), s.Colour, (0.22f, 0.45f), (0.1f, 0.6f),
                (0.1f, 0.28f), duration: 2f, gravity: s.Gravity * 0.4f, radius: 0.12f, perUnit: 9f);
        });

        private static GameObject Falling(Style s) => Prefab("fall_" + s.Element, 0f, go =>
        {
            var flight = go.AddComponent<VfxFlight>();
            flight.pointAlongPath = false;
            flight.lingering = 0.5f;
            Quad(go, "halo", Flat("halo_" + s.Element, "glow", s.Colour, 1.2f), Vector3.one * 1.4f, new Vector3(0f, 0f, 0.03f), order: 3);
            switch (s.Element)
            {
                case VfxElement.Holy:       // a golden hammer of judgment
                    Quad(go, "hammer", Flat("hammer_Holy", "hammer", Rgb(1f, 0.8f, 0.36f), 1.25f, true), Vector3.one * 1.25f, order: 5);
                    break;
                case VfxElement.Fire:
                case VfxElement.Fel:
                case VfxElement.Frostfire:  // a burning rock
                    flight.spin = 420f;
                    Quad(go, "rock", Flat("meteor_" + s.Element, "rock", Color.Lerp(s.Colour, Color.black, 0.45f), 1.2f, true), Vector3.one * 0.95f, order: 5);
                    Quad(go, "burn", Flat("burn_" + s.Element, "flame", s.Accent, 1.6f), Vector3.one * 1.25f, order: 6);
                    break;
                case VfxElement.Frost:      // a spear of ice
                    Quad(go, "shard", Flat("spear_Frost", "shard", s.Accent, 1.5f), new Vector3(0.75f, 1.6f, 1f), angles: new Vector3(0f, 0f, 196f), order: 5);
                    break;
                case VfxElement.Lightning:
                    Quad(go, "bolt", Flat("strike_Lightning", "bolt", s.Accent, 3f), new Vector3(1.3f, 3.4f, 1f), new Vector3(0f, 1.0f, 0f), order: 5);
                    break;
                case VfxElement.Earth:
                    flight.spin = 240f;
                    Quad(go, "rock", Flat("boulder_Earth", "rock", s.Colour, 1.1f, true), Vector3.one * 1.15f, order: 5);
                    break;
                default:
                    Quad(go, "head", Flat("orb_" + s.Element, s.Mote == "smoke" ? "ring" : s.Mote == "drop" ? "glow" : s.Mote,
                        s.Colour, s.Solid ? 1.2f : 2.4f, s.Solid), Vector3.one * 1.05f, order: 5);
                    break;
            }
            Trail(go, s.Colour, s.Accent, 0.6f, 0.14f);
            Emit(go, "wake", Lit(s.Mote == "bolt" || s.Mote == "ring" ? "glow" : s.Mote, s.Solid), s.Colour, (0.2f, 0.4f), (0.1f, 0.7f),
                (0.14f, 0.36f), duration: 2f, radius: 0.2f, perUnit: 6f);
        });

        private static GameObject Curse(Style s) => Prefab("curse_" + s.Element, 1.4f, go =>
        {
            var sigil = Quad(go, "sigil", Flat("sigil_" + s.Element, "rune", s.Colour, 2f), Vector3.one * 1.0f, order: 4);
            Animate(sigil, 1.1f, 0.45f, 0.95f, 80f, 0.55f);
            var mark = Quad(go, "mark", Flat("mark_" + s.Element, "skull", s.Colour, 1.6f), Vector3.one * 0.46f, new Vector3(0f, 0f, -0.02f), order: 5);
            Animate(mark, 0.95f, 0.7f, 1.05f, 0f, 0.5f);
            Emit(go, "drip", Lit(s.Mote == "bolt" || s.Mote == "ring" ? "glow" : s.Mote == "skull" ? "smoke" : s.Mote, s.Solid), s.Colour,
                (0.55f, 0.9f), (0f, 0.2f), (0.1f, 0.26f), rate: 26f, duration: 0.65f, gravity: 0.45f, radius: 0.45f);
            Emit(go, "pall", Lit("smoke", true), A(s.Accent * 0.6f, 0.55f), (0.7f, 1f), (0.1f, 0.4f), (0.7f, 1.1f), burst: 5,
                gravity: 0.15f, radius: 0.3f, grow: 1.5f, order: 1);
        });

        // ------------------------------------------------------------ shared

        private static GameObject SlashArc() => Prefab("slashArc", 0.6f, go =>
        {
            // The quad is the root so the choreographer can turn and recolour it directly.
            go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Flat("slash", "slash", Color.white, 1.4f);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sortingOrder = 6;
            go.transform.localScale = Vector3.one * 1.8f;
            Animate(r, 0.24f, 0.72f, 1.15f, -260f, 0.3f);
        });

        private static GameObject Knife() => Prefab("knife", 0f, go =>
        {
            go.AddComponent<VfxFlight>().lingering = 0.25f;
            Quad(go, "glint", Flat("knifeGlint", "glow", Rgb(0.75f, 0.85f, 1f), 0.9f), new Vector3(0.6f, 0.3f, 1f), new Vector3(0f, 0f, 0.02f), order: 4);
            Quad(go, "blade", Flat("knifeBlade", "knife", Rgb(0.86f, 0.9f, 0.96f), 1.25f, true), Vector3.one * 0.66f, order: 5);
            Trail(go, Rgb(0.85f, 0.9f, 1f), Rgb(0.4f, 0.5f, 0.7f), 0.09f, 0.09f);
        });

        private static GameObject Beam() => Prefab("beam", 0f, go =>
        {
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = Lit("beam");
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 4;
            line.useWorldSpace = true;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.sortingOrder = 6;
            line.widthMultiplier = 0.3f;
            go.AddComponent<VfxBeam>().width = 0.34f;
        });

        private static GameObject Shockwave() => Prefab("shockwave", 1.2f, go =>
        {
            var ring = Quad(go, "ring", Flat("shock", "ring", Rgb(1f, 0.74f, 0.42f, 0.45f), 1.0f), Vector3.one * 2.8f,
                angles: new Vector3(90f, 0f, 0f), order: 2);
            Animate(ring, 0.45f, 0.2f, 1.1f, 0f, 0.25f);
            Emit(go, "dust", Lit("smoke", true), Rgb(0.55f, 0.49f, 0.42f, 0.55f), (0.4f, 0.75f), (1.8f, 3.2f), (0.35f, 0.75f), burst: 16,
                shape: Shape.Circle, radius: 0.35f, angles: new Vector3(90f, 0f, 0f), grow: 1.5f, order: 1);
        });

        private static GameObject BlockSparks() => Prefab("blockSparks", 0.9f, go =>
        {
            Emit(go, "flash", Lit("glow"), Rgb(0.75f, 0.85f, 1f, 0.9f), (0.14f, 0.16f), (0f, 0f), (1.4f, 1.6f), burst: 1, radius: 0.01f, grow: 1.4f);
            var ward = Quad(go, "ward", Flat("ward", "ring", Rgb(0.45f, 0.68f, 1f, 0.7f), 1.3f), Vector3.one * 1.35f, order: 4);
            Animate(ward, 0.4f, 0.55f, 1.05f, 0f, 0.35f);
            Emit(go, "sparks", Lit("spark"), Rgb(1f, 0.92f, 0.62f), (0.2f, 0.42f), (3.5f, 8f), (0.12f, 0.24f), burst: 24, radius: 0.12f,
                gravity: 0.9f, stretch: 3f, tumble: false, order: 5);
        });

        private static GameObject SummonCircle() => Prefab("summonCircle", 1.9f, go =>
        {
            var circle = Quad(go, "circle", Flat("summon", "rune", Rgb(0.6f, 0.9f, 1f), 1.9f), Vector3.one * 1.9f,
                angles: new Vector3(90f, 0f, 0f), order: 1);
            Animate(circle, 1.7f, 0.55f, 1.0f, 75f, 0.7f);
            Emit(go, "motes", Lit("glow"), Rgb(0.65f, 0.9f, 1f), (0.5f, 0.9f), (0.5f, 1.4f), (0.07f, 0.15f), rate: 34f, duration: 1.2f,
                shape: Shape.Cone, angle: 2f, radius: 0.65f, angles: new Vector3(-90f, 0f, 0f));
        });

        private static GameObject Heal() => Prefab("heal", 1.8f, go =>
        {
            var pool = Quad(go, "pool", Flat("healPool", "glow", Rgb(0.55f, 1f, 0.5f, 0.9f), 1.1f), Vector3.one * 2.0f,
                angles: new Vector3(90f, 0f, 0f), order: 1);
            Animate(pool, 1.2f, 0.6f, 1.05f, 0f, 0.5f);
            Emit(go, "motes", Lit("star"), Rgb(0.66f, 1f, 0.46f), (0.6f, 1.1f), (0.8f, 1.9f), (0.16f, 0.34f), rate: 36f, duration: 0.8f,
                shape: Shape.Cone, angle: 3f, radius: 0.55f, angles: new Vector3(-90f, 0f, 0f));
            Emit(go, "gold", Lit("glow"), Rgb(1f, 0.9f, 0.5f), (0.5f, 0.9f), (0.6f, 1.5f), (0.06f, 0.14f), rate: 30f, duration: 0.8f,
                shape: Shape.Cone, angle: 3f, radius: 0.5f, angles: new Vector3(-90f, 0f, 0f));
        });

        private static GameObject Buff() => Prefab("buff", 1.4f, go =>
        {
            var ring = Quad(go, "ring", Flat("buffRing", "ring", Rgb(1f, 0.75f, 0.4f), 1.6f), Vector3.one * 2.0f,
                angles: new Vector3(90f, 0f, 0f), order: 1);
            Animate(ring, 0.8f, 0.4f, 1.0f, 0f, 0.4f);
            Emit(go, "streaks", Lit("spark"), Rgb(1f, 0.7f, 0.3f), (0.35f, 0.65f), (2.4f, 4.4f), (0.14f, 0.3f), rate: 48f, duration: 0.65f,
                shape: Shape.Cone, angle: 1f, radius: 0.6f, angles: new Vector3(-90f, 0f, 0f), stretch: 3.5f, tumble: false);
        });

        private static GameObject Stun() => Prefab("stun", 2.2f, go =>
        {
            var orbit = Child(go, "orbit");
            orbit.AddComponent<VfxOrbit>();
            var star = Flat("stunStar", "star", Rgb(1f, 0.88f, 0.35f), 2.4f);
            for (int i = 0; i < 3; i++) Quad(orbit, "star" + i, star, Vector3.one * 0.42f, order: 6);
        });

        private static GameObject DeathWisps() => Prefab("death", 2.0f, go =>
        {
            Emit(go, "pall", Lit("smoke", true), Rgb(0.16f, 0.15f, 0.18f, 0.7f), (0.8f, 1.4f), (0.3f, 1.2f), (0.6f, 1.3f), burst: 14,
                gravity: -0.08f, radius: 0.55f, grow: 1.6f, order: 1);
            Emit(go, "souls", Lit("glow"), Rgb(0.6f, 0.95f, 0.8f), (0.8f, 1.5f), (0.2f, 0.7f), (0.08f, 0.2f), burst: 16,
                gravity: -0.3f, radius: 0.6f);
        });

        private static GameObject ReviveLight() => Prefab("revive", 2.2f, go =>
        {
            var pillar = Quad(go, "pillar", Flat("revivePillar", "shaft", Rgb(1f, 0.86f, 0.45f), 1.6f), new Vector3(2.0f, 6f, 1f),
                new Vector3(0f, 2.9f, 0.35f), order: 1);
            Animate(pillar, 1.6f, 0.9f, 1.05f, 0f, 0.6f);
            var seal = Quad(go, "seal", Flat("reviveSeal", "rune", Rgb(1f, 0.86f, 0.45f), 2f), Vector3.one * 2.1f,
                angles: new Vector3(90f, 0f, 0f), order: 2);
            Animate(seal, 1.6f, 0.6f, 1.0f, -50f, 0.65f);
            Emit(go, "motes", Lit("star"), Rgb(1f, 0.9f, 0.55f), (0.8f, 1.3f), (1.0f, 2.2f), (0.14f, 0.3f), rate: 30f, duration: 1.1f,
                shape: Shape.Cone, angle: 2f, radius: 0.6f, angles: new Vector3(-90f, 0f, 0f));
        });

        private static GameObject StoneShards() => Prefab("stoneShards", 1.4f, go =>
        {
            Emit(go, "stones", Lit("rock", true), Rgb(0.5f, 0.45f, 0.4f), (0.5f, 0.9f), (2.6f, 5.5f), (0.12f, 0.32f), burst: 16,
                gravity: 2.2f, shape: Shape.Cone, angle: 42f, radius: 0.3f, angles: new Vector3(-90f, 0f, 0f), grow: 0.8f, order: 4);
            Emit(go, "grit", Lit("smoke", true), Rgb(0.45f, 0.4f, 0.34f, 0.5f), (0.4f, 0.8f), (0.5f, 1.6f), (0.5f, 1f), burst: 7,
                radius: 0.3f, grow: 1.6f, order: 1);
        });
    }
}
