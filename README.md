# Slime Rancher 2 Co-op

An experimental multiplayer fork of [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer), with a Windows player installer and game-host automation. Open source under GPLv3, with the original authors and license preserved.

**This project does not support every game mechanic. It hosts the full game, not a standalone server. Stable sessions with multiple players have not been verified.**

## Install for players

Requires your own Steam copy of **Slime Rancher 2 1.3.0**, Windows x64 and an internet connection.

1. Download the player setup ZIP from [Releases](https://github.com/Mrgbbn-Studio/slime-rancher-2-coop/releases) and extract it.
2. Save and close the game, then run the setup executable in the extracted folder.
3. Check the detected game directory and start the download and installation.
4. Launch the game normally through Steam. The first MelonLoader launch may install the .NET 6 runtime and generate local game interfaces.

The installer includes our tested `SR2MP.dll`. After you click its download button, it obtains **MelonLoader 0.7.3 and Starlight 4.0.4 directly from their official GitHub releases**. These dependencies remain required but do not need to be downloaded or copied manually. Neither dependency is redistributed inside our package.

All players and the host need the same mod build. Use a **new, separate guest save** for testing: joining replaces the opened guest world's contents with the host world. Ordinary players do not need `host.json`.

The installer checks download sizes and SHA-256 hashes, detects conflicting loaders and duplicate mod assemblies, backs up replaced files and attempts rollback after write failures. It does not close running games, launch the game, change the firewall or edit Steam settings. See the [setup guide](setup/README.md).

## Changes in this fork

- Load one explicitly selected save and start hosting only after the world is ready.
- Back up before hosting and acknowledge shutdown only after saving, flushing and backing up the selected world.
- Write status files for the Linux runner, enforce startup deadlines and limit frame rate.
- Fix IPv4 reception and ownership cleanup when a player leaves.
- Apply a narrow decoration-rendering patch for the tested Windows run without a graphics device.
- Provide a single player setup package that obtains its dependencies from official sources.

## Verification and limitations

The mod was built for SR2 1.3.0 with MelonLoader 0.7.3 and Starlight 4.0.4. A separate Windows test world was loaded automatically, hosted on UDP port 1919, saved, closed and loaded again without a graphics device. **No guest players were connected.**

The Python runner was tested on Windows and Ubuntu. A Linux service trial with Wine 10.0, a normally authenticated Steam client and a separate test save reached `hosting` on UDP port 1919. A controlled stop confirmed saving, flushing and backup. **No guest players participated in that trial.** Steam and the game must share the same Wine prefix and private temporary-file namespace; the opt-in deployment examples preserve `PrivateTmp=yes` for both services. Persistent server-side player inventories remain unsupported. Labyrinth, Sanctuary, certain slime behaviors, effects and separate world regions need further implementation or multiplayer testing.

See [VERIFICATION.md](VERIFICATION.md) for precise evidence and limits. [Linux deployment files](deploy/linux) start the full game through Wine or Proton; they do not replace the game simulation.

## Build from source

Generate references using your own installation after launching it once with MelonLoader. Game assemblies and Starlight are not included in this repository.

```powershell
./tools/Build.ps1 -GameDir 'D:/SteamLibrary/steamapps/common/Slime Rancher 2'
./setup/Build.ps1 -ModDll './SR2MP/bin/Release/net6.0/SR2MP.dll'
```

The setup build is pinned to the tested mod binary. For a newly built mod, review and update the payload hash in both setup sources and build checks; do not claim the old runtime tests validate a different binary. CI runs tests that do not require proprietary game assemblies.

## Attribution and license

Based on Ranching Together by Shark / py8 and its original contributors, commit `619bc4cf871a13dbaee2aef3309f77219efa68dc`. See [UPSTREAM-README.md](UPSTREAM-README.md), [LICENSE](LICENSE) and [DEPENDENCIES.md](DEPENDENCIES.md). This fork is not maintained by the upstream team and is not an official Monomi Park product.

The GitHub project has been renamed. Existing binary version identifiers, configuration paths and environment variables are retained for compatibility; the published game binary has not been rebuilt as part of this documentation change.
