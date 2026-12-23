using System.Text.RegularExpressions;
using Spire.Data;
using Spire.Engine;
using UnityEngine;

namespace Spire.View.Cards
{
    /// <summary>The words on a card, as rich text. A port of the web game's spCardText and keyword colouring.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // fixed tables
    public static class CardText
    {
        private const string Upgraded = "#1e7a1e", Raised = "#1f9a3a", Lowered = "#c0392b", ShadowNote = "#5b2a9c";
        public static readonly Color Ink = new Color32(0x2b, 0x20, 0x13, 0xff);

        private static readonly (Regex words, string colour)[] Keywords =
        {
            (new Regex(@"\b(Chill(ed|s)?|Frost)\b"), "#1672b8"), (new Regex(@"\b(Burn(ing)?|Fire)\b"), "#c2520c"),
            (new Regex(@"\b(Poison(ed)?)\b"), "#3f8a17"), (new Regex(@"\b(Armor)\b"), "#4a5f73"),
            (new Regex(@"\b(Strength)\b"), "#b3261e"), (new Regex(@"\b(Focus)\b"), "#7b3fc4"),
            (new Regex(@"\b(Vulnerable|Weak(ened)?|Stun(ned|s)?)\b"), "#8a2a6b"), (new Regex(@"\b(Maelstrom|Lightning)\b"), "#0b8f84"),
            (new Regex(@"\b(Kni(fe|ves))\b"), "#55606a"), (new Regex(@"\b(Thorns|Taunt)\b"), "#4a5f73"),
            (new Regex(@"\b(Energy)\b"), "#a86a00"), (new Regex(@"\b(Buff|Imbue)\b"), "#8a6a00"),
            (new Regex(@"\b(Fury)\b"), "#c2520c"), (new Regex(@"\b(Souls?|Shadow Pain|Shadow Form|Torment|demons?)\b"), "#6b2fb8"),
            (new Regex(@"\b(Chi|Flow|Renew)\b"), "#12805a"), (new Regex(@"\b(Death Runes?)\b"), "#3f8a17"),
            (new Regex(@"\b(Blood Runes?)\b"), "#b3261e"), (new Regex(@"\b(Arcane Charges?|cantrips?)\b"), "#7b3fc4"),
            (new Regex(@"\b(Seals?)\b"), "#9a6a00"), (new Regex(@"\b(Runes?)\b(?!<)"), "#1672b8"),
        };

        private static readonly Regex Optional = new Regex(@"\{(\d)\+\}"), Number = new Regex(@"\{(\d)\}");

        public static string Name(CardFace face, bool upgraded) => upgraded ? face.Name + "+" : face.Name;

        /// <summary>
        /// The rules box. live: what the hero's buffs do to damage right now (shown green when raised, red when lowered).
        /// alt: the Shadow face of a Priest card, named under the Light text.
        /// </summary>
        public static string Rules(CardFace face, bool upgraded, CombatRules.LiveDamage? live = null, CardFace alt = null)
        {
            if (live.HasValue && !live.Value.Changes) live = null;
            string text;
            if (upgraded && face.TextUpgraded != null && live == null) text = face.TextUpgraded;
            else
            {
                var values = upgraded ? face.V2 : face.V;
                text = Optional.Replace(face.Text, m =>
                {
                    int i = m.Groups[1].Value[0] - '0';
                    return i < values.Length && values[i] != 0 ? " plus " + values[i] : "";
                });
                text = Number.Replace(text, m =>
                {
                    int i = m.Groups[1].Value[0] - '0';
                    if (i >= values.Length) return "";
                    if (live.HasValue && System.Array.IndexOf(face.DamageIndices, i) >= 0)
                    {
                        int now = live.Value.Of(values[i]);
                        if (now != values[i]) return Coloured(now.ToString(), now > values[i] ? Raised : Lowered);
                    }
                    bool better = upgraded && i < face.V.Length && i < face.V2.Length && face.V[i] != face.V2[i];
                    return better ? Coloured(values[i].ToString(), Upgraded) : values[i].ToString();
                });
            }
            foreach (var (words, colour) in Keywords) text = words.Replace(text, m => Coloured(m.Value, colour));
            if (alt != null && !face.IsShadow) text += $"\n<size=86%><color={ShadowNote}>Shadow: {alt.Name}</color></size>";
            return text;
        }

        private static string Coloured(string s, string colour) => $"<color={colour}><b>{s}</b></color>";

        /// <summary>The colour of the name, by the frame the card wears.</summary>
        public static Color NameColour(string frame)
        {
            switch (frame)
            {
                case "warrior": return new Color32(0xff, 0x74, 0x68, 0xff);
                case "mage": return new Color32(0x8f, 0x9d, 0xff, 0xff);
                case "rogue": return new Color32(0xe3, 0xb0, 0x62, 0xff);
                case "shaman": return new Color32(0x4f, 0xd8, 0xc8, 0xff);
                case "cleric": return new Color32(0xee, 0xf4, 0xff, 0xff);
                case "shadow": return new Color32(0xc7, 0x9b, 0xff, 0xff);
                case "barbarian": return new Color32(0xff, 0x9a, 0x4d, 0xff);
                case "warlock": return new Color32(0x9c, 0xff, 0x5c, 0xff);
                case "monk": return new Color32(0x5f, 0xe3, 0xa6, 0xff);
                case "dk": return new Color32(0x7f, 0xe8, 0xff, 0xff);
                case "spellblade": return new Color32(0xff, 0x7a, 0xe0, 0xff);
                case "paladin": return new Color32(0xff, 0xd4, 0x5a, 0xff);
                default: return new Color32(0xe9, 0xdc, 0xc0, 0xff);
            }
        }
    }
}
