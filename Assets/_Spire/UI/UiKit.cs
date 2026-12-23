using System;
using System.Collections.Generic;
using Spire.View;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>The look of the screens and the few building blocks they are made of. Sizes are on a 1920 x 1080 screen.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Init fills these again every time a game starts
    public static class UiKit
    {
        public static readonly Color Ink = new Color32(0xec, 0xdf, 0xc4, 255), Dim = new Color32(0xa8, 0x9d, 0x8a, 255),
            Gold = new Color32(0xff, 0xd2, 0x7a, 255), Edge = new Color32(0x8c, 0x6b, 0x3a, 255),
            Back = new Color32(0x17, 0x12, 0x1b, 236), Raised = new Color32(0x2b, 0x21, 0x2c, 250),
            Red = new Color32(0xe8, 0x59, 0x4c, 255), Green = new Color32(0x72, 0xd8, 0x70, 255),
            Blue = new Color32(0x86, 0xbc, 0xff, 255), Purple = new Color32(0xbe, 0x93, 0xff, 255);

        public static readonly Vector2 Center = new Vector2(0.5f, 0.5f), Top = new Vector2(0.5f, 1f), Bottom = new Vector2(0.5f, 0f),
            Left = new Vector2(0f, 0.5f), Right = new Vector2(1f, 0.5f), TopLeft = new Vector2(0f, 1f), TopRight = new Vector2(1f, 1f),
            BottomLeft = new Vector2(0f, 0f), BottomRight = new Vector2(1f, 0f);

        public static TMP_FontAsset Title, Body;
        private static Material titleShade, bodyShade;
        public static Sprite Fill, Ring, Disc, Circle, Glow, Frame;

        public static void Init(GameArt art)
        {
            if (Title != null && Fill != null) return;
            var emoji = EmojiFont();
            Title = FontFrom(art.titleFont, emoji);
            Body = FontFrom(art.bodyFont, emoji);
            titleShade = Shadowed(Title);
            bodyShade = Shadowed(Body);
            Fill = Shape(48, 12, (d, _) => Mathf.Clamp01(0.5f - d), 16);
            Ring = Shape(48, 12, (d, _) => Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + 3f), 16);
            Disc = Shape(96, 48, (d, _) => Mathf.Clamp01(0.5f - d), 0);
            Circle = Shape(128, 64, (d, _) => Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + 6f), 0);
            Glow = Shape(96, 48, (d, _) => Mathf.Pow(Mathf.Clamp01(-d / 44f), 1.6f), 0);
            var f = art.windowFrame;
            Frame = f == null ? Fill : Sprite.Create(f, new Rect(0, 0, f.width, f.height), Center, 100f, 0, SpriteMeshType.FullRect, new Vector4(112, 108, 112, 108));
        }

        private static TMP_FontAsset FontFrom(Font source, TMP_FontAsset emoji)
        {
            var asset = TMP_FontAsset.CreateFontAsset(source);
            asset.name = source.name + " (screens)";
            asset.fallbackFontAssetTable = new List<TMP_FontAsset>();
            if (emoji != null) asset.fallbackFontAssetTable.Add(emoji);
            return asset;
        }

        private static Material Shadowed(TMP_FontAsset font)
        {
            var m = new Material(font.material) { name = font.name + " shaded", hideFlags = HideFlags.DontSave };
            m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0, 0, 0, 0.95f));
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.5f);
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
            m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.45f);
            m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.25f);
            return m;
        }

        /// <summary>A dark edge behind words that sit straight on a painting.</summary>
        public static TextMeshProUGUI Shade(this TextMeshProUGUI text)
        {
            text.fontSharedMaterial = text.font == Title ? titleShade : bodyShade;
            return text;
        }

        /// <summary>The web game's icons are emoji, drawn by whatever colour font the player's system has.</summary>
        private static TMP_FontAsset EmojiFont()
        {
            foreach (var path in Font.GetPathsToOSFonts())
            {
                string name = path.ToLowerInvariant();
                if (!name.Contains("seguiemj") && !name.Contains("notocoloremoji") && !name.Contains("apple color emoji")) continue;
                var asset = TMP_FontAsset.CreateFontAsset(path, 0, 90, 9, GlyphRenderMode.COLOR, 1024, 1024);
                if (asset == null) continue;
                asset.isMultiAtlasTexturesEnabled = true;
                return asset;
            }
            return null;
        }

        private static Sprite Shape(int size, float radius, Func<float, Vector2, float> alpha, int border)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f - half, y + 0.5f - half);
                    var q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - new Vector2(half - radius, half - radius);
                    float d = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(d, p)) * 255));
                }
            t.SetPixels32(pixels);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), Center, 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        // ------------------------------------------------------------ blocks

        public static Canvas Canvas(string name, Transform parent, Camera camera, int order, bool raycasts = true)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = LayerMask.NameToLayer("UI") };
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = CardSpace.Plane;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            if (raycasts) go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = LayerMask.NameToLayer("UI") };
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Pins a box to an anchor of its parent; anchor is also the box's own pivot.</summary>
        public static RectTransform Put(this RectTransform r, Vector2 anchor, float x, float y, float width, float height)
        {
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(width, height);
            return r;
        }

        public static RectTransform Stretch(this RectTransform r, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.pivot = Center;
            r.offsetMin = new Vector2(left, bottom);
            r.offsetMax = new Vector2(-right, -top);
            return r;
        }

        public static Image Image(Transform parent, string name, Color colour, Sprite sprite = null, bool raycast = false)
        {
            var image = Node(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = colour;
            image.raycastTarget = raycast;
            if (sprite != null && sprite.border != Vector4.zero) image.type = UnityEngine.UI.Image.Type.Sliced;
            return image;
        }

        public static RawImage Picture(Transform parent, string name, Texture texture, bool raycast = false)
        {
            var image = Node(name, parent).gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = raycast;
            return image;
        }

        /// <summary>A dark box with a gold edge.</summary>
        public static Image Panel(Transform parent, string name, Color? fill = null, Color? edge = null, bool raycast = true)
        {
            var box = Image(parent, name, fill ?? Back, Fill, raycast);
            var line = Image(box.transform, "Edge", edge ?? Edge, Ring);
            line.rectTransform.Stretch();
            return box;
        }

        public static TextMeshProUGUI Label(Transform parent, string name, string text, float size, Color colour,
            TextAlignmentOptions align = TextAlignmentOptions.Center, bool title = false)
        {
            var label = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = title ? Title : Body;
            label.fontSize = size;
            label.color = colour;
            label.alignment = align;
            label.text = text;
            label.raycastTarget = false;
            label.richText = true;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.textPreprocessor = Emoji;
            if (title) label.fontStyle = FontStyles.Bold;
            return label;
        }

        /// <summary>The text mesh cannot join emoji, so the one joined icon (a mending heart) is shown as its bandage.</summary>
        private sealed class Unjoined : ITextPreprocessor
        {
            public string PreprocessText(string text) => text == null ? "" : text.Replace("\u2764\uFE0F\u200D\U0001FA79", "\U0001FA79");
        }

        private static readonly Unjoined Emoji = new Unjoined();

        public static Button Button(Transform parent, string name, string text, float size, Action click, Color? fill = null)
        {
            var box = Panel(parent, name, fill ?? Raised);
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = box;
            var colours = button.colors;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(1.45f, 1.35f, 1.2f);
            colours.pressedColor = new Color(0.8f, 0.75f, 0.7f);
            colours.selectedColor = Color.white;
            colours.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
            button.colors = colours;
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            if (click != null) button.onClick.AddListener(() => click());
            var label = Label(box.transform, "Label", text, size, Ink, TextAlignmentOptions.Center, true);
            label.rectTransform.Stretch(8, 2, 8, 2);
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = size * 0.55f;
            return button;
        }

        /// <summary>A bar with a knob to drag.</summary>
        public static Slider Slider(Transform parent, string name, float min, float max, float value, Action<float> changed)
        {
            var area = Image(parent, name, new Color(0, 0, 0, 0.01f), null, true);
            var track = Image(area.transform, "Track", new Color(0.25f, 0.2f, 0.28f), Fill);
            track.rectTransform.anchorMin = new Vector2(0, 0.5f);
            track.rectTransform.anchorMax = new Vector2(1, 0.5f);
            track.rectTransform.sizeDelta = new Vector2(0, 8);
            var handleArea = Node("Handle area", area.transform).Stretch(10, 0, 10, 0);
            var handle = Image(handleArea, "Handle", Gold, Disc, true);
            handle.rectTransform.sizeDelta = new Vector2(20, 0);
            var slider = area.gameObject.AddComponent<Slider>();
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(value);
            var navigation = slider.navigation;
            navigation.mode = Navigation.Mode.None;
            slider.navigation = navigation;
            slider.onValueChanged.AddListener(v => changed(v));
            return slider;
        }

        /// <summary>A line to type in.</summary>
        public static TMP_InputField Field(Transform parent, string name, string placeholder, int size, int limit)
        {
            var box = Panel(parent, name, new Color(0.05f, 0.035f, 0.065f, 0.98f));
            box.gameObject.SetActive(false);   // the field wires itself up when it wakes, so its parts come first
            var field = box.gameObject.AddComponent<TMP_InputField>();
            var area = Node("Text area", box.transform).Stretch(12, 4, 12, 4);
            area.gameObject.AddComponent<RectMask2D>();
            var hint = Label(area, "Placeholder", placeholder, size, Dim * 0.8f, TextAlignmentOptions.Left);
            hint.rectTransform.Stretch();
            hint.textWrappingMode = TextWrappingModes.NoWrap;
            var text = Label(area, "Text", "", size, Ink, TextAlignmentOptions.Left);
            text.rectTransform.Stretch();
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.richText = false;
            text.textPreprocessor = null;
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = hint;
            field.characterLimit = limit;
            field.targetGraphic = box;
            field.richText = false;
            field.customCaretColor = true;
            field.caretColor = Gold;
            var navigation = field.navigation;
            navigation.mode = Navigation.Mode.None;
            field.navigation = navigation;
            box.gameObject.SetActive(true);
            return field;
        }

        public static TextMeshProUGUI Caption(this Button b) => b.transform.Find("Label").GetComponent<TextMeshProUGUI>();
        public static RectTransform Rect(this Component c) => (RectTransform)c.transform;

        public static void Empty(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var child = t.GetChild(i).gameObject;
                child.SetActive(false);        // gone from raycasts at once, though destroyed at the end of the frame
                child.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(child);
            }
        }

        public static void Tip(this Component c, Func<string> text)
        {
            var g = c.GetComponent<Graphic>();
            if (g != null) g.raycastTarget = true;
            var tip = c.GetComponent<TipTarget>();
            if (tip == null) tip = c.gameObject.AddComponent<TipTarget>();
            tip.Text = text;
        }
    }

    /// <summary>Shows a note beside the pointer while it rests on this.</summary>
    public sealed class TipTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Func<string> Text;
        public void OnPointerEnter(PointerEventData e) => Tooltip.Current?.Show(this, Text?.Invoke(), e.position);
        public void OnPointerExit(PointerEventData e) => Tooltip.Current?.Hide(this);
        private void OnDisable() => Tooltip.Current?.Hide(this);
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // the newest screen takes it over
    public sealed class Tooltip
    {
        public static Tooltip Current;

        private readonly RectTransform canvas, box;
        private readonly TextMeshProUGUI text;
        private readonly Camera camera;
        private object owner;

        public Tooltip(Transform parent, Camera camera)
        {
            this.camera = camera;
            canvas = UiKit.Canvas("Tooltip", parent, camera, 900, false).Rect();
            var panel = UiKit.Panel(canvas, "Box", new Color(0.06f, 0.045f, 0.075f, 0.97f), UiKit.Gold * 0.8f, false);
            box = panel.rectTransform;
            box.Put(UiKit.Center, 0, 0, 420, 100);
            text = UiKit.Label(box, "Text", "", 23, UiKit.Ink, TextAlignmentOptions.TopLeft);
            text.rectTransform.Stretch(16, 12, 16, 12);
            box.gameObject.SetActive(false);
        }

        public string Showing => box.gameObject.activeSelf ? text.text : null;

        public void Show(object who, string words, Vector2 screen)
        {
            if (string.IsNullOrEmpty(words)) return;
            owner = who;
            box.gameObject.SetActive(true);
            text.text = words;
            var size = text.GetPreferredValues(words, 388, 0);
            box.sizeDelta = new Vector2(Mathf.Min(388, size.x) + 36, size.y + 28);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, camera, out var at);
            var half = canvas.rect.size / 2;
            at += new Vector2(at.x > half.x * 0.4f ? -box.sizeDelta.x / 2 - 24 : box.sizeDelta.x / 2 + 24, at.y > 0 ? -box.sizeDelta.y / 2 - 16 : box.sizeDelta.y / 2 + 16);
            at.x = Mathf.Clamp(at.x, -half.x + box.sizeDelta.x / 2 + 8, half.x - box.sizeDelta.x / 2 - 8);
            at.y = Mathf.Clamp(at.y, -half.y + box.sizeDelta.y / 2 + 8, half.y - box.sizeDelta.y / 2 - 8);
            box.anchoredPosition = at;
        }

        public void Hide(object who)
        {
            if (owner == who && box != null) box.gameObject.SetActive(false);
        }

        public void Clear()
        {
            if (box != null) box.gameObject.SetActive(false);
        }
    }
}
