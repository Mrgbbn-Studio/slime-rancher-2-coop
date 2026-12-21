"""Portable runner tests. These never start Wine, Steam, or the real game."""

from dataclasses import replace
from contextlib import redirect_stdout
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest.mock import Mock


SPEC = importlib.util.spec_from_file_location("sr2_host_runner", Path(__file__).with_name("sr2-host.py"))
runner = importlib.util.module_from_spec(SPEC)
sys.modules[SPEC.name] = runner
SPEC.loader.exec_module(runner)


class RunnerTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name).resolve()
        self.game = self.root / "game space;literal"
        self.game.mkdir()
        (self.game / "SlimeRancher2.exe").write_bytes(b"MZ_test_fixture_only")
        (self.game / "MelonLoader").mkdir()
        (self.game / "Mods").mkdir()
        for relative in ("version.dll", "Mods/SR2MP.dll", "Mods/Starlight.dll"):
            (self.game / relative).write_bytes(b"MZ_test_fixture_only")
        self.control = self.game / "UserData" / "MrgbbnHost"
        self.control.mkdir(parents=True)
        self.state = self.root / "state"
        self.state.mkdir()
        self.host = {"enabled": True, "saveId": "20260722122725_36", "port": 1919,
                     "readinessTimeoutSeconds": 180}
        self.write_host()
        self.environment = {
            "SR2_GAME_DIR": str(self.game), "SR2_STATE_DIR": str(self.state),
            "SR2_RUNTIME": "wine", "SR2_RUNTIME_PATH": sys.executable,
            "SR2_USE_XVFB": "0", "DISPLAY": ":test",
        }

    def write_host(self):
        (self.control / "host.json").write_text(json.dumps(self.host), encoding="utf-8")

    def config(self):
        return runner.load_configuration(self.environment)

    def test_explicit_enable_and_save_required(self):
        for enabled in (False, None, 1, "true"):
            with self.subTest(enabled=enabled):
                self.host["enabled"] = enabled
                self.write_host()
                with self.assertRaises(runner.ConfigurationError):
                    self.config()
        self.host["enabled"] = True
        for save_id in ("", "../save", "C:\\save", "save.sav", None):
            with self.subTest(save=save_id):
                self.host["saveId"] = save_id
                self.write_host()
                with self.assertRaises(runner.ConfigurationError):
                    self.config()

    def test_configuration_rejects_bad_types_and_bounds(self):
        for port in (0, 1023, 65536, True, 1919.5, "01919", "1919"):
            with self.subTest(port=port):
                self.host["port"] = port
                self.write_host()
                with self.assertRaises(runner.ConfigurationError):
                    self.config()

    def test_named_save_supports_spaces_and_unicode_letters(self):
        self.host["saveId"] = "20260722122725_Meine schöne Welt"
        self.write_host()
        self.assertEqual(self.config().save_id, self.host["saveId"])
        self.assertFalse(runner.valid_save_id("20260722122725_Welt_0"))
        self.assertFalse(runner.valid_save_id("20260722122725_Welt.0"))

    def test_unknown_or_duplicate_config_is_rejected(self):
        self.host["targetFramRate"] = 30
        self.write_host()
        with self.assertRaises(runner.ConfigurationError):
            self.config()
        (self.control / "host.json").write_text('{"enabled":false,"enabled":true}', encoding="utf-8")
        with self.assertRaises(runner.ConfigurationError):
            self.config()

    def test_proton_requires_existing_steam_directory(self):
        self.environment["SR2_RUNTIME"] = "proton"
        with self.assertRaises(runner.ConfigurationError):
            self.config()
        self.environment["SR2_STEAM_CLIENT_DIR"] = str(self.root)
        config = self.config()
        self.assertEqual(runner.launch_command(config)[1], "run")

    def test_command_is_argv_and_preserves_literal_path(self):
        config = self.config()
        command = runner.launch_command(config)
        self.assertEqual(command[1], str(self.game / "SlimeRancher2.exe"))
        self.assertIn("game space;literal", command[1])
        self.assertNotIn("-batchmode", command)
        self.assertNotIn("-nographics", command)

    def test_dedicated_prefix_overrides_inherited_prefix(self):
        config = self.config()
        environment = runner.launch_environment(config, {
            "WINEPREFIX": "/someone/elses/prefix", "STEAM_COMPAT_DATA_PATH": "/someone/elses/proton",
        })
        self.assertEqual(environment["WINEPREFIX"], str(self.state / "wine"))
        self.assertNotIn("STEAM_COMPAT_DATA_PATH", environment)

    def test_headless_requires_explicit_opt_in_for_both_runtimes(self):
        for runtime in ("wine", "proton"):
            self.environment.update(SR2_RUNTIME=runtime, SR2_STEAM_CLIENT_DIR=str(self.root))
            for value in ("0", "1"):
                self.environment["SR2_HEADLESS"] = value
                command = runner.launch_command(self.config())
                self.assertEqual("-batchmode" in command, value == "1")
                self.assertEqual("-nographics" in command, value == "1")
            for value in ("yes", "true", "", "2"):
                self.environment["SR2_HEADLESS"] = value
                with self.assertRaises(runner.ConfigurationError):
                    self.config()

    def test_loader_override_is_added_for_wine_and_proton(self):
        for runtime in ("wine", "proton"):
            with self.subTest(runtime=runtime):
                config = replace(self.config(), runtime=runtime, steam_client=self.root)
                environment = runner.launch_environment(config, {})
                self.assertEqual(environment["WINEDLLOVERRIDES"], "version=n,b")

    def test_loader_override_preserves_other_and_grouped_dll_rules(self):
        examples = {
            "dxgi=n;dinput8=n,b": "dxgi=n;dinput8=n,b;version=n,b",
            "version=b;dxgi=n": "dxgi=n;version=n,b",
            "version,dinput8=b,n;mscoree=": "dinput8=b,n;mscoree=;version=n,b",
            "*VERSION.DLL=b;version=n;mshtml=": "mshtml=;version=n,b",
            " version , dinput8 = b , n ; versionhelper=b; ": "dinput8=b , n;versionhelper=b;version=n,b",
        }
        for value, expected in examples.items():
            with self.subTest(overrides=value):
                self.assertEqual(runner.loader_overrides(value), expected)

    def test_malformed_override_fails_configuration_check(self):
        for value in ("version", "version,,dxgi=n", "version=n=b"):
            with self.subTest(overrides=value):
                self.environment["WINEDLLOVERRIDES"] = value
                with self.assertRaises(runner.ConfigurationError):
                    self.config()

    def test_missing_loader_or_mod_file_fails_before_launch(self):
        for relative in ("version.dll", "Mods/SR2MP.dll", "Mods/Starlight.dll"):
            with self.subTest(missing=relative):
                path = self.game / relative
                path.unlink()
                with self.assertRaisesRegex(runner.ConfigurationError, relative.replace(".", r"\.")):
                    self.config()
                path.write_bytes(b"MZ_test_fixture_only")
        (self.game / "MelonLoader").rmdir()
        with self.assertRaisesRegex(runner.ConfigurationError, "MelonLoader"):
            self.config()

    def test_empty_loader_proxy_fails_before_launch(self):
        (self.game / "version.dll").write_bytes(b"")
        with self.assertRaises(runner.ConfigurationError):
            self.config()

    def test_xvfb_requires_installed_executable(self):
        self.environment.update(SR2_USE_XVFB="1", SR2_XVFB_PATH=str(self.root / "missing"))
        with self.assertRaises(runner.ConfigurationError):
            self.config()

    def test_wrong_game_file_rejected(self):
        (self.game / "SlimeRancher2.exe").write_bytes(b"not a PE file")
        with self.assertRaises(runner.ConfigurationError):
            self.config()

    def test_status_requires_current_run_and_selected_save(self):
        config = self.config()
        status = {"state": "hosting", "runId": "old-run", "saveId": config.save_id}
        path = self.control / "status.json"
        path.write_text(json.dumps(status), encoding="utf-8")
        self.assertIsNone(runner.fresh_status(config, "current-run"))
        status["runId"] = "current-run"
        status["saveId"] = "another_save"
        path.write_text(json.dumps(status), encoding="utf-8")
        self.assertIsNone(runner.fresh_status(config, "current-run"))
        status["saveId"] = config.save_id
        path.write_text(json.dumps(status), encoding="utf-8")
        self.assertEqual(runner.fresh_status(config, "current-run")["state"], "hosting")

    def test_launcher_exit_without_readiness_fails(self):
        config = replace(self.config(), readiness_seconds=2)
        code = runner.supervise(config, [sys.executable, "-c", "pass"], dict(os.environ), threading.Event())
        self.assertEqual(code, 1)

    def test_unrequested_clean_exit_after_readiness_is_restartable_failure(self):
        config = replace(self.config(), readiness_seconds=3)
        script = (
            "import json, os, pathlib, time; "
            "p=pathlib.Path('UserData/MrgbbnHost/status.json'); "
            f"p.write_text(json.dumps({{'state':'hosting','saveId':{config.save_id!r},"
            "'runId':os.environ['MRGBBN_HOST_RUN_ID']})); time.sleep(0.7)"
        )
        code = runner.supervise(config, [sys.executable, "-c", script], dict(os.environ), threading.Event())
        self.assertEqual(code, 1)

    def test_missing_heartbeat_terminates_unresponsive_game(self):
        config = replace(self.config(), readiness_seconds=3, heartbeat_seconds=0.4, shutdown_seconds=1)
        script = (
            "import json, os, pathlib, time; "
            "p=pathlib.Path('UserData/MrgbbnHost/status.json'); "
            f"p.write_text(json.dumps({{'state':'hosting','saveId':{config.save_id!r},"
            "'runId':os.environ['MRGBBN_HOST_RUN_ID']})); time.sleep(60)"
        )
        started = time.monotonic()
        code = runner.supervise(config, [sys.executable, "-c", script], dict(os.environ), threading.Event())
        self.assertEqual(code, 1)
        self.assertLess(time.monotonic() - started, 5)

    def test_missing_readiness_times_out_and_terminates_child(self):
        config = replace(self.config(), readiness_seconds=0.25, shutdown_seconds=1)
        started = time.monotonic()
        code = runner.supervise(config, [sys.executable, "-c", "import time; time.sleep(60)"],
                                dict(os.environ), threading.Event())
        self.assertEqual(code, 1)
        self.assertLess(time.monotonic() - started, 5)

    def test_explicit_stop_without_confirmation_is_reported_as_failure(self):
        config = replace(self.config(), readiness_seconds=3, shutdown_seconds=1, save_stop_seconds=0.2)
        stop = threading.Event()
        timer = threading.Timer(0.25, stop.set)
        timer.start()
        self.addCleanup(timer.cancel)
        output = io.StringIO()
        with redirect_stdout(output):
            code = runner.supervise(config, [sys.executable, "-c", "import time; time.sleep(60)"],
                                    dict(os.environ), stop)
        self.assertEqual(code, 3)
        self.assertIn("Saved-stop timeout", output.getvalue())
        self.assertNotIn("The mod confirmed its save", output.getvalue())

    def test_matching_saved_stop_ack_and_game_exit_succeed(self):
        config = replace(self.config(), readiness_seconds=3, shutdown_seconds=1, save_stop_seconds=2)
        script = "\n".join([
            "import json, os, pathlib, time",
            "control=pathlib.Path('UserData/MrgbbnHost')",
            "run_id=os.environ['MRGBBN_HOST_RUN_ID']",
            f"status={{'state':'hosting','saveId':{config.save_id!r},'runId':run_id}}",
            "(control/'status.json').write_text(json.dumps(status))",
            "while not (control/'stop.request').exists(): time.sleep(0.02)",
            "assert (control/'stop.request').read_text() == run_id",
            "status.update(state='stopped',shutdownSaveConfirmed=True)",
            "(control/'status.json').write_text(json.dumps(status))",
        ])
        stop = threading.Event()
        timer = threading.Timer(0.3, stop.set)
        timer.start()
        self.addCleanup(timer.cancel)
        output = io.StringIO()
        with redirect_stdout(output):
            code = runner.supervise(config, [sys.executable, "-c", script], dict(os.environ), stop)
        self.assertEqual(code, 0)
        self.assertIn("The mod confirmed its save, flush and backup steps", output.getvalue())
        self.assertNotIn("WITHOUT a confirmed", output.getvalue())

    def test_saved_stop_inspects_final_ack_after_process_exit(self):
        config = replace(self.config(), save_stop_seconds=0.1)
        status = {"state": "stopped", "runId": "current-run", "saveId": config.save_id,
                  "shutdownSaveConfirmed": True}
        (self.control / "status.json").write_text(json.dumps(status), encoding="utf-8")
        exited_process = Mock()
        exited_process.poll.return_value = 0
        self.assertTrue(runner.request_saved_stop(config, "current-run", exited_process))

    def test_saved_stop_rejects_stale_ack_even_after_clean_exit(self):
        config = replace(self.config(), save_stop_seconds=0.1)
        status = {"state": "stopped", "runId": "previous-run", "saveId": config.save_id,
                  "shutdownSaveConfirmed": True}
        (self.control / "status.json").write_text(json.dumps(status), encoding="utf-8")
        exited_process = Mock()
        exited_process.poll.return_value = 0
        self.assertFalse(runner.request_saved_stop(config, "current-run", exited_process))

    def test_saved_stop_rejects_failed_save_and_non_boolean_ack(self):
        config = replace(self.config(), save_stop_seconds=0.1)
        for state, acknowledged in (("error", False), ("stopped", "true"), ("stopped", 1)):
            with self.subTest(state=state, acknowledged=acknowledged):
                status = {"state": state, "runId": "current-run", "saveId": config.save_id,
                          "shutdownSaveConfirmed": acknowledged}
                (self.control / "status.json").write_text(json.dumps(status), encoding="utf-8")
                process = Mock()
                process.poll.return_value = None
                self.assertFalse(runner.request_saved_stop(config, "current-run", process))

    def test_malformed_status_is_not_readiness(self):
        config = self.config()
        (self.control / "status.json").write_text("{partial", encoding="utf-8")
        self.assertIsNone(runner.fresh_status(config, "any"))


if __name__ == "__main__":
    unittest.main()
