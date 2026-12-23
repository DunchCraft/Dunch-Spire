using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Spire.Data;
using Spire.Engine;

namespace Spire.UI
{
    /// <summary>What the screens say about the fight, in the web game's words.</summary>
    public static class Words
    {
        public static string Intent(SpireState st, EnemyInstance e, string me)
        {
            var it = e.Intent;
            if (it == null) return "";
            if (e.Status["stun"] != 0) return "💫 Stunned";
            if (it.Kind == "C")
                return $"🔥 {CombatRules.IntentDamage(e)} to everyone unless it takes {it.Threshold} damage this turn ({System.Math.Min(e.DamageThisTurn, it.Threshold)}/{it.Threshold})";
            if (it.Kind == "W")
                return $"⏳ Guarding: 🛡️ {it.Amount} Armor, no attack. " + (it.TurnsLeft <= 1 ? "Rages at the end of this turn!" : $"Rages in {it.TurnsLeft} turns.") +
                       (e.Def.M.WindUp != null ? $" +{e.Def.M.WindUp.Strength} Strength" : "");

            var targets = CombatRules.IntentTargets(st, e);
            var names = targets.Select(h => h.Id == me ? "you" : st.Players[h.Id].Name).ToList();
            string who = names.Count > 2 ? names[0] + ", " + names[1] + " +" + (names.Count - 2) : string.Join(", ", names);
            string attack = it.HasDamage ? $"⚔️ {CombatRules.IntentDamage(e)}{(it.Times > 1 ? "×" + it.Times : "")} → {who}" : "";
            StatusDef status = string.IsNullOrEmpty(it.Status) ? null : SpireCatalog.Statuses.Find(it.Status);
            switch (it.Kind)
            {
                case "a": return attack;
                case "A": return $"💥 {CombatRules.IntentDamage(e)} to everyone";
                case "b": return $"🛡️ {it.Amount} Armor";
                case "s": return $"💪 +{it.Amount} Strength";
                case "d": return $"{attack} + {status?.Icon}{it.Amount}";
                case "D": return $"{status?.Icon} {it.Amount} {status?.Name} on everyone";
                case "ab": return $"{attack} · 🛡️ {it.Amount}";
                case "x": return $"{status?.Icon} {it.Amount} {status?.Name} → {who}";
                case "bs": return $"🛡️ {it.Amount} Armor · 💪 +{it.Strength} Strength";
                case "S": return $"📯 Calls {it.Amount} {SpireCatalog.Enemy(it.Summon).Name}{(it.Amount > 1 ? "s" : "")}";
                default: return $"💚 Heals {it.Amount}";
            }
        }

        /// <summary>Statuses worth showing, in a steady order.</summary>
        public static IEnumerable<(StatusDef def, int amount)> Statuses(Unit u)
        {
            foreach (var key in u.Status.Keys)
            {
                var def = SpireCatalog.Statuses.Find(key);
                int n = u.Status[key];
                if (def != null && n != 0) yield return (def, n);
            }
        }

        public static string Status(StatusDef def, int amount) => $"<b>{def.Icon} {def.Name}</b> {amount}\n{def.Text}";

        public static string Enemy(CombatState c, EnemyInstance e)
        {
            var s = new StringBuilder($"<b>{e.Name}</b>  {e.Hp}/{e.MaxHp}");
            if (!string.IsNullOrEmpty(e.Def.Tip)) s.Append('\n').Append(e.Def.Tip);
            foreach (var (def, n) in Statuses(e)) s.Append($"\n{def.Icon} <b>{def.Name}</b> {n}: {def.Text}");
            return s.ToString();
        }

        public static string Hero(SpireState st, HeroCombatState h)
        {
            var p = st.Players[h.Id];
            var cls = SpireCatalog.Classes[p.Cls];
            var s = new StringBuilder($"<b>{p.Name}</b> — {cls.Name}  {h.Hp}/{h.MaxHp}");
            var passive = SpireCatalog.Powers.Find(cls.PassiveId);
            if (passive != null) s.Append($"\n<b>{passive.Name}</b>: {passive.Text}");
            foreach (var key in h.Buffs.Keys)
            {
                if (key == cls.PassiveId || h.Buffs[key] == 0) continue;
                var power = SpireCatalog.Powers.Find(key);
                if (power != null) s.Append($"\n<b>{power.Name}</b>{(h.Buffs[key] > 1 ? " ×" + h.Buffs[key] : "")}: {power.Text}");
            }
            if (h.Voidform) s.Append("\n🌑 <b>Voidform</b>: the Shadow side of every card.");
            if (!string.IsNullOrEmpty(h.Stance) && SpireCatalog.Stances.Find(h.Stance) is StanceDef stance) s.Append($"\n{stance.Icon} <b>{stance.Name}</b>: {stance.Text}");
            foreach (var k in cls.Resources) s.Append($"\n{SpireCatalog.Resources[k].Icon} {SpireCatalog.Resources[k].Name} {h.Res[k]}/{CombatRules.ResourceCap(h, k)}");
            foreach (var t in h.Totems) s.Append("\n").Append(Summon(SpireCatalog.Totems.Find(t.Id), t));
            foreach (var d in h.Demons) s.Append("\n").Append(Summon(SpireCatalog.Demons.Find(d.Id), d));
            if (h.Curse != null && SpireCatalog.Curses.Find(h.Curse) is CurseDef curse) s.Append($"\n☠️ <b>{curse.Name}</b>: {curse.Text}");
            foreach (var (def, n) in Statuses(h)) s.Append($"\n{def.Icon} <b>{def.Name}</b> {n}: {def.Text}");
            if (p.Relics.Count > 0) s.Append("\nRelics: " + string.Join(" ", p.Relics.Select(r => SpireCatalog.Relic(r).Icon)));
            return s.ToString();
        }

        public static string Summon(SummonDef def, Summon s) =>
            def == null ? "" : $"{def.Icon} <b>{def.Name}</b> ({s.Turns} turn{(s.Turns == 1 ? "" : "s")}): {def.Describe(s.V)}";

        private static readonly Regex Damage = new Regex(@"\b\d+ damage\b"), Healing = new Regex(@"\b\d+ healing\b"), Armor = new Regex(@"\b\d+ Armor\b");

        public static string Log(string line)
        {
            line = Damage.Replace(line, "<color=#ff8a76>$0</color>");
            line = Healing.Replace(line, "<color=#8fe58a>$0</color>");
            return Armor.Replace(line, "<color=#9cc8ff>$0</color>");
        }
    }
}
