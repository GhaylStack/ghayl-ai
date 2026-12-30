"""Require committed NuGet locks before --locked-mode can skip or create one."""

from io import BytesIO
import json
import os
from pathlib import Path
import stat
import subprocess
import sys
import xml.etree.ElementTree as ET


def regular_file(root, relative):
    if relative.anchor or ".." in relative.parts or not relative.name or "\n" in str(relative):
        raise ValueError(f"Invalid repository path {relative!r}")
    path = root
    for part in relative.parts:
        path /= part
        try:
            info = path.lstat()
        except FileNotFoundError as error:
            raise ValueError(f"Missing file {relative}") from error
        if stat.S_ISLNK(info.st_mode) or (os.name == "nt" and
                info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT):
            raise ValueError(f"Unexpected link or junction in {relative}")
    if not stat.S_ISREG(info.st_mode):
        raise ValueError(f"{relative} must be a regular file")
    return path


def head_contents(root, locks):
    # Query raw HEAD blobs in one process. Git's index can hide worktree edits.
    queries = b"".join(os.fsencode(f"HEAD:{lock.as_posix()}\n") for lock in locks)
    output = BytesIO(subprocess.check_output(
        ["git", "--no-replace-objects", "cat-file", "--batch"], cwd=root, input=queries))
    for lock in locks:
        header = output.readline().split()
        if len(header) != 3 or header[1] != b"blob":
            raise ValueError(f"{lock} must be committed in HEAD")
        content = output.read(int(header[2]))
        if output.read(1) != b"\n":
            raise ValueError(f"Unable to read {lock} from HEAD")
        yield lock, content


def check_locks(root, restore_projects=()):
    solution = Path("src/GhaylAI.slnx")
    projects = {solution.parent / node.attrib["Path"].replace("\\", "/")
                for node in ET.parse(regular_file(root, solution)).iter("Project")}
    if not projects:
        raise ValueError(f"No projects found in {solution}")
    projects.update(Path(name) for name in restore_projects)

    def git_paths(*args):
        output = subprocess.check_output(["git", *args, "-z", "--", "packages.lock.json",
                                          "*/packages.lock.json"], cwd=root)
        return {os.fsdecode(path) for path in output.split(b"\0") if path}

    tracked = git_paths("ls-files")
    # Check both comparisons so a staged edit hidden by a worktree edit still fails.
    changed = (git_paths("diff", "--name-only", "--no-renames") |
               git_paths("diff", "--cached", "--name-only", "--no-renames", "HEAD"))

    locks = {}
    for project in sorted(projects):
        regular_file(root, project)
        lock = project.with_name("packages.lock.json")
        if lock.as_posix() not in tracked:
            raise ValueError(f"{lock} must be committed for {project}")
        locks[lock] = regular_file(root, lock)
        if lock.as_posix() in changed:
            raise ValueError(f"{lock} must be unchanged from HEAD")

    for lock, committed in head_contents(root, locks):
        actual = locks[lock].read_bytes()
        # Accept a complete Windows checkout conversion, never mixed or stripped bytes.
        if actual != committed and not (os.name == "nt" and b"\r" not in committed
                                         and actual == committed.replace(b"\n", b"\r\n")):
            raise ValueError(f"{lock} must be unchanged from HEAD")
        try:
            data = json.loads(actual)
        except ValueError as error:
            raise ValueError(f"Invalid JSON in {lock}") from error
        if not (isinstance(data, dict) and isinstance(data.get("version"), int)
                and isinstance(data.get("dependencies"), dict) and data["dependencies"]):
            raise ValueError(f"Invalid NuGet lock structure in {lock}")
    return len(projects)


if __name__ == "__main__":
    try:
        count = check_locks(Path.cwd(), sys.argv[1:])
    except (OSError, ValueError, ET.ParseError, subprocess.CalledProcessError) as error:
        sys.exit(f"NuGet lock check failed: {error}")
    print(f"Verified committed NuGet locks for {count} projects.")
