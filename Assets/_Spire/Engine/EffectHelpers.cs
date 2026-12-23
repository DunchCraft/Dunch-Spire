using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    /// <summary>Small questions and moves several generated effects share (the sp... helpers next to the effects in spire.js).</summary>
    internal static class EffectHelpers
    {
        private static readonly string[] Curses = { "c_doom", "c_leech", "c_soul" };
        internal static readonly string[] Debuffs = { "vuln", "weak", "poison", "burn", "chill", "bleed", "mark", "stun", "pain", "c_doom", "c_leech", "c_soul" };
        private static readonly string[] Runes = { "rf", "rd", "rb" };

        internal static int CurseCount(EnemyInstance t) => Curses.Count(k => t.Status[k] > 0);
        internal static bool IsCursed(EnemyInstance t) => t != null && CurseCount(t) > 0;
        internal static int DebuffCount(EnemyInstance t) => t == null ? 0 : Debuffs.Count(k => t.Status[k] > 0);
        internal static bool IsDebuff(string s) => Array.IndexOf(Debuffs, s) >= 0;
        internal static bool IsSpell(CardFace c, bool shadow) => c.Type == CardType.Spell && c.IsShadow == shadow;
        internal static string Last3(string s) => s.Length <= 3 ? s : s.Substring(s.Length - 3);

        internal static void CycleStance(SpireToolkit g) => g.EnterStance(g.H.Stance == "tiger" ? "crane" : g.H.Stance == "crane" ? "serpent" : "tiger");

        /// <summary>Gains one random Rune there is room for; fewest: only among the kinds held least.</summary>
        internal static void RandomRune(SpireToolkit g, bool fewest)
        {
            var ks = Runes.Where(k => g.H.Res[k] < CombatRules.ResourceCap(g.H, k)).ToList();
            if (ks.Count == 0) return;
            if (fewest) { int m = ks.Min(k => g.H.Res[k]); ks = ks.FindAll(k => g.H.Res[k] == m); }
            g.Gain(ks[g.Roll(ks.Count)], 1);
        }

        internal static int TotemDamageBonus(SpireToolkit g) => 3 * g.H.Buffs["s_tresonance"];
        internal static int TotemHealBonus(SpireToolkit g) => 2 * g.H.Buffs["s_tresonance"];
        internal static List<HeroCombatState> ByHealth(IEnumerable<HeroCombatState> l) => l.OrderBy(h => (double)h.Hp / h.MaxHp).ToList();
    }
}
