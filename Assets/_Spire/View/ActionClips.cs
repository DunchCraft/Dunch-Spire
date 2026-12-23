using System;
using Spire.Data;

namespace Spire.View
{
    /// <summary>Clip names: one per card verb, one per enemy move, plus the states every body has.</summary>
    public static class ActionClips
    {
        public const string Idle = "Idle";
        public const string Hit = "Hit_Stagger";
        public const string Stun = "Stun_Daze_Loop";
        public const string Death = "Death_Collapse";
        public const string Revive = "Revive";
        public const string ChargeLoop = "Charge_Loop";
        public const string ChargeUnleash = "Charge_Unleash";
        public const string ChargeInterrupted = "Charge_Interrupted";
        public const string WindupLoop = "Windup_Loop";
        public const string Enrage = "Enrage_Roar";
        public const string GestureOffer = "Gesture_Offer";
        public const string GestureNod = "Gesture_Nod";
        public const string TotemPulse = "Totem_Pulse";
        public const string TotemSummon = "Totem_Summon";
        public const string TotemShatter = "Totem_Shatter";

        public static string For(AnimVerb verb)
        {
            switch (verb)
            {
                case AnimVerb.Slash: return "Atk_Slash";
                case AnimVerb.HeavySlam: return "Atk_HeavySlam";
                case AnimVerb.Whirlwind: return "Atk_Whirlwind";
                case AnimVerb.Thrust: return "Atk_Thrust";
                case AnimVerb.ShieldBash: return "Atk_ShieldBash";
                case AnimVerb.KnifeThrow: return "Atk_KnifeThrow";
                case AnimVerb.MartialJab: return "Atk_MartialJab";
                case AnimVerb.FlyingKick: return "Atk_FlyingKick";
                case AnimVerb.SpinKata: return "Atk_SpinKata";
                case AnimVerb.GuardBrace: return "Act_GuardBrace";
                case AnimVerb.CastProjectile: return "Cast_Projectile";
                case AnimVerb.CastBeam: return "Cast_Beam";
                case AnimVerb.CastAoESky: return "Cast_AoESky";
                case AnimVerb.CastCurse: return "Cast_Curse";
                case AnimVerb.CastHeal: return "Cast_Heal";
                case AnimVerb.RoarBuff: return "Act_RoarBuff";
                case AnimVerb.StanceShift: return "Act_StanceShift";
                case AnimVerb.SummonTotem: return "Act_SummonTotem";
                case AnimVerb.SummonDemon: return "Act_Summon";
                case AnimVerb.SacrificeDemon: return "Act_Sacrifice";
                case AnimVerb.VoidFlip: return "Act_VoidFlip";
                default: throw new ArgumentOutOfRangeException(nameof(verb), verb, null);
            }
        }

        /// <summary>Every move kind an enemy pattern can name (see EnemyMove), plus the engine's charge and wind-up.</summary>
        public static readonly string[] IntentKinds = { "a", "A", "ab", "d", "b", "bs", "s", "h", "x", "D", "S", "C", "W" };

        public static string ForIntent(string kind)
        {
            switch (kind)
            {
                case "a": return "Move_Attack";
                case "A": return "Move_AttackAll";
                case "ab": return "Move_AttackGuard";
                case "d": return "Move_AttackDebuff";
                case "b": return "Move_Guard";
                case "bs": return "Move_GuardStrength";
                case "s": return "Move_Strength";
                case "h": return "Move_Heal";
                case "x": return "Move_Debuff";
                case "D": return "Move_DebuffAll";
                case "S": return "Move_Summon";
                case "C": return ChargeLoop;
                case "W": return WindupLoop;
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        /// <summary>Stances (and the Priest's forms) a class can stand in. Each has an idle and an Enter_ clip.</summary>
        public static string[] StancesFor(string key)
        {
            switch (key)
            {
                case "hs_warrior": return new[] { "defensive", "battle", "berserker" };
                case "hs_monk": return new[] { "tiger", "crane", "serpent" };
                case "hs_cleric":
                case "hs_shadow": return new[] { "light", "voidform" };
                default: return Array.Empty<string>();
            }
        }

        public static string StanceIdle(string stance) => "Idle_" + stance;
        public static string StanceEnter(string stance) => "Enter_" + stance;
    }
}
