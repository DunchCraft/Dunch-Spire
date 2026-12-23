using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    /// <summary>Constants, small helpers and damage. The other parts of this class: Play, Enemies and Rounds.</summary>
    public static partial class CombatRules
    {
        public const int HandLimit = 10, PowerCap = 3, StatCap = 10, ThornsPerHit = 10, MaxEnemies = 5;
        public static readonly string[] Cantrips = { "sb_c1", "sb_c2", "sb_c3", "sb_c4", "sb_c5" };

        public static int StanceBonus(HeroCombatState h) => h.Buffs["w_warlord"] != 0 ? 1 : 0; // Warlord Stance: +1 to every Stance bonus
        public static int ResourceCap(HeroCombatState h, string k) { var r = SpireCatalog.Resources[k]; return r.Cap + (r.IsRune && h.Buffs["d_mastery"] != 0 ? 1 : 0); }
        internal static string NameOf(SpireState st, HeroCombatState h) => st.Players[h.Id].Name;

        internal static void Fx(CombatState c, Unit t, string text, string style = "")
        {
            c.Fx.Add(new FxEvent { Seq = ++c.FxSeq, Target = t.TargetKey, Text = text, Style = style });
            if (c.Fx.Count > 36) c.Fx.RemoveRange(0, c.Fx.Count - 36);
        }

        internal static void Log(CombatState c, string t)
        {
            c.Log.Add(t);
            if (c.Log.Count > 80) c.Log.RemoveRange(0, c.Log.Count - 80);
        }

        /// <summary>Adds up everything that happens inside fn, for the battle log.</summary>
        internal static Tally Count(CombatState c, Action fn)
        {
            var prev = c.Tally; var t = c.Tally = new Tally();
            try { fn(); }
            finally { c.Tally = prev; prev?.Add(t); }
            return t;
        }

        // ---------- damage to enemies ----------
        /// <summary>raw: from an effect, not a card's own hit. attack: Thorns strike back.</summary>
        internal static int HurtEnemy(SpireToolkit g, EnemyInstance t, double amount, bool attack = false, bool raw = false, bool pierce = false, bool crit = false)
        {
            var c = g.C; var m = t.Def.M;
            int d = Math.Max(0, JsMath.Round(amount * (t.Status["vuln"] != 0 ? 1.5 : 1)));
            if (t.Status["plates"] > 0 && !pierce) { d = JsMath.Ceil(d / 2.0); t.Status.Tick("plates"); }
            int blocked = pierce ? 0 : Math.Min(t.Armor, d);
            t.Armor -= blocked;
            int through = d - blocked;
            t.Hp -= through; t.DamageThisTurn += through;
            if (c.Tally != null) { c.Tally.Damage += through; c.Tally.EnemyBlocked += blocked; }
            Fx(c, t, through != 0 ? "-" + through : "Blocked", crit ? "dmg crit" : "dmg");
            if (g.H != null)
            {
                g.H.Turn["dd"] += through;
                if (t.Status["c_leech"] != 0 && through > 0 && g.H.Hp > 0) g.Heal(g.H, Math.Max(1, JsMath.Round(through * 0.25)), true);
            }
            if (attack && m.Thorns != 0 && g.H.Hp > 0) HurtHero(g.St, c, null, g.H, m.Thorns);
            if (t.Hp <= 0) KillEnemy(g, t);
            return through;
        }

        internal static void KillEnemy(SpireToolkit g, EnemyInstance t)
        {
            var c = g.C; var m = t.Def.M;
            if (m.Revive > 0 && !t.Revived)
            {
                t.Revived = true; t.Hp = JsMath.Round(t.MaxHp * m.Revive); t.Status.Clear();
                Fx(c, t, "Rises again!", "st"); Log(c, $"{t.Name} rises again.");
                return;
            }
            t.Hp = 0; Log(c, $"{t.Name} is defeated.");
            foreach (var e in c.Enemies)
                if (e.Hp > 0 && e.Def.M.Avenge != 0) { e.Status["str"] += e.Def.M.Avenge; Fx(c, e, "Enraged", "st"); }
            if (g.H != null) g.Fire(HookEvent.Kill, new HookArgs { Unit = t });
            foreach (var id in c.Heroes.Keys)
                if (c.Heroes[id].Hp > 0) SpireToolkit.For(g.St, c, id).Fire(HookEvent.EnemyDied, new HookArgs { Unit = t }); // every hero hears about it (Spite Charm)
        }

        // ---------- damage to heroes ----------
        /// <summary>Health lost on a hero's own turn.</summary>
        internal static void Pain(SpireToolkit g, int n) { g.H.Turn["sd"] += n; g.Fire(HookEvent.Pain, new HookArgs { N = n }); }

        /// <summary>e is null for damage no enemy dealt by hand (heat, the enemy's own Thorns).</summary>
        internal static int HurtHero(SpireState st, CombatState c, EnemyInstance e, HeroCombatState h, double amount, bool single = false, bool pierce = false)
        {
            if (h.Hp <= 0) return 0;
            if (h.Status["immune"] != 0) { Fx(c, h, "Immune", "st"); return 0; }
            double x = amount;
            if (e != null) { x += e.Status["str"]; if (e.Status["weak"] != 0) x *= 0.75; if (e.Status["chill"] != 0) x *= 0.75; }
            if (h.Status["vuln"] != 0) x *= 1.5;
            if (h.Curse == "expose" && e != null) x *= 1.25;
            if (e != null && h.InStance("berserker")) x += 2;
            if (e != null && single && h.Status["ward"] > 0) x *= 0.65;
            int n = Math.Max(0, JsMath.Round(x));
            int blocked = pierce ? 0 : Math.Min(h.Armor, n);
            h.Armor -= blocked;
            int through = n - blocked;
            h.Hp -= through; if (h.Hp <= 0 && h.Status["undying"] != 0) h.Hp = 1;
            if (c.Tally != null) { c.Tally.HeroDamage += through; c.Tally.HeroBlocked += blocked; }
            Fx(c, h, through != 0 ? "-" + through : "Blocked", "dmg");
            if (through > 0) h.Fight["hurt"] = 1;
            if (e != null)
            {
                c.WasAttacked = true;
                var g = SpireToolkit.For(st, c, h.Id);
                if (blocked > 0 && h.Buffs["p_warrior"] != 0 && h.Fight["irR"] < 2) { h.Fight["irR"]++; g.Gain("resolve", 1); }
                if (through > 0 && h.Buffs["p_barbarian"] != 0) g.Gain("fury", n >= 8 ? 2 : 1);
                if (through > 0) g.Fire(HookEvent.Took, new HookArgs { N = through });
                if (e.Hp > 0)
                {
                    g.Fire(HookEvent.Hurt, new HookArgs { Unit = e, N = through, N2 = n });
                    if (h.Status["thorns"] != 0 && e.Hp > 0) g.Raw(e, Math.Min(h.Status["thorns"], Math.Max(ThornsPerHit, through)));
                    if (h.Status["icebar"] != 0 && e.Hp > 0) g.Apply(e, "chill", h.Status["icebar"]);
                    if (e.Def.M.Leech && through > 0 && e.Hp > 0) { e.Hp = Math.Min(e.MaxHp, e.Hp + through); Fx(c, e, "+" + through, "heal"); }
                }
                g.FireAll(HookEvent.AllyHit, new HookArgs { Unit = h, Unit2 = e });
            }
            if (!c.EnemyPhase && through > 0 && h.Hp > 0) Pain(SpireToolkit.For(st, c, h.Id), through);
            if (h.Hp <= 0) HeroFalls(st, c, h);
            return through;
        }

        internal static void HeroFalls(SpireState st, CombatState c, HeroCombatState h)
        {
            var name = NameOf(st, h);
            if (h.Status["gspirit"] != 0)
            {
                h.Hp = Math.Min(h.MaxHp, h.Status["gspirit"]); h.Status.Remove("gspirit");
                Fx(c, h, "Guardian Spirit", "heal"); Log(c, $"A Guardian Spirit keeps {name} standing.");
                return;
            }
            h.Hp = 0; h.Done = true; h.Demons = new List<Summon>(); h.Totems = new List<Summon>();
            h.Discard.AddRange(h.Hand.Where(x => !x.Fleeting && !x.Def.Face.Ethereal));
            h.Hand = new List<CardInstance>(); h.Scry = new List<CardInstance>();
            Log(c, $"{name} has fallen.");
        }

        // ---------- helpers the relics and the screen share ----------
        internal static bool AimsAt(EnemyInstance e, HeroCombatState h)
        {
            var it = e?.Intent;
            if (it == null || !it.HasDamage || e.Status["stun"] != 0 || h == null) return false;
            return it.Kind == "A" || it.Kind == "C" || it.Targets.Contains(h.Id);
        }

        /// <summary>Class resources worth gaining (not Insanity).</summary>
        internal static IEnumerable<string> ResourceKeys(PlayerRun p) => SpireCatalog.Classes[p.Cls].Resources.Where(k => k != "insanity");

        /// <summary>The hero's class resource; for a Death Knight, his emptiest Rune.</summary>
        internal static string MainResource(HeroCombatState h, PlayerRun p) => ResourceKeys(p).OrderBy(k => h.Res[k]).First();

        public static int PotionLimit(PlayerRun p) => p.Has("rx_band") ? 4 : 3;
    }
}
