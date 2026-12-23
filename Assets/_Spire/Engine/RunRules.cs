using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    /// <summary>Everything between fights: rewards, the map, shops, camp, NPC deals and the party's shared step forward.</summary>
    public static partial class RunRules
    {
        public const int Acts = 3;

        // ---------- heroes, cards and relics ----------
        /// <summary>Ids of the heroes taking part in the current room.</summary>
        public static List<string> Heroes(SpireState st) => st.Players.Keys.Where(id => !st.Players[id].Waiting).ToList();

        public static PlayerRun NewPlayer(string name, string cls, int act)
        {
            var d = SpireCatalog.Classes[cls];
            return new PlayerRun { Name = name, Cls = cls, Hp = d.Hp, MaxHp = d.Hp, Gold = 40 + 40 * (Math.Max(1, act) - 1), Deck = d.Deck.Select(c => new DeckCard(c)).ToList() };
        }

        /// <summary>The cards a class can find: no starters and no cards other cards make.</summary>
        public static List<CardFace> ClassPool(string cls) => SpireCatalog.Cards.All.Where(c => c.Face.Cls == cls && !c.Face.Token && c.Face.Rarity > 0).Select(c => c.Face).ToList();

        private static List<string> SharedRelicPool(PlayerRun p) => SpireCatalog.Relics.All.Where(r => r.Cls == null && !p.Has(r.Id)).Select(r => r.Id).ToList();

        private static string ClassRelic(SpireRng rng, PlayerRun p) => rng.Shuffle(SpireCatalog.Relics.All.Where(r => r.Cls == p.Cls && !p.Has(r.Id)).Select(r => r.Id)).FirstOrDefault();

        private static double TierWeight(string relic) { switch (SpireCatalog.Relic(relic).Tier) { case 1: return 6; case 2: return 3; case 3: return 1.5; default: return 3; } }

        /// <summary>A shuffle in which commoner relics tend to come first.</summary>
        private static List<string> WeightedOrder(SpireRng rng, List<string> list)
        {
            var l = new List<string>(list); var res = new List<string>();
            while (l.Count > 0)
            {
                double x = rng.NextDouble() * l.Aggregate(0.0, (t, r) => t + TierWeight(r)); int k = 0;
                while (k < l.Count - 1 && (x -= TierWeight(l[k])) > 0) k++;
                res.Add(l[k]); l.RemoveAt(k);
            }
            return res;
        }

        /// <summary>n shared relics; with chance classChance one of them is a relic of the hero's own class instead.</summary>
        private static List<string> RelicOffer(SpireRng rng, PlayerRun p, int n, double classChance = 0)
        {
            var res = WeightedOrder(rng, SharedRelicPool(p)).Take(n).ToList();
            var cr = classChance > 0 && rng.NextDouble() < classChance ? ClassRelic(rng, p) : null;
            if (cr != null) { if (n > 0 && res.Count >= n) res[res.Count - 1] = cr; else res.Add(cr); }
            return res;
        }

        private static List<string> CardOffer(SpireRng rng, PlayerRun p, string kind)
        {
            var pool = ClassPool(p.Cls); var res = new List<string>();
            double common = kind == "boss" ? 0 : kind == "elite" ? 0.45 : 0.62, uncommon = kind == "boss" ? 0 : kind == "elite" ? 0.4 : 0.3;
            for (int i = 0; i < 40 && res.Count < 3; i++)
            {
                double x = rng.NextDouble(); int r = x < common ? 1 : x < common + uncommon ? 2 : 3;
                var c = rng.Shuffle(pool.Where(f => f.Rarity == r && !res.Contains(f.Id))).FirstOrDefault();
                if (c != null) res.Add(c.Id);
            }
            return res;
        }

        // ---------- after a fight ----------
        internal static void WinFight(SpireState st)
        {
            var c = st.Combat; var kind = c.Kind; var rng = st.Rng;
            st.Offers.Clear(); st.Done.Clear();
            foreach (var id in c.Heroes.Keys)
            {
                var p = st.Players[id]; var h = c.Heroes[id];
                if (p == null) continue;
                p.Hp = h.Hp > 0 ? Math.Min(p.MaxHp, h.Hp) : Math.Max(1, JsMath.Round(p.MaxHp * 0.3));
                foreach (var r in p.Relics) EffectBook.All.RelicAfterFight(r)?.Invoke(p);
                int gold = kind == "boss" ? 80 : kind == "elite" ? 35 + rng.Range(16) : 14 + rng.Range(12);
                if (kind == "elite" && p.Has("rx_ledger")) gold += 10;
                p.Gold += gold;
                var o = new RoomOffer { Gold = gold, Cards = CardOffer(rng, p, kind) };
                o.Relics = kind == "fight" ? RelicOffer(rng, p, 0) : RelicOffer(rng, p, kind == "boss" ? 3 : 2, kind == "boss" ? 0.6 : 0.25);
                st.Offers[id] = o;
                if (rng.NextDouble() < 0.35 && p.Potions.Count < CombatRules.PotionLimit(p))
                {
                    var pot = rng.Shuffle(SpireCatalog.Potions.All)[0].Id;
                    p.Potions.Add(pot); o.Potion = pot;
                    if (p.Has("rx_band") && p.BandolierAct != st.Act) // Bandolier: the first potion found after a fight each act is shared
                    {
                        p.BandolierAct = st.Act;
                        if (c.Heroes.Count > 1) c.Heroes.Keys.Where(j => j != id && st.Players[j] != null && st.Players[j].Potions.Count < CombatRules.PotionLimit(st.Players[j])).Select(j => st.Players[j]).OrderBy(q => q.Potions.Count).FirstOrDefault()?.Potions.Add(pot);
                        else if (p.Potions.Count < CombatRules.PotionLimit(p)) p.Potions.Add(pot);
                    }
                }
            }
            st.LastFightKind = kind; st.Combat = null;
            if (kind == "boss" && st.Act >= Acts) { st.Phase = SpirePhase.Victory; return; }
            st.Phase = SpirePhase.Reward;
            if (kind == "boss") st.NextAct = true;
        }

        // ---------- the map ----------
        /// <summary>Rooms the party may move to next; -1 is the boss.</summary>
        public static List<int> Choices(SpireState st)
        {
            if (st.Pos == null || st.Pos.Row < 0) return new List<int>(st.Map.Start);
            var nd = st.Pos.Node >= 0 && st.Pos.Node < st.Map.Nodes.Count ? st.Map.Nodes[st.Pos.Node] : null;
            return nd != null && nd.To.Count > 0 ? nd.To.OrderBy(x => x).ToList() : new List<int> { -1 };
        }

        /// <summary>The fewest rooms left before the boss.</summary>
        public static int RoomsToBoss(SpireState st)
        {
            var m = st.Map;
            if (m == null) return 0;
            var memo = new int[m.Nodes.Count];
            int Go(int id) => memo[id] != 0 ? memo[id] : memo[id] = m.Nodes[id].To.Count > 0 ? 1 + m.Nodes[id].To.Min(Go) : 1;
            if (st.Pos == null || st.Pos.Row < 0) return m.Start.Min(Go);
            return st.Pos.Node >= 0 && st.Pos.Node < m.Nodes.Count ? Go(st.Pos.Node) - 1 : 0;
        }

        /// <summary>Turns a lobby into a fresh run for the players who are still there.</summary>
        public static bool StartRun(SpireState st, ICollection<string> here)
        {
            if (st.Phase != SpirePhase.Lobby) return false;
            var keep = st.Players.Keys.Where(here.Contains).ToList();
            if (keep.Count == 0) return false;
            var players = new OrderedMap<PlayerRun>();
            foreach (var id in keep) players[id] = NewPlayer(st.Players[id].Name, st.Players[id].Cls, 1);
            st.Players = players; st.Phase = SpirePhase.Map; st.Act = 1; st.Pos = new MapPosition(-1, 0); st.Trail.Clear();
            st.Map = MapGenerator.NewMap(st.Rng);
            st.Bosses = st.Rng.Shuffle(SpireCatalog.BossPool).Take(Acts).ToList();
            st.Votes.Clear(); st.Done.Clear(); st.Offers.Clear(); st.SeenElites.Clear(); st.SeenEvents.Clear();
            st.EventId = null; st.NextAct = false; st.ForceVote = false; st.LastFightKind = null; st.Combat = null;
            return true;
        }

        // ---------- rooms ----------
        private static ShopOffer MakeShop(SpireRng rng, PlayerRun p)
        {
            int Price(double b) => JsMath.Round(b * (0.9 + rng.NextDouble() * 0.2));
            int CardBase(CardFace c) => c.Rarity == 1 ? 45 : c.Rarity == 2 ? 70 : 110;
            var pool = rng.Shuffle(ClassPool(p.Cls)); var s = new ShopOffer();
            for (int i = 0; i < 14; i++) { var c = pool[i % pool.Count]; s.Cards.Add(new ShopItem { Id = c.Id, Price = Price(CardBase(c)) }); }
            var sale = pool[14 % pool.Count];
            s.Cards.Add(new ShopItem { Id = sale.Id, Price = Math.Max(15, JsMath.Round(Price(CardBase(sale)) * 0.5)), Sale = true });
            foreach (var id in RelicOffer(rng, p, 2)) s.Relics.Add(new ShopItem { Id = id, Price = Price(130) });
            var cr = ClassRelic(rng, p);
            if (cr != null) s.Relics.Add(new ShopItem { Id = cr, Price = Price(300) });
            if (s.Relics.Count > 3) s.Relics.RemoveRange(3, s.Relics.Count - 3);
            var pots = rng.Shuffle(SpireCatalog.Potions.All);
            for (int i = 0; i < 4; i++) s.Potions.Add(new ShopItem { Id = pots[i % pots.Count].Id, Price = Price(40) });
            bool token = p.Has("rx_token");
            if (token) { var c = s.Cards[rng.Range(14)]; c.Price = Math.Max(15, JsMath.Round(c.Price * 0.5)); c.Half = true; } // Fence's Token
            s.RemovePrice = Math.Max(10, Price(60) - (token ? 25 : 0));
            return s;
        }

        /// <summary>What the Loan Shark will collect. Loan Shark's Ledger: only what was borrowed.</summary>
        public static int DebtDue(PlayerRun p) => p.Debt == null ? 0 : p.Has("rx_ledger") ? JsMath.Round(p.Debt.Gold / 1.5) : p.Debt.Gold;

        /// <summary>Loans and investments count down one room at a time, then settle.</summary>
        public static void TickDeals(SpireState st)
        {
            foreach (var p in st.Players.Values)
            {
                p.News = null;
                if (p.Invest != null && --p.Invest.Rooms <= 0)
                {
                    int g = p.Invest.Gold; p.Invest = null; p.Gold += g;
                    p.News = g > 0 ? $"💰 Your investment paid out: +{g} gold." : "💸 The Moneylender has vanished with your gold.";
                }
                if (p.Debt != null && --p.Debt.Rooms <= 0)
                {
                    int due = DebtDue(p); var d = p.Debt; p.Debt = null;
                    if (p.Gold >= due) { p.Gold -= due; p.News = $"🦈 The Loan Shark collected {due} gold."; }
                    else { p.MaxHp = Math.Max(10, p.MaxHp - d.MaxHpCost); p.Hp = Math.Min(p.Hp, p.MaxHp); p.News = $"🦈 You could not pay. The Loan Shark took {d.MaxHpCost} maximum health."; }
                }
            }
        }

        /// <summary>Moves the party into a room. Heroes whose players are away sit it out: not attacked, not waited for, and the fight is no bigger for them.</summary>
        public static void Enter(SpireState st, int node, ICollection<string> here)
        {
            st.Normalize();
            foreach (var p in st.Players.Values) p.Waiting = false;
            if (here != null && st.Players.Keys.Any(here.Contains)) foreach (var id in st.Players.Keys) if (!here.Contains(id)) st.Players[id].Waiting = true;
            st.Votes.Clear(); st.Done.Clear(); st.Offers.Clear();
            TickDeals(st);
            int row = (st.Pos != null ? st.Pos.Row : -1) + 1;
            if (node == -1) { st.Pos = new MapPosition(row, -1); CombatRules.StartCombat(st, "boss"); return; }
            st.Pos = new MapPosition(row, node); st.Trail.Add(node);
            var nd = st.Map.Nodes[node];
            if (nd.Type == "event") // a mystery room: 70% someone to meet, 20% a fight, 10% an elite
            {
                double x = nd.Roll >= 0 ? nd.Roll : st.Rng.NextDouble();
                if (x < 0.1) { CombatRules.StartCombat(st, "elite"); CombatRules.Log(st.Combat, "❓ The mystery room was an ambush: an elite fight!"); return; }
                if (x < 0.3) { CombatRules.StartCombat(st, "fight"); CombatRules.Log(st.Combat, "❓ The mystery room was an ambush!"); return; }
            }
            if (nd.Type == "fight" || nd.Type == "elite") { CombatRules.StartCombat(st, nd.Type); return; }
            OpenRoom(st, nd.Type);
        }

        /// <summary>Sets up a room that is not a fight: rest, shop, chest or (anything else) an event.</summary>
        internal static void OpenRoom(SpireState st, string type, string eventId = null)
        {
            switch (type)
            {
                case "rest": st.Phase = SpirePhase.Rest; break;
                case "shop": st.Phase = SpirePhase.Shop; break;
                case "chest": st.Phase = SpirePhase.Chest; break;
                default: st.Phase = SpirePhase.Event; break;
            }
            foreach (var id in Heroes(st))
            {
                var p = st.Players[id]; var o = new RoomOffer(); st.Offers[id] = o;
                if (st.Phase == SpirePhase.Chest) { o.Relics = RelicOffer(st.Rng, p, 2); o.Gold = 20; p.Gold += 20; }
                if (st.Phase == SpirePhase.Shop) o.Shop = MakeShop(st.Rng, p);
            }
            if (st.Phase == SpirePhase.Event) // someone new each time, until the party has met everyone
            {
                var all = SpireCatalog.Events.All.Select(e => e.Id).ToList(); var fresh = all.Where(k => !st.SeenEvents.Contains(k)).ToList();
                st.EventId = eventId ?? st.Rng.Shuffle(fresh.Count > 0 ? fresh : all)[0];
                if (fresh.Count == 0) st.SeenEvents.Clear();
                st.SeenEvents.Add(st.EventId);
            }
        }

        private static void LeaveRoom(SpireState st)
        {
            if (st.NextAct)
            {
                st.NextAct = false; st.Act++; st.Map = MapGenerator.NewMap(st.Rng); st.Pos = new MapPosition(-1, 0); st.Trail.Clear();
                foreach (var p in st.Players.Values) p.Hp = Math.Min(p.MaxHp, p.Hp + JsMath.Round(p.MaxHp * 0.4));
            }
            foreach (var p in st.Players.Values) p.Waiting = false;
            st.Phase = SpirePhase.Map; st.Done.Clear(); st.Offers.Clear(); st.Votes.Clear(); st.EventId = null;
        }

        /// <summary>
        /// One shared step forward, once everyone who is here is ready: the enemies act, the party moves, or the room is left.
        /// here lists the heroes whose players are at their screens; nobody else is waited for. Returns false when nothing happened.
        /// </summary>
        public static bool Advance(SpireState st, ICollection<string> here)
        {
            st.Normalize();
            var ids = Heroes(st).Where(here.Contains).ToList();
            if (ids.Count == 0) return false;
            switch (st.Phase)
            {
                case SpirePhase.Combat:
                    {
                        var c = st.Combat;
                        if (c.LivingHeroes().Any(h => here.Contains(h.Id) && !h.Done)) return false;
                        if (c.CurseChoice != null) foreach (var h in c.Heroes.Values) h.Curse ??= c.CurseChoice[0];
                        CombatRules.RunEnemyPhase(st);
                        return true;
                    }
                case SpirePhase.Map:
                    {
                        if (!st.ForceVote && !ids.All(st.Votes.Has)) return false;
                        var opts = Choices(st); var tally = new SortedDictionary<int, int>();
                        foreach (var id in ids)
                        {
                            if (!st.Votes.Has(id) || !opts.Contains(st.Votes[id])) continue;
                            int v = st.Votes[id]; tally.TryGetValue(v, out int had);
                            tally[v] = had + (st.Players[id].Has("rx_compass") ? 2 : 1); // Pathfinder's Compass: a double vote
                        }
                        if (tally.Count == 0) return false;
                        int top = tally.Values.Max(), pick = st.Rng.Shuffle(tally.Where(t => t.Value == top).Select(t => t.Key))[0];
                        st.ForceVote = false;
                        Enter(st, pick, here);
                        return true;
                    }
                case SpirePhase.Reward: case SpirePhase.Shop: case SpirePhase.Rest: case SpirePhase.Chest: case SpirePhase.Event:
                    if (!ids.All(id => st.Done[id])) return false;
                    LeaveRoom(st);
                    return true;
                default: return false;
            }
        }

        /// <summary>What a hero does in a room. Returns a message for the player, or null when nothing changed.</summary>
        public static string RoomAction(SpireState st, string id, string act, string arg = null)
        {
            st.Normalize();
            var p = st.Players[id]; var o = st.Offers[id];
            if (p == null || p.Waiting) return null;
            if (act == "done") { st.Done[id] = true; return ""; }
            if (st.Done[id]) return null;
            int n = int.TryParse(arg, out int parsed) ? parsed : -1;

            if (act == "card" && st.Phase == SpirePhase.Reward && o != null && !o.TookCard && o.Cards.Contains(arg)) { o.TookCard = true; p.Deck.Add(new DeckCard(arg)); return $"{SpireCatalog.Card(arg).Face.Name} joined your deck."; }
            if (act == "relic" && o != null && !o.TookRelic && o.Relics.Contains(arg)) { o.TookRelic = true; p.Relics.Add(arg); return $"You took {SpireCatalog.Relic(arg).Name}."; }
            if (st.Phase == SpirePhase.Rest && (o == null || !o.CampUsed))
            {
                bool both = p.Has("rx_camp") && p.CampfireAct != st.Act; // Campfire Ember: once per act, the first camp action leaves the other one open
                void Used(string what)
                {
                    if (o == null) st.Offers[id] = o = new RoomOffer();
                    if (o.CampDid != null || !both) o.CampUsed = true; else { o.CampDid = what; p.CampfireAct = st.Act; }
                }
                if (act == "heal" && o?.CampDid != "heal") { Used("heal"); int h = JsMath.Round(p.MaxHp * 0.3); p.Hp = Math.Min(p.MaxHp, p.Hp + h); return $"You rest and heal {h}."; }
                if (act == "upgrade" && o?.CampDid != "train" && n >= 0 && n < p.Deck.Count && !p.Deck[n].Upgraded) { Used("train"); p.Deck[n].Upgraded = true; return $"{SpireCatalog.Card(p.Deck[n].Id).Face.Name} was upgraded."; }
            }
            if (st.Phase == SpirePhase.Event && act == "opt" && string.IsNullOrEmpty(o?.Message))
            {
                var bits = (arg ?? "").Split(':');
                if (!int.TryParse(bits[0], out int option)) return null;
                int pick = bits.Length > 1 && int.TryParse(bits[1], out int ci) ? ci : -1;
                if (!EventCanChoose(st, p, option)) return null;
                var msg = EventChoose(st, p, option, pick);
                if (string.IsNullOrEmpty(msg)) msg = "Done.";
                if (o == null) st.Offers[id] = o = new RoomOffer();
                return o.Message = msg;
            }
            if (st.Phase == SpirePhase.Shop && o?.Shop != null)
            {
                var s = o.Shop;
                ShopItem Buy(List<ShopItem> l)
                {
                    if (n < 0 || n >= l.Count || l[n].Sold || p.Gold < l[n].Price) return null;
                    p.Gold -= l[n].Price; l[n].Sold = true; return l[n];
                }
                ShopItem it;
                if (act == "buy-card" && (it = Buy(s.Cards)) != null) { p.Deck.Add(new DeckCard(it.Id)); return $"You bought {SpireCatalog.Card(it.Id).Face.Name}."; }
                if (act == "buy-relic" && (it = Buy(s.Relics)) != null) { p.Relics.Add(it.Id); return $"You bought {SpireCatalog.Relic(it.Id).Name}."; }
                if (act == "buy-pot" && p.Potions.Count < CombatRules.PotionLimit(p) && (it = Buy(s.Potions)) != null) { p.Potions.Add(it.Id); return $"You bought a {SpireCatalog.Potions[it.Id].Name}."; }
                if (act == "remove" && s.RemovePrice > 0 && p.Gold >= s.RemovePrice && n >= 0 && n < p.Deck.Count && !SpireCatalog.Card(p.Deck[n].Id).Face.Innate && p.Deck.Count > 5)
                {
                    p.Gold -= s.RemovePrice; s.RemovePrice = 0;
                    var c = p.Deck[n]; p.Deck.RemoveAt(n);
                    return $"{SpireCatalog.Card(c.Id).Face.Name} was removed from your deck.";
                }
            }
            return null;
        }
    }
}
