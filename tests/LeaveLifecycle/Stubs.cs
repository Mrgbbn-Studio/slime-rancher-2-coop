// Minimal game-side boundaries only. The handler and connection registry under
// test are linked directly from the production source files by the project.
global using Main = TestHarness.ModMain;
global using SrLogger = TestHarness.Log;
global using PlayerManager = TestHarness.Players;
global using Object = UnityEngine.Object;
global using static TestHarness.World;

using System.Net;
using SR2MP.Server.Managers;

namespace TestHarness
{
    internal static class ModMain
    {
        internal static ServerStub Server { get; set; } = new();
    }

    internal sealed class ServerStub
    {
        internal ClientManager ClientManager { get; } = new();
        internal int BroadcastCount { get; private set; }
        internal void SendToAll<T>(T packet) => BroadcastCount++;
    }

    internal sealed class Player
    {
        internal string Username { get; init; } = "Test player";
    }

    internal static class Players
    {
        internal static readonly Dictionary<string, Player> Entries = new();
        internal static Player? GetPlayer(string id) => Entries.GetValueOrDefault(id);
        internal static void RemovePlayer(string id) => Entries.Remove(id);
    }

    internal static class World
    {
        internal static readonly Dictionary<string, UnityEngine.Object> PlayerObjects = new();
    }

    internal static class Log
    {
        internal static void LogDebug(string text) { }
        internal static void LogWarning(string text, string? detailed = null) { }
        internal static void LogMessage(string text, string? detailed = null) { }
    }
}

namespace UnityEngine
{
    internal class Object
    {
        internal bool Destroyed { get; private set; }
        public static implicit operator bool(Object? value) => value != null && !value.Destroyed;
        internal static void Destroy(Object value) => value.Destroyed = true;
    }
}

namespace SR2MP.Handlers.Internal
{
    internal abstract class BasePacketHandler<T>
    {
        protected abstract bool Handle(T packet, IPEndPoint? endpoint);
        internal bool Execute(T packet, IPEndPoint? endpoint) => Handle(packet, endpoint);
    }
}

namespace SR2MP.Packets.Utils
{
    internal enum HandlerType { Client, Server }
    internal enum PacketType : byte { PlayerLeave, BroadcastPlayerLeave }
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class PacketHandlerAttribute : Attribute
    {
        internal PacketHandlerAttribute(byte type, HandlerType side) { }
    }
}

namespace SR2MP.Packets.Player
{
    internal struct PlayerLeavePacket
    {
        internal Utils.PacketType Type;
        internal string PlayerId;
    }
}

// These types also allow running the same regressions against the original
// upstream handler through the LeaveHandlerSource MSBuild property.
namespace SR2MP.Packets
{
    internal sealed class ChatMessagePacket
    {
        internal string Username = "";
        internal string Message = "";
        internal string MessageID = "";
        internal int MessageType;
    }
}

namespace SR2MP.Components.UI
{
    internal sealed class MultiplayerUI
    {
        internal static readonly MultiplayerUI Instance = new();
        internal const int SystemMessageDisconnect = 1;
        internal void RegisterSystemMessage(string message, string id, int type) { }
    }
}
