using System;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    /// <summary>The people in the mystery rooms. Option order matches SP_EVENTS; each hero answers for themselves.</summary>
    public static partial class RunRules
    {
        public static bool IsStarter(DeckCard c) { var f = SpireCatalog.Cards.Find(c?.Id)?.Face; return f != null && f.Rarity == 0 && !f.Innate; }
        private static bool CanGiveStarter(PlayerRun p) => p.Deck.Count > 6 && p.Deck.Any(IsStarter);

        /// <summary>pick: the place in the deck of the starter card to give up; the first starter when it is not one. Null when there was nothing to give.</summary>
        private static string GiveStarter(PlayerRun p, int pick)
        {
            int i = pick >= 0 && pick < p.Deck.Count && IsStarter(p.Deck[pick]) ? pick : p.Deck.FindIndex(IsStarter);
            if (i < 0 || p.Deck.Count <= 6) return null;
            var c = p.Deck[i]; p.Deck.RemoveAt(i);
            return $"{SpireCatalog.Card(c.Id).Face.Name} left your deck.";
        }

        private const string NothingToGive = "You had nothing to hand over.";

        private static string GainCard(SpireRng rng, PlayerRun p, int rarity)
        {
            var pool = ClassPool(p.Cls).FindAll(c => c.Rarity == rarity);
            var c = pool[rng.Range(pool.Count)];
            p.Deck.Add(new DeckCard(c.Id));
            return $"{c.Name} joined your deck.";
        }

        private static string UpgradeRandom(SpireRng rng, PlayerRun p)
        {
            var c = rng.Shuffle(p.Deck.Where(x => !x.Upgraded)).FirstOrDefault();
            if (c == null) return "Nothing left to upgrade.";
            c.Upgraded = true;
            return $"{SpireCatalog.Card(c.Id).Face.Name} was upgraded.";
        }

        private static string GiveRelic(SpireRng rng, PlayerRun p)
        {
            var free = WeightedOrder(rng, SharedRelicPool(p));
            if (free.Count == 0) { p.Gold += 50; return "No relics left, so you get 50 gold."; }
            p.Relics.Add(free[0]);
            return $"You got {SpireCatalog.Relic(free[0]).Name}.";
        }

        private static RelicDef HandOverNewestRelic(PlayerRun p) { var r = p.Relics[p.Relics.Count - 1]; p.Relics.RemoveAt(p.Relics.Count - 1); return SpireCatalog.Relic(r); }

        /// <summary>Paying the Loan Shark early costs at most 80% of the debt.</summary>
        private static int EarlyPayoff(PlayerRun p) => Math.Min(DebtDue(p), JsMath.Round(p.Debt.Gold * 0.8));

        /// <summary>Whether this hero may pick this option right now.</summary>
        public static bool EventCanChoose(SpireState st, PlayerRun p, int option)
        {
            var ev = SpireCatalog.Events.Find(st.EventId);
            if (ev == null || option < 0 || option >= ev.Options.Length) return false;
            switch (st.EventId + ":" + option)
            {
                case "fence:0": return CanGiveStarter(p);
                case "broker:0": return p.MaxHp > 30;
                case "broker:1": return p.Relics.Count > 0;
                case "broker:2": return p.Gold >= 50;
                case "pawn:0": return p.Relics.Count > 0;
                case "pawn:1": return p.Gold >= 75;
                case "money:0": return p.Gold >= 60 && p.Invest == null;
                case "money:1": return p.Gold >= 20 && p.Invest == null;
                case "alch:0": return p.Potions.Count < CombatRules.PotionLimit(p);
                case "shark:0": case "shark:1": return p.Debt == null;
                case "shark:2": return p.Debt != null && p.Gold >= EarlyPayoff(p);
                case "dealer:0": return p.Gold >= 75;
                case "dealer:1": return CanGiveStarter(p);
                case "dealer:2": return p.Gold >= 35;
                default: return true;
            }
        }

        private static string EventChoose(SpireState st, PlayerRun p, int option, int pick)
        {
            var rng = st.Rng;
            switch (st.EventId + ":" + option)
            {
                case "fence:0": { var m = GiveStarter(p, pick); if (m != null) p.Gold += 35; return m ?? NothingToGive; }
                case "fence:1": return "You keep your things.";

                case "broker:0": p.MaxHp -= 6; p.Hp = Math.Min(p.Hp, p.MaxHp); return GainCard(rng, p, 3);
                case "broker:1": { var r = HandOverNewestRelic(p); return $"You hand over {r.Name}. " + GainCard(rng, p, 2) + " " + GainCard(rng, p, 2); }
                case "broker:2": p.Gold -= 50; return GainCard(rng, p, 2);
                case "broker:3": return "\"Your loss. Literally.\"";

                case "pawn:0": { var r = HandOverNewestRelic(p); p.Gold += 120; return $"You sold {r.Name}."; }
                case "pawn:1": p.Gold -= 75; return GiveRelic(rng, p);
                case "pawn:2": return "The goblin shrugs.";

                case "money:0": p.Gold -= 60; p.Invest = new Investment { Gold = rng.NextDouble() < 0.75 ? 130 : 0, Rooms = 3 }; return "He counts it twice and pockets it. \"Three rooms, friend.\"";
                case "money:1": { int g = p.Gold; p.Gold = 0; p.Invest = new Investment { Gold = rng.NextDouble() < 0.6 ? g * 2 : 0, Rooms = 4 }; return $"You hand over {g} gold. He smiles a lot."; }
                case "money:2": return "\"Suit yourself. Money under a pillow never grew.\"";

                case "smuggler:0": if (rng.NextDouble() < 0.6) return GiveRelic(rng, p); p.Hp = Math.Max(1, p.Hp - 10); return "A trap! You lose 10 health.";
                case "smuggler:1": return "Better safe than sorry.";

                case "alch:0": { var pot = rng.Shuffle(SpireCatalog.Potions.All)[0]; p.Potions.Add(pot.Id); return $"You got a {pot.Name}."; }
                case "alch:1": p.MaxHp += 6; p.Hp += 6; return "It tastes awful. You feel tougher.";

                case "shark:0": p.Gold += 100; p.Debt = new Debt { Gold = 150, Rooms = 4, MaxHpCost = 10 }; return "\"Pleasure doing business. I will find you.\"";
                case "shark:1": p.Gold += 50; p.Debt = new Debt { Gold = 75, Rooms = 3, MaxHpCost = 5 }; return "\"A small loan for a small hero.\"";
                case "shark:2": { int g = EarlyPayoff(p); p.Gold -= g; p.Debt = null; return $"You pay {g} gold. \"Early? How disappointing.\""; }
                case "shark:3": return "\"You will be back.\"";

                case "dealer:0": p.Gold -= 75; return GainCard(rng, p, 3);
                case "dealer:1": { var m = GiveStarter(p, pick); return m == null ? NothingToGive : m + " " + GainCard(rng, p, 1); }
                case "dealer:2": p.Gold -= 35; return UpgradeRandom(rng, p);
                case "dealer:3": return "\"Never saw you.\"";
                default: throw new InvalidOperationException($"Event '{st.EventId}' has no option {option}.");
            }
        }
    }
}
