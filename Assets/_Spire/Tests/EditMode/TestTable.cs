using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Spire.Engine;
using Spire.Net;

namespace Spire.Tests
{
    /// <summary>One machine at the test table: a session, what it was told, and a bot that plays its hero.</summary>
    internal sealed class Player : ISessionView
    {
        internal SpireSession S;
        internal ISpireTransport Line;
        internal readonly List<string> Notices = new List<string>(), Refusals = new List<string>();
        internal int Replaced, Applied;
        internal string ClosedWhy;
        internal bool Dead;

        internal string Hero => S.Client + ".1";
        internal SpireState St => S.State;

        public object Before(SpireCommand command) => null;
        public void After(SpireCommand command, object before, string message) => Applied++;
        void ISessionView.Replaced() => Replaced++;
        public void SeatsChanged() { }
        public void Notice(string words) => Notices.Add(words);
        public void Refused(string why) => Refusals.Add(why);
        public void Closed(string why) => ClosedWhy = why;

        internal bool Do(CommandKind kind, int number = 0, string arg = null, string target = null) =>
            S.Submit(new SpireCommand { Kind = kind, Player = Hero, Name = S.Name, Number = number, Arg = arg, Target = target });

        /// <summary>One legal thing for this hero to do now, if there is one.</summary>
        internal void Act(SpireRng dice)
        {
            if (S.Joining) return;
            var command = SpireBot.Next(St, Hero, dice);
            if (command != null) S.Submit(command);
        }
    }

    /// <summary>A room in memory with its players, on a clock of its own.</summary>
    internal sealed class Table
    {
        internal const double Tick = 0.05;
        internal readonly InMemoryHub Hub;
        internal readonly List<Player> Players = new List<Player>();
        internal double Now;
        private readonly double awayAfter;

        internal Table(uint seed, double minDelay = 0.01, double maxDelay = 0.15, double awayAfter = 2)
        {
            Hub = new InMemoryHub(seed) { MinDelay = minDelay, MaxDelay = maxDelay };
            this.awayAfter = awayAfter;
            var host = new Player { S = new SpireSession("p1", "Ann", seed), Line = Hub.Host() };
            host.S.View = host;
            host.S.AwayAfter = awayAfter;
            host.S.Open(host.Line);
            Players.Add(host);
        }

        internal Player Host => Players.Single(p => !p.Dead && p.S.IsHost);
        internal IEnumerable<Player> Alive => Players.Where(p => !p.Dead);

        internal Player Join(string id, string name)
        {
            var line = Hub.Join();
            var p = new Player { Line = line, S = SpireSession.Join(line, id, name) };
            p.S.View = p;
            p.S.AwayAfter = awayAfter;
            Players.Add(p);
            Settle();
            Assert.That(p.S.Joining, Is.False, id + " was not let in");
            return p;
        }

        internal void Step()
        {
            Now += Tick;
            foreach (var p in Players.ToArray())
                if (!p.Dead) p.S.Update(Now);
        }

        internal void Run(double seconds)
        {
            for (double until = Now + seconds; Now < until;) Step();
        }

        /// <summary>Until nothing is left on any line.</summary>
        internal void Settle()
        {
            int quiet = 0;
            for (int i = 0; i < 4000 && quiet < 3; i++)
            {
                Step();
                quiet = Alive.All(p => ((InMemoryTransport)p.Line).Waiting == 0) ? quiet + 1 : 0;
            }
        }

        internal void Drop(Player p)
        {
            Hub.Drop((InMemoryTransport)p.Line);
            p.Dead = true;
        }

        /// <summary>Every copy of the run is the same, and none had to be sent again.</summary>
        internal void AssertAgreed(string when)
        {
            Settle();
            var truth = SpireJson.Fingerprint(Host.St);
            foreach (var p in Alive)
            {
                Assert.That(SpireJson.Fingerprint(p.St), Is.EqualTo(truth), $"{when}: {p.S.Client} has a different run from the host's");
                Assert.That(p.S.Resyncs, Is.Zero, $"{when}: {p.S.Client} drifted and had to be sent the run again");
            }
        }

        /// <summary>Picks classes and starts.</summary>
        internal void Start(params string[] classes)
        {
            for (int i = 0; i < classes.Length; i++) Players[i].Do(CommandKind.PickClass, 0, classes[i]);
            Settle();
            Assert.That(Host.S.Submit(new SpireCommand { Kind = CommandKind.StartRun }), Is.True);
            Settle();
            Assert.That(Host.St.Phase, Is.EqualTo(SpirePhase.Map));
        }

        internal bool Sandbox(string what, string target = null, string hero = null) =>
            Host.S.Submit(new SpireCommand { Kind = CommandKind.Dev, Arg = what, Target = target, Player = hero });
    }
}
