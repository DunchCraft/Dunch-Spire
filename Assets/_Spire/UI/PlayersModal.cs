using System.Linq;
using Spire.Data;
using Spire.Net;
using TMPro;
using UnityEngine;

namespace Spire.UI
{
    /// <summary>
    /// Who is playing. Anyone can remove someone who is stuck or has gone: the party stops waiting for them, and they come
    /// back by doing anything at all.
    /// </summary>
    public sealed class PlayersModal : SpireScreen
    {
        protected override void Build() { }

        public override void Refresh()
        {
            UiKit.Empty(root);
            var session = app.Session;
            var st = app.State;
            var dim = UiKit.Image(root, "Dim", new Color(0.02f, 0.01f, 0.03f, 0.82f), null, true);
            dim.rectTransform.Stretch();
            var box = UiKit.Panel(dim.transform, "Box", new Color(0.085f, 0.06f, 0.1f, 0.98f));
            box.rectTransform.Put(UiKit.Center, 0, -40, 1040, 760);
            var title = UiKit.Label(box.transform, "Title", "Players", 46, UiKit.Gold, TextAlignmentOptions.Center, true);
            title.rectTransform.Put(UiKit.Top, 0, -16, 900, 56);

            if (session.Online)
            {
                var code = UiKit.Label(box.transform, "Code", "Room code: " + session.Code, 28, UiKit.Ink, TextAlignmentOptions.Right);
                code.rectTransform.Put(UiKit.Top, -90, -80, 700, 40);
                var copy = UiKit.Button(box.transform, "btn-players-copy", "Copy", 20, () => { GUIUtility.systemCopyBuffer = session.Code; app.Toasts.Say("Room code copied."); });
                copy.Rect().Put(UiKit.Top, 350, -80, 120, 40);
            }
            else
            {
                var alone = UiKit.Label(box.transform, "Alone", "This run is on this screen only.", 24, UiKit.Dim);
                alone.rectTransform.Put(UiKit.Top, 0, -80, 900, 36);
                var open = UiKit.Button(box.transform, "btn-open-room", app.Connecting ?? "Open this run to friends", 24, async () => await app.Host(), new Color32(0x1f, 0x3a, 0x4d, 250));
                open.Rect().Put(UiKit.Top, 0, -124, 380, 52);
                open.interactable = session.IsHost && app.Connecting == null;
            }

            float y = session.Online ? -136 : -196;
            foreach (var seat in session.Seats.OrderBy(s => s.Order).Take(12))
            {
                var row = UiKit.Panel(box.transform, "seat-" + seat.Client, UiKit.Back, UiKit.Edge * 0.6f);
                row.rectTransform.Put(UiKit.Top, 0, y, 980, 46);
                bool self = seat.Client == session.Client;
                var name = UiKit.Label(row.transform, "Name", SpireSession.Called(seat) + (self ? " (you)" : "") + (seat.Host ? " · host" : ""), 23, self ? UiKit.Gold : UiKit.Ink, TextAlignmentOptions.Left, true);
                name.rectTransform.Put(UiKit.Left, 14, 0, 330, 40);
                var heroes = st.Players.Keys.Where(id => SpireSession.Owner(id) == seat.Client).Select(id => SpireCatalog.Classes[st.Players[id].Cls].Name + (st.Players[id].Waiting ? " (next room)" : ""));
                var list = UiKit.Label(row.transform, "Heroes", string.Join(", ", heroes), 19, UiKit.Ink, TextAlignmentOptions.Left);
                list.rectTransform.Put(UiKit.Left, 352, 0, 320, 40);
                list.enableAutoSizing = true;
                list.fontSizeMin = 12;
                list.fontSizeMax = 19;
                var how = UiKit.Label(row.transform, "State", seat.Away ? "💤 away" : seat.Connected ? "here" : "reconnecting…", 20, seat.Away ? UiKit.Dim : seat.Connected ? UiKit.Green : UiKit.Gold, TextAlignmentOptions.Left);
                how.rectTransform.Put(UiKit.Left, 684, 0, 150, 40);
                var who = seat;
                if (!self && !seat.Away)
                {
                    var remove = UiKit.Button(row.transform, "btn-remove-" + seat.Client, "Remove", 19, () => { session.Kick(who.Client); Refresh(); });
                    remove.Rect().Put(UiKit.Right, -8, 0, 130, 36);
                }
                else if (self && seat.Away)
                {
                    var here = UiKit.Button(row.transform, "btn-here", "I'm here", 19, () => { session.Here(); Refresh(); });
                    here.Rect().Put(UiKit.Right, -8, 0, 130, 36);
                }
                y -= 50;
            }

            var close = UiKit.Button(box.transform, "btn-players-close", "Close", 28, () => Show(false), new Color32(0x6e, 0x22, 0x1c, 250));
            close.Rect().Put(UiKit.Bottom, session.Online ? -140 : 0, 22, 240, 56);
            if (session.Online)
            {
                var leave = UiKit.Button(box.transform, "btn-players-leave", "Leave the room", 24, () => { Show(false); app.Leave(); });
                leave.Rect().Put(UiKit.Bottom, 140, 22, 240, 56);
            }
        }
    }
}
