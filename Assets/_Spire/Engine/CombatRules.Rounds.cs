using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    public static partial class CombatRules
    {
        private static readonly string[] DotOrder = { "poison", "burn", "pain", "bleed" };

        /// <summary>Damage over time at the start of a unit's turn.</summary>
        private static void TickDots(SpireState st, CombatState c, Unit t)
        {
            var parts = new List<string>(); int bled = 0;
            foreach (var k in DotOrder)
            {
                if (t.Status[k] <= 0 || t.Hp <= 0) continue;
                int d = t.Status[k]; var label = SpireCatalog.Statuses[k].Name;
                t.Hp -= d; Fx(c, t, "-" + d + " " + label, "dmg"); parts.Add(d + " damage from " + label);
                if (k == "bleed") bled = d;
                t.Status[k] = k != "burn" ? d - 1 : d / 2;
                if (t.Status[k] == 0) t.Status.Remove(k);
            }
            var foe = t as EnemyInstance;
            if (parts.Count > 0) Log(c, (foe != null ? foe.Name : NameOf(st, (HeroCombatState)t)) + " takes " + string.Join(" and ", parts) + ".");
            if (bled != 0 && foe != null)
                foreach (var id in c.Heroes.Keys) if (c.Heroes[id].Hp > 0) SpireToolkit.For(st, c, id).Fire(HookEvent.BleedTick, new HookArgs { Unit = t, N = bled });
            if (t.Hp > 0) return;
            if (foe == null) { HeroFalls(st, c, (HeroCombatState)t); return; }
            var witness = c.LivingHeroes().FirstOrDefault();
            KillEnemy(witness != null ? SpireToolkit.For(st, c, witness.Id) : SpireToolkit.Nobody(st), foe);
        }

        /// <summary>Everyone has ended their turn: end-of-turn effects, the enemies act, and the next turn begins.</summary>
        public static void RunEnemyPhase(SpireState st)
        {
            st.Normalize();
            var c = st.Combat;
            foreach (var id in c.Heroes.Keys)
            {
                var h = c.Heroes[id];
                if (h.Hp <= 0) continue;
                ScryAuto(st, id);
                h.Turn.ResourcesAtEnd = h.Res.Copy();
                var did = Count(c, () => SpireToolkit.For(st, c, id).Fire(HookEvent.TurnEnd)).ToString();
                if (did.Length > 0) Log(c, $"{NameOf(st, h)}'s end-of-turn effects: {did}.");
                var keep = new List<CardInstance>();
                var kept = st.Players[id].Has("rx_keep") ? h.Hand.Find(x => !x.Fleeting && !x.Def.Face.Ethereal) : null; // Keepsake Box
                foreach (var inst in h.Hand)
                {
                    var def = inst.Def.Face;
                    inst.Free = false; inst.DrawnLive = false;
                    if (inst == kept && !def.Retain) { inst.CostDelta = 0; keep.Add(inst); continue; }
                    if (def.EndTurnDamage != 0) { h.Hp -= def.EndTurnDamage; Fx(c, h, "-" + def.EndTurnDamage, "dmg"); }
                    if (inst.Fleeting || def.Ethereal) continue;
                    inst.CostDelta = 0;
                    if (def.Retain) keep.Add(inst); else h.Discard.Add(inst);
                }
                h.Hand = keep; h.Fight.Remove("hurt");
                if (h.Hp <= 0) HeroFalls(st, c, h);
            }
            if (CheckEnd(st)) return;
            c.EnemyPhase = true; c.WasAttacked = false; // from here on, damage to heroes is the enemies' doing
            Log(c, "— The enemies act —");
            foreach (var e in c.Enemies.ToArray())
            {
                if (e.Hp <= 0) continue;
                var m = e.Def.M;
                e.Armor = 0; TickDots(st, c, e);
                if (e.Hp <= 0) continue;
                if (CheckEnd(st)) return;
                if (m.Half != null && !e.HalfDone && e.Hp * 2 <= e.MaxHp) { e.HalfDone = true; Spawn(st, c, m.Half.EnemyId, m.Half.Count); }
                if (e.Status["stun"] != 0) { e.Status.Remove("stun"); Fx(c, e, "Stunned", "st"); Log(c, e.Name + " is stunned and loses its turn."); }
                else Act(st, c, e);
                if (CheckEnd(st)) return;
                if (e.Hp <= 0) continue;
                foreach (var k in new[] { "vuln", "weak", "chill", "c_doom", "c_leech", "c_soul" }) e.Status.Tick(k);
                e.DamageThisTurn = 0;
                if (m.Enrage != null && c.Turn >= m.Enrage.FromTurn) { e.Status["str"] += m.Enrage.Strength; Fx(c, e, "Enrages", "st"); }
                if (m.Regen != 0) e.Armor += m.Regen;
                if (m.Plates != 0) e.Status["plates"] = JsMath.Or(e.Plates, m.Plates);
                if (m.Junk != null && c.Turn % m.Junk.Every == 0)
                    foreach (var h in c.LivingHeroes())
                        for (int i = 0; i < m.Junk.Count; i++) { int at = st.Rng.Range(h.Draw.Count + 1); h.Draw.Insert(at, new CardInstance(m.Junk.CardId, ++c.NextCardKey)); }
                if (m.Heat)
                {
                    var t = Count(c, () => { foreach (var h in c.Heroes.Values) HurtHero(st, c, null, h, c.Turn); });
                    Log(c, $"The heat rises: {t.HeroDamage} damage to the party{(t.HeroBlocked != 0 ? " (" + t.HeroBlocked + " blocked)" : "")}.");
                    if (CheckEnd(st)) return;
                }
            }
            c.Turn++; c.EnemyPhase = false;
            Log(c, $"— Turn {c.Turn} —");
            if (c.Turn > 20) // no fight can stall for ever
            {
                if (c.Turn == 21) Log(c, "The fight drags on: the enemies grow stronger every round.");
                foreach (var e in c.LivingEnemies()) e.Status["str"]++;
            }
            foreach (var e in c.LivingEnemies()) ChooseIntent(st, c, e);
            int tax = c.LivingEnemies().Sum(e => e.Def.M.Tax);
            foreach (var id in c.Heroes.Keys) StartHeroTurn(st, c, id, tax);
            CheckEnd(st);
        }

        private static void StartHeroTurn(SpireState st, CombatState c, string id, int tax)
        {
            var h = c.Heroes[id];
            if (h.Hp <= 0) return;
            var g = SpireToolkit.For(st, c, id); var name = NameOf(st, h);
            if (c.Turn > 1)
            {
                h.Armor = Math.Min(h.Armor, g.FireMax(HookEvent.KeepArmor));
                int floor = g.FireMax(HookEvent.StrengthFloor);
                if (h.Status["str"] > floor) h.Status["str"]--;
                if (h.Status["str"] == 0) h.Status.Remove("str");
                foreach (var k in new[] { "focus", "thorns", "weak", "vuln", "immune", "ward", "chill" }) h.Status.Tick(k);
                h.Status.Remove("taunt"); h.Status.Remove("icebar"); h.Status.Remove("undying");
                foreach (var a in c.Heroes.Values) if (a.InterceptedBy == id) { a.InterceptedBy = null; a.Status.Remove("guarded"); } // this hero's Intercepts end
                TickDots(st, c, h);
                if (h.Hp <= 0) return;
                if (h.Curse == "bleed") { h.Hp -= 2; Fx(c, h, "-2", "dmg"); if (h.Hp <= 0) { HeroFalls(st, c, h); return; } }
                int mend = Math.Min(h.Status["regen"], h.MaxHp - h.Hp);
                h.Status.Tick("regen");
                if (mend > 0) { h.Hp += mend; Fx(c, h, "+" + mend, "heal"); Log(c, $"{name} recovers: {mend} healing."); }
            }
            h.Energy = 3 + h.EnergyNext; h.EnergyNext = 0; h.Turn = new TurnState(); h.Done = false;
            int drained = 0;
            if (h.Buffs["p_cleric"] != 0) // the Descent
            {
                if (h.Voidform)
                {
                    h.Fight["vfN"]++;
                    int t = Math.Min(1 + h.Fight["vfN"], h.Hp - 1);
                    if (t > 0) { h.Hp -= t; Fx(c, h, "-" + t, "dmg"); Log(c, $"The Void drains {name}: {t} damage."); }
                    g.Gain("insanity", -2);
                    if (h.Res["insanity"] == 0) g.ExitVoidform(false);
                }
                else g.Gain("insanity", 1);
                if (h.Fight["drained"] != 0) { h.Fight.Remove("drained"); drained = 1; }
            }
            g.Draw(5 - drained - (h.Curse == "slow" ? 1 : 0) + (h.InStance("serpent") ? 1 : 0));
            var did = Count(c, () => { if (c.Turn == 1) g.Fire(HookEvent.FightStart); g.Fire(HookEvent.TurnStart); }).ToString();
            if (did.Length > 0 && c.Turn > 1) Log(c, $"{name}'s start-of-turn effects: {did}.");
            if (tax > 0) foreach (var x in st.Rng.Shuffle(h.Hand.Where(x => !x.Def.Face.Unplayable)).Take(tax)) x.CostDelta++;
            h.Turn["live"] = 1; // cards drawn from now on count as drawn during the turn (Flow)
            g.Fire(HookEvent.Late);
        }

        /// <summary>
        /// Sets up a fight for everyone who is not sitting out. One or two heroes meet the base numbers; from three on, enemy health and the
        /// damage aimed at the party grow with the number of heroes, plus a little extra per hero past the second from act 2.
        /// </summary>
        /// <summary>lead: the elite to meet instead of a drawn one (the sandbox).</summary>
        public static void StartCombat(SpireState st, string kind, string lead = null)
        {
            st.Normalize();
            var ids = RunRules.Heroes(st); int n = ids.Count, act = st.Act, row = st.Pos != null ? st.Pos.Row : 0;
            var c = st.Combat = new CombatState { Kind = kind };
            var s = SpireCatalog.Scale; var rng = st.Rng;
            double solo = n == 1 ? 0.82 : 1, pm = 1 + 0.9 * (n - 1) + 0.04 * (n - 1) * (n - 1);
            bool big = n >= 3;
            double team = big ? (n - 2) * s.Late[act - 1] : 0, hpUp = 1 + s.TeamHp * (kind == "fight" ? s.FightTeam : s.BossTeam) * team; // health grows half as fast as damage
            int cnt = big ? Math.Min(5, 2 + JsMath.Ceil(n / 2.0)) : 2 + n / 2;
            double spread = big ? s.FightDm * n / cnt * (1 + s.FightTeam * team) : Math.Sqrt(2.0 * n / cnt);
            double aim = big ? (n - 1) / (double)n : 0.6;
            double bossSpread = big ? (1 + s.BossDm * (n - 2) + s.BossTeam * team) * n / Math.Ceiling(n * aim) : Math.Sqrt(n / Math.Ceiling(n * 0.6));
            double aH = new[] { 1, 1.6, 2.3 }[act - 1], aD = new[] { 0.92, 1.25, 1.5 }[act - 1] * solo, grow = 1 + 0.035 * Math.Max(0, row);
            c.PartySize = n; c.Aim = aim; // aim: the share of the heroes a boss or elite attacks at once
            c.AddHp = new[] { 1, 1.7, 2.4 }[act - 1] * (big && kind != "fight" ? 1 + s.AddHp * (n - 2) : 1);
            c.AddDamage = new[] { 0.92, 1.3, 1.6 }[act - 1] * solo * (kind == "fight" ? spread : big ? Math.Sqrt(n / 2.0) : 1);
            c.ThresholdMul = (big ? 0.875 * n : 1 + 0.75 * (n - 1)) * new[] { 1, 1.5, 2.1 }[act - 1];
            void Add(string id, double h, double d) => c.Enemies.Add(MakeEnemy(st, c, id, h, d));

            if (kind == "boss") Add(st.Bosses[act - 1], new[] { 1, 1.7, 2.5 }[act - 1] * pm * hpUp * (n == 1 ? 0.85 : 1), new[] { 1, 1.3, 1.6 }[act - 1] * solo * bossSpread);
            else if (kind == "elite")
            {
                var id = lead ?? rng.Shuffle(SpireCatalog.ElitePool.Where(e => !st.SeenElites.Contains(e))).FirstOrDefault() ?? rng.Shuffle(SpireCatalog.ElitePool)[0];
                st.SeenElites.Add(id); var m = SpireCatalog.Enemy(id).M;
                Add(id, aH * pm * hpUp * (n == 1 ? 0.9 : 1), aD * bossSpread);
                if (m.Pack != null) for (int i = 0; i < m.Pack.Count; i++) Add(m.Pack.EnemyId, c.AddHp, c.AddDamage);
                else if (n >= 3) foreach (var b in rng.Shuffle(SpireCatalog.BasicPool).Take(n >= 6 && m.Cap == null ? 2 : 1)) Add(b, c.AddHp * 1.2, c.AddDamage); // one helper for an elite that raises its own
            }
            else
            {
                double mul = Math.Max(1, (big ? s.FightHp * n : 2 + 1.45 * (n - 1)) / cnt) * grow * hpUp;
                int bigs = act == 1 ? 0 : Math.Min(cnt - (act == 2 ? 1 : 0), act - 1);
                var pool = rng.Shuffle(SpireCatalog.BasicPool); var bp = rng.Shuffle(SpireCatalog.BigPool);
                for (int i = 0; i < cnt; i++)
                {
                    if (i < bigs) Add(bp[i % bp.Count], mul * (act == 3 ? 1.35 : 1), (act == 3 ? 1.25 : 1) * solo * spread);
                    else Add(pool[i % pool.Count], mul * c.AddHp, c.AddDamage);
                }
            }
            c.CurseChoice = c.Enemies.Select(e => e.Def.M.Curses).FirstOrDefault(x => x != null);
            foreach (var id in ids)
            {
                var p = st.Players[id];
                var h = new HeroCombatState(id) { Hp = p.Hp, MaxHp = p.MaxHp, Energy = 3 };
                c.Heroes[id] = h;
                var deck = rng.Shuffle(p.Deck.Select(x => new CardInstance(x.Id, ++c.NextCardKey, x.Upgraded)).ToList());
                h.Draw = deck.Where(x => !x.Def.Face.Innate).Concat(deck.Where(x => x.Def.Face.Innate)).ToList(); // Innate cards are drawn first
                h.Buffs[SpireCatalog.Classes[p.Cls].PassiveId] = 1;
            }
            foreach (var e in c.Enemies) ChooseIntent(st, c, e);
            int tax = c.Enemies.Sum(e => e.Def.M.Tax);
            foreach (var id in ids) StartHeroTurn(st, c, id, tax);
            st.Phase = SpirePhase.Combat; st.Done.Clear(); st.Votes.Clear();
            Log(c, $"The fight begins: {string.Join(", ", c.Enemies.Select(e => e.Name))}.");
        }

        /// <summary>True when the fight is over. It is won when every enemy is down, or when the boss or the elites are: their minions flee.</summary>
        internal static bool CheckEnd(SpireState st)
        {
            var c = st.Combat;
            if (c == null || st.Phase != SpirePhase.Combat) return true;
            var leads = c.Kind == "boss" ? c.Enemies.FindAll(e => e.Def.IsBoss) : c.Kind == "elite" ? c.Enemies.FindAll(e => e.Def.IsElite) : new List<EnemyInstance>();
            if (leads.Count > 0 && leads.All(e => e.Hp <= 0) && c.Enemies.Any(e => e.Hp > 0))
            {
                foreach (var e in c.Enemies) if (e.Hp > 0) e.Hp = 0;
                Log(c, $"With {(leads.Count > 1 ? "their leaders" : leads[0].Name)} down, the rest flee.");
            }
            if (!c.Enemies.Any(e => e.Hp > 0)) { RunRules.WinFight(st); return true; }
            if (c.LivingHeroes().Count == 0) { st.Phase = SpirePhase.Defeat; return true; }
            return false;
        }
    }
}
