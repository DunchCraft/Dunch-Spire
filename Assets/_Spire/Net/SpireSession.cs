using System;
using System.Collections.Generic;
using System.Linq;
using Spire.Engine;

namespace Spire.Net
{
    /// <summary>One player's machine in the room.</summary>
    public sealed class Seat
    {
        public string Client, Name;
        public int Order;              // when they arrived
        public bool Connected, Away, Host;
    }

    internal sealed class Packet
    {
        public string Type;            // hello, welcome, cmd, state, seats, kick, removed, here, sync, no, bye
        public string Client, Name, Text, Print, Stamp, Build;
        public int Version, Seq;
        public SpireCommand Command;
        public List<Seat> Seats;
        public SpireState State;
    }

    /// <summary>What a screen is told. Before and After surround every command, on the host and on everyone else alike.</summary>
    public interface ISessionView
    {
        object Before(SpireCommand command);
        void After(SpireCommand command, object before, string message);
        /// <summary>A whole new copy of the run: joined, taken up from disk, or put right.</summary>
        void Replaced();
        void SeatsChanged();
        void Notice(string words);
        void Refused(string why);
        void Closed(string why);
    }

    /// <summary>
    /// A run and everyone playing it. The host's copy is the true one: players send commands to it, it applies them and
    /// passes them on, and every other copy applies the same ones in the same order. The same seed and commands give the
    /// same run, so only commands cross the line; a fingerprint after each catches a copy that has drifted, which is then
    /// sent the whole run again. With no line at all this is simply a game on one screen.
    /// </summary>
    public sealed class SpireSession
    {
        public const int Protocol = 1;
        public const int NameLength = 24;

        public ISessionView View;
        /// <summary>Called on the host after anything that changes the run.</summary>
        public Action<SpireState> Persist;
        /// <summary>Seconds a player who has dropped is still waited for (the web game's figure).</summary>
        public double AwayAfter = 25;
        /// <summary>The game's release number. Only copies of the same release share a room: their rules may differ.</summary>
        public string Build = "";

        public SpireState State { get; private set; }
        public string Client { get; private set; }
        public string Name { get; set; }
        public bool IsHost { get; private set; } = true;
        /// <summary>True until the host has sent the run.</summary>
        public bool Joining { get; private set; }
        /// <summary>A guest whose host is gone, until there is one again. Nothing sent meanwhile would arrive.</summary>
        public bool HostLost { get; private set; }
        public bool Online => line != null;
        public string Code => line?.Code;
        public IReadOnlyList<Seat> Seats => seats;
        /// <summary>How many commands this run has seen; the same number means the same run on every machine.</summary>
        public int Sequence => seq;
        /// <summary>How often this copy had to ask for the whole run again. It should stay 0.</summary>
        public int Resyncs { get; private set; }

        private ISpireTransport line;
        private List<Seat> seats = new List<Seat>();
        private readonly Dictionary<string, string> peers = new Dictionary<string, string>();  // line -> client
        private readonly Dictionary<string, double> lostAt = new Dictionary<string, double>(); // client -> when
        private int seq;
        private double clock;
        private bool stale, syncing;

        public SpireSession(string client, string name, uint seed)
        {
            Client = client;
            Name = Clean(name);
            State = SpireGame.NewLobby(seed);
            seats.Add(new Seat { Client = client, Name = Name, Order = 1, Connected = true, Host = true });
        }

        /// <summary>A player joining someone else's room.</summary>
        public static SpireSession Join(ISpireTransport transport, string client, string name, string build = "")
        {
            var session = new SpireSession(client, name, 1) { IsHost = false, Joining = true, Build = build };
            session.seats.Clear();
            session.Attach(transport);
            return session;
        }

        /// <summary>Opens what is on this screen to others.</summary>
        public void Open(ISpireTransport transport)
        {
            if (line != null || !IsHost) throw new InvalidOperationException("This session already has a room.");
            Attach(transport);
        }

        private void Attach(ISpireTransport transport)
        {
            line = transport;
            line.Connected += OnConnected;
            line.PeerLeft += OnPeerLeft;
            line.Received += OnReceived;
            line.HostChanged += OnHostChanged;
            line.Closed += OnClosed;
        }

        /// <summary>Leaves the room. The task is done once the others have been told.</summary>
        public System.Threading.Tasks.Task Close()
        {
            var old = line;
            if (old == null) return System.Threading.Tasks.Task.CompletedTask;
            Detach();
            old.Close();
            return old.Closing;
        }

        private void Detach()
        {
            line.Connected -= OnConnected;
            line.PeerLeft -= OnPeerLeft;
            line.Received -= OnReceived;
            line.HostChanged -= OnHostChanged;
            line.Closed -= OnClosed;
            line = null;
            HostLost = false;
        }

        // ------------------------------------------------------------ who is here

        /// <summary>The client whose hero this is: hero ids are "client.number".</summary>
        public static string Owner(string hero)
        {
            int dot = hero?.LastIndexOf('.') ?? -1;
            return dot < 0 ? null : hero.Substring(0, dot);
        }

        public Seat SeatOf(string client) => seats.Find(s => s.Client == client);
        public Seat Mine => SeatOf(Client);
        public bool Present(string client) => SeatOf(client) is Seat s && !s.Away;
        public string[] PresentHeroes() => State.Players.Keys.Where(id => Present(Owner(id))).ToArray();

        /// <summary>A name safe to draw: no markup, not too long.</summary>
        public static string Clean(string name)
        {
            var kept = new string((name ?? "").Where(c => c != '<' && c != '>' && !char.IsControl(c)).ToArray()).Trim();
            return kept.Length > NameLength ? kept.Substring(0, NameLength) : kept;
        }

        // ------------------------------------------------------------ doing things

        /// <summary>
        /// Something this player does. On the host it happens now, and the answer says whether it did. Elsewhere it is sent
        /// to the host and true only means it is on its way; the view hears of it when it happens.
        /// </summary>
        public bool Submit(SpireCommand command)
        {
            if (IsHost)
            {
                if (!Run(command, Mine, out _)) return false;
                Step();
                return true;
            }
            if (line == null || Joining || HostLost) return false;
            Send(null, new Packet { Type = "cmd", Command = command, Stamp = Stamp() });
            return true;
        }

        /// <summary>Stops waiting for someone who is stuck or gone. In the lobby their heroes leave too.</summary>
        public void Kick(string client)
        {
            if (IsHost) Remove(client, Mine);
            else if (line != null) Send(null, new Packet { Type = "kick", Client = client });
        }

        /// <summary>This player is at their screen after all.</summary>
        public void Here()
        {
            if (IsHost) Welcome(Mine);
            else if (line != null && !Joining) Send(null, new Packet { Type = "here" });
        }

        /// <summary>The host swaps in another run: one from disk, or a fresh lobby.</summary>
        public void Load(SpireState state)
        {
            if (!IsHost) return;
            State = state;
            seq++;
            if (line != null) Broadcast(Snapshot("state"));
            Persist?.Invoke(State);
            stale = true;
            View?.Replaced();
        }

        public void Update(double now)
        {
            clock = now;
            line?.Update(now);
            if (!IsHost) return;
            bool changed = false;
            foreach (var seat in seats)
                if (!seat.Connected && !seat.Away && lostAt.TryGetValue(seat.Client, out var since) && clock - since >= AwayAfter)
                {
                    seat.Away = true;
                    changed = true;
                }
            if (changed) { SendSeats(); stale = true; }
            Step();
        }

        /// <summary>The shared step forward, once everyone who is here is ready. At most one at a time.</summary>
        private void Step()
        {
            if (!IsHost || !stale) return;
            stale = false;
            var here = PresentHeroes();
            if (here.Length > 0) Apply(new SpireCommand { Kind = CommandKind.Advance, Here = here }); // refuses, changing nothing, until then
        }

        private bool Apply(SpireCommand command)
        {
            var before = View?.Before(command);
            if (!SpireGame.Apply(State, command, out var message)) return false;
            seq++;
            if (line != null) Broadcast(new Packet { Type = "cmd", Seq = seq, Command = command, Print = SpireJson.Fingerprint(State) });
            Persist?.Invoke(State);
            stale = true;
            View?.After(command, before, message);
            return true;
        }

        /// <summary>The host: a command from one of the seats.</summary>
        private bool Run(SpireCommand command, Seat from, out string why)
        {
            why = Objection(command, from);
            if (why != null) return false;
            if (command.Kind == CommandKind.StartRun) command.Here = PresentHeroes(); // heroes whose players have gone are left behind
            if (command.Kind == CommandKind.PickClass) command.Name = Clean(command.Name);
            Welcome(from);
            return Apply(command);
        }

        private string Objection(SpireCommand command, Seat from)
        {
            if (command == null || from == null) return "Nothing to do.";
            var kind = command.Kind;
            if (kind == CommandKind.Advance) return "The party moves by itself.";
            if (kind == CommandKind.NewRun || kind == CommandKind.GoWithVotes || kind == CommandKind.Dev)
                return from.Host ? null : "Only the host can do that.";
            if (command.Player != null && Owner(command.Player) != from.Client) return "That is someone else's hero.";
            if (kind == CommandKind.LeaveLobby) return Owner(command.Target) == from.Client ? null : "That is someone else's hero.";
            if (kind == CommandKind.StartRun) return null;
            if (command.Player == null) return "No hero named.";
            if (kind == CommandKind.PlayCard || kind == CommandKind.UsePotion || kind == CommandKind.ChooseCurse || kind == CommandKind.FinishScry)
            {
                if (State.Combat == null || !State.Combat.Heroes.Has(command.Player)) return "You are not in this fight.";
                if (kind == CommandKind.FinishScry) command.Numbers = command.Numbers ?? new int[0];
            }
            return null;
        }

        /// <summary>Anything a player does shows they are there.</summary>
        private void Welcome(Seat seat)
        {
            if (seat == null || !seat.Away) return;
            seat.Away = false;
            stale = true;
            SendSeats();
        }

        private void Remove(string client, Seat by)
        {
            var seat = SeatOf(client);
            if (seat == null || by == null || seat == by) return;
            if (State.Phase == SpirePhase.Lobby)
                foreach (var hero in State.Players.Keys)
                    if (Owner(hero) == client) Apply(new SpireCommand { Kind = CommandKind.LeaveLobby, Target = hero });
            seat.Away = true;
            stale = true;
            if (seat.Client == Client) View?.Notice($"{by.Name} marked you as away. Do anything to come back.");
            else foreach (var pair in peers.Where(p => p.Value == client).ToList()) Send(pair.Key, new Packet { Type = "removed", Name = by.Name });
            SendSeats();
            Step();
        }

        /// <summary>Which room and turn a command was meant for, so a late one cannot act in the next.</summary>
        private string Stamp() => $"{State.Phase}|{State.Act}|{State.Pos?.Row}|{State.Combat?.Turn}";

        private static bool Timed(CommandKind k) =>
            k == CommandKind.PlayCard || k == CommandKind.EndTurn || k == CommandKind.TakeBackTurn || k == CommandKind.ChooseCurse || k == CommandKind.FinishScry ||
            k == CommandKind.UsePotion || k == CommandKind.Vote || k == CommandKind.GoWithVotes || k == CommandKind.Room;

        // ------------------------------------------------------------ the line

        private void Send(string peer, Packet packet) => line?.Send(peer, SpireJson.Write(packet));
        private void Broadcast(Packet packet)
        {
            var text = SpireJson.Write(packet);
            foreach (var peer in peers.Keys.ToList()) line?.Send(peer, text); // only those who have said hello
        }

        private Packet Snapshot(string type) => new Packet { Type = type, Seq = seq, State = State, Seats = seats };

        private void SendSeats()
        {
            if (line != null && IsHost) Broadcast(new Packet { Type = "seats", Seats = seats });
            View?.SeatsChanged();
        }

        private void OnConnected()
        {
            if (!IsHost) Send(null, new Packet { Type = "hello", Version = Protocol, Build = Build, Client = Client, Name = Name });
        }

        private void OnReceived(string peer, string text)
        {
            Packet packet;
            try { packet = SpireJson.Read<Packet>(text); }
            catch (Exception) { return; } // nonsense on the line is dropped
            if (packet?.Type == null) return;

            if (!IsHost) { FromHost(packet); return; }
            if (packet.Type == "hello") { Hello(peer, packet); return; }
            if (!peers.TryGetValue(peer, out var client) || !(SeatOf(client) is Seat from)) return;
            switch (packet.Type)
            {
                case "cmd":
                    if (packet.Command == null) return;
                    if (Timed(packet.Command.Kind) && packet.Stamp != Stamp()) Send(peer, new Packet { Type = "no", Text = "Too late: the party has moved on." });
                    else if (Run(packet.Command, from, out var why)) Step();
                    else Send(peer, new Packet { Type = "no", Text = why });
                    break;
                case "kick": Remove(packet.Client, from); break;
                case "here": Welcome(from); Step(); break;
                case "sync": Send(peer, Snapshot("state")); break;
            }
        }

        private void Hello(string peer, Packet packet)
        {
            if (packet.Version != Protocol || (packet.Build ?? "") != Build)
            {
                var versions = Build.Length > 0 ? $" The host has {Build} and you have {(string.IsNullOrEmpty(packet.Build) ? "an older one" : packet.Build)}." : "";
                Send(peer, new Packet { Type = "bye", Text = $"Your game is a different version from the host's.{versions} Update both in Nwah Launcher." });
                return;
            }
            var client = new string((packet.Client ?? "").Where(c => char.IsLetterOrDigit(c) || c == '-').Take(16).ToArray());
            if (client.Length == 0) return;
            if (client == Client) // a second copy on the host's own machine
            {
                int n = 2;
                while (SeatOf(client + "-" + n) != null) n++;
                client += "-" + n;
            }

            // the newest line for a player wins: the old one is of a game that has closed, and not yet been noticed
            foreach (var old in peers.Where(p => p.Value == client && p.Key != peer).Select(p => p.Key).ToList())
            {
                Send(old, new Packet { Type = "bye", Text = "You joined again from somewhere else." });
                peers.Remove(old);
            }
            var seat = SeatOf(client);
            bool back = seat != null;
            if (seat == null) seats.Add(seat = new Seat { Client = client, Order = seats.Count == 0 ? 1 : seats.Max(s => s.Order) + 1 });
            seat.Name = Clean(packet.Name);
            seat.Connected = true;
            seat.Away = false;
            lostAt.Remove(client);
            peers[peer] = client;

            var welcome = Snapshot("welcome");
            welcome.Client = client;
            Send(peer, welcome);
            stale = true;
            SendSeats();
            View?.Notice($"{Called(seat)} {(back ? "is back" : "joined")}.");
        }

        public static string Called(Seat seat) => string.IsNullOrEmpty(seat.Name) ? "Player " + seat.Order : seat.Name;

        private void OnPeerLeft(string peer)
        {
            if (!IsHost || !peers.TryGetValue(peer, out var client)) return;
            peers.Remove(peer);
            if (peers.ContainsValue(client) || !(SeatOf(client) is Seat seat)) return;
            seat.Connected = false;
            lostAt[client] = clock;
            SendSeats();
            View?.Notice($"{Called(seat)} lost the connection.");
        }

        private void FromHost(Packet packet)
        {
            switch (packet.Type)
            {
                case "welcome":
                case "state":
                    if (packet.State == null) return;
                    if (packet.Type == "welcome") Client = packet.Client;
                    State = packet.State;
                    seq = packet.Seq;
                    seats = packet.Seats ?? seats;
                    Joining = syncing = HostLost = false;
                    View?.Replaced();
                    break;
                case "cmd":
                    if (Joining || syncing || packet.Command == null) return;
                    if (packet.Seq != seq + 1) { Resync(); return; }
                    var before = View?.Before(packet.Command);
                    bool done = SpireGame.Apply(State, packet.Command, out var message);
                    seq = packet.Seq;
                    if (!done || SpireJson.Fingerprint(State) != packet.Print) { Resync(); return; }
                    View?.After(packet.Command, before, message);
                    break;
                case "seats": if (packet.Seats != null) { seats = packet.Seats; View?.SeatsChanged(); } break;
                case "removed": View?.Notice($"{packet.Name} marked you as away. Do anything to come back."); break;
                case "no": View?.Refused(packet.Text); break;
                case "bye": var why = packet.Text; Close(); View?.Closed(why); break;
            }
        }

        private void Resync()
        {
            syncing = true;
            Resyncs++;
            Send(null, new Packet { Type = "sync" });
        }

        private void OnHostChanged(bool mine)
        {
            syncing = false;
            HostLost = !mine;
            if (!mine) return;   // HostLost says it for as long as it lasts
            IsHost = true;
            Joining = false;
            peers.Clear();
            foreach (var seat in seats)
            {
                bool self = seat.Client == Client;
                if (self) { seat.Connected = true; seat.Away = false; }
                else if (seat.Connected) { seat.Connected = false; lostAt[seat.Client] = clock; } // back as soon as they reconnect
                seat.Host = self;
            }
            stale = true;
            Persist?.Invoke(State);
            View?.Notice("The host left. You are the host now.");
            View?.SeatsChanged();
        }

        private void OnClosed(string why)
        {
            if (line != null) Detach();
            View?.Closed(why);
        }
    }
}
