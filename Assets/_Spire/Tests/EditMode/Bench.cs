using System;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;

namespace Spire.Tests
{
    /// <summary>A test fight with one chosen enemy. Heroes are p1, p2...; every play has 9 Energy and, unless asked for, no Crits.</summary>
    internal sealed class Bench
    {
        internal readonly SpireState St;
        internal CombatState C => St.Combat;
        internal EnemyInstance Foe;

        internal Bench(params string[] classes) : this("skel", 1000, classes) { }

        internal Bench(string enemy, int hp, params string[] classes)
        {
            St = SpireGame.NewLobby(7); var ids = classes.Select((_, i) => "p" + (i + 1)).ToArray();
            for (int i = 0; i < ids.Length; i++) Do(new SpireCommand { Kind = CommandKind.PickClass, Player = ids[i], Name = ids[i], Arg = classes[i] });
            Do(new SpireCommand { Kind = CommandKind.StartRun, Here = ids });
            foreach (var id in ids) { var p = St.Players[id]; p.Deck = Enumerable.Range(0, 12).Select(_ => new DeckCard(SpireCatalog.Classes[p.Cls].Deck.First(c => !SpireCatalog.Card(c).Face.Innate))).ToList(); }
            CombatRules.StartCombat(St, "fight");
            C.Enemies.Clear(); CombatRules.Spawn(St, C, enemy, 1); Foe = C.Enemies[0]; Foe.Hp = Foe.MaxHp = hp;
        }

        internal HeroCombatState H(int i = 1) => C.Heroes["p" + i];
        internal SpireToolkit G(int i = 1) => new SpireToolkit(St, "p" + i);

        internal void Do(SpireCommand c) => Assert.That(SpireGame.Apply(St, c), Is.True, "command " + c.Kind);

        internal CardInstance Give(string card, bool up = false, int hero = 1) { var c = new CardInstance(card, ++C.NextCardKey, up); H(hero).Hand.Add(c); return c; }

        /// <summary>Puts the card in hand and plays it.</summary>
        internal void Play(string card, bool up = false, int hero = 1, string on = null, bool dark = false) { var c = Give(card, up, hero); c.Dark = dark; Play(c, hero, on); }

        internal void Play(CardInstance c, int hero = 1, string on = null)
        {
            var h = H(hero); h.Energy = 9; h.Turn["crit"] = -1000; var face = CombatRules.FaceOf(h, c);
            string target = on ?? (face.Target == CardTarget.Enemy ? Foe.TargetKey : face.Target == CardTarget.Ally ? h.TargetKey : null);
            Assert.That(CombatRules.WhyNot(St, h.Id, c, CombatRules.FindTarget(C, target)), Is.Empty, c.Id);
            Do(new SpireCommand { Kind = CommandKind.PlayCard, Player = h.Id, Number = c.Key, Target = target });
        }

        internal string WhyNot(CardInstance c, int hero = 1, string on = null) { H(hero).Energy = 9; return CombatRules.WhyNot(St, "p" + hero, c, CombatRules.FindTarget(C, on ?? Foe.TargetKey)); }

        /// <summary>The enemy only watches this round.</summary>
        internal void Calm() { foreach (var e in C.Enemies) e.Intent = new Intent { Kind = "b" }; }
        internal void Threaten(int damage, int hero = 1, int times = 1) => Foe.Intent = new Intent { Kind = "a", HasDamage = true, Damage = damage, Times = times, Targets = { "p" + hero } };

        /// <summary>Everyone ends their turn and the enemies act. Calm: with an idle enemy.</summary>
        internal void EndRound(bool calm = true)
        {
            if (calm) Calm();
            foreach (var id in C.Heroes.Keys) if (C.Heroes[id].Hp > 0) Do(new SpireCommand { Kind = CommandKind.EndTurn, Player = id });
            Do(new SpireCommand { Kind = CommandKind.Advance, Here = St.Players.Keys });
        }

        /// <summary>How much Hp the enemy loses while something happens.</summary>
        internal int Loses(Action a) { int was = Foe.Hp; a(); return was - Foe.Hp; }
    }
}
