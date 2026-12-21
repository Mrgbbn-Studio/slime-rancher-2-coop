# Installer transaction tests

These tests compile the actual `../InstallerCore.cs` into a .NET 8 console harness. They exercise real file writes in uniquely named disposable directories. They never install into a real Steam library, launch a game, change the registry or download dependencies.

Run on Windows from this directory with a .NET 8 SDK:

```powershell
dotnet build InstallerCore.Tests.csproj -m:1 -p:BuildInParallel=false
dotnet run --project InstallerCore.Tests.csproj --no-build --no-restore
```

The optional integration case uses an already downloaded official MelonLoader 0.7.3 x64 archive. It installs the archive into a fake game directory, then compares every installed loader file with the archive contents. The dependency is not bundled with these tests.

```powershell
dotnet run --project InstallerCore.Tests.csproj --no-build --no-restore -- --official-loader 'C:/downloads/MelonLoader.x64.zip'
```

The base suite has 24 cases; the optional official-archive case brings the total to 25. The verified Windows run passed **25 tests, 0 failures, 0 skips**, using the official 175-entry archive. Build: **0 warnings and 0 errors**.

Coverage includes:

- Installing the intended files while preserving game markers, existing configuration, saves and unrelated mods.
- Reinstallation, conflicting loader versions, missing files and a running-game guard.
- Traversal, absolute paths, alternate streams, duplicate paths and file/directory prefix collisions in an archive.
- Duplicate multiplayer or Starlight assembly identities under alternative filenames.
- Rolling back after creating a file or replacing an existing mod, including a simulated game start during installation.
- Preserving another writer's subsequent changes while retaining the original backup for recovery.
- Refusing to write through a symbolic link or NTFS junction. The test tries a directory junction through a hidden PowerShell subprocess if symbolic-link creation requires privileges. An environment that disallows both reports this case as skipped; the recorded successful run permitted the fixture junction.

`Fixtures/SR2MP` and `Fixtures/Starlight` compile tiny test-only assemblies with the relevant names. They contain no multiplayer or Starlight implementation. They test metadata checks without loading third-party code. The running-game callback and fault injection are internal test seams; production uses the real process check.

The tests do not establish GUI behavior, HTTP-download behavior, execution on every supported .NET Framework version, game compatibility or multiplayer correctness. The production installer is built separately for Windows .NET Framework.
