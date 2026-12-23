using System.Collections.Generic;
using System.Linq;
using Spire.Data;
using Spire.Engine;
using Spire.View.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>
    /// Everything between fights except the shop and the map: spoils and treasure over the whole window (they can be put
    /// aside to look at the room), the campfire, the people in the mystery rooms, and the end of the run.
    /// </summary>
    public sealed class RoomScreens : SpireScreen
    {
        private bool hidden;
        private string visit;

        /// <summary>The spoils are put aside.</summary>
        public bool Hidden => hidden;

        protected override void Build() { }

        public override void Refresh()
        {
            UiKit.Empty(root);
            UiKit.Empty(cardRoot);
            var st = app.State;
            var phase = st.Phase;
            if (phase == SpirePhase.Victory || phase == SpirePhase.Defeat) { End(st); return; }
            var me = app.MyRun;
            if (me == null) return;
            if (me.Waiting)
            {
                var box = Box("Waiting", 0, 0, 780, 170);
                Title(box, "You join at the next room", -18);
                Line(box, "Sub", "The party is busy. You will be with them as soon as they move on.", -86, 60, 22, UiKit.Ink);
                return;
            }

            var offer = st.Offers[app.Me] ?? new RoomOffer();
            string now = $"{st.Act}|{st.Pos?.Row}|{app.Me}|{phase}";
            if (now != visit) { visit = now; hidden = false; }

            switch (phase)
            {
                case SpirePhase.Reward: case SpirePhase.Chest: Spoils(st, offer); break;
                case SpirePhase.Rest: Camp(me, offer); break;
                case SpirePhase.Event: Meet(st, me, offer); break;
            }
            HeroChips(root);
        }

        // ------------------------------------------------------------ spoils and treasure

        private void Spoils(SpireState st, RoomOffer o)
        {
            bool chest = st.Phase == SpirePhase.Chest;
            bool done = st.Done[app.Me];
            if (hidden)
            {
                var box = Box("Put aside", 0, 300, 520, 190);
                Title(box, chest ? "Treasure" : "Spoils", -16);
                Line(box, "Sub", "Your choices are waiting.", -72, 34, 22, UiKit.Ink);
                var show = UiKit.Button(box, "btn-show", "Show my choices", 24, () => { hidden = false; Refresh(); });
                show.Rect().Put(UiKit.Bottom, 0, 18, 300, 52);
                return;
            }

            var dim = UiKit.Image(root, "Dim", new Color(0.02f, 0.012f, 0.03f, 0.88f), null, true);
            dim.rectTransform.Stretch();
            var title = UiKit.Label(dim.transform, "Title", chest ? "Treasure" : "Spoils", 60, UiKit.Gold, TextAlignmentOptions.Center, true);
            title.rectTransform.Put(UiKit.Center, 0, 420, 900, 72);
            string gold = chest ? $"🪙 {o.Gold} gold for everyone."
                        : $"🪙 {o.Gold} gold" + (o.Potion != null ? $" · you found a {SpireCatalog.Potions[o.Potion].Name} {SpireCatalog.Potions[o.Potion].Icon}" : "")
                          + (st.NextAct ? " · the party heals 40% before the next act" : "");
            Text(dim.transform, "Gold", gold, 0, 362, 1500, 36, 27, UiKit.Ink);
            var hide = UiKit.Button(dim.transform, "btn-hide", "Hide ✕", 22, () => { hidden = true; Refresh(); });
            hide.Rect().Put(UiKit.TopRight, -20, -76, 150, 46);

            if (!chest)
            {
                Text(dim.transform, "Cards head", o.TookCard ? "Card taken." : "Take one card, or none", 0, 310, 900, 34, 25, UiKit.Dim);
                if (!o.TookCard)
                    for (int i = 0; i < o.Cards.Count; i++)
                    {
                        var at = new Vector2((i - (o.Cards.Count - 1) / 2f) * 340f, 92);
                        string id = o.Cards[i];
                        int order = 20 + i * 2;
                        var view = app.Cards.Create("card-" + i, cardRoot);
                        view.Order = order;
                        view.Show(CardFaceState.Of(SpireCatalog.Card(id)));
                        view.Go(at, 400);
                        var hit = UiKit.Image(dim.transform, "card-" + i, Color.clear, null, true);
                        hit.rectTransform.Put(UiKit.Center, at.x, at.y, 300, 400);
                        var p = Pointable.On(hit);
                        p.Enter = _ => { view.Order = 40; view.Go(at, 424, 0, 0.3f); };
                        p.Exit = _ => { view.Order = order; view.Go(at, 400); };
                        p.Click = _ => app.Room("card", id);
                    }
            }

            float y = chest ? 90 : -242;
            if (o.Relics.Count > 0 && !o.TookRelic)
            {
                Text(dim.transform, "Relics head", "Choose a relic", 0, y + 92, 900, 34, 25, UiKit.Dim);
                for (int i = 0; i < o.Relics.Count; i++)
                {
                    var relic = SpireCatalog.Relic(o.Relics[i]);
                    string id = o.Relics[i];
                    var b = UiKit.Button(dim.transform, "relic-" + id, "", 20, () => app.Room("relic", id));
                    b.Rect().Put(UiKit.Center, (i - (o.Relics.Count - 1) / 2f) * 500f, y, 480, 138);
                    b.interactable = !done;
                    b.Caption().gameObject.SetActive(false);
                    var icon = UiKit.Label(b.transform, "Icon", relic.Icon, 58, UiKit.Ink);
                    icon.rectTransform.Put(UiKit.Left, 10, 0, 86, 90);
                    var name = UiKit.Label(b.transform, "Name", relic.Name, 25, UiKit.Gold, TextAlignmentOptions.BottomLeft, true);
                    name.rectTransform.Put(UiKit.TopLeft, 108, -10, 358, 34);
                    var text = UiKit.Label(b.transform, "Text", relic.Text, 20, UiKit.Ink, TextAlignmentOptions.TopLeft);
                    text.rectTransform.Put(UiKit.TopLeft, 108, -48, 358, 80);
                    text.enableAutoSizing = true;
                    text.fontSizeMin = 13;
                    text.fontSizeMax = 20;
                }
            }
            else if (chest) Text(dim.transform, "Relic taken", "Relic taken.", 0, y, 900, 36, 27, UiKit.Dim);

            Foot(st, dim.transform, 0, -420);
        }

        // ------------------------------------------------------------ the campfire

        private void Camp(PlayerRun me, RoomOffer o)
        {
            var st = app.State;
            bool done = st.Done[app.Me];
            var box = Box("Camp", 300, 270, 620, 350);   // beside the party, above the fire
            Title(box, "Camp", -16);
            if (o.CampUsed) Line(box, "Sub", "You are rested.", -100, 40, 26, UiKit.Ink);
            else
            {
                if (o.CampDid != null) Line(box, "Ember", "🏕️ Campfire Ember: you can do the other one too.", -74, 32, 22, UiKit.Gold);
                var choices = new List<(string name, string label, string note, System.Action act)>();
                if (o.CampDid != "heal") choices.Add(("btn-heal", "Rest", $"Heal 30% of your health ({me.Hp}/{me.MaxHp})", () => app.Room("heal")));
                if (o.CampDid != "train") choices.Add(("btn-train", "Train", "Upgrade one card", Train));
                for (int i = 0; i < choices.Count; i++)
                {
                    var choice = choices[i];
                    var b = UiKit.Button(box, choice.name, $"{choice.label}\n<size=62%>{choice.note}</size>", 34, choice.act);
                    b.Rect().Put(UiKit.Top, (i - (choices.Count - 1) / 2f) * 292f, -114, 278, 110);
                    b.interactable = !done;
                }
            }
            if (!string.IsNullOrEmpty(app.LastMessage)) Line(box, "Result", app.LastMessage, -236, 34, 23, UiKit.Green);
            Foot(st, box, 0, -138);
        }

        private void Train() => PickFromDeck("Choose a card to upgrade", true, c => !c.Upgraded, i => app.Room("upgrade", i.ToString()));

        /// <summary>The hero's deck by name; only the cards that may be chosen are lit.</summary>
        internal void PickFromDeck(string title, bool upgraded, System.Func<DeckCard, bool> may, System.Action<int> picked)
        {
            var deck = app.MyRun.Deck;
            var order = Enumerable.Range(0, deck.Count).OrderBy(i => SpireCatalog.Card(deck[i].Id).Face.Name, System.StringComparer.Ordinal).ToList();
            app.Grid.Pick(title, order.Select(i => CardFaceState.Of(SpireCatalog.Card(deck[i].Id), false, upgraded || deck[i].Upgraded)).ToList(),
                          k => may(deck[order[k]]), k => picked(order[k]));
        }

        // ------------------------------------------------------------ the people in the mystery rooms

        private void Meet(SpireState st, PlayerRun me, RoomOffer o)
        {
            var meet = SpireCatalog.Events.Find(st.EventId);
            if (meet == null) return;
            bool done = st.Done[app.Me], answered = !string.IsNullOrEmpty(o.Message);
            float options = answered ? 112 : meet.Options.Length * 70;
            float height = 210 + options + 92;
            var box = Box("Meeting", 236, 470 - height / 2f, 640, height);   // between the party and whoever they met
            Title(box, meet.Name, -14);
            var quote = Line(box, "Quote", "<i>" + meet.Text + "</i>", -72, 124, 24, UiKit.Ink);
            quote.enableAutoSizing = true;
            quote.fontSizeMin = 16;
            quote.fontSizeMax = 24;
            if (answered) Line(box, "Result", o.Message, -208, 96, 26, UiKit.Gold);
            else
                for (int i = 0; i < meet.Options.Length; i++)
                {
                    int option = i;
                    var def = meet.Options[i];
                    var b = UiKit.Button(box, "opt-" + i, def.Label, 23, () =>
                    {
                        if (def.PicksStarterCard) PickFromDeck("Choose a starter card to hand over", false, RunRules.IsStarter, k => app.Room("opt", option + ":" + k));
                        else app.Room("opt", option.ToString());
                    });
                    b.Rect().Put(UiKit.Top, 0, -206 - i * 70, 600, 62);
                    b.interactable = !done && RunRules.EventCanChoose(st, me, i);
                }
            Foot(st, box, 0, -height / 2f + 48);
        }

        // ------------------------------------------------------------ the end

        private void End(SpireState st)
        {
            bool won = st.Phase == SpirePhase.Victory;
            var dim = UiKit.Image(root, "Dim", new Color(0.02f, 0.01f, 0.025f, 0.76f), null, true);
            dim.rectTransform.Stretch();
            var title = UiKit.Label(dim.transform, "Title", won ? "The spire is conquered!" : "The party has fallen", 72, won ? UiKit.Gold : UiKit.Red, TextAlignmentOptions.Center, true);
            title.rectTransform.Put(UiKit.Center, 0, 330, 1700, 100);
            var ids = app.InOrder(st.Players.Keys).ToList();   // as they joined, so Hero 10 is last
            for (int i = 0; i < ids.Count; i++)
            {
                var p = st.Players[ids[i]];
                string relics = string.Join(" ", p.Relics.Select(r => SpireCatalog.Relic(r).Icon));
                Text(dim.transform, "hero-" + ids[i], $"<b>{p.Name}</b> · {SpireCatalog.Classes[p.Cls].Name} · ❤️ {p.Hp}/{p.MaxHp} · {p.Deck.Count} cards · 🪙 {p.Gold}  {relics}",
                     0, 210 - i * 52, 1700, 46, 28, UiKit.Ink);
            }
            var again = UiKit.Button(dim.transform, "btn-newrun", "New run", 34, () => app.NewRun(), new Color32(0x6e, 0x22, 0x1c, 250));
            again.Rect().Put(UiKit.Center, 0, -330, 320, 76);
            again.interactable = app.Session.IsHost;
            if (!app.Session.IsHost) Text(dim.transform, "Host", "Waiting for the host to start a new run.", 0, -394, 900, 36, 24, UiKit.Dim);
        }

        // ------------------------------------------------------------ blocks

        /// <summary>Continue, or who the party is still waiting for.</summary>
        private void Foot(SpireState st, Transform parent, float x, float y)
        {
            if (!st.Done[app.Me])
            {
                var go = UiKit.Button(parent, "btn-done", "Continue", 28, () => app.Room("done"), new Color32(0x6e, 0x22, 0x1c, 250));
                go.Rect().Put(UiKit.Center, x, y, 260, 58);
                return;
            }
            var wait = app.InOrder(st.Players.Keys).Where(app.Waits).Select(id => st.Players[id].Name).ToList();
            Text(parent, "Waiting", $"Waiting for {(wait.Count > 0 ? string.Join(", ", wait) : "the party")}…", x, y, 800, 40, 24, UiKit.Dim);
        }

        private RectTransform Box(string name, float x, float y, float width, float height)
        {
            var box = UiKit.Panel(root, name, new Color(0.085f, 0.06f, 0.1f, 0.94f));
            box.rectTransform.Put(UiKit.Center, x, y, width, height);
            return box.rectTransform;
        }

        private static void Title(Transform box, string words, float y)
        {
            var t = UiKit.Label(box, "Title", words, 42, UiKit.Gold, TextAlignmentOptions.Center, true);
            t.rectTransform.Put(UiKit.Top, 0, y, ((RectTransform)box).sizeDelta.x - 40, 52);
        }

        private static TextMeshProUGUI Line(Transform box, string name, string words, float y, float height, float size, Color colour)
        {
            var t = UiKit.Label(box, name, words, size, colour);
            t.rectTransform.Put(UiKit.Top, 0, y, ((RectTransform)box).sizeDelta.x - 60, height);
            return t;
        }

        private static void Text(Transform parent, string name, string words, float x, float y, float width, float height, float size, Color colour)
        {
            var t = UiKit.Label(parent, name, words, size, colour);
            t.rectTransform.Put(UiKit.Center, x, y, width, height);
        }
    }
}
