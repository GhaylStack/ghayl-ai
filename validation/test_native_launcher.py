"""Synthetic launcher checks. No live database, models or external services."""
import contextlib
import importlib.util
import io
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("run_native", ROOT / "scripts/run-native.py")
launcher = importlib.util.module_from_spec(spec)
spec.loader.exec_module(launcher)


class NativeLauncherTests(unittest.TestCase):
    def setUp(self):
        stack = contextlib.ExitStack()
        self.addCleanup(stack.close)
        self.root = Path(stack.enter_context(tempfile.TemporaryDirectory()))
        stack.enter_context(patch.object(launcher, "ROOT", self.root))
        stack.enter_context(patch.dict(os.environ, {
            "DatabaseOptions__ConnectionString": "private-marker",
            "Knowledge__Ocr__Enabled": "false",
        }, clear=True))
        self.private = self.root / "deploy/local/.env"
        self.private.parent.mkdir(parents=True)
        self.private.write_text("JWT_SIGNING_KEY=a=b\nDEMO_PASSWORD=x\nHANGFIRE_PASSWORD=y\n")
        models = self.root / ".data/models"
        models.mkdir(parents=True)
        self.embedding = models / "embedding.gguf"
        for file in (models / "ghayl.gguf", self.embedding):
            file.write_bytes(b"GGUFsynthetic")
        stack.enter_context(patch.object(launcher.shutil, "which", side_effect=lambda name: name))
        self.run = stack.enter_context(patch.object(launcher.subprocess, "run"))
        self.run.return_value.stdout = b"11.0.101\n"
        self.socket = stack.enter_context(patch.object(socket, "socket"))
        self.bind = self.socket.return_value.__enter__.return_value.bind
        self.stdout = stack.enter_context(contextlib.redirect_stdout(io.StringIO()))
        self.stderr = stack.enter_context(contextlib.redirect_stderr(io.StringIO()))

    def launch(self, *flags):
        with patch.object(sys, "argv", ["run-native.py", "--llama-server", sys.executable, *flags]):
            launcher.main()

    def test_check_only_runs_version_probes_and_releases_ports(self):
        self.launch("--check")
        self.assertEqual(self.run.call_count, 4)
        for call in self.run.call_args_list:
            self.assertNotIn("private-marker", call.kwargs["env"].values())
            self.assertNotIn("apply", call.args[0])
        self.assertEqual([c.args[0][1] for c in self.bind.call_args_list], [5080, 5174, 8099, 8100])
        self.assertNotIn("private-marker", self.stdout.getvalue())

    def test_backup_check_implies_dry_run_and_suppresses_archive_metadata(self):
        backup = self.root / "archive with spaces.dump"
        backup.touch()
        self.launch("--check-backup", str(backup))
        call = self.run.call_args
        self.assertEqual(call.args[0], ["pg_restore", "--list", str(backup.resolve())])
        self.assertEqual(call.kwargs["stdout"], subprocess.DEVNULL)

    def test_bad_archive_blocks_upgrade_without_revealing_details(self):
        archive = self.root / "sample.dump"
        archive.touch()
        self.run.side_effect = [self.run.return_value] * 4 + [subprocess.CalledProcessError(1, "private-marker")]
        with self.assertRaisesRegex(RuntimeError, "pg_restore") as failure:
            self.launch("--check-backup", str(archive))
        self.assertNotIn("private-marker", str(failure.exception))

    def test_lexical_mode_omits_embedding_model_and_port(self):
        self.embedding.unlink()
        self.launch("--check", "--retrieval-mode", "lexical")
        self.assertEqual(self.bind.call_count, 3)

    def test_malformed_settings_do_not_leak_input(self):
        self.private.write_text("private-marker\n")
        with self.assertRaises(SystemExit):
            self.launch("--check")
        self.assertIn("line 1", self.stderr.getvalue())
        self.assertNotIn("private-marker", self.stderr.getvalue())
        self.run.assert_not_called()

    def test_invalid_model_stops_before_build(self):
        self.embedding.write_bytes(b"<html>")
        with self.assertRaises(SystemExit):
            self.launch()
        self.assertIn("GGUF", self.stderr.getvalue())
        self.run.assert_not_called()

    def test_missing_artifacts_block_no_build(self):
        with self.assertRaises(SystemExit):
            self.launch("--no-build")
        self.assertIn("without --no-build", self.stderr.getvalue())
        self.run.assert_not_called()

    def test_port_in_use_reports_the_port(self):
        self.bind.side_effect = OSError()
        with self.assertRaisesRegex(RuntimeError, "5080"):
            self.launch("--check")

    def test_windows_environment_case_does_not_expose_secrets(self):
        source = {key.upper(): "private-marker" for key in launcher.PRIVATE_KEYS}
        source.update({"Path": "tools", "Seed__DemoPassword": "private-marker"})
        self.assertEqual(launcher.tool_environment(source), {"Path": "tools"})

    def test_migrator_receives_connection_and_operator_overrides(self):
        def stop_at_migration(command, **kwargs):
            if "apply" in command:
                env = {key.upper(): value for key, value in kwargs["env"].items()}
                self.assertEqual(env["DATABASEOPTIONS__CONNECTIONSTRING"], "private-marker")
                self.assertEqual(env["KNOWLEDGE__OCR__ENABLED"], "false")
                self.assertEqual(env["JWTOPTIONS__SIGNINGKEY"], "a=b")
                raise RuntimeError("test stopped at migration")
            self.assertNotIn("private-marker", kwargs["env"].values())
        self.run.side_effect = stop_at_migration
        with self.assertRaisesRegex(RuntimeError, "test stopped at migration"):
            self.launch()


if __name__ == "__main__":
    unittest.main()
