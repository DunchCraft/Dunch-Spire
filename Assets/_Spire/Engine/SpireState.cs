using System.Collections.Generic;
using Spire.Data;

namespace Spire.Engine
{
    public enum SpirePhase { Lobby, Map, Combat, Reward, Shop, Rest, Chest, Event, Victory, Defeat }

    /// <summary>A whole run, shared by the party. Everything the rules read or change is in here, including the dice.</summary>
    public sealed class SpireState
    {
        public const int Version = 6;

        public SpirePhase Phase = SpirePhase.Lobby;
        public SpireRng Rng;
        public int Act = 1;
        public MapPosition Pos;
        public List<int> Trail = new List<int>();
        public SpireMap Map;
        public List<string> Bosses = new List<string>();
        public OrderedMap<PlayerRun> Players = new OrderedMap<PlayerRun>();
        public OrderedMap<int> Votes = new OrderedMap<int>();
        public bool ForceVote;
        public OrderedMap<bool> Done = new OrderedMap<bool>();
        public OrderedMap<RoomOffer> Offers = new OrderedMap<RoomOffer>();
        public List<string> SeenElites = new List<string>();
        public List<string> SeenEvents = new List<string>();
        public string EventId;
        public string LastFightKind;
        public bool NextAct;
        public CombatState Combat;

        public SpireState(uint seed) { Rng = new SpireRng(seed); }

        /// <summary>Runs at the start and end of every command: puts every map in ordinal key order and gives new enemies a pedestal.</summary>
        public void Normalize()
        {
            Players.SortKeys(); Votes.SortKeys(); Done.SortKeys(); Offers.SortKeys();
            if (Combat == null) return;
            CombatRules.EnsurePedestals(Combat);
            Combat.Heroes.SortKeys();
            for (int i = 0; i < Combat.Heroes.Count; i++)
            {
                var h = Combat.Heroes.ValueAt(i);
                h.Buffs.SortKeys(); h.BuffUp.SortKeys(); h.BuffValues.SortKeys(); h.Res.SortKeys(); h.Status.SortKeys(); h.Fight.SortKeys(); h.Turn.SortKeys();
            }
            foreach (var e in Combat.Enemies) e.Status.SortKeys();
        }
    }

    public sealed class MapPosition
    {
        public int Row, Node; // Row -1: before the first room. Node -1: the boss.
        public MapPosition(int row, int node) { Row = row; Node = node; }
    }

    public sealed class DeckCard
    {
        public string Id;
        public bool Upgraded;
        public DeckCard(string id, bool upgraded = false) { Id = id; Upgraded = upgraded; }
    }

    public sealed class Debt { public int Gold, Rooms, MaxHpCost; }
    public sealed class Investment { public int Gold, Rooms; }

    /// <summary>What one hero carries from room to room.</summary>
    public sealed class PlayerRun
    {
        public string Name, Cls;
        public int Hp, MaxHp, Gold;
        public List<DeckCard> Deck = new List<DeckCard>();
        public List<string> Relics = new List<string>();
        public List<string> Potions = new List<string>();
        public bool Waiting; // sits this room out: joined mid-run, or the player is away
        public Debt Debt;
        public Investment Invest;
        public string News;
        public int BandolierAct, CampfireAct; // the act in which these once-per-act relics were last used

        public bool Has(string relic) => Relics.Contains(relic);
    }

    public sealed class ShopItem { public string Id; public int Price; public bool Sold, Sale, Half; }

    public sealed class ShopOffer
    {
        public List<ShopItem> Cards = new List<ShopItem>(), Relics = new List<ShopItem>(), Potions = new List<ShopItem>();
        public int RemovePrice; // 0: already used
    }

    /// <summary>What a room holds for one hero.</summary>
    public sealed class RoomOffer
    {
        public int Gold;
        public List<string> Cards = new List<string>(), Relics = new List<string>();
        public string Potion;
        public bool TookCard, TookRelic, CampUsed;
        public string CampDid;  // "heal" or "train" while Campfire Ember leaves the other one open
        public string Message;  // the outcome of an event
        public ShopOffer Shop;
    }

    public sealed class MapNode
    {
        public int Id;
        public string Type; // fight, elite, rest, shop, event, chest
        public double Depth, X, Y;
        public bool Between; // an extra room placed on a link
        public double Roll = -1; // event rooms: what is really inside
        public List<int> To = new List<int>();
    }

    public sealed class SpireMap
    {
        public List<MapNode> Nodes = new List<MapNode>();
        public List<int> Start = new List<int>();
    }

    // ---------- a fight ----------

    public sealed class CardInstance
    {
        public string Id;
        public int Key;
        public bool Upgraded;
        public int CostDelta;
        public bool Free;       // costs nothing (Echo copies, Second Wind)
        public bool Fleeting;   // gone at the end of the turn or when played
        public bool IsEcho;
        public bool DrawnLive;  // drawn during the turn: Flow applies
        public bool Dark;       // a Priest card Insanity turned to its Shadow side
        public CardInstance(string id, int key, bool upgraded = false) { Id = id; Key = key; Upgraded = upgraded; }
        public CardDef Def => SpireCatalog.Card(Id);
    }

    public sealed class Summon
    {
        public string Id;
        public int Turns;
        public int[] V;
        public int SoulsOnSacrifice;
        public Summon(string id, int turns, int[] v, int souls = 0) { Id = id; Turns = turns; V = v; SoulsOnSacrifice = souls; }
    }

    public abstract class Unit
    {
        public int Hp, MaxHp, Armor;
        public CounterMap Status = new CounterMap();
        public abstract bool IsEnemy { get; }
        /// <summary>"e:3" for an enemy, "h:id" for a hero.</summary>
        public abstract string TargetKey { get; }
        public bool Alive => Hp > 0;
    }

    /// <summary>"The next N Attacks deal D more damage."</summary>
    public sealed class NextAttacks { public int Count, Damage; public NextAttacks(int count, int damage) { Count = count; Damage = damage; } }

    /// <summary>Everything that resets when a hero's turn starts. Plain counters are read by name.</summary>
    public sealed class TurnState
    {
        private readonly CounterMap _n = new CounterMap();
        public CardType LastType;
        public string Sequence = "";      // the Attacks and Spells played this turn, as "ASA..."
        public string SecondStance;       // Celestial Unity: the Stance left behind still counts
        public HashSet<string> Subtypes = new HashSet<string>(); // only ever asked "contains?", never walked
        public NextAttacks NextAttacks;
        public CounterMap ResourcesAtEnd;

        public int this[string key] { get => _n[key]; set => _n[key] = value; }
        public void Remove(string key) => _n.Remove(key);
        public void SortKeys() => _n.SortKeys();
        public CounterMap Counters => _n;
    }

    public sealed class HeroCombatState : Unit
    {
        public readonly string Id;
        public int Energy, EnergyNext;
        public CounterMap Buffs = new CounterMap();
        public CounterMap BuffUp = new CounterMap();
        public OrderedMap<int[]> BuffValues = new OrderedMap<int[]>();
        public CounterMap Res = new CounterMap();
        public CounterMap Fight = new CounterMap(); // counters that last the whole fight
        public TurnState Turn = new TurnState();
        public List<CardInstance> Draw = new List<CardInstance>(), Hand = new List<CardInstance>(), Discard = new List<CardInstance>(), Exhaust = new List<CardInstance>(), Scry = new List<CardInstance>();
        public List<Summon> Totems = new List<Summon>(), Demons = new List<Summon>();
        public string Stance;
        public bool Voidform, ShadowForm;
        public string Curse;         // the fight-long curse this hero chose
        public string WardedBy, InterceptedBy;
        public bool Done;

        public HeroCombatState(string id) { Id = id; }
        public override bool IsEnemy => false;
        public override string TargetKey => "h:" + Id;
        public bool InStance(string k) => Stance == k || Turn.SecondStance == k;
        public int[] BuffValuesOr(string id, int fallback) => BuffValues[id] ?? new[] { fallback };
    }

    /// <summary>What an enemy means to do this round. Kind is the pattern's kind, or C (charging its breath) or W (winding up).</summary>
    public sealed class Intent
    {
        public string Kind;
        public List<string> Targets = new List<string>();
        public bool HasDamage;
        public int Damage, Times = 1, Amount, Strength, Threshold, TurnsLeft;
        public string Status, Summon;
    }

    public sealed class EnemyInstance : Unit
    {
        public const int LeadPedestal = -1, NoPedestal = -2;
        public int Uid;
        public string Id, Name;
        public double DamageMul;
        public int MoveIndex;
        public Intent Intent;
        public int DamageThisTurn;
        public int Pedestal = NoPedestal;
        public int Plates;           // how many plates it raises again each turn
        public int WindUpLeft = -1;  // -1: not started
        public bool Raged, Revived, HalfDone;
        public int ActedOnTurn;
        public int DoomBonus;        // Curse of Torment: the extra damage
        public EnemyDef Def => SpireCatalog.Enemy(Id);
        public override bool IsEnemy => true;
        public override string TargetKey => "e:" + Uid;
    }

    /// <summary>One floating text for the screen to show.</summary>
    public sealed class FxEvent { public int Seq; public string Target, Text, Style; }

    public sealed class LastPlay { public string By, CardId; public int Seq; }

    public sealed class CombatState
    {
        public string Kind; // fight, elite, boss
        public int Turn = 1, NextEnemyUid, NextCardKey, FxSeq;
        public int PartySize;
        public double Aim, AddHp, AddDamage, ThresholdMul;
        public List<EnemyInstance> Enemies = new List<EnemyInstance>();
        public OrderedMap<HeroCombatState> Heroes = new OrderedMap<HeroCombatState>();
        public string[] CurseChoice;
        public bool EnemyPhase, WasAttacked;
        public LastPlay Last;
        public List<FxEvent> Fx = new List<FxEvent>();
        public List<string> Log = new List<string>();
        [System.NonSerialized] internal Tally Tally; // only set while an effect is being added up for the log

        public List<EnemyInstance> LivingEnemies() => Enemies.FindAll(e => e.Hp > 0);
        public List<HeroCombatState> LivingHeroes()
        {
            var l = new List<HeroCombatState>();
            for (int i = 0; i < Heroes.Count; i++) if (Heroes.ValueAt(i).Hp > 0) l.Add(Heroes.ValueAt(i));
            return l;
        }
    }

    /// <summary>What an effect did, for the battle log.</summary>
    public sealed class Tally
    {
        public int Damage, EnemyBlocked, Healing, Armor, HeroDamage, HeroBlocked, SelfDamage;

        public void Add(Tally t)
        {
            Damage += t.Damage; EnemyBlocked += t.EnemyBlocked; Healing += t.Healing; Armor += t.Armor;
            HeroDamage += t.HeroDamage; HeroBlocked += t.HeroBlocked; SelfDamage += t.SelfDamage;
        }

        public override string ToString()
        {
            var p = new List<string>();
            if (Damage != 0 || EnemyBlocked != 0) p.Add(Damage + " damage" + (EnemyBlocked != 0 ? " (" + EnemyBlocked + " blocked)" : ""));
            if (Healing != 0) p.Add(Healing + " healing");
            if (Armor != 0) p.Add(Armor + " Armor");
            if (SelfDamage != 0) p.Add("lost " + SelfDamage + " health");
            if (HeroDamage != 0) p.Add("took " + HeroDamage + " damage");
            return string.Join(", ", p);
        }
    }
}
