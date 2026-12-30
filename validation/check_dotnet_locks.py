"""Require committed NuGet locks before --locked-mode can skip or create one."""

import json
import os
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET


def check_locks(root, restore_projects=()):
    solution = Path("src/GhaylAI.slnx")
    projects = {solution.parent / node.attrib["Path"].replace("\\", "/")
                for node in ET.parse(root / solution).iter("Project")}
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

    for project in sorted(projects):
        lock = Path(os.path.normpath(project.with_name("packages.lock.json")))
        if lock.as_posix() not in tracked:
            raise ValueError(f"{lock} must be committed for {project}")
        if not (root / project).is_file():
            raise ValueError(f"Missing project {project}")
        path = root / lock
        if not path.is_file() or path.is_symlink() or lock.as_posix() in changed:
            raise ValueError(f"{lock} must be a regular file unchanged from HEAD")
        try:
            data = json.loads(path.read_bytes())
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
