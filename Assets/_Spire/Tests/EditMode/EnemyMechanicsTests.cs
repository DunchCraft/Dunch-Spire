using System.Linq;
using NUnit.Framework;
using Spire.Engine;

namespace Spire.Tests
{
    public sealed class EnemyMechanicsTests
    {
        [Test]
        public void Gargoyle_EachHitBreaksAPlateAndDealsHalf()
        {
            var b = new Bench("el_gargoyle", 500, "warrior"); Assert.That(b.Foe.Status["plates"], Is.EqualTo(3));
            Assert.That(Enumerable.Range(0, 4).Select(_ => b.Loses(() => b.G().Hit(b.Foe, 9))), Is.EqualTo(new[] { 5, 5, 5, 9 }), "half, rounded up, until the plates are gone");
            b.EndRound(); Assert.That(b.Foe.Status["plates"], Is.EqualTo(3), "raised again each turn");
            Assert.That(b.Loses(() => b.G().Hit(b.Foe, 9, new HitOpts { Pierce = true })), Is.EqualTo(9)); Assert.That(b.Foe.Status["plates"], Is.EqualTo(3), "piercing hits ignore them");
        }

        [Test]
        public void Behemoth_HasMorePlatesAgainstAPartyAndRagesAtHalfHealth()
        {
            Assert.That(new Bench("behemoth", 500, "warrior").Foe.Status["plates"], Is.EqualTo(4));
            Assert.That(new Bench("behemoth", 500, "warrior", "mage", "monk", "dk").Foe.Status["plates"], Is.EqualTo(8));
            var b = new Bench("behemoth", 500, "warrior"); b.EndRound(); Assert.That(b.Foe.Intent.Kind, Is.Not.EqualTo("W"), "still healthy");
            b.Foe.Hp = 250; b.EndRound(); Assert.That(b.Foe.Intent.Kind, Is.EqualTo("W")); WindUp(b, armor: 16, strength: 6);
        }

        [Test]
        public void CaveTroll_BracesForThreeTurnsThenRages()
        {
            var b = new Bench("el_troll", 500, "warrior"); Assert.That(b.Foe.Intent.Kind, Is.EqualTo("W")); WindUp(b, armor: 8, strength: 5);
            Assert.That(b.Foe.Intent.Kind, Is.EqualTo("a")); int was = b.H().Hp; b.H().Armor = 0; int hit = CombatRules.IntentDamage(b.Foe);
            Assert.That(hit, Is.EqualTo(b.Foe.Intent.Damage + 5)); b.H().MaxHp = b.H().Hp = was = 500; int times = b.Foe.Intent.Times; b.EndRound(calm: false); Assert.That(b.H().Hp, Is.EqualTo(was - hit * times));
        }

        private static void WindUp(Bench b, int armor, int strength)
        {
            int hp = b.H().Hp, guard = JsMath.Round(armor * b.Foe.DamageMul);
            for (int left = 3; left >= 1; left--)
            {
                Assert.That(b.Foe.Intent.Kind, Is.EqualTo("W")); Assert.That(b.Foe.Intent.TurnsLeft, Is.EqualTo(left)); Assert.That(b.Foe.Raged, Is.False);
                b.EndRound(calm: false); Assert.That(b.Foe.Armor, Is.EqualTo(guard)); Assert.That(b.H().Hp, Is.EqualTo(hp), "it only braces");
            }
            Assert.That(b.Foe.Raged, Is.True); Assert.That(b.Foe.Status["str"], Is.EqualTo(strength)); Assert.That(b.Foe.Intent.Kind, Is.Not.EqualTo("W"));
        }

        [TestCase(0, true)]
        [TestCase(-1, false)]
        public void Dragonlord_EnoughDamageInterruptsTheBreath(int extra, bool interrupted)
        {
            var b = new Bench("dragonlord", 900, "warrior", "mage"); foreach (var h in b.C.Heroes.Values) h.MaxHp = h.Hp = 300;
            b.EndRound(); Assert.That(b.C.Turn, Is.EqualTo(2)); var it = b.Foe.Intent; Assert.That(it.Kind, Is.EqualTo("C"), "every third turn it draws breath");
            Assert.That(it.Threshold, Is.EqualTo(JsMath.Round(34 * b.C.ThresholdMul)));
            Assert.That(b.Loses(() => b.G().Hit(b.Foe, it.Threshold + extra)), Is.EqualTo(it.Threshold + extra));
            foreach (var h in b.C.Heroes.Values) h.Armor = 0; b.EndRound(calm: false);
            foreach (var h in b.C.Heroes.Values) Assert.That(h.Hp, Is.EqualTo(interrupted ? 300 : 300 - it.Damage), "the breath hits everyone or no one");
        }

        [Test]
        public void Valkyrie_RisesOnceAndThenFalls()
        {
            var b = new Bench("valkyrie", 200, "warrior"); b.G().Apply(b.Foe, "weak", 3); b.G().Hit(b.Foe, 999);
            Assert.That(b.Foe.Hp, Is.EqualTo(70), "35% of its health"); Assert.That(b.Foe.Status.Count, Is.Zero, "and nothing of what ailed it"); Assert.That(b.Foe.Revived, Is.True);
            b.Foe.Hp = 6; b.Play("w_strike"); Assert.That(b.Foe.Hp, Is.Zero); Assert.That(b.St.Phase, Is.EqualTo(SpirePhase.Reward));
        }
    }
}
