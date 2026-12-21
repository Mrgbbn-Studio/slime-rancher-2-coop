using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using SR2MP.Server.Managers;
using TransportTests;

var failures = 0;
var count = 0;
await Check("IPv4-only server receives three actual IPv4 loopback datagrams", false, IPAddress.Loopback);
if (Socket.OSSupportsIPv6)
{
    await Check("Dual-stack server receives actual IPv4 loopback datagrams", true, IPAddress.Loopback);
    await Check("Dual-stack server receives actual IPv6 loopback datagrams", true, IPAddress.IPv6Loopback);
}
else Console.WriteLine("SKIP IPv6/dual-stack transport: OS reports IPv6 unsupported.");
Console.WriteLine($"{count - failures}/{count} passed");
return failures == 0 ? 0 : 1;

async Task Check(string name, bool dualStack, IPAddress loopback)
{
    count++;
    var network = new NetworkManager();
    var messages = System.Threading.Channels.Channel.CreateUnbounded<(byte[] Bytes, IPEndPoint Sender)>();
    network.OnDataReceived += (bytes, length, sender) => messages.Writer.TryWrite((bytes.AsSpan(0, length).ToArray(), sender));
    GameThread? worker = null;
    try
    {
        network.Start(0, enableIPv6: dualStack);
        var udp = (UdpClient)typeof(NetworkManager).GetField("udpClient", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(network)!;
        worker = (GameThread)typeof(NetworkManager).GetField("receiveThread", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(network)!;
        var port = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        using var sender = new UdpClient(loopback.AddressFamily);
        sender.Client.Bind(new IPEndPoint(loopback, 0));
        var senderPort = ((IPEndPoint)sender.Client.LocalEndPoint!).Port;

        for (var index = 0; index < 3; index++)
        {
            var payload = Encoding.UTF8.GetBytes("SR2MP raw receive regression " + index);
            await sender.SendAsync(payload, payload.Length, new IPEndPoint(loopback, port));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var received = await messages.Reader.ReadAsync(timeout.Token);
            if (!received.Bytes.SequenceEqual(payload)) throw new InvalidOperationException("Payload changed in receive callback.");
            if (received.Sender.Port != senderPort) throw new InvalidOperationException("Sender port changed.");
            var receivedAddress = received.Sender.Address.IsIPv4MappedToIPv6
                ? received.Sender.Address.MapToIPv4() : received.Sender.Address;
            if (!receivedAddress.Equals(loopback)) throw new InvalidOperationException("Wrong sender address.");
        }
        network.Stop();
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (worker.IsAlive && DateTime.UtcNow < deadline) await Task.Delay(20);
        if (worker.IsAlive || network.IsRunning) throw new InvalidOperationException("Stop did not release receive worker.");
        Console.WriteLine("PASS " + name);
    }
    catch (Exception ex)
    {
        failures++;
        Console.Error.WriteLine("FAIL " + name + ": " + ex.Message);
    }
    finally { network.Stop(); }
}
