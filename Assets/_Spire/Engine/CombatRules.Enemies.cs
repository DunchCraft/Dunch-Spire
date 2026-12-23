using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    public static partial class CombatRules
    {
        /// <summary>
        /// Each enemy keeps the pedestal it first stood on. The boss (else the elite) gets the big one; everyone else takes the lowest
        /// small one no living enemy is using.
        /// </summary>
        internal static void EnsurePedestals(CombatState c)
        {
            var alive = c.LivingEnemies();
            if (!c.Enemies.Any(e => e.Pedestal == EnemyInstance.LeadPedestal))
            {
                var lead = alive.Find(e => e.Def.IsBoss) ?? (c.Kind == "elite" ? alive.Find(e => e.Def.IsElite) ?? alive.Find(e => e.Def.IsBig) : null);
                if (lead != null && lead.Pedestal == EnemyInstance.NoPedestal) lead.Pedestal = EnemyInstance.LeadPedestal;
            }
            foreach (var e in alive)
            {
                if (e.Pedestal != EnemyInstance.NoPedestal) continue;
                int k = 0;
                while (alive.Any(x => x != e && x.Pedestal == k)) k++;
                e.Pedestal = k;
            }
        }

        private static EnemyInstance MakeEnemy(SpireState st, CombatState c, string id, double hpMul, double dmMul)
        {
            var def = SpireCatalog.Enemy(id); var s = SpireCatalog.Scale;
            int hp = Math.Max(1, JsMath.Round(def.Hp * hpMul * s.CardHp * (0.94 + st.Rng.NextDouble() * 0.12)));
            var e = new EnemyInstance { Uid = ++c.NextEnemyUid, Id = id, Name = def.Name, Hp = hp, MaxHp = hp, DamageMul = dmMul * s.CardDm };
            e.MoveIndex = def.IsBoss ? 0 : st.Rng.Range(def.Pattern.Length);
            if (def.M.Plates != 0) e.Status["plates"] = e.Plates = JsMath.Round(def.M.Plates * Math.Max(1, JsMath.Or(c.PartySize, 1) / 2.0)); // more plates against a bigger party
            if (def.M.Regen != 0) e.Armor = def.M.Regen;
            return e;
        }

        internal static void Spawn(SpireState st, CombatState c, string id, int n)
        {
            for (int i = 0; i < n; i++)
            {
                if (c.LivingEnemies().Count >= MaxEnemies) return;
                var e = MakeEnemy(st, c, id, c.AddHp, c.AddDamage);
                c.Enemies.Add(e); ChooseIntent(st, c, e); Fx(c, e, "Arrives", "st");
            }
        }

        /// <summary>Decides what an enemy will do this round and to whom.</summary>
        private static void ChooseIntent(SpireState st, CombatState c, EnemyInstance e)
        {
            var def = e.Def; var m = def.M;
            var alive = c.LivingHeroes().Select(h => h.Id).ToList();
            int multi = def.IsBoss || (def.IsElite && c.Kind == "elite") ? JsMath.Ceil(alive.Count * c.Aim) : 1;
            var tg = st.Rng.Shuffle(alive).Take(Math.Max(1, multi)).ToList();
            int D(int x) => Math.Max(1, JsMath.Round(x * e.DamageMul));

            // the wind-up: guard for a few turns, then rage for the rest of the fight
            if (m.WindUp != null && !e.Raged)
            {
                if (e.WindUpLeft < 0 && (m.WindUp.HpFraction == 0 || e.Hp <= e.MaxHp * m.WindUp.HpFraction)) e.WindUpLeft = m.WindUp.Turns;
                if (e.WindUpLeft >= 0)
                {
                    e.Intent = new Intent { Kind = "W", Amount = D(m.WindUp.Armor), TurnsLeft = Math.Max(1, e.WindUpLeft), Targets = tg };
                    if (e.WindUpLeft > 0) e.WindUpLeft--;
                    return;
                }
            }
            if (m.Charge != null && (c.Turn + 1) % m.Charge.Every == 0)
            {
                e.Intent = new Intent { Kind = "C", HasDamage = true, Damage = JsMath.Round(m.Charge.Damage * e.DamageMul), Threshold = JsMath.Round(m.Charge.Threshold * c.ThresholdMul), Targets = tg };
                return;
            }
            var mv = def.Pattern[e.MoveIndex % def.Pattern.Length]; e.MoveIndex++;
            // nobody left to call (the field or its own pack is full): attack instead
            if (mv.Kind == "S" && (c.LivingEnemies().Count >= MaxEnemies || (m.Cap != null && CountAlive(c, m.Cap.EnemyId) >= m.Cap.Count)))
                mv = Array.Find(def.Pattern, x => x.Kind == "a") ?? new EnemyMove { Kind = "a", Damage = 8, Times = 1 };
            var it = new Intent { Kind = mv.Kind, Targets = tg };
            switch (mv.Kind)
            {
                case "a": it.HasDamage = true; it.Damage = D(mv.Damage); it.Times = Math.Max(1, mv.Times); break;
                case "A": it.HasDamage = true; it.Damage = D(mv.Damage); break;
                case "b": it.Amount = D(mv.Armor); break;
                case "h": it.Amount = D(mv.Heal); break;
                case "s": it.Amount = mv.Strength; break;
                case "d": it.HasDamage = true; it.Damage = D(mv.Damage); it.Status = mv.Status; it.Amount = mv.Amount; break;
                case "D": case "x": it.Status = mv.Status; it.Amount = mv.Amount; break;
                case "bs": it.Amount = D(mv.Armor); it.Strength = mv.Strength; break;
                case "S": it.Summon = mv.Summon; it.Amount = mv.Amount; break;
                case "ab": it.HasDamage = true; it.Damage = D(mv.Damage); it.Amount = D(mv.Armor); break;
            }
            e.Intent = it;
        }

        private static int CountAlive(CombatState c, string enemyId) => c.Enemies.Count(x => x.Hp > 0 && x.Id == enemyId);

        /// <summary>Who a move really lands on: Taunt pulls it, and Intercept redirects a hit aimed at one hero.</summary>
        internal static List<HeroCombatState> TargetsOf(CombatState c, EnemyInstance e, bool single, SpireRng rng)
        {
            var alive = c.LivingHeroes();
            if (alive.Count == 0) return alive;
            var taunt = alive.Find(h => h.Status["taunt"] != 0);
            if (taunt != null) return new List<HeroCombatState> { taunt };
            var l = (e.Intent?.Targets ?? new List<string>()).Select(id => c.Heroes[id]).Where(h => h != null && h.Hp > 0).ToList();
            if (l.Count == 0) l.Add(alive[rng.Range(alive.Count)]);
            if (single) l = l.Select(h => { var p = c.Heroes[h.InterceptedBy]; return p != null && p.Hp > 0 && h.Status["guarded"] != 0 ? p : h; }).ToList();
            return l;
        }

        private static void Act(SpireState st, CombatState c, EnemyInstance e)
        {
            var it = e.Intent; var m = e.Def.M;
            e.ActedOnTurn = c.Turn;
            if (it == null) return;
            string StatusName(string k) => SpireCatalog.Statuses[k].Name;
            void Debuff(HeroCombatState h, string w, int n) { if (h.Hp > 0) { h.Status[w] = Math.Min(99, h.Status[w] + n); Fx(c, h, StatusName(w), "st"); } }
            string Took(HeroCombatState h, Action fn) { var t = Count(c, fn); return NameOf(st, h) + " for " + t.HeroDamage + " damage" + (t.HeroBlocked != 0 ? " (" + t.HeroBlocked + " blocked)" : ""); }
            var hit = new List<string>();
            switch (it.Kind)
            {
                case "C":
                    if (e.DamageThisTurn >= it.Threshold) { Fx(c, e, "Interrupted!", "st"); e.Status["vuln"]++; Log(c, e.Name + " was interrupted."); }
                    else
                    {
                        foreach (var h in c.LivingHeroes()) hit.Add(Took(h, () => HurtHero(st, c, e, h, it.Damage, pierce: m.Pierce)));
                        Log(c, e.Name + " unleashes its breath: " + string.Join(", ", hit) + ".");
                    }
                    break;
                case "a": case "d": case "ab":
                    foreach (var h in TargetsOf(c, e, true, st.Rng))
                    {
                        hit.Add(Took(h, () => { for (int i = 0; i < it.Times && e.Hp > 0 && h.Hp > 0; i++) HurtHero(st, c, e, h, it.Damage, single: true, pierce: m.Pierce); }));
                        if (it.Kind == "d") Debuff(h, it.Status, it.Amount);
                    }
                    if (it.Kind == "ab" && e.Hp > 0) e.Armor += it.Amount;
                    Log(c, e.Name + " attacks " + string.Join(", ", hit) + (it.Kind == "d" ? ", and inflicts " + it.Amount + " " + StatusName(it.Status) : it.Kind == "ab" ? ", and gains " + it.Amount + " Armor" : "") + ".");
                    break;
                case "A":
                    foreach (var h in c.LivingHeroes()) if (e.Hp > 0) hit.Add(Took(h, () => HurtHero(st, c, e, h, it.Damage, pierce: m.Pierce)));
                    Log(c, e.Name + " strikes everyone: " + string.Join(", ", hit) + ".");
                    break;
                case "b":
                    e.Armor += it.Amount; Fx(c, e, "+" + it.Amount + " Armor", "arm"); Log(c, e.Name + " guards: " + it.Amount + " Armor.");
                    break;
                case "s":
                    e.Status["str"] += it.Amount; Fx(c, e, "Strength", "st"); Log(c, e.Name + " gains " + it.Amount + " Strength.");
                    break;
                case "bs":
                    e.Armor += it.Amount; e.Status["str"] += it.Strength; Fx(c, e, "+" + it.Amount + " Armor", "arm"); Fx(c, e, "Strength", "st");
                    Log(c, e.Name + " readies itself: " + it.Amount + " Armor and " + it.Strength + " Strength.");
                    break;
                case "D":
                    foreach (var h in c.LivingHeroes()) Debuff(h, it.Status, it.Amount);
                    Log(c, e.Name + " inflicts " + it.Amount + " " + StatusName(it.Status) + " on everyone.");
                    break;
                case "x":
                    {
                        var l = TargetsOf(c, e, true, st.Rng);
                        foreach (var h in l) Debuff(h, it.Status, it.Amount);
                        Log(c, e.Name + " inflicts " + it.Amount + " " + StatusName(it.Status) + " on " + string.Join(", ", l.Select(h => NameOf(st, h))) + ".");
                    }
                    break;
                case "h":
                    {
                        var w = c.LivingEnemies().OrderBy(x => (double)x.Hp / x.MaxHp).FirstOrDefault();
                        if (w == null) break;
                        int h = Math.Min(it.Amount, w.MaxHp - w.Hp);
                        w.Hp += h; if (h != 0) Fx(c, w, "+" + h, "heal");
                        Log(c, e.Name + " mends " + (w == e ? "itself" : w.Name) + ": " + h + " healing.");
                    }
                    break;
                case "S":
                    {
                        int before = c.Enemies.Count, room = m.Cap != null ? Math.Max(0, m.Cap.Count - CountAlive(c, m.Cap.EnemyId)) : it.Amount;
                        Spawn(st, c, it.Summon, Math.Min(it.Amount, room));
                        int n = c.Enemies.Count - before;
                        Log(c, n > 0 ? e.Name + " calls " + n + " " + SpireCatalog.Enemy(it.Summon).Name + (n > 1 ? "s" : "") + " to its side." : e.Name + " calls for help, but nothing comes.");
                    }
                    break;
                case "W":
                    e.Armor += it.Amount; Fx(c, e, "+" + it.Amount + " Armor", "arm");
                    if (it.TurnsLeft <= 1)
                    {
                        e.Raged = true; e.Status["str"] += m.WindUp.Strength; Fx(c, e, "Enraged!", "st");
                        Log(c, e.Name + " flies into a rage: " + m.WindUp.Strength + " Strength for the rest of the fight.");
                    }
                    else Log(c, e.Name + " guards (" + it.Amount + " Armor) and gathers its fury. It rages in " + (it.TurnsLeft - 1) + " turn" + (it.TurnsLeft - 1 == 1 ? "" : "s") + ".");
                    break;
            }
        }

        // ---------- what the screen shows about enemies (never touches the run's dice) ----------
        /// <summary>An intent's damage after the enemy's own Strength, Weak and Chill.</summary>
        public static int IntentDamage(EnemyInstance e)
        {
            double n = e.Intent.Damage + e.Status["str"];
            if (e.Status["weak"] != 0) n *= 0.75;
            if (e.Status["chill"] != 0) n *= 0.75;
            return Math.Max(0, JsMath.Round(n));
        }

        public static List<HeroCombatState> IntentTargets(SpireState st, EnemyInstance e) => TargetsOf(st.Combat, e, false, st.Rng.Clone());

        /// <summary>Total: damage aimed at a hero. Net: what gets past Armor. Dots: Poison, Burn and Pain due at the start of the next turn.</summary>
        public readonly struct Threat
        {
            public readonly int Total, Net, Dots;
            public Threat(int total, int net, int dots) { Total = total; Net = net; Dots = dots; }
        }

        public static Threat Incoming(SpireState st, HeroCombatState h) => Incoming(st.Combat, h, st.Rng.Clone());

        /// <summary>With the run's own dice only from inside the rules (Reading Glass), as the original does.</summary>
        internal static Threat Incoming(CombatState c, HeroCombatState h, SpireRng rng)
        {
            if (h == null || h.Hp <= 0) return default;
            int blockable = 0, pierce = 0; bool heat = false;
            int Per(EnemyInstance e, int d)
            {
                double n = d + (e != null ? e.Status["str"] : 0);
                if (e != null && e.Status["weak"] != 0) n *= 0.75;
                if (e != null && e.Status["chill"] != 0) n *= 0.75;
                if (h.Status["vuln"] != 0) n *= 1.5;
                if (h.Curse == "expose" && e != null) n *= 1.25;
                return Math.Max(0, JsMath.Round(n));
            }
            foreach (var e in c.Enemies)
            {
                if (e.Hp <= 0) continue;
                var it = e.Intent; var m = e.Def.M;
                if (m.Heat) heat = true;
                if (it == null || e.Status["stun"] != 0 || !it.HasDamage) continue;
                int n = 0;
                if (it.Kind == "A") n = Per(e, it.Damage);
                else if (it.Kind == "C") n = e.DamageThisTurn >= it.Threshold ? 0 : Per(e, it.Damage);
                else if (TargetsOf(c, e, false, rng).Contains(h)) n = Per(e, it.Damage) * it.Times;
                if (m.Pierce) pierce += n; else blockable += n;
            }
            if (heat) blockable += Per(null, c.Turn);
            int dots = h.Status["poison"] + h.Status["burn"] + h.Status["pain"];
            return h.Status["immune"] != 0 ? new Threat(0, 0, dots) : new Threat(blockable + pierce, Math.Max(0, blockable - h.Armor) + pierce, dots);
        }
    }
}
