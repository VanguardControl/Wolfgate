#!/usr/bin/env python3
# Installs git hooks, updates them, updates submodules, that kind of thing.

import subprocess
import sys
import os
import shutil
from pathlib import Path
from typing import List

SOLUTION_PATH = Path("..") / "SpaceStation14.slnx"
# If this doesn't match the saved version we overwrite them all.
CURRENT_HOOKS_VERSION = "3" # WOLFGATE(DevCycle): was 2, before the pre-push hook
QUIET = len(sys.argv) == 2 and sys.argv[1] == "--quiet"


def run_command(command: List[str], capture: bool = False) -> subprocess.CompletedProcess:
    """
    Runs a command with pretty output.
    """
    text = ' '.join(command)
    if not QUIET:
        print("$ {}".format(text))

    sys.stdout.flush()

    completed = None

    if capture:
        completed = subprocess.run(command, cwd="..", stdout=subprocess.PIPE)
    else:
        completed = subprocess.run(command, cwd="..")

    if completed.returncode != 0:
        print("Error: command exited with code {}!".format(completed.returncode))

    return completed


def update_submodules():
    """
    Updates all submodules.
    """

    if ('GITHUB_ACTIONS' in os.environ):
        return

    if os.path.isfile("DISABLE_SUBMODULE_AUTOUPDATE"):
        return

    if shutil.which("git") is None:
        raise FileNotFoundError("git not found in PATH")

    # If the status doesn't match, force VS to reload the solution.
    # status = run_command(["git", "submodule", "status"], capture=True)
    # WOLFGATE(Engine): pick up the Lupine URL in clones made before the submodule moved off space-wizards
    run_command(["git", "submodule", "sync", "--recursive"])
    run_command(["git", "submodule", "update", "--init", "--recursive"])
    # status2 = run_command(["git", "submodule", "status"], capture=True)

    # Something changed.
    # if status.stdout != status2.stdout:
    #     print("Git submodules changed. Reloading solution.")
    #     reset_solution()


# WOLFGATE(DevCycle) START: works in a git worktree, keeps hooks that aren't ours, and records the version last
def find_hooks_dir():
    """
    The folder git reads this clone's hooks from. Every worktree shares it, and in a worktree .git is a file.
    """

    common_dir = git_path("--git-common-dir")
    return common_dir/"hooks" if common_dir else None


def git_path(option: str):
    """
    A folder of this checkout as git rev-parse gives it, or None outside a git checkout.
    """

    result = subprocess.run(["git", "rev-parse", option], cwd="..", stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
    if result.returncode != 0:
        return None

    return Path("..")/result.stdout.decode("utf-8").strip()


def is_our_hook(path: Path) -> bool:
    """
    Whether a hook was installed by this script, so it may be replaced.
    """

    text = path.read_text(encoding="utf-8", errors="replace")
    return any(mark in text for mark in ("BuildChecker", "post-checkout", "WOLFGATE"))


def install_hooks(only_pre_push: bool = False):
    """
    Installs the necessary git hooks into .git/hooks.
    """

    # Read version file.
    if not only_pre_push and os.path.isfile("INSTALLED_HOOKS_VERSION"):
        with open("INSTALLED_HOOKS_VERSION", "r") as f:
            if f.read() == CURRENT_HOOKS_VERSION:
                if not QUIET:
                    print("No hooks change detected.")
                return

    print("Hooks need updating.")

    hooks_target_dir = find_hooks_dir()
    if hooks_target_dir is None:
        print("Not a git checkout, no hooks installed.")
        return

    hooks_source_dir = Path("hooks")
    hooks_target_dir.mkdir(parents=True, exist_ok=True)

    # The checkout and merge hooks update submodules. Installed from a worktree they would do so in every worktree of the
    # clone, and most of those have no engine on purpose.
    in_worktree = git_path("--git-dir").resolve() != git_path("--git-common-dir").resolve()
    for filename in ["pre-push"] if only_pre_push or in_worktree else os.listdir(str(hooks_source_dir)):
        target = hooks_target_dir/filename
        if target.exists() and not is_our_hook(target):
            print("Keeping your own hook {}".format(filename))
            continue

        print("Copying hook {}".format(filename))
        # bash can't read a script with the line endings of a Windows checkout.
        target.write_bytes((hooks_source_dir/filename).read_bytes().replace(b"\r\n", b"\n"))
        target.chmod(0o755)

    if only_pre_push:
        return

    with open("INSTALLED_HOOKS_VERSION", "w") as f:
        f.write(CURRENT_HOOKS_VERSION)
# WOLFGATE END


def reset_solution():
    """
    Force VS to think the solution has been changed to prompt the user to reload it, thus fixing any load errors.
    """

    with SOLUTION_PATH.open("r") as f:
        content = f.read()

    with SOLUTION_PATH.open("w") as f:
        f.write(content)


if __name__ == '__main__':
    # WOLFGATE(DevCycle) START: --pre-push installs that hook alone and leaves the submodules as they are
    if "--pre-push" in sys.argv:
        os.chdir(os.path.dirname(os.path.abspath(__file__)))
        install_hooks(only_pre_push=True)
        sys.exit()
    # WOLFGATE END
    install_hooks()
    update_submodules()
