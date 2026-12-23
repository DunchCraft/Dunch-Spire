using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    /// <summary>What the card being played has paid and set up so far.</summary>
    public sealed class PlayContext
    {
        public int Cost, Bonus, SpellCrit;
        public bool Crit;       // this card has landed a Crit
        public bool Alternates; // Spell after Attack, or Attack after Spell
        public bool Upgraded;
        public Unit Target;
        public int[] V = Array.Empty<int>();
        public CounterMap Paid = new CounterMap();
        public List<EnemyInstance> Hits = new List<EnemyInstance>();
        private readonly CounterMap _marks = new CounterMap();
        public int this[string mark] => _marks[mark];
        /// <summary>Remembers that a once-a-turn bonus was used by this card, and passes the bonus through.</summary>
        public int Mark(string mark, int value) { _marks[mark] = 1; return value; }
    }

    /// <summary>
    /// The verbs card effects are written in (spG in spire.js), from the point of view of one hero.
    /// Card is null for effects that do not come from a card being played.
    /// </summary>
    public sealed class SpireToolkit
    {
        public readonly SpireState St;
        public readonly CombatState C;
        public readonly HeroCombatState H; // null only when nobody is left standing
        public readonly PlayerRun P;
        public CardFace Card;
        public PlayContext Cx = new PlayContext();
        private readonly SpireRng _rng;

        public SpireToolkit(SpireState st, string heroId)
        {
            St = st; C = st.Combat; _rng = st.Rng;
            H = C.Heroes[heroId]; P = st.Players[heroId];
        }

        private SpireToolkit As(string heroId) => new SpireToolkit(St, C, heroId);
        private SpireToolkit(SpireState st, CombatState c, string heroId) { St = st; C = c; _rng = st.Rng; H = c.Heroes[heroId]; P = st.Players[heroId]; }
        /// <summary>For enemies that fall with no hero left to see it.</summary>
        internal static SpireToolkit Nobody(SpireState st) => new SpireToolkit(st, st.Combat);
        private SpireToolkit(SpireState st, CombatState c) { St = st; C = c; _rng = st.Rng; }
        internal static SpireToolkit For(SpireState st, CombatState c, string heroId) => new SpireToolkit(st, c, heroId);

        // ---------- who is there ----------
        public List<EnemyInstance> Enemies() => C.LivingEnemies();
        public List<HeroCombatState> Allies() => C.LivingHeroes();
        public List<HeroCombatState> Wounded(int k) => Allies().OrderBy(h => (double)h.Hp / h.MaxHp).Take(k).ToList();
        public HeroCombatState MostWounded() => Wounded(1).FirstOrDefault();

        public EnemyInstance Pick(EnemyInstance except = null)
        {
            var l = Enemies();
            l.Remove(except);
            return l.Count > 0 ? l[_rng.Range(l.Count)] : null;
        }

        public bool Chance(double p) => _rng.Chance(p);
        public int Roll(int n) => _rng.Range(n);
        public List<T> Shuffle<T>(IEnumerable<T> l) => _rng.Shuffle(l);
        public void Fx(Unit t, string text, string style = "") => CombatRules.Fx(C, t, text, style);

        // ---------- hooks ----------
        /// <summary>Runs one event on every buff this hero has, then on every relic, and adds up the numbers they return.</summary>
        public int Fire(HookEvent e, HookArgs a = default)
        {
            int sum = 0;
            foreach (var id in H.Buffs.Keys)
            {
                var h = EffectBook.All.PowerHooks(id)?[e];
                if (h != null) sum += h(this, H.Buffs[id], a);
            }
            foreach (var id in P.Relics)
            {
                var h = EffectBook.All.RelicHooks(id)?[e];
                if (h != null) sum += h(this, 1, a);
            }
            return sum;
        }

        /// <summary>As Fire, but only the best number counts.</summary>
        public int FireMax(HookEvent e)
        {
            int m = 0;
            foreach (var id in H.Buffs.Keys)
            {
                var h = EffectBook.All.PowerHooks(id)?[e];
                if (h != null) m = Math.Max(m, h(this, H.Buffs[id], default));
            }
            foreach (var id in P.Relics)
            {
                var h = EffectBook.All.RelicHooks(id)?[e];
                if (h != null) m = Math.Max(m, h(this, 1, default));
            }
            return m;
        }

        /// <summary>Lets every hero still standing react.</summary>
        public void FireAll(HookEvent e, HookArgs a)
        {
            foreach (var id in C.Heroes.Keys) if (C.Heroes[id].Hp > 0) As(id).Fire(e, a);
        }

        // ---------- damage ----------
        public int CritChance(EnemyInstance t, HitOpts o, CardFace c)
        {
            if (o.SureCrit) return 100;
            int p = 5 + H.Turn["crit"] + o.Crit + Fire(HookEvent.CritBonus, new HookArgs { Unit = t, Card = c });
            p += (H.InStance("berserker") ? 20 : 0) + (H.InStance("tiger") ? 20 : 0);
            if (c.Type == CardType.Spell) p += Cx.SpellCrit;
            return p;
        }

        private static readonly string[] AttackStances = { "battle", "berserker", "tiger" };

        public int Hit(EnemyInstance t, double n, HitOpts o = default)
        {
            if (t == null || t.Hp <= 0 || H.Hp <= 0) return 0;
            var c = Card;
            bool isA = c != null && c.Type == CardType.Attack, isS = c != null && c.Type == CardType.Spell;
            double d = n;
            if (isA)
            {
                d += H.Status["str"] + Fire(HookEvent.AttackBonus, new HookArgs { Unit = t, Opts = o });
                foreach (var k in AttackStances) if (H.InStance(k)) d += SpireCatalog.Stances[k].AttackBonus + CombatRules.StanceBonus(H);
            }
            else if (isS) d += H.Status["focus"] + Fire(HookEvent.SpellBonus, new HookArgs { Unit = t, Opts = o }) + (H.Voidform && c.IsShadow ? 3 : 0);
            if ((isA || isS) && Cx.Bonus != 0 && !o.Proc) { d += Cx.Bonus; Cx.Bonus = 0; }
            bool crit = false;
            if ((isA || isS) && !o.NoCrit && Chance(CritChance(t, o, c) / 100.0)) { crit = true; d *= 1.5; Cx.Crit = true; H.Turn["crits"]++; }
            if (c != null && t.Status["c_doom"] != 0 && (c.ResourceCostOf("souls") != 0 || Cx.Paid["souls"] != 0)) d += JsMath.Or(t.DoomBonus, 3);
            if (H.Status["weak"] != 0) d *= 0.75;
            if (H.Curse == "dull") d *= 0.8;
            int dealt = CombatRules.HurtEnemy(this, t, d, attack: isA, pierce: o.Pierce, crit: crit);
            if (crit)
            {
                Fx(t, "Crit!", "crit"); Fire(HookEvent.Crit, new HookArgs { Unit = t, N = dealt });
                if (t.Hp > 0 && t.Status["bleed"] > 1)
                {
                    int r = t.Status["bleed"] / 2;
                    t.Status["bleed"] -= r; Fx(t, "Rupture", "st");
                    CombatRules.HurtEnemy(this, t, r, raw: true, pierce: true);
                }
            }
            if ((isA || isS) && t.Hp > 0 && t.Status["mark"] > 0 && !o.Proc) // Mark of Judgment
            {
                t.Status.Tick("mark");
                int b = 4;
                foreach (var a in Allies()) b = Math.Max(b, 4 + As(a.Id).Fire(HookEvent.MarkBonus));
                Fx(t, "Judgment", "st"); CombatRules.HurtEnemy(this, t, b, raw: true);
                Heal(H, 2, true); FireAll(HookEvent.Judgment, new HookArgs { Unit = t });
            }
            if (isA && !o.Proc)
            {
                if (H.Turn["nextChill"] != 0 && t.Hp > 0) Apply(t, "chill", H.Turn["nextChill"]);
                if (H.Turn["arcA"] != 0) { int a = H.Turn["arcA"]; H.Turn["arcA"] = 0; foreach (var e in Enemies()) if (e != t) Raw(e, a); }
                if (H.Turn["dblHalf"] != 0 && t.Hp > 0) { int x = H.Turn["dblHalf"]; H.Turn["dblHalf"] = 0; Hit(t, x, new HitOpts { Proc = true }); }
                Fire(HookEvent.Hit, new HookArgs { Unit = t, N = dealt, Opts = o });
            }
            if (!Cx.Hits.Contains(t)) Cx.Hits.Add(t);
            return dealt;
        }

        /// <summary>Damage from an effect: no Strength, Focus or Crit.</summary>
        public int Raw(Unit t, int n) => t != null && t.Hp > 0 && n > 0 ? CombatRules.HurtEnemy(this, (EnemyInstance)t, n, raw: true) : 0;
        public int RawRandom(int n) => Raw(Pick(), n);
        public void HitAll(double n, HitOpts o = default) { o.Aoe = true; foreach (var e in Enemies()) Hit(e, n, o); }
        public void HitRandom(double n, int times = 1, HitOpts o = default) { for (int i = 0; i < times; i++) { var e = Pick(); if (e != null) Hit(e, n, o); } }
        public void Multi(EnemyInstance t, double n, int times, HitOpts o = default) { for (int i = 0; i < times && t != null && t.Hp > 0; i++) Hit(t, n, o); }

        /// <summary>Damage a hero deals to himself: ignores Armor and never takes him below 1 health.</summary>
        public int HurtSelf(int n)
        {
            if (H.Hp <= 0 || n <= 0) return 0;
            int cut = Fire(HookEvent.SelfDamageCut);
            if (cut != 0) n = Math.Max(1, n - cut);
            int t = Math.Min(n, H.Hp - 1);
            if (t > 0)
            {
                H.Hp -= t; Fx(H, "-" + t, "dmg"); if (C.Tally != null) C.Tally.SelfDamage += t;
                H.Fight["hurt"] = 1; Fire(HookEvent.Took, new HookArgs { N = t });
            }
            Fire(HookEvent.SelfHurt, new HookArgs { N = t });
            CombatRules.Pain(this, t);
            return t;
        }

        // ---------- Armor and healing ----------
        /// <summary>quiet: from a passive, a relic or a summon, so nothing else reacts to it.</summary>
        public void Armor(int n, HeroCombatState a = null, bool quiet = false)
        {
            a ??= H;
            if (a.Hp <= 0 || n <= 0) return;
            if (H.Voidform && a != H) return;
            if (!quiet && Card != null && a == H) n += (H.InStance("defensive") ? 3 + CombatRules.StanceBonus(H) : 0) + Fire(HookEvent.ArmorBonus);
            if (a.Curse == "frail") n = JsMath.Floor(n * 0.75);
            a.Armor += n; Fx(a, "+" + n + " Armor", "arm"); if (C.Tally != null) C.Tally.Armor += n;
            if (quiet) return;
            (a == H ? this : As(a.Id)).Fire(HookEvent.ArmorGained, new HookArgs { N = n });
            if (Card != null) Fire(HookEvent.Shield, new HookArgs { Unit = a, N = n });
            if (a != H) { Fire(HookEvent.Give, new HookArgs { Unit = a, N = n }); As(a.Id).Fire(HookEvent.Helped); }
        }

        public int Heal(HeroCombatState a, int n, bool quiet = false)
        {
            if (a == null || a.Hp <= 0 || n <= 0) return 0;
            if (H.Voidform && a != H) return 0;
            if (!quiet && Card != null) n += Fire(HookEvent.HealBonus);
            int h = Math.Min(n, a.MaxHp - a.Hp);
            a.Hp += h; if (h != 0) Fx(a, "+" + h, "heal"); if (C.Tally != null) C.Tally.Healing += h;
            H.Turn["hl"] += n;
            if (H.Buffs["p_cleric"] != 0 && !H.Voidform && n > h)
            {
                int ex = P.Has("cr_c1") ? n - h : (n - h) / 2;
                if (ex > 0) { a.Armor += ex; Fx(a, "+" + ex + " Armor", "arm"); if (C.Tally != null) C.Tally.Armor += ex; }
            }
            if (!quiet)
            {
                Fire(HookEvent.Heal, new HookArgs { Unit = a, N = h, N2 = n });
                if (h > 0) As(a.Id).Fire(HookEvent.Healed, new HookArgs { N = h });
                if (a != H && h > 0) As(a.Id).Fire(HookEvent.Helped);
            }
            return h;
        }

        // ---------- statuses ----------
        private static readonly string[] FriendlyStatuses = { "str", "focus", "thorns", "regen", "ward", "immune", "gspirit", "icebar" };

        /// <summary>exact: bonuses to applied statuses do not count. weak: what a boss or elite gets instead of a Stun.</summary>
        public void Apply(Unit t, string s, int n, bool exact = false, int weak = 0)
        {
            if (t == null || t.Hp <= 0 || n <= 0) return;
            var foe = t as EnemyInstance;
            if (s == "stun" && foe != null && (foe.Def.IsBoss || foe.Def.IsElite)) { s = "weak"; n = JsMath.Or(weak, 2); }
            if (foe != null && !exact)
            {
                if (s == "poison") n += Fire(HookEvent.PoisonBonus);
                else if (s == "burn") n += Fire(HookEvent.BurnBonus);
                else if (s == "pain") n += Fire(HookEvent.PainBonus);
                else if (s == "bleed") n += Fire(HookEvent.BleedBonus);
                else if (s.StartsWith("c_", StringComparison.Ordinal)) n += Fire(HookEvent.CurseBonus);
            }
            bool flag = s == "taunt" || s == "stun" || s == "undying" || s == "guarded";
            if (s == "gspirit" || s == "icebar") t.Status[s] = Math.Max(t.Status[s], n);
            else t.Status[s] = Math.Min(s == "str" || s == "focus" ? CombatRules.StatCap : 99, (flag ? 0 : t.Status[s]) + n);
            Fx(t, SpireCatalog.Statuses[s].Name, "st");
            if (s == "chill" && foe != null) Fire(HookEvent.Chill, new HookArgs { Unit = t });
            Fire(HookEvent.Applied, new HookArgs { Unit = t, Key = s, N = n });
            if (t is HeroCombatState ally && ally != H && Array.IndexOf(FriendlyStatuses, s) >= 0) As(ally.Id).Fire(HookEvent.Helped);
        }

        public void ApplyRandom(string s, int n, bool exact = false) => Apply(Pick(), s, n, exact);
        public void ApplyAll(string s, int n, bool exact = false) { foreach (var e in Enemies()) Apply(e, s, n, exact); }
        public void Stun(EnemyInstance t, int weak = 0) => Apply(t, "stun", 1, weak: weak);

        /// <summary>Breaks all of an enemy's Armor.</summary>
        public void Strip(Unit t) { if (t != null && t.Armor > 0) { Fx(t, "Armor broken", "st"); t.Armor = 0; } }

        private static readonly string[] Cleansable = { "weak", "vuln", "poison", "burn", "bleed", "pain", "chill" };
        public void Cleanse(Unit a) { foreach (var k in Cleansable) a.Status.Remove(k); Fx(a, "Cleansed", "st"); }

        public void Mark(EnemyInstance t, int n)
        {
            if (t == null || t.Hp <= 0) return;
            int g = P.Has("cr_p3") ? 1 : 0;
            t.Status["mark"] = Math.Min(3 + g, t.Status["mark"] + n + g);
            Fx(t, SpireCatalog.Statuses["mark"].Name, "st");
        }

        /// <summary>Sets off a damage-over-time status at once without using it up.</summary>
        public void DotNow(EnemyInstance t, string k)
        {
            if (t == null || t.Hp <= 0 || t.Status[k] <= 0) return;
            Fx(t, SpireCatalog.Statuses[k].Name, "st");
            CombatRules.HurtEnemy(this, t, t.Status[k], raw: true, pierce: true);
            if (k == "bleed") FireAll(HookEvent.BleedTick, new HookArgs { Unit = t, N = t.Status[k] });
        }

        public void Ward(HeroCombatState a, int n)
        {
            if (a == null || a.Hp <= 0 || (H.Voidform && a != H)) return;
            a.Status["ward"] += n; a.WardedBy = H.Id; Fx(a, "Ward", "st");
            if (P.Has("cr_p1")) Armor(5, a, true);
            Fire(HookEvent.WardGiven, new HookArgs { Unit = a });
            if (a != H) As(a.Id).Fire(HookEvent.Helped);
        }

        /// <summary>This hero takes the single-target attacks aimed at an ally this round.</summary>
        public void Intercept(HeroCombatState a)
        {
            if (a == null || a == H || a.Hp <= 0 || H.Voidform) return;
            a.InterceptedBy = H.Id; a.Status["guarded"] = 1; Fx(a, "Intercepted", "st");
            if (P.Has("cr_p1")) Armor(5, a, true);
            Fire(HookEvent.WardGiven, new HookArgs { Unit = a });
            As(a.Id).Fire(HookEvent.Helped);
        }

        // ---------- cards, Energy and class resources ----------
        public void CritThisTurn(int n) => H.Turn["crit"] += n;
        public void Energy(int n) => H.Energy += n;

        public List<CardInstance> Draw(int n, HeroCombatState a = null)
        {
            a ??= H;
            var got = new List<CardInstance>();
            for (int i = 0; i < n; i++)
            {
                if (a.Hand.Count >= CombatRules.HandLimit) break;
                if (a.Draw.Count == 0) { if (a.Discard.Count == 0) break; a.Draw = Shuffle(a.Discard); a.Discard = new List<CardInstance>(); }
                var inst = a.Draw[a.Draw.Count - 1]; a.Draw.RemoveAt(a.Draw.Count - 1);
                if (a.Turn["live"] != 0) inst.DrawnLive = true;
                inst.Dark = false;
                // the Descent: Insanity may turn a card to its Shadow side as it is drawn
                if (a.Buffs["p_cleric"] != 0 && !a.Voidform && inst.Id != "c_flip" && inst.Def.Shadow != null && _rng.NextDouble() < a.Res["insanity"] / 10.0) inst.Dark = true;
                a.Hand.Add(inst); got.Add(inst);
            }
            return got;
        }

        public void AddCards(string id, int n, bool free = false, bool temp = false, bool up = false)
        {
            if (n == 0) n = 1;
            for (int i = 0; i < n; i++)
            {
                var inst = new CardInstance(id, ++C.NextCardKey, up) { Free = free, Fleeting = temp };
                if (H.Hand.Count < CombatRules.HandLimit) H.Hand.Add(inst);
                else if (!inst.Def.Face.Ethereal && !inst.Fleeting) H.Discard.Add(inst);
            }
        }

        public void Cantrip(int n, bool up = false, bool distinct = false)
        {
            var pool = Shuffle(CombatRules.Cantrips);
            for (int i = 0; i < n; i++) AddCards(distinct ? pool[i % pool.Count] : CombatRules.Cantrips[Roll(CombatRules.Cantrips.Length)], 1, up: up);
        }

        public void AddBuff(string id, bool up, int[] v)
        {
            var def = SpireCatalog.Powers[id];
            H.Buffs[id] = Math.Min(JsMath.Or(def.MaxStacks, CombatRules.PowerCap), H.Buffs[id] + 1);
            if (up) H.BuffUp[id] = 1;
            if (H.BuffValues[id] == null || up) H.BuffValues[id] = v;
            Fx(H, def.Name, "st");
        }

        /// <summary>Gains (or, below 0, loses) a class resource.</summary>
        public void Gain(string k, int n)
        {
            int was = H.Res[k], cap = CombatRules.ResourceCap(H, k);
            H.Res[k] = Math.Max(0, Math.Min(cap, was + n));
            if (H.Res[k] > was) Fire(HookEvent.ResourceGained, new HookArgs { Key = k, N = H.Res[k] - was });
            if (k == "insanity" && H.Res[k] >= cap && H.Buffs["p_cleric"] != 0 && !H.Voidform) EnterVoidform();
        }

        public int SpendAll(string k) => Spend(k, H.Res[k]);

        /// <summary>Pays a class resource; returns how much was really paid.</summary>
        public int Spend(string k, int n)
        {
            int have = H.Res[k], amt = Math.Min(have, n);
            if (amt == 0) return 0;
            H.Res[k] = have - amt;
            int was = H.Turn["ru"];
            if (SpireCatalog.Resources[k].IsRune) H.Turn["ru"] = was + amt;
            Fire(HookEvent.Spend, new HookArgs { Key = k, N = amt, N2 = was });
            return amt;
        }

        public void Scry(int n)
        {
            var got = new List<CardInstance>();
            for (int i = 0; i < n; i++)
            {
                if (H.Draw.Count == 0) { if (H.Discard.Count == 0) break; H.Draw = Shuffle(H.Discard); H.Discard = new List<CardInstance>(); }
                got.Add(H.Draw[H.Draw.Count - 1]); H.Draw.RemoveAt(H.Draw.Count - 1);
            }
            H.Scry.AddRange(got); Fx(H, "Scry " + n, "st");
            Fire(HookEvent.Scry, new HookArgs { N = n });
        }

        // ---------- Stances and Voidform ----------
        public void EnterStance(string k)
        {
            var prev = H.Stance;
            if (prev == k) return;
            H.Stance = k; H.Turn["sw"]++;
            if (H.Buffs["mk_celestial"] != 0 && prev != null) H.Turn.SecondStance = prev; // Celestial Unity
            Fx(H, SpireCatalog.Stances[k].Name, "st");
            if (prev == "serpent" || k == "serpent") Gain("chi", 1);
            Fire(HookEvent.StanceChanged, new HookArgs { Key = k, Prev = prev });
        }

        /// <summary>Every card turns Shadow and Shadow Spells hit harder, but allies get no help and health drains each turn.</summary>
        public void EnterVoidform()
        {
            if (H.Voidform || H.Buffs["p_cleric"] == 0) return;
            H.Voidform = true; H.ShadowForm = true; H.Fight["vfN"] = 0;
            Fx(H, "Voidform", "st"); CombatRules.Log(C, $"{P.Name} gives in to the Void: Voidform! Shadow Spells deal +3 damage, but no healing or shielding for allies.");
            Fire(HookEvent.Flip, new HookArgs { Flag = true });
        }

        /// <summary>clean: left by choice, so not drained next turn.</summary>
        public void ExitVoidform(bool clean)
        {
            if (!H.Voidform) return;
            H.Voidform = false; H.ShadowForm = false; H.Res["insanity"] = 0; if (!clean) H.Fight["drained"] = 1;
            foreach (var c in H.Hand) c.Dark = false;
            Fx(H, "Back to the Light", "st"); CombatRules.Log(C, $"{P.Name} returns to the Light{(clean ? "" : ", drained (draws 1 fewer card next turn)")}.");
            Fire(HookEvent.Flip, new HookArgs { Flag = false });
        }

        // ---------- Totems and Demons ----------
        public void SummonTotem(string k, int turns, params int[] v)
        {
            if (P.Has("cr_s3")) turns += 1;
            H.Totems.Add(new Summon(k, turns, v)); if (H.Totems.Count > 3) H.Totems.RemoveAt(0);
            Fx(H, SpireCatalog.Totems[k].Name, "st"); Fire(HookEvent.Summoned, new HookArgs { Key = k });
        }

        public void PulseTotems() { foreach (var t in H.Totems.ToArray()) EffectBook.All.TotemPulse(t.Id)(this, t.V); }

        public void TickTotems()
        {
            PulseTotems();
            foreach (var t in H.Totems) t.Turns--;
            H.Totems = H.Totems.FindAll(t => t.Turns > 0);
        }

        public void SummonDemon(string k, int turns, int[] v, int souls = 0)
        {
            H.Demons.Add(new Summon(k, turns, v, souls));
            if (H.Demons.Count > 3) { var d = H.Demons[0]; H.Demons.RemoveAt(0); Fire(HookEvent.DemonGone, new HookArgs { Summon = d }); }
            Fire(HookEvent.Summoned, new HookArgs { Key = "demon" });
            Fx(H, SpireCatalog.Demons[k].Name + " summoned", "st");
        }

        public void DemonActs(Summon d, EnemyInstance t = null, int extra = 0)
            => EffectBook.All.DemonAction(d.Id)(this, d.V, t != null && t.Hp > 0 ? t : null, extra + Fire(HookEvent.DemonBonus));

        public void TickDemons()
        {
            foreach (var d in H.Demons.ToArray()) DemonActs(d);
            foreach (var d in H.Demons) d.Turns--;
            foreach (var d in H.Demons.FindAll(d => d.Turns <= 0)) Fire(HookEvent.DemonGone, new HookArgs { Summon = d });
            H.Demons = H.Demons.FindAll(d => d.Turns > 0);
        }

        /// <summary>Gives up the oldest Demon; null when there is none.</summary>
        public Summon Sacrifice()
        {
            if (H.Demons.Count == 0) return null;
            var d = H.Demons[0]; H.Demons.RemoveAt(0);
            Fx(H, SpireCatalog.Demons[d.Id].Name + " sacrificed", "st");
            if (d.SoulsOnSacrifice != 0) Gain("souls", d.SoulsOnSacrifice);
            Fire(HookEvent.Sacrifice, new HookArgs { Summon = d });
            return d;
        }
    }
}
