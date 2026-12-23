using System;
using Spire.Data;

namespace Spire.Engine
{
    /// <summary>
    /// The sandbox: skips and gifts for trying things out. They are commands like any other, so a networked party stays
    /// in step; only the host may send them (the session sees to that).
    /// </summary>
    public static class SpireDev
    {
        public static bool Run(SpireState st, SpireCommand cmd)
        {
            string what = cmd.Arg, id = cmd.Target;
            var p = cmd.Player != null ? st.Players[cmd.Player] : null;
            var h = st.Combat != null && cmd.Player != null ? st.Combat.Heroes[cmd.Player] : null;
            bool running = st.Phase != SpirePhase.Lobby && st.Phase != SpirePhase.Victory && st.Phase != SpirePhase.Defeat && st.Map != null;

            switch (what)
            {
                case "card":
                    if (p == null || !SpireCatalog.Cards.Has(id)) return false;
                    p.Deck.Add(new DeckCard(id));
                    if (h != null && h.Hp > 0) h.Hand.Add(new CardInstance(id, ++st.Combat.NextCardKey)); // to hand at once
                    return true;
                case "relic":
                    if (p == null || !SpireCatalog.Relics.Has(id) || p.Has(id)) return false;
                    p.Relics.Add(id); return true;
                case "potion":
                    if (p == null || !SpireCatalog.Potions.Has(id) || p.Potions.Count >= CombatRules.PotionLimit(p)) return false;
                    p.Potions.Add(id); return true;
                case "gold":
                    if (p == null) return false;
                    p.Gold += 500; return true;
                case "heal":
                    foreach (var q in st.Players.Values) q.Hp = q.MaxHp;
                    if (st.Combat != null) foreach (var x in st.Combat.Heroes.Values) x.Hp = x.MaxHp;
                    return true;
                case "weaken": // every enemy one blow from falling
                    if (st.Combat == null) return false;
                    foreach (var e in st.Combat.Enemies) if (e.Hp > 0) { e.Hp = 1; e.Armor = 0; }
                    return true;
            }

            if (!running) return false;
            switch (what)
            {
                case "boss":
                    if (!SpireCatalog.Enemies.Has(id) || !SpireCatalog.Enemy(id).IsBoss) return false;
                    Leave(st);
                    st.Bosses[st.Act - 1] = id;
                    st.Pos = new MapPosition((st.Pos != null ? st.Pos.Row : -1) + 1, -1);
                    CombatRules.StartCombat(st, "boss"); return true;
                case "elite":
                    if (!SpireCatalog.Enemies.Has(id) || !SpireCatalog.Enemy(id).IsElite) return false;
                    Leave(st);
                    CombatRules.StartCombat(st, "elite", id); return true;
                case "shop": case "rest": case "chest":
                    Leave(st);
                    RunRules.OpenRoom(st, what); return true;
                case "event":
                    if (id != null && SpireCatalog.Events.Find(id) == null) return false;
                    Leave(st);
                    RunRules.OpenRoom(st, "event", id); return true;
                case "act":
                    if (!int.TryParse(id, out int act) || act < 1 || act > RunRules.Acts) return false;
                    Leave(st);
                    st.Act = act; st.Map = MapGenerator.NewMap(st.Rng); st.Pos = new MapPosition(-1, 0); st.Trail.Clear();
                    st.Phase = SpirePhase.Map; return true;
                default: return false;
            }
        }

        private static void Leave(SpireState st)
        {
            st.Combat = null; st.NextAct = false; st.ForceVote = false; st.EventId = null;
            st.Votes.Clear(); st.Done.Clear(); st.Offers.Clear();
            foreach (var p in st.Players.Values) p.Waiting = false;
        }
    }
}
