using System;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;
using Spire.Net;

namespace Spire.Tests
{
    public sealed class NetworkTests
    {
        // ------------------------------------------------------------ the whole thing

        /// <summary>
        /// Four players act over each other on slow lines through all three acts. On the way one falls silent and is
        /// removed, a fifth joins in the middle of a fight, and the host is cut off in the middle of a boss fight.
        /// </summary>
        [TestCase(11u)]
        [TestCase(4242u)]
        public void FourPlayers_AndEverythingThatGoesWrong_StillWinAndStartAgain(uint seed)
        {
            var t = new Table(seed);
            t.Join("p2", "Ben"); t.Join("p3", "Cas"); t.Join("p4", "Dee");
            t.Start("warrior", "cleric", "mage", "rogue");
            var bot = new SpireRng(seed ^ 0xC4A05);

            Player silent = null, late = null, first = t.Players[0];
            bool removed = false, returned = false, lateJoined = false, lateIn = false, moved = false;
            double silentSince = 0, lastProgress = 0;
            int silentTurn = 0, fights = 0, bosses = 0, mended = 0;
            object seenFight = null;
            string seenRoom = "";

            for (int step = 0; t.Host.St.Phase != SpirePhase.Victory; step++)
            {
                Assert.That(step, Is.LessThan(120000), "the run does not end: " + t.Host.St.Phase + ", act " + t.Host.St.Act);
                t.Step();
                var host = t.Host;
                var st = host.St;
                string room = $"{st.Act}|{st.Pos?.Row}|{st.Phase}|{st.Combat?.Turn}";
                if (room != seenRoom) { seenRoom = room; lastProgress = t.Now; }
                Assert.That(t.Now - lastProgress, Is.LessThan(120), "nothing has moved for two minutes in " + room);
                Assert.That(st.Phase, Is.Not.EqualTo(SpirePhase.Defeat), "the party fell although healed every fight");

                // the sandbox keeps the party alive and the fights short
                if (st.Phase == SpirePhase.Combat && st.Combat != seenFight)
                {
                    seenFight = st.Combat;
                    fights++;
                    bool boss = st.Combat.Kind == "boss";
                    if (boss) bosses++;
                    t.Sandbox("heal");
                    if (!(boss && !moved)) t.Sandbox("weaken");
                }
                if (st.Phase == SpirePhase.Combat && st.Combat.Turn >= 3 && st.Combat.Turn != mended) { mended = st.Combat.Turn; t.Sandbox("heal"); t.Sandbox("weaken"); }

                foreach (var p in t.Alive.ToArray())
                    if (p != silent && bot.Chance(0.3)) p.Act(bot);

                // one player stops doing anything in the middle of a fight
                if (silent == null && !removed && st.Phase == SpirePhase.Combat && fights >= 1)
                {
                    silent = t.Players[2];
                    silentSince = t.Now;
                    silentTurn = st.Combat.Turn;
                }
                if (silent != null && !removed && t.Now - silentSince > 6)
                {
                    if (st.Phase == SpirePhase.Combat && st.Combat.Heroes[silent.Hero] is HeroCombatState h && h.Hp > 0 && !h.Done)
                        Assert.That(st.Combat.Turn, Is.EqualTo(silentTurn), "the party did not wait for a connected player");
                    t.Players[1].S.Kick(silent.S.Client); // anyone may remove someone
                    t.Settle();
                    Assert.That(t.Host.S.SeatOf(silent.S.Client).Away, Is.True);
                    Assert.That(silent.Notices.Any(n => n.Contains("away")), Is.True, "the removed player was not told");
                    removed = true;
                    silentSince = t.Now;
                }
                if (removed && !returned && t.Now - silentSince > 8)
                {
                    silent.S.Here();
                    t.Settle();
                    Assert.That(t.Host.S.SeatOf(silent.S.Client).Away, Is.False, "coming back did not count");
                    silent = null;
                    returned = true;
                }

                // a fifth joins while a fight is on
                if (!lateJoined && returned && st.Phase == SpirePhase.Combat && st.Combat.Turn >= 1)
                {
                    int heroes = st.Combat.Heroes.Count, size = st.Combat.PartySize;
                    var fight = st.Combat;
                    late = t.Join("p5", "Eve");
                    late.Do(CommandKind.PickClass, 0, "paladin");
                    t.Settle();
                    lateJoined = true;
                    var now = t.Host.St;
                    Assert.That(now.Players.Has(late.Hero), Is.True, "the joiner has no hero");
                    if (now.Combat == fight)
                    {
                        Assert.That(now.Players[late.Hero].Waiting, Is.True);
                        Assert.That(now.Combat.Heroes.Count, Is.EqualTo(heroes), "the joiner inflated the fight");
                        Assert.That(now.Combat.PartySize, Is.EqualTo(size));
                    }
                }
                if (lateJoined && !lateIn && !t.Host.St.Players[late.Hero].Waiting && t.Host.St.Phase == SpirePhase.Combat)
                {
                    Assert.That(t.Host.St.Combat.Heroes.Has(late.Hero), Is.True, "the joiner is not in the next fight");
                    lateIn = true;
                }

                // the host's machine dies in the middle of a boss fight
                if (!moved && lateIn && t.Host.St.Phase == SpirePhase.Combat && t.Host.St.Combat.Kind == "boss")
                {
                    t.Run(0.3);
                    var fight = t.Host.St.Combat;
                    if (t.Host.St.Phase != SpirePhase.Combat) continue;
                    int turn = fight.Turn;
                    t.Drop(first);
                    t.Settle();
                    moved = true;
                    Assert.That(t.Alive.Count(p => p.S.IsHost), Is.EqualTo(1), "exactly one new host");
                    Assert.That(t.Host, Is.SameAs(t.Players[1]), "the one there longest takes over");
                    Assert.That(t.Host.St.Phase, Is.EqualTo(SpirePhase.Combat));
                    Assert.That(t.Host.St.Combat.Kind, Is.EqualTo("boss"));
                    Assert.That(t.Host.Notices.Any(n => n.Contains("host now")), Is.True);
                    t.Run(3); // past the grace a dropped player is given
                    Assert.That(t.Host.S.SeatOf(first.S.Client).Away, Is.True, "the lost host is still waited for");
                    t.AssertAgreed("after the host moved");
                    lastProgress = t.Now;
                }

                if (step % 400 == 399) t.AssertAgreed("in " + room);
            }

            Assert.That(removed && returned && lateJoined && lateIn && moved, Is.True, $"not everything happened: removed {removed}, back {returned}, joined {lateJoined}/{lateIn}, host moved {moved}");
            Assert.That(t.Host.St.Act, Is.EqualTo(3));
            Assert.That(bosses, Is.GreaterThanOrEqualTo(3));
            t.AssertAgreed("at the victory");

            Assert.That(t.Players[2].S.Submit(new SpireCommand { Kind = CommandKind.NewRun }), Is.True); // sent, but only the host may
            t.Settle();
            Assert.That(t.Host.St.Phase, Is.EqualTo(SpirePhase.Victory));
            Assert.That(t.Host.S.Submit(new SpireCommand { Kind = CommandKind.NewRun }), Is.True);
            t.AssertAgreed("back in the lobby");
            Assert.That(t.Alive.All(p => p.St.Phase == SpirePhase.Lobby), Is.True);
            TestContext.WriteLine($"seed {seed}: {fights} fights, {bosses} boss fights, {t.Now:0} simulated seconds, {t.Host.Applied} commands");
        }

        // ------------------------------------------------------------ one thing at a time

        private static Table InAFight(out Player ann, out Player ben, out Player cas)
        {
            var t = new Table(5, 0.1, 0.1);
            ben = t.Join("p2", "Ben"); cas = t.Join("p3", "Cas"); ann = t.Players[0];
            t.Start("warrior", "mage", "rogue");
            foreach (var p in t.Players) p.Do(CommandKind.Vote, RunRules.Choices(p.St)[0]);
            t.Settle();
            if (t.Host.St.Phase != SpirePhase.Combat) Assert.That(t.Sandbox("elite", SpireCatalog.ElitePool[0]), Is.True);
            t.Sandbox("heal");
            t.AssertAgreed("in the fight");
            foreach (var p in t.Players)
                if (p.St.Combat.CurseChoice != null) p.Do(CommandKind.ChooseCurse, 0);
            t.Settle();
            return t;
        }

        [Test]
        public void TakingTheTurnBack_WinsOnlyIfItGetsThereBeforeTheLastPlayerEnds([Values] bool takeBackFirst)
        {
            var t = InAFight(out var ann, out var ben, out var cas);
            int turn = t.Host.St.Combat.Turn;
            ann.Do(CommandKind.EndTurn);
            ben.Do(CommandKind.EndTurn);
            t.Settle();
            Assert.That(t.Host.St.Combat.Turn, Is.EqualTo(turn));

            // Ben takes the turn back while Cas, the last one, ends: both are on the way at once
            if (takeBackFirst) { ben.Do(CommandKind.TakeBackTurn); cas.Do(CommandKind.EndTurn); }
            else { cas.Do(CommandKind.EndTurn); ben.Do(CommandKind.TakeBackTurn); }
            t.Settle();

            var c = t.Host.St.Combat;
            if (takeBackFirst)
            {
                Assert.That(c.Turn, Is.EqualTo(turn), "the enemies acted although Ben was playing again");
                Assert.That(c.Heroes[ben.Hero].Done, Is.False);
                Assert.That(c.Heroes[cas.Hero].Done, Is.True);
                Assert.That(ben.Refusals, Is.Empty);
            }
            else
            {
                Assert.That(c.Turn, Is.EqualTo(turn + 1));
                Assert.That(c.Heroes.Values.All(h => !h.Done), Is.True);
                Assert.That(ben.Refusals.Count, Is.EqualTo(1), "a late take-back must be refused");
            }
            t.AssertAgreed("after the race");
        }

        [Test]
        public void AnEndTurnThatArrivesAfterTheTurnHasMovedOn_DoesNotEndTheNextOne()
        {
            var t = InAFight(out var ann, out var ben, out var cas);
            int turn = t.Host.St.Combat.Turn;
            ann.Do(CommandKind.EndTurn);
            ben.Do(CommandKind.EndTurn);
            t.Settle();
            cas.Do(CommandKind.EndTurn);                       // on its way
            t.Host.S.Kick(cas.S.Client);                       // the party stops waiting and moves on first
            Assert.That(t.Host.St.Combat.Turn, Is.EqualTo(turn + 1));
            t.Settle();
            Assert.That(t.Host.St.Combat.Heroes[cas.Hero].Done, Is.False);
            Assert.That(cas.Refusals.Count, Is.EqualTo(1));
            t.AssertAgreed("after the late end of turn");
        }

        [Test]
        public void ADroppedPlayer_IsWaitedForAWhile_ThenNot_AndCanComeBackToTheirHero()
        {
            var t = InAFight(out var ann, out var ben, out var cas);
            int turn = t.Host.St.Combat.Turn;
            var deck = string.Join(",", t.Host.St.Players[cas.Hero].Deck.Select(d => d.Id));
            t.Drop(cas);
            ann.Do(CommandKind.EndTurn);
            ben.Do(CommandKind.EndTurn);
            t.Run(1);
            Assert.That(t.Host.St.Combat.Turn, Is.EqualTo(turn), "no grace given");
            t.Run(2);
            Assert.That(t.Host.St.Combat.Turn, Is.EqualTo(turn + 1), "still waiting for someone who has gone");

            var again = t.Join("p3", "Cas");
            Assert.That(again.St.Players.Has(again.Hero), Is.True);
            Assert.That(string.Join(",", again.St.Players[again.Hero].Deck.Select(d => d.Id)), Is.EqualTo(deck));
            Assert.That(t.Host.S.SeatOf("p3").Away, Is.False);
            t.AssertAgreed("after coming back");
        }

        [Test]
        public void InTheLobby_RemovingSomeoneTakesTheirHeroOut_AndTheyMayPickAgain()
        {
            var t = new Table(9);
            var ben = t.Join("p2", "Ben");
            t.Players[0].Do(CommandKind.PickClass, 0, "warrior");
            ben.Do(CommandKind.PickClass, 0, "mage");
            t.Settle();
            t.Host.S.Kick("p2");
            t.Settle();
            Assert.That(t.Host.St.Players.Has(ben.Hero), Is.False);
            Assert.That(ben.St.Players.Has(ben.Hero), Is.False);
            ben.Do(CommandKind.PickClass, 0, "rogue");
            t.Settle();
            Assert.That(t.Host.St.Players[ben.Hero].Cls, Is.EqualTo("rogue"));
            Assert.That(t.Host.S.SeatOf("p2").Away, Is.False);
            t.AssertAgreed("in the lobby");
        }

        [Test]
        public void APlayer_CannotDoWhatIsNotTheirs()
        {
            var t = InAFight(out var ann, out var ben, out var cas);
            var before = SpireJson.Fingerprint(t.Host.St);
            var card = t.Host.St.Combat.Heroes[ann.Hero].Hand[0].Key;
            ben.S.Submit(new SpireCommand { Kind = CommandKind.PlayCard, Player = ann.Hero, Number = card });
            ben.S.Submit(new SpireCommand { Kind = CommandKind.EndTurn, Player = ann.Hero });
            ben.S.Submit(new SpireCommand { Kind = CommandKind.Dev, Arg = "gold", Player = ben.Hero });
            ben.S.Submit(new SpireCommand { Kind = CommandKind.Advance, Here = new[] { ben.Hero } });
            ben.S.Submit(new SpireCommand { Kind = CommandKind.NewRun });
            ben.Line.Send(null, "{\"Type\":\"cmd\",\"Command\":{\"Kind\":\"999\"}}");
            ben.Line.Send(null, "not a message at all");
            ben.Line.Send(null, new string('[', 100000));
            t.Settle();
            Assert.That(SpireJson.Fingerprint(t.Host.St), Is.EqualTo(before));
            Assert.That(ben.Refusals.Count, Is.EqualTo(5));
            Assert.That(SpireSession.Clean("<size=500>Ben\n"), Is.EqualTo("size=500Ben"), "names are drawn as text: no markup");
        }

        // ------------------------------------------------------------ saving

        [Test]
        public void ARunCopiedThroughText_ContinuesExactlyTheSame()
        {
            var t = new Table(77, 0, 0);
            t.Join("p2", "Ben"); t.Join("p3", "Cas");
            t.Start("shaman", "warlock", "dk");
            var bot = new SpireRng(123);
            SpireState copy = null;
            var seen = new System.Collections.Generic.HashSet<SpirePhase>();
            var said = new System.Collections.Generic.List<SpireCommand>();
            var host = t.Players[0];
            host.S.View = new Echo(said);

            for (int step = 0; step < 6000; step++)
            {
                if (step % 97 == 0)
                {
                    t.Settle();
                    if (copy != null)
                    {
                        foreach (var cmd in said) SpireGame.Apply(copy, SpireJson.Read<SpireCommand>(SpireJson.Write(cmd)));
                        Assert.That(StateText.Of(copy), Is.EqualTo(StateText.Of(host.St)), "a copy taken earlier no longer matches at step " + step);
                        Assert.That(SpireJson.Write(copy), Is.EqualTo(SpireJson.Write(host.St)), "at step " + step);
                    }
                    var text = SpireJson.Write(host.St);
                    copy = SpireJson.Read<SpireState>(text);
                    Assert.That(SpireJson.Write(copy), Is.EqualTo(text), "reading and writing again changes the run");
                    said.Clear();
                }
                t.Step();
                seen.Add(host.St.Phase);
                if (host.St.Phase == SpirePhase.Combat) { if (step % 40 == 0) t.Sandbox("heal"); if (step % 150 == 0) t.Sandbox("weaken"); }
                if (step % 1500 == 700) t.Sandbox(new[] { "shop", "rest", "chest", "event" }[step / 1500 % 4]);
                if (host.St.Phase == SpirePhase.Defeat || host.St.Phase == SpirePhase.Victory) break;
                foreach (var p in t.Players)
                    if (bot.Chance(0.3)) p.Act(bot);
            }
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(4), "too little of the game was seen: " + string.Join(",", seen));
        }

        private sealed class Echo : ISessionView
        {
            private readonly System.Collections.Generic.List<SpireCommand> said;
            internal Echo(System.Collections.Generic.List<SpireCommand> said) { this.said = said; }
            public object Before(SpireCommand command) => null;
            public void After(SpireCommand command, object before, string message) => said.Add(command);
            public void Replaced() { }
            public void SeatsChanged() { }
            public void Notice(string words) { }
            public void Refused(string why) { }
            public void Closed(string why) { }
        }

        [Test]
        public void TheRunUnderWay_IsOnDisk_AndAFinishedOneIsNot()
        {
            var folder = Path.Combine(Path.GetTempPath(), "spire-save-test");
            var was = SpireSaveManager.Folder;
            SpireSaveManager.Folder = folder;
            try
            {
                SpireSaveManager.Delete();
                var session = new SpireSession("p1", "Ann", 3);
                session.Persist = st => SpireSaveManager.Save(st, session.Client);
                session.Submit(new SpireCommand { Kind = CommandKind.PickClass, Player = "p1.1", Name = "Ann", Arg = "monk" });
                Assert.That(SpireSaveManager.Load(), Is.Null, "a lobby is not a run");
                session.Submit(new SpireCommand { Kind = CommandKind.StartRun });
                var save = SpireSaveManager.Load();
                Assert.That(save.Client, Is.EqualTo("p1"));
                Assert.That(SpireJson.Write(save.State), Is.EqualTo(SpireJson.Write(session.State)));
                Assert.That(File.Exists(Path.Combine(folder, "af_spire_run_v6.json")), Is.True);

                session.Submit(new SpireCommand { Kind = CommandKind.Vote, Player = "p1.1", Number = RunRules.Choices(session.State)[0] });
                Assert.That(SpireJson.Write(SpireSaveManager.Load().State), Is.EqualTo(SpireJson.Write(session.State)), "not kept up to date");

                var taken = new SpireSession("p1", "Ann", 999);
                taken.Load(SpireSaveManager.Load().State);
                Assert.That(SpireJson.Write(taken.State), Is.EqualTo(SpireJson.Write(session.State)));

                session.State.Phase = SpirePhase.Victory;
                SpireSaveManager.Save(session.State, "p1");
                Assert.That(SpireSaveManager.Load(), Is.Null);

                File.WriteAllText(Path.Combine(folder, "af_spire_run_v6.json"), "{\"Version\":6,\"State\":{\"Act\":");
                UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("could not be read"));
                Assert.That(SpireSaveManager.Load(), Is.Null, "a damaged file must not stop the game");
            }
            finally
            {
                SpireSaveManager.Delete();
                SpireSaveManager.Folder = was;
            }
        }

        // ------------------------------------------------------------ releases

        [Test]
        public void ADifferentReleaseIsTurnedAway()
        {
            var hub = new InMemoryHub(5);
            var ann = new Player { Line = hub.Host() };
            ann.S = new SpireSession("p1", "Ann", 4) { View = ann, Build = "1.0.1" };
            ann.S.Open(ann.Line);
            var ben = new Player { Line = hub.Join() };
            ben.S = SpireSession.Join(ben.Line, "p2", "Ben", "1.0.0");
            var view = new ClosedWith();
            ben.S.View = view;

            for (double now = 0; now < 2; now += Table.Tick)
            {
                ann.S.Update(now);
                ben.S.Update(now);
            }

            Assert.That(view.Why, Does.Contain("1.0.1").And.Contain("1.0.0"));
            Assert.That(ann.S.Seats.Count, Is.EqualTo(1), "the stranger got a seat");
        }

        private sealed class ClosedWith : ISessionView
        {
            internal string Why;
            public object Before(SpireCommand command) => null;
            public void After(SpireCommand command, object before, string message) { }
            public void Replaced() { }
            public void SeatsChanged() { }
            public void Notice(string words) { }
            public void Refused(string why) { }
            public void Closed(string why) => Why = why;
        }

        // ------------------------------------------------------------ a real socket

        [Test]
        public void OverARealLoopbackSocket_TwoPlayersAgree()
        {
            const ushort port = 47213;
            var ann = new Player { Line = LocalLoopbackTransport.Host(port) };
            ann.S = new SpireSession("p1", "Ann", 21) { View = ann };
            ann.S.Open(ann.Line);
            var ben = new Player { Line = LocalLoopbackTransport.Join(ann.Line.Code) };
            ben.S = SpireSession.Join(ben.Line, "p2", "Ben");
            ben.S.View = ben;

            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Until(Func<bool> done, string what)
            {
                for (var from = clock.Elapsed; !done();)
                {
                    ann.S.Update(clock.Elapsed.TotalSeconds);
                    ben.S.Update(clock.Elapsed.TotalSeconds);
                    Assert.That((clock.Elapsed - from).TotalSeconds, Is.LessThan(10), "timed out: " + what);
                    Thread.Sleep(2);
                }
            }
            try
            {
                Until(() => !ben.S.Joining, "joining");
                ann.Do(CommandKind.PickClass, 0, "warrior");
                ben.Do(CommandKind.PickClass, 0, "spellblade");
                Until(() => ben.St.Players.Count == 2 && ann.St.Players.Count == 2, "picking");
                ann.S.Submit(new SpireCommand { Kind = CommandKind.StartRun });
                Until(() => ben.St.Phase == SpirePhase.Map, "starting");
                ann.Do(CommandKind.Vote, RunRules.Choices(ann.St)[0]);
                ben.Do(CommandKind.Vote, RunRules.Choices(ben.St)[0]);
                Until(() => ben.St.Phase != SpirePhase.Map && ann.St.Phase != SpirePhase.Map, "voting");
                var bot = new SpireRng(8);
                for (int i = 0; i < 60 && ann.St.Phase == SpirePhase.Combat; i++)
                {
                    ann.Act(bot);
                    ben.Act(bot);
                    var until = clock.Elapsed.TotalSeconds + 0.03;
                    Until(() => clock.Elapsed.TotalSeconds > until, "a moment");
                }
                Until(() => SpireJson.Fingerprint(ann.St) == SpireJson.Fingerprint(ben.St), "agreeing");
                Assert.That(ben.S.Resyncs, Is.Zero);
                Assert.That(ben.Applied, Is.GreaterThan(5));

                // a run far bigger than one packet arrives whole
                foreach (var card in SpireCatalog.Cards.All.Where(c => c.Face.Cls == "warrior"))
                    ann.S.Submit(new SpireCommand { Kind = CommandKind.Dev, Arg = "card", Target = card.Face.Id, Player = ann.Hero });
                Until(() => SpireJson.Fingerprint(ann.St) == SpireJson.Fingerprint(ben.St), "a long run of cards");

                ben.S.Close();
                Until(() => !ann.S.Seats[1].Connected, "noticing that Ben left");
            }
            finally
            {
                ben.S.Close();
                ann.S.Close();
            }
        }
    }
}
