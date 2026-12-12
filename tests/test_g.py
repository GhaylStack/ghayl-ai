"""No browser, model server, network or real credentials required."""
from contextlib import ExitStack, redirect_stderr, redirect_stdout
import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import g


class CliTests(unittest.TestCase):
    def setUp(self):
        context = ExitStack()
        self.addCleanup(context.close)
        self.root = Path(context.enter_context(tempfile.TemporaryDirectory()))
        context.enter_context(patch.object(g, "ROOT", self.root))
        context.enter_context(patch.object(g, "NATIVE", self.root / "scripts/run-native.py"))
        context.enter_context(patch.dict(os.environ, {}, clear=True))
        self.stdout = context.enter_context(redirect_stdout(io.StringIO()))
        self.stderr = context.enter_context(redirect_stderr(io.StringIO()))
        self.browser = context.enter_context(patch.object(g.webbrowser, "open_new_tab"))
        self.probe = context.enter_context(patch.object(g.subprocess, "run"))
        self.probe.return_value = subprocess.CompletedProcess([], 0, b"private-marker")
        self.start = context.enter_context(patch.object(g.subprocess, "Popen"))
        self.which = context.enter_context(patch.object(g.shutil, "which", side_effect=lambda name: name))
        self.tty = context.enter_context(patch.object(g.sys, "stdin"))
        self.tty.isatty.return_value = False
        self.prompt = context.enter_context(patch.object(g.getpass, "getpass", return_value="private-marker"))

    def tearDown(self):
        self.assertNotIn("private-marker", self.stdout.getvalue() + self.stderr.getvalue())

    def prepare(self, built=False):
        files = ["scripts/run-native.py", "deploy/local/.env", ".data/models/ghayl.gguf",
                 ".data/models/embedding.gguf"]
        if built:
            files.append("clients/dashboard/node_modules/vite/bin/vite.js")
            for name in ("GhaylAI.Api", "GhaylAI.DbMigrator"):
                files.append(f"src/Host/{name}/bin/Debug/net11.0/{name}.dll")
        for filename in files:
            file = self.root / filename
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_text("private-marker", encoding="utf8")
        os.environ[g.DB] = "private-marker"

    def test_no_command_and_help_do_not_probe(self):
        for args in ([], ["--help"], ["run", "--help", "--lang", "en"]):
            self.assertEqual(g.main(args), 0)
        self.assertIn("غيل", self.stdout.getvalue())
        self.assertIn("Ghayl AI", self.stdout.getvalue())
        self.probe.assert_not_called()
        self.start.assert_not_called()

    def test_demo_in_both_languages_never_starts_services(self):
        self.assertEqual(g.main(["demo"]), 0)
        self.browser.assert_called_with("https://ghaylstack.github.io/ghayl-ai/ar/demo/")
        self.assertEqual(g.main(["--lang", "en", "demo"]), 0)
        self.browser.assert_called_with("https://ghaylstack.github.io/ghayl-ai/en/demo/")
        self.browser.reset_mock()
        self.assertEqual(g.main(["demo", "--lang", "en", "--no-open"]), 0)
        self.browser.assert_not_called()
        self.probe.assert_not_called()
        self.start.assert_not_called()

    def test_demo_prints_link_when_browser_unavailable(self):
        self.browser.side_effect = OSError("private-marker")
        self.assertEqual(g.main(["demo"]), 0)
        self.assertIn("/ar/demo/", self.stdout.getvalue())

    def test_invalid_usage_does_not_echo_arguments(self):
        for args in (["private-marker"], ["demo", "--build"], ["run", "--no-build", "--build"],
                     ["doctor", "--no-open"], ["demo", "--lang", "private-marker"]):
            self.assertEqual(g.main(args), 2)
        self.probe.assert_not_called()
        self.start.assert_not_called()

    def test_doctor_lists_unmet_prerequisites_without_installing(self):
        self.which.side_effect = lambda name: None
        self.assertEqual(g.main(["doctor", "--lang", "en"]), 2)
        for item in (".NET", "Node.js", "llama-server", "prepare-local.py", g.DB):
            self.assertIn(item, self.stderr.getvalue())
        self.probe.assert_not_called()
        self.prompt.assert_not_called()

    def test_lexical_doctor_uses_native_check_without_embeddings(self):
        self.prepare()
        (self.root / ".data/models/embedding.gguf").unlink()
        self.assertEqual(g.main(["doctor", "--retrieval-mode", "lexical"]), 0)
        command = self.probe.call_args.args[0]
        self.assertEqual(command[:2], [sys.executable, str(g.NATIVE)])
        self.assertIn("--check", command)
        self.assertIn("--llama-server", command)
        self.assertNotIn("private-marker", command)
        self.start.assert_not_called()

    def test_missing_build_does_not_trigger_automatic_restore(self):
        self.prepare()
        self.assertEqual(g.main(["run"]), 2)
        self.assertIn("--build", self.stderr.getvalue())
        self.probe.assert_not_called()
        self.start.assert_not_called()

    def test_failed_preflight_does_not_start_or_print_child_output(self):
        self.prepare(True)
        self.probe.return_value = subprocess.CompletedProcess([], 1, b"private-marker Loopback port 5174 unavailable.")
        self.assertEqual(g.main(["run"]), 1)
        self.assertIn("5174", self.stderr.getvalue())
        self.start.assert_not_called()

    def test_check_and_backup_flags_always_exit_before_launch(self):
        self.prepare()
        for flags in (["--check"], ["--check-backup", "folder with spaces/backup.dump"]):
            self.assertEqual(g.main(["run", *flags]), 0)
            self.assertIn(flags[-1], self.probe.call_args.args[0])
        self.start.assert_not_called()

    def test_run_preserves_native_options_and_redacts_child_logs(self):
        self.prepare(True)
        child = self.start.return_value.__enter__.return_value
        child.stdout = [b"private-marker", b"[migrator] finished successfully. private-marker",
                        b"Ghayl AI: http://localhost:5174 private-marker"]
        child.wait.return_value = 0
        flags = ["--llama-server", "folder with spaces/server", "--chat-gpu-layers", "0",
                 "--embedding-profile", "E5", "--reasoning-budget", "10", "--seed-demo"]
        self.assertEqual(g.main(["run", *flags, "--lang", "en"]), 0)
        command = self.start.call_args.args[0]
        self.assertEqual(command[2:], [*flags, "--no-build"])
        self.assertEqual(self.probe.call_args.args[0], command + ["--check"])
        self.assertIn("Database ready", self.stdout.getvalue())
        self.assertIn("localhost:5174", self.stdout.getvalue())
        self.assertIn("admin@acme.com", self.stdout.getvalue())

    def test_build_requires_explicit_flag_and_uses_hidden_database_prompt(self):
        self.prepare()
        del os.environ[g.DB]
        self.tty.isatty.return_value = True
        child = self.start.return_value.__enter__.return_value
        child.stdout = []
        child.wait.return_value = 1
        self.assertEqual(g.main(["run", "--build"]), 1)
        self.prompt.assert_called_once()
        command = self.start.call_args.args[0]
        self.assertNotIn("--no-build", command)
        self.assertNotIn("--build", command)
        self.assertNotIn("private-marker", command)
        self.assertEqual(self.start.call_args.kwargs["env"][g.DB], "private-marker")
        self.assertNotIn(g.DB, os.environ)
