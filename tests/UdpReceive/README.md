# UDP receive transport checks

```powershell
cd tests/UdpReceive
dotnet run --project UdpReceive.csproj
```

The test links the actual server `NetworkManager.cs`, starts it on an ephemeral
port and sends real UDP datagrams through loopback sockets. It checks payload
and sender integrity and that stopping the server releases its receive worker.
IPv4-only and, when supported, dual-stack IPv4/IPv6 paths are exercised.

Only the IL2CPP thread boundary is adapted to a real managed worker, and unused
packet-splitting/retransmission dependencies are stubbed. These checks do not
claim multiplayer gameplay, reliable packet handling or native IL2CPP thread
interoperability. No external host is contacted.

Verified on Windows with .NET 8.0.26: the original upstream receive loop fails
the IPv4-only case with `ArgumentException` because it supplies an IPv6 endpoint
to an IPv4 socket (2/3 tests pass). The corrected source passes all three cases.
