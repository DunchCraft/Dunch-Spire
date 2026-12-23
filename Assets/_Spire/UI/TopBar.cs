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
    /// <summary>The strip along the top: where the run is, the belt, the relics, debts, gold and the way to the deck and map.</summary>
    public sealed class TopBar : SpireScreen
    {
        private static readonly string[] MusicNames = { "Off", "Quiet", "On" };

        protected override void Build() { }

        public override void Refresh()
        {
            UiKit.Empty(root);
            var st = app.State;
            var p = app.MyRun;
            if (st.Phase == SpirePhase.Lobby || p == null) return;

            var bar = UiKit.Image(root, "Bar", new Color(0.055f, 0.04f, 0.07f, 0.93f), null, true);
            bar.rectTransform.Put(UiKit.Top, 0, 0, 1920, 60);
            var line = UiKit.Image(bar.transform, "Line", UiKit.Edge);
            line.rectTransform.Put(UiKit.Bottom, 0, 0, 1920, 2);

            string where = $"Act {st.Act}";
            if (st.Pos != null && st.Pos.Row >= 0) where += $" · Room {st.Pos.Row + 1}";
            if (st.Map != null) where += st.Pos != null && st.Pos.Node < 0 ? " · The boss" : $" · boss in {RunRules.RoomsToBoss(st)}+";
            var place = Text(bar.transform, "Where", where, 24, UiKit.Ink, 14, 300);
            place.fontStyle = FontStyles.Bold;

            // the potion belt
            int slots = CombatRules.PotionLimit(p);
            for (int i = 0; i < slots; i++)
            {
                int slot = i;
                var id = i < p.Potions.Count ? p.Potions[i] : null;
                var potion = id != null ? SpireCatalog.Potions[id] : null;
                var box = UiKit.Button(bar.transform, "potion-" + i, potion?.Icon ?? "", 26, () => app.UsePotion(slot), new Color32(0x1d, 0x26, 0x33, 250));
                box.Rect().Put(UiKit.Left, 322 + i * 50, 0, 46, 46);
                var hero = st.Combat?.Heroes[app.Me];
                box.interactable = potion != null && st.Phase == SpirePhase.Combat && hero != null && hero.Hp > 0 && !app.Busy;
                box.Tip(() => potion == null ? "An empty potion slot." : $"<b>{potion.Icon} {potion.Name}</b>\n{potion.Text}" + (st.Phase == SpirePhase.Combat ? "\nClick to drink." : ""));
            }

            // debts, investments and news are packed against the gold, and the relics keep what is left of them
            var pills = new List<(string Name, string Words, string Tip, Color Colour)>();
            if (p.Debt != null) pills.Add(("debt", $"🦈 Owe {RunRules.DebtDue(p)} in {Rooms(p.Debt.Rooms)}", "The Loan Shark collects when the rooms run out.", UiKit.Red));
            if (p.Invest != null) pills.Add(("invest", $"💰 Invested · {Rooms(p.Invest.Rooms)}", "The Moneylender pays out, or vanishes, when the rooms run out.", UiKit.Gold));
            if (p.News != null) pills.Add(("news", p.News.Length > 24 ? p.News.Substring(0, 2) + " News" : p.News, p.News, UiKit.Blue));
            float px = 1320 - pills.Sum(pill => PillWidth(pill.Words) + 6);

            // relics
            float x = 536;
            float step = p.Relics.Count > 0 ? Mathf.Min(41, ((pills.Count > 0 ? px - 8 : 1066) - x) / p.Relics.Count) : 41;
            for (int i = 0; i < p.Relics.Count; i++)
            {
                var relic = SpireCatalog.Relic(p.Relics[i]);
                var icon = UiKit.Label(bar.transform, "relic-" + relic.Id, relic.Icon, 29, UiKit.Ink);
                icon.rectTransform.Put(UiKit.Left, x + i * step, 0, 40, 46);
                icon.Tip(() => $"<b>{relic.Icon} {relic.Name}</b>\n{relic.Text}");
            }

            foreach (var pill in pills) Pill(bar.transform, ref px, pill.Name, pill.Words, pill.Tip, pill.Colour);

            var gold = Text(bar.transform, "Gold", $"🪙 {p.Gold}", 28, UiKit.Gold, 1326, 108);
            gold.fontStyle = FontStyles.Bold;

            Right(bar.transform, "btn-deck", $"Deck ({p.Deck.Count})", 1436, 122, () =>
                app.Grid.Open($"{p.Name}'s deck ({p.Deck.Count})",
                    p.Deck.OrderBy(c => SpireCatalog.Card(c.Id).Face.Name, System.StringComparer.Ordinal).Select(c => CardFaceState.Of(SpireCatalog.Card(c.Id), false, c.Upgraded)).ToList()));
            var map = Right(bar.transform, "btn-map", app.Map.Peeking ? "Close map" : "Map", 1564, 96, () => app.Map.Peek(!app.Map.Peeking));
            map.interactable = st.Phase != SpirePhase.Map && st.Map != null;
            var party = Right(bar.transform, "btn-party", "👥 " + app.Session.Seats.Count, 1666, 84, () => app.Players.Show(true));
            party.Tip(() => "Who is playing: invite friends, or stop waiting for someone.");
            var settings = Right(bar.transform, "btn-settings", "⚙", 1864, 46, () => app.Settings.Show(true));
            settings.Tip(() => "Settings (Esc)");
            Right(bar.transform, "btn-music", "♪ " + MusicNames[app.Sound.Level], 1756, 102, () =>
            {
                app.Sound.Level = (app.Sound.Level + 1) % 3;
                app.Sound.Want(st.Phase == SpirePhase.Combat ? (st.Combat.Kind == "boss" ? "boss" : "fight") : null);
                Refresh();
            });
        }

        private static string Rooms(int n) => n + (n == 1 ? " room" : " rooms");

        private static TextMeshProUGUI Text(Transform parent, string name, string words, float size, Color colour, float x, float width)
        {
            var t = UiKit.Label(parent, name, words, size, colour, TextAlignmentOptions.MidlineLeft);
            t.rectTransform.Put(UiKit.Left, x, 0, width, 46);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        private static Button Right(Transform parent, string name, string words, float x, float width, System.Action click)
        {
            var b = UiKit.Button(parent, name, words, 22, click);
            b.Rect().Put(UiKit.Left, x, 0, width, 44);
            return b;
        }

        private static float PillWidth(string words) => Mathf.Min(220, words.Length * 10.5f + 24);

        private static void Pill(Transform parent, ref float x, string name, string words, string tip, Color colour)
        {
            float width = PillWidth(words);
            var box = UiKit.Panel(parent, name, new Color(0.12f, 0.08f, 0.13f, 0.95f), colour * 0.8f);
            box.rectTransform.Put(UiKit.Left, x, 0, width, 38);
            var t = UiKit.Label(box.transform, "Text", words, 19, colour);
            t.rectTransform.Stretch(8, 0, 8, 0);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.enableAutoSizing = true;
            t.fontSizeMin = 13;
            t.fontSizeMax = 19;
            box.Tip(() => tip);
            x += width + 6;
        }
    }
}
