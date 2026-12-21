#!/usr/bin/env python3
"""Run the full, modded Slime Rancher 2 game in a dedicated Linux account.

This is process supervision, not a standalone implementation of the game server.
Only Python's standard library is needed. No packages, game files, or credentials
are downloaded by this program.
"""

from __future__ import annotations

import argparse
from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import signal
import subprocess
import sys
import threading
import time
import unicodedata
import uuid


class ConfigurationError(ValueError):
    pass


@dataclass(frozen=True)
class Configuration:
    game: Path
    state: Path
    runtime: str
    runtime_path: Path
    xvfb: Path | None
    steam_client: Path | None
    software_rendering: bool
    save_id: str
    readiness_seconds: int
    shutdown_seconds: int
    heartbeat_seconds: float = 30
    save_stop_seconds: float = 45
    headless: bool = False

    @property
    def control(self) -> Path:
        return self.game / "UserData" / "MrgbbnHost"


def absolute_path(value: str, key: str) -> Path:
    path = Path(value)
    if not value or not path.is_absolute():
        raise ConfigurationError(f"{key} must be an absolute path.")
    return path.resolve()


def integer(value: object, key: str, minimum: int, maximum: int) -> int:
    if isinstance(value, bool):
        raise ConfigurationError(f"{key} must be an integer.")
    try:
        number = int(value)
    except (ValueError, TypeError) as error:
        raise ConfigurationError(f"{key} must be an integer.") from error
    if isinstance(value, float) or str(number) != str(value):
        raise ConfigurationError(f"{key} must be an integer.")
    if not minimum <= number <= maximum:
        raise ConfigurationError(f"{key} must be between {minimum} and {maximum}.")
    return number


def json_object(path: Path) -> dict:
    if path.stat().st_size > 65536:
        raise ConfigurationError(f"JSON file is too large: {path.name}")
    def unique_properties(pairs):
        value = {}
        for key, item in pairs:
            if key in value:
                raise ConfigurationError(f"Duplicate JSON property: {key}")
            value[key] = item
        return value

    with path.open(encoding="utf-8-sig") as stream:
        data = json.load(stream, object_pairs_hook=unique_properties)
    if not isinstance(data, dict):
        raise ConfigurationError(f"{path.name} must contain a JSON object.")
    return data


def valid_save_id(value: object) -> bool:
    # Match the extension's C# char.IsLetterOrDigit validator (BMP letters and
    # decimal digits), including world names containing spaces or umlauts.
    return (isinstance(value, str) and 16 <= len(value) <= 128
            and re.fullmatch(r"[0-9]{14}_", value[:15]) is not None
            and all(character in "- " or (ord(character) <= 0xFFFF and
                    (character.isalpha() or unicodedata.category(character) == "Nd"))
                    for character in value[15:]))


def loader_overrides(inherited: str) -> str:
    """Keep unrelated Wine DLL rules and enforce the MelonLoader proxy rule.

    DLL groups are significant: replacing version must not drop a dinput8 rule
    from e.g. 'version,dinput8=n,b'. No shell parsing or evaluation is involved.
    """
    directives = []
    for raw_directive in inherited.split(";"):
        directive = raw_directive.strip()
        if not directive:
            continue
        if directive.count("=") != 1:
            raise ConfigurationError("WINEDLLOVERRIDES must contain DLL=order directives separated by semicolons.")
        group, order = directive.split("=", 1)
        names = [name.strip() for name in group.split(",")]
        if any(not name for name in names):
            raise ConfigurationError("WINEDLLOVERRIDES contains an empty DLL name.")
        remaining = [name for name in names
                     if name.lower().lstrip("*").removesuffix(".dll") != "version"]
        if len(remaining) == len(names):
            directives.append(directive)
        elif remaining:
            directives.append(",".join(remaining) + "=" + order.strip())
    directives.append("version=n,b")
    return ";".join(directives)


def validate_mod_installation(game: Path) -> None:
    for relative in ("version.dll", "Mods/SR2MP.dll", "Mods/Starlight.dll"):
        path = game / relative
        if not path.is_file() or path.stat().st_size == 0 or not path.resolve().is_relative_to(game):
            raise ConfigurationError(f"Required nonempty loader/mod file is missing inside SR2_GAME_DIR: {relative}")
    loader = game / "MelonLoader"
    if not loader.is_dir() or not loader.resolve().is_relative_to(game):
        raise ConfigurationError("Required MelonLoader directory is missing inside SR2_GAME_DIR.")


def load_configuration(environment: dict[str, str]) -> Configuration:
    game = absolute_path(environment.get("SR2_GAME_DIR", ""), "SR2_GAME_DIR")
    state = absolute_path(environment.get("SR2_STATE_DIR", ""), "SR2_STATE_DIR")
    if not game.is_dir() or not state.is_dir():
        raise ConfigurationError("Game and state directories must already exist.")
    executable = game / "SlimeRancher2.exe"
    if not executable.is_file() or not executable.resolve().is_relative_to(game):
        raise ConfigurationError("SlimeRancher2.exe must exist inside SR2_GAME_DIR.")
    with executable.open("rb") as stream:
        if stream.read(2) != b"MZ":
            raise ConfigurationError("SlimeRancher2.exe is not a Windows executable.")
    validate_mod_installation(game)
    loader_overrides(environment.get("WINEDLLOVERRIDES", ""))
    host_file = game / "UserData" / "MrgbbnHost" / "host.json"
    if not host_file.resolve().is_relative_to(game):
        raise ConfigurationError("The host configuration must stay inside the game directory.")
    try:
        if host_file.stat().st_size > 16384:
            raise ConfigurationError("host.json is larger than 16 KiB.")
        host = json_object(host_file)
    except (OSError, ValueError) as error:
        raise ConfigurationError(f"Cannot read valid host.json: {error}") from error
    if host.get("enabled") is not True:
        raise ConfigurationError("Set enabled to true explicitly in host.json before running.")
    fields = {"enabled", "autoLoadSave", "saveId", "port", "enableIPv6",
              "readinessTimeoutSeconds", "targetFrameRate"}
    if set(host) - fields:
        raise ConfigurationError("Unknown host.json setting(s): " + ", ".join(sorted(set(host) - fields)))
    for key in ("autoLoadSave", "enableIPv6"):
        if key in host and type(host[key]) is not bool:
            raise ConfigurationError(f"host.json {key} must be a boolean.")
    for key in ("port", "readinessTimeoutSeconds", "targetFrameRate"):
        if key in host and type(host[key]) is not int:
            raise ConfigurationError(f"host.json {key} must be a JSON integer.")
    save_id = host.get("saveId")
    if not valid_save_id(save_id):
        raise ConfigurationError("host.json requires an explicit saveId, without a path or .sav suffix.")
    integer(host.get("port", 1919), "host.json port", 1024, 65535)
    readiness = integer(host.get("readinessTimeoutSeconds", 180), "readinessTimeoutSeconds", 15, 1800)
    integer(host.get("targetFrameRate", 30), "targetFrameRate", 15, 120)
    shutdown = integer(environment.get("SR2_SHUTDOWN_SECONDS", "30"), "SR2_SHUTDOWN_SECONDS", 1, 120)
    save_stop = integer(environment.get("SR2_SAVE_STOP_SECONDS", "45"), "SR2_SAVE_STOP_SECONDS", 5, 120)
    if save_stop + 2 * shutdown + 10 > 170:
        raise ConfigurationError("Save-stop plus process-shutdown budgets exceed the service's 180-second stop limit.")
    runtime = environment.get("SR2_RUNTIME", "")
    if runtime not in ("wine", "proton"):
        raise ConfigurationError("SR2_RUNTIME must be wine or proton.")
    runtime_path = absolute_path(environment.get("SR2_RUNTIME_PATH", ""), "SR2_RUNTIME_PATH")
    if not runtime_path.is_file() or not os.access(runtime_path, os.X_OK):
        raise ConfigurationError("SR2_RUNTIME_PATH must be an executable file.")
    xvfb = None
    xvfb_setting = environment.get("SR2_USE_XVFB", "1")
    if xvfb_setting not in ("0", "1"):
        raise ConfigurationError("SR2_USE_XVFB must be 0 or 1.")
    if xvfb_setting == "1":
        xvfb = absolute_path(environment.get("SR2_XVFB_PATH", "/usr/bin/xvfb-run"), "SR2_XVFB_PATH")
        if not xvfb.is_file() or not os.access(xvfb, os.X_OK):
            raise ConfigurationError("SR2_XVFB_PATH must be an executable xvfb-run file.")
    elif not environment.get("DISPLAY") and not environment.get("WAYLAND_DISPLAY"):
        raise ConfigurationError("Without Xvfb, an existing DISPLAY or WAYLAND_DISPLAY is required.")
    steam_client = None
    if runtime == "proton":
        steam_client = absolute_path(environment.get("SR2_STEAM_CLIENT_DIR", ""), "SR2_STEAM_CLIENT_DIR")
        if not steam_client.is_dir():
            raise ConfigurationError("SR2_STEAM_CLIENT_DIR must be an existing Steam directory.")
    software = environment.get("SR2_SOFTWARE_RENDERING", "0")
    if software not in ("0", "1"):
        raise ConfigurationError("SR2_SOFTWARE_RENDERING must be 0 or 1.")
    headless = environment.get("SR2_HEADLESS", "0")
    if headless not in ("0", "1"):
        raise ConfigurationError("SR2_HEADLESS must be 0 or 1.")
    prefix = state / ("wine" if runtime == "wine" else "proton")
    if not prefix.resolve().is_relative_to(state):
        raise ConfigurationError("The dedicated runtime prefix must stay inside SR2_STATE_DIR.")
    return Configuration(game, state, runtime, runtime_path, xvfb, steam_client,
                         software == "1", save_id, readiness, shutdown,
                         save_stop_seconds=save_stop, headless=headless == "1")


def launch_command(config: Configuration) -> list[str]:
    command = [str(config.runtime_path)]
    if config.runtime == "proton":
        command.append("run")
    command.extend([str(config.game / "SlimeRancher2.exe"), "-screen-fullscreen", "0",
                    "-screen-width", "1280", "-screen-height", "720"])
    if config.headless:
        command.extend(["-batchmode", "-nographics"])
    if config.xvfb:
        command = [str(config.xvfb), "-a", "-s", "-screen 0 1280x720x24 -nolisten tcp"] + command
    return command


def launch_environment(config: Configuration, inherited: dict[str, str]) -> dict[str, str]:
    environment = dict(inherited)
    # Do not accidentally reuse the interactive user's normal Wine/Proton prefix.
    for key in ("WINEPREFIX", "STEAM_COMPAT_DATA_PATH", "STEAM_COMPAT_CLIENT_INSTALL_PATH"):
        environment.pop(key, None)
    environment.update({"SteamAppId": "1657630", "SteamGameId": "1657630"})
    # Official MelonLoader Wine/Proton launch requirement: load the game's native
    # version.dll proxy before Wine's builtin library, then allow builtin fallback.
    environment["WINEDLLOVERRIDES"] = loader_overrides(environment.get("WINEDLLOVERRIDES", ""))
    if config.runtime == "wine":
        environment["WINEPREFIX"] = str(config.state / "wine")
        environment.setdefault("WINEDEBUG", "-all")
    else:
        environment["STEAM_COMPAT_DATA_PATH"] = str(config.state / "proton")
        environment["STEAM_COMPAT_CLIENT_INSTALL_PATH"] = str(config.steam_client)
    if config.software_rendering:
        environment["LIBGL_ALWAYS_SOFTWARE"] = "1"
        # These flags request a WineD3D/software rendering experiment. They are
        # not evidence that the game supports CPU rendering or no-GPU operation.
        if config.runtime == "proton":
            environment["PROTON_USE_WINED3D"] = "1"
    return environment


def log(message: str) -> None:
    print(f"[sr2-host] {message}", flush=True)


def fresh_status(config: Configuration, run_id: str) -> dict | None:
    path = config.control / "status.json"
    try:
        data = json_object(path)
        if data.get("saveId") != config.save_id or data.get("runId") != run_id:
            return None
        return data
    except (OSError, ValueError):
        return None


def request_saved_stop(config: Configuration, run_id: str, process: subprocess.Popen) -> bool:
    """Ask the mod to save and quit; accept only this launch's explicit ack."""
    request_path = config.control / "stop.request"
    temporary_path = config.control / ("stop.request.tmp." + str(uuid.uuid4()))
    try:
        temporary_path.write_text(run_id, encoding="utf-8")
        temporary_path.replace(request_path)
    except OSError as error:
        log(f"Could not request an in-game saved stop: {error}")
        return False
    finally:
        try:
            temporary_path.unlink(missing_ok=True)
        except OSError:
            pass
    log("Requested in-game save and stop; waiting for this launch's confirmation.")
    deadline = time.monotonic() + config.save_stop_seconds
    while True:
        # Check the final on-disk status BEFORE checking process exit. The game
        # can acknowledge and exit between two polls; a zero exit alone is not
        # proof of a completed save.
        status = fresh_status(config, run_id)
        if status:
            if status.get("state") == "stopped" and status.get("shutdownSaveConfirmed") is True:
                log("The mod confirmed its save, flush and backup steps for this launch.")
                return True
            if status.get("state") in ("error", "failed", "faulted", "stopped"):
                log("The mod did not confirm a completed save; shutdown remains unconfirmed.")
                return False
        if process.poll() is not None:
            log("Game exited without a matching saved-stop confirmation.")
            return False
        if time.monotonic() >= deadline:
            log("Saved-stop timeout; no completed save has been confirmed.")
            return False
        time.sleep(0.1)


def terminate_process(process: subprocess.Popen, seconds: int, save_confirmed: bool = False) -> None:
    if save_confirmed and process.poll() is None:
        try:
            process.wait(timeout=seconds)
        except subprocess.TimeoutExpired:
            log("The mod confirmed saving, but runtime processes did not exit; terminating those processes.")
    if process.poll() is not None:
        # A wrapper may exit while Wine/Xvfb children still occupy its process
        # group. Clean that group on Linux even if its leader already exited.
        if os.name == "posix":
            try:
                os.killpg(process.pid, signal.SIGTERM)
            except ProcessLookupError:
                pass
        return
    if not save_confirmed:
        log("Stopping the game process WITHOUT a confirmed completed save; retain backups.")
    try:
        if os.name == "posix":
            os.killpg(process.pid, signal.SIGTERM)
        else:
            process.terminate()
        process.wait(timeout=seconds)
    except subprocess.TimeoutExpired:
        log("Shutdown timeout reached; forcing process termination.")
        if os.name == "posix":
            os.killpg(process.pid, signal.SIGKILL)
        else:
            process.kill()
        process.wait(timeout=10)
    except ProcessLookupError:
        pass


def supervise(config: Configuration, command: list[str], environment: dict[str, str],
              stop: threading.Event) -> int:
    run_id = str(uuid.uuid4())
    environment = dict(environment, MRGBBN_HOST_RUN_ID=run_id)
    deadline = time.monotonic() + config.readiness_seconds
    process = subprocess.Popen(command, cwd=config.game, env=environment,
                               start_new_session=(os.name == "posix"))
    ready = False
    save_confirmed = False
    last_state = None
    last_heartbeat = time.monotonic()
    try:
        while True:
            if stop.is_set():
                save_confirmed = request_saved_stop(config, run_id, process)
                return 0 if save_confirmed else 3
            exit_code = process.poll()
            if exit_code is not None:
                log(f"Game process exited with code {exit_code}.")
                # This is intended to stay running. An unrequested exit is a
                # failure even if Wine/the game returned 0, so systemd can retry.
                return exit_code if exit_code != 0 else 1
            status = fresh_status(config, run_id)
            if status:
                try:
                    status_age = time.time() - (config.control / "status.json").stat().st_mtime
                except OSError:
                    status_age = config.heartbeat_seconds + 1
                if status_age <= config.heartbeat_seconds:
                    last_heartbeat = time.monotonic()
                elif ready:
                    log("Hosting heartbeat expired; the game may be unresponsive.")
                    return 1
                state = str(status.get("state", ""))
                if state != last_state:
                    log(f"Mod state: {state}")
                    last_state = state
                if state.lower() == "hosting":
                    if not ready:
                        log("Mod reports hosting the selected save. Client connectivity is not yet verified.")
                    ready = True
                elif state.lower() in ("failed", "faulted", "error"):
                    log("The hosting extension reported a failure; consult its log.")
                    return 1
                elif ready:
                    log("The mod stopped reporting hosting; ending this host process.")
                    return 1
            elif ready and time.monotonic() - last_heartbeat > config.heartbeat_seconds:
                log("The hosting status disappeared or remained invalid.")
                return 1
            if not ready and time.monotonic() >= deadline:
                log("Readiness timeout: the selected world did not become a host.")
                return 1
            stop.wait(0.25)
    finally:
        terminate_process(process, config.shutdown_seconds, save_confirmed)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("check", "run"))
    arguments = parser.parse_args(argv)
    if sys.platform != "linux":
        parser.error("Deployment is supported on Linux only; tests may run on other platforms.")
    if os.geteuid() == 0:
        parser.error("Run this under the dedicated unprivileged sr2host account, never root.")
    try:
        config = load_configuration(dict(os.environ))
        command = launch_command(config)
        if arguments.action == "check":
            print(json.dumps({"game": str(config.game), "runtime": config.runtime,
                              "command": command, "saveId": config.save_id,
                              "readinessTimeoutSeconds": config.readiness_seconds,
                              "note": "Configuration check only; game, mod and network are untested."}, indent=2))
            return 0
        import fcntl
        # Lock the game's control directory, not only the runtime state directory,
        # so a second runner cannot open the same save with another Wine prefix.
        with (config.control / "runner.lock").open("a") as lock:
            try:
                fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError as error:
                raise ConfigurationError("Another runner already owns this game directory.") from error
            (config.state / config.runtime).mkdir(exist_ok=True)
            stop = threading.Event()
            for signum in (signal.SIGTERM, signal.SIGINT):
                signal.signal(signum, lambda _signum, _frame: stop.set())
            log("Starting the full game host. This is not a standalone dedicated server.")
            return supervise(config, command, launch_environment(config, dict(os.environ)), stop)
    except (ConfigurationError, OSError, subprocess.SubprocessError) as error:
        log(f"Cannot run: {error}")
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
