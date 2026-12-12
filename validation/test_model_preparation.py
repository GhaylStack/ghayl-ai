"""Installer data-preservation tests using small local stand-ins, never real weights."""
import contextlib
import hashlib
import importlib.util
import io
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("prepare_local", ROOT / "scripts/prepare-local.py")
prepare = importlib.util.module_from_spec(spec)
spec.loader.exec_module(prepare)


def sha(content):
    return hashlib.sha256(content).hexdigest()


class ModelPreparationTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)
        self.model = self.root / "ghayl.gguf"
        self.old, self.new = b"earlier pinned model", b"new pinned model"
        self.source = self.root / "candidate.bin"
        self.source.write_bytes(self.new)
        self.backup = self.model.with_name(f"ghayl.previous-{sha(self.old)[:12]}.gguf")
        self.mapping = patch.dict(prepare.PREVIOUS_BUNDLED_MODELS, {"ghayl.gguf": {sha(self.old)}}, clear=True)
        self.mapping.start()
        self.addCleanup(self.mapping.stop)

    def install(self, **kwargs):
        with contextlib.redirect_stdout(io.StringIO()):
            prepare.prepare_model(self.model, self.source.as_uri(), sha(self.new), "test model", **kwargs)

    def test_verified_existing_model_needs_no_download(self):
        self.model.write_bytes(self.new)
        with patch.object(prepare.urllib.request, "urlretrieve", side_effect=AssertionError("unexpected download")):
            self.install()
        self.assertEqual(self.model.read_bytes(), self.new)

    def test_custom_model_is_preserved_even_with_upgrade_requested(self):
        custom = b"operator custom model"
        self.model.write_bytes(custom)
        with self.assertRaises(SystemExit):
            self.install(upgrade_bundled=True)
        self.assertEqual(self.model.read_bytes(), custom)
        self.assertFalse(self.backup.exists())

    def test_upgrade_preserves_recognized_model_and_verifies_replacement(self):
        self.model.write_bytes(self.old)
        self.install(upgrade_bundled=True)
        self.assertEqual(self.model.read_bytes(), self.new)
        self.assertEqual(self.backup.read_bytes(), self.old)
        self.assertFalse(list(self.root.glob(".*.download")))

    def test_bad_download_keeps_current_model_at_original_path(self):
        self.model.write_bytes(self.old)
        self.source.write_bytes(b"incomplete or corrupt model")
        with self.assertRaises(SystemExit):
            self.install(upgrade_bundled=True)
        self.assertEqual(self.model.read_bytes(), self.old)
        self.assertFalse(self.backup.exists())
        self.assertFalse(list(self.root.glob(".*.download")))

    def test_broken_custom_link_is_never_replaced(self):
        try:
            self.model.symlink_to(self.root / "custom-offline-volume.gguf")
        except OSError as error:
            if getattr(error, "winerror", None) != 1314:
                raise
            self.skipTest("Windows denied symlink creation. Run this fixture on Linux or with Developer Mode.")
        with self.assertRaises(SystemExit):
            self.install(upgrade_bundled=True)
        self.assertTrue(self.model.is_symlink())
        self.assertFalse(self.model.exists())

    def test_existing_backup_is_not_overwritten(self):
        self.model.write_bytes(self.old)
        self.backup.write_bytes(b"previous operator backup")
        with self.assertRaises(SystemExit):
            self.install(upgrade_bundled=True)
        self.assertEqual(self.model.read_bytes(), self.old)
        self.assertEqual(self.backup.read_bytes(), b"previous operator backup")

    def test_failed_replacement_restores_current_model(self):
        self.model.write_bytes(self.old)
        with patch.object(Path, "replace", side_effect=OSError("simulated atomic replacement failure")):
            with self.assertRaises(OSError):
                self.install(upgrade_bundled=True)
        self.assertEqual(self.model.read_bytes(), self.old)
        self.assertFalse(self.backup.exists())
        self.assertFalse(list(self.root.glob(".*.download")))


if __name__ == "__main__":
    unittest.main()
