global using SrLogger = TransportTests.Log;
global using Thread = TransportTests.GameThread;

using System.Net;
using SR2MP.Packets.Utils;

namespace TransportTests
{
    // The production game aliases Thread to Il2CppSystem.Threading.Thread.
    // This adapter substitutes only that game-runtime boundary with a real
    // managed worker; production socket creation/receive/stop code is unchanged.
    internal sealed class GameThread
    {
        private readonly System.Threading.Thread thread;
        internal GameThread(Action action) => thread = new System.Threading.Thread(new ThreadStart(action));
        public bool IsBackground { get => thread.IsBackground; set => thread.IsBackground = value; }
        public bool IsAlive => thread.IsAlive;
        internal void Start() => thread.Start();
    }

    internal static class Log
    {
        private static int errors;
        internal static void LogMessage(string text) { }
        internal static void LogWarning(string text) { }
        internal static void LogError(string text)
        {
            // A broken receive loop can emit the same exception continuously.
            // Keep the first diagnostic without flooding the test runner.
            if (Interlocked.Increment(ref errors) == 1) Console.Error.WriteLine(text);
        }
    }
}

namespace JetBrains.Annotations
{
    [AttributeUsage(AttributeTargets.All)]
    internal sealed class PublicApiAttribute : Attribute { }
}

// Packet splitting/retransmission are not exercised by these raw receive
// transport tests. Fail if a future test accidentally starts depending on them.
namespace SR2MP.Shared.Managers
{
    internal sealed class ReliabilityManager
    {
        internal ReliabilityManager(Action<ArraySegment<byte>, IPEndPoint> send) { }
        internal void Start() { }
        internal void Stop() { }
        internal ushort GetNextSequenceNumber(NetworkChannel channel, byte type, IPEndPoint endpoint) => throw new NotSupportedException();
        internal void TrackPacket(SplitResult result, IPEndPoint endpoint, ushort id, byte type, PacketReliability reliability) => throw new NotSupportedException();
        internal void HandleAck(IPEndPoint endpoint, ushort id, byte type) => throw new NotSupportedException();
        internal bool ShouldProcessOrderedPacket(IPEndPoint endpoint, ushort sequence, byte type, NetworkChannel channel, PacketReliability reliability, Action? action) => throw new NotSupportedException();
        internal int GetPendingPacketCount() => 0;
    }
    internal static class PacketChunkManager
    {
        internal static SplitResult SplitPacket(ReadOnlySpan<byte> data, PacketReliability reliability,
            NetworkChannel channel, ushort sequence, out ushort id) => throw new NotSupportedException();
    }
    internal sealed class SplitResult : IDisposable
    {
        internal int Count => throw new NotSupportedException();
        internal ArraySegment<byte>[] Chunks => throw new NotSupportedException();
        public void Dispose() => throw new NotSupportedException();
    }
}
