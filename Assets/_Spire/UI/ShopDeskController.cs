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
    /// <summary>
    /// The Fence's black market. The painting is on the stage with the Fence standing in it; the table is drawn once more
    /// in front of him, and the goods lie on it: fifteen cards in the perspective of their slots, three relics on the
    /// cushions, four potions on the coasters and the removal plate. All spots are measured on the painting.
    /// </summary>
    public sealed class ShopDeskController : SpireScreen
    {
        private const float DeskWide = 2720f, DeskTall = 1530f, TableEdge = 768f, Tilt = 50f;
        private static readonly string[] Quotes =
        {
            "Take your time. The dungeon is not going anywhere.", "Everything is priced to move.",
            "No refunds once it has blood on it.", "A wise hero buys before the boss, not after."
        };

        /// <summary>Each card slot's corners on the painting: top left, top right, bottom right, bottom left.</summary>
        private static readonly int[][] Slots =
        {
            new[] { 414, 817, 551, 813, 483, 941, 341, 942 }, new[] { 594, 813, 726, 813, 672, 941, 531, 941 },
            new[] { 768, 813, 900, 813, 863, 940, 718, 941 }, new[] { 941, 814, 1075, 813, 1053, 941, 909, 941 },
            new[] { 1115, 815, 1250, 813, 1243, 940, 1098, 941 }, new[] { 1290, 815, 1425, 814, 1433, 941, 1289, 941 },
            new[] { 1465, 814, 1599, 813, 1625, 941, 1478, 941 }, new[] { 319, 971, 468, 971, 382, 1131, 223, 1132 },
            new[] { 507, 977, 661, 971, 595, 1131, 435, 1131 }, new[] { 706, 972, 854, 971, 808, 1131, 645, 1131 },
            new[] { 900, 972, 1048, 971, 1021, 1131, 858, 1131 }, new[] { 1093, 972, 1241, 972, 1234, 1131, 1071, 1131 },
            new[] { 1286, 972, 1436, 971, 1448, 1131, 1283, 1131 }, new[] { 1480, 972, 1631, 971, 1662, 1131, 1497, 1132 }
        };
        private static readonly int[] SaleSlot = { 1715, 870, 1870, 869, 1937, 1055, 1750, 1057 };
        private static readonly int[] Cushions = { 277, 1255, 584, 1255, 890, 1255 };
        private static readonly int[] Coasters = { 1246, 1272, 1462, 1272, 1681, 1272, 1898, 1272 };
        private static readonly Vector2 Plate = new Vector2(2275, 1245);

        private RectTransform peek, tags;
        private Canvas front;   // the price tags, over the cards
        private Transform peekCard;

        /// <summary>Cards lying on the desk right now.</summary>
        public int Laid { get; private set; }

        protected override void Build()
        {
            front = UiKit.Canvas("Shop front", transform, app.uiCamera, 40, false);
            tags = UiKit.Node("Tags", front.transform).Stretch();
            front.gameObject.SetActive(false);
        }

        public override void Show(bool show)
        {
            front.gameObject.SetActive(show);
            base.Show(show);
        }

        /// <summary>From a spot on the painting to screen units from the middle.</summary>
        private static Vector2 Ui(float x, float y) => new Vector2((x / DeskWide - 0.5f) * 1920f, (0.5f - y / DeskTall) * 1080f);

        public override void Refresh()
        {
            UiKit.Empty(root);
            UiKit.Empty(cardRoot);
            UiKit.Empty(tags);
            Laid = 0;
            var st = app.State;
            var me = app.MyRun;
            var shop = st.Offers[app.Me]?.Shop;

            // the table over the Fence's legs
            var table = UiKit.Picture(root, "Table", app.art.shopDesk);
            float share = 1f - TableEdge / DeskTall;
            table.uvRect = new Rect(0, 0, 1, share);
            table.rectTransform.Put(UiKit.Bottom, 0, 0, 1920, 1080 * share);

            if (me == null || me.Waiting || shop == null)
            {
                var wait = UiKit.Panel(root, "Waiting", UiKit.Back);
                wait.rectTransform.Put(UiKit.Center, 0, 0, 760, 130);
                var words = UiKit.Label(wait.transform, "Text", "You join at the next room.\nThe party is busy. You will be with them as soon as they move on.", 24, UiKit.Ink);
                words.rectTransform.Stretch(14, 10, 14, 10);
                return;
            }

            Info(st, me);
            peek = UiKit.Node("Peek", root);
            peek.Put(UiKit.TopRight, -14, -72, 392, 470);
            peekCard = new GameObject("Peek card").transform;
            peekCard.SetParent(cardRoot, false);
            Hint();

            int next = 0;
            for (int i = 0; i < shop.Cards.Count; i++)
            {
                var item = shop.Cards[i];
                bool sale = item.Sale;
                int slot = sale ? -1 : next++;
                if (!sale && slot >= Slots.Length) continue;
                Card(me, i, item, sale ? SaleSlot : Slots[slot], !sale && slot < 7);
            }
            for (int i = 0; i < shop.Relics.Count && i * 2 < Cushions.Length; i++) Relic(me, i, shop.Relics[i], Cushions[i * 2], Cushions[i * 2 + 1]);
            for (int i = 0; i < shop.Potions.Count && i * 2 < Coasters.Length; i++) Potion(me, i, shop.Potions[i], Coasters[i * 2], Coasters[i * 2 + 1]);
            Removal(me, shop);
            Foot(st);
        }

        private void Info(SpireState st, PlayerRun me)
        {
            var box = UiKit.Panel(root, "Info", new Color(0.08f, 0.06f, 0.035f, 0.9f), new Color32(0x6b, 0x5a, 0x3a, 255));
            bool said = !string.IsNullOrEmpty(app.LastMessage);
            box.rectTransform.Put(UiKit.TopLeft, 14, -72, 470, said ? 196 : 166);
            var title = UiKit.Label(box.transform, "Title", "The Fence's black market", 29, UiKit.Gold, TextAlignmentOptions.TopLeft, true);
            title.rectTransform.Put(UiKit.TopLeft, 16, -12, 440, 38);
            int k = Mathf.Max(0, st.Pos != null ? st.Pos.Row : 0) + Mathf.Max(0, st.Pos != null ? st.Pos.Node : 0);
            var quote = UiKit.Label(box.transform, "Quote", "<i>\"" + Quotes[k % Quotes.Length] + "\"</i>", 21, UiKit.Ink, TextAlignmentOptions.TopLeft);
            quote.rectTransform.Put(UiKit.TopLeft, 16, -56, 440, 62);
            var gold = UiKit.Label(box.transform, "Gold", $"You have 🪙 {me.Gold}", 25, UiKit.Gold, TextAlignmentOptions.TopLeft, true);
            gold.rectTransform.Put(UiKit.TopLeft, 16, -122, 440, 34);
            if (!said) return;
            var message = UiKit.Label(box.transform, "Message", app.LastMessage, 20, UiKit.Green, TextAlignmentOptions.TopLeft);
            message.rectTransform.Put(UiKit.TopLeft, 16, -158, 440, 28);
            message.enableAutoSizing = true;
            message.fontSizeMin = 13;
            message.fontSizeMax = 20;
        }

        // ------------------------------------------------------------ the goods

        /// <summary>
        /// Lays a card on the table plane so that it covers the slot: the slot's corners are cast back onto a plane tipped
        /// away from the eye, and the card is turned, stretched and turned again to fit them.
        /// </summary>
        private void Lay(string name, CardFaceState face, int[] q, int order, out Vector2 centre)
        {
            var corners = new[] { Ui(q[0], q[1]), Ui(q[2], q[3]), Ui(q[4], q[5]), Ui(q[6], q[7]) };
            centre = (corners[0] + corners[1] + corners[2] + corners[3]) / 4f;
            float k = app.Cards.UnitAt(1f), t = Tilt * Mathf.Deg2Rad;
            var normal = new Vector3(0, Mathf.Sin(t), -Mathf.Cos(t));
            var up = new Vector3(0, Mathf.Cos(t), Mathf.Sin(t));
            var origin = new Vector3(centre.x * k, centre.y * k, 1f) * (CardSpace.Plane - 0.6f);
            Vector2 OnDesk(Vector2 p)
            {
                var ray = new Vector3(p.x * k, p.y * k, 1f);
                var v = ray * (Vector3.Dot(origin, normal) / Vector3.Dot(ray, normal)) - origin;
                return new Vector2(v.x, Vector3.Dot(v, up));
            }
            Vector2 tl = OnDesk(corners[0]), tr = OnDesk(corners[1]), br = OnDesk(corners[2]), bl = OnDesk(corners[3]);
            var across = ((tr + br) - (tl + bl)) / 2f * (0.97f / Card3DView.Width);
            var upward = ((tl + tr) - (bl + br)) / 2f * (0.97f / Card3DView.Height);

            // the 2x2 map from card to table, split into turn * stretch * turn
            float e = (across.x + upward.y) / 2f, f = (across.x - upward.y) / 2f, g = (across.y + upward.x) / 2f, h = (across.y - upward.x) / 2f;
            float big = Mathf.Sqrt(e * e + h * h), small = Mathf.Sqrt(f * f + g * g);
            float a1 = Mathf.Atan2(g, f), a2 = Mathf.Atan2(h, e);
            float first = (a2 - a1) / 2f * Mathf.Rad2Deg, last = (a2 + a1) / 2f * Mathf.Rad2Deg;
            float sx = big + small, sy = big - small;

            var cam = app.uiCamera.transform;
            var outer = new GameObject(name + " spot").transform;
            outer.SetParent(cardRoot, false);
            outer.SetPositionAndRotation(cam.TransformPoint(origin), cam.rotation * Quaternion.Euler(Tilt, 0, 0) * Quaternion.Euler(0, 0, last));
            outer.localScale = new Vector3(sx, sy, (sx + sy) / 2f);
            var inner = new GameObject("turn").transform;
            inner.SetParent(outer, false);
            inner.localRotation = Quaternion.Euler(0, 0, first);
            var view = app.Cards.Create(name, inner);
            view.enabled = false;   // it stays where the table puts it
            view.Order = order;
            view.Show(face);
        }

        private void Card(PlayerRun me, int i, ShopItem item, int[] q, bool tagAbove)
        {
            float tagX = tagAbove ? (q[0] + q[2]) / 2f : (q[4] + q[6]) / 2f;
            float tagY = tagAbove ? Mathf.Min(q[1], q[3]) - 50 : Mathf.Max(q[5], q[7]) - 30;   // the front row's tags sit on the slot's edge
            if (item.Sold) { Tag("shop-tag-" + i, "Sold", tagX, tagY, false, true); return; }

            bool can = me.Gold >= item.Price;
            var def = SpireCatalog.Card(item.Id);
            var face = CardFaceState.Of(def);
            face.Unplayable = !can;
            Lay("shop-card-" + i, face, q, 10 + i, out var centre);
            Laid++;

            var hit = UiKit.Node("shop-card-" + i, root).gameObject.AddComponent<QuadHit>();
            hit.SetCorners(Ui(q[0], q[1]), Ui(q[2], q[3]), Ui(q[4], q[5]), Ui(q[6], q[7]));
            var glow = UiKit.Image(root, "glow " + i, Color.clear, UiKit.Glow);
            glow.rectTransform.Put(UiKit.Center, centre.x, centre.y, 170, 140);
            glow.transform.SetSiblingIndex(1);
            var p = Pointable.On(hit);
            p.Enter = _ => { glow.color = can ? new Color(1f, 0.85f, 0.35f, 0.95f) : new Color(1f, 0.3f, 0.25f, 0.7f); PeekCard(item.Id, item.Price, can); };
            p.Exit = _ => { glow.color = Color.clear; Hint(); };
            p.Click = _ => app.Room("buy-card", i.ToString());

            Tag("shop-tag-" + i, (item.Sale || item.Half ? "Half price · " : "") + $"🪙 {item.Price}", tagX, tagY, can, false);
        }

        private void Relic(PlayerRun me, int i, ShopItem item, int x, int y)
        {
            if (item.Sold) { Tag("shop-relic-tag-" + i, "Sold", x, y + 40, false, true); return; }
            var relic = SpireCatalog.Relic(item.Id);
            bool can = me.Gold >= item.Price;
            Thing("shop-relic-" + i, relic.Icon, x, y + 40, 66, can, () => app.Room("buy-relic", i.ToString()),
                  () => PeekThing(relic.Icon, relic.Name, relic.Text, item.Price, can, "not enough gold"));
            Tag("shop-relic-tag-" + i, $"🪙 {item.Price}", x, y + 70, can, false);
        }

        private void Potion(PlayerRun me, int i, ShopItem item, int x, int y)
        {
            if (item.Sold) { Tag("shop-pot-tag-" + i, "Sold", x, y + 40, false, true); return; }
            var potion = SpireCatalog.Potions[item.Id];
            bool room = me.Potions.Count < CombatRules.PotionLimit(me), can = room && me.Gold >= item.Price;
            Thing("shop-pot-" + i, potion.Icon, x, y + 30, 58, can, () => app.Room("buy-pot", i.ToString()),
                  () => PeekThing(potion.Icon, potion.Name, potion.Text, item.Price, can, room ? "not enough gold" : "your belt is full"));
            Tag("shop-pot-tag-" + i, $"🪙 {item.Price}", x, y + 62, can, false);
        }

        private void Removal(PlayerRun me, ShopOffer shop)
        {
            bool open = shop.RemovePrice > 0, can = open && me.Gold >= shop.RemovePrice && me.Deck.Count > 5;
            Thing("shop-remove", "✂️", Plate.x, Plate.y + 26, 72, can, () =>
                      app.Rooms.PickFromDeck("Choose a card to remove", false, c => !SpireCatalog.Card(c.Id).Face.Innate, k => app.Room("remove", k.ToString())),
                  () => PeekThing("✂️", "Remove a card", "Take one card out of your deck for good.", shop.RemovePrice, can, open ? "not enough gold" : "used"));
            Tag("shop-remove-tag", open ? $"Remove a card · 🪙 {shop.RemovePrice}" : "Used", Plate.x, Plate.y + 80, can, false);
        }

        /// <summary>A small thing standing on the desk, its foot at the given spot.</summary>
        private void Thing(string name, string icon, float x, float foot, float size, bool can, Action buy, Action look)
        {
            var at = Ui(x, foot);
            var shadow = UiKit.Image(root, "shadow", new Color(0, 0, 0, 0.62f), UiKit.Glow);
            shadow.rectTransform.Put(UiKit.Center, at.x, at.y + 6, size * 1.5f, size * 0.55f);
            var glow = UiKit.Image(root, "glow", Color.clear, UiKit.Glow);
            glow.rectTransform.Put(UiKit.Center, at.x, at.y + size * 0.5f, size * 1.9f, size * 1.9f);
            var label = UiKit.Label(root, name, icon, size, can ? Color.white : new Color(0.62f, 0.62f, 0.62f, 0.85f));
            label.rectTransform.Put(UiKit.Center, at.x, at.y + size * 0.55f, size * 1.35f, size * 1.25f);
            label.raycastTarget = true;
            var p = Pointable.On(label);
            p.Enter = _ => { glow.color = new Color(1f, 0.85f, 0.35f, 0.8f); label.rectTransform.localScale = Vector3.one * 1.1f; look(); };
            p.Exit = _ => { glow.color = Color.clear; label.rectTransform.localScale = Vector3.one; Hint(); };
            p.Click = _ => { if (can) buy(); };
        }

        private void Tag(string name, string words, float x, float top, bool can, bool sold)
        {
            var at = Ui(x, top);
            var edge = sold ? new Color32(0x55, 0x55, 0x55, 255) : can ? new Color32(0x8a, 0x6a, 0x32, 255) : new Color32(0x6b, 0x4a, 0x3a, 255);
            var box = UiKit.Image(tags, name, new Color(0.08f, 0.055f, 0.03f, 0.9f), UiKit.Fill);
            var line = UiKit.Image(box.transform, "Edge", edge, UiKit.Ring);
            line.rectTransform.Stretch();
            var text = UiKit.Label(box.transform, "Text", words, 20,
                                   sold ? new Color32(0x9a, 0x9a, 0x9a, 255) : can ? new Color32(0xff, 0xe9, 0xa8, 255) : new Color32(0xd9, 0x8b, 0x7c, 255),
                                   TextAlignmentOptions.Center, true);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            float width = text.GetPreferredValues(words).x + 18;
            box.rectTransform.Put(UiKit.Center, at.x, at.y - 15, width, 30);
            text.rectTransform.Stretch(4, 0, 4, 0);
        }

        // ------------------------------------------------------------ the closer look

        private void ClearPeek()
        {
            UiKit.Empty(peek);
            UiKit.Empty(peekCard);
        }

        private RectTransform PeekBox(float height)
        {
            var box = UiKit.Panel(peek, "Box", new Color(0.08f, 0.06f, 0.035f, 0.93f), new Color32(0x6b, 0x5a, 0x3a, 255), false);
            box.rectTransform.Put(UiKit.Top, 0, 0, 392, height);
            return box.rectTransform;
        }

        private void Hint()
        {
            if (peek == null) return;
            ClearPeek();
            var box = PeekBox(92);
            var words = UiKit.Label(box, "Text", "<i>Hover over anything on the desk to take a closer look. Click it to buy.</i>", 20, UiKit.Dim);
            words.rectTransform.Stretch(14, 8, 14, 8);
        }

        private void PeekCard(string id, int price, bool can)
        {
            ClearPeek();
            var box = PeekBox(470);
            // the box hangs from the top right corner: its middle is this far from the middle of the screen
            var view = app.Cards.Create("peek card", peekCard);
            view.Order = 60;
            view.Show(CardFaceState.Of(SpireCatalog.Card(id)));
            view.Go(new Vector2(960 - 14 - 196, 540 - 72 - 214), 400, 0, 0.8f);
            Price(box, price, can, "not enough gold");
        }

        private void PeekThing(string icon, string name, string text, int price, bool can, string why)
        {
            ClearPeek();
            var box = PeekBox(290);
            var big = UiKit.Label(box, "Icon", icon, 68, Color.white);
            big.rectTransform.Put(UiKit.Top, 0, -8, 200, 86);
            var title = UiKit.Label(box, "Name", name, 27, new Color32(0xff, 0xe9, 0xa8, 255), TextAlignmentOptions.Center, true);
            title.rectTransform.Put(UiKit.Top, 0, -98, 370, 36);
            var words = UiKit.Label(box, "Text", text, 22, UiKit.Ink, TextAlignmentOptions.Top);
            words.rectTransform.Put(UiKit.Top, 0, -142, 360, 92);
            words.enableAutoSizing = true;
            words.fontSizeMin = 14;
            words.fontSizeMax = 22;
            if (price > 0) Price(box, price, can, why);
        }

        private static void Price(RectTransform box, int price, bool can, string why)
        {
            var t = UiKit.Label(box, "Price", $"🪙 {price}" + (can ? "" : " · " + why), 24, can ? new Color32(0xff, 0xe9, 0xa8, 255) : new Color32(0xd9, 0x8b, 0x7c, 255),
                                TextAlignmentOptions.Center, true);
            t.rectTransform.Put(UiKit.Bottom, 0, 10, 370, 34);
        }

        // ------------------------------------------------------------ leaving

        private void Foot(SpireState st)
        {
            if (!st.Done[app.Me])
            {
                var go = UiKit.Button(root, "btn-done", "Continue", 28, () => app.Room("done"), new Color32(0x6e, 0x22, 0x1c, 250));
                go.Rect().Put(UiKit.Bottom, 0, 14, 260, 56);
            }
            else
            {
                var wait = app.InOrder(st.Players.Keys).Where(app.Waits).Select(id => st.Players[id].Name).ToList();
                var words = UiKit.Label(root, "Waiting", $"Waiting for {(wait.Count > 0 ? string.Join(", ", wait) : "the party")}…", 24, UiKit.Ink).Shade();
                words.rectTransform.Put(UiKit.Bottom, 0, 20, 700, 40);
            }
            HeroChips(root);
        }
    }
}
