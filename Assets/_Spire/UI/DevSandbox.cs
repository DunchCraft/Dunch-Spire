using System;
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
    /// <summary>F3: skip to any fight or room and hand out any card, relic or potion. The host's, and shared by the party.</summary>
    public sealed class DevSandbox : SpireScreen
    {
        private static readonly string[] Tabs = { "Fights", "Rooms", "Cards", "Relics", "Gifts" };
        private int tab;
        private string said = "";   // what the last gift did, shown here so no note lies over the buttons

        protected override void Build() { }

        public override void Refresh()
        {
            UiKit.Empty(root);
            if (!app.Session.IsHost) { Show(false); return; }
            var dim = UiKit.Image(root, "Dim", new Color(0.02f, 0.01f, 0.03f, 0.85f), null, true);
            dim.rectTransform.Stretch();
            var box = UiKit.Panel(dim.transform, "Box", new Color(0.07f, 0.07f, 0.11f, 0.98f), UiKit.Blue * 0.7f);
            box.rectTransform.Put(UiKit.Center, 0, 0, 1500, 940);
            var hero = app.State.Players[app.Me];
            var title = UiKit.Label(box.transform, "Title", "Sandbox" + (hero != null ? $" · gifts go to {hero.Name}" : ""), 34, UiKit.Blue, TextAlignmentOptions.Left, true);
            title.rectTransform.Put(UiKit.TopLeft, 24, -16, 900, 46);
            var answer = UiKit.Label(box.transform, "Said", said, 24, UiKit.Gold, TextAlignmentOptions.Right);
            answer.rectTransform.Put(UiKit.TopRight, -220, -20, 520, 38);
            var close = UiKit.Button(box.transform, "btn-dev-close", "Close (F3)", 22, () => Show(false));
            close.Rect().Put(UiKit.TopRight, -20, -16, 180, 46);
            for (int i = 0; i < Tabs.Length; i++)
            {
                int which = i;
                var b = UiKit.Button(box.transform, "dev-tab-" + i, Tabs[i], 24, () => { tab = which; Refresh(); }, tab == i ? new Color32(0x2c, 0x3e, 0x5c, 250) : UiKit.Raised);
                b.Rect().Put(UiKit.TopLeft, 24 + i * 194, -72, 186, 48);
            }

            var page = box.transform;
            bool running = app.State.Phase != SpirePhase.Lobby && app.State.Phase != SpirePhase.Victory && app.State.Phase != SpirePhase.Defeat;
            if ((tab == 0 || tab == 1) && !running) { Note(page, "Start a run first.", -200); return; }
            if (tab >= 2 && hero == null) { Note(page, "Pick a class first.", -200); return; }
            switch (tab)
            {
                case 0:
                    Note(page, "Bosses", -138);
                    Grid(page, -176, 4, SpireCatalog.Enemies.All.Where(e => e.IsBoss).Select(e => ("dev-boss-" + e.Id, e.Name, (Action)(() => Go("boss", e.Id)))));
                    Note(page, "Elites", -440);
                    Grid(page, -478, 4, SpireCatalog.Enemies.All.Where(e => e.IsElite).Select(e => ("dev-elite-" + e.Id, e.Name, (Action)(() => Go("elite", e.Id)))));
                    break;
                case 1:
                    var rooms = new List<(string, string, Action)>
                    {
                        ("dev-shop", "🛒 The Fence", () => Go("shop")), ("dev-rest", "🏕️ Camp", () => Go("rest")), ("dev-chest", "🎁 Treasure", () => Go("chest")),
                        ("dev-act-1", "Act 1 map", () => Go("act", "1")), ("dev-act-2", "Act 2 map", () => Go("act", "2")), ("dev-act-3", "Act 3 map", () => Go("act", "3"))
                    };
                    Grid(page, -150, 4, rooms);
                    Note(page, "Meetings", -330);
                    Grid(page, -368, 4, SpireCatalog.Events.All.Select(e => ("dev-event-" + e.Id, e.Name, (Action)(() => Go("event", e.Id)))));
                    break;
                case 2:
                    Note(page, "Choose whose cards to look through. The card you pick joins the deck (and the hand, in a fight).", -138);
                    var kinds = SpireCatalog.Cards.All.Select(c => c.Face.Cls ?? "").Distinct().OrderBy(k => k == hero.Cls ? "" : "z" + k, StringComparer.Ordinal);
                    Grid(page, -186, 5, kinds.Select(k => ("dev-cards-" + k, SpireCatalog.Classes.Find(k)?.Name ?? (k.Length == 0 ? "Shared" : k), (Action)(() => Cards(k)))));
                    break;
                case 3:
                    Grid(page, -140, 5, SpireCatalog.Relics.All.Select(r => ("dev-relic-" + r.Id, $"{r.Icon} {r.Name}", (Action)(() => Give("relic", r.Id)))), 42);
                    break;
                default:
                    Grid(page, -150, 4, SpireCatalog.Potions.All.Select(p => ("dev-potion-" + p.Id, $"{p.Icon} {p.Name}", (Action)(() => Give("potion", p.Id)))));
                    Grid(page, -340, 4, new (string, string, Action)[]
                    {
                        ("dev-gold", "🪙 +500 gold", () => Give("gold")), ("dev-heal", "❤️ Heal the party", () => Give("heal")), ("dev-weaken", "Enemies to 1 health", () => Give("weaken"))
                    });
                    break;
            }
        }

        private static void Note(Transform page, string words, float y)
        {
            var t = UiKit.Label(page, "Note", words, 22, UiKit.Dim, TextAlignmentOptions.Left);
            t.rectTransform.Put(UiKit.TopLeft, 26, y, 1440, 32);
        }

        private static void Grid(Transform page, float top, int across, IEnumerable<(string Name, string Words, Action Click)> items, float high = 56)
        {
            float wide = (1452f - (across - 1) * 8) / across;
            int i = 0;
            foreach (var item in items)
            {
                var b = UiKit.Button(page, item.Name, item.Words, 20, item.Click);
                b.Rect().Put(UiKit.TopLeft, 24 + i % across * (wide + 8), top - i / across * (high + 6), wide, high);
                i++;
            }
        }

        private void Cards(string kind)
        {
            var cards = SpireCatalog.Cards.All.Where(c => (c.Face.Cls ?? "") == kind).OrderBy(c => c.Face.Name, StringComparer.Ordinal).ToList();
            Show(false);
            app.Grid.Pick("Pick a card to add", cards.Select(c => CardFaceState.Of(c)).ToList(), _ => true, i => Give("card", cards[i].Face.Id));
        }

        private bool Send(string what, string target) =>
            app.Session.Submit(new SpireCommand { Kind = CommandKind.Dev, Arg = what, Target = target, Player = app.Me });

        private void Give(string what, string target = null)
        {
            var name = what == "card" ? SpireCatalog.Card(target).Face.Name : what == "relic" ? SpireCatalog.Relics[target].Name : what == "potion" ? SpireCatalog.Potions[target].Name : what;
            bool done = Send(what, target);
            said = done ? "Done: " + name : "That cannot be done here.";
            if (Visible) Refresh();
            else app.Toasts.Say(said);
        }

        private void Go(string what, string target = null)
        {
            Show(false);
            if (!Send(what, target)) app.Toasts.Say("That cannot be done here.");
        }
    }
}
