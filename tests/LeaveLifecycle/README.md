# Leave lifecycle regressions

Run with the installed .NET 8.0.420 SDK (selected by the local `global.json`):

```powershell
cd tests/LeaveLifecycle
dotnet run --project LeaveLifecycle.csproj
```

No package downloads or game installation are needed. The test executable links
the production `PlayerLeave.cs`, `ClientManager.cs` and `ClientInfo.cs`. Only the
game/Unity boundaries are stubbed. In particular it verifies that a normal leave
retains the player's data until the canonical queued server cleanup can recover
ownership of the departing player's actors, drones and gardens. It also checks
duplicate, unknown, mismatched and missing endpoint requests, leaving before an
avatar exists, and the unchanged client-side leave handling.

These tests verify the handler/registry lifecycle, not actual Unity simulation
or multiplayer interoperability. An in-game test still needs two clients: leave
while owning slimes, a garden and a drone, and verify another player continues
their simulation after departure.
