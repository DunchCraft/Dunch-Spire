using System.Collections.Generic;
using System.Linq;
using Spire.Data;
using Spire.Engine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>
    /// The act's paths on the framed parchment, climbed from the bottom to the boss at the top. The painting fills the
    /// width and scrolls. The party votes on the next room; the same map can be looked at from any other room.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // fixed tables
    public sealed class MapScreenController : SpireScreen
    {
        private const float Wide = 1920f, Tall = Wide * 2720f / 1530f, RoomSize = Wide * 0.054f, BossSize = Wide * 0.09f;
        private const float Grow = Wide / 1530f;   // the web game gives its line widths against the painting's own width

        private static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>
        {
            { "fight", "Fight" }, { "elite", "Elite" }, { "rest", "Camp" }, { "shop", "Shop" }, { "event", "Unknown" }, { "chest", "Treasure" }
        };

        private ScrollRect scroll;
        private RectTransform content, head;
        private string placed;
        private readonly List<Image> pulses = new List<Image>();

        /// <summary>The map is being looked at from another screen.</summary>
        public bool Peeking { get; private set; }
        public float Scrolled => content.anchoredPosition.y;

        public void Peek(bool show)
        {
            Peeking = show;
            Show(show);
            app.Bar.Refresh();
        }

        public override void Show(bool show)
        {
            if (!show) Peeking = false;
            base.Show(show);
        }

        protected override void Build()
        {
            var back = UiKit.Image(root, "Scroll", new Color(0.04f, 0.03f, 0.02f, 0.97f), null, true);
            back.rectTransform.Stretch();
            scroll = back.gameObject.AddComponent<ScrollRect>();
            content = UiKit.Node("Content", back.transform);
            content.Put(UiKit.Top, 0, 0, Wide, Tall);
            scroll.content = content;
            scroll.viewport = back.rectTransform;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            head = UiKit.Node("Head", root).Stretch();
        }

        /// <summary>Where a room is on the painting, from its top left corner: the open parchment down the middle.</summary>
        private static Vector2 Spot(MapNode n) => new Vector2(
            (31f + Mathf.Clamp01(((float)n.X - 0.165f) / 0.67f) * 38f) / 100f * Wide,
            (30f + Mathf.Clamp01(((float)n.Y - 0.147f) / 0.724f) * 50f) / 100f * Tall);

        private static readonly Vector2 BossSpot = new Vector2(0.5f * Wide, 0.19f * Tall);
        private static Vector2 Local(Vector2 spot) => new Vector2(spot.x - Wide / 2f, -spot.y);

        public override void Refresh()
        {
            var st = app.State;
            if (st.Map == null) return;
            UiKit.Empty(content);
            UiKit.Empty(head);
            pulses.Clear();

            var paper = UiKit.Picture(content, "Parchment", app.art.map);
            paper.rectTransform.Stretch();
            var paths = UiKit.Node("Paths", content).Stretch();
            paths.pivot = UiKit.Top;
            var lines = paths.gameObject.AddComponent<PathGraphic>();
            lines.raycastTarget = false;

            var choices = Peeking ? new List<int>() : RunRules.Choices(st);
            var rooms = st.Map.Nodes;
            int here = st.Pos != null && st.Pos.Row >= 0 ? st.Pos.Node : -2;

            // the rooms the party can still get to; everything else is greyed
            var reach = new HashSet<int>();
            var todo = new Stack<int>(here >= 0 && here < rooms.Count ? rooms[here].To : here == -2 ? st.Map.Start : new List<int>());
            while (todo.Count > 0)
            {
                int id = todo.Pop();
                if (id < 0 || id >= rooms.Count || !reach.Add(id)) continue;
                foreach (var next in rooms[id].To) todo.Push(next);
            }
            bool Walked(int a, int b) { int k = st.Trail.IndexOf(a); return k >= 0 && k + 1 < st.Trail.Count && st.Trail[k + 1] == b; }
            void Path(Vector2 a, Vector2 b, bool walked, bool gone)
            {
                var colour = walked ? (Color)new Color32(0x9e, 0x2a, 0x1c, 255) : new Color(58 / 255f, 38 / 255f, 18 / 255f, gone ? 0.24f : 0.72f);
                lines.Lines.Add(new PathGraphic.Line { From = Local(a), To = Local(b), Colour = colour, Width = (walked ? 9 : 6) * Grow, Dash = walked ? 0 : 14 * Grow, Gap = 12 * Grow });
            }

            var mine = st.Players[app.Me];
            bool compass = mine != null && mine.Has("rx_compass");
            foreach (var room in rooms)
            {
                if (room.To.Count > 0)
                    foreach (var j in room.To) Path(Spot(room), Spot(rooms[j]), Walked(room.Id, j), !reach.Contains(j) && !st.Trail.Contains(j));
                else Path(Spot(room), BossSpot, here == room.Id, !reach.Contains(room.Id) && here != room.Id);
            }
            foreach (var room in rooms)
            {
                // Pathfinder's Compass: a mystery room shows what it really holds
                string seen = room.Type == "event" && room.Roll >= 0 && compass ? (room.Roll < 0.1 ? "elite" : room.Roll < 0.3 ? "fight" : "event") : null;
                string tip = seen != null
                    ? $"❓ {(seen == "event" ? "Someone to meet" : seen == "elite" ? "An ambush: an elite fight" : "An ambush: a fight")} (Pathfinder's Compass)"
                    : Kinds.TryGetValue(room.Type, out var kind) ? kind : room.Type;
                string state = here == room.Id ? "here" : st.Trail.Contains(room.Id) ? "past" : reach.Contains(room.Id) ? "" : "gone";
                var edge = room.Type == "elite" ? (Color)new Color32(0x8a, 0x4b, 0xd0, 255) : (Color)new Color32(0x4a, 0x34, 0x1c, 200);
                Room("node-" + room.Id, Spot(room), RoomSize * (room.Between ? 0.84f : 1f), seen ?? room.Type, state, edge, choices.Contains(room.Id), room.Id, tip);
            }

            var bossId = st.Bosses.Count >= st.Act ? st.Bosses[st.Act - 1] : "cinder";
            Room("node-boss", BossSpot, BossSize, "boss_" + bossId, st.Pos != null && st.Pos.Node < 0 ? "here" : "",
                 new Color32(0x9e, 0x2a, 0x1c, 255), choices.Contains(-1), -1, "Boss: " + SpireCatalog.Enemy(bossId).Name);

            Head(st);
            Focus(st, here);
        }

        private void Room(string name, Vector2 spot, float size, string icon, string state, Color edge, bool can, int choice, string tip)
        {
            var st = app.State;
            bool mine = can && st.Votes.Has(app.Me) && st.Votes[app.Me] == choice;

            var box = UiKit.Image(content, name, Color.clear, UiKit.Disc, true);
            box.rectTransform.anchorMin = box.rectTransform.anchorMax = UiKit.Top;
            box.rectTransform.pivot = UiKit.Center;
            box.rectTransform.anchoredPosition = Local(spot);
            box.rectTransform.sizeDelta = new Vector2(size, size);
            box.gameObject.AddComponent<CanvasGroup>().alpha = state == "gone" ? 0.36f : state == "past" ? 0.78f : 1f;

            if (can || state == "here")
            {
                var glow = UiKit.Image(box.transform, "Glow", can ? new Color(1f, 0.82f, 0.25f, 1f) : new Color(0.35f, 0.95f, 0.35f, 0.95f), UiKit.Glow);
                glow.rectTransform.Put(UiKit.Center, 0, 0, size * 2.2f, size * 2.2f);
                if (can) pulses.Add(glow);
            }
            var paper = UiKit.Image(box.transform, "Paper", mine ? new Color(0.49f, 0.92f, 0.49f, 0.8f) : new Color(0.94f, 0.88f, 0.75f, state == "gone" ? 0.6f : 0.75f), UiKit.Disc);
            paper.rectTransform.Stretch();
            var art = UiKit.Picture(box.transform, "Icon", app.art.MapIcon(icon));
            art.rectTransform.Put(UiKit.Center, 0, 0, size * 0.86f, size * 0.86f);
            if (state == "gone") art.color = new Color(0.55f, 0.55f, 0.55f);
            var ring = UiKit.Image(box.transform, "Ring", state == "here" || state == "past" ? (Color)new Color32(0x3f, 0x9e, 0x3f, 255) : can ? (Color)new Color32(0xc9, 0x8a, 0x10, 255) : edge, UiKit.Circle);
            ring.rectTransform.Stretch(-2, -2, -2, -2);

            var voters = can ? st.Votes.Keys.Where(id => st.Votes[id] == choice && st.Players.Has(id)).Select(id => st.Players[id].Name).ToList() : new List<string>();
            if (voters.Count > 0)
            {
                string words = string.Join(", ", voters);
                var pill = UiKit.Image(box.transform, "Votes", new Color(0.08f, 0.055f, 0.03f, 0.92f), UiKit.Fill);
                var text = UiKit.Label(pill.transform, "Text", words, 20, UiKit.Green, TextAlignmentOptions.Center, true);
                float width = Mathf.Min(230, text.GetPreferredValues(words).x + 20), height = text.GetPreferredValues(words, width - 12, 0).y + 6;
                pill.rectTransform.Put(UiKit.Center, 0, -size / 2 - 2 - height / 2, width, height);
                text.rectTransform.Stretch(6, 0, 6, 0);
            }

            var button = box.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            button.interactable = can;
            button.onClick.AddListener(() => app.Vote(choice));
            box.Tip(() => tip);
        }

        private void Head(SpireState st)
        {
            bool several = app.Local.Count > 1;
            bool party = st.Players.Count > 1;
            float height = Peeking ? 130 : 232 + (several ? 34 : 0) + (party ? 56 : 0);
            var panel = UiKit.Panel(head, "Panel", new Color(0.08f, 0.06f, 0.035f, 0.93f), new Color32(0xa8, 0x84, 0x3f, 255));
            panel.rectTransform.Put(UiKit.TopLeft, 14, -74, 440, height);
            var title = UiKit.Label(panel.transform, "Title", Peeking ? $"Act {st.Act} map" : $"Act {st.Act} · choose your path upward", 27, UiKit.Gold, TextAlignmentOptions.TopLeft, true);
            title.rectTransform.Put(UiKit.TopLeft, 16, -12, 410, 36);
            title.enableAutoSizing = true;
            title.fontSizeMin = 18;
            title.fontSizeMax = 27;

            if (Peeking)
            {
                var close = UiKit.Button(panel.transform, "btn-map-close", "Close", 24, () => Peek(false));
                close.Rect().Put(UiKit.BottomLeft, 16, 16, 200, 48);
                return;
            }
            var sub = UiKit.Label(panel.transform, "Sub", "Click a glowing room to vote for it. The room with the most votes is where the party goes. Scroll up to see what lies ahead.", 20, UiKit.Ink, TextAlignmentOptions.TopLeft);
            sub.rectTransform.Put(UiKit.TopLeft, 16, -54, 408, 104);
            if (several)
            {
                var turn = UiKit.Label(panel.transform, "Turn", $"» {st.Players[app.Me]?.Name} is voting", 22, UiKit.Green, TextAlignmentOptions.TopLeft, true);
                turn.rectTransform.Put(UiKit.TopLeft, 16, -160, 408, 30);
            }
            if (party)
            {
                var open = app.InOrder(st.Players.Keys).Where(id => !st.Votes.Has(id) && app.Present(id)).Select(id => st.Players[id].Name).ToList();
                var wait = UiKit.Label(panel.transform, "Waiting", open.Count > 0 ? "Still to vote: " + string.Join(", ", open) : "", 19, UiKit.Dim, TextAlignmentOptions.BottomLeft);
                wait.rectTransform.Put(UiKit.BottomLeft, 16, 70, 408, 50);
                wait.enableAutoSizing = true;
                wait.fontSizeMin = 13;
                wait.fontSizeMax = 19;
            }
            var go = UiKit.Button(panel.transform, "btn-force", "Go with votes so far", 22, () => app.GoWithVotes());
            go.Rect().Put(UiKit.BottomLeft, 16, 16, 300, 48);
            go.interactable = st.Votes.Count > 0 && app.Session.IsHost;
            if (!app.Session.IsHost) go.Caption().text = "The host can hurry the vote";
        }

        /// <summary>Scrolls to where the party stands, once for each place; after that the reader's own scrolling is kept.</summary>
        private void Focus(SpireState st, int here)
        {
            string key = $"{st.Act}|{st.Pos?.Row}|{st.Pos?.Node}|{Peeking}";
            if (key == placed) return;
            placed = key;
            float at = here >= 0 && here < st.Map.Nodes.Count ? Spot(st.Map.Nodes[here]).y
                     : here == -1 ? BossSpot.y : st.Map.Start.Count > 0 ? Spot(st.Map.Nodes[st.Map.Start[0]]).y : Tall;
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(at - 780f, 0, Tall - 1080f));
        }

        private void Update()
        {
            if (pulses.Count == 0) return;
            float k = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f / 1.2f);
            foreach (var glow in pulses)
            {
                if (glow == null) continue;
                var c = glow.color;
                c.a = 0.35f + 0.65f * k;
                glow.color = c;
            }
        }
    }
}
