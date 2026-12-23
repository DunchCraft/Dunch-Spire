using System;
using Spire.View.Cards;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>
    /// Puts 3D cards where screen coordinates say: (0,0) is the middle of a 1920 x 1080 screen, in front of the interface
    /// camera. Cards are drawn by their sorting order, among the canvases' own orders.
    /// </summary>
    public sealed class CardSpace : MonoBehaviour
    {
        public const float Plane = 10f;

        public Camera cam;
        public CardLibrary library;

        /// <summary>World units per screen unit at a distance from the camera.</summary>
        public float UnitAt(float distance) => 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 1080f;

        /// <summary>lift: how far toward the camera from the plane the canvases lie on.</summary>
        public Vector3 World(Vector2 at, float lift = 0f)
        {
            float z = Plane - lift, k = UnitAt(z);
            return cam.transform.TransformPoint(new Vector3(at.x * k, at.y * k, z));
        }

        /// <summary>The scale that makes a card this many screen units tall.</summary>
        public float Scale(float height, float lift = 0f) => height * UnitAt(Plane - lift) / Card3DView.Height;

        public CardView Create(string name, Transform parent = null)
        {
            var card = Card3DView.Create(library, parent != null ? parent : transform, name);
            var view = card.gameObject.AddComponent<CardView>();
            view.Card = card;
            view.space = this;
            view.Layer();
            return view;
        }
    }

    /// <summary>One card on screen, gliding toward where it was last told to be.</summary>
    public sealed class CardView : MonoBehaviour
    {
        public Card3DView Card { get; set; }
        internal CardSpace space;

        private Vector3 position, size = Vector3.one;
        private Quaternion rotation = Quaternion.identity;
        private bool placed;
        private int order;
        public float speed = 14f;
        /// <summary>Once it arrives at its target it is destroyed (a played card flying to the discard pile).</summary>
        public bool Leaving;
        private float left = 0.45f;

        public int Order
        {
            get => order;
            set
            {
                order = value;
                GetComponent<SortingGroup>().sortingOrder = value;
                var other = transform.Find("OtherFace");
                if (other != null) other.GetComponent<SortingGroup>().sortingOrder = value + 1;
            }
        }

        public void Layer()
        {
            int ui = LayerMask.NameToLayer("UI");
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ui;
        }

        public void Show(CardFaceState state)
        {
            Card.Show(state);
            Layer();
        }

        /// <summary>at: screen units from the middle; height: the card's height in screen units; roll: degrees.</summary>
        public void Go(Vector2 at, float height, float roll = 0f, float lift = 0f) =>
            GoWorld(space.World(at, lift), space.cam.transform.rotation * Quaternion.Euler(0, 0, roll), Vector3.one * space.Scale(height, lift));

        public void GoWorld(Vector3 p, Quaternion r, Vector3 s)
        {
            position = p;
            rotation = r;
            size = s;
            if (!placed) Snap();
        }

        public void Snap()
        {
            placed = true;
            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = size;
        }

        public void Preview(bool show, bool toTheLeft)
        {
            Card.PreviewOther(show);
            var other = transform.Find("OtherFace");
            if (other == null) return;
            if (show)
            {
                other.localPosition = new Vector3((toTheLeft ? -1 : 1) * Card3DView.Width * 0.92f, Card3DView.Height * 0.12f, -0.4f);
                other.GetComponent<SortingGroup>().sortingOrder = order + 1;
                Layer();
            }
        }

        private void Update()
        {
            float k = 1f - Mathf.Exp(-speed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, position, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, rotation, k);
            transform.localScale = Vector3.Lerp(transform.localScale, size, k);
            if (!Leaving) return;
            left -= Time.deltaTime;
            if (left <= 0f) Destroy(gameObject);
        }
    }

    /// <summary>An invisible four-cornered area that takes the pointer, for things drawn in perspective.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class QuadHit : Graphic, ICanvasRaycastFilter
    {
        private readonly Vector2[] corners = new Vector2[4];   // in this rect's own coordinates

        /// <summary>Corners in screen units from the middle, clockwise from the top left.</summary>
        public void SetCorners(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
            var max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
            var r = (RectTransform)transform;
            r.Put(UiKit.Center, (min.x + max.x) / 2, (min.y + max.y) / 2, max.x - min.x, max.y - min.y);
            var mid = (min + max) / 2;
            corners[0] = a - mid; corners[1] = b - mid; corners[2] = c - mid; corners[3] = d - mid;
            raycastTarget = true;
        }

        public bool IsRaycastLocationValid(Vector2 screen, Camera eventCamera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screen, eventCamera, out var p);
            bool inside = false;
            for (int i = 0, j = 3; i < 4; j = i++)
                if ((corners[i].y > p.y) != (corners[j].y > p.y) && p.x < (corners[j].x - corners[i].x) * (p.y - corners[i].y) / (corners[j].y - corners[i].y) + corners[i].x)
                    inside = !inside;
            return inside;
        }

        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
    }

    /// <summary>Pointer events for a piece of the screen, handed to whoever made it.</summary>
    public sealed class Pointable : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public Action<PointerEventData> Enter, Exit, Click, BeginDrag, Drag, EndDrag;
        public void OnPointerEnter(PointerEventData e) => Enter?.Invoke(e);
        public void OnPointerExit(PointerEventData e) => Exit?.Invoke(e);
        public void OnPointerClick(PointerEventData e) => Click?.Invoke(e);
        public void OnBeginDrag(PointerEventData e) => BeginDrag?.Invoke(e);
        public void OnDrag(PointerEventData e) => Drag?.Invoke(e);
        public void OnEndDrag(PointerEventData e) => EndDrag?.Invoke(e);

        public static Pointable On(Component c)
        {
            var p = c.GetComponent<Pointable>();
            return p != null ? p : c.gameObject.AddComponent<Pointable>();
        }
    }
}
