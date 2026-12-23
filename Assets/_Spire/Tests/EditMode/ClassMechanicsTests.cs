using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;

namespace Spire.Tests
{
    /// <summary>One test per class rule named in the plan. The expected numbers come from the rules texts in spire.js.</summary>
    public sealed class ClassMechanicsTests
    {
        // ---------- Priest: "Each card you draw has a 10% chance per Insanity to come up as its Shadow side."
        [TestCase(0, 0.0)]
        [TestCase(3, 0.3)]
        [TestCase(7, 0.7)]
        [TestCase(9, 0.9)]
        public void Priest_InsanityTurnsDrawnCardsToShadow(int insanity, double share)
        {
            var b = new Bench("cleric"); var h = b.H(); int dark = 0; const int draws = 6000;
            h.Res["insanity"] = insanity; h.Hand.Clear();
            for (int i = 0; i < draws; i++) { h.Draw.Clear(); h.Draw.Add(new CardInstance("c_smite", i)); dark += b.G().Draw(1)[0].Dark ? 1 : 0; h.Hand.Clear(); }
            if (share == 0) Assert.That(dark, Is.Zero); else Assert.That(dark / (double)draws, Is.EqualTo(share).Within(0.025));
        }

        [Test]
        public void Priest_TheFlipCardAndCardsWithoutAShadowSideNeverTurn()
        {
            var b = new Bench("cleric"); var h = b.H(); h.Res["insanity"] = 9;
            foreach (var id in new[] { "c_flip", "x_dazed" })
                for (int i = 0; i < 200; i++) { h.Hand.Clear(); h.Draw.Clear(); h.Draw.Add(new CardInstance(id, i)); Assert.That(b.G().Draw(1)[0].Dark, Is.False, id); }
        }

        [Test]
        public void Priest_ATurnedCardPlaysItsShadowFace()
        {
            var b = new Bench("cleric"); var h = b.H(); int insanity = h.Res["insanity"];
            Assert.That(b.Loses(() => b.Play("c_smite")), Is.EqualTo(6), "Smite");
            Assert.That(b.Loses(() => b.Play("c_smite", dark: true)), Is.EqualTo(8), "Mind Spike");
            Assert.That(h.Res["insanity"], Is.EqualTo(insanity + 1)); Assert.That(h.Voidform, Is.False);
        }

        [Test]
        public void Priest_TenInsanityEntersVoidform_WhichDrainsAndEndsDrained()
        {
            var b = new Bench("cleric", "warrior"); var h = b.H(); h.Res["insanity"] = 9; h.Hp = 60;
            b.Play("c_smite", dark: true);
            Assert.That(h.Voidform && h.Res["insanity"] == 10, Is.True);
            Assert.That(CombatRules.FaceOf(h, new CardInstance("c_word", 1)).IsShadow, Is.True, "every card is Shadow now");
            Assert.That(b.Loses(() => b.Play("c_smite")), Is.EqualTo(8 + 3), "Shadow Spells deal 3 more");
            int ally = b.H(2).Armor; b.G().Armor(5, b.H(2)); b.H(2).Hp = 40; b.G().Heal(b.H(2), 5);
            Assert.That(b.H(2).Armor == ally && b.H(2).Hp == 40, Is.True, "no help for allies");

            int hp = h.Hp, insanity = 10;
            foreach (int loss in new[] { 2, 3, 4, 5, 6 })
            {
                b.EndRound(); hp -= loss; insanity -= 2;
                Assert.That(h.Hp, Is.EqualTo(hp)); Assert.That(h.Res["insanity"], Is.EqualTo(insanity)); Assert.That(h.Voidform, Is.EqualTo(insanity > 0));
                Assert.That(h.Hand.Count, Is.EqualTo(insanity > 0 ? 5 : 4), "back in the Light, drained: one card fewer");
            }
            b.EndRound(); Assert.That(h.Hand.Count, Is.EqualTo(5)); Assert.That(h.Hp, Is.EqualTo(hp)); Assert.That(h.Res["insanity"], Is.EqualTo(1), "and the descent starts again");
        }

        [Test]
        public void Priest_VoidformNeverDrainsBelowOneHealth()
        {
            var b = new Bench("cleric"); var h = b.H(); b.G().Gain("insanity", 10); h.Hp = 4;
            foreach (int hp in new[] { 2, 1, 1 }) { b.EndRound(); Assert.That(h.Hp, Is.EqualTo(hp)); }
        }

        [Test]
        public void Priest_ReturnToTheLightLeavesVoidformUndrained()
        {
            var b = new Bench("cleric"); var h = b.H(); h.Hp = 40; b.G().Gain("insanity", 10); h.Res["faith"] = 2;
            b.Play("c_flip");
            Assert.That(h.Voidform, Is.False); Assert.That(h.Res["insanity"], Is.Zero); Assert.That(h.Res["faith"], Is.Zero); Assert.That(h.Hp, Is.EqualTo(48), "4 health for each Faith");
            Assert.That(h.Hand.Any(c => c.Id == "c_flip"), Is.True, "the flip card stays in hand");
            b.EndRound(); Assert.That(h.Hand.Count(c => c.Id != "c_flip"), Is.EqualTo(5));
        }

        // ---------- Death Knight: Frost gives 2 Armor, Death deals 2 to a random enemy, Blood heals 2, for each Rune spent
        [Test]
        public void DeathKnight_EachRuneHasItsPassive()
        {
            var b = new Bench("dk"); var h = b.H(); Assert.That(h.Res["rf"], Is.EqualTo(1), "one Frost Rune to start with");
            b.Play("d_carapace"); Assert.That(h.Armor, Is.EqualTo(12 + 2)); Assert.That(h.Res["rf"], Is.Zero);
            h.Armor = 0; h.Hp = 40; b.G().Gain("rd", 1); b.G().Gain("rb", 1);
            Assert.That(b.Loses(() => b.Play("d_deathpact")), Is.EqualTo(2), "the Death Rune");
            Assert.That(h.Hp, Is.EqualTo(40 + 16 + 2), "the Blood Rune"); Assert.That(h.Armor, Is.EqualTo(6));
            Assert.That(b.WhyNot(b.Give("d_carapace")), Is.EqualTo("Needs 1 Frost Rune."));
        }

        [Test]
        public void DeathKnight_RunicMasteryHoldsAThirdRuneOfEachKind()
        {
            var b = new Bench("dk"); var h = b.H(); var runes = new[] { "rf", "rd", "rb" };
            foreach (var r in runes) { b.G().Gain(r, 5); Assert.That(h.Res[r], Is.EqualTo(2), r); }
            b.Play("d_mastery");
            foreach (var r in runes) { b.G().Gain(r, 5); Assert.That(h.Res[r], Is.EqualTo(3), r); }
        }

        // ---------- Spellblade
        // Spellthread looks at the cards played before the current one, so its reward comes with the card after the triple. That is how spire.js plays it.
        [TestCase("SAS", true)]
        [TestCase("ASA", true)]
        [TestCase("AAS", false)]
        [TestCase("SSA", false)]
        public void Spellblade_SpellthreadRewardsAlternatingTriples(string order, bool works)
        {
            var b = new Bench("spellblade"); var h = b.H(); b.Play("sb_cantripweave"); h.Hand.Clear(); h.Armor = 0;
            foreach (char k in order) b.Play(k == 'S' ? "sb_bolt" : "sb_slash");
            Assert.That(h.Armor, Is.Zero); Assert.That(h.Hand, Is.Empty);
            b.Play("sb_c5"); Assert.That(h.Armor, Is.EqualTo(works ? 4 : 0)); Assert.That(h.Hand.Count, Is.EqualTo(works ? 1 : 0));
            foreach (char k in "SASASA") b.Play(k == 'S' ? "sb_bolt" : "sb_slash");
            Assert.That(h.Armor, Is.EqualTo(4), "at most once a turn"); Assert.That(h.Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void Spellblade_BladesongStopsAfterThreeAlternations()
        {
            var b = new Bench("spellblade"); var h = b.H(); b.Play("sb_bladesong"); h.Armor = 0;
            var damage = new[] { "sb_bolt", "sb_slash", "sb_bolt", "sb_slash", "sb_bolt", "sb_slash" }.Select(c => b.Loses(() => b.Play(c))).ToArray();
            Assert.That(damage, Is.EqualTo(new[] { 5, 6 + 3, 5 + 3, 6 + 3, 5, 6 })); Assert.That(h.Armor, Is.EqualTo(9));
            b.EndRound(); h.Armor = 0; b.Play("sb_bolt"); Assert.That(b.Loses(() => b.Play("sb_slash")), Is.EqualTo(9), "and is back next turn");
        }

        // ---------- Monk
        [Test]
        public void Monk_EveryThirdCardIsAComboStrike()
        {
            var b = new Bench("monk"); var h = b.H(); Assert.That(h.Res["chi"], Is.EqualTo(1));
            for (int i = 1; i <= 6; i++) Assert.That(b.Loses(() => b.Play("mk_guard")), Is.EqualTo(i % 3 == 0 ? 6 : 0), "card " + i);
            Assert.That(h.Res["chi"], Is.EqualTo(3));
        }

        [Test]
        public void Monk_FlowCostsLessWhenDrawnDuringTheTurn()
        {
            var b = new Bench("monk"); var h = b.H(); b.St.Players["p1"].Deck = Enumerable.Range(0, 12).Select(_ => new DeckCard("mk_mist")).ToList();
            CombatRules.StartCombat(b.St, "fight"); h = b.H();
            Assert.That(h.Hand.Select(c => CombatRules.CostOf(h, c)), Is.All.EqualTo(1), "the opening hand");
            var drawn = b.G().Draw(1)[0]; Assert.That(CombatRules.CostOf(h, drawn), Is.Zero);
            b.Foe = b.C.Enemies[0]; h.Hp = 30; b.Play(drawn); Assert.That(h.Energy, Is.EqualTo(9)); Assert.That(h.Hp, Is.EqualTo(37));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Monk_CelestialUnityKeepsThePreviousStanceForTheTurn(bool celestial)
        {
            var b = new Bench("monk"); var h = b.H(); if (celestial) b.Play("mk_celestial"); else b.Play("mk_guard");
            b.Play("mk_tiger"); b.Play("mk_crane"); h.Armor = 0;
            Assert.That(h.InStance("crane"), Is.True); Assert.That(h.InStance("tiger"), Is.EqualTo(celestial));
            Assert.That(b.Loses(() => b.Play("mk_jab")), Is.EqualTo(4 + (celestial ? 2 : 0)), "Tiger Stance: 2 more Attack damage"); Assert.That(h.Armor, Is.EqualTo(3), "Crane: 3 Armor per Attack");
            b.EndRound(); Assert.That(h.InStance("crane") && !h.InStance("tiger"), Is.True, "only until the end of the turn");
        }

        // ---------- Barbarian
        [Test]
        public void Barbarian_CannotTakeHisOwnLife()
        {
            var b = new Bench("barbarian"); var h = b.H(); h.Hp = 5;
            foreach (int hp in new[] { 2, 1, 1 }) { b.Play("b_reckless"); Assert.That(h.Hp, Is.EqualTo(hp)); }
            Assert.That(h.Res["fury"], Is.EqualTo(3)); Assert.That(h.Alive && b.St.Phase == SpirePhase.Combat, Is.True);
        }

        [TestCase(8, 0, 2)]
        [TestCase(7, 0, 1)]
        [TestCase(8, 7, 2)]
        [TestCase(8, 8, 0)]
        public void Barbarian_BloodFuryFeedsOnHitsThatGetThrough(int damage, int armor, int fury)
        {
            var b = new Bench("barbarian"); var h = b.H(); h.Res["fury"] = 5; h.Armor = armor; b.Threaten(damage); b.EndRound(calm: false);
            Assert.That(h.Res["fury"], Is.EqualTo(2 + fury), "half of 5 is kept, rounded down, before the enemies act");
        }

        [Test]
        public void Barbarian_UnendingRageKeepsAllFury()
        {
            var b = new Bench("barbarian"); b.Play("b_unending"); b.H().Res["fury"] = 7; b.EndRound(); Assert.That(b.H().Res["fury"], Is.EqualTo(7));
        }

        // ---------- Warlock
        [Test]
        public void Warlock_DemonsActEachTurnAndLeave()
        {
            var b = new Bench("warlock"); var h = b.H(); Assert.That(h.Res["souls"], Is.EqualTo(1));
            b.Play("wl_imp"); Assert.That(h.Res["souls"], Is.Zero); Assert.That(h.Demons.Single().Turns, Is.EqualTo(3));
            for (int left = 2; left >= 0; left--) { Assert.That(b.Loses(() => b.EndRound()), Is.EqualTo(4)); Assert.That(h.Demons.Sum(d => d.Turns), Is.EqualTo(left)); }
            Assert.That(h.Res["souls"], Is.EqualTo(3), "one Soul a turn"); Assert.That(b.Loses(() => b.EndRound()), Is.Zero);
        }

        [Test]
        public void Warlock_SacrificeTakesTheOldestDemonAndPaysItsSouls()
        {
            var b = new Bench("warlock"); var h = b.H(); Assert.That(b.WhyNot(b.Give("wl_sacrifice")), Is.Not.Empty, "nothing to sacrifice");
            h.Res["souls"] = 4; for (int i = 0; i < 4; i++) b.Play("wl_imp", up: i == 3);
            Assert.That(h.Demons.Select(d => d.V[0]), Is.EqualTo(new[] { 4, 4, 6 }), "three at most: the first one made room"); Assert.That(h.Res["souls"], Is.Zero);
            b.Play("wl_sacrifice"); Assert.That(h.Res["souls"], Is.EqualTo(3 + 2)); Assert.That(h.Energy, Is.EqualTo(9 - 1 + 2)); Assert.That(h.Demons.Select(d => d.V[0]), Is.EqualTo(new[] { 4, 6 }));
            b.Play("wl_sacrifice"); Assert.That(h.Energy, Is.EqualTo(9 - 1), "Energy only once a turn"); Assert.That(h.Res["souls"], Is.EqualTo(10));
        }

        // ---------- Shaman
        [Test]
        public void Shaman_TotemsPulseAtTheEndOfTheTurn()
        {
            var b = new Bench("shaman"); var h = b.H(); b.Play("s_totem0"); b.Play("s_tstone");
            for (int left = 2; left >= 0; left--) { Assert.That(b.Loses(() => b.EndRound()), Is.EqualTo(4)); Assert.That(h.Totems.Select(t => t.Turns), Is.EqualTo(left > 0 ? new[] { left, left } : new int[0])); }
            Assert.That(b.Loses(() => b.EndRound()), Is.Zero);
            b.Play("s_strike"); Assert.That(h.Res["maelstrom"], Is.EqualTo(1), "each Attack gives 1 Maelstrom");
        }

        [Test]
        public void Shaman_RecallTradesTotemsForMaelstromAndEnergy()
        {
            var b = new Bench("shaman"); var h = b.H(); Assert.That(b.WhyNot(b.Give("s_recall")), Is.Not.Empty, "no Totems yet");
            b.Play("s_totem0"); b.Play("s_tstone"); int was = h.Res["maelstrom"]; b.Play("s_recall");
            Assert.That(h.Totems, Is.Empty); Assert.That(h.Res["maelstrom"], Is.EqualTo(was + 6)); Assert.That(h.Energy, Is.EqualTo(9 - 1 + 2)); Assert.That(h.Exhaust.Single().Id, Is.EqualTo("s_recall"));
        }

        [Test]
        public void Shaman_OverchargePulsesEveryTotemTwice()
        {
            var b = new Bench("shaman"); var h = b.H(); b.Play("s_totem0"); b.Play("s_tstone"); h.Res["maelstrom"] = 3; h.Armor = 0;
            Assert.That(b.Loses(() => b.Play("s_overcharge_t")), Is.EqualTo(8)); Assert.That(h.Armor, Is.EqualTo(10)); Assert.That(h.Res["maelstrom"], Is.Zero);
            Assert.That(h.Totems.Select(t => t.Turns), Is.All.EqualTo(3), "it uses up no turns");
        }

        // ---------- Paladin
        [Test]
        public void Paladin_MarkOfJudgmentPaysOutOnTheNextHits()
        {
            var b = new Bench("paladin", "warrior"); var h = b.H(); Assert.That(h.Res["seals"], Is.EqualTo(1));
            Assert.That(b.Loses(() => b.Play("pa_judge")), Is.EqualTo(11)); Assert.That(b.Foe.Status["mark"], Is.EqualTo(2)); Assert.That(h.Armor, Is.EqualTo(2), "2 Armor for the Seal");
            h.Hp = 50; Assert.That(b.Loses(() => b.Play("pa_strike")), Is.EqualTo(6 + 4)); Assert.That(h.Hp, Is.EqualTo(52)); Assert.That(b.Foe.Status["mark"], Is.EqualTo(1));
            b.H(2).Hp = 50; Assert.That(b.Loses(() => b.Play("w_strike", hero: 2)), Is.EqualTo(6 + 4), "anyone can use the Mark"); Assert.That(b.H(2).Hp, Is.EqualTo(52));
            Assert.That(b.Loses(() => b.Play("pa_strike")), Is.EqualTo(6), "used up"); b.G().Mark(b.Foe, 9); Assert.That(b.Foe.Status["mark"], Is.EqualTo(3), "three at most");
        }

        [Test]
        public void Paladin_InterceptTakesTheHitForAnAlly()
        {
            var b = new Bench("paladin", "mage"); b.Play("pa_inter", on: "h:p2"); int p1 = b.H(1).Hp, p2 = b.H(2).Hp; b.H(1).Armor = 0; b.H(2).Armor = 0;
            b.Threaten(10, hero: 2); b.EndRound(calm: false); Assert.That(b.H(1).Hp, Is.EqualTo(p1 - 10)); Assert.That(b.H(2).Hp, Is.EqualTo(p2));
            b.Threaten(10, hero: 2); b.EndRound(calm: false); Assert.That(b.H(2).Hp, Is.EqualTo(p2 - 10), "for one round only");
        }

        [Test]
        public void Paladin_WardWeakensHitsAimedAtOneHero()
        {
            var b = new Bench("paladin", "mage"); b.Play("pa_protect", on: "h:p2"); var ally = b.H(2); Assert.That(ally.Armor, Is.EqualTo(5)); int hp = ally.Hp;
            b.Threaten(20, hero: 2); b.EndRound(calm: false); Assert.That(ally.Hp, Is.EqualTo(hp - (13 - 5)), "35% less"); Assert.That(ally.Status["ward"], Is.Zero);
            b.G().Ward(ally, 1); hp = ally.Hp; b.Foe.Intent = new Intent { Kind = "A", HasDamage = true, Damage = 20 }; b.EndRound(calm: false); Assert.That(ally.Hp, Is.EqualTo(hp - 20), "a blow at everyone lands in full");
        }
    }
}
