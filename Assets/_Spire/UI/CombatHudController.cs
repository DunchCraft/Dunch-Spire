using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;
using Spire.Engine;
using Spire.View.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>
    /// The fight's interface over the stage: what everyone has and means to do, and the hand. The hand is kept card by card,
    /// so a card being looked at or dragged stays put when something else changes.
    /// </summary>
    public sealed class CombatHudController : SpireScreen
    {
        private const float CardBase = 252f, CardShape = 1024f / 1365f, Raise = 1.33f, PlayLine = -235f;

        private sealed class HandCard
        {
            public int Key;
            public CardInstance Instance;
            public CardFace Face;
            public CardFaceState State;
            public CardView View;
            public Image Hit;
            public string Why = "", Signature = "";
            public Vector2 At;
            public float Height;
        }

        private RectTransform rings, hits, plates, intents, fixedLayer, handHits, log, floats, splash, modal;
        private Canvas front;
        private ArcGraphic arcs, arrow;
        private TextMeshProUGUI toast, peekLabel;
        private Button endTurn;
        private Slider sizer;

        private readonly Dictionary<int, HandCard> hand = new Dictionary<int, HandCard>();
        private readonly List<int> order = new List<int>();
        private readonly Dictionary<string, Vector2> foot = new Dictionary<string, Vector2>(), head = new Dictionary<string, Vector2>();
        private readonly Dictionary<string, Image> ring = new Dictionary<string, Image>();
        private readonly List<Rect> taken = new List<Rect>();

        private CombatState shown, introduced;
        private string scrying;
        private int fxSeen, hovered = -1, selected = -1, dragged = -1;
        private string aimed;            // the unit under a drag
        private bool logOpen;
        private float cardSize = 1f, toastLeft;

        public int HandCount => hand.Count;
        public int SelectedCard => selected;
        public int DraggedCard => dragged;
        public IEnumerable<int> HandKeys => order;
        public Component HandHit(int key) => hand.TryGetValue(key, out var c) ? c.Hit : null;
        public CardView HandView(int key) => hand.TryGetValue(key, out var c) ? c.View : null;
        public Component UnitHit(string key) => hits.Find("unit " + key);
        public string FloatLog { get; private set; } = "";

        private string Me => app.Me;
        private CombatState Fight => app.State.Combat ?? shown;

        protected override void Build()
        {
            cardSize = PlayerPrefs.GetFloat("spire.cards", 1f);
            var back = UiKit.Image(root, "Backdrop", Color.clear, null, true);
            back.rectTransform.Stretch();
            Pointable.On(back).Click = _ => Deselect();
            rings = UiKit.Node("Rings", root).Stretch();
            arcs = UiKit.Node("Intent arcs", root).Stretch().gameObject.AddComponent<ArcGraphic>();
            arcs.raycastTarget = false;
            hits = UiKit.Node("Units", root).Stretch();
            plates = UiKit.Node("Nameplates", root).Stretch();
            intents = UiKit.Node("Intents", root).Stretch();
            fixedLayer = UiKit.Node("Controls", root).Stretch();
            CardSizeControl();   // kept, not redrawn: it may be under the pointer when the others do something
            log = UiKit.Node("Log", root).Stretch();
            handHits = UiKit.Node("Hand", root).Stretch();

            front = UiKit.Canvas("Combat front", transform, app.uiCamera, 80);
            floats = UiKit.Node("Floats", front.transform).Stretch();
            arrow = UiKit.Node("Arrow", front.transform).Stretch().gameObject.AddComponent<ArcGraphic>();
            arrow.raycastTarget = false;
            toast = UiKit.Label(front.transform, "Toast", "", 30, UiKit.Gold, TextAlignmentOptions.Center, true);
            toast.rectTransform.Put(UiKit.Center, 0, -205, 900, 44);
            peekLabel = UiKit.Label(front.transform, "Peek", "", 24, UiKit.Ink, TextAlignmentOptions.Center, true);
            modal = UiKit.Node("Curse", front.transform).Stretch();
            splash = UiKit.Node("Splash", front.transform).Stretch();
            front.gameObject.SetActive(false);
        }

        public override void Show(bool show)
        {
            front.gameObject.SetActive(show);
            base.Show(show);
        }

        /// <summary>Drops the cards and anything half chosen: another hero's turn, or another room.</summary>
        public void Forget()
        {
            foreach (var card in hand.Values) Discard(card, false);
            hand.Clear();
            order.Clear();
            hovered = selected = dragged = -1;
            aimed = null;
            if (arrow != null) arrow.Arcs.Clear();
        }

        // ------------------------------------------------------------ everything

        public override void Refresh()
        {
            var c = Fight;
            if (c == null) return;
            if (c != shown)
            {
                Forget();
                shown = c;
                fxSeen = 0;
                UiKit.Empty(floats);
            }
            app.Stage.Sync(app.State, c, Me);
            sizer.SetValueWithoutNotify(cardSize);
            Units(c);
            Controls(c);
            Log(c);
            RefreshHand();
            Curse(c);
            Scry(c);
            BossIntro(c);
        }

        private Vector2 Project(Vector3 world)
        {
            var v = app.stageCamera.WorldToViewportPoint(world);
            return new Vector2((v.x - 0.5f) * 1920f, (v.y - 0.5f) * 1080f);
        }

        // ------------------------------------------------------------ the units

        private void Units(CombatState c)
        {
            UiKit.Empty(rings);
            UiKit.Empty(hits);
            UiKit.Empty(plates);
            UiKit.Empty(intents);
            ring.Clear();
            taken.Clear();
            // the party list, the slider and the boss's bar are there first: every label goes round them
            if (Crowd > 1)
                for (int i = 0; i < Crowd; i++) taken.Add(new Rect(-950 + i % 5 * 150, 428 - i / 5 * 47, 146, 44));
            taken.Add(new Rect(706, 434, 244, 38));
            if (c.Kind == "boss") taken.Add(Crowd > 4 ? new Rect(-196, 378, 520, 58) : new Rect(-330, 378, 660, 58));

            var units = new List<Unit>();
            units.AddRange(c.Heroes.Values);
            units.AddRange(c.Enemies.Where(e => e.Hp > 0));
            foreach (var u in units)
            {
                if (!app.Stage.TryHome(u.TargetKey, out var at, out var height)) continue;
                foot[u.TargetKey] = Project(at);
                head[u.TargetKey] = Project(at + Vector3.up * height);
            }

            // figures nearer the bottom of the picture are in front
            foreach (var u in units.Where(u => foot.ContainsKey(u.TargetKey)).OrderByDescending(u => foot[u.TargetKey].y))
            {
                string key = u.TargetKey;
                Vector2 low = foot[key], high = head[key];
                float tall = Mathf.Max(80f, high.y - low.y), wide = Mathf.Clamp(tall * 0.6f, 90f, 240f);

                var glow = UiKit.Image(rings, "ring " + key, Color.clear, UiKit.Glow);
                glow.rectTransform.Put(UiKit.Center, low.x, low.y, wide * 1.7f, wide * 0.55f);
                ring[key] = glow;

                var hit = UiKit.Image(hits, "unit " + key, Color.clear, null, true);
                hit.rectTransform.Put(UiKit.Center, low.x, low.y + tall / 2f, wide, tall);
                var p = Pointable.On(hit);
                p.Click = _ => ClickUnit(key);
                p.Enter = e => Tooltip.Current?.Show(hit, u is HeroCombatState h ? Words.Hero(app.State, h) : Words.Enemy(c, (EnemyInstance)u), e.position);
                p.Exit = _ => Tooltip.Current?.Hide(hit);
            }
            // the small plates below, nearest the back placed first so those in front give way downward
            foreach (var u in units.Where(u => foot.ContainsKey(u.TargetKey)).OrderByDescending(u => foot[u.TargetKey].y).ThenBy(u => foot[u.TargetKey].x))
                Plate(c, u);
            foreach (var u in units.Where(u => head.ContainsKey(u.TargetKey)).OrderBy(u => head[u.TargetKey].y))
            {
                if (u is EnemyInstance e) IntentBubble(e);
                else Threat((HeroCombatState)u);
            }
            Arcs(c);
            Highlight();
        }

        private bool Free(Vector2 centre, Vector2 size)
        {
            var mine = new Rect(centre - size / 2, size);
            return !taken.Exists(r => r.Overlaps(mine));
        }

        private Vector2 Nearest(Vector2 start, Vector2 size, float dir, float lowest, float highest)
        {
            var best = start;
            float cost = float.MaxValue;
            for (float dy = -240; dy <= 240; dy += 6)
            {
                float y = start.y + dy, high = Mathf.Abs(dy) * (dy * dir >= 0 ? 1f : 1.5f);
                if (y - size.y / 2 < lowest || y + size.y / 2 > highest || high >= cost) continue;
                for (float dx = -360; dx <= 360; dx += 8)
                {
                    float x = start.x + dx, here = high + Mathf.Abs(dx);
                    if (here >= cost || Mathf.Abs(x) + size.x / 2 > 956 || !Free(new Vector2(x, y), size)) continue;
                    best = new Vector2(x, y);
                    cost = here;
                }
            }
            return best;
        }

        /// <summary>Finds a free spot for a box, moving it up or down (dir) and then sideways until it overlaps no other.</summary>
        private Vector2 Place(Vector2 centre, Vector2 size, float dir, float lowest, float highest)
        {
            centre.x = Mathf.Clamp(centre.x, -960 + size.x / 2 + 4, 960 - size.x / 2 - 4);
            centre.y = Mathf.Clamp(centre.y, lowest + size.y / 2, highest - size.y / 2);
            var start = centre;
            for (int tries = 0; tries < 24; tries++)
            {
                var mine = new Rect(centre - size / 2, size);
                int clash = taken.FindIndex(r => r.Overlaps(mine));
                if (clash < 0) break;
                var other = taken[clash];
                float y = dir < 0 ? other.yMin - size.y / 2 - 2 : other.yMax + size.y / 2 + 2;
                if (y - size.y / 2 >= lowest && y + size.y / 2 <= highest) centre.y = y;
                else
                {
                    centre.x = start.x >= other.center.x ? other.xMax + size.x / 2 + 3 : other.xMin - size.x / 2 - 3;
                    centre.y = start.y;
                }
            }
            // hemmed in on both sides, it would only bounce between neighbours: take the nearest free spot instead
            if (!Free(centre, size)) centre = Nearest(start, size, dir, lowest, highest);
            taken.Add(new Rect(centre - size / 2, size));
            return centre;
        }

        private void Plate(CombatState c, Unit u)
        {
            string key = u.TargetKey;
            var enemy = u as EnemyInstance;
            var hero = u as HeroCombatState;
            bool boss = enemy != null && enemy.Def.IsBoss;
            var chips = new List<(string text, string tip)>();
            foreach (var (def, n) in Words.Statuses(u)) chips.Add((def.Icon + n, Words.Status(def, n)));
            var tags = new List<(string text, string tip)>();
            if (hero != null)
            {
                if (hero.Voidform) tags.Add(("🌑 Voidform", "Voidform: the Shadow side of every card."));
                if (!string.IsNullOrEmpty(hero.Stance) && SpireCatalog.Stances.Find(hero.Stance) is StanceDef s) tags.Add((s.Icon + " " + s.Name, s.Text));
                foreach (var t in hero.Totems) if (SpireCatalog.Totems.Find(t.Id) is SummonDef d) tags.Add((d.Icon + t.Turns, Words.Summon(d, t)));
                foreach (var t in hero.Demons) if (SpireCatalog.Demons.Find(t.Id) is SummonDef d) tags.Add((d.Icon + t.Turns, Words.Summon(d, t)));
                if (hero.Done && hero.Hp > 0) tags.Add(("✔ Ready", "Has ended their turn."));
                if (hero.Hp <= 0) tags.Add(("☠️ Down", "Fallen. Back on their feet after the fight."));
            }

            float width = boss ? 230f : 164f;
            float height = 22 + 22 + (chips.Count > 0 ? 30 : 0) + (tags.Count > 0 ? 28 : 0);
            var low = foot[key];
            var centre = Place(new Vector2(low.x, low.y - height / 2 - 4), new Vector2(width, height), -1, -318, 480);

            var plate = UiKit.Node("plate " + key, plates);
            plate.Put(UiKit.Center, centre.x, centre.y, width, height);
            float y = 0;
            var name = UiKit.Label(plate, "Name", enemy != null ? enemy.Name : app.State.Players[hero.Id].Name, 19,
                                   hero != null && hero.Id == Me ? UiKit.Gold : UiKit.Ink, TextAlignmentOptions.Center, true);
            name.rectTransform.Put(UiKit.Top, 0, y, width + 40, 22);
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.Shade();
            y -= 22;
            HpBar(plate, y, width - 26, u.Hp, u.MaxHp, u.Armor);
            y -= 22;
            if (chips.Count > 0) { Chips(plate, "status", y, chips, 30); y -= 30; }
            if (tags.Count > 0) Chips(plate, "tags", y, tags, 28);
        }

        private void HpBar(RectTransform plate, float y, float width, int hp, int max, int armor)
        {
            var back = UiKit.Image(plate, "Hp", new Color(0.05f, 0.02f, 0.03f, 0.92f), UiKit.Fill);
            back.rectTransform.Put(UiKit.Top, 8, y, width, 20);
            float share = max > 0 ? Mathf.Clamp01(hp / (float)max) : 0;
            var fill = UiKit.Image(back.transform, "Fill", armor > 0 ? new Color(0.25f, 0.45f, 0.75f) : new Color(0.66f, 0.13f, 0.12f), UiKit.Fill);
            fill.rectTransform.Put(UiKit.Left, 1, 0, Mathf.Max(0, (width - 2) * share), 18);
            fill.enabled = share > 0;
            var text = UiKit.Label(back.transform, "Text", $"{Mathf.Max(0, hp)}/{max}", 16, Color.white, TextAlignmentOptions.Center, true);
            text.rectTransform.Stretch(0, -2, 0, -2);
            if (armor > 0)
            {
                var badge = UiKit.Image(plate, "Armor", new Color(0.16f, 0.29f, 0.48f, 0.97f), UiKit.Disc);
                badge.rectTransform.Put(UiKit.Top, -width / 2 - 2, y + 5, 30, 30);
                var n = UiKit.Label(badge.transform, "Text", armor.ToString(), 17, Color.white, TextAlignmentOptions.Center, true);
                n.rectTransform.Stretch(-4, -4, -4, -4);
                badge.Tip(() => $"🛡️ {armor} Armor: takes damage before health does.");
            }
        }

        private static void Chips(RectTransform plate, string name, float y, List<(string text, string tip)> chips, float height)
        {
            var row = UiKit.Node(name, plate);
            row.Put(UiKit.Top, 0, y, 10, height);
            var widths = chips.Select(ch => Mathf.Max(34f, ch.text.Length * 10.5f + 8f)).ToList();
            float total = widths.Sum() + 3 * (chips.Count - 1), x = -total / 2;
            for (int i = 0; i < chips.Count; i++)
            {
                var box = UiKit.Image(row, "chip " + i, new Color(0.06f, 0.045f, 0.08f, 0.9f), UiKit.Fill, true);
                box.rectTransform.Put(UiKit.Center, x + widths[i] / 2, 0, widths[i], height - 3);
                var label = UiKit.Label(box.transform, "Text", chips[i].text, 18, UiKit.Ink);
                label.rectTransform.Stretch(1, -2, 1, -2);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                string tip = chips[i].tip;
                box.Tip(() => tip);
                x += widths[i] + 3;
            }
        }

        private Image Bubble(string name, Vector2 at, string words, float size, Color edge, Color text, float maxWidth)
        {
            var box = UiKit.Panel(intents, name, new Color(0.075f, 0.05f, 0.09f, 0.93f), edge);
            var label = UiKit.Label(box.transform, "Text", words, size, text, TextAlignmentOptions.Center, true);
            var want = label.GetPreferredValues(words);
            float w = Mathf.Min(maxWidth, want.x) + 22;
            float h = label.GetPreferredValues(words, w - 20, 0).y + 10;
            // under the party list there is no room above, so a crowded label moves aside
            float top = Crowd > 1 && at.x - w / 2 < -960 + 10 + Mathf.Min(Crowd, 5) * 150 ? 470 - (Crowd + 4) / 5 * 47 : 470;
            var centre = Place(new Vector2(at.x, at.y + h / 2 + 6), new Vector2(w, h), 1, -300, top);
            box.rectTransform.Put(UiKit.Center, centre.x, centre.y, w, h);
            label.rectTransform.Stretch(10, 4, 10, 4);
            return box;
        }

        private void IntentBubble(EnemyInstance e)
        {
            var words = Words.Intent(app.State, e, Me);
            if (words.Length == 0) return;
            var me = Fight.Heroes[Me];
            bool atMe = me != null && me.Hp > 0 && e.Intent.HasDamage && e.Status["stun"] == 0 && CombatRules.IntentTargets(app.State, e).Contains(me);
            var box = Bubble("intent " + e.TargetKey, head[e.TargetKey], words, 21, atMe ? UiKit.Red : UiKit.Edge, atMe ? new Color(1f, 0.72f, 0.66f) : UiKit.Ink, 270);
            var it = e.Intent;
            box.Tip(() => it.Kind == "C" ? "Deal that much damage to it this turn to stop the breath." :
                          it.Targets.Count > 0 ? "Aimed at: " + string.Join(", ", CombatRules.IntentTargets(app.State, e).Select(h => app.State.Players[h.Id].Name)) : words);
        }

        /// <summary>What is coming at a hero this round, past their Armor.</summary>
        private void Threat(HeroCombatState h)
        {
            if (h.Hp <= 0 || app.State.Combat == null) return;
            var t = CombatRules.Incoming(app.State, h);
            var parts = new List<string>();
            if (t.Total > 0) parts.Add(t.Net > 0 ? $"⚔️ {t.Net} incoming" : "🛡️ blocked");
            if (t.Dots > 0) parts.Add($"☠️ {t.Dots}");
            if (parts.Count == 0) return;
            var box = Bubble("incoming " + h.TargetKey, head[h.TargetKey], string.Join("  ", parts), 20,
                             t.Net + t.Dots > 0 ? UiKit.Red : UiKit.Blue * 0.8f, t.Net + t.Dots > 0 ? new Color(1f, 0.75f, 0.68f) : UiKit.Blue, 230);
            box.Tip(() => $"{t.Total} damage is aimed here; {t.Net} gets past Armor.{(t.Dots > 0 ? $" {t.Dots} more from Poison, Burn or Pain." : "")}");
        }

        private void Arcs(CombatState c)
        {
            arcs.Arcs.Clear();
            if (app.State.Combat == c && !app.Busy)
                foreach (var e in c.Enemies)
                {
                    var it = e.Intent;
                    if (e.Hp <= 0 || it == null || !it.HasDamage || it.Kind == "A" || it.Kind == "C" || e.Status["stun"] != 0 || !head.ContainsKey(e.TargetKey)) continue;
                    foreach (var h in CombatRules.IntentTargets(app.State, e))
                    {
                        if (!head.ContainsKey(h.TargetKey)) continue;
                        bool me = h.Id == Me;
                        arcs.Arcs.Add(new ArcGraphic.Arc
                        {
                            From = head[e.TargetKey] + new Vector2(-24, -30), To = head[h.TargetKey] + new Vector2(14, -18),
                            Colour = me ? new Color(1f, 0.16f, 0.1f, 0.92f) : new Color(0.95f, 0.55f, 0.3f, 0.5f),
                            Width = me ? 6f : 4f, Dashed = true
                        });
                    }
                }
            arcs.Redraw();
        }

        // ------------------------------------------------------------ energy, resources, piles, turn

        private void Controls(CombatState c)
        {
            UiKit.Empty(fixedLayer);
            var h = c.Heroes[Me];
            var st = app.State;

            var turn = UiKit.Label(fixedLayer, "Turn", app.Busy ? "The enemies act" : $"Turn {c.Turn}", 28, app.Busy ? UiKit.Red : UiKit.Dim, TextAlignmentOptions.Center, true);
            turn.rectTransform.Put(UiKit.Top, 0, -68, 500, 36);
            turn.Shade();
            var lead = c.Kind == "boss" ? c.Enemies.Find(e => e.Def.IsBoss) : null;
            if (lead != null) BossBanner(lead);

            if (Crowd > 1) Party(c);

            if (h == null)
            {
                if (st.Players[Me]?.Waiting != true) return;
                var late = UiKit.Panel(fixedLayer, "Joining", new Color(0.085f, 0.06f, 0.1f, 0.94f));
                late.rectTransform.Put(UiKit.Center, 0, -390, 760, 120);
                var words = UiKit.Label(late.transform, "Text", "<b>You join at the next room</b>\nThe party is fighting. You will be with them as soon as they move on.", 24, UiKit.Ink);
                words.rectTransform.Stretch(14, 10, 14, 10);
                return;
            }
            var orb = UiKit.Image(fixedLayer, "Energy", new Color(0.95f, 0.55f, 0.12f, 0.35f), UiKit.Glow);
            orb.rectTransform.Put(UiKit.Center, -848, -398, 190, 190);
            var core = UiKit.Image(orb.transform, "Core", h.Energy > 0 ? new Color(0.72f, 0.38f, 0.08f, 0.97f) : new Color(0.26f, 0.2f, 0.18f, 0.97f), UiKit.Disc, true);
            core.rectTransform.Put(UiKit.Center, 0, 0, 118, 118);
            var rim = UiKit.Image(core.transform, "Rim", UiKit.Gold, UiKit.Disc);
            rim.rectTransform.Stretch(9, 9, 9, 9);
            var inner = UiKit.Image(rim.transform, "Inner", h.Energy > 0 ? new Color(0.62f, 0.3f, 0.05f) : new Color(0.2f, 0.16f, 0.15f), UiKit.Disc);
            inner.rectTransform.Stretch(4, 4, 4, 4);
            var energy = UiKit.Label(core.transform, "Value", $"{h.Energy}/3", 46, Color.white, TextAlignmentOptions.Center, true);
            energy.rectTransform.Stretch();
            energy.Shade();
            core.Tip(() => "Energy: what your cards cost. It refills to 3 each turn.");

            Resources(h, st.Players[Me]);

            Pile("btn-draw", -860, -505, $"🂠 Draw  {h.Draw.Count}", "Your draw pile", () => h.Draw.OrderBy(x => x.Def.Face.Name, System.StringComparer.Ordinal).ToList());
            Pile("btn-discard", 848, -505, $"Discard  {h.Discard.Count}", "Your discard pile", () => h.Discard);
            Pile("btn-exhaust", 848, -452, $"Exhaust  {h.Exhaust.Count}", "Exhausted this fight", () => h.Exhaust);

            bool waiting = h.Done && h.Hp > 0;
            var label = h.Hp <= 0 ? "You are down" : waiting ? "Take Back My Turn" : "End Turn";
            endTurn = UiKit.Button(fixedLayer, waiting ? "btn-unend-turn" : "btn-end-turn", label, 30,
                                   () => { if (waiting) app.TakeBackTurn(); else app.EndTurn(); },
                                   waiting ? UiKit.Raised : new Color32(0x6e, 0x22, 0x1c, 250));
            endTurn.Rect().Put(UiKit.Center, 830, -345, 230, 74);
            endTurn.interactable = h.Hp > 0 && !app.Busy && app.State.Combat == c;
            if (waiting)
            {
                var note = UiKit.Label(fixedLayer, "Waiting", "Waiting for " + string.Join(", ", c.LivingHeroes().Where(x => !x.Done).Select(x => st.Players[x.Id].Name)), 20, UiKit.Dim);
                note.rectTransform.Put(UiKit.Center, 830, -294, 300, 28);
            }
        }

        private List<string> Local => app.Local;

        private void BossBanner(EnemyInstance boss)
        {
            var box = UiKit.Panel(fixedLayer, "Boss banner", new Color(0.09f, 0.03f, 0.05f, 0.92f), UiKit.Gold * 0.8f);
            bool crowded = Crowd > 4;   // five party rows across would run under a full-width bar
            float wide = crowded ? 520 : 660;
            box.rectTransform.Put(UiKit.Top, crowded ? 64 : 0, -104, wide, 58);
            var name = UiKit.Label(box.transform, "Name", boss.Name, 25, UiKit.Gold, TextAlignmentOptions.Center, true);
            name.rectTransform.Put(UiKit.Top, 0, -2, wide - 20, 30);
            var bar = UiKit.Image(box.transform, "Bar", new Color(0, 0, 0, 0.8f), UiKit.Fill);
            bar.rectTransform.Put(UiKit.Bottom, 0, 7, wide - 40, 18);
            var fill = UiKit.Image(bar.transform, "Fill", new Color(0.75f, 0.12f, 0.1f), UiKit.Fill);
            fill.rectTransform.Put(UiKit.Left, 1, 0, (wide - 42) * Mathf.Clamp01(boss.Hp / (float)boss.MaxHp), 16);
            var text = UiKit.Label(bar.transform, "Text", $"{Mathf.Max(0, boss.Hp)}/{boss.MaxHp}", 15, Color.white, TextAlignmentOptions.Center, true);
            text.rectTransform.Stretch(0, -2, 0, -2);
            box.Tip(() => boss.Def.Tip);
        }

        private int Crowd => app.State.Players.Count;

        /// <summary>The whole party along the top, wherever they are playing. Clicking one of this screen's takes control.</summary>
        private void Party(CombatState c)
        {
            int place = 0;   // five to a row along the top, clear of the pedestals
            foreach (var id in app.InOrder(app.State.Players.Keys))
            {
                var h = c.Heroes[id];
                var p = app.State.Players[id];
                string who = id;
                var row = UiKit.Button(fixedLayer, "party-" + id, "", 18, () => app.Control(who), id == Me ? new Color32(0x4a, 0x38, 0x1e, 245) : UiKit.Back);
                row.Rect().Put(UiKit.TopLeft, 10 + place % 5 * 150, -68 - place / 5 * 47, 146, 44);
                place++;
                var face = UiKit.Picture(row.transform, "Face", app.art.Portrait("hs_" + p.Cls));
                face.rectTransform.Put(UiKit.Left, 4, 0, 36, 36);
                face.uvRect = Crop(face.texture);
                var caption = row.Caption();
                string mark = h == null ? "" : h.Hp <= 0 ? " ☠️" : h.Done ? " ✔" : "";
                string note = !app.Present(id) ? "💤 away" : h == null ? "next room" : null;
                caption.text = $"{(id == Me ? "» " : "")}{p.Name}{mark}\n<size=80%>❤️ {Mathf.Max(0, h?.Hp ?? p.Hp)}/{h?.MaxHp ?? p.MaxHp}{(note != null ? " · " + note : "")}</size>";
                caption.alignment = TextAlignmentOptions.MidlineLeft;
                caption.textWrappingMode = TextWrappingModes.NoWrap;
                caption.fontSizeMin = 8;
                caption.rectTransform.Stretch(45, 1, 3, 1);
                if (h != null && !app.Local.Contains(id)) row.Tip(() => Words.Hero(app.State, h));
            }
        }

        /// <summary>The head and shoulders of a full-length portrait, as a square.</summary>
        public static Rect Crop(Texture t)
        {
            if (t == null) return new Rect(0, 0, 1, 1);
            float wide = 0.72f, tall = wide * t.width / t.height;
            return new Rect((1 - wide) / 2, 0.97f - tall, wide, tall);
        }

        private void CardSizeControl()
        {
            var box = UiKit.Panel(root, "Card size", new Color(0.09f, 0.07f, 0.11f, 0.85f));
            box.rectTransform.Put(UiKit.TopRight, -10, -68, 244, 38);
            var label = UiKit.Label(box.transform, "Label", "Card size", 18, UiKit.Dim, TextAlignmentOptions.Left);
            label.rectTransform.Put(UiKit.Left, 10, 0, 90, 30);
            sizer = UiKit.Slider(box.transform, "slider-cards", 0.6f, 1.5f, cardSize, SetCardSize);
            sizer.Rect().Put(UiKit.Right, -14, 0, 130, 28);
        }

        public float CardSize => cardSize;

        public void SetCardSize(float size)
        {
            cardSize = Mathf.Clamp(size, 0.6f, 1.5f);
            PlayerPrefs.SetFloat("spire.cards", cardSize);
            Layout();
        }

        private void Resources(HeroCombatState h, PlayerRun p)
        {
            float y = -306;
            foreach (var k in SpireCatalog.Classes[p.Cls].Resources.Reverse())
            {
                var def = SpireCatalog.Resources[k];
                int have = h.Res[k], cap = CombatRules.ResourceCap(h, k);
                var row = UiKit.Panel(fixedLayer, "res-" + k, new Color(0.075f, 0.055f, 0.1f, 0.9f), UiKit.Edge * 0.8f);
                int pearls = cap <= 10 ? cap : 0;
                float width = 58 + (pearls > 0 ? pearls * 19 : 60) + 46;
                row.rectTransform.Put(UiKit.BottomLeft, 10, y + 540, width, 34);
                var icon = UiKit.Label(row.transform, "Icon", def.Icon, 22, UiKit.Ink);
                icon.rectTransform.Put(UiKit.Left, 6, 0, 34, 32);
                ColorUtility.TryParseHtmlString(def.Color, out var colour);
                if (colour.a == 0) colour = UiKit.Gold;
                for (int i = 0; i < pearls; i++)
                {
                    bool full = i < have;
                    var pearl = UiKit.Image(row.transform, "pearl " + i, full ? colour : new Color(0.16f, 0.13f, 0.2f), UiKit.Disc);
                    pearl.rectTransform.Put(UiKit.Left, 42 + i * 19, 0, 17, 17);
                    if (full)
                    {
                        var shine = UiKit.Image(pearl.transform, "Shine", new Color(1, 1, 1, 0.65f), UiKit.Disc);
                        shine.rectTransform.Put(UiKit.Center, -3, 3, 6, 6);
                    }
                }
                var count = UiKit.Label(row.transform, "Count", $"{have}/{cap}", 18, UiKit.Ink, TextAlignmentOptions.Right, true);
                count.rectTransform.Put(UiKit.Right, -8, 0, 62, 30);
                row.Tip(() => $"<b>{def.Icon} {def.Name}</b> {have}/{cap}");
                y += 38;
            }
        }

        private void Pile(string name, float x, float y, string text, string title, System.Func<List<CardInstance>> cards)
        {
            var b = UiKit.Button(fixedLayer, name, text, 23, () =>
            {
                var h = Fight.Heroes[Me];
                app.Grid.Open(title, cards().Select(x => CardFaceState.Of(x.Def, h.ShadowForm || x.Dark, x.Upgraded)).ToList());
            });
            b.Rect().Put(UiKit.Center, x, y, 188, 48);
        }

        // ------------------------------------------------------------ the log

        private void Log(CombatState c)
        {
            UiKit.Empty(log);
            var box = UiKit.Panel(log, "Box", new Color(0.06f, 0.045f, 0.075f, logOpen ? 0.96f : 0.78f), UiKit.Edge * 0.7f);
            float width = logOpen ? 600 : 300, height = logOpen ? 640 : 164;
            box.rectTransform.Put(UiKit.BottomRight, -10, 300, width, height);
            var toggle = UiKit.Button(box.transform, "btn-log", logOpen ? "▼ Battle log" : "▲ Battle log", 19, () => { logOpen = !logOpen; Log(Fight); });
            toggle.Rect().Put(UiKit.Top, 0, -5, width - 12, 30);
            var mask = UiKit.Node("Lines", box.transform).Stretch(10, 8, 10, 40);
            mask.gameObject.AddComponent<RectMask2D>();
            var lines = c.Log.Skip(Mathf.Max(0, c.Log.Count - (logOpen ? 40 : 5))).Select(Words.Log);
            var text = UiKit.Label(mask, "Text", string.Join("\n", lines), logOpen ? 20 : 17, UiKit.Ink, TextAlignmentOptions.BottomLeft);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = new Vector2(1, 0);
            text.rectTransform.pivot = Vector2.zero;
            text.rectTransform.sizeDelta = new Vector2(0, 1400);
            text.rectTransform.anchoredPosition = Vector2.zero;
            text.overflowMode = TextOverflowModes.Overflow;
        }

        // ------------------------------------------------------------ the hand

        public void RefreshHand()
        {
            var c = app.State.Combat;
            var h = c != null ? c.Heroes[Me] : null;
            var cards = h != null && h.Hp > 0 ? new List<CardInstance>(h.Hand) : new List<CardInstance>();
            var flips = cards.Where(x => x.Id == "c_flip").ToList();   // the Priest's turning card stays at the right end
            foreach (var f in flips) { cards.Remove(f); cards.Add(f); }

            var keep = new HashSet<int>(cards.Select(x => x.Key));
            foreach (var key in hand.Keys.ToList())
                if (!keep.Contains(key))
                {
                    Discard(hand[key], true);
                    hand.Remove(key);
                    if (hovered == key) hovered = -1;
                    if (selected == key) selected = -1;
                    if (dragged == key) { dragged = -1; arrow.Arcs.Clear(); arrow.Redraw(); }
                }
            order.Clear();
            int fresh = 0;
            foreach (var x in cards)
            {
                order.Add(x.Key);
                var face = CombatRules.FaceOf(h, x);
                string why = CombatRules.WhyNot(app.State, Me, x, null);
                bool dim = app.Busy || (why.Length > 0 && why != CombatRules.ConditionNotMet);
                var state = new CardFaceState
                {
                    Face = face, Other = face == x.Def.Face ? x.Def.Shadow : x.Def.Face, Upgraded = x.Upgraded,
                    Cost = CombatRules.CostOf(h, x), Resources = CombatRules.ResourceCostOf(h, x), Free = x.Free,
                    Live = CombatRules.LiveDamagePreview(app.State, Me, x), EchoCopy = x.IsEcho, Unplayable = dim
                };
                string signature = $"{face.Key}|{x.Upgraded}|{state.Cost}|{string.Join(",", state.Resources.Select(r => r.Key + r.Amount))}|{x.Free}|{state.Live?.Add}|{state.Live?.Mul}|{x.IsEcho}|{dim}";

                if (!hand.TryGetValue(x.Key, out var card))
                {
                    card = new HandCard { Key = x.Key, View = app.Cards.Create("card " + x.Key, cardRoot) };
                    card.View.Go(new Vector2(-860, -505), 70);      // out of the draw pile
                    card.View.speed = 11f - Mathf.Min(5f, fresh++ * 1.1f);
                    card.Hit = Hit(card);
                    hand[x.Key] = card;
                    card.View.Show(state);
                }
                else if (card.Signature != signature)
                {
                    if (card.Face != face) card.View.Card.TurnOver(state);
                    else card.View.Show(state);
                }
                card.Instance = x;
                card.Face = face;
                card.State = state;
                card.Why = why;
                card.Signature = signature;
                card.Hit.name = "hand " + x.Id;
            }
            Layout();
        }

        private Image Hit(HandCard card)
        {
            var hit = UiKit.Image(handHits, "hand", Color.clear, null, true);
            var p = Pointable.On(hit);
            p.Enter = _ => { if (dragged >= 0) return; hovered = card.Key; Layout(); };
            p.Exit = _ => { if (hovered != card.Key || dragged >= 0) return; hovered = -1; Layout(); };
            p.Click = e => { if (!e.dragging) ClickCard(card); };
            p.BeginDrag = e => BeginDrag(card);
            p.Drag = e => Drag(card, e);
            p.EndDrag = e => EndDrag(card, e);
            return hit;
        }

        private void Discard(HandCard card, bool fly)
        {
            if (card.Hit != null)
            {
                card.Hit.gameObject.SetActive(false);
                Destroy(card.Hit.gameObject);
            }
            if (card.View == null) return;
            if (fly)
            {
                card.View.Preview(false, false);
                card.View.speed = 9f;
                card.View.Go(new Vector2(848, -500), 40, -40);
                card.View.Leaving = true;
            }
            else Destroy(card.View.gameObject);
        }

        /// <summary>The card was played: it leaves the hand, and nothing is selected.</summary>
        public void Played(int key)
        {
            if (selected == key) selected = -1;
            if (hovered == key) hovered = -1;
            dragged = -1;
            arrow.Arcs.Clear();
            arrow.Redraw();
        }

        private void Layout()
        {
            int n = order.Count;
            float height = CardBase * cardSize, width = height * CardShape;
            float spacing = n <= 1 ? 0 : Mathf.Min(width * 0.9f, 1120f / (n - 1));
            float turn = n <= 1 ? 0 : Mathf.Min(3.2f, 22f / (n - 1));
            int looked = hovered >= 0 ? order.IndexOf(hovered) : -1;
            peekLabel.gameObject.SetActive(false);

            for (int i = 0; i < n; i++)
            {
                var card = hand[order[i]];
                float off = i - (n - 1) / 2f;
                bool up = card.Key == hovered || card.Key == selected || card.Key == dragged;
                float push = looked >= 0 && i != looked ? (i < looked ? -30 : 30) : 0;
                card.Height = up ? height * Raise : height;
                card.At = up ? new Vector2(off * spacing, -540 + card.Height / 2 + 6)
                             : new Vector2(off * spacing + push, -540 + height * 0.42f - off * off * height * 0.0045f);
                float angle = up ? 0 : -off * turn;
                card.View.Order = up ? (card.Key == hovered || card.Key == dragged ? 60 : 58) : 20 + i * 2;
                if (card.Key != dragged || card.Face.Target != CardTarget.None) card.View.Go(card.At, card.Height, angle, up ? 0.4f : i * 0.01f);
                card.View.Card.Lean(card.Key == hovered ? new Vector2(0, 0.25f) : Vector2.zero);

                var rect = card.Hit.rectTransform;
                if (up)
                {
                    float top = card.At.y + card.Height / 2;
                    rect.Put(UiKit.Center, card.At.x, (top - 540) / 2, card.Height * CardShape, top + 540);
                }
                else rect.Put(UiKit.Center, card.At.x, card.At.y, width, height);
                rect.localRotation = Quaternion.Euler(0, 0, angle);
                rect.SetSiblingIndex(i);

                bool peek = card.Key == hovered && dragged < 0 && card.State.Other != null && card.Face.Cls == "cleric";
                card.View.Preview(peek, card.At.x > 0);
                if (peek)
                {
                    float side = card.At.x > 0 ? -1 : 1;
                    peekLabel.gameObject.SetActive(true);
                    peekLabel.text = card.State.Other.IsShadow ? "🌑 Shadow side" : "☀️ Holy side";
                    peekLabel.rectTransform.Put(UiKit.Center, card.At.x + side * card.Height * CardShape * 0.92f, card.At.y + card.Height * 0.58f, 300, 34);
                }
            }
            foreach (var key in new[] { selected, hovered })
                if (key >= 0 && hand.TryGetValue(key, out var top)) top.Hit.rectTransform.SetAsLastSibling();
            Highlight();
        }

        // ------------------------------------------------------------ choosing

        private HandCard Held => hand.TryGetValue(dragged >= 0 ? dragged : selected, out var c) ? c : null;

        private bool Valid(HandCard card, string key)
        {
            var c = app.State.Combat;
            if (card == null || c == null || key == null) return false;
            if (card.Face.Target == CardTarget.Enemy) return key.StartsWith("e:") && CombatRules.FindTarget(c, key) != null;
            if (card.Face.Target != CardTarget.Ally || !key.StartsWith("h:")) return false;
            var unit = CombatRules.FindTarget(c, key);
            return unit != null && CombatRules.WhyNot(app.State, Me, card.Instance, unit).Length == 0;
        }

        /// <summary>The units the held card may be used on glow.</summary>
        private void Highlight()
        {
            var card = Held;
            foreach (var pair in ring)
            {
                if (pair.Value == null) continue;
                bool ok = Valid(card, pair.Key);
                var colour = card != null && card.Face.Target == CardTarget.Ally ? UiKit.Green : UiKit.Gold;
                colour.a = !ok ? 0 : pair.Key == aimed ? 1f : 0.55f;
                pair.Value.color = colour;
            }
        }

        private void Say(string words)
        {
            toast.text = words;
            toastLeft = 1.8f;
        }

        private void Deselect()
        {
            if (selected < 0) return;
            selected = -1;
            Layout();
        }

        private void ClickCard(HandCard card)
        {
            if (app.Busy) return;
            if (card.Why.Length > 0) { Say(card.Why); app.Sound.Effect("click"); return; }
            if (selected != card.Key)
            {
                selected = card.Key;
                app.Sound.Effect("click", 0.6f);
                Layout();
                return;
            }
            if (card.Face.Target == CardTarget.None) { app.PlayCard(card.Key, null); return; }
            var only = ring.Keys.Where(k => Valid(card, k)).ToList();
            if (only.Count == 1) app.PlayCard(card.Key, only[0]);
        }

        private void ClickUnit(string key)
        {
            if (app.Busy || selected < 0 || !hand.TryGetValue(selected, out var card) || !Valid(card, key)) return;
            app.PlayCard(card.Key, key);
        }

        private void BeginDrag(HandCard card)
        {
            if (app.Busy) return;
            if (card.Why.Length > 0) { Say(card.Why); return; }
            dragged = card.Key;
            selected = -1;
            hovered = -1;
            Layout();
        }

        private Vector2 Local2D(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, app.uiCamera, out var at);
            return at;
        }

        private string UnitUnder(PointerEventData e)
        {
            var found = new List<RaycastResult>();
            EventSystem.current.RaycastAll(e, found);
            foreach (var r in found)
                if (r.gameObject.name.StartsWith("unit ")) return r.gameObject.name.Substring(5);
            return null;
        }

        private void Drag(HandCard card, PointerEventData e)
        {
            if (dragged != card.Key) return;
            var at = Local2D(e.position);
            if (card.Face.Target == CardTarget.None)
            {
                card.View.Go(at, card.Height * 0.85f, 0, 0.5f);
                return;
            }
            var under = UnitUnder(e);
            aimed = Valid(card, under) ? under : null;
            arrow.Arcs.Clear();
            arrow.Arcs.Add(new ArcGraphic.Arc { From = card.At + new Vector2(0, card.Height * 0.4f), To = at, Colour = aimed != null ? UiKit.Green : UiKit.Gold, Width = 9 });
            arrow.Redraw();
            Highlight();
        }

        private void EndDrag(HandCard card, PointerEventData e)
        {
            if (dragged != card.Key) return;
            var at = Local2D(e.position);
            var target = card.Face.Target == CardTarget.None ? null : UnitUnder(e);
            dragged = -1;
            aimed = null;
            arrow.Arcs.Clear();
            arrow.Redraw();
            if (card.Face.Target == CardTarget.None) { if (at.y > PlayLine && app.PlayCard(card.Key, null)) return; }
            else if (Valid(card, target) && app.PlayCard(card.Key, target)) return;
            Layout();
        }

        // ------------------------------------------------------------ curses, scry, the boss

        private void Curse(CombatState c)
        {
            UiKit.Empty(modal);
            var h = c.Heroes[Me];
            if (app.State.Combat != c || c.CurseChoice == null || h == null || h.Curse != null || h.Hp <= 0) return;
            var dim = UiKit.Image(modal, "Dim", new Color(0, 0, 0, 0.72f), null, true);
            dim.rectTransform.Stretch();
            var title = UiKit.Label(dim.transform, "Title", "Choose your curse", 52, UiKit.Purple, TextAlignmentOptions.Center, true);
            title.rectTransform.Put(UiKit.Center, 0, 180, 900, 70);
            var sub = UiKit.Label(dim.transform, "Sub", "It lasts for this fight.", 26, UiKit.Dim);
            sub.rectTransform.Put(UiKit.Center, 0, 122, 900, 40);
            for (int i = 0; i < c.CurseChoice.Length; i++)
            {
                var curse = SpireCatalog.Curses[c.CurseChoice[i]];
                int which = i;
                var b = UiKit.Button(dim.transform, "curse-" + i, $"{curse.Name}\n<size=64%>{curse.Text}</size>", 34, () => app.ChooseCurse(which), new Color32(0x2a, 0x14, 0x33, 250));
                b.Rect().Put(UiKit.Center, (i - (c.CurseChoice.Length - 1) / 2f) * 470, -30, 440, 210);
                b.Caption().enableAutoSizing = false;
                b.Caption().rectTransform.Stretch(20, 16, 20, 16);
            }
        }

        private void Scry(CombatState c)
        {
            var h = c.Heroes[Me];
            if (app.State.Combat != c || h == null || h.Scry.Count == 0) { scrying = null; return; }
            var cards = h.Scry.ToList();
            string these = Me + ":" + string.Join(",", cards.Select(x => x.Key));
            if (these == scrying && app.Grid.Visible) return;
            scrying = these;
            app.Grid.OpenToggle($"Scry {cards.Count} — click cards to discard; the rest stay on top",
                cards.Select(x => CardFaceState.Of(x.Def, h.ShadowForm || x.Dark, x.Upgraded)).ToList(),
                n => n == 0 ? "Keep all" : $"Done (discard {n})",
                picked => app.FinishScry(picked.Select(i => cards[i].Key).ToArray()));
        }

        private void BossIntro(CombatState c)
        {
            if (c.Kind != "boss" || c.Turn != 1 || introduced == c || app.State.Combat != c) return;
            var boss = c.Enemies.Find(e => e.Def.IsBoss);
            if (boss == null) return;
            introduced = c;
            UiKit.Empty(splash);
            modal.gameObject.SetActive(false);   // the curse choice waits until the boss has been named
            var dim = UiKit.Image(splash, "Boss intro", new Color(0.02f, 0, 0.01f, 0.86f), null, true);
            dim.rectTransform.Stretch();
            var group = dim.gameObject.AddComponent<CanvasGroup>();
            var a = UiKit.Label(dim.transform, "Kind", "Boss fight", 40, UiKit.Red, TextAlignmentOptions.Center, true);
            a.rectTransform.Put(UiKit.Center, 0, 110, 1200, 60);
            var b = UiKit.Label(dim.transform, "Name", boss.Name, 96, UiKit.Gold, TextAlignmentOptions.Center, true);
            b.rectTransform.Put(UiKit.Center, 0, 10, 1700, 130);
            var t = UiKit.Label(dim.transform, "Tip", boss.Def.Tip ?? "", 30, UiKit.Ink);
            t.rectTransform.Put(UiKit.Center, 0, -100, 1100, 110);
            Pointable.On(dim).Click = _ => UiKit.Empty(splash);
            app.Sound.Effect("horn");
            StartCoroutine(Fade(group, dim.gameObject, 3.2f));
        }

        private static IEnumerator Fade(CanvasGroup group, GameObject go, float seconds)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                if (go == null) yield break;
                group.alpha = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((seconds - t) / 0.5f);
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        // ------------------------------------------------------------ what happened

        public void EnemyTurn()
        {
            hovered = selected = dragged = -1;
            arrow.Arcs.Clear();
            arrow.Redraw();
            var c = Fight;
            if (c == null) return;
            arcs.Arcs.Clear();
            arcs.Redraw();
            Controls(c);
            foreach (var card in hand.Values) { card.State.Unplayable = true; card.View.Show(card.State); card.Signature = ""; }
            Layout();
        }

        /// <summary>The numbers that rise from those hit, healed or changed since the last time.</summary>
        public void Floats(CombatState c)
        {
            if (c != shown || !Visible) return;
            int i = 0;
            var stacked = new Dictionary<string, float>();   // how far down the next word on each unit starts
            foreach (var fx in c.Fx)
            {
                if (fx.Seq <= fxSeen) continue;
                fxSeen = fx.Seq;
                stacked.TryGetValue(fx.Target, out float below);
                stacked[fx.Target] = below + (fx.Style.Contains("crit") ? 62 : fx.Style.StartsWith("dmg") || fx.Style == "heal" ? 48 : 34);
                StartCoroutine(Float(fx.Target, fx.Text, fx.Style, i++ * 0.11f, below));
                FloatLog += fx.Target + " " + fx.Text + ";";
                if (FloatLog.Length > 2000) FloatLog = FloatLog.Substring(FloatLog.Length - 1000);
            }
        }

        private IEnumerator Float(string unit, string words, string style, float delay, float below)
        {
            yield return new WaitForSeconds(delay);
            if (!foot.TryGetValue(unit, out var low)) yield break;
            var at = new Vector2(low.x, Mathf.Lerp(low.y, head[unit].y, 0.68f) - below);
            bool crit = style.Contains("crit");
            var colour = style.StartsWith("dmg") ? (crit ? new Color(1f, 0.66f, 0.15f) : new Color(1f, 0.36f, 0.3f))
                       : style == "heal" ? UiKit.Green : style == "arm" ? UiKit.Blue : UiKit.Purple;
            var label = UiKit.Label(floats, "float", crit ? words + "!" : words, crit ? 66 : style.StartsWith("dmg") || style == "heal" ? 50 : 30, colour, TextAlignmentOptions.Center, true);
            label.rectTransform.Put(UiKit.Center, at.x, at.y, 500, 80);
            label.Shade();
            for (float t = 0; t < 1.25f; t += Time.deltaTime)
            {
                if (label == null) yield break;
                float pop = 1f + 0.35f * Mathf.Clamp01(1 - t / 0.16f);
                label.rectTransform.localScale = Vector3.one * pop;
                label.rectTransform.anchoredPosition = at + new Vector2(0, Mathf.Sqrt(t) * 80f);
                label.alpha = Mathf.Clamp01((1.25f - t) / 0.4f);
                yield return null;
            }
            if (label != null) Destroy(label.gameObject);
        }

        private void Update()
        {
            if (splash.childCount == 0 && !modal.gameObject.activeSelf) modal.gameObject.SetActive(true);
            if (toastLeft > 0)
            {
                toastLeft -= Time.deltaTime;
                toast.alpha = Mathf.Clamp01(toastLeft / 0.4f);
                if (toastLeft <= 0) toast.text = "";
            }
        }
    }
}
