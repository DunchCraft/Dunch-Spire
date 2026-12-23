using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;

namespace Spire.Tests
{
    /// <summary>500 fights played by bots that press any legal button: no exception, no endless fight, no impossible state.</summary>
    public sealed class BotSimulationTests
    {
        private const int FightsPerPartySize = 125, MaxRounds = 120, MaxPlaysPerRound = 400;

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void Fights_AlwaysEndCleanly(int party)
        {
            var faces = new HashSet<string>[FightsPerPartySize]; var ends = new SpirePhase[FightsPerPartySize]; var trouble = new string[FightsPerPartySize];
            Parallel.For(0, FightsPerPartySize, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
            {
                uint seed = (uint)(party * 100000 + i); faces[i] = new HashSet<string>();
                try { ends[i] = Fight(seed, party, i, faces[i]).Phase; }
                catch (Exception e) { trouble[i] = $"party of {party}, fight {i}, seed {seed}: {e}"; }
            });
            Assert.That(trouble.Where(t => t != null), Is.Empty);
            int lost = ends.Count(p => p == SpirePhase.Defeat), won = FightsPerPartySize - lost; var played = new HashSet<string>(faces.SelectMany(f => f));
            Assert.That(won, Is.GreaterThan(0)); Assert.That(lost, Is.GreaterThan(0));
            Assert.That(played.Select(k => k.Split('/')[0]).Distinct().Count(), Is.GreaterThanOrEqualTo(11), "every class took part");
            Console.WriteLine($"party of {party}: {FightsPerPartySize} fights, {won} won, {lost} lost, {played.Count} different card faces played");
        }

        [Test]
        public void TheSameSeed_GivesTheSameFight()
        {
            for (int i = 0; i < 12; i++) { uint seed = (uint)(9000 + i); string a = StateText.Of(Fight(seed, 1 + i % 4, i, null)), b = StateText.Of(Fight(seed, 1 + i % 4, i, null)); Assert.That(b, Is.EqualTo(a)); }
        }

        private static SpireState Fight(uint seed, int party, int i, HashSet<string> played)
        {
            var bot = new SpireRng(seed ^ 0xB07); var st = SpireGame.NewLobby(seed); var classes = SpireCatalog.Classes.All; var ids = new List<string>();
            for (int k = 0; k < party; k++) { ids.Add("p" + (k + 1)); Do(st, new SpireCommand { Kind = CommandKind.PickClass, Player = ids[k], Name = ids[k], Arg = classes[(i + k * 3) % classes.Count].Id }); }
            Do(st, new SpireCommand { Kind = CommandKind.StartRun, Here = ids.ToArray() });
            st.Act = 1 + i % 3; st.Pos = new MapPosition(bot.Range(MapGenerator.Rows), 0);
            foreach (var id in ids)
            {
                var p = st.Players[id]; var pool = RunRules.ClassPool(p.Cls);
                for (int k = bot.Range(16); k > 0; k--) p.Deck.Add(new DeckCard(pool[bot.Range(pool.Count)].Id));
                foreach (var c in p.Deck) c.Upgraded = bot.Chance(0.3);
                p.Relics = bot.Shuffle(SpireCatalog.Relics.All.Where(r => r.Cls == null || r.Cls == p.Cls).Select(r => r.Id)).Take(bot.Range(7)).ToList();
                p.Potions = bot.Shuffle(SpireCatalog.Potions.All.Select(x => x.Id)).Take(bot.Range(4)).ToList();
                p.MaxHp += 20 * (st.Act - 1); p.Hp = p.MaxHp;
            }
            CombatRules.StartCombat(st, new[] { "fight", "elite", "fight", "boss" }[i % 4]); st.Normalize(); Check(st);

            for (int round = 0; st.Phase == SpirePhase.Combat; round++)
            {
                if (round >= MaxRounds) throw new InvalidOperationException("the fight does not end");
                foreach (var id in ids) Turn(st, id, bot, played);
                if (st.Phase == SpirePhase.Combat) { Do(st, new SpireCommand { Kind = CommandKind.Advance, Here = ids.ToArray() }); Check(st); }
            }
            if (st.Phase != SpirePhase.Reward && st.Phase != SpirePhase.Victory && st.Phase != SpirePhase.Defeat) throw new InvalidOperationException("the fight ended in " + st.Phase);
            return st;
        }

        private static void Turn(SpireState st, string id, SpireRng bot, HashSet<string> played)
        {
            for (int plays = 0; st.Phase == SpirePhase.Combat; plays++)
            {
                if (plays >= MaxPlaysPerRound) throw new InvalidOperationException($"{id}'s turn does not end");
                var c = st.Combat; var h = c.Heroes[id]; if (h.Hp <= 0 || h.Done) return;
                if (c.CurseChoice != null && h.Curse == null) { Do(st, new SpireCommand { Kind = CommandKind.ChooseCurse, Player = id, Number = bot.Range(2) }); continue; }
                if (h.Scry.Count > 0) { Do(st, new SpireCommand { Kind = CommandKind.FinishScry, Player = id, Numbers = h.Scry.Where(_ => bot.Chance(0.4)).Select(x => x.Key).ToArray() }); Check(st); continue; }
                if (st.Players[id].Potions.Count > 0 && bot.Chance(0.05)) { Do(st, new SpireCommand { Kind = CommandKind.UsePotion, Player = id, Number = 0 }); Check(st); continue; }

                var options = new List<(int key, string target, string face)>();
                foreach (var inst in h.Hand)
                {
                    var face = CombatRules.FaceOf(h, inst);
                    var targets = face.Target == CardTarget.Enemy ? c.LivingEnemies().Select(e => (Unit)e) : face.Target == CardTarget.Ally ? c.LivingHeroes().Select(a => (Unit)a) : new Unit[] { null };
                    foreach (var t in targets) if (CombatRules.WhyNot(st, id, inst, t).Length == 0) options.Add((inst.Key, t?.TargetKey, face.Cls + "/" + face.Key));
                    CombatRules.LiveDamagePreview(st, id, inst);
                }
                if (options.Count == 0 || bot.Chance(0.03)) { Do(st, new SpireCommand { Kind = CommandKind.EndTurn, Player = id }); return; }
                var pick = options[bot.Range(options.Count)]; played?.Add(pick.face);
                Do(st, new SpireCommand { Kind = CommandKind.PlayCard, Player = id, Number = pick.key, Target = pick.target }); Check(st);
            }
        }

        private static void Do(SpireState st, SpireCommand c) { if (!SpireGame.Apply(st, c)) throw new InvalidOperationException($"{c.Kind} by {c.Player} ({c.Number}, {c.Target}) was refused"); }

        /// <summary>What must hold in every state.</summary>
        private static void Check(SpireState st)
        {
            var c = st.Combat; if (c == null || st.Phase != SpirePhase.Combat) return;
            var keys = new HashSet<int>();
            for (int i = 0; i < c.Heroes.Count; i++)
            {
                var h = c.Heroes.ValueAt(i); if (h.Hp < 0 || h.Hp > h.MaxHp || h.Armor < 0 || h.Energy < 0) throw new InvalidOperationException($"{h.Id}: {h.Hp}/{h.MaxHp} health, {h.Armor} Armor, {h.Energy} Energy");
                if (h.Hand.Count > CombatRules.HandLimit + 1 || h.Totems.Count > 3 || h.Demons.Count > 3) throw new InvalidOperationException($"{h.Id}: {h.Hand.Count} cards, {h.Totems.Count} Totems, {h.Demons.Count} Demons");
                foreach (var k in h.Res.Keys) if (h.Res[k] < 0 || h.Res[k] > CombatRules.ResourceCap(h, k)) throw new InvalidOperationException($"{h.Id}: {h.Res[k]} {k}");
                foreach (var k in h.Status.Keys) if (h.Status[k] < 0) throw new InvalidOperationException($"{h.Id}: {h.Status[k]} {k}");
                foreach (var pile in new[] { h.Draw, h.Hand, h.Discard, h.Exhaust, h.Scry }) foreach (var x in pile) if (!keys.Add(x.Key)) throw new InvalidOperationException($"{h.Id} holds card {x.Id} ({x.Key}) twice");
            }
            if (c.LivingEnemies().Count > CombatRules.MaxEnemies) throw new InvalidOperationException(c.LivingEnemies().Count + " enemies");
            foreach (var e in c.Enemies) if (e.Hp > e.MaxHp || e.Armor < 0) throw new InvalidOperationException($"{e.Name}: {e.Hp}/{e.MaxHp} health, {e.Armor} Armor");
        }
    }
}
