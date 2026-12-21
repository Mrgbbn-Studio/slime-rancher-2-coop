using System.Net;
using SR2MP.Handlers.Internal;
using SR2MP.Packets.Player;
using SR2MP.Packets.Utils;

namespace SR2MP.Handlers.Player;

internal abstract class BasePlayerLeaveHandler : BasePacketHandler<PlayerLeavePacket>
{
    protected static void RemovePlayerData(string playerId)
    {
        PlayerManager.RemovePlayer(playerId);

        if (PlayerObjects.TryGetValue(playerId, out var playerObj))
        {
            if (playerObj)
            {
                Object.Destroy(playerObj);
                SrLogger.LogDebug($"Destroyed player object for {playerId}");
            }
            PlayerObjects.Remove(playerId);
        }
    }
}

[PacketHandler((byte)PacketType.BroadcastPlayerLeave, HandlerType.Client)]
internal sealed class ClientPlayerLeaveHandler : BasePlayerLeaveHandler
{
    protected override bool Handle(PlayerLeavePacket packet, IPEndPoint? _)
    {
        if (PlayerManager.GetPlayer(packet.PlayerId) == null)
        {
            SrLogger.LogMessage($"Player {packet.PlayerId} doesn't exist (already left?)");
            return false;
        }

        RemovePlayerData(packet.PlayerId);
        return true;
    }
}

[PacketHandler((byte)PacketType.PlayerLeave, HandlerType.Server)]
internal sealed class ServerPlayerLeaveHandler : BasePlayerLeaveHandler
{
    protected override bool Handle(PlayerLeavePacket packet, IPEndPoint? clientEp)
    {
        if (clientEp == null ||
            !Main.Server.ClientManager.TryGetClient(clientEp, out var client) ||
            client == null)
        {
            SrLogger.LogDebug("Ignoring leave request from an unknown or disconnected client");
            return false;
        }

        if (!string.Equals(client.PlayerId, packet.PlayerId, StringComparison.Ordinal))
        {
            SrLogger.LogWarning("Ignoring leave request whose player ID does not match the connected client");
            return false;
        }

        // ClientManager raises OnClientRemoved, and SR2MPServer queues the single
        // cleanup path on the game thread. Keep the player until that callback:
        // removing it here makes HandleClientRemoved return before reassigning
        // the departing player's actors, drones and gardens.
        Main.Server.ClientManager.RemoveClient(clientEp);
        return false;
    }
}
