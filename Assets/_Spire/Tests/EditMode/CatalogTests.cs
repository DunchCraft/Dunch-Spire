using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;

namespace Spire.Tests
{
    /// <summary>
    /// Fixtures/catalog.txt is a dump of every table taken straight from the running web game (golden.mjs), not from the extractor's output.
    /// The same lines written from the C# catalogs must be identical: counts, names, numbers and texts.
    /// </summary>
    public sealed class CatalogTests
    {
        private static string[] Recorded(string kind) => File.ReadAllLines(GoldenScenario.Fixture("catalog.txt")).Where(l => l.StartsWith(kind + " ", StringComparison.Ordinal)).ToArray();

        private static void Same(string kind, int count, IEnumerable<string> ours)
        {
            var web = Recorded(kind); var mine = ours.ToArray();
            Assert.That(web.Length, Is.EqualTo(count), kind + " lines recorded from the web game");
            Assert.That(mine.Length, Is.EqualTo(count), kind + " entries in the C# catalog");
            var different = Enumerable.Range(0, count).Where(i => mine[i] != web[i]).Select(i => $"web game: {web[i]}\n     C#: {mine[i]}").ToArray();
            Assert.That(different.Length, Is.Zero, $"{different.Length} of {count} differ:\n" + string.Join("\n", different.Take(20)));
        }

        private static string L<T>(IEnumerable<T> l) => string.Join(",", l);
        private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
        private static string B(bool x) => x ? "1" : "0";
        private static int Hooks(HookSet h) => h == null ? 0 : ((HookEvent[])Enum.GetValues(typeof(HookEvent))).Count(e => h[e] != null);

        private static string Line(CardFace f)
        {
            var flags = new[] { (f.Echo, "echo"), (f.Retain, "ret"), (f.Innate, "inn"), (f.Exhaust, "x"), (f.ExhaustUpgraded, "xu"), (f.Token, "tok"), (f.Ethereal, "eth"), (f.HealsOrShields, "hl"), (f.StaysInHand, "stay"), (f.KeepsDiscount, "keepDisc"), (f.Unplayable, "un"), (f.Knife, "kn") };
            string type = f.Type == CardType.Attack ? "A" : f.Type == CardType.Spell ? "S" : f.Type == CardType.Skill ? "K" : f.Type == CardType.Buff ? "P" : "";
            string target = f.Target == CardTarget.Enemy ? "e" : f.Target == CardTarget.Ally ? "a" : "";
            var effect = EffectBook.All.Card(f.Key);
            return $"card {f.Cls}/{f.Key};{f.Name};{f.Cost};{f.CostUpgraded};{type}{target};{f.Subtype};{f.Rarity};{L(f.V)};{L(f.V2)};{string.Join("+", (f.ResourceCost ?? new ResourceAmount[0]).Select(r => r.Key + r.Amount))};" +
                $"{string.Join("+", flags.Where(x => x.Item1).Select(x => x.Item2))};{f.Flow};{f.EndTurnDamage};{f.PowerId};{(effect?.Condition != null ? "ok" : "")};{f.ConditionText};{L(f.DamageIndices)};{f.Text};{f.TextUpgraded}";
        }

        private static IEnumerable<CardFace> Faces(CardDef c) => c.Shadow == null ? new[] { c.Face } : new[] { c.Face, c.Shadow };

        [Test] public void Cards_AllFacesMatch() => Same("card", 1025, SpireCatalog.Cards.All.SelectMany(Faces).Select(Line));

        [Test]
        public void Cards_CountsPerClass()
        {
            Assert.That(SpireCatalog.Cards.Count, Is.EqualTo(950));
            var web = Recorded("card").Select(l => l.Substring(5, l.IndexOf('/') - 5)).GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
            foreach (var cls in SpireCatalog.Classes.All) Assert.That(SpireCatalog.Cards.All.Where(c => c.Face.Cls == cls.Id).Sum(c => Faces(c).Count()), Is.EqualTo(web[cls.Id]), cls.Name);
        }

        [Test]
        public void Priest_EveryCardHasAHolyAndAShadowFace()
        {
            var priest = SpireCatalog.Cards.All.Where(c => c.Face.Cls == "cleric").ToArray();
            Assert.That(priest.Length, Is.EqualTo(75));
            foreach (var c in priest)
            {
                Assert.That(c.Shadow, Is.Not.Null, c.Id); Assert.That(c.Shadow.IsShadow && !c.Face.IsShadow, Is.True, c.Id);
                Assert.That(c.Shadow.Key, Is.EqualTo(c.Id + "$s")); Assert.That(c.Shadow.Text, Is.Not.Empty, c.Id);
            }
            Assert.That(SpireCatalog.Cards.All.Count(c => c.Shadow != null), Is.EqualTo(75), "only the Priest has Shadow faces");
        }

        [Test]
        public void Cards_EveryFaceCanBePlayed_AndIsTaggedForAnimationAndEffects()
        {
            var verbs = new HashSet<AnimVerb>(); var elements = new HashSet<VfxElement>();
            foreach (var f in SpireCatalog.Cards.All.SelectMany(Faces))
            {
                verbs.Add(f.Anim); elements.Add(f.Vfx);
                if (f.Unplayable) continue;
                if (f.Type == CardType.Buff) Assert.That(SpireCatalog.Powers.Has(f.PowerId) && EffectBook.All.PowerHooks(f.PowerId) != null, Is.True, f.Key + " has no lasting effect");
                else Assert.That(EffectBook.All.Card(f.Key)?.Play, Is.Not.Null, f.Key + " has no effect");
            }
            Assert.That(verbs.Count, Is.EqualTo(21)); Assert.That(elements.Count, Is.EqualTo(15));
        }

        [Test]
        public void Classes_Match()
        {
            Same("class", 11, SpireCatalog.Classes.All.Select(c => $"class {c.Id};{c.Name};{c.Hp};{c.PassiveId};{L(c.Resources)};{L(c.Deck)};{c.Role}"));
            foreach (var id in SpireCatalog.Classes.All.SelectMany(c => c.Deck)) Assert.That(SpireCatalog.Cards.Has(id), Is.True, id);
        }

        [Test] public void Resources_Match() => Same("resource", 14, SpireCatalog.Resources.All.Select(r => $"resource {r.Id};{r.Name};{r.Singular};{r.Cap};{B(r.IsRune)}"));
        [Test] public void Statuses_Match() => Same("status", 24, SpireCatalog.Statuses.All.Select(s => $"status {s.Id};{s.Name};{s.Icon};{s.Text}"));
        [Test] public void Curses_Match() => Same("curse", 6, SpireCatalog.Curses.All.Select(s => $"curse {s.Id};{s.Name};{s.Text}"));
        [Test] public void Stances_Match() => Same("stance", 6, SpireCatalog.Stances.All.Select(s => $"stance {s.Id};{s.Name};{s.Text};{s.AttackBonus};{s.CritBonus}"));

        [Test]
        public void TotemsAndDemons_Match()
        {
            Same("totem", 10, SpireCatalog.Totems.All.Select(s => $"totem {s.Id};{s.Name};{s.Describe(7, 1, 3)}")); Same("demon", 7, SpireCatalog.Demons.All.Select(s => $"demon {s.Id};{s.Name};{s.Describe(7, 1, 3)}"));
            Assert.That(SpireCatalog.Totems["frostbind"].Describe(1), Is.EqualTo("Chills a random enemy for 1 turn"));
            foreach (var s in SpireCatalog.Totems.All) Assert.That(EffectBook.All.TotemPulse(s.Id), Is.Not.Null, s.Id);
            foreach (var s in SpireCatalog.Demons.All) Assert.That(EffectBook.All.DemonAction(s.Id), Is.Not.Null, s.Id);
        }

        [Test] public void Powers_Match() => Same("power", 148, SpireCatalog.Powers.All.Select(p => $"power {p.Id};{p.Name};{p.MaxStacks};{Hooks(EffectBook.All.PowerHooks(p.Id))};{p.Text}"));

        [Test]
        public void Relics_Match()
        {
            Same("relic", 55, SpireCatalog.Relics.All.Select(r => $"relic {r.Id};{r.Name};{r.Cls};{r.Tier};{Hooks(EffectBook.All.RelicHooks(r.Id))};{B(EffectBook.All.RelicAfterFight(r.Id) != null)};{r.Text}"));
            Assert.That(SpireCatalog.Relics.All.Count(r => r.Cls == null), Is.EqualTo(22));
            foreach (var c in SpireCatalog.Classes.All) Assert.That(SpireCatalog.Relics.All.Count(r => r.Cls == c.Id), Is.EqualTo(3), c.Name);
        }

        [Test]
        public void Potions_Match()
        {
            Same("potion", 7, SpireCatalog.Potions.All.Select(p => $"potion {p.Id};{p.Name};{p.Text}"));
            foreach (var p in SpireCatalog.Potions.All) Assert.That(EffectBook.All.PotionEffect(p.Id), Is.Not.Null, p.Id);
        }

        private static string Move(EnemyMove m)
        {
            switch (m.Kind)
            {
                case "a": return "a," + m.Damage + (m.Times > 1 ? "," + m.Times : "");
                case "A": return "A," + m.Damage;
                case "ab": return $"ab,{m.Damage},{m.Armor}";
                case "d": return $"d,{m.Status},{m.Amount},{m.Damage}";
                case "b": return "b," + m.Armor;
                case "s": return "s," + m.Strength;
                case "bs": return $"bs,{m.Armor},{m.Strength}";
                case "h": return "h," + m.Heal;
                case "x": case "D": return $"{m.Kind},{m.Status},{m.Amount}";
                case "S": return $"S,{m.Summon},{m.Amount}";
                default: throw new ArgumentException("Unknown move " + m.Kind);
            }
        }

        private static string Mechanics(EnemyMechanics m)
        {
            var l = new List<string>(); void Add(bool has, string key, string value) { if (has) l.Add(key + "=" + value); }
            Add(m.Avenge != 0, "avenge", m.Avenge.ToString());
            Add(m.Cap != null, "cap", m.Cap?.EnemyId + "," + m.Cap?.Count);
            Add(m.Charge != null, "charge", $"{m.Charge?.Every},{m.Charge?.Damage},{m.Charge?.Threshold}");
            Add(m.Curses != null, "dil", L(m.Curses ?? new string[0]));
            Add(m.Enrage != null, "enrage", $"{m.Enrage?.FromTurn},{m.Enrage?.Strength}");
            Add(m.Half != null, "half", m.Half?.EnemyId + "," + m.Half?.Count);
            Add(m.Heat, "heat", "1");
            Add(m.Junk != null, "junk", $"{m.Junk?.CardId},{m.Junk?.Every},{m.Junk?.Count}");
            Add(m.Leech, "leech", "1");
            Add(m.Pack != null, "pack", m.Pack?.EnemyId + "," + m.Pack?.Count);
            Add(m.Pierce, "pierce", "1");
            Add(m.Plates != 0, "plates", m.Plates.ToString());
            Add(m.Regen != 0, "regen", m.Regen.ToString());
            Add(m.Revive != 0, "revive", N(m.Revive));
            Add(m.Tax != 0, "tax", m.Tax.ToString());
            Add(m.Thorns != 0, "thorns", m.Thorns.ToString());
            Add(m.WindUp != null, "wu", $"{m.WindUp?.Turns},{m.WindUp?.Armor},{m.WindUp?.Strength},{N(m.WindUp?.HpFraction ?? 0)}");
            return string.Join(" ", l);
        }

        [Test]
        public void Enemies_Match()
        {
            Same("enemy", 62, SpireCatalog.Enemies.All.Select(e => $"enemy {e.Id};{e.Name};{e.ArtKey};{e.Hp};{B(e.IsBig)}{B(e.IsElite)}{B(e.IsBoss)};{string.Join(" ", e.Pattern.Select(Move))};{Mechanics(e.M)};{e.Tip}"));
            foreach (var e in SpireCatalog.Enemies.All.Where(e => e.Id.StartsWith("bm_", StringComparison.Ordinal))) Assert.That(e.Rank, Is.EqualTo(EnemyRank.BossMinion), e.Id);
            foreach (var id in SpireCatalog.Enemies.All.SelectMany(e => e.Pattern).Where(m => m.Kind == "S").Select(m => m.Summon)) Assert.That(SpireCatalog.Enemies.Has(id), Is.True, id);
        }

        [Test]
        public void Events_Match() => Same("event", 8, SpireCatalog.Events.All.Select(e => $"event {e.Id};{e.Name};{e.ArtKey};{e.Text};{string.Join("|", e.Options.Select(o => o.Label + (o.PicksStarterCard ? "*" : "")))}"));

        [Test]
        public void PoolsAndPartyScaling_Match()
        {
            Same("pool", 4, new[] { "pool basic;" + L(SpireCatalog.BasicPool), "pool big;" + L(SpireCatalog.BigPool), "pool elite;" + L(SpireCatalog.ElitePool), "pool boss;" + L(SpireCatalog.BossPool) });
            var s = SpireCatalog.Scale;
            Same("scale", 1, new[] { "scale " + L(new[] { s.CardHp, s.CardDm, s.FightDm, s.FightHp, s.BossDm, s.AddHp, s.FightTeam, s.BossTeam, s.TeamHp }.Select(StateText.Bits)) + ";" + L(s.Late.Select(StateText.Bits)) });
        }
    }
}
