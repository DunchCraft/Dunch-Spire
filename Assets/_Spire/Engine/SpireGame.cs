using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Data;

namespace Spire.Engine
{
    public enum CommandKind
    {
        PickClass,   // Arg: class id, Name: player name
        LeaveLobby,  // Target: the player removed from the lobby
        StartRun, NewRun,
        Vote,        // Number: map node, or -1 for the boss
        GoWithVotes, // the leader stops waiting for the rest
        PlayCard,    // Number: card key, Target: "e:uid" or "h:id"
        EndTurn, TakeBackTurn,
        ChooseCurse, // Number: 0 or 1
        FinishScry,  // Numbers: keys of the cards to discard
        UsePotion,   // Number: belt slot
        Room,        // Arg: card, relic, heal, upgrade, opt, buy-card, buy-relic, buy-pot, remove or done; Target: its argument
        Advance,     // Here: the players at their screens
        Dev          // the host's sandbox. Arg: what (see SpireDev), Target: which, Player: for whom
    }

    /// <summary>One thing a player (or the table) did. A seed and a list of these is a whole run.</summary>
    public sealed class SpireCommand
    {
        public CommandKind Kind;
        public string Player, Name, Arg, Target;
        public int Number;
        public int[] Numbers;
        public string[] Here;
    }

    /// <summary>The one way in to the rules: every change to a run goes through Apply.</summary>
    public static class SpireGame
    {
        public static SpireState NewLobby(uint seed) => new SpireState(seed);

        /// <summary>Returns false when the command did nothing. message carries a room's answer to the player.</summary>
        public static bool Apply(SpireState st, SpireCommand cmd, out string message)
        {
            message = null;
            bool changed = Run(st, cmd, ref message);
            st.Normalize();
            return changed;
        }

        public static bool Apply(SpireState st, SpireCommand cmd) => Apply(st, cmd, out _);

        private static bool Run(SpireState st, SpireCommand cmd, ref string message)
        {
            var hero = st.Combat != null && cmd.Player != null ? st.Combat.Heroes[cmd.Player] : null;
            switch (cmd.Kind)
            {
                case CommandKind.PickClass: return PickClass(st, cmd.Player, cmd.Name, cmd.Arg);
                case CommandKind.LeaveLobby:
                    if (st.Phase != SpirePhase.Lobby || !st.Players.Has(cmd.Target)) return false;
                    st.Players.Remove(cmd.Target); return true;
                case CommandKind.StartRun: return RunRules.StartRun(st, cmd.Here);
                case CommandKind.NewRun: BackToLobby(st); return true;
                case CommandKind.Vote:
                    if (st.Phase != SpirePhase.Map || !st.Players.Has(cmd.Player) || st.Players[cmd.Player].Waiting) return false;
                    st.Votes[cmd.Player] = cmd.Number; return true;
                case CommandKind.GoWithVotes:
                    if (st.Phase != SpirePhase.Map || st.Votes.Count == 0) return false;
                    st.ForceVote = true; return true;
                case CommandKind.PlayCard: return CombatRules.PlayCard(st, cmd.Player, cmd.Number, cmd.Target);
                case CommandKind.EndTurn:
                    if (hero == null || hero.Done) return false;
                    if (st.Combat.CurseChoice != null) hero.Curse ??= st.Combat.CurseChoice[0];
                    hero.Done = true; return true;
                case CommandKind.TakeBackTurn: // only while someone else is still playing: the enemies act as soon as everyone has ended
                    if (hero == null || !hero.Done || hero.Hp <= 0) return false;
                    hero.Done = false; return true;
                case CommandKind.ChooseCurse:
                    if (hero == null || st.Combat.CurseChoice == null || hero.Curse != null || cmd.Number < 0 || cmd.Number >= st.Combat.CurseChoice.Length) return false;
                    hero.Curse = st.Combat.CurseChoice[cmd.Number]; return true;
                case CommandKind.FinishScry: return CombatRules.ScryDone(st, cmd.Player, cmd.Numbers);
                case CommandKind.UsePotion: return CombatRules.UsePotion(st, cmd.Player, cmd.Number);
                case CommandKind.Room: message = RunRules.RoomAction(st, cmd.Player, cmd.Arg, cmd.Target); return message != null;
                case CommandKind.Advance: return RunRules.Advance(st, cmd.Here);
                case CommandKind.Dev: return SpireDev.Run(st, cmd);
                default: throw new ArgumentOutOfRangeException(nameof(cmd), cmd.Kind, "Unknown command.");
            }
        }

        private static bool PickClass(SpireState st, string id, string name, string cls)
        {
            if (!SpireCatalog.Classes.Has(cls)) return false;
            if (st.Phase == SpirePhase.Lobby) { st.Players[id] = new PlayerRun { Name = name, Cls = cls }; return true; }
            if (st.Players.Has(id) && st.Players[id].Deck.Count > 0) return false;
            // joining mid-run: no part in the current room, in from the next one
            var p = RunRules.NewPlayer(name, cls, st.Act); p.Waiting = st.Phase != SpirePhase.Map;
            st.Players[id] = p; return true;
        }

        private static void BackToLobby(SpireState st)
        {
            var players = new OrderedMap<PlayerRun>();
            foreach (var id in st.Players.Keys) players[id] = new PlayerRun { Name = st.Players[id].Name, Cls = st.Players[id].Cls };
            st.Players = players; st.Phase = SpirePhase.Lobby; st.Combat = null; st.Map = null; st.Pos = null; st.Act = 1;
            st.Trail.Clear(); st.Bosses.Clear(); st.Votes.Clear(); st.Done.Clear(); st.Offers.Clear(); st.SeenElites.Clear(); st.SeenEvents.Clear();
            st.EventId = null; st.NextAct = false; st.ForceVote = false; st.LastFightKind = null;
        }
    }
}
