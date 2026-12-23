using System;
using Unity.Networking.Transport;

namespace Spire.Net
{
    /// <summary>Real network traffic that never leaves the computer: two copies of the game side by side, and the tests.</summary>
    public sealed class LocalLoopbackTransport : ISpireTransport
    {
        public const ushort DefaultPort = 7979;
        public const string CodePrefix = "local:";

        private readonly UtpLink link = new UtpLink();
        private readonly bool host;
        private bool closed;

        public string Code { get; }
        public event Action Connected;
        public event Action<string> PeerLeft;
        public event Action<string, string> Received;
#pragma warning disable CS0067 // the host of a loopback room cannot be replaced: its port goes with it
        public event Action<bool> HostChanged;
#pragma warning restore CS0067
        public event Action<string> Closed;

        private LocalLoopbackTransport(bool host, ushort port)
        {
            this.host = host;
            Code = CodePrefix + port;
            var at = NetworkEndpoint.LoopbackIpv4.WithPort(port);
            try { if (host) link.Listen(at); else link.Connect(at); }
            catch { link.Dispose(); throw; }
        }

        public static LocalLoopbackTransport Host(ushort port = DefaultPort) => new LocalLoopbackTransport(true, port);

        /// <summary>code is "local:port".</summary>
        public static LocalLoopbackTransport Join(string code)
        {
            if (code == null || !code.StartsWith(CodePrefix, StringComparison.OrdinalIgnoreCase) || !ushort.TryParse(code.Substring(CodePrefix.Length), out var port))
                throw new ArgumentException("That is not a same-computer room code.");
            return new LocalLoopbackTransport(false, port);
        }

        public void Send(string peer, string message) { if (!closed) link.Send(peer, message); }
        public void Broadcast(string message) { if (!closed) link.Send(null, message); }

        public void Update(double now)
        {
            if (closed) return;
            link.Pump();
            while (!closed && link.TryTake(out var a))
            {
                if (a.Kind == UtpLink.Kind.Data) Received?.Invoke(a.Peer, a.Text);
                else if (a.Kind == UtpLink.Kind.Up) { if (!host) Connected?.Invoke(); }
                else if (host) PeerLeft?.Invoke(a.Peer);
                else
                {
                    closed = true;
                    link.Dispose();
                    Closed?.Invoke("The connection to the host was lost.");
                }
            }
        }

        public System.Threading.Tasks.Task Closing => System.Threading.Tasks.Task.CompletedTask;

        public void Close()
        {
            if (closed) return;
            closed = true;
            link.Dispose();
        }
    }
}
