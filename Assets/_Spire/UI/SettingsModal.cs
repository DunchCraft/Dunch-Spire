using TMPro;
using UnityEngine;

namespace Spire.UI
{
    /// <summary>Card size, music, sounds and how the camera moves. Kept from one game to the next.</summary>
    public sealed class SettingsModal : SpireScreen
    {
        protected override void Build() { }

        public override void Refresh()
        {
            UiKit.Empty(root);
            var dim = UiKit.Image(root, "Dim", new Color(0.02f, 0.01f, 0.03f, 0.82f), null, true);
            dim.rectTransform.Stretch();
            var box = UiKit.Panel(dim.transform, "Box", new Color(0.085f, 0.06f, 0.1f, 0.98f));
            box.rectTransform.Put(UiKit.Center, 0, 0, 860, 600);
            var title = UiKit.Label(box.transform, "Title", "Settings", 46, UiKit.Gold, TextAlignmentOptions.Center, true);
            title.rectTransform.Put(UiKit.Top, 0, -18, 800, 56);

            Row(box.transform, "Card size in hand", -100);
            var size = UiKit.Label(box.transform, "Size", $"{app.Hud.CardSize:0.00}×", 24, UiKit.Ink, TextAlignmentOptions.Right);
            size.rectTransform.Put(UiKit.TopRight, -36, -104, 100, 36);
            var cards = UiKit.Slider(box.transform, "slider-zoom", 0.6f, 1.5f, app.Hud.CardSize, v => { app.Hud.SetCardSize(v); size.text = $"{app.Hud.CardSize:0.00}×"; });
            cards.Rect().Put(UiKit.TopLeft, 330, -108, 370, 30);

            Row(box.transform, "Music", -170);
            string[] levels = { "Off", "Quiet", "On" };
            for (int i = 0; i < 3; i++)
            {
                int level = i;
                Choice(box.transform, "btn-music-" + i, levels[i], app.Sound.Level == i, 330 + i * 160, -166, 150, () =>
                {
                    app.Sound.Level = level;
                    app.Sound.Want(app.State.Phase == Spire.Engine.SpirePhase.Combat ? (app.State.Combat.Kind == "boss" ? "boss" : "fight") : null);
                    app.Bar.Refresh();
                    Refresh();
                });
            }

            Row(box.transform, "Sound effects", -240);
            var sounds = UiKit.Slider(box.transform, "slider-sounds", 0f, 1f, app.Sound.EffectsLevel, v => app.Sound.EffectsLevel = v);
            sounds.Rect().Put(UiKit.TopLeft, 330, -248, 370, 30);

            Row(box.transform, "Camera", -310);
            Choice(box.transform, "btn-camera-3d", "3D: drifts and shakes", !app.StillCamera, 330, -306, 232, () => { app.StillCamera = false; Refresh(); });
            Choice(box.transform, "btn-camera-still", "2.5D: holds still", app.StillCamera, 572, -306, 232, () => { app.StillCamera = true; Refresh(); });

            Row(box.transform, "Picture", -380);
            Choice(box.transform, "btn-fullscreen", UnityEngine.Screen.fullScreen ? "Play in a window" : "Play full screen", false, 330, -376, 300,
                   () => { UnityEngine.Screen.fullScreen = !UnityEngine.Screen.fullScreen; Show(false); });

            var close = UiKit.Button(box.transform, "btn-settings-close", "Close", 28, () => Show(false), new Color32(0x6e, 0x22, 0x1c, 250));
            close.Rect().Put(UiKit.Bottom, app.Session.Online ? -250 : -150, 28, 240, 60);
            var quit = UiKit.Button(box.transform, "btn-quit", "Quit the game", 24, () => Application.Quit());
            quit.Rect().Put(UiKit.Bottom, app.Session.Online ? 250 : 150, 28, 240, 60);
            if (app.Session.Online)
            {
                var leave = UiKit.Button(box.transform, "btn-settings-leave", "Leave the room", 24, () => { Show(false); app.Leave(); });
                leave.Rect().Put(UiKit.Bottom, 0, 28, 240, 60);
            }
        }

        private static void Row(Transform box, string words, float y)
        {
            var label = UiKit.Label(box, words, words, 26, UiKit.Ink, TextAlignmentOptions.Left);
            label.rectTransform.Put(UiKit.TopLeft, 40, y, 280, 40);
        }

        private static void Choice(Transform box, string name, string words, bool on, float x, float y, float width, System.Action click)
        {
            var button = UiKit.Button(box, name, words, 21, click, on ? new Color32(0x4a, 0x37, 0x1c, 250) : UiKit.Raised);
            button.Rect().Put(UiKit.TopLeft, x, y, width, 46);
        }
    }
}
