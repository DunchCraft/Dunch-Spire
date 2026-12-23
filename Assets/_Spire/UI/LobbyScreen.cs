using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;
using Spire.Engine;
using Spire.Net;
using Spire.View.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Spire.UI
{
    /// <summary>
    /// Where a game begins: play alone, open a room for friends or join one, and choose a hero. The class being looked at
    /// stands on the left in the flesh, with its passive, resource and starting deck on the right. A player arriving while
    /// a run is under way picks here too, and joins at the next room.
    /// </summary>
    public sealed class LobbyScreen : SpireScreen
    {
        private RectTransform content, detail;
        private GameObject offline, online;
        private TMP_InputField nameField, codeField;
        private TextMeshProUGUI status, roomCode, roomNote;
        private Button join, host, resume;
        private string look, followed;

        /// <summary>The class on show.</summary>
        public string Looking => look;

        protected override void Build()
        {
            content = UiKit.Node("Content", root).Stretch();
            detail = UiKit.Node("Detail", root).Stretch();

            // the room panel is made once: what is being typed in it must outlast redraws
            var box = UiKit.Panel(root, "Room", new Color(0.085f, 0.06f, 0.1f, 0.95f));
            box.rectTransform.Put(UiKit.TopLeft, 20, -90, 540, 236);
            var label = UiKit.Label(box.transform, "Name label", "Your name", 21, UiKit.Dim, TextAlignmentOptions.Left);
            label.rectTransform.Put(UiKit.TopLeft, 16, -14, 130, 36);
            nameField = UiKit.Field(box.transform, "input-name", "Hero", 22, SpireSession.NameLength);
            nameField.Rect().Put(UiKit.TopLeft, 150, -12, 372, 40);
            nameField.onEndEdit.AddListener(v => app.SetName(v));

            var away = UiKit.Node("Offline", box.transform).Stretch();
            offline = away.gameObject;
            host = UiKit.Button(away, "btn-host", "Host co-op", 24, async () => await app.Host(), new Color32(0x1f, 0x3a, 0x4d, 250));
            host.Rect().Put(UiKit.TopLeft, 16, -62, 506, 44);
            codeField = UiKit.Field(away, "input-code", "Room code from the host", 22, 24);
            codeField.Rect().Put(UiKit.TopLeft, 16, -116, 340, 44);
            join = UiKit.Button(away, "btn-join", "Join", 24, async () => await app.Join(codeField.text), new Color32(0x1f, 0x3a, 0x4d, 250));
            join.Rect().Put(UiKit.TopLeft, 366, -116, 156, 44);
            resume = UiKit.Button(away, "btn-resume", "Resume the saved run", 22, () => app.Resume());
            resume.Rect().Put(UiKit.TopLeft, 16, -172, 506, 44);

            var there = UiKit.Node("Online", box.transform).Stretch();
            online = there.gameObject;
            roomCode = UiKit.Label(there, "Code", "", 34, UiKit.Gold, TextAlignmentOptions.Left, true);
            roomCode.rectTransform.Put(UiKit.TopLeft, 16, -62, 384, 46);
            roomCode.enableAutoSizing = true;
            roomCode.fontSizeMin = 18;
            roomCode.fontSizeMax = 34;
            var copy = UiKit.Button(there, "btn-copy", "Copy", 22, () => { GUIUtility.systemCopyBuffer = app.Session.Code; app.Toasts.Say("Room code copied."); });
            copy.Rect().Put(UiKit.TopLeft, 410, -64, 112, 42);
            roomNote = UiKit.Label(there, "Note", "", 19, UiKit.Ink, TextAlignmentOptions.Left);
            roomNote.rectTransform.Put(UiKit.TopLeft, 16, -114, 506, 52);
            var people = UiKit.Button(there, "btn-people", "Players", 22, () => app.Players.Show(true));
            people.Rect().Put(UiKit.TopLeft, 16, -172, 248, 44);
            var leave = UiKit.Button(there, "btn-leave", "Leave the room", 22, () => app.Leave());
            leave.Rect().Put(UiKit.TopLeft, 274, -172, 248, 44);

            status = UiKit.Label(box.transform, "Status", "", 26, UiKit.Gold);
            status.rectTransform.Put(UiKit.TopLeft, 16, -62, 506, 154);
        }

        public override void Refresh()
        {
            var session = app.Session;
            var st = app.State;
            bool connecting = app.Connecting != null || session.Joining;
            bool lobby = st.Phase == SpirePhase.Lobby;

            status.gameObject.SetActive(connecting);
            status.text = app.Connecting ?? "Waiting for the host…";
            offline.SetActive(!connecting && !session.Online);
            online.SetActive(!connecting && session.Online);
            if (!nameField.isFocused) nameField.SetTextWithoutNotify(session.Name ?? "");
            nameField.interactable = !session.Online && !connecting;
            resume.gameObject.SetActive(lobby && session.IsHost);
            resume.interactable = SpireSaveManager.Exists;
            roomCode.text = session.Code ?? "";
            roomNote.text = session.IsHost ? "Friends type this code and press Join." : "You are in the host's room.";

            UiKit.Empty(content);
            UiKit.Empty(detail);
            Head(lobby);
            if (session.Joining) { app.Stage.NoGuest(); return; }

            var mine = st.Players[app.Me];
            string follow = app.Me + ":" + mine?.Cls;
            if (follow != followed || look == null) { followed = follow; look = mine?.Cls ?? look ?? SpireCatalog.Classes.All[0].Id; }

            Tiles(st, mine);
            if (lobby) Roster(st);
            Showcase();
        }

        private void Head(bool lobby)
        {
            var title = UiKit.Label(content, "Title", "DUNCH SPIRE", 58, UiKit.Gold, TextAlignmentOptions.Center, true).Shade();
            title.rectTransform.Put(UiKit.Top, 0, -12, 900, 68);
            title.characterSpacing = 8;
            var sub = UiKit.Label(content, "Sub", lobby ? "Choose your hero" : "A run is under way. Pick a hero and you join at the next room.", lobby ? 28 : 22, UiKit.Ink).Shade();
            sub.rectTransform.Put(UiKit.Top, 0, -78, 900, 36);

            var version = UiKit.Label(content, "Version", "v" + Application.version, 18, UiKit.Ink).Shade();
            version.rectTransform.Put(UiKit.TopLeft, 16, -16, 160, 30);

            var music = UiKit.Button(content, "btn-lobby-music", "♪ Music: " + new[] { "Off", "Quiet", "On" }[app.Sound.Level], 20, () => { app.Sound.Level = (app.Sound.Level + 1) % 3; Refresh(); });
            music.Rect().Put(UiKit.TopRight, -186, -16, 190, 40);
            var settings = UiKit.Button(content, "btn-settings", "⚙ Settings", 20, () => app.Settings.Show(true));
            settings.Rect().Put(UiKit.TopRight, -16, -16, 160, 40);
        }

        // ------------------------------------------------------------ the classes

        private void Tiles(SpireState st, PlayerRun mine)
        {
            var classes = SpireCatalog.Classes.All;
            for (int i = 0; i < classes.Count; i++)
            {
                var cls = classes[i];
                int row = i / 4, inRow = Mathf.Min(4, classes.Count - row * 4);
                float x = -30 + (i % 4 - (inRow - 1) / 2f) * 176, y = 212 - row * 212;

                bool chosen = mine != null && mine.Cls == cls.Id;
                var tile = UiKit.Button(content, "class-" + cls.Id, "", 20, () => { look = cls.Id; app.PickClass(cls.Id); },
                                        chosen ? new Color32(0x4a, 0x37, 0x1c, 248) : new Color32(0x17, 0x12, 0x1b, 236));
                tile.Rect().Put(UiKit.Center, x, y, 170, 204);
                tile.Caption().gameObject.SetActive(false);
                Pointable.On(tile.targetGraphic).Enter = _ => LookAt(cls.Id);

                var art = app.art.Portrait("hs_" + cls.Id);
                var portrait = UiKit.Picture(tile.transform, "Art", art);
                float ratio = art != null ? art.width / (float)art.height : 0.75f;
                portrait.rectTransform.Put(UiKit.Top, 0, -4, Mathf.Min(162, 128 * ratio), 128);

                var name = UiKit.Label(tile.transform, "Name", cls.Name, 21, UiKit.Gold, TextAlignmentOptions.Center, true);
                name.rectTransform.Put(UiKit.Top, 0, -134, 164, 26);
                name.enableAutoSizing = true;
                name.fontSizeMin = 13;
                name.fontSizeMax = 21;
                var hp = UiKit.Label(tile.transform, "Hp", $"❤️ {cls.Hp}", 17, UiKit.Ink);
                hp.rectTransform.Put(UiKit.Top, 0, -160, 164, 20);

                var who = app.InOrder(st.Players.Keys).Where(id => st.Players[id].Cls == cls.Id).Select(id => st.Players[id].Name).ToList();
                if (who.Count == 0) continue;
                var tag = UiKit.Label(tile.transform, "Picked", "✔ " + string.Join(", ", who), 15, UiKit.Green, TextAlignmentOptions.Center, true);
                tag.rectTransform.Put(UiKit.Bottom, 0, 1, 162, 24);
                tag.textWrappingMode = TextWrappingModes.NoWrap;
                tag.overflowMode = TextOverflowModes.Ellipsis;
            }
        }

        private void LookAt(string cls)
        {
            if (look == cls) return;
            look = cls;
            UiKit.Empty(detail);
            Showcase();
        }

        // ------------------------------------------------------------ the one being looked at

        private void Showcase()
        {
            var cls = SpireCatalog.Classes[look];
            app.Stage.Guest("hs_" + cls.Id, new Vector2(0.168f, 0.19f), 0.66f, 1);
            var under = UiKit.Label(detail, "Standing", cls.Name, 34, UiKit.Gold, TextAlignmentOptions.Center, true).Shade();
            under.rectTransform.Put(UiKit.BottomLeft, 40, 154, 500, 44);

            var box = UiKit.Panel(detail, "Showcase", new Color(0.085f, 0.06f, 0.1f, 0.95f));
            box.rectTransform.Put(UiKit.TopRight, -20, -90, 586, 790);
            Line(box, "Name", cls.Name, -12, 52, 42, UiKit.Gold, true);
            Line(box, "Role", cls.Role, -66, 48, 19, UiKit.Dim);

            var resources = cls.Resources.Select(k => SpireCatalog.Resources[k]).Select(r => $"{r.Icon} {r.Name} (up to {r.Cap})");
            Line(box, "Resource", $"❤️ {cls.Hp} health   ⚡ 3 energy" + (cls.Resources.Length > 0 ? "   " + string.Join("   ", resources) : ""), -120, 50, 22, UiKit.Ink);

            var passive = SpireCatalog.Powers.Find(cls.PassiveId);
            if (passive != null)
            {
                Line(box, "Passive name", "Passive: " + passive.Name, -176, 32, 24, UiKit.Gold, true);
                Line(box, "Passive", passive.Text, -210, 172, 20, UiKit.Ink, false, TextAlignmentOptions.Top);
            }

            Line(box, "Deck head", $"Starting deck: {cls.Deck.Length} cards", -396, 30, 24, UiKit.Gold, true);
            var groups = cls.Deck.GroupBy(id => id).Select(g => (Card: SpireCatalog.Card(g.Key), Count: g.Count())).ToList();
            int half = (groups.Count + 1) / 2;
            for (int column = 0; column < 2; column++)
            {
                var words = string.Join("\n", groups.Skip(column * half).Take(half).Select(g => $"{g.Count}× {g.Card.Face.Name}"));
                var list = UiKit.Label(box.transform, "Deck " + column, words, 21, UiKit.Ink, TextAlignmentOptions.TopLeft);
                list.rectTransform.Put(UiKit.TopLeft, 34 + column * 274, -434, 266, 270);
                list.enableAutoSizing = true;
                list.fontSizeMin = 13;
                list.fontSizeMax = 21;
            }

            var see = UiKit.Button(box.transform, "btn-view-deck", "Look at the cards", 24,
                () => app.Grid.Open($"{cls.Name}: starting deck", cls.Deck.Select(id => CardFaceState.Of(SpireCatalog.Card(id))).ToList()));
            see.Rect().Put(UiKit.Bottom, 0, 18, 320, 54);
        }

        private static void Line(Image box, string name, string words, float y, float height, float size, Color colour, bool title = false,
                                 TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var text = UiKit.Label(box.transform, name, words, size, colour, align, title);
            text.rectTransform.Put(UiKit.Top, 0, y, 546, height);
            text.enableAutoSizing = true;
            text.fontSizeMax = size;
            text.fontSizeMin = 11;
        }

        // ------------------------------------------------------------ who is playing

        private void Roster(SpireState st)
        {
            var others = app.InOrder(st.Players.Keys).Where(id => !app.Local.Contains(id)).ToList();
            var all = app.InOrder(app.Local.Concat(others)).ToList();
            // a big party's chips are narrower, so all of it stays on one row
            int count = all.Count;
            float slot = count > 1 ? Mathf.Min(300f, 1872f / count) : 258f, wide = count > 1 ? slot - 50f : 250f, x = 24;
            foreach (var id in all)
            {
                string who = id;
                var p = st.Players[id];
                bool local = app.Local.Contains(id);
                string words = $"{(id == app.Me ? "» " : "")}{app.NameFor(id)} · {(p != null ? SpireCatalog.Classes[p.Cls].Name : "choosing…")}{(local || app.Present(id) ? "" : " · away")}";
                var chip = UiKit.Button(content, "hero-" + id, words, 20, () => app.Control(who), id == app.Me ? new Color32(0x4a, 0x37, 0x1c, 248) : local ? UiKit.Raised : UiKit.Back);
                chip.Rect().Put(UiKit.BottomLeft, x, 90, wide, 46);
                if (local && app.Local.Count > 1)
                {
                    var leave = UiKit.Button(content, "leave-" + id, "✕", 20, () => app.RemoveHero(who));
                    leave.Rect().Put(UiKit.BottomLeft, x + wide + 2, 90, 40, 46);
                }
                x += slot;
            }

            var add = UiKit.Button(content, "btn-add-hero", "+ Add a hero", 24, () => app.AddHero());
            add.Rect().Put(UiKit.BottomLeft, 24, 16, 260, 52);
            add.interactable = all.Count < 10 && app.Local.All(id => st.Players.Has(id));

            var start = UiKit.Button(content, "btn-start", "Start the run", 32, () => app.StartRun(), new Color32(0x6e, 0x22, 0x1c, 250));
            start.Rect().Put(UiKit.BottomRight, -24, 16, 340, 66);
            start.interactable = st.Players.Count > 0;
        }
    }
}
