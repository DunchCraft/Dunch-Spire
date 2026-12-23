using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Spire.Data;
using Spire.Engine;

namespace Spire.Tests
{
    /// <summary>Runs the commands recorded by Tools/ExtractSpireData/golden.mjs on the C# engine.</summary>
    internal sealed class GoldenScenario
    {
        internal readonly string Name;
        internal readonly uint Seed;
        internal readonly (string command, bool ok, string print)[] Steps;

        private GoldenScenario(string name, uint seed, (string, bool, string)[] steps) { Name = name; Seed = seed; Steps = steps; }

        internal static string Fixture(string file, [CallerFilePath] string here = null) => Path.Combine(Path.GetDirectoryName(here), "Fixtures", file);

        internal static List<GoldenScenario> Load(string file)
        {
            var l = new List<GoldenScenario>(); string name = null; uint seed = 0; var steps = new List<(string, bool, string)>();
            void Close() { if (name != null) l.Add(new GoldenScenario(name, seed, steps.ToArray())); steps.Clear(); }
            foreach (var raw in File.ReadLines(Fixture(file)))
            {
                var line = raw.TrimEnd('\r');
                if (line.StartsWith("== ", StringComparison.Ordinal)) { Close(); int at = line.LastIndexOf(" seed ", StringComparison.Ordinal); name = line.Substring(3, at - 3); seed = uint.Parse(line.Substring(at + 6)); }
                else if (line.Length > 0) { var b = line.Split('\t'); steps.Add((b[0], b[1] == "1", b[2])); }
            }
            Close();
            return l;
        }

        /// <summary>Null when every step matched the web game, or a description of the first one that did not.</summary>
        internal string Replay(Action<string, SpireState> after = null)
        {
            var st = SpireGame.NewLobby(Seed);
            for (int i = 0; i < Steps.Length; i++)
            {
                var (command, ok, print) = Steps[i]; string text; bool did;
                try { did = Run(st, command, out var said); text = StateText.Of(st) + "\nsaid " + (said ?? "-"); }
                catch (Exception e) { return $"{Name}, step {i} \"{command}\" threw {e}"; }
                if (did != ok) return $"{Name}, step {i} \"{command}\": returned {did}, the web game {ok}";
                if (StateText.Fingerprint(text) != print) return $"{Name}, step {i} \"{command}\": the state differs from the web game\n{text}";
                after?.Invoke(command, st);
            }
            return null;
        }

        private static string[] List(string s) => string.IsNullOrEmpty(s) || s == "-" ? new string[0] : s.Split(',');
        private static DeckCard DeckCardOf(string s) => new DeckCard(s.TrimEnd('+'), s.EndsWith("+", StringComparison.Ordinal));

        internal static bool Run(SpireState st, string text, out string said)
        {
            said = null;
            var a = text.Split(' '); string One(int i) => a.Length > i ? a[i] : null; int Num(int i) => int.Parse(a[i]);
            if (a[0][0] == '!') { st.Normalize(); SetUp(st, a); st.Normalize(); return true; }
            SpireCommand c;
            switch (a[0])
            {
                case "class": c = new SpireCommand { Kind = CommandKind.PickClass, Player = a[1], Name = "Hero " + a[1], Arg = a[2] }; break;
                case "kick": c = new SpireCommand { Kind = CommandKind.LeaveLobby, Target = a[1] }; break;
                case "start": c = new SpireCommand { Kind = CommandKind.StartRun, Here = List(a[1]) }; break;
                case "new": c = new SpireCommand { Kind = CommandKind.NewRun }; break;
                case "vote": c = new SpireCommand { Kind = CommandKind.Vote, Player = a[1], Number = Num(2) }; break;
                case "force": c = new SpireCommand { Kind = CommandKind.GoWithVotes }; break;
                case "play": c = new SpireCommand { Kind = CommandKind.PlayCard, Player = a[1], Number = Num(2), Target = a[3] }; break;
                case "end": c = new SpireCommand { Kind = CommandKind.EndTurn, Player = a[1] }; break;
                case "unend": c = new SpireCommand { Kind = CommandKind.TakeBackTurn, Player = a[1] }; break;
                case "curse": c = new SpireCommand { Kind = CommandKind.ChooseCurse, Player = a[1], Number = Num(2) }; break;
                case "scry": c = new SpireCommand { Kind = CommandKind.FinishScry, Player = a[1], Numbers = List(a[2]).Select(int.Parse).ToArray() }; break;
                case "potion": c = new SpireCommand { Kind = CommandKind.UsePotion, Player = a[1], Number = Num(2) }; break;
                case "room": c = new SpireCommand { Kind = CommandKind.Room, Player = a[1], Arg = a[2], Target = One(3) }; break;
                case "advance": c = new SpireCommand { Kind = CommandKind.Advance, Here = List(a[1]) }; break;
                default: throw new ArgumentException("Unknown command " + text);
            }
            return SpireGame.Apply(st, c, out said);
        }

        /// <summary>Set-ups no button does: they put a test fight together.</summary>
        private static void SetUp(SpireState st, string[] a)
        {
            var p = a.Length > 1 ? st.Players[a[1]] : null; var rest = a.Skip(2).Where(x => x.Length > 0).ToList(); var h = st.Combat?.Heroes[a.Length > 1 ? a[1] : null];
            Unit On() => a[1][0] == 'e' ? st.Combat.Enemies.Find(e => e.TargetKey == a[1]) : (Unit)st.Combat.Heroes[a[1].Substring(2)];
            switch (a[0])
            {
                case "!deck": p.Deck = rest.Select(DeckCardOf).ToList(); break;
                case "!relics": p.Relics = rest; break;
                case "!potions": p.Potions = rest; break;
                case "!hp": p.Hp = int.Parse(a[2]); p.MaxHp = int.Parse(a[3]); break;
                case "!gold": p.Gold = int.Parse(a[2]); break;
                case "!act": st.Act = int.Parse(a[1]); st.Pos = new MapPosition(int.Parse(a[2]), 0); st.Bosses = List(a[3]).ToList(); st.SeenElites = List(a[4]).ToList(); break;
                case "!fight": CombatRules.StartCombat(st, a[1]); break;
                case "!spawn": CombatRules.Spawn(st, st.Combat, a[1], int.Parse(a[2])); break;
                case "!energy": h.Energy = int.Parse(a[2]); break;
                case "!gain": new SpireToolkit(st, a[1]).Gain(a[2], int.Parse(a[3])); break;
                case "!hand": { var d = DeckCardOf(a[2]); h.Hand.Add(new CardInstance(d.Id, ++st.Combat.NextCardKey, d.Upgraded)); break; }
                case "!status": On().Status[a[2]] = int.Parse(a[3]); break;
                case "!armor": On().Armor = int.Parse(a[2]); break;
                case "!life": On().Hp = int.Parse(a[2]); break;
                case "!buff": { var d = SpireCatalog.Card(a[2].Replace("$s", "")); var f = a[2].EndsWith("$s", StringComparison.Ordinal) ? d.Shadow : d.Face; new SpireToolkit(st, a[1]).AddBuff(f.PowerId, a[3] == "+", f.Values(a[3] == "+")); break; }
                case "!stance": new SpireToolkit(st, a[1]).EnterStance(a[2]); break;
                case "!map": foreach (var n in st.Map.Nodes) { n.Type = a[1]; n.Roll = a[1] == "event" ? 0.9 : -1; } break;
                case "!met": st.SeenEvents = List(a[1]).ToList(); break;
                case "!event":
                    st.Phase = SpirePhase.Event; st.EventId = a[1]; st.Offers.Clear(); st.Done.Clear();
                    foreach (var id in RunRules.Heroes(st)) st.Offers[id] = new RoomOffer();
                    break;
                default: throw new ArgumentException("Unknown set-up " + a[0]);
            }
        }
    }
}
