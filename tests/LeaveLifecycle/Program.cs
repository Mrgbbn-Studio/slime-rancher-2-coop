using System.Net;
using SR2MP.Handlers.Player;
using SR2MP.Packets.Player;
using TestHarness;

var failures = 0;
var tests = new (string Name, Action Run)[]
{
    ("Leave preserves player data until canonical queued cleanup", NormalLeave),
    ("Duplicate leave schedules only one cleanup", DuplicateLeave),
    ("Unknown endpoint cannot remove a player", UnknownEndpoint),
    ("Mismatched player ID leaves both connections intact", MismatchedId),
    ("Missing endpoint is ignored", MissingEndpoint),
    ("Registered connection can leave before its avatar exists", LeaveBeforeAvatar),
    ("Client leave broadcast still removes its remote avatar", ClientBroadcast)
};
foreach (var (name, run) in tests)
{
    Reset();
    try { run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex.Message}"); }
}
Console.WriteLine($"{tests.Length - failures}/{tests.Length} passed");
return failures == 0 ? 0 : 1;

static IPEndPoint Endpoint(int port = 19190) => new(IPAddress.Loopback, port);
static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
static void Reset()
{
    Main.Server = new ServerStub();
    Players.Entries.Clear();
    World.PlayerObjects.Clear();
}
static void Add(string id, IPEndPoint endpoint, bool avatar = true)
{
    Main.Server.ClientManager.AddClient(endpoint, id);
    if (avatar)
    {
        Players.Entries.Add(id, new Player());
        World.PlayerObjects.Add(id, new UnityEngine.Object());
    }
}
static void Leave(string id, IPEndPoint? endpoint)
    => new ServerPlayerLeaveHandler().Execute(new PlayerLeavePacket { PlayerId = id }, endpoint);

static void NormalLeave()
{
    var endpoint = Endpoint();
    Add("player-a", endpoint);
    var pendingCleanup = new Queue<Action>();
    var events = 0;
    Main.Server.ClientManager.OnClientRemoved += client =>
    {
        events++;
        pendingCleanup.Enqueue(() => Require(Players.GetPlayer(client.PlayerId) != null,
            "The game-thread cleanup lost the player before it could recover actor ownership."));
    };
    Leave("player-a", endpoint);
    Require(Main.Server.ClientManager.ClientCount == 0, "Connection was not removed.");
    Require(events == 1, "Expected one removal event.");
    pendingCleanup.Dequeue()();
    Require(Main.Server.BroadcastCount == 0, "Handler broadcast a second cleanup independently.");
    Require(World.PlayerObjects.ContainsKey("player-a"), "Avatar was destroyed before canonical cleanup.");
}
static void DuplicateLeave()
{
    var endpoint = Endpoint();
    Add("player-a", endpoint);
    var events = 0;
    Main.Server.ClientManager.OnClientRemoved += _ => events++;
    Leave("player-a", endpoint);
    Leave("player-a", endpoint);
    Require(events == 1, "Duplicate leave scheduled another cleanup.");
    Require(Players.GetPlayer("player-a") != null, "Duplicate leave removed queued cleanup's player.");
}
static void UnknownEndpoint()
{
    Add("player-a", Endpoint());
    Leave("player-a", Endpoint(19191));
    Require(Main.Server.ClientManager.ClientCount == 1, "Unknown endpoint removed a connection.");
    Require(Players.GetPlayer("player-a") != null, "Unknown endpoint removed a player.");
}
static void MismatchedId()
{
    Add("player-a", Endpoint());
    Add("player-b", Endpoint(19191));
    Leave("player-b", Endpoint());
    Require(Main.Server.ClientManager.ClientCount == 2, "Mismatch removed a registered connection.");
    Require(Players.GetPlayer("player-a") != null && Players.GetPlayer("player-b") != null,
        "Mismatch removed another player's data.");
}
static void MissingEndpoint()
{
    Add("player-a", Endpoint());
    Leave("player-a", null);
    Require(Main.Server.ClientManager.ClientCount == 1, "Missing endpoint removed a connection.");
}
static void LeaveBeforeAvatar()
{
    Add("player-a", Endpoint(), avatar: false);
    var events = 0;
    Main.Server.ClientManager.OnClientRemoved += _ => events++;
    Leave("player-a", Endpoint());
    Require(Main.Server.ClientManager.ClientCount == 0 && events == 1,
        "A player without an avatar left a stale connection behind.");
}
static void ClientBroadcast()
{
    Add("player-a", Endpoint());
    var avatar = World.PlayerObjects["player-a"];
    new ClientPlayerLeaveHandler().Execute(new PlayerLeavePacket { PlayerId = "player-a" }, null);
    Require(Players.GetPlayer("player-a") == null && !World.PlayerObjects.ContainsKey("player-a"),
        "Client did not remove the departing player's data.");
    Require(avatar.Destroyed, "Client did not destroy the remote avatar.");
}
