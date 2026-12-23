using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Spire.UI
{
    /// <summary>Short notes about the room that fade by themselves: who came and went, and why something was not done.</summary>
    public sealed class Toasts : SpireScreen
    {
        private const float Life = 4.5f;
        private GameObject held;   // stays up for as long as there is no host
        private readonly List<(TextMeshProUGUI Label, float Born)> lines = new List<(TextMeshProUGUI, float)>();

        /// <summary>The latest note, for tests.</summary>
        public string Last { get; private set; } = "";

        protected override void Build() { }
        public override void Refresh() { }

        public void Say(string words)
        {
            if (string.IsNullOrEmpty(words)) return;
            Last = words;
            var label = UiKit.Label(root, "note", words, 26, UiKit.Gold, TextAlignmentOptions.Center, true).Shade();
            lines.Add((label, Time.unscaledTime));
            while (lines.Count > 3) Remove(0);
            Stack();
        }

        private void Remove(int i)
        {
            if (lines[i].Label != null) Destroy(lines[i].Label.gameObject);
            lines.RemoveAt(i);
        }

        private void Stack()
        {
            for (int i = 0; i < lines.Count; i++)
                lines[i].Label.rectTransform.Put(UiKit.Top, 0, -150 - i * 38, 1300, 36);
        }

        private void HoldWhileHostless()
        {
            bool lost = app.Session != null && app.Session.HostLost;
            if (lost == (held != null)) return;
            if (!lost) { Destroy(held); held = null; return; }
            var box = UiKit.Panel(root, "host-lost", new Color(0.085f, 0.06f, 0.1f, 0.98f), raycast: false);
            box.rectTransform.Put(UiKit.Center, 0, 90, 1200, 190);
            var words = UiKit.Label(box.transform, "Words", "Lost the host. Waiting for a new one…\nAfter a crash this can take two minutes.\n" +
                                    $"Longer than that? Leave the room and join {app.Session.Code} again.", 30, UiKit.Gold, TextAlignmentOptions.Center, true);
            words.rectTransform.Stretch(20, 10, 20, 10);
            held = box.gameObject;
        }

        private void Update()
        {
            HoldWhileHostless();
            bool gone = false;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                float age = Time.unscaledTime - lines[i].Born;
                if (age > Life) { Remove(i); gone = true; }
                else lines[i].Label.alpha = Mathf.Clamp01((Life - age) / 0.6f);
            }
            if (gone) Stack();
        }
    }
}
