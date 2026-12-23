using System.Collections;
using System.Collections.Generic;
using Spire.Data;
using Spire.Engine;
using UnityEngine;
using UnityEngine.Rendering;

namespace Spire.View
{
    /// <summary>
    /// The battleground: the painting laid onto a floor and a wall in front of the stage camera, carved pedestals on its
    /// painted ones, and the figures on them. It mirrors the fight it is shown; it never changes it.
    /// </summary>
    public sealed class ArenaStageController : MonoBehaviour
    {
        public const float Fov = 24f, Pitch = 31f, Distance = 17f, Aspect = 16f / 9f, PedestalTop = 0.1f;
        private const float Tilt = -12f;          // figures lean a little toward the high camera

        // Where figures stand, from spire.js: x % from the left, y % up from the bottom, and how big the web draws them.
        public static readonly Vector3[] LeftPads =
        {
            new Vector3(40.3f, 52.8f, 1.00f),
            new Vector3(30.5f, 45.7f, 1.05f), new Vector3(32.1f, 59.6f, 0.96f),
            new Vector3(22.1f, 52.8f, 1.00f), new Vector3(19.7f, 38.9f, 1.09f), new Vector3(24.2f, 65.1f, 0.93f),
            new Vector3(11.5f, 46.5f, 1.05f), new Vector3(8.3f, 32.3f, 1.14f), new Vector3(14.3f, 59.0f, 0.97f), new Vector3(16.7f, 69.9f, 0.90f)
        };
        public static readonly Vector3 BossPad = new Vector3(86.8f, 53.2f, 1.16f);
        public static readonly Vector3[] RightPads =
        {
            new Vector3(61.7f, 43.8f, 1.06f), new Vector3(60.6f, 61.0f, 0.95f),
            new Vector3(76.1f, 43.7f, 1.06f), new Vector3(73.4f, 61.0f, 0.95f)
        };

        public GameArt art;
        public Camera cam;
        public CombatChoreographer choreographer;
        public Light keyLight;

        private sealed class Figure
        {
            public string Art, Stance = "";
            public SpireActor Actor;
            public bool Down, Leaving;
        }

        private readonly Dictionary<string, Figure> figures = new Dictionary<string, Figure>();
        private readonly List<string> scratch = new List<string>();
        private readonly Dictionary<string, (Vector3 at, float height)> homes = new Dictionary<string, (Vector3, float)>();
        private readonly List<(MeshRenderer renderer, Vector3 pad)> pedestals = new List<(MeshRenderer, Vector3)>();
        private Material backdrop, stone, runes;
        private Mesh pedestalMesh;
        private Transform scenery;
        private Vector3 restPosition;
        private Quaternion restRotation;
        private Vector2 sway;
        private MaterialPropertyBlock block;
        private ParticleSystem[] fire;
        private Light fireLight;
        private Color accent = Color.white;

        public string ArenaKey { get; private set; }
        /// <summary>How far the pointer is from the middle of the screen, -1..1: the camera leans a little after it.</summary>
        public Vector2 Pointer;

        public SpireActor ActorFor(string key) => key != null && figures.TryGetValue(key, out var f) ? f.Actor : null;

        /// <summary>Where a figure stands when it is not lunging, and how tall it is there.</summary>
        public bool TryHome(string key, out Vector3 at, out float height)
        {
            bool found = homes.TryGetValue(key, out var home) && figures.ContainsKey(key);
            (at, height) = found ? home : default;
            return found;
        }
        public IEnumerable<string> FigureKeys => figures.Keys;
        public int PedestalCount => pedestals.Count;

        // ------------------------------------------------------------ building

        public void Build()
        {
            block = new MaterialPropertyBlock();
            cam.fieldOfView = Fov;
            cam.aspect = Aspect;
            restRotation = Quaternion.Euler(Pitch, 0, 0);
            restPosition = -(restRotation * Vector3.forward) * Distance;
            cam.transform.SetPositionAndRotation(restPosition, restRotation);

            scenery = new GameObject("Scenery").transform;
            scenery.SetParent(transform, false);
            backdrop = new Material(art.arenaMaterial);
            backdrop.SetMatrix("_RestViewProj", cam.projectionMatrix * cam.worldToCameraMatrix);

            // the floor runs from below the picture to where the painted wall starts, about a fifth of the way down
            float wall = Unproject(new Vector2(0.5f, 0.8f), 0f).z;
            float near = Unproject(new Vector2(0.5f, -0.15f), 0f).z;
            Sheet("Floor", new Vector3(-16, 0, near), new Vector3(16, 0, near), new Vector3(16, 0, wall), new Vector3(-16, 0, wall), Vector3.up);
            Sheet("Wall", new Vector3(-16, 0, wall), new Vector3(16, 0, wall), new Vector3(16, 14, wall), new Vector3(-16, 14, wall), Vector3.back);

            pedestalMesh = StageMeshes.Pedestal();
            stone = new Material(art.pedestalMaterial);
            stone.SetTexture("_BaseMap", StageMeshes.Stone());
            runes = new Material(art.runeMaterial);
            foreach (var pad in LeftPads) Pedestal(pad, 0.070f);
            foreach (var pad in RightPads) Pedestal(pad, 0.096f);
            Pedestal(BossPad, 0.114f);
        }

        private void Sheet(string name, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(new[] { a, b, c, d });
            mesh.SetNormals(new[] { normal, normal, normal, normal });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.RecalculateBounds();
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(scenery, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = backdrop;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>share: the painted pedestal's width as a share of the picture's.</summary>
        private void Pedestal(Vector3 pad, float share)
        {
            var at = PadPosition(pad);
            float depth = Vector3.Dot(at - restPosition, restRotation * Vector3.forward);
            float picture = 2f * depth * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * Aspect;
            float radius = share * picture * 0.5f * 1.02f;

            var go = new GameObject("Pedestal", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(scenery, false);
            go.transform.position = at;
            go.transform.localScale = new Vector3(radius, PedestalTop, radius);
            go.GetComponent<MeshFilter>().sharedMesh = pedestalMesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { stone, runes };
            pedestals.Add((r, pad));
        }

        // ------------------------------------------------------------ places

        /// <summary>The point at height y that the rest camera sees at this place in the picture (0..1 from bottom left).</summary>
        public Vector3 Unproject(Vector2 viewport, float y)
        {
            float v = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), h = v * Aspect;
            var ray = restRotation * new Vector3((viewport.x - 0.5f) * 2f * h, (viewport.y - 0.5f) * 2f * v, 1f);
            return restPosition + ray * ((y - restPosition.y) / ray.y);
        }

        public Vector3 PadPosition(Vector3 pad) => Unproject(new Vector2(pad.x / 100f, pad.y / 100f), PedestalTop);

        /// <summary>Where the web game stands an enemy: the lead on the big pedestal, the rest on the one each was given.</summary>
        public static Vector3 EnemyPad(CombatState c, EnemyInstance e)
        {
            if (e.Pedestal == EnemyInstance.LeadPedestal) return BossPad;
            bool lead = c.Enemies.Exists(x => x.Pedestal == EnemyInstance.LeadPedestal);
            int count = lead ? RightPads.Length : RightPads.Length + 1;
            int k = Mathf.Max(0, e.Pedestal), slot = k % count, lap = k / count;
            var pad = slot < RightPads.Length ? RightPads[slot] : BossPad;
            return lap == 0 ? pad : new Vector3(pad.x + 4.5f * lap, pad.y + 2f * lap, pad.z * 0.92f);
        }

        // ------------------------------------------------------------ the picture

        public void SetArena(string key, float dim = 0f, bool stands = true)
        {
            backdrop.SetFloat("_Dim", dim);
            backdrop.SetFloat("_Exposure", art.arenaMaterial.GetFloat("_Exposure"));
            backdrop.SetFloat("_Gamma", art.arenaMaterial.GetFloat("_Gamma"));
            foreach (var p in pedestals) p.renderer.gameObject.SetActive(stands);
            if (ArenaKey == key || !art.TryArena(key, out var arena)) return;
            ArenaKey = key;
            backdrop.SetTexture("_MainTex", arena.picture);
            stone.SetColor("_BaseColor", Color.Lerp(arena.floor, Color.white, 0.12f));
            accent = arena.accent;
            runes.SetColor("_BaseColor", accent * 0.55f);
            runes.SetColor("_EmissionColor", accent.linear * 1.6f);
            // the lights take their colour from the room
            if (keyLight != null) keyLight.color = Color.Lerp(new Color(1f, 0.93f, 0.84f), accent, 0.18f);
            RenderSettings.ambientLight = Color.Lerp(new Color(0.42f, 0.42f, 0.5f), arena.floor, 0.3f);
        }

        /// <summary>The shop's table is a flat painting, with the Fence standing behind it.</summary>
        public void SetPicture(Texture2D picture)
        {
            ArenaKey = null;
            backdrop.SetTexture("_MainTex", picture);
            backdrop.SetFloat("_Dim", 0f);
            backdrop.SetFloat("_Exposure", 1f);   // exactly as painted: the interface draws parts of it again over the stage
            backdrop.SetFloat("_Gamma", 1f);
            foreach (var p in pedestals) p.renderer.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ figures

        private Figure Ensure(string key, string artKey, Vector3 at, bool flash = false)
        {
            if (figures.TryGetValue(key, out var f) && (f.Art != artKey || f.Actor == null))
            {
                if (f.Actor != null) Destroy(f.Actor.gameObject);
                figures.Remove(key);
                flash = true;
                f = null;
            }
            if (f == null)
            {
                var actor = art.characters.Spawn(artKey, at, transform);
                actor.name = key + " " + artKey;
                actor.transform.rotation = Quaternion.Euler(Tilt, 0, 0);
                if (flash) actor.Flash(new Color(2.2f, 2f, 1.6f), 0.5f);
                figures[key] = f = new Figure { Art = artKey, Actor = actor };
            }
            return f;
        }

        private void Fit(SpireActor actor, float size, int facing)
        {
            float mirror = actor.definition.facing != facing ? -1f : 1f;
            // nothing may reach out of the top of the picture
            var top = actor.transform.position + Vector3.up * (actor.Height * size * 1.08f);
            var seen = cam.projectionMatrix * RestView() * new Vector4(top.x, top.y, top.z, 1);
            float y = seen.y / seen.w * 0.5f + 0.5f;
            if (y > 0.86f)
            {
                var foot = cam.projectionMatrix * RestView() * new Vector4(actor.transform.position.x, actor.transform.position.y, actor.transform.position.z, 1);
                float base_ = foot.y / foot.w * 0.5f + 0.5f;
                size *= Mathf.Clamp01((0.86f - base_) / Mathf.Max(0.01f, y - base_));
            }
            actor.transform.localScale = new Vector3(mirror * size, size, size);
        }

        private Matrix4x4 RestView() => Matrix4x4.TRS(restPosition, restRotation, new Vector3(1, 1, -1)).inverse;

        private void Stand(Figure f, Vector3 at)
        {
            // a figure in the middle of a lunge is left to finish it
            if (!f.Actor.Busy) f.Actor.transform.position = at;
        }

        private void Home(string key, Figure f, Vector3 at) => homes[key] = (at, f.Actor.Height * Mathf.Abs(f.Actor.transform.localScale.y));

        /// <summary>
        /// Brings the stage in line with a fight: who stands where, in what form and stance, up or down. c is the fight to
        /// show, which is the state's own while it runs and the one just ended while its last blows are still being seen.
        /// </summary>
        public void Sync(SpireState st, CombatState c, string me)
        {
            var wanted = new HashSet<string> { "guest" };
            var order = Lead(c.Heroes.Keys, me);
            for (int i = 0; i < order.Count; i++)
            {
                var h = c.Heroes[order[i]];
                var cls = st.Players[order[i]].Cls;
                string artKey = cls == "cleric" && h.ShadowForm ? "hs_shadow" : "hs_" + cls;
                var f = Hero(h.TargetKey, artKey, i, wanted);
                Fall(f, h.Hp <= 0);
                string stance = cls == "cleric" ? (h.Voidform ? "voidform" : "") : h.Stance ?? "";
                if (!f.Down && f.Stance != stance)
                {
                    f.Stance = stance;
                    f.Actor.SetStance(stance);
                }
                Summons(h, PadPosition(LeftPads[i % LeftPads.Length]), wanted);
            }

            foreach (var e in c.Enemies)
            {
                string key = e.TargetKey;
                if (e.Hp > 0)
                {
                    var at = PadPosition(EnemyPad(c, e));
                    bool arriving = !figures.ContainsKey(key);
                    var f = Ensure(key, e.Def.ArtKey, at, arriving && c.Turn > 1);
                    wanted.Add(key);
                    Stand(f, at);
                    Fit(f.Actor, 1f, -1);
                    Home(key, f, at);
                    Fall(f, false);
                }
                else if (figures.ContainsKey(key))
                {
                    wanted.Add(key);
                    Dismiss(key);
                }
            }
            Remove(wanted);
        }

        /// <summary>The heroes outside a fight, on their pedestals' places.</summary>
        public void Party(SpireState st, string me)
        {
            var wanted = new HashSet<string> { "guest" };
            var order = Lead(st.Players.Keys, me);
            for (int i = 0; i < order.Count; i++)
            {
                var f = Hero("h:" + order[i], "hs_" + st.Players[order[i]].Cls, i, wanted);
                Fall(f, false);
                if (f.Stance.Length > 0) f.Actor.SetStance(f.Stance = "");
            }
            Remove(wanted);
        }

        private static List<string> Lead(IEnumerable<string> ids, string me)
        {
            var order = new List<string>(ids);
            if (order.Remove(me)) order.Insert(0, me);
            return order;
        }

        private Figure Hero(string key, string artKey, int place, HashSet<string> wanted)
        {
            var at = PadPosition(LeftPads[place % LeftPads.Length]);
            var f = Ensure(key, artKey, at);
            wanted.Add(key);
            Stand(f, at);
            Fit(f.Actor, 1f, 1);
            Home(key, f, at);
            return f;
        }

        private void Summons(HeroCombatState h, Vector3 owner, HashSet<string> wanted)
        {
            int slot = 0;
            void Place(string key, string artKey)
            {
                var at = owner + new Vector3(-0.52f - 0.3f * (slot / 2), -PedestalTop, slot % 2 == 0 ? -0.34f : 0.34f);
                slot++;
                bool fresh = !figures.ContainsKey(key);
                var f = Ensure(key, artKey, at, fresh);
                wanted.Add(key);
                Stand(f, at);
                Fit(f.Actor, 0.72f, 1);
                Home(key, f, at);
                if (fresh && artKey.StartsWith("totem_")) f.Actor.Play(ActionClips.TotemSummon, 0f);
            }
            for (int i = 0; i < h.Totems.Count; i++) Place($"{h.TargetKey}/t{i}/{h.Totems[i].Id}", "totem_" + h.Totems[i].Id);
            for (int i = 0; i < h.Demons.Count; i++) Place($"{h.TargetKey}/d{i}/{h.Demons[i].Id}", "pet_" + h.Demons[i].Id);
        }

        private void Fall(Figure f, bool down)
        {
            if (down == f.Down) return;
            f.Down = down;
            if (down) choreographer.Die(f.Actor);
            else
            {
                f.Stance = "";
                choreographer.Raise(f.Actor);
            }
        }

        /// <summary>A beaten enemy falls and is then taken away.</summary>
        public void Dismiss(string key)
        {
            if (!figures.TryGetValue(key, out var f) || f.Leaving || f.Actor == null) return;
            f.Leaving = true;
            f.Down = true;
            choreographer.Die(f.Actor);
            StartCoroutine(TakeAway(key, f));
        }

        private IEnumerator TakeAway(string key, Figure f)
        {
            yield return new WaitForSeconds(1.7f);
            if (figures.TryGetValue(key, out var now) && now == f)
            {
                if (f.Actor != null) Destroy(f.Actor.gameObject);
                figures.Remove(key);
            }
        }

        private void Remove(HashSet<string> wanted)
        {
            scratch.Clear();
            foreach (var key in figures.Keys) if (!wanted.Contains(key)) scratch.Add(key);
            foreach (var key in scratch)
            {
                if (figures[key].Actor != null) Destroy(figures[key].Actor.gameObject);
                figures.Remove(key);
            }
        }

        public void Clear()
        {
            StopAllCoroutines();
            Remove(new HashSet<string>());
            homes.Clear();
            ClearFire();
        }

        /// <summary>Someone who is no part of a fight: the Fence, or whoever waits in a mystery room. Feet and head are places in the picture.</summary>
        public SpireActor Guest(string artKey, Vector2 feet, float head, int facing = 0)
        {
            var at = Unproject(feet, 0f);
            bool fresh = !figures.TryGetValue("guest", out var old) || old.Art != artKey;
            var f = Ensure("guest", artKey, at);
            f.Actor.transform.position = at;
            // scale until the head reaches the wanted height in the picture
            float low = 0.2f, high = 8f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (low + high) / 2;
                var top = at + Vector3.up * (f.Actor.Height * mid);
                var seen = cam.projectionMatrix * RestView() * new Vector4(top.x, top.y, top.z, 1);
                if (seen.y / seen.w * 0.5f + 0.5f > head) high = mid; else low = mid;
            }
            float mirror = facing != 0 && f.Actor.definition.facing != facing ? -1f : 1f;
            f.Actor.transform.localScale = new Vector3(low * mirror, low, low);
            if (fresh) f.Actor.Play(ActionClips.GestureNod);
            return f.Actor;
        }

        public void NoGuest()
        {
            if (!figures.TryGetValue("guest", out var f)) return;
            if (f.Actor != null) Destroy(f.Actor.gameObject);
            figures.Remove("guest");
        }

        // ------------------------------------------------------------ what happens

        private static bool Friendly(AnimVerb v) => v == AnimVerb.CastHeal || v == AnimVerb.GuardBrace || v == AnimVerb.RoarBuff;
        private static bool Wide(AnimVerb v) => v == AnimVerb.CastAoESky || v == AnimVerb.Whirlwind || v == AnimVerb.SpinKata;

        /// <summary>Plays a card's body animation at whoever it was aimed at. Returns the seconds until it lands.</summary>
        public float PlayCard(string heroKey, CardFace face, string targetKey, IReadOnlyList<string> enemies, string minionKey)
        {
            var source = ActorFor(heroKey);
            if (source == null) return 0f;
            var targets = new List<SpireActor>();
            var verb = face.Anim;
            if (!string.IsNullOrEmpty(targetKey) && !Wide(verb)) Add(targetKey);
            else if (face.Target == CardTarget.Enemy || Wide(verb) || (face.Target == CardTarget.None && !Friendly(verb)))
                foreach (var e in enemies) Add(e);
            else Add(heroKey);
            void Add(string key)
            {
                var a = ActorFor(key);
                if (a != null) targets.Add(a);
            }
            // summons are placed by Sync, so the choreographer is not asked to bring one out
            choreographer.Perform(source, targets, verb, face.Vfx, false, null, ActorFor(minionKey));
            var clip = source.definition.Find(ActionClips.For(verb));
            return clip != null && clip.events.Length > 0 ? clip.events[0].time : 0.3f;
        }

        /// <summary>Plays one enemy's move. Returns the seconds until it lands.</summary>
        public float PlayIntent(string enemyKey, string kind, IReadOnlyList<string> targetKeys, bool charged, bool broken, bool enraged)
        {
            var enemy = ActorFor(enemyKey);
            if (enemy == null) return 0f;
            var targets = new List<SpireActor>();
            foreach (var key in targetKeys) { var a = ActorFor(key); if (a != null) targets.Add(a); }
            var element = ElementFor(enemy.definition.key, kind);
            if (broken) { choreographer.Interrupt(enemy); return 0.4f; }
            if (charged) { choreographer.Unleash(enemy, targets, element); return 0.6f; }
            if (enraged) { choreographer.Enrage(enemy); return 0.4f; }
            if (kind == "C" || kind == "W") return 0f;
            choreographer.PerformIntent(enemy, targets, kind, element);
            var clip = enemy.definition.Find(ActionClips.ForIntent(kind));
            return clip != null && clip.events.Length > 0 ? clip.events[0].time : 0.35f;
        }

        /// <summary>An enemy gathering its breath or guarding toward its rage holds that pose.</summary>
        public void Hold(string enemyKey, string kind)
        {
            var enemy = ActorFor(enemyKey);
            if (enemy == null || enemy.CurrentClip == ActionClips.ForIntent(kind)) return;
            choreographer.PerformIntent(enemy, System.Array.Empty<SpireActor>(), kind, ElementFor(enemy.definition.key, kind));
        }

        public static VfxElement ElementFor(string artKey, string kind)
        {
            switch (artKey)
            {
                case "b_cinder": case "bm_ember": case "bm_whelp": case "b_dragonlord": case "e_dragonkin": case "bm_crag": return VfxElement.Fire;
                case "b_lichking": case "bm_frost": case "e_lich": return VfxElement.Frost;
                case "b_empress": case "bm_shard": case "e_horror": return VfxElement.Shadow;
                case "b_sovereign": case "bm_blood": case "e_reaver": return VfxElement.Blood;
                case "b_plague": case "bm_pox": case "m_ooze": case "m_spider": case "m_spore": case "e_briar": return VfxElement.Poison;
                case "b_valkyrie": case "bm_einherjar": return VfxElement.Lightning;
                case "b_harbinger": case "bm_wraith": case "m_skel": case "m_ghoul": return VfxElement.Death;
                case "m_imp": case "e_abom": return VfxElement.Fel;
                case "b_behemoth": case "e_troll": case "e_gargoyle": return VfxElement.Earth;
                default: return kind == "d" || kind == "D" || kind == "x" ? VfxElement.Shadow : VfxElement.Physical;
            }
        }

        // ------------------------------------------------------------ the camp fire

        public void Campfire(Vector2 place)
        {
            if (fire != null) return;
            var at = Unproject(place, 0f);
            var root = new GameObject("Campfire").transform;
            root.SetParent(scenery, false);
            root.position = at;
            var wood = new Material(stone);
            wood.SetColor("_BaseColor", new Color(0.12f, 0.065f, 0.03f));
            for (int i = 0; i < 9; i++)   // a ring of stones
            {
                float a = i * Mathf.PI * 2f / 9f;
                Block(root, PrimitiveType.Sphere, stone, new Vector3(Mathf.Cos(a) * 0.55f, 0.07f, Mathf.Sin(a) * 0.55f), Quaternion.Euler(0, i * 37f, 0), new Vector3(0.27f, 0.17f, 0.22f));
            }
            for (int i = 0; i < 4; i++)   // logs leaning on one another
            {
                var turn = Quaternion.Euler(0, i * 90f + 25f, 0);
                Block(root, PrimitiveType.Cylinder, wood, turn * new Vector3(0, 0.17f, 0.17f), turn * Quaternion.Euler(-62f, 0, 0), new Vector3(0.14f, 0.34f, 0.14f));
            }
            fire = new[]
            {
                Flames(root, "Flame", new Color(1f, 0.5f, 0.1f) * 3f, 0.62f, 1.1f, 72f, 0.2f),
                Flames(root, "Heart", new Color(1f, 0.84f, 0.38f) * 3f, 0.38f, 0.65f, 42f, 0.09f),
                Flames(root, "Sparks", new Color(1f, 0.6f, 0.2f) * 3f, 0.07f, 1.9f, 9f, 0.3f)
            };
            fireLight = new GameObject("Glow").AddComponent<Light>();
            fireLight.transform.SetParent(root, false);
            fireLight.transform.localPosition = new Vector3(0, 1.1f, -0.2f);
            fireLight.type = LightType.Point;
            fireLight.color = new Color(1f, 0.55f, 0.2f);
            fireLight.range = 7f;
            fireLight.intensity = 5f;
        }

        private static void Block(Transform root, PrimitiveType shape, Material material, Vector3 at, Quaternion turn, Vector3 size)
        {
            var piece = GameObject.CreatePrimitive(shape);
            Destroy(piece.GetComponent<Collider>());
            piece.transform.SetParent(root, false);
            piece.transform.localPosition = at;
            piece.transform.localRotation = turn;
            piece.transform.localScale = size;
            piece.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private ParticleSystem Flames(Transform root, string name, Color colour, float size, float life, float rate, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = colour;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 6f;
            shape.radius = radius;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1f, 0.4f, 0.2f), 1) },
                             new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var shrink = ps.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.3f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = art.emberMaterial;
            ps.Play();
            return ps;
        }

        public void ClearFire()
        {
            if (fire == null) return;
            Destroy(fire[0].transform.parent.gameObject);
            fire = null;
            fireLight = null;
        }

        private void Update()
        {
            // the camera drifts a little after the pointer; the shake rides on top of it
            sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(Pointer, 1f), 1f - Mathf.Exp(-3f * Time.deltaTime));
            var offset = restRotation * new Vector3(sway.x * 0.1f, sway.y * 0.06f, 0f);
            if (choreographer != null && choreographer.shake != null) choreographer.shake.Home(restPosition + offset, restRotation);
            else cam.transform.position = restPosition + offset;
            if (fireLight != null) fireLight.intensity = 4f + Mathf.PerlinNoise(Time.time * 7f, 0.5f) * 2.5f;
        }
    }
}
