using System.Collections;
using System.Collections.Generic;
using Spire.Data;
using Spire.Engine;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace Spire.View.Cards
{
    /// <summary>What a card shows at this moment. The HUD fills it from the fight; a menu only needs Of().</summary>
    public sealed class CardFaceState
    {
        public CardFace Face;
        public CardFace Other;            // a Priest card's other face, or null
        public bool Upgraded;
        public int? Cost;                 // the live Mana cost; null: as printed
        public IReadOnlyList<ResourceAmount> Resources;   // the live resource cost; null: as printed
        public bool Free;                 // costs nothing at all
        public CombatRules.LiveDamage? Live;
        public bool EchoCopy;
        public bool Unplayable;           // cannot be played right now (greyed)

        public static CardFaceState Of(CardDef def, bool shadowForm = false, bool upgraded = false)
        {
            var shadow = shadowForm && def.Shadow != null;
            return new CardFaceState { Face = shadow ? def.Shadow : def.Face, Other = shadow ? def.Face : def.Shadow, Upgraded = upgraded };
        }

        /// <summary>Which frame, nameplate and sockets the card wears.</summary>
        public string Frame => Face.Id == "c_flip" ? (Face.IsShadow ? "cleric" : "shadow")   // it wears the form it turns you into
                             : Face.IsShadow ? "shadow" : Face.Cls;

        public string ArtName => "card_" + Face.Id + (Face.IsShadow ? "_sh" : "");
        public int PrintedCost => Upgraded && Face.CostUpgraded >= 0 ? Face.CostUpgraded : Face.Cost;
    }

    /// <summary>
    /// A card as a stack of lit layers in 3D: picture, pearls, nameplate and tags behind the frame, words in front.
    /// It leans toward the pointer, turns over for the Priest's two faces, and shows the other face beside it.
    /// </summary>
    [RequireComponent(typeof(SortingGroup))]
    public sealed class Card3DView : MonoBehaviour
    {
        public const float Width = 2f, Height = Width * 1365f / 1024f;
        private const float PixelsTall = 213f;          // the web card's height, which its font sizes are given against
        private const float MaxLean = 14f;

        private static readonly int RarityId = Shader.PropertyToID("_Rarity"), EchoId = Shader.PropertyToID("_Echo"),
            DimId = Shader.PropertyToID("_Dim"), PhaseId = Shader.PropertyToID("_Phase"), TintId = Shader.PropertyToID("_Tint"),
            MainTexId = Shader.PropertyToID("_MainTex");

        private CardLibrary library;
        private Transform body;
        private MeshRenderer backing, art, cost, banner, tagType, tagSub, frame, filigree, costRing;
        private const int MostSlots = 6;
        private readonly MeshRenderer[] pips = new MeshRenderer[MostSlots], pipRings = new MeshRenderer[MostSlots];
        private TextMeshPro nameText, rulesText, tagText, costText, pipText;
        private Mesh artMesh;
        private MaterialPropertyBlock block;
        private Vector2 lean, leanTarget;
        private float turn, phase;
        private Coroutine turning;
        private Card3DView preview;

        public CardFaceState State { get; private set; }
        public TMP_Text NameText => nameText;
        public TMP_Text RulesText => rulesText;
        public TMP_Text TagText => tagText;
        public Sprite Art { get; private set; }
        public bool IsTurning => turning != null;

        public static Card3DView Create(CardLibrary library, Transform parent = null, string name = "Card")
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var view = go.AddComponent<Card3DView>();
            view.Build(library);
            return view;
        }

        private void Build(CardLibrary lib)
        {
            library = lib;
            block = new MaterialPropertyBlock();
            phase = Random.value * 10f;
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);

            backing = Layer("Backing", 0, lib.BackingMaterial);
            Place(backing.transform, new Rect(0.04f, 0.035f, 0.92f, 0.935f), 0.07f);
            art = Layer("Art", 1, lib.ArtMaterial);
            artMesh = Instantiate(lib.Quad);
            artMesh.hideFlags = HideFlags.DontSave;
            art.GetComponent<MeshFilter>().sharedMesh = artMesh;
            cost = Layer("Cost", 2);
            banner = Layer("Banner", 2);
            tagType = Layer("Type", 2);
            tagSub = Layer("Subtype", 2);
            for (int i = 0; i < MostSlots; i++) pips[i] = Layer("Pip" + i, 2);
            frame = Layer("Frame", 3);
            filigree = Layer("Filigree", 4, lib.FiligreeMaterial);
            Place(filigree.transform, new Rect(0, 0, 1, 1), -0.012f);
            costRing = Layer("CostRing", 5, lib.RingMaterial);
            for (int i = 0; i < MostSlots; i++) pipRings[i] = Layer("PipRing" + i, 5, lib.RingMaterial);

            nameText = Words("Name", lib.NameBox, lib.TitleFont, lib.TitleMaterial, 11.5f, 6f, false);
            rulesText = Words("Rules", lib.TextBox, lib.BodyFont, lib.BodyMaterial, 9.6f, 5.6f, true);
            tagText = Words("TagName", lib.TagTextBox, lib.TitleFont, lib.TitleMaterial, 8.6f, 5f, false);
            costText = Words("CostNumber", lib.CostNumberBox, lib.TitleFont, lib.TitleMaterial, 22f, 10f, false);
            pipText = Words("PipNumber", lib.PipNumberBox, lib.TitleFont, lib.TitleMaterial, 12f, 7f, false);
        }

        private MeshRenderer Layer(string name, int order, Material material = null)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(body, false);
            go.GetComponent<MeshFilter>().sharedMesh = library.Quad;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.sortingOrder = order;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        private TextMeshPro Words(string name, Rect box, TMP_FontAsset font, Material material, float pixels, float smallest, bool wrap)
        {
            var go = new GameObject(name);
            go.transform.SetParent(body, false);
            var t = go.AddComponent<TextMeshPro>();
            t.font = font;
            t.fontSharedMaterial = material;
            t.rectTransform.sizeDelta = new Vector2(box.width * Width, box.height * Height);
            t.transform.localPosition = Centre(box, -0.03f);
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.enableAutoSizing = true;
            t.fontSizeMax = FontSize(pixels);
            t.fontSizeMin = FontSize(smallest);
            t.lineSpacing = -6f;
            t.richText = true;
            t.sortingOrder = 6;
            return t;
        }

        /// <summary>A font size given in the web card's pixels, in TextMeshPro's world units (10 = one unit).</summary>
        public static float FontSize(float webPixels) => webPixels / PixelsTall * Height * 10f;

        private static Vector3 Centre(Rect r, float z) => new Vector3((r.center.x - 0.5f) * Width, (0.5f - r.center.y) * Height, z);

        private static void Place(Transform t, Rect r, float z)
        {
            t.localPosition = Centre(r, z);
            t.localScale = new Vector3(r.width * Width, r.height * Height, 1f);
        }

        private void Set(MeshRenderer r, string piece, float z, float down = 0f)
        {
            var p = library.Get(piece);
            var at = p.Place;
            at.y += down;
            r.enabled = true;
            r.sharedMaterial = p.Material;
            Place(r.transform, at, z);
        }

        private void Paint(MeshRenderer r, float rarity, Color? tint = null, Texture texture = null)
        {
            block.Clear();
            block.SetFloat(RarityId, rarity);
            block.SetFloat(EchoId, State.EchoCopy ? 1 : 0);
            block.SetFloat(DimId, State.Unplayable ? 1 : 0);
            block.SetFloat(PhaseId, phase);
            if (tint.HasValue) block.SetColor(TintId, tint.Value);
            if (texture != null) block.SetTexture(MainTexId, texture);
            r.SetPropertyBlock(block);
        }

        public void Show(CardFaceState state)
        {
            State = state;
            var face = state.Face;
            string key = state.Frame;

            Art = library.Illustration(state.ArtName, face.Cls);
            ShowArt();

            int printed = state.PrintedCost, now = state.Cost ?? printed;
            bool numbered = !face.Unplayable && now >= 0 && now <= 5;
            Set(cost, numbered ? "mana_" + now : "mana_blank", 0.012f);

            var needed = new List<string>();
            if (!state.Free)
                foreach (var r in state.Resources ?? (IReadOnlyList<ResourceAmount>)face.ResourceCost ?? System.Array.Empty<ResourceAmount>())
                    for (int i = 0; i < r.Amount; i++) needed.Add(r.Key);
            int baseNeed = 0;
            if (face.ResourceCost != null) foreach (var r in face.ResourceCost) baseNeed += r.Amount;
            int change = state.Free || state.Resources == null ? 0 : needed.Count.CompareTo(baseNeed);
            // the plain grey frame has no resource slots; the Death Knight's has six, the rest five
            var centres = key == "dk" ? library.RuneCentres : library.PipCentres;
            int slots = key == "neutral" ? 0 : centres.Length;
            for (int i = 0; i < MostSlots; i++)
            {
                if (i >= slots) { pips[i].enabled = pipRings[i].enabled = false; continue; }
                bool full = i < needed.Count;
                float down = centres[i] - centres[0];
                Set(pips[i], full ? "pearl_" + needed[i] : "socket_" + key, 0.012f, down);
                pipRings[i].enabled = full && change != 0;
                if (pipRings[i].enabled)
                {
                    var at = library.Get("pearl_" + needed[i]).Place;
                    at.y += down;
                    Ring(pipRings[i], at, 1.12f, change);
                }
                Paint(pips[i], face.Rarity);
            }

            Set(banner, "banner_" + key, 0.012f);
            Set(tagType, "type_" + face.Type, 0.012f);
            var sub = face.Subtype;
            string tag = !string.IsNullOrEmpty(sub) && library.TryGet("sub_" + sub, out _) ? "sub_" + sub : "sub_blank";
            Set(tagSub, tag, 0.012f);
            Set(frame, "frame_" + key, 0f);
            filigree.enabled = state.Upgraded;

            costRing.enabled = numbered && now != printed;
            if (costRing.enabled) Ring(costRing, library.Get("mana_" + now).Place, 1.12f, now.CompareTo(printed));

            Paint(backing, 0);
            Paint(cost, face.Rarity);
            Paint(banner, face.Rarity);
            Paint(tagType, face.Rarity);
            Paint(tagSub, face.Rarity);
            Paint(frame, face.Rarity);
            Paint(filigree, face.Rarity);

            var dim = state.Unplayable ? new Color(0.72f, 0.72f, 0.72f) : Color.white;
            var holo = new Color(0.72f, 0.95f, 1f);

            nameText.text = CardText.Name(face, state.Upgraded);
            nameText.enableVertexGradient = state.Upgraded;
            nameText.color = (state.Upgraded ? Color.white : CardText.NameColour(key)) * dim;
            if (state.Upgraded)                                        // green gold
                nameText.colorGradient = new VertexGradient(new Color(0.72f, 1f, 0.55f), new Color(0.72f, 1f, 0.55f),
                                                            new Color(1f, 0.84f, 0.34f), new Color(1f, 0.84f, 0.34f));

            rulesText.text = CardText.Rules(face, state.Upgraded, state.Live, state.Other);
            rulesText.color = CardText.Ink * dim;

            bool labelled = tag != "sub_blank" && !HasPaintedName(sub);
            tagText.gameObject.SetActive(labelled);
            if (labelled)
            {
                tagText.text = SpireCatalog.Subtypes[sub].Name;
                tagText.color = new Color(0.92f, 0.87f, 0.76f) * dim;
            }

            costText.gameObject.SetActive(!numbered);
            if (!numbered) costText.text = face.Unplayable ? "X" : now.ToString();
            pipText.gameObject.SetActive(slots > 0 && needed.Count > slots);      // more than the frame holds: the total
            if (pipText.gameObject.activeSelf)
            {
                var box = library.PipNumberBox;
                box.center = new Vector2(box.center.x, centres[0]);
                pipText.transform.localPosition = Centre(box, -0.03f);
                pipText.text = needed.Count.ToString();
            }

            if (state.EchoCopy)
            {
                nameText.color *= holo;
                nameText.enableVertexGradient = false;
                rulesText.color = new Color(0.05f, 0.28f, 0.38f);
            }
        }

        /// <summary>The subtypes whose names are painted into their plates.</summary>
        private static bool HasPaintedName(string subtype)
        {
            switch (subtype)
            {
                case "arcane": case "curse": case "death": case "poison": case "fire": case "frost":
                case "holy": case "nature": case "shadow": case "demon": case "earth": return true;
                default: return false;
            }
        }

        private void Ring(MeshRenderer r, Rect around, float scale, int change)
        {
            var at = new Rect(0, 0, around.width * scale, around.height * scale) { center = around.center };
            r.enabled = true;
            Place(r.transform, at, -0.02f);
            Paint(r, 0, change < 0 ? new Color(0.44f, 1f, 0.44f) : new Color(1f, 0.5f, 0.2f));   // cheaper: green; dearer: orange
        }

        /// <summary>
        /// The picture sits a little behind the frame and a little larger than the window, so that leaning the card
        /// shifts it. Its sides are cropped to the window's shape; the files carry a bleed there.
        /// </summary>
        private void ShowArt()
        {
            const float bleed = 1.05f;
            var w = library.ArtWindow;
            var at = new Rect(0, 0, w.width * bleed, w.height * bleed) { center = w.center };
            Place(art.transform, at, 0.045f);
            art.enabled = Art != null;
            if (Art == null) return;
            var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(Art);   // left, bottom, right, top within the atlas
            float shape = at.width * Width / (at.height * Height);
            float keep = Mathf.Min(1f, shape / (Art.rect.width / Art.rect.height));
            float left = Mathf.Lerp(uv.x, uv.z, (1 - keep) / 2), right = Mathf.Lerp(uv.x, uv.z, (1 + keep) / 2);
            artMesh.uv = new[] { new Vector2(left, uv.y), new Vector2(right, uv.y), new Vector2(right, uv.w), new Vector2(left, uv.w) };
            Paint(art, 0, null, Art.texture);
        }

        /// <summary>Lean toward the pointer: (0,0) is flat, (1,1) the top right corner.</summary>
        public void Lean(Vector2 toward) => leanTarget = Vector2.ClampMagnitude(toward, 1.4f);

        /// <summary>Turn the card right over, showing next from the half way point.</summary>
        public void TurnOver(CardFaceState next, float seconds = 0.45f)
        {
            if (turning != null) StopCoroutine(turning);
            turning = StartCoroutine(Turning(next, seconds));
        }

        private IEnumerator Turning(CardFaceState next, float seconds)
        {
            // the first half turns the old face edge on; the second brings the new one round, so nothing reads mirrored
            float half = Mathf.Max(0.01f, seconds / 2);
            for (float t = 0; t < half; t += Time.deltaTime) { turn = Mathf.SmoothStep(0, 90, t / half); yield return null; }
            turn = 90;
            Show(next);
            for (float t = 0; t < half; t += Time.deltaTime) { turn = Mathf.SmoothStep(-90, 0, t / half); yield return null; }
            turn = 0;
            turning = null;
        }

        /// <summary>The Priest's other face, shown smaller beside the card while the pointer rests on it.</summary>
        public void PreviewOther(bool show)
        {
            if (!show || State?.Other == null)
            {
                if (preview != null) preview.gameObject.SetActive(false);
                return;
            }
            if (preview == null)
            {
                preview = Create(library, transform, "OtherFace");
                preview.transform.localPosition = new Vector3(Width * 0.92f, Height * 0.12f, -0.4f);
                preview.transform.localScale = Vector3.one * 0.82f;
                preview.GetComponent<SortingGroup>().sortingOrder = GetComponent<SortingGroup>().sortingOrder + 1;
            }
            preview.gameObject.SetActive(true);
            preview.Show(new CardFaceState { Face = State.Other, Other = State.Face, Upgraded = State.Upgraded });
        }

        private void Update()
        {
            lean = Vector2.Lerp(lean, leanTarget, 1f - Mathf.Exp(-12f * Time.deltaTime));
            body.localRotation = Quaternion.Euler(lean.y * MaxLean, -lean.x * MaxLean + turn, 0);
        }

        private void OnDestroy()
        {
            if (artMesh != null) DestroyImmediate(artMesh);
        }
    }
}
