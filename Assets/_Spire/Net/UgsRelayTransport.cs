using System;
using System.Threading.Tasks;
using Unity.Networking.Transport;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Spire.Net
{
    /// <summary>
    /// Online rooms through Unity Gaming Services: an anonymous sign-in, a session with a code to share, and Unity Relay
    /// carrying the traffic, so nobody opens a port. When the host leaves, the service names another player, who gets a
    /// relay of their own; everyone else reconnects to it. Everyone already has the whole run, so nothing is handed over.
    /// </summary>
    public sealed class UgsRelayTransport : ISpireTransport
    {
        public const int MostPlayers = 12;

        /// <summary>The service asks for something to carry between hosts; the run does not need it.</summary>
        private sealed class NothingToCarry : IMigrationDataHandler
        {
            public void Apply(byte[] migrationData) { }
            public byte[] Generate() => new byte[] { 1 };
        }

        /// <summary>The service's hook for starting and stopping the traffic (kept inside, so callers need not know the service).</summary>
        private sealed class Traffic : INetworkHandler
        {
            private readonly UgsRelayTransport line;
            public Traffic(UgsRelayTransport line) { this.line = line; }
            public Task StartAsync(NetworkConfiguration configuration) => line.StartTraffic(configuration);
            public Task StopAsync() => line.StopTraffic();
        }

        private ISession session;
        private UtpLink link;
        private bool hosting, leaving, started, becameHost, lostHost, toldLost;
        public Task Closing { get; private set; } = Task.CompletedTask;
        private string closedWhy;

        public string Code => session?.Code;
        public event Action Connected;
        public event Action<string> PeerLeft;
        public event Action<string, string> Received;
        public event Action<bool> HostChanged;
        public event Action<string> Closed;

        private UgsRelayTransport() { }

        /// <summary>profile keeps two copies on one computer apart (each gets its own anonymous player).</summary>
        private static async Task SignIn(string profile)
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                var options = new InitializationOptions();
                if (!string.IsNullOrEmpty(profile)) options.SetProfile(profile);
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        public static async Task<UgsRelayTransport> HostAsync(string profile = null)
        {
            await SignIn(profile);
            var line = new UgsRelayTransport();
            var options = new SessionOptions { MaxPlayers = MostPlayers, IsPrivate = true }
                .WithNetworkHandler(new Traffic(line)).WithRelayNetwork().WithHostMigration(new NothingToCarry());
            line.Keep(await MultiplayerService.Instance.CreateSessionAsync(options));
            return line;
        }

        public static async Task<UgsRelayTransport> JoinAsync(string code, string profile = null)
        {
            await SignIn(profile);
            var line = new UgsRelayTransport();
            var options = new JoinSessionOptions().WithNetworkHandler(new Traffic(line)).WithHostMigration(new NothingToCarry());
            line.Keep(await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant(), options));
            return line;
        }

        private void Keep(ISession made)
        {
            session = made;
            session.RemovedFromSession += () => closedWhy = "You were removed from the room.";
            session.Deleted += () => closedWhy = "The room has closed.";
        }

        // ------------------------------------------------------------ the service starts and stops the traffic

        private async Task StartTraffic(NetworkConfiguration configuration)
        {
            bool asHost = configuration.Role != NetworkRole.Client;
            var relay = configuration.RelayServerData;
            var next = new UtpLink();
            try
            {
                if (asHost) next.Listen(NetworkEndpoint.AnyIpv4, relay);
                else next.Connect(relay.Endpoint, relay);

                var deadline = Time.realtimeSinceStartupAsDouble + 20;
                while (!next.Ready)
                {
                    next.Pump();
                    if (next.Failed || Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Unity Relay did not answer.");
                    await Task.Yield();
                }
            }
            catch
            {
                next.Dispose();
                throw;
            }
            if (started && asHost && !hosting) becameHost = true;
            toldLost = false;
            hosting = asHost;
            started = true;
            link?.Dispose();
            link = next;
        }

        private Task StopTraffic()
        {
            link?.Dispose();
            link = null;
            if (!leaving && !hosting && started) LoseHost();
            return Task.CompletedTask;
        }

        private void LoseHost()
        {
            if (toldLost) return;
            toldLost = lostHost = true;
        }

        // ------------------------------------------------------------ the line

        public void Send(string peer, string message) => link?.Send(peer, message);
        public void Broadcast(string message) => link?.Send(null, message);

        public void Update(double now)
        {
            if (leaving) return;
            if (closedWhy != null) { var why = closedWhy; Close(); Closed?.Invoke(why); return; }
            if (lostHost) { lostHost = false; HostChanged?.Invoke(false); }
            if (becameHost) { becameHost = false; HostChanged?.Invoke(true); }
            if (link == null) return;
            link.Pump();
            while (link != null && link.TryTake(out var a))
            {
                if (a.Kind == UtpLink.Kind.Data) Received?.Invoke(a.Peer, a.Text);
                else if (a.Kind == UtpLink.Kind.Up) { if (!hosting) Connected?.Invoke(); }
                else if (hosting) PeerLeft?.Invoke(a.Peer);
                else LoseHost();   // the service will say who leads now, and StartAsync follows
            }
        }

        public void Close()
        {
            if (leaving) return;
            leaving = true;
            link?.Dispose();
            link = null;
            if (session != null) Closing = Leave(session);
        }

        private static async Task Leave(ISession old)
        {
            try { await old.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("SPIRE: leaving the room: " + e.Message); }
        }
    }
}
