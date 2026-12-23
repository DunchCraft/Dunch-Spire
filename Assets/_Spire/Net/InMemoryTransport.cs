using System;
using System.Collections.Generic;
using Spire.Engine;

namespace Spire.Net
{
    /// <summary>
    /// A room inside one process, for tests: messages take a random time (never overtaking one another on the same
    /// line), players can be cut off, and when the host is cut off the one who has been there longest takes over.
    /// </summary>
    public sealed class InMemoryHub
    {
        public double MinDelay, MaxDelay;
        /// <summary>How long it takes to name a new host: a real service takes a while after a crash.</summary>
        public double HandoverDelay;
        private readonly SpireRng dice;
        private readonly List<InMemoryTransport> ends = new List<InMemoryTransport>(); // in the order they arrived
        private double now;
        private long order;
        private int named;

        public InMemoryHub(uint seed = 1) { dice = new SpireRng(seed); }

        public InMemoryTransport Host()
        {
            var end = Add();
            end.IsHost = true;
            return end;
        }

        public InMemoryTransport Join()
        {
            var end = Add();
            Later(end, end, () => end.RaiseConnected());
            return end;
        }

        private InMemoryTransport Add()
        {
            var end = new InMemoryTransport(this, "m" + ++named);
            ends.Add(end);
            return end;
        }

        private InMemoryTransport TheHost => ends.Find(e => e.IsHost && !e.Gone);

        internal void Later(InMemoryTransport from, InMemoryTransport to, Action what, double after = 0)
        {
            double at = now + after + MinDelay + dice.NextDouble() * Math.Max(0, MaxDelay - MinDelay);
            to.LastFrom.TryGetValue(from.Peer, out double last);
            at = Math.Max(at, last);
            to.LastFrom[from.Peer] = at;
            to.Inbox.Add((at, ++order, from, what));
        }

        internal void Send(InMemoryTransport from, string peer, string message)
        {
            if (from.Gone) return;
            var to = from.IsHost ? ends.Find(e => e.Peer == peer) : TheHost;
            if (to == null || to.Gone) return;
            Later(from, to, () => to.RaiseReceived(from.Peer, message));
        }

        internal void Broadcast(InMemoryTransport from, string message)
        {
            foreach (var to in ends)
                if (to != from && !to.Gone) Send(from, to.Peer, message);
        }

        internal void Advance(double time) { now = Math.Max(now, time); }

        /// <summary>The line is cut: the game closed, crashed or lost its network.</summary>
        public void Drop(InMemoryTransport end)
        {
            if (end.Gone) return;
            bool wasHost = end.IsHost;
            end.Gone = true;
            end.IsHost = false;
            end.Inbox.Clear();
            ends.Remove(end);
            if (!wasHost)
            {
                var host = TheHost;
                if (host != null) Later(end, host, () => host.RaisePeerLeft(end.Peer));
                return;
            }
            if (ends.Count == 0) return;
            var next = ends[0];
            next.IsHost = true;
            if (HandoverDelay > 0) Later(end, next, () => next.RaiseHostChanged(false));
            Later(end, next, () => next.RaiseHostChanged(true), HandoverDelay);
            foreach (var other in ends)
            {
                if (other == next) continue;
                var client = other;
                Later(end, client, () => client.RaiseHostChanged(false));
                Later(end, client, () => client.RaiseConnected(), HandoverDelay);
            }
        }
    }

    public sealed class InMemoryTransport : ISpireTransport
    {
        private readonly InMemoryHub hub;
        internal readonly string Peer;
        internal bool IsHost, Gone;
        internal readonly List<(double At, long Order, InMemoryTransport From, Action What)> Inbox = new List<(double, long, InMemoryTransport, Action)>();
        internal readonly Dictionary<string, double> LastFrom = new Dictionary<string, double>();

        internal InMemoryTransport(InMemoryHub hub, string peer) { this.hub = hub; Peer = peer; }

        public string Code => "MEMORY";
        public event Action Connected;
        public event Action<string> PeerLeft;
        public event Action<string, string> Received;
        public event Action<bool> HostChanged;
        public event Action<string> Closed;

        /// <summary>Messages still on their way to this end.</summary>
        public int Waiting => Inbox.Count;

        internal void RaiseConnected() => Connected?.Invoke();
        internal void RaisePeerLeft(string peer) => PeerLeft?.Invoke(peer);
        internal void RaiseReceived(string peer, string message) => Received?.Invoke(peer, message);
        internal void RaiseHostChanged(bool mine) => HostChanged?.Invoke(mine);

        public void Send(string peer, string message) => hub.Send(this, peer, message);
        public void Broadcast(string message) => hub.Broadcast(this, message);

        public void Update(double now)
        {
            hub.Advance(now);
            while (!Gone)
            {
                int next = -1;
                for (int i = 0; i < Inbox.Count; i++)
                    if (Inbox[i].At <= now && (next < 0 || Inbox[i].At < Inbox[next].At || (Inbox[i].At == Inbox[next].At && Inbox[i].Order < Inbox[next].Order))) next = i;
                if (next < 0) break;
                var item = Inbox[next];
                Inbox.RemoveAt(next);
                item.What();
            }
        }

        public System.Threading.Tasks.Task Closing => System.Threading.Tasks.Task.CompletedTask;

        public void Close()
        {
            if (Gone) return;
            hub.Drop(this);
            Closed?.Invoke("You left the room.");
        }
    }
}
