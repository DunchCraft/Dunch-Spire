using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;

namespace Spire.Net
{
    /// <summary>
    /// One end of Unity Transport: a host listening or a player connected to it. A message is compressed and cut into
    /// pieces that go down the reliable, ordered pipeline; what does not fit yet waits its turn. What arrives is queued
    /// and handed out by Drain.
    /// </summary>
    internal sealed class UtpLink : IDisposable
    {
        internal enum Kind { Up, Data, Down }

        internal struct Arrival
        {
            public Kind Kind;
            public string Peer, Text;
        }

        private const int Piece = 1000, Largest = 8 * 1024 * 1024;

        private sealed class Line
        {
            public NetworkConnection Connection;
            public string Peer;
            public readonly Queue<byte[]> Out = new Queue<byte[]>();
            public readonly MemoryStream In = new MemoryStream();
        }

        private NetworkDriver driver;
        private NetworkPipeline reliable;
        private readonly List<Line> lines = new List<Line>();
        private readonly Queue<Arrival> arrived = new Queue<Arrival>();
        private bool host;
        private int named;

        public bool Ready { get; private set; }
        public bool Failed { get; private set; }

        private void Create(RelayServerData? relay)
        {
            var settings = new NetworkSettings();
            settings.WithNetworkConfigParameters(disconnectTimeoutMS: 12000, heartbeatTimeoutMS: 1000, sendQueueCapacity: 256, receiveQueueCapacity: 256);
            settings.WithReliableStageParameters(windowSize: 64);
            if (relay.HasValue)
            {
                var data = relay.Value;
                settings.WithRelayParameters(ref data);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            driver = NetworkDriver.Create(new WebSocketNetworkInterface(), settings);
#else
            driver = relay.HasValue && relay.Value.IsWebSocket != 0 ? NetworkDriver.Create(new WebSocketNetworkInterface(), settings) : NetworkDriver.Create(settings);
#endif
            reliable = driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));
        }

        public void Listen(NetworkEndpoint at, RelayServerData? relay = null)
        {
            host = true;
            Create(relay);
            if (driver.Bind(at) != 0 || driver.Listen() != 0) throw new IOException("Could not open the room on the network.");
            Ready = !relay.HasValue; // through a relay: once it has answered
        }

        public void Connect(NetworkEndpoint to, RelayServerData? relay = null)
        {
            host = false;
            Create(relay);
            if (relay.HasValue && driver.Bind(NetworkEndpoint.AnyIpv4) != 0) throw new IOException("Could not reach the network.");
            lines.Add(new Line { Connection = driver.Connect(to), Peer = "host" });
        }

        public void Send(string peer, string message)
        {
            foreach (var line in lines)
                if (!host || peer == null || line.Peer == peer) Queue(line, message);
        }

        private static void Queue(Line line, string message)
        {
            byte[] packed;
            using (var buffer = new MemoryStream())
            {
                using (var zip = new GZipStream(buffer, CompressionLevel.Fastest, true))
                {
                    var bytes = Encoding.UTF8.GetBytes(message);
                    zip.Write(bytes, 0, bytes.Length);
                }
                packed = buffer.ToArray();
            }
            for (int at = 0; at < packed.Length; at += Piece)
            {
                int size = Math.Min(Piece, packed.Length - at);
                var piece = new byte[size + 1];
                piece[0] = (byte)(at + size == packed.Length ? 1 : 0); // the last of its message
                Array.Copy(packed, at, piece, 1, size);
                line.Out.Enqueue(piece);
            }
        }

        private static string Unpack(MemoryStream packed)
        {
            packed.Position = 0;
            using (var zip = new GZipStream(packed, CompressionMode.Decompress, true))
            using (var whole = new MemoryStream())
            {
                var block = new byte[16384];
                for (int n; (n = zip.Read(block, 0, block.Length)) > 0;)
                {
                    whole.Write(block, 0, n);
                    if (whole.Length > Largest) throw new InvalidDataException("A message too large to be one of ours.");
                }
                return Encoding.UTF8.GetString(whole.ToArray());
            }
        }

        /// <summary>Does the network's work: accepts, reads, writes.</summary>
        public void Pump()
        {
            if (!driver.IsCreated) return;
            driver.ScheduleUpdate().Complete();

            if (host && driver.GetRelayConnectionStatus() == RelayConnectionStatus.Established) Ready = true;
            if (driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid) Failed = true;

            if (host)
            {
                NetworkConnection incoming;
                while ((incoming = driver.Accept()) != default)
                    lines.Add(new Line { Connection = incoming, Peer = "c" + ++named });
            }

            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                NetworkEvent.Type type;
                while ((type = driver.PopEventForConnection(line.Connection, out var reader)) != NetworkEvent.Type.Empty)
                {
                    if (type == NetworkEvent.Type.Connect)
                    {
                        Ready = true;
                        arrived.Enqueue(new Arrival { Kind = Kind.Up, Peer = line.Peer });
                    }
                    else if (type == NetworkEvent.Type.Data) Read(line, ref reader);
                    else if (type == NetworkEvent.Type.Disconnect)
                    {
                        arrived.Enqueue(new Arrival { Kind = Kind.Down, Peer = line.Peer });
                        lines.RemoveAt(i--);
                        break;
                    }
                }
            }
            Flush();
        }

        private void Read(Line line, ref DataStreamReader reader)
        {
            if (reader.Length < 2) return;
            bool last = reader.ReadByte() != 0;
            var piece = new NativeArray<byte>(reader.Length - 1, Allocator.Temp);
            reader.ReadBytes(piece);
            var bytes = piece.ToArray();
            line.In.Write(bytes, 0, bytes.Length);
            if (line.In.Length > Largest) { line.In.SetLength(0); return; }
            if (!last) return;
            try { arrived.Enqueue(new Arrival { Kind = Kind.Data, Peer = line.Peer, Text = Unpack(line.In) }); }
            catch (InvalidDataException) { }
            line.In.SetLength(0);
        }

        private void Flush()
        {
            foreach (var line in lines)
            {
                if (driver.GetConnectionState(line.Connection) != NetworkConnection.State.Connected) continue;
                while (line.Out.Count > 0)
                {
                    var piece = line.Out.Peek();
                    if (driver.BeginSend(reliable, line.Connection, out var writer, piece.Length) != 0) break;
                    var native = new NativeArray<byte>(piece, Allocator.Temp);
                    writer.WriteBytes(native);
                    if (driver.EndSend(writer) < 0) break; // the window is full: the rest next time
                    line.Out.Dequeue();
                }
            }
            driver.ScheduleFlushSend(default).Complete();
        }

        public bool TryTake(out Arrival arrival)
        {
            arrival = default;
            if (arrived.Count == 0) return false;
            arrival = arrived.Dequeue();
            return true;
        }

        public void Dispose()
        {
            if (!driver.IsCreated) return;
            foreach (var line in lines) driver.Disconnect(line.Connection);
            driver.ScheduleUpdate().Complete(); // lets the goodbyes leave
            driver.Dispose();
            lines.Clear();
        }
    }
}
