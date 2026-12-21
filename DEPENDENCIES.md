# Dependency provenance

This GPLv3 fork is based on [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer), commit `619bc4cf871a13dbaee2aef3309f77219efa68dc`. The release includes corresponding source. Changes and verification are documented in README.md and VERIFICATION.md.

The original repository tracks these unchanged dependencies and four player-marker PNG images. The dependency DLLs and their license notices are embedded in `SR2MP.dll` and retained in the source package.

| Component | Version and source | License |
|---|---|---|
| DiscordRPC | 1.6.1.70; [upstream release](https://github.com/Lachee/discord-rpc-csharp/releases/tag/v1.6.1) | MIT; `SR2MP/Bundled/DiscordRPC.lic.txt` |
| SharpOpenNat | 4.0.0; [source commit referenced by the binary](https://github.com/JeremyAnsel/SharpOpenNat/tree/182abc62972bf4ac58bcffa76b92a254d541bf2f) | MIT; `SR2MP/Bundled/SharpOpenNat.lic.txt` |
| Four PlayerMarker PNGs | `SR2MP/Assets` in the upstream project | Part of the upstream project |

Files were compared with the pinned Ranching Together commit. The third-party DLLs were not rebuilt from their own repositories for this release.

Not redistributed: Slime Rancher 2, Steam, MelonLoader, Starlight, generated game interfaces, credentials, saves or the internal smoke-test harness. The player setup obtains MelonLoader and Starlight from their official download URLs after explicit user action. Their original licenses apply. The local build script replaces the upstream CI's private build-service dependency.
