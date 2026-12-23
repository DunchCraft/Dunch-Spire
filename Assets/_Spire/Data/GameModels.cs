// Unity's analyzer asks for a clean-up of static fields between play sessions; the ones here are never written to.
#pragma warning disable UAL0010, UAL0013
using System;

namespace Spire.Data
{
    public sealed class ClassDef
    {
        public string Id, Name, PassiveId, Role;
        public int Hp;
        public string[] Resources, Deck;
    }

    public sealed class ResourceDef
    {
        public string Id, Name, Singular, Icon, Color;
        public int Cap;
        public bool IsRune;
    }

    public sealed class SubtypeDef { public string Id, Name, Color; }

    public sealed class StatusDef { public string Id, Name, Icon, Text; }

    /// <summary>A fight-long curse some elites and bosses make every hero choose.</summary>
    public sealed class CurseDef { public string Id, Name, Text; }

    public sealed class StanceDef
    {
        public string Id, Name, Icon, Text;
        public int AttackBonus, CritBonus;
    }

    /// <summary>A totem or a demon. Text holds {0}, {1}... for the summon's own numbers, and {0|s} for an s when that number is above 1.</summary>
    public sealed class SummonDef
    {
        public string Id, Name, Icon, ArtKey, Text;

        public string Describe(params int[] v)
        {
            string t = Text;
            for (int i = 0; i < v.Length; i++) t = t.Replace("{" + i + "|s}", v[i] > 1 ? "s" : "").Replace("{" + i + "}", v[i].ToString());
            return t;
        }
    }

    /// <summary>A class passive or a Buff card's lasting effect.</summary>
    public sealed class PowerDef
    {
        public string Id, Name, Text;
        public int MaxStacks; // 0: the usual cap
    }

    public sealed class RelicDef
    {
        public string Id, Name, Icon, Text;
        public string Cls; // null: any hero can find it
        public int Tier;   // 1 common, 2 uncommon, 3 rare; 0 for class relics
    }

    public sealed class PotionDef { public string Id, Name, Icon, Text; }

    public enum EnemyRank { Basic, Big, Elite, Boss, BossMinion }

    /// <summary>
    /// One step of an enemy's pattern. Kind: a attack, A attack everyone, ab attack and guard, d hit and debuff, b guard, s strength,
    /// bs guard and strength, h heal, x debuff its targets, D debuff everyone, S call allies.
    /// </summary>
    public sealed class EnemyMove
    {
        public string Kind;
        public int Damage, Times, Armor, Strength, Heal, Amount;
        public string Status, Summon;
    }

    public sealed class WindUp { public int Turns, Armor, Strength; public double HpFraction; } // HpFraction 0: starts at once
    public sealed class ChargeUp { public int Every, Damage, Threshold; }
    public sealed class JunkCards { public string CardId; public int Every, Count; }
    public sealed class EnemyGroup { public string EnemyId; public int Count; }
    public sealed class Enrage { public int FromTurn, Strength; }

    public sealed class EnemyMechanics
    {
        public int Thorns, Tax, Regen, Plates, Avenge;
        public bool Leech, Pierce, Heat;
        public double Revive;
        public string[] Curses;
        public Enrage Enrage;
        public WindUp WindUp;
        public ChargeUp Charge;
        public JunkCards Junk;
        public EnemyGroup Cap, Pack, Half;
        public static readonly EnemyMechanics None = new EnemyMechanics();
    }

    public sealed class EnemyDef
    {
        public string Id, Name, ArtKey, Tip;
        public int Hp;
        public EnemyRank Rank;
        public EnemyMove[] Pattern = Array.Empty<EnemyMove>();
        public EnemyMechanics M = EnemyMechanics.None;
        public bool IsBoss => Rank == EnemyRank.Boss;
        public bool IsElite => Rank == EnemyRank.Elite;
        public bool IsBig => Rank == EnemyRank.Big;
    }

    public sealed class EventOptionDef
    {
        public string Label;
        public bool PicksStarterCard; // the player also chooses which starter card to give up
    }

    public sealed class EventDef
    {
        public string Id, Name, ArtKey, Text;
        public EventOptionDef[] Options;
    }

    /// <summary>How fights grow with the party.</summary>
    public sealed class ScaleDef
    {
        public double CardHp, CardDm, FightDm, FightHp, BossDm, AddHp, FightTeam, BossTeam, TeamHp;
        public double[] Late;
    }

    public static partial class SpireCatalog
    {
        public static CardDef Card(string id) => Cards[id];
        public static EnemyDef Enemy(string id) => Enemies[id];
        public static RelicDef Relic(string id) => Relics[id];
    }
}
