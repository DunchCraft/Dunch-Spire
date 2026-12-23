using System;
using System.Collections.Generic;
using Spire.View.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>A sheet of cards over everything: a pile or a deck to look through, one to pick, or several to set aside.</summary>
    public sealed class CardGridModal : SpireScreen
    {
        private const int Across = 6, Down = 2;
        private const float CardHeight = 312f, StepX = 262f, StepY = 344f;

        private string title = "";
        private List<CardFaceState> faces = new List<CardFaceState>();
        private Action<int> pick;
        private Action<List<int>> done;
        private Func<int, bool> allowed;
        private Func<int, string> confirm;
        private readonly HashSet<int> chosen = new HashSet<int>();
        private int page;

        public int Count => faces.Count;
        public string Title => title;

        protected override void Build() { }

        /// <summary>Look through cards; with pick, choosing one closes the sheet and hands back its place in the list.</summary>
        public void Open(string heading, List<CardFaceState> cards, Action<int> picked = null)
        {
            title = heading;
            faces = cards;
            pick = picked;
            done = null;
            allowed = null;
            confirm = null;
            page = 0;
            chosen.Clear();
            Show(true);
        }

        /// <summary>Choose one card among those that may be chosen; the others are greyed.</summary>
        public void Pick(string heading, List<CardFaceState> cards, Func<int, bool> may, Action<int> picked)
        {
            for (int i = 0; i < cards.Count; i++) if (!may(i)) cards[i].Unplayable = true;
            Open(heading, cards, picked);
            allowed = may;
        }

        public bool May(int index) => allowed == null || allowed(index);

        /// <summary>Mark any number of cards, then confirm. The sheet cannot be closed any other way.</summary>
        public void OpenToggle(string heading, List<CardFaceState> cards, Func<int, string> confirmLabel, Action<List<int>> confirmed)
        {
            Open(heading, cards);
            done = confirmed;
            confirm = confirmLabel;
            Refresh();
        }

        public void Close() => Show(false);

        public override void Refresh()
        {
            UiKit.Empty(root);
            UiKit.Empty(cardRoot);
            var dim = UiKit.Image(root, "Dim", new Color(0.02f, 0.01f, 0.03f, 0.9f), null, true);
            dim.rectTransform.Stretch();
            var heading = UiKit.Label(dim.transform, "Title", title, 40, UiKit.Gold, TextAlignmentOptions.Center, true);
            heading.rectTransform.Put(UiKit.Top, 0, -128, 1700, 56);   // below a fight's party rows

            int per = Across * Down, pages = Mathf.Max(1, Mathf.CeilToInt(faces.Count / (float)per));
            page = Mathf.Clamp(page, 0, pages - 1);
            int count = Mathf.Min(per, faces.Count - page * per);
            for (int i = 0; i < count; i++)
            {
                int index = page * per + i, row = i / Across, inRow = Mathf.Min(Across, count - row * Across);
                var at = new Vector2((i % Across - (inRow - 1) / 2f) * StepX, (count > Across ? 160 - row * StepY : -10));

                if (chosen.Contains(index))
                {
                    var mark = UiKit.Image(dim.transform, "mark " + index, new Color(1f, 0.25f, 0.2f, 0.9f), UiKit.Glow);
                    mark.rectTransform.Put(UiKit.Center, at.x, at.y, CardHeight * 1.05f, CardHeight * 1.3f);
                }
                var view = app.Cards.Create("grid " + index, cardRoot);
                view.Order = 310 + i * 2;
                view.Show(faces[index]);
                view.Go(at, CardHeight);

                var hit = UiKit.Image(dim.transform, "grid-" + index, Color.clear, null, true);
                hit.rectTransform.Put(UiKit.Center, at.x, at.y, CardHeight * 1024f / 1365f, CardHeight);
                var p = Pointable.On(hit);
                p.Enter = _ => { view.Order = 340; view.Go(at, CardHeight * 1.09f, 0, 0.3f); };
                p.Exit = _ => { view.Order = 310 + index % per * 2; view.Go(at, CardHeight); };
                p.Click = _ => Clicked(index);
            }
            if (faces.Count == 0)
            {
                var none = UiKit.Label(dim.transform, "Empty", "No cards here.", 32, UiKit.Dim);
                none.rectTransform.Put(UiKit.Center, 0, 0, 600, 50);
            }

            if (pages > 1)
            {
                var back = UiKit.Button(dim.transform, "btn-page-back", "◀", 34, () => { page--; Refresh(); });
                back.Rect().Put(UiKit.Bottom, -190, 36, 90, 60);
                back.interactable = page > 0;
                var next = UiKit.Button(dim.transform, "btn-page-next", "▶", 34, () => { page++; Refresh(); });
                next.Rect().Put(UiKit.Bottom, 190, 36, 90, 60);
                next.interactable = page < pages - 1;
                var label = UiKit.Label(dim.transform, "Page", $"Page {page + 1}/{pages}", 26, UiKit.Dim);
                label.rectTransform.Put(UiKit.Bottom, 0, 96, 200, 30);
            }

            if (done != null)
            {
                var ok = UiKit.Button(dim.transform, "btn-grid-done", confirm(chosen.Count), 30, Confirm, new Color32(0x2c, 0x4a, 0x22, 250));
                ok.Rect().Put(UiKit.Bottom, 0, 30, 300, 62);
            }
            else
            {
                var close = UiKit.Button(dim.transform, "btn-grid-close", pick != null ? "Cancel" : "Close", 28, Close);
                close.Rect().Put(UiKit.Bottom, 0, 30, 240, 60);
            }
        }

        private void Clicked(int index)
        {
            if (done != null)
            {
                if (!chosen.Remove(index)) chosen.Add(index);
                app.Sound.Effect("click");
                Refresh();
            }
            else if (pick != null && May(index))
            {
                var then = pick;
                Close();
                then(index);
            }
        }

        private void Confirm()
        {
            var picked = new List<int>(chosen);
            picked.Sort();
            var then = done;
            Close();
            then(picked);
        }

        public override void Show(bool show)
        {
            if (!show)
            {
                Tooltip.Current?.Clear();
                if (cardRoot != null) UiKit.Empty(cardRoot);
            }
            base.Show(show);
        }
    }
}
