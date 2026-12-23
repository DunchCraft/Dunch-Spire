using UnityEngine;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>One screen of the game: its own canvas, and a place in the world for any 3D cards it lays out.</summary>
    public abstract class SpireScreen : MonoBehaviour
    {
        protected SpireGameApp app;
        protected Canvas canvas;
        protected RectTransform root;
        protected Transform cardRoot;

        public bool Visible => canvas != null && canvas.gameObject.activeSelf;

        public void Init(SpireGameApp owner, string screenName, int order)
        {
            app = owner;
            canvas = UiKit.Canvas(screenName, transform, owner.uiCamera, order);
            root = canvas.Rect();
            cardRoot = new GameObject(screenName + " cards").transform;
            cardRoot.SetParent(transform, false);
            Build();
            canvas.gameObject.SetActive(false);
            cardRoot.gameObject.SetActive(false);
        }

        protected abstract void Build();

        /// <summary>Redraws from the state. Called whenever it is shown and after anything changes.</summary>
        public abstract void Refresh();

        /// <summary>
        /// When several heroes share the screen: whose turn it is to choose, and a way to pass to another. They fill the
        /// bottom left corner, a second row starting above when the party is big.
        /// </summary>
        protected void HeroChips(Transform parent)
        {
            var st = app.State;
            if (app.Local.Count < 2) return;
            const float Wide = 150f, High = 44f;
            int place = 0;
            foreach (var id in app.InOrder(app.Local))
            {
                var p = st.Players[id];
                if (p == null) continue;
                string who = id;
                var chip = UiKit.Button(parent, "hero-" + id, $"{(id == app.Me ? "» " : "")}{p.Name}{(st.Done[id] ? " ✔" : "")}", 20, () => app.Control(who),
                                        id == app.Me ? new Color32(0x4a, 0x37, 0x1c, 248) : UiKit.Back);
                chip.Rect().Put(UiKit.BottomLeft, 14 + place % 5 * (Wide + 6), 14 + place / 5 * (High + 6), Wide, High);
                place++;
            }
        }

        public virtual void Show(bool show)
        {
            canvas.gameObject.SetActive(show);
            cardRoot.gameObject.SetActive(show);
            if (show) Refresh();
        }
    }
}
