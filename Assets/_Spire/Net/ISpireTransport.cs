using System;
using System.Threading.Tasks;

namespace Spire.Net
{
    /// <summary>
    /// The line between a host and the other players. It carries whole messages, in order, and says who came, who went
    /// and who is in charge. Everything it raises is raised from inside Update.
    /// </summary>
    public interface ISpireTransport
    {
        /// <summary>What another player types to join.</summary>
        string Code { get; }

        event Action Connected;                // a player who joined: there is a line to the host (again, after it moved)
        event Action<string> PeerLeft;         // the host: a line is gone
        event Action<string, string> Received; // (who, message); "who" matters only to the host
        event Action<bool> HostChanged;        // the host is gone; true: this side must take over
        event Action<string> Closed;           // the room is over for this side: why

        /// <summary>The host names a peer; a player who joined always sends to the host.</summary>
        void Send(string peer, string message);
        void Broadcast(string message);
        void Update(double now);
        void Close();
        /// <summary>Done once the others (or the service) have been told that Close happened.</summary>
        Task Closing { get; }
    }
}
