# Player setup

Requires Windows x64, your own Steam copy of Slime Rancher 2 **1.3.0**, and internet access. The installer uses Windows .NET Framework, requests no elevation and does not change PowerShell execution policy.

## Usage

Extract the release ZIP, close the game and run the included setup executable. Check the detected Steam game directory and choose the download/install action. The installer contains the tested mod DLL and obtains unchanged MelonLoader 0.7.3 and Starlight 4.0.4 directly from their official releases. The existing installer binary retains its original UI and executable name; this GitHub documentation update does not replace that tested binary.

The game must be closed; setup does not terminate it. Afterwards, launch through Steam. The first MelonLoader start may install .NET 6 and generate game interfaces. Successful file installation does not certify multiplayer functionality.

Use a new guest save: joining replaces that world's contents with the host world. All players need the same build. Existing host configuration is preserved, so player installations should use the ordinary Steam game folder.

## Download verification and licensing

| Component | Official source | SHA-256 |
|---|---|---|
| MelonLoader 0.7.3 x64 | [Release](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3) | `5b2b2f3d1cd42b59ec886c5bdc2663edae87a0097a4f4a8f58c0965a99dda416` |
| Starlight 4.0.4 | [Release](https://github.com/ThatFinn/Starlight/releases/tag/v4.0.4) | `56568caf16a5c401ab80f3b3c251e2e725e8d86b69b658730a4794f08231b13c` |
| Embedded SR2MP.dll | Tested fork build | `fd9d1e718c3528f79e2f0decc56244261ee7d031a43a9ba263c6ed1415415308` |

Third-party downloads are not bundled or rehosted. Downloads start only after explicit user action. Their sizes and hashes match the official GitHub release metadata. MelonLoader retains its [Apache 2.0 license and NOTICE](https://github.com/LavaGang/MelonLoader/blob/v0.7.3/LICENSE.md); Starlight retains [Starlight-SAL](https://github.com/ThatFinn/Starlight/blob/v4.0.4/LICENSE.md). Setup and fork source are provided under GPLv3.

## Existing files and recovery

Conflicting loaders, unknown proxy DLLs, differing loader files and duplicate mod assemblies cause refusal. Matching loader files are preserved. Setup does not overwrite game executables, game assemblies, saves or unrelated mods.

Replaced files are backed up under the existing compatibility path `MrgbbnCoop-Setup/backups/<timestamp-ID>/original` in the game folder. `files.txt` records created and replaced files. Write failures roll back only this transaction's changes. Files changed by another writer are not blindly overwritten; incomplete recovery reports the backup location. These backups do not back up game saves.

The game directory must be writable. Setup does not alter permissions, security rules or the firewall. The executable is unsigned and does not bypass security prompts.

## Build and test

```powershell
./setup/Build.ps1 -ModDll './SR2MP/bin/Release/net6.0/SR2MP.dll'
dotnet build setup/tests/InstallerCore.Tests.csproj -m:1 -p:BuildInParallel=false
dotnet run --project setup/tests/InstallerCore.Tests.csproj --no-build --no-restore
```

For a new mod binary, review and update the pinned hash in Program.cs, Build.ps1 and the verification record. `--self-check` checks the embedded binary without showing the installer. `--download-check <empty absolute directory>` checks official downloads without installing into a game. See [test details](tests/README.md).
