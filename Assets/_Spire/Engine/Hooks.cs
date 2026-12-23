// Unity's analyzer asks for a clean-up of static fields between play sessions; the ones here are never written to.
#pragma warning disable UAL0010, UAL0013
using System;
using System.Collections.Generic;
using Spire.Data;

namespace Spire.Engine
{
    /// <summary>The moments Buff cards, class passives and relics react to. The comment gives the name in spire.js.</summary>
    public enum HookEvent
    {
        FightStart,      // cs
        TurnStart,       // ts
        TurnEnd,         // te
        Late,            // late
        Play,            // play
        AttackBonus,     // atk
        SpellBonus,      // spl
        CritBonus,       // critp
        Crit,            // crit
        Hit,             // hit
        Judgment,        // judg
        MarkBonus,       // markup
        ArmorBonus,      // armup
        ArmorGained,     // arm
        Shield,          // shield
        Give,            // give
        Helped,          // helped
        HealBonus,       // healup
        Heal,            // heal
        Healed,          // healed
        SelfDamageCut,   // selfred
        Took,            // took
        SelfHurt,        // selfhurt
        Pain,            // pain
        PoisonBonus,     // poisonup
        BurnBonus,       // burnup
        PainBonus,       // painup
        BleedBonus,      // bleedup
        CurseBonus,      // curseup
        Chill,           // chill
        Applied,         // app
        ResourceGained,  // res
        Spend,           // spend
        Flip,            // flip
        Summoned,        // summon
        DemonBonus,      // demon
        DemonGone,       // dgone
        Sacrifice,       // sac
        Scry,            // scry
        StanceChanged,   // stance
        WardGiven,       // wardgive
        BleedTick,       // bleed
        Hurt,            // hurt
        AllyHit,         // allyhit
        Kill,            // kill
        EnemyDied,       // edie
        Exhausted,       // exh
        ComboStrike,     // cstrike
        KeepArmor,       // keep
        StrengthFloor,   // strfloor
        RuneCap,         // runemax
        ChargeDiscount   // chdisc
    }

    /// <summary>Extra rules for one hit.</summary>
    public struct HitOpts
    {
        public int Crit;          // added crit chance, in percent
        public bool SureCrit, NoCrit, Aoe, Pierce, Proc;

        public static HitOpts Merge(HitOpts a, HitOpts b) => new HitOpts
        {
            Crit = b.Crit != 0 ? b.Crit : a.Crit, SureCrit = a.SureCrit || b.SureCrit, NoCrit = a.NoCrit || b.NoCrit,
            Aoe = a.Aoe || b.Aoe, Pierce = a.Pierce || b.Pierce, Proc = a.Proc || b.Proc
        };
    }

    /// <summary>What a hook is told about the moment. Each event fills only the fields it needs (see SpireToolkit's calls).</summary>
    public struct HookArgs
    {
        public Unit Unit;
        public string Key, Prev;
        public int N, N2, N3;
        public bool Flag;
        public CardFace Card;
        public CardInstance Inst;
        public Summon Summon;
        public HitOpts Opts;
        public EnemyInstance Enemy => (EnemyInstance)Unit;
        public HeroCombatState Hero => (HeroCombatState)Unit;
        public Unit Unit2;
    }

    /// <summary>n is how many stacks of the buff are in play (1 for a relic). Bonuses return a number; the rest return 0.</summary>
    public delegate int Hook(SpireToolkit G, int n, HookArgs a);

    public sealed class HookSet
    {
        private readonly Hook[] _hooks = new Hook[(int)HookEvent.ChargeDiscount + 1];
        public Hook this[HookEvent e] => _hooks[(int)e];
        public HookSet On(HookEvent e, Hook h) { _hooks[(int)e] = h; return this; }
    }

    /// <summary>What a card's own condition may look at.</summary>
    public readonly struct PlayCheck
    {
        public readonly HeroCombatState H;
        public readonly PlayerRun P;
        public readonly int[] V;
        public PlayCheck(HeroCombatState h, PlayerRun p, int[] v) { H = h; P = p; V = v; }
    }

    public sealed class CardEffect
    {
        public Action<SpireToolkit, Unit, int[]> Play;
        public Func<PlayCheck, bool> Condition;
        public Func<HeroCombatState, int> CostCut;
    }

    /// <summary>
    /// Every effect in the game, by id. The Generated folder fills this in from spire.js; look-ups only, never walked.
    /// </summary>
    public sealed partial class EffectBook
    {
        public static readonly EffectBook All = new EffectBook();

        private readonly Dictionary<string, CardEffect> _cards = new Dictionary<string, CardEffect>(StringComparer.Ordinal);
        private readonly Dictionary<string, HookSet> _powers = new Dictionary<string, HookSet>(StringComparer.Ordinal);
        private readonly Dictionary<string, HookSet> _relics = new Dictionary<string, HookSet>(StringComparer.Ordinal);
        private readonly Dictionary<string, Action<PlayerRun>> _afterFight = new Dictionary<string, Action<PlayerRun>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Action<SpireToolkit>> _potions = new Dictionary<string, Action<SpireToolkit>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Action<SpireToolkit, int[]>> _totems = new Dictionary<string, Action<SpireToolkit, int[]>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Action<SpireToolkit, int[], EnemyInstance, int>> _demons = new Dictionary<string, Action<SpireToolkit, int[], EnemyInstance, int>>(StringComparer.Ordinal);

        private EffectBook() { RegisterGenerated(); }

        partial void RegisterGenerated();

        private CardEffect Slot(string key) { if (!_cards.TryGetValue(key, out var e)) _cards.Add(key, e = new CardEffect()); return e; }

        private void Self(string key, Action<SpireToolkit, int[]> f) => Slot(key).Play = (G, _, v) => f(G, v);
        private void OnEnemy(string key, Action<SpireToolkit, EnemyInstance, int[]> f) => Slot(key).Play = (G, T, v) => f(G, (EnemyInstance)T, v);
        private void OnAlly(string key, Action<SpireToolkit, HeroCombatState, int[]> f) => Slot(key).Play = (G, T, v) => f(G, (HeroCombatState)T, v);
        private void Buff(string key) => Slot(key).Play = (G, _, v) => { };
        private void Condition(string key, Func<PlayCheck, bool> f) => Slot(key).Condition = f;
        private void CostCut(string key, Func<HeroCombatState, int> f) => Slot(key).CostCut = f;
        private HookSet Power(string id) { var h = new HookSet(); _powers.Add(id, h); return h; }
        private HookSet Relic(string id) { var h = new HookSet(); _relics.Add(id, h); return h; }
        private void AfterFight(string relic, Action<PlayerRun> f) => _afterFight.Add(relic, f);
        private void Potion(string id, Action<SpireToolkit> f) => _potions.Add(id, f);
        private void Totem(string id, Action<SpireToolkit, int[]> f) => _totems.Add(id, f);
        private void DemonAct(string id, Action<SpireToolkit, int[], EnemyInstance, int> f) => _demons.Add(id, f);

        public CardEffect Card(string faceKey) => _cards.TryGetValue(faceKey, out var e) ? e : null;
        public HookSet PowerHooks(string id) => _powers.TryGetValue(id, out var h) ? h : null;
        public HookSet RelicHooks(string id) => _relics.TryGetValue(id, out var h) ? h : null;
        public Action<PlayerRun> RelicAfterFight(string id) => _afterFight.TryGetValue(id, out var f) ? f : null;
        public Action<SpireToolkit> PotionEffect(string id) => _potions.TryGetValue(id, out var f) ? f : null;
        public Action<SpireToolkit, int[]> TotemPulse(string id) => _totems.TryGetValue(id, out var f) ? f : null;
        public Action<SpireToolkit, int[], EnemyInstance, int> DemonAction(string id) => _demons.TryGetValue(id, out var f) ? f : null;
        public int CardCount => _cards.Count;
        public int PowerCount => _powers.Count;
        public int RelicCount => _relics.Count;
    }
}
