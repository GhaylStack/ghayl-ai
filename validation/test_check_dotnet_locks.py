from pathlib import Path
import subprocess
import tempfile
import unittest

from check_dotnet_locks import check_locks


LOCK = '{"version": 2, "dependencies": {"net11.0": {}}}\n'


class DotnetLockTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.git("init", "-q")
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

    def test_committed_damaged_lock(self):
        for content in ("{", "{}", '{"version": 2, "dependencies": {}}'):
            with self.subTest(content=content):
                self.lock.write_text(content)
                self.commit()
                with self.assertRaisesRegex(ValueError, "Invalid .*packages.lock.json"):
                    check_locks(self.root)
