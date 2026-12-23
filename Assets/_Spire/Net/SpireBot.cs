using System.Collections.Generic;
using System.Linq;
using Spire.Data;
using Spire.Engine;

namespace Spire.Net
{
    /// <summary>One legal thing for a hero to do, picked at random: for the tests and the automated player.</summary>
    public static class SpireBot
    {
        public static SpireCommand Next(SpireState st, string hero, SpireRng dice, double takeBack = 0.04)
        {
            var me = st.Players[hero];
            if (me == null) return null;
            SpireCommand Say(CommandKind kind, int number = 0, string arg = null, string target = null) =>
                new SpireCommand { Kind = kind, Player = hero, Number = number, Arg = arg, Target = target };

            switch (st.Phase)
            {
                case SpirePhase.Map:
                    if (me.Waiting || st.Votes.Has(hero)) return null;
                    var to = RunRules.Choices(st);
                    return Say(CommandKind.Vote, to[dice.Range(to.Count)]);
                case SpirePhase.Combat:
                    var c = st.Combat;
                    var h = c.Heroes[hero];
                    if (h == null || h.Hp <= 0) return null;
                    if (h.Done) return dice.Chance(takeBack) ? Say(CommandKind.TakeBackTurn) : null;
                    if (c.CurseChoice != null && h.Curse == null) return Say(CommandKind.ChooseCurse, dice.Range(2));
                    if (h.Scry.Count > 0)
                    {
                        var drop = Say(CommandKind.FinishScry);
                        drop.Numbers = h.Scry.Where(_ => dice.Chance(0.4)).Select(x => x.Key).ToArray();
                        return drop;
                    }
                    if (me.Potions.Count > 0 && dice.Chance(0.05)) return Say(CommandKind.UsePotion, 0);
                    var options = new List<(int Key, string Target)>();
                    foreach (var card in h.Hand)
                    {
                        var face = CombatRules.FaceOf(h, card);
                        var targets = face.Target == CardTarget.Enemy ? c.LivingEnemies().Select(e => e.TargetKey).ToArray()
                                    : face.Target == CardTarget.Ally ? c.LivingHeroes().Select(x => x.TargetKey).ToArray() : new string[] { null };
                        foreach (var t in targets)
                            if (CombatRules.WhyNot(st, hero, card, t == null ? null : CombatRules.FindTarget(c, t)).Length == 0) options.Add((card.Key, t));
                    }
                    if (options.Count == 0 || dice.Chance(0.12)) return Say(CommandKind.EndTurn);
                    var pick = options[dice.Range(options.Count)];
                    return Say(CommandKind.PlayCard, pick.Key, null, pick.Target);
                case SpirePhase.Reward:
                case SpirePhase.Chest:
                case SpirePhase.Shop:
                case SpirePhase.Rest:
                case SpirePhase.Event:
                    if (me.Waiting || st.Done[hero]) return null;
                    var offer = st.Offers[hero];
                    if (dice.Chance(0.5))
                    {
                        if (offer != null && !offer.TookCard && offer.Cards.Count > 0) return Say(CommandKind.Room, 0, "card", offer.Cards[dice.Range(offer.Cards.Count)]);
                        if (offer != null && !offer.TookRelic && offer.Relics.Count > 0) return Say(CommandKind.Room, 0, "relic", offer.Relics[dice.Range(offer.Relics.Count)]);
                        if (st.Phase == SpirePhase.Rest && (offer == null || !offer.CampUsed)) return Say(CommandKind.Room, 0, "heal");
                        if (st.Phase == SpirePhase.Shop && offer?.Shop != null) return Say(CommandKind.Room, 0, "buy-card", dice.Range(15).ToString());
                        if (st.Phase == SpirePhase.Event) return Say(CommandKind.Room, 0, "opt", dice.Range(3) + ":0");
                    }
                    return Say(CommandKind.Room, 0, "done");
                default:
                    return null;
            }
        }
    }
}
