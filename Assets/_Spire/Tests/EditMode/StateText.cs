// Unity's analyzer asks for a clean-up of static fields between play sessions; the ones here are never written to.
#pragma warning disable UAL0010, UAL0013
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Spire.Data;
using Spire.Engine;

namespace Spire.Tests
{
    /// <summary>The whole state of a run as text. stateText in Tools/ExtractSpireData/golden.mjs writes exactly the same for the web game.</summary>
    internal static class StateText
    {
        internal static string Bits(double x) => BitConverter.DoubleToInt64Bits(x).ToString("x16");
        private static string B(bool x) => x ? "1" : "0";
        private static string L<T>(IEnumerable<T> l) => l == null ? "" : string.Join(",", l);
        private static readonly Dictionary<CardType, string> Letter = new Dictionary<CardType, string> { { CardType.None, "" }, { CardType.Attack, "A" }, { CardType.Spell, "S" }, { CardType.Skill, "K" }, { CardType.Buff, "P" } };

        private static string Nums(CounterMap m)
        {
            if (m == null) return "";
            return L(m.Keys.Where(k => m[k] != 0).OrderBy(k => k, StringComparer.Ordinal).Select(k => k + ":" + m[k]));
        }

        private static string Card(CardInstance c) => c.Key + "." + c.Id + (c.Upgraded ? "+" : "") + "/" + c.CostDelta + (c.Free ? "z" : "") + (c.Fleeting ? "e" : "") + (c.IsEcho ? "h" : "") + (c.DrawnLive ? "m" : "") + (c.Dark ? "d" : ""); // these run for every card after every step: joined, not formatted
        private static string Summons(List<Summon> l) => string.Join(" ", l.Select(t => $"{t.Id}.{t.Turns}({L(t.V)}){t.SoulsOnSacrifice}"));
        private static string Items(List<ShopItem> l) => L(l.Select(x => $"{x.Id}@{x.Price}{(x.Sold ? "s" : "")}{(x.Sale ? "S" : "")}{(x.Half ? "H" : "")}"));

        internal static string Of(SpireState st)
        {
            var o = new List<string>(); var c = st.Combat;
            o.Add($"{st.Phase.ToString().ToLowerInvariant()};{st.Act};{(st.Pos != null ? st.Pos.Row + "," + st.Pos.Node : "-")};{L(st.Trail)};{L(st.Bosses)};{L(st.Votes.Keys.Select(k => k + ":" + st.Votes[k]))};{B(st.ForceVote)};{L(st.Done.Keys.Where(k => st.Done[k]))};{L(st.SeenElites)};{L(st.SeenEvents)};{st.EventId};{st.LastFightKind};{B(st.NextAct)}");
            o.Add($"dice {st.Rng.A},{st.Rng.B},{st.Rng.C},{st.Rng.D}");
            if (st.Map != null) o.Add("map " + L(st.Map.Start) + " " + string.Join(" ", st.Map.Nodes.Select(n => n.Id + n.Type + ":" + Bits(n.Depth) + ":" + Bits(n.X) + ":" + Bits(n.Y) + ":" + B(n.Between) + ":" + (n.Roll < 0 ? "-" : Bits(n.Roll)) + ":" + L(n.To))));
            foreach (var id in st.Players.Keys)
            {
                var p = st.Players[id];
                o.Add($"P {id};{p.Name};{p.Cls};{p.Hp}/{p.MaxHp};{p.Gold};{L(p.Deck.Select(x => x.Id + (x.Upgraded ? "+" : "")))};{L(p.Relics)};{L(p.Potions)};{B(p.Waiting)};{(p.Debt != null ? $"{p.Debt.Gold},{p.Debt.Rooms},{p.Debt.MaxHpCost}" : "")};{(p.Invest != null ? $"{p.Invest.Gold},{p.Invest.Rooms}" : "")};{p.News};{p.BandolierAct};{p.CampfireAct}");
            }
            foreach (var id in st.Offers.Keys)
            {
                var f = st.Offers[id]; var s = f.Shop;
                var offer = $"O {id};{f.Gold};{L(f.Cards)};{L(f.Relics)};{f.Potion};{B(f.TookCard)}{B(f.TookRelic)}{B(f.CampUsed)};{f.CampDid};{f.Message};{(s != null ? Items(s.Cards) + "|" + Items(s.Relics) + "|" + Items(s.Potions) + "|" + s.RemovePrice : "")}";
                if (offer != $"O {id};0;;;;000;;;") o.Add(offer); // the web game's database keeps no empty offers
            }
            if (st.Phase == SpirePhase.Map) o.Add($"next {L(RunRules.Choices(st))};{RunRules.RoomsToBoss(st)}");
            if (c != null)
            {
                o.Add($"C {c.Kind};{c.Turn};{c.NextEnemyUid};{c.NextCardKey};{c.FxSeq};{c.PartySize};{Bits(c.Aim)},{Bits(c.AddHp)},{Bits(c.AddDamage)},{Bits(c.ThresholdMul)};{L(c.CurseChoice)};{B(c.EnemyPhase)}{B(c.WasAttacked)};{(c.Last != null ? $"{c.Last.By},{c.Last.CardId},{c.Last.Seq}" : "")}");
                foreach (var e in c.Enemies)
                {
                    var t = e.Intent;
                    o.Add($"E {e.Uid};{e.Id};{e.Name};{e.Hp}/{e.MaxHp};{e.Armor};{Nums(e.Status)};{e.DamageThisTurn};{Bits(e.DamageMul)};{e.MoveIndex};{(t != null ? $"{t.Kind},{string.Join("+", t.Targets)},{(t.HasDamage ? t.Damage.ToString() : "-")},{t.Times},{t.Amount},{t.Strength},{t.Status},{t.Summon},{t.Threshold},{t.TurnsLeft}" : "")};{(e.Pedestal == EnemyInstance.LeadPedestal ? "L" : e.Pedestal == EnemyInstance.NoPedestal ? "-" : e.Pedestal.ToString())};{e.Plates};{e.WindUpLeft};{B(e.Raged)}{B(e.Revived)}{B(e.HalfDone)};{e.ActedOnTurn};{e.DoomBonus}");
                }
                foreach (var id in c.Heroes.Keys)
                {
                    var h = c.Heroes[id]; var t = h.Turn;
                    o.Add($"H {id};{h.Hp}/{h.MaxHp};{h.Armor};{h.Energy},{h.EnergyNext};{Nums(h.Status)};{Nums(h.Buffs)};{Nums(h.BuffUp)};{string.Join(" ", h.BuffValues.Keys.Where(k => h.BuffValues[k].Length > 0).Select(k => k + "=" + L(h.BuffValues[k])))};{Nums(h.Res)};{Nums(h.Fight)};{Nums(t.Counters)};{Letter[t.LastType]},{t.Sequence},{t.SecondStance},{(t.NextAttacks != null ? t.NextAttacks.Count + "x" + t.NextAttacks.Damage : "")},{Nums(t.ResourcesAtEnd)};{h.Stance};{B(h.Voidform)}{B(h.ShadowForm)}{B(h.Done)};{h.Curse};{h.WardedBy};{h.InterceptedBy};{Summons(h.Totems)};{Summons(h.Demons)}");
                    foreach (var (k, l) in new[] { ("draw", h.Draw), ("hand", h.Hand), ("disc", h.Discard), ("exh", h.Exhaust), ("scry", h.Scry) }) o.Add($" {k} {string.Join(" ", l.Select(Card))}");
                    if (st.Phase == SpirePhase.Combat)
                    {
                        var x = CombatRules.Incoming(st, h);
                        o.Add(" now " + string.Join(" | ", h.Hand.Select(i => Asked(st, h, i))) + $" >> {x.Total},{x.Net},{x.Dots}");
                    }
                }
                o.Add("fx " + string.Join(" ", c.Fx.Select(f => f.Seq + f.Target + "=" + f.Text + "/" + f.Style)));
                o.AddRange(c.Log.Select(l => "log " + l));
            }
            return string.Join("\n", o);
        }

        /// <summary>What the screen asks about a card in hand.</summary>
        private static string Asked(SpireState st, HeroCombatState h, CardInstance i)
        {
            var c = st.Combat; var def = CombatRules.FaceOf(h, i);
            Unit t = def.Target == CardTarget.Enemy ? c.Enemies.Find(e => e.Hp > 0) : def.Target == CardTarget.Ally ? c.LivingHeroes().Find(a => a != h) ?? h : (Unit)null;
            var rc = CombatRules.ResourceCostOf(h, i); var live = CombatRules.LiveDamagePreview(st, h.Id, i);
            return CombatRules.CostOf(h, i) + "," + (rc != null ? string.Join("+", rc.Select(r => r.Key + r.Amount)) : "") + "," + CombatRules.WhyNot(st, h.Id, i, t) + "," + live.Add + "*" + Bits(live.Mul);
        }

        internal static string Fingerprint(string s)
        {
            unchecked
            {
                uint a = 0x811C9DC5, b = 0x1234567;
                foreach (char ch in s) { a = (a ^ ch) * 0x01000193; b = (b ^ ch) * 0x5BD1E995; b ^= b >> 15; }
                return (a ^ b).ToString("x8");
            }
        }
    }
}
