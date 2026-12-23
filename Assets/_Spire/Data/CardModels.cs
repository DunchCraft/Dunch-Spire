using System;
using System.Collections.Generic;

namespace Spire.Data
{
    public enum CardType { None, Attack, Spell, Skill, Buff }

    public enum CardTarget { None, Enemy, Ally }

    /// <summary>Which body animation a card plays (Step 3 bakes one clip set per verb).</summary>
    public enum AnimVerb
    {
        Slash, HeavySlam, Whirlwind, Thrust, ShieldBash, GuardBrace, KnifeThrow, MartialJab, FlyingKick, SpinKata,
        CastProjectile, CastBeam, CastAoESky, CastCurse, CastHeal, RoarBuff, StanceShift, SummonTotem, SummonDemon, SacrificeDemon, VoidFlip
    }

    /// <summary>Which element the card's impact effects use.</summary>
    public enum VfxElement
    {
        Physical, Bleed, Blood, Fire, Frost, Frostfire, Arcane, Lightning, Earth, Poison, Shadow, Holy, Fel, Chi, Death
    }

    /// <summary>An amount of one class resource, for example 3 combo.</summary>
    public readonly struct ResourceAmount
    {
        public readonly string Key;
        public readonly int Amount;
        public ResourceAmount(string key, int amount) { Key = key; Amount = amount; }
    }

    /// <summary>
    /// One playable side of a card. Every card has a base face; Priest cards also have a Shadow face.
    /// V and V2 hold the numbers the rules text refers to as {0}, {1}... for the base and the upgraded card.
    /// </summary>
    public sealed class CardFace
    {
        public string Id;            // the card id both faces share
        public string Key;           // id, or id + "$s" for a Shadow face
        public string Cls;
        public bool IsShadow;
        public string Name;
        public int Cost;
        public int CostUpgraded;     // -1: upgrading does not change the cost
        public CardType Type;
        public CardTarget Target;
        public string Subtype = "";
        public int Rarity;           // 0 starter, 1 common, 2 uncommon, 3 rare
        public int[] V = Array.Empty<int>();
        public int[] V2 = Array.Empty<int>();
        public string Text;
        public string TextUpgraded;  // null: the upgraded card uses Text with V2
        public ResourceAmount[] ResourceCost; // null when the card asks for no class resource
        public bool Echo, Retain, Innate, Exhaust, ExhaustUpgraded, Token, Ethereal, HealsOrShields, StaysInHand, KeepsDiscount, Unplayable, Knife;
        public int Flow;
        public int EndTurnDamage;
        public string PowerId;       // Buff cards: the power they add
        public string ConditionText; // why the card cannot be played when its own condition fails
        public string Icon;
        public int[] DamageIndices = Array.Empty<int>(); // which entries of V are damage numbers, for the live preview
        public AnimVerb Anim;
        public VfxElement Vfx;

        public int[] Values(bool upgraded) => upgraded ? V2 : V;

        public int ResourceCostOf(string key)
        {
            if (ResourceCost != null) foreach (var r in ResourceCost) if (r.Key == key) return r.Amount;
            return 0;
        }
    }

    public sealed class CardDef
    {
        public readonly string Id;
        public readonly CardFace Face;
        public readonly CardFace Shadow; // null unless this is a Priest card
        public CardDef(CardFace face, CardFace shadow) { Id = face.Id; Face = face; Shadow = shadow; }
    }

    /// <summary>A fixed list with lookup by id. Always walked in source order, never in hash order.</summary>
    public sealed class Catalog<T> where T : class
    {
        private readonly T[] _items;
        private readonly Dictionary<string, T> _byId;

        public Catalog(IReadOnlyList<T> items, Func<T, string> id)
        {
            _items = new T[items.Count];
            _byId = new Dictionary<string, T>(items.Count, StringComparer.Ordinal);
            for (int i = 0; i < items.Count; i++) { _items[i] = items[i]; _byId.Add(id(items[i]), items[i]); }
        }

        public IReadOnlyList<T> All => _items;
        public int Count => _items.Length;
        public T this[string id] => _byId.TryGetValue(id, out var x) ? x : throw new KeyNotFoundException($"No {typeof(T).Name} with id '{id}'.");
        public bool Has(string id) => id != null && _byId.ContainsKey(id);
        public T Find(string id) => id != null && _byId.TryGetValue(id, out var x) ? x : null;
    }
}
