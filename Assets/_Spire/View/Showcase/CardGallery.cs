using System.Collections.Generic;
using Spire.Data;
using Spire.Engine;
using Spire.View.Cards;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Spire.View
{
    /// <summary>
    /// A table of cards to look at: first one page showing every frame, rarity and state, then every card face in
    /// order. The pointer leans a card and shows a Priest card's other face; a click turns it over.
    /// </summary>
    public sealed class CardGallery : MonoBehaviour
    {
        public CardLibrary library;
        public Camera view;

        public const int Columns = 7, Rows = 3;
        private const float CellWidth = 2.28f, CellHeight = 3.06f;

        private sealed class Slot
        {
            public Card3DView Card;
            public Vector2 Rest;          // the lean it holds when the pointer is elsewhere
            public bool KeepsPreview;
        }

        private readonly List<Slot> slots = new List<Slot>();
        private List<(CardDef def, bool shadow)> all;
        private int page = -1;            // -1: the sample page
        private bool upgraded;

        public IEnumerable<Card3DView> Cards
        {
            get { foreach (var s in slots) if (s.Card.gameObject.activeSelf) yield return s.Card; }
        }

        private void Start() => ShowSample();

        private List<(CardDef, bool)> All
        {
            get
            {
                if (all != null) return all;
                all = new List<(CardDef, bool)>();
                foreach (var c in SpireCatalog.Cards.All)
                {
                    all.Add((c, false));
                    if (c.Shadow != null) all.Add((c, true));
                }
                return all;
            }
        }

        private Card3DView Take(int index, int column, int row)
        {
            while (slots.Count <= index)
            {
                var card = Card3DView.Create(library, transform, "Card " + slots.Count);
                card.GetComponent<SortingGroup>().sortingOrder = slots.Count * 2;
                slots.Add(new Slot { Card = card });
            }
            var slot = slots[index];
            slot.Card.gameObject.SetActive(true);
            slot.Card.transform.localPosition = new Vector3((column - (Columns - 1) / 2f) * CellWidth, ((Rows - 1) / 2f - row) * CellHeight, 0);
            slot.Card.PreviewOther(false);
            slot.Card.Lean(Vector2.zero);
            slot.Rest = Vector2.zero;
            slot.KeepsPreview = false;
            return slot.Card;
        }

        private void HideFrom(int count)
        {
            for (int i = count; i < slots.Count; i++) slots[i].Card.gameObject.SetActive(false);
        }

        /// <summary>The first card of a class that satisfies the wish, else any card of the class.</summary>
        private static CardDef Pick(string cls, System.Func<CardFace, bool> wish)
        {
            CardDef any = null;
            foreach (var c in SpireCatalog.Cards.All)
            {
                if (c.Face.Cls != cls) continue;
                any ??= c;
                if (wish(c.Face)) return c;
            }
            return any;
        }

        private static int Needs(CardFace f)
        {
            int n = 0;
            if (f.ResourceCost != null) foreach (var r in f.ResourceCost) n += r.Amount;
            return n;
        }

        public void ShowSample()
        {
            page = -1;
            int n = 0;

            Card3DView Put(int column, int row, CardFaceState state, Vector2 lean = default)
            {
                var card = Take(n, column, row);
                card.Show(state);
                card.Lean(lean);
                slots[n].Rest = lean;
                n++;
                return card;
            }

            CardDef Of(string cls, int rarity, int needs) => Pick(cls, f => f.Rarity == rarity && Needs(f) >= needs);

            // every frame, across the rarities
            Put(0, 0, CardFaceState.Of(Of("warrior", 3, 1)), new Vector2(0.45f, 0.25f));
            Put(1, 0, CardFaceState.Of(Of("mage", 2, 1)));
            Put(2, 0, CardFaceState.Of(Of("rogue", 1, 1)));
            Put(3, 0, CardFaceState.Of(Of("shaman", 0, 0)));
            Put(4, 0, CardFaceState.Of(Of("cleric", 2, 0)));
            Put(5, 0, CardFaceState.Of(Of("barbarian", 3, 1)), new Vector2(-0.4f, 0.2f));
            Put(6, 0, CardFaceState.Of(Of("warlock", 1, 1)));
            Put(0, 1, CardFaceState.Of(Of("monk", 2, 1)));
            Put(1, 1, CardFaceState.Of(Pick("dk", f => f.ResourceCost != null && f.ResourceCost.Length > 1)));
            Put(2, 1, CardFaceState.Of(Of("spellblade", 2, 1)));
            Put(3, 1, CardFaceState.Of(SpireCatalog.Cards.Find("pa_guardian_p") ?? Of("paladin", 3, 1)), new Vector2(0.3f, -0.3f));
            Put(4, 1, CardFaceState.Of(Pick("cleric", f => f.Rarity == 3), shadowForm: true));
            Put(5, 1, CardFaceState.Of(SpireCatalog.Cards["x_madness"]));
            var stuck = CardFaceState.Of(Of("warlock", 3, 2));
            stuck.Unplayable = true;
            Put(6, 1, stuck);

            // the states
            Put(0, 2, CardFaceState.Of(Pick("warrior", f => f.Rarity == 3 && f.V.Length > 0 && f.V[0] != f.V2[0]), upgraded: true),
                new Vector2(0.35f, 0.15f));
            var echo = CardFaceState.Of(Of("mage", 1, 0));
            echo.EchoCopy = true;
            Put(1, 2, echo);
            var light = Put(2, 2, CardFaceState.Of(SpireCatalog.Cards["c_mend"]));
            light.PreviewOther(true);
            slots[n - 1].KeepsPreview = true;
            // column 3 is where the other face shows

            var raised = CardFaceState.Of(Pick("rogue", f => f.DamageIndices.Length > 0 && Needs(f) > 1 && f.Cost >= 1));
            raised.Live = new CombatRules.LiveDamage(3, 1);
            raised.Cost = raised.PrintedCost - 1;
            raised.Resources = Changed(raised.Face, -1);
            Put(4, 2, raised);
            var lowered = CardFaceState.Of(Pick("barbarian", f => f.DamageIndices.Length > 0 && Needs(f) >= 1 && f.Cost >= 1));
            lowered.Live = new CombatRules.LiveDamage(0, 0.75);
            lowered.Cost = lowered.PrintedCost + 1;
            lowered.Resources = Changed(lowered.Face, 1);
            Put(5, 2, lowered);
            Put(6, 2, CardFaceState.Of(Pick("monk", f => f.Cost == 0)));
            HideFrom(n);
        }

        private static List<ResourceAmount> Changed(CardFace face, int by)
        {
            var list = new List<ResourceAmount>();
            foreach (var r in face.ResourceCost)
            {
                int change = list.Count == 0 ? by : 0;
                list.Add(new ResourceAmount(r.Key, Mathf.Max(0, r.Amount + change)));
            }
            return list;
        }

        public void ShowPage(int number)
        {
            int per = Columns * Rows, pages = (All.Count + per - 1) / per;
            page = (number % pages + pages) % pages;
            int n = 0;
            for (; n < per && page * per + n < All.Count; n++)
            {
                var (def, shadow) = All[page * per + n];
                Take(n, n % Columns, n / Columns).Show(CardFaceState.Of(def, shadow, upgraded));
            }
            HideFrom(n);
        }

        private void Update()
        {
            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.rightArrowKey.wasPressedThisFrame) ShowPage(page + 1);
                if (keys.leftArrowKey.wasPressedThisFrame) ShowPage(page < 0 ? -1 : page - 1);
                if (keys.homeKey.wasPressedThisFrame) ShowSample();
                if (keys.uKey.wasPressedThisFrame && page >= 0) { upgraded = !upgraded; ShowPage(page); }
            }

            var mouse = Mouse.current;
            if (mouse == null || view == null) return;
            var ray = view.ScreenPointToRay(mouse.position.ReadValue());
            if (Mathf.Abs(ray.direction.z) < 1e-4f) return;
            Vector3 hit = ray.GetPoint(-ray.origin.z / ray.direction.z);
            foreach (var slot in slots)
            {
                var card = slot.Card;
                if (!card.gameObject.activeSelf) continue;
                Vector3 off = hit - card.transform.position;
                var at = new Vector2(off.x / (Card3DView.Width / 2), off.y / (Card3DView.Height / 2));
                bool over = Mathf.Abs(at.x) <= 1 && Mathf.Abs(at.y) <= 1;
                card.Lean(over ? at : slot.Rest);
                if (!slot.KeepsPreview && !card.IsTurning) card.PreviewOther(over);
                if (over && mouse.leftButton.wasPressedThisFrame && card.State.Other != null && !card.IsTurning)
                    card.TurnOver(new CardFaceState { Face = card.State.Other, Other = card.State.Face, Upgraded = card.State.Upgraded });
            }
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(12, Screen.height - 26, 900, 22),
                "Move over a card to tilt it · click a Priest card to turn it over · ← → all cards · U upgraded · Home the sample page");
        }
    }
}
