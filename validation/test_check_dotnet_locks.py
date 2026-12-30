import os
from pathlib import Path
import subprocess
import tempfile
import unittest

from check_dotnet_locks import check_locks


LOCK = '{"version": 2,\n "dependencies": {"net11.0": {}}}\n'


class DotnetLockTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.git("init", "-q")
        (self.root / ".gitattributes").write_text("*.json text\n")
        self.lock = self.root / "src/Test project/packages.lock.json"
        self.lock.parent.mkdir(parents=True)
        self.lock.with_name("App.csproj").write_text("<Project />")
        (self.root / "src/GhaylAI.slnx").write_text(
            r'<Solution><Folder Name="/Apps/"><Project Path="Test project\App.csproj" /></Folder></Solution>')
        self.lock.write_text(LOCK)
        self.commit()

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.root, check=True, capture_output=True)

    def commit(self):
        self.git("add", "-A")
        self.git("-c", "user.name=GhaylStack Independent Engineering",
                 "-c", "user.email=engineering@ghaylstack.invalid",
                 "commit", "--no-gpg-sign", "-qm", "Test fixture")

    def test_only_solution_and_explicit_restore_targets(self):
        extra = "samples/Other.csproj"
        (self.root / "samples").mkdir()
        (self.root / extra).write_text("<Project />")
        self.commit()
        self.assertEqual(check_locks(self.root, ["src/Test project/App.csproj"]), 1)
        with self.assertRaisesRegex(ValueError, "packages.lock.json"):
            check_locks(self.root, [extra])
        (self.root / "samples/packages.lock.json").write_text(LOCK)
        self.commit()
        self.assertEqual(check_locks(self.root, [extra]), 2)

    def test_deleted_missing_untracked_and_staged_new_lock(self):
        self.lock.unlink()
        with self.assertRaisesRegex(ValueError, "packages.lock.json"):
            check_locks(self.root)
        self.commit()
        with self.assertRaisesRegex(ValueError, "must be committed"):
            check_locks(self.root)
        self.lock.write_text(LOCK)
        with self.assertRaisesRegex(ValueError, "must be committed"):
            check_locks(self.root)
        self.git("add", "-A")
        with self.assertRaisesRegex(ValueError, "unchanged"):
            check_locks(self.root)

    def test_edited_and_staged_lock_even_if_worktree_matches_head(self):
        self.lock.write_text(LOCK + "\n")
        with self.assertRaisesRegex(ValueError, "unchanged"):
            check_locks(self.root)
        self.git("add", "-A")
        self.lock.write_text(LOCK)
        with self.assertRaisesRegex(ValueError, "unchanged"):
            check_locks(self.root)

    def test_ignoring_worktree_changes_in_git_does_not_hide_lock_edits(self):
        for flag in ("assume-unchanged", "skip-worktree"):
            with self.subTest(flag=flag):
                self.git("update-index", f"--{flag}", "--", self.lock)
                self.lock.write_text(LOCK.replace("net11.0", "net10.0"))
                self.git("diff", "--exit-code", "HEAD")
                with self.assertRaisesRegex(ValueError, "unchanged"):
                    check_locks(self.root)
                self.lock.write_text(LOCK)
                self.git("update-index", f"--no-{flag}", "--", self.lock)

    def test_redirected_project_directory_is_rejected_even_with_identical_contents(self):
        parent = self.lock.parent
        actual = parent.rename(self.root / "other")
        if os.name == "nt":
            # Junctions require no symlink privilege on Windows.
            import _winapi
            _winapi.CreateJunction(str(actual), str(parent))
        else:
            parent.symlink_to(actual, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "link|junction"):
            check_locks(self.root)

    def test_native_windows_line_endings_only(self):
        self.git("update-index", "--assume-unchanged", "--", self.lock)
        self.lock.write_bytes(LOCK.encode())
        self.assertEqual(check_locks(self.root), 1)
        self.lock.write_bytes(LOCK.replace("\n", "\r\n").encode())
        if os.name == "nt":
            self.assertEqual(check_locks(self.root), 1)
        else:
            with self.assertRaisesRegex(ValueError, "unchanged"):
                check_locks(self.root)
        for invalid in (LOCK.replace("\n", "\r\r\n"), LOCK.replace("\n", "\r\n", 1)):
            self.lock.write_bytes(invalid.encode())
            with self.assertRaisesRegex(ValueError, "unchanged"):
                check_locks(self.root)

    def test_committed_damaged_lock(self):
        for content in ("{", "{}", '{"version": 2, "dependencies": {}}'):
            with self.subTest(content=content):
                self.lock.write_text(content)
                self.commit()
                with self.assertRaisesRegex(ValueError, "Invalid .*packages.lock.json"):
                    check_locks(self.root)
