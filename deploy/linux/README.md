# Experimental Linux game host

These files start the **full game with the multiplayer mod** through Wine or Proton. They do not replace Unity or the game simulation and are not a standalone dedicated server. The runner downloads no games, credentials, packages or runtimes. Initial MelonLoader preparation may require additional dependencies.

The inspected Ubuntu 22.04 server had 12 vCPUs and roughly 47 GiB RAM, without a usable GPU. With Wine 10.0 and a normally authenticated Steam session, the game loaded a disposable world in headless mode, hosted on UDP port 1919 and confirmed a saved shutdown. **No guest players participated; multiplayer compatibility remains unverified.** Xvfb supplies a display, not a GPU. See [the recorded trial](../../VERIFICATION.md#linux-target-and-remaining-gaps).

## Files and preparation

| File | Purpose |
|---|---|
| `sr2-host.py` | Validate settings, launch the full game and monitor status |
| `host.env.example` | Runtime, game path and isolated Wine/Proton prefix |
| `host.json.example` | Deliberately disabled hosting configuration |
| `sr2-host.service` | Dedicated-user systemd template with resource limits |
| `test_runner.py` | Artificial-process tests without the game or Steam |

1. Use a separate unprivileged `sr2host` user and installation. The runner refuses root.
2. Supply your own Steam installation of SR2 1.3.0 with Windows x64 MelonLoader 0.7.3, Starlight 4.0.4 and the matching mod under `/srv/sr2host/game`. Keep credentials out of configuration files. Starlight 4.0.3 produced a patch error in local tests.
3. Place the runner at `/srv/sr2host/runner/sr2-host.py`. The state directory `/var/lib/sr2host` must be writable by that user; the service creates it when installed.
4. Prepare the selected Wine/Proton runtime and optional `xvfb-run` separately. Proton requires `SR2_STEAM_CLIENT_DIR`. The service protects `/home`, so example paths use `/srv`, `/opt` and `/var/lib`.
5. Import a copied test save deliberately into the separate prefix and verify its Steam association. The runner does not search for or copy personal saves. The game installation must be writable for loader logs, generated files and configuration.

The full game still needs its normal Steam client session in the same runtime environment. Headless mode does not provide account authentication. Establish that session before starting the game service, then place the disposable save in the authenticated account's save directory. Valve documents [account and simultaneous-use constraints](https://help.steampowered.com/en/faqs/view/71EA-CDCE-FB5C-82B3); do not assume one account can run the host game and a separate player simultaneously. No Steam credentials are included in these deployment files.

## Optional Windows Steam session under Wine

`sr2-steam.service`, `steam-session.sh` and `sr2-host-steam.conf` are opt-in examples for the tested Wine 10.0 layout. Adjust their absolute runtime and Steam paths to your installation. They assume an officially installed Windows Steam client inside `/var/lib/sr2host/wine`, with its owner already signed in normally. They do not download Steam, provision accounts or bypass sign-in.

Install the launcher as executable at `/srv/sr2host/runner/steam-session.sh`, the Steam unit as `/etc/systemd/system/sr2-steam.service`, and the host drop-in as `/etc/systemd/system/sr2-host.service.d/steam-session.conf`. Validate the units and run `systemctl daemon-reload` before use. Start Steam, verify normal sign-in, then start the host. Enable boot startup only after your own successful live trial.

Both services retain `PrivateTmp=yes`. The drop-in uses `JoinsNamespaceOf=sr2-steam.service` to share their private temporary-file namespace; merely using the same Wine prefix in two unrelated private namespaces leaves Wine/Steam IPC separated. The dependency also orders the game after Steam and stops/restarts the game with an explicit Steam-service stop/restart. Other system users and services do not share this private namespace. See [systemd's namespace documentation](https://www.freedesktop.org/software/systemd/man/latest/systemd.unit.html#JoinsNamespaceOf=).

Steam remains under the unprivileged `sr2host` account with its own CPU, memory and task limits. The example has no short interactive-session lifetime, so it remains available to the host. Automatic Steam restarts are disabled in this template. Startup ordering alone is not proof of completed Steam authentication; inspect the live game status and logs after restart.

## Loader and runtime

The [official MelonLoader instructions](https://github.com/LavaGang/MelonWiki/blob/master/docs/gettingstarted.md#linux-launch-instructions) require `WINEDLLOVERRIDES="version=n,b"` and the Windows .NET 6 Desktop x64 runtime inside the same prefix. Linux .NET alone is insufficient. Initial preparation may need an interactive graphical session and must finish before unattended operation.

The runner enforces the version override while preserving other DLL rules; malformed rules fail validation. Wine uses `SR2_STATE_DIR/wine`; Proton uses `SR2_STATE_DIR/proton`. Ordinary Steam-app Protontricks commands do not automatically target this separate prefix. Required installation markers are `version.dll`, `MelonLoader`, `Mods/SR2MP.dll` and `Mods/Starlight.dll`; their presence alone is not proof of compatibility.

## Choose the world explicitly

Copy the JSON example to `game/UserData/MrgbbnHost/host.json`. This existing path is retained for compatibility. Set `enabled: true` only after selecting a test world and entering `saveId`, without `.sav` or the autosave index: `20260722122725_36` for `20260722122725_36_0.sav`.

No other world is silently substituted or created. `autoLoadSave: true` requests loading through the game API; otherwise open the exact world manually.

| Setting | Range |
|---|---|
| `port` | 1024–65535; default 1919 UDP |
| `readinessTimeoutSeconds` | 15–1800 seconds |
| `targetFrameRate` | 15–120; default 30 |
| `saveId` | 14 digits, underscore, then 1–113 letters/digits/spaces/hyphens |

## Check and run

Export the variables from the environment example. `check` validates files without launching the game:

```bash
python3 /srv/sr2host/runner/sr2-host.py check
python3 /srv/sr2host/runner/sr2-host.py run
```

The runner uses argument lists, enforces an isolated prefix and locks against a second runner. Without Xvfb, an existing DISPLAY or WAYLAND_DISPLAY is required. `SR2_SOFTWARE_RENDERING=1` requests CPU rendering and WineD3D for Proton, without guaranteeing compatibility or performance. `SR2_HEADLESS=1` explicitly enables Unity's `-batchmode -nographics` options; the default is `0`. Keep Xvfb enabled for Wine and loader dependencies. Windows headless loading, hosting, saving and reloading succeeded without guests, but this does not establish Linux support. Headless mode does not bypass platform sign-in or change the configured save.

## Status and service

Every launch gets a new `MRGBBN_HOST_RUN_ID` UUID. The runner accepts only a matching runId, saveId and `hosting` state in `UserData/MrgbbnHost/status.json`. Old files do not count as readiness. The mod updates every five seconds; 30 seconds without a valid heartbeat fails the run. Startup errors, timeout and unexpected game exit produce an error status. Mod readiness is not proof of remote client connectivity.

The template reads `/etc/sr2host/host.env` and limits the trial to 300% CPU, 8 GiB RAM and 512 tasks. These are example budgets, not measured requirements. systemd permits three starts within 30 minutes. `KillMode=mixed` first signals only the runner so it can request saving; its 180-second stop limit eventually terminates remaining processes.

```bash
systemd-analyze verify /path/to/sr2-host.service
```

The template does not install or activate itself. After deployment, inspect `journalctl -u sr2-host.service`. The runner does not change the firewall. Expose the chosen UDP port only after successful local host testing.

## Shutdown and saves

SIGTERM/SIGINT writes the current UUID atomically into `UserData/MrgbbnHost/stop.request`. The mod verifies the session and world, closes the listener and attempts saving, flushing and backup. Only matching `state: "stopped"` and `shutdownSaveConfirmed: true` count as acknowledgement. The runner checks the final status even after a fast process exit; game exit code zero alone is insufficient.

`SR2_SAVE_STOP_SECONDS` defaults to 45 seconds. `SR2_SHUTDOWN_SECONDS` allows another 30 seconds to terminate remaining runtime processes; combined limits must fit the service deadline. Missing, stale or failed acknowledgement results in **exit code 3 with saving explicitly unconfirmed**. Crashes, resource limits or forced termination can lose progress. Automatic restarts are not save backups.

## Verification

```bash
python3 test_runner.py -v
```

All 25 runner tests passed on Windows and in a temporary environment on the actual Ubuntu server, using artificial Python processes. No game, Wine session or permanent server service was started. Tests cover activation, world selection, paths, prefixes, startup failures, stale readiness, status loss and distinct shutdown outcomes. Actual Linux game startup, two-player connections, rejoining, saving/restarting and sustained operation remain open. See the root VERIFICATION.md.
