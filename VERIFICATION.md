# Verification: Slime Rancher 2 Co-op

This is an experimental Ranching Together fork. Complete gameplay support, a standalone dedicated server and reliable Linux game operation are **not established**. Renaming the GitHub project does not change the tested binaries or expand these claims.

## Tested build

| Component | Recorded version/result |
|---|---|
| Upstream source | `619bc4cf871a13dbaee2aef3309f77219efa68dc` |
| Existing binary identifier | `0.3.9-mrgbbn.1`; numeric version `0.3.9.1` |
| Target | .NET 6 / x64 |
| Game / Unity | SR2 1.3.0 / Unity 6000.0.73f1 |
| Dependencies | MelonLoader 0.7.3 / Starlight 4.0.4 |
| Full build with analyzers | 0 errors, 264 warnings |
| Build without analyzers | 0 errors, 84 warnings |

Most warnings are inherited. One additional Sonar style warning, S3878 in NullGraphicsPatch, remains in the tested DLL. Proprietary game references are not distributed. Starlight 4.0.3 produced an API patch failure during testing; 4.0.4 was used for the successful runs.

## Automated tests

| Suite | Recorded result | Scope |
|---|---|---|
| Host options and state machine | 39 passed | Pure logic, not full game simulation |
| Player leave lifecycle | 7 passed | Production handlers with substituted game boundaries |
| UDP receive | 3/3 passed | Real local IPv4 and dual-stack datagrams |
| Original UDP implementation | 2/3 passed | IPv4 failed because an IPv6 endpoint was supplied to an IPv4 socket |
| Python runner on Windows | 26 passed | Configuration and artificial child processes, including explicit headless opt-in |
| Python runner on Ubuntu | 26 passed | Same artificial-process suite on the target server; separate from the real game trial |
| Windows installer | 25 passed, no failures or skips | 24 core cases plus the official loader archive case |

Runner tests distinguish confirmed saves, missing or stale acknowledgements, failures and processes exiting before acknowledgement. They do not prove multiplayer save consistency.

## Real Windows game runs — December 20, 2026

A test-only harness created a separate disposable world and redirected storage into an isolated folder. The harness is not distributed. During the subsequent hosting tests, the production mod handled the title input, selected-save loading, hosting and saving; the harness only isolated storage.

The host loaded the configured save, reported `hosting`, and bound UDP `0.0.0.0:1919`. A stop request matching the current launch UUID closed the listener, confirmed the save write, flushed storage, created a backup and reported `shutdownSaveConfirmed: true`. The game exited itself.

The saved world was then loaded again with the final binary. It reached hosting at 20:22:42 local time and confirmed its second save and shutdown at 20:23:12. New autosaves existed and no test-game process remained. The tested DLL SHA-256 is `fd9d1e718c3528f79e2f0decc56244261ee7d031a43a9ba263c6ed1415415308`.

Both runs used `-batchmode -nographics` on Windows with **no guest players**. The previously observed `Instancing is not supported` error did not recur after the narrow decoration patch. This does not prove complete world simulation or Wine/Proton compatibility.

An inherited `Receive thread did not stop gracefully` warning remains: the code checks IsAlive immediately, without a grace period, after the receive loop logs its end. These runs still confirmed saving and exited. Native thread teardown ordering was not separately instrumented. Existing IL2CPP warnings about some drone methods also remain.

## Player setup — December 21, 2026

The C# 5 / x64 installer was built with the Windows .NET Framework compiler and warnings treated as errors. Its payload self-check passed. The finished executable downloaded both official dependencies and verified their sizes and SHA-256 hashes using its download-only check. No real game installation was changed by these checks.

The 25 installation tests exercised real writes in fake game directories: file preservation, conflicts, path boundaries, duplicate assemblies, rollback, concurrent changes and running-game refusal. The optional official archive test compared all 175 MelonLoader ZIP entries with the installed fixture files. These checks do not prove gameplay or every GUI/runtime combination.

## Linux target and remaining gaps

The machine ran Ubuntu 22.04.5 with 12 AMD EPYC vCPUs and approximately 47 GiB RAM, without a usable passed-through GPU. On December 21, a separate unprivileged account, game installation, Wine prefix and systemd service were installed. A portable Wine 10.0 runtime was used without replacing system Wine 6. The Windows .NET and Windows Desktop 6.0.36 runtimes were verified against Microsoft's published hashes and successfully enumerated under Wine.

The first service trial used `SR2_HEADLESS=1` (`-batchmode -nographics`), Xvfb, the matching game and mod, and a copied disposable test save. MelonLoader, Starlight and the co-op expansion loaded, but the game raised `Steamworks is not initialized` and failed to find the account-specific save. This first run did not host.

After the owner completed normal Steam sign-in, a persistent Steam service was added. Both services retained `PrivateTmp=yes`; the game service used `JoinsNamespaceOf=sr2-steam.service` so Wine and Steam could communicate within their shared private namespace. The unchanged disposable test world was copied to the explicitly selected, authenticated account's save directory. Steam authentication and ownership checks were not patched, and the world was not redirected into `Steam/0`.

At **21:48:52 UTC on December 21**, the actual Linux game reported `hosting`, with a fresh launch ID, the configured world and zero connected guests. A real UDP listener was present at `0.0.0.0:1919`. At **21:49:15 UTC**, a controlled service stop produced `shutdownSaveConfirmed: true` after the mod's save, flush and backup steps, and the game service exited successfully. These results validate this specific host startup and save sequence; they do not prove multiplayer correctness.

The subsequent Steam-service stop required systemd's bounded cleanup of leftover Wine device helper processes after its stop timeout. The game had already confirmed its save and exited. This is a remaining runtime-cleanup limitation; it must not be described as a fully graceful shutdown of every Wine helper.

Starting the game service then started its Steam dependency and reloaded the saved test world with a new launch ID. By **21:52:34 UTC**, the restarted game again reported `hosting`, and the real IPv4 UDP listener was present. No guests were connected. This validates the tested combined service start and saved-world reload, not a physical machine reboot or prolonged multiplayer session.

A separate short-lived, nonce-checked UDP probe completed a PC-to-server round trip on port 1919. The probe then exited. This verifies the network path only, not the mod protocol or game hosting.

Still unverified or unsupported: real multi-PC sessions, player limits, long-running stability, sessions with connected guests, persistent server-side inventories, distant world-region simulation, rejoining and full save consistency. Upstream gaps remain in slime behaviors, Labyrinth, Sanctuary and effects. No public-internet security audit was performed.
