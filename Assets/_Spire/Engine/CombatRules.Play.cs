using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    public static partial class CombatRules
    {
        /// <summary>The side of the card that would be played right now.</summary>
        public static CardFace FaceOf(HeroCombatState h, CardInstance inst)
        {
            var d = inst.Def;
            return d.Shadow != null && ((h != null && h.ShadowForm) || inst.Dark) ? d.Shadow : d.Face;
        }

        public static int CostOf(HeroCombatState h, CardInstance inst)
        {
            var def = FaceOf(h, inst);
            if (inst.Free) return 0;
            int c = (inst.Upgraded && def.CostUpgraded >= 0 ? def.CostUpgraded : def.Cost) + inst.CostDelta;
            if (def.Flow != 0 && (inst.DrawnLive || (h.Buffs["mk_infinite"] != 0 && h.Turn["inf"] == 0))) c -= def.Flow;
            var cut = EffectBook.All.Card(def.Key)?.CostCut;
            if (cut != null) c -= cut(h);
            if (def.Type == CardType.Spell && h.Turn["freeS"] != 0) c = 0;
            if (h.Curse == "toll" && h.Turn["n"] == 0) c += 1;
            return Math.Max(0, c);
        }

        /// <summary>The class resources the card asks for right now, after discounts. Empty when it asks for none.</summary>
        public static List<ResourceAmount> ResourceCostOf(HeroCombatState h, CardInstance inst)
        {
            var def = FaceOf(h, inst); var l = new List<ResourceAmount>();
            if (def.ResourceCost == null || inst.Free) return l;
            foreach (var r in def.ResourceCost)
            {
                int n = r.Amount;
                if (r.Key == "charges")
                {
                    n = Math.Max(0, n - h.Turn["rcDisc"]);
                    if (h.Buffs["sb_ascend"] != 0 && r.Amount > 1) n = Math.Max(1, n - 1);
                    if (n == 0) continue;
                }
                if (r.Key == "chi" && h.Turn["nochi"] != 0) continue;
                l.Add(new ResourceAmount(r.Key, n));
            }
            return l;
        }

        public const string ConditionNotMet = "The condition on this card is not met.";

        /// <summary>Why this card cannot be played now, or "" when it can. t may be null while no target is chosen.</summary>
        public static string WhyNot(SpireState st, string heroId, CardInstance inst, Unit t)
        {
            var c = st.Combat;
            if (st.Phase != SpirePhase.Combat || c == null) return "No fight is running.";
            var h = c.Heroes[heroId];
            if (h == null || h.Hp <= 0) return "You are down.";
            if (h.Done) return "You have ended your turn.";
            if (c.CurseChoice != null && h.Curse == null) return "Choose your curse first.";
            if (h.Scry.Count > 0) return "Finish your Scry first.";
            var def = FaceOf(h, inst);
            if (def.Unplayable) return "This card cannot be played.";
            if (CostOf(h, inst) > h.Energy) return "Not enough Energy.";
            foreach (var r in ResourceCostOf(h, inst))
                if (h.Res[r.Key] < r.Amount) { var d = SpireCatalog.Resources[r.Key]; return $"Needs {r.Amount} {(r.Amount == 1 && d.Singular != null ? d.Singular : d.Name)}."; }
            var ok = EffectBook.All.Card(def.Key)?.Condition;
            if (ok != null && !ok(new PlayCheck(h, st.Players[heroId], def.Values(inst.Upgraded)))) return def.ConditionText ?? ConditionNotMet;
            if (h.Voidform && def.Target == CardTarget.Ally && t != null && t != h) return "In Voidform you can only heal or shield yourself.";
            return "";
        }

        /// <summary>A waiting "your next Spell has Echo" that fits this card. Never fits a card that spends a class resource.</summary>
        private static string EchoFlag(HeroCombatState h, CardFace def)
        {
            if (def.ResourceCost != null) return null;
            if (def.Type == CardType.Attack && h.Turn["echoA"] != 0) return "echoA";
            if (def.Type != CardType.Spell) return null;
            if (h.Turn["echoS"] != 0) return "echoS";
            if (h.Turn["echoSh"] != 0 && (def.Subtype == "shadow" || h.ShadowForm)) return "echoSh";
            if (h.Turn["echoL"] != 0 && def.Subtype == "nature") return "echoL";
            if (h.Turn["echoFF"] != 0 && (def.Subtype == "fire" || def.Subtype == "frost")) return "echoFF";
            return null;
        }

        /// <summary>Finds a living target from its key ("e:3" or "h:id").</summary>
        public static Unit FindTarget(CombatState c, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key.StartsWith("h:", StringComparison.Ordinal)) { var h = c.Heroes[key.Substring(2)]; return h != null && h.Hp > 0 ? h : null; }
            return c.Enemies.Find(e => e.TargetKey == key && e.Hp > 0);
        }

        public static bool PlayCard(SpireState st, string heroId, int cardKey, string targetKey)
        {
            st.Normalize();
            var c = st.Combat; var h = c?.Heroes[heroId];
            if (h == null) return false;
            int idx = h.Hand.FindIndex(x => x.Key == cardKey);
            if (idx < 0) return false;
            var inst = h.Hand[idx]; var def = FaceOf(h, inst);
            Unit t = null;
            if (def.Target == CardTarget.Enemy) { t = FindTarget(c, targetKey) as EnemyInstance; if (t == null) return false; }
            if (def.Target == CardTarget.Ally) { t = FindTarget(c, targetKey) as HeroCombatState; if (t == null) return false; }
            if (WhyNot(st, heroId, inst, t).Length > 0) return false;

            var name = st.Players[heroId].Name;
            var g = new SpireToolkit(st, heroId) { Card = def };
            int cost = CostOf(h, inst); var rc = ResourceCostOf(h, inst);
            bool isA = def.Type == CardType.Attack, isS = def.Type == CardType.Spell;
            h.Energy -= cost;
            if (isS && h.Turn["freeS"] != 0) h.Turn["freeS"] = 0;
            g.Cx.Cost = cost; g.Cx.Target = t; g.Cx.Upgraded = inst.Upgraded; g.Cx.V = def.Values(inst.Upgraded);
            g.Cx.Alternates = (isA && h.Turn.LastType == CardType.Spell) || (isS && h.Turn.LastType == CardType.Attack);

            // one-shot bonuses waiting for this card
            if (isA)
            {
                g.Cx.Bonus = h.Turn["nextA"] + h.Turn["nextAS"]; h.Turn.Remove("nextA"); h.Turn.Remove("nextAS");
                if (h.Turn.NextAttacks != null && h.Turn.NextAttacks.Count > 0) { g.Cx.Bonus += h.Turn.NextAttacks.Damage; if (--h.Turn.NextAttacks.Count == 0) h.Turn.NextAttacks = null; }
            }
            else if (isS)
            {
                bool dark = def.Subtype == "shadow" || h.ShadowForm;
                g.Cx.Bonus = h.Turn["nextAS"]; h.Turn.Remove("nextAS");
                g.Cx.SpellCrit = h.Turn["critS"] + (dark ? h.Turn["critSh"] : 0); h.Turn.Remove("critS"); if (dark) h.Turn.Remove("critSh");
            }
            string flag = inst.IsEcho || def.Echo ? null : EchoFlag(h, def); // an Echo copy never echoes again
            bool echo = !inst.IsEcho && (def.Echo || flag != null);
            if (flag != null) h.Turn.Remove(flag);
            if (!def.KeepsDiscount) h.Turn.Remove("rcDisc");
            h.Hand.RemoveAt(idx);

            var tally = Count(c, () =>
            {
                foreach (var r in rc) g.Cx.Paid[r.Key] = g.Spend(r.Key, r.Amount);
                if (def.Type == CardType.Buff) g.AddBuff(def.PowerId, inst.Upgraded, g.Cx.V);
                else EffectBook.All.Card(def.Key).Play(g, t, g.Cx.V);
                if (h.Turn["echoNow"] != 0) { h.Turn.Remove("echoNow"); if (!inst.IsEcho) echo = true; }
                if (isA) h.Turn.Remove("nextChill");
                g.Fire(HookEvent.Play, new HookArgs { Card = def, N = cost });
            });
            var did = tally.ToString();

            // the Priest in the Light: the first card each turn that heals or shields gives Faith
            if (h.Buffs["p_cleric"] != 0 && !h.Voidform && !def.IsShadow && h.Turn["pf"] == 0 && (tally.Healing > 0 || tally.Armor > 0 || def.HealsOrShields)) { h.Turn["pf"] = 1; g.Gain("faith", 1); }

            h.Turn["n"]++;
            if (isA) h.Turn["a"]++;
            if (isS) h.Turn["s"]++;
            if (def.Type == CardType.Skill) h.Turn["k"]++;
            if (isA || isS) h.Turn.Sequence += isA ? "A" : "S";
            h.Turn.LastType = def.Type; h.Turn["lastCost"] = cost;
            h.Turn.Subtypes.Add(def.Subtype.Length > 0 ? def.Subtype : "-");
            if (isS && def.Subtype == "shadow") h.Fight["shsp"]++;
            if (t is EnemyInstance foe && foe.Hp > 0 && foe.Status["c_soul"] != 0 && h.Buffs["p_warlock"] != 0 && (isA || isS)) g.Gain("souls", 1);
            if (h.Turn["astroDraw"] != 0) { h.Turn.Remove("astroDraw"); g.Draw(1); }

            inst.CostDelta = 0; inst.Free = false; inst.DrawnLive = false; inst.Dark = false;
            if (inst.Fleeting || (def.Token && (def.Exhaust || def.Ethereal))) { } // it only existed for this turn: simply gone
            else if (def.StaysInHand) h.Hand.Add(inst);
            else if (def.Exhaust || (def.ExhaustUpgraded && inst.Upgraded)) { h.Exhaust.Add(inst); g.Fire(HookEvent.Exhausted, new HookArgs { Inst = inst, Card = def }); }
            else if (def.Type == CardType.Buff) h.Exhaust.Add(inst);
            else h.Discard.Add(inst);

            // Echo: a free copy goes to the hand, to play again on anyone this turn
            if (echo && st.Phase == SpirePhase.Combat && h.Hp > 0)
            {
                if (h.Hand.Count < HandLimit) { h.Hand.Add(new CardInstance(inst.Id, ++c.NextCardKey, inst.Upgraded) { Free = true, Fleeting = true, IsEcho = true }); Fx(c, h, "Echo", "st"); }
                else Log(c, $"{name}'s hand was full, so the Echo copy of {def.Name} was lost.");
            }
            c.Last = new LastPlay { By = heroId, CardId = inst.Id, Seq = (c.Last?.Seq ?? 0) + 1 };
            var on = t == null ? "" : " on " + (t is EnemyInstance en ? en.Name : NameOf(st, (HeroCombatState)t));
            Log(c, $"{name} played {def.Name}{(inst.Upgraded ? "+" : "")}{on}{(did.Length > 0 ? ": " + did : "")}.");
            CheckEnd(st);
            return true;
        }

        /// <summary>What the hero's buffs do to a card's damage numbers right now, before any target is chosen: flat bonus first, then the multiplier.</summary>
        public readonly struct LiveDamage
        {
            public readonly int Add; public readonly double Mul;
            public LiveDamage(int add, double mul) { Add = add; Mul = mul; }
            public bool Changes => Add != 0 || Mul != 1;
            public int Of(int baseDamage) => Math.Max(0, JsMath.Round((baseDamage + Add) * Mul));
        }

        /// <summary>For the card face in hand (green or red numbers). Changes nothing in the state.</summary>
        public static LiveDamage LiveDamagePreview(SpireState st, string heroId, CardInstance inst)
        {
            var c = st.Combat; var h = c?.Heroes[heroId];
            if (h == null) return new LiveDamage(0, 1);
            var def = FaceOf(h, inst); bool isA = def.Type == CardType.Attack;
            if (!isA && def.Type != CardType.Spell) return new LiveDamage(0, 1);
            var g = new SpireToolkit(st, heroId) { Card = def };
            g.Cx.V = def.Values(inst.Upgraded);
            if (def.ResourceCost != null) foreach (var r in def.ResourceCost) g.Cx.Paid[r.Key] = r.Amount;
            g.Cx.Alternates = (isA && h.Turn.LastType == CardType.Spell) || (!isA && h.Turn.LastType == CardType.Attack);
            var nobody = new HookArgs { Unit = new EnemyInstance { Hp = 1, MaxHp = 1, Name = "" } };
            int add = 0;
            if (isA)
            {
                add += h.Status["str"] + g.Fire(HookEvent.AttackBonus, nobody);
                foreach (var k in new[] { "battle", "berserker", "tiger" }) if (h.InStance(k)) add += SpireCatalog.Stances[k].AttackBonus + StanceBonus(h);
                add += h.Turn["nextA"] + h.Turn["nextAS"] + (h.Turn.NextAttacks != null && h.Turn.NextAttacks.Count > 0 ? h.Turn.NextAttacks.Damage : 0);
            }
            else add += h.Status["focus"] + g.Fire(HookEvent.SpellBonus, nobody) + (h.Voidform && def.IsShadow ? 3 : 0) + h.Turn["nextAS"];
            return new LiveDamage(add, (h.Status["weak"] != 0 ? 0.75 : 1) * (h.Curse == "dull" ? 0.8 : 1));
        }

        /// <summary>The player has looked at the Scry cards: drop holds the keys to discard, the rest go back on top in the same order.</summary>
        public static bool ScryDone(SpireState st, string heroId, IReadOnlyList<int> drop)
        {
            st.Normalize();
            var c = st.Combat; var h = c?.Heroes[heroId];
            if (h == null || h.Scry.Count == 0) return false;
            var keep = new List<CardInstance>();
            foreach (var x in h.Scry) if (drop != null && drop.Contains(x.Key)) h.Discard.Add(x); else keep.Add(x);
            for (int i = keep.Count - 1; i >= 0; i--) h.Draw.Add(keep[i]);
            int n = h.Scry.Count - keep.Count;
            h.Scry = new List<CardInstance>();
            Log(c, $"{NameOf(st, h)} scries{(n > 0 ? " and discards " + n + " card" + (n > 1 ? "s" : "") : "")}.");
            return true;
        }

        /// <summary>For a hero who ends the turn mid-Scry: cards that cannot be played are thrown away.</summary>
        private static void ScryAuto(SpireState st, string heroId)
        {
            var h = st.Combat.Heroes[heroId];
            if (h.Scry.Count > 0) ScryDone(st, heroId, h.Scry.Where(x => x.Def.Face.Unplayable).Select(x => x.Key).ToList());
        }

        public static bool UsePotion(SpireState st, string heroId, int slot)
        {
            st.Normalize();
            var c = st.Combat; var p = st.Players[heroId];
            if (st.Phase != SpirePhase.Combat || c == null || p == null) return false;
            var h = c.Heroes[heroId];
            if (h == null || h.Hp <= 0 || slot < 0 || slot >= p.Potions.Count) return false;
            var id = p.Potions[slot]; p.Potions.RemoveAt(slot);
            var g = new SpireToolkit(st, heroId);
            var did = Count(c, () => EffectBook.All.PotionEffect(id)(g)).ToString();
            Log(c, $"{p.Name} drank a {SpireCatalog.Potions[id].Name}{(did.Length > 0 ? ": " + did : "")}.");
            CheckEnd(st);
            return true;
        }
    }
}
