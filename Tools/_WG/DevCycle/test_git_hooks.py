#!/usr/bin/env python3
"""Tests for the pre-push hook and for BuildChecker/git_helper.py, which installs it, in throwaway repositories.

    python Tools/_WG/DevCycle/test_git_hooks.py

Needs git, bash and PyYAML.
"""
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
CHECKER = REPO / "BuildChecker"
PREFLIGHT = "Tools/_WG/DevCycle/preflight.py"
# Stands in for preflight.py: says it ran, and fails when told to.
FAKE = 'import os, sys\nprint("fake preflight", *sys.argv[1:])\nsys.exit(int(os.environ.get("FAKE_EXIT", "0")))\n'


class GitHooks(unittest.TestCase):
    def setUp(self):
        self.dir = Path(tempfile.mkdtemp())
        self.main = self.dir / "main"
        shutil.copytree(CHECKER / "hooks", self.main / "BuildChecker/hooks")
        shutil.copy(CHECKER / "git_helper.py", self.main / "BuildChecker/git_helper.py")
        (self.main / "BuildChecker/.gitignore").write_text("INSTALLED_HOOKS_VERSION\nDISABLE_SUBMODULE_AUTOUPDATE\n")
        script = self.main / PREFLIGHT
        script.parent.mkdir(parents=True)
        script.write_text(FAKE)
        self.env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_") and k != "GITHUB_ACTIONS"}
        self.env.update(GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t")
        self.git("init", "-q", "-b", "main")
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "base")
        # A push goes to a local repository whose path ends like the real one's.
        self.remote = self.dir / "VanguardControl/Wolfgate.git"
        self.remote.parent.mkdir()
        self.git("init", "-q", "--bare", str(self.remote))
        self.git("remote", "add", "up", str(self.remote))
        self.git("push", "-q", "up", "main")
        self.git("fetch", "-q", "up")
        self.git("checkout", "-q", "-b", "work")

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def git(self, *args, cwd=None, check=True, **env):
        result = subprocess.run(["git", *args], cwd=cwd or self.main, capture_output=True, text=True,
                                env={**self.env, **env})
        if check:
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return result.returncode, result.stdout + result.stderr

    def install(self, root=None):
        folder = (root or self.main) / "BuildChecker"
        (folder / "DISABLE_SUBMODULE_AUTOUPDATE").touch()
        result = subprocess.run([sys.executable, "git_helper.py"], cwd=folder, capture_output=True, text=True,
                                env=self.env)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return result.stdout

    def hook(self, name):
        return self.main / ".git/hooks" / name

    def commit(self, cwd=None):
        self.git("commit", "-q", "--allow-empty", "-m", "more", cwd=cwd)

    def test_installs_every_hook_once(self):
        self.install()
        for source in (CHECKER / "hooks").iterdir():
            self.assertEqual(self.hook(source.name).read_bytes(), source.read_bytes())
        self.assertIn("No hooks change", self.install())

    def test_installs_hooks_with_unix_line_endings(self):
        for source in (self.main / "BuildChecker/hooks").iterdir():
            source.write_bytes(source.read_bytes().replace(b"\n", b"\r\n"))
        self.install()
        self.assertNotIn(b"\r", self.hook("pre-push").read_bytes())
        self.assertTrue(os.access(self.hook("pre-push"), os.X_OK))

    def test_installs_from_a_worktree(self):
        tree = self.dir / "tree"
        self.git("worktree", "add", "-q", str(tree), "-b", "other")
        (tree / "BuildChecker/INSTALLED_HOOKS_VERSION").unlink(missing_ok=True)
        self.install(tree)
        self.assertTrue(self.hook("pre-push").is_file())
        # Shared by every worktree, these would check the engine out in each.
        self.assertFalse(self.hook("post-checkout").exists())
        self.assertFalse(self.hook("post-merge").exists())

    def test_installs_the_push_hook_alone(self):
        subprocess.run([sys.executable, "BuildChecker/git_helper.py", "--pre-push"], cwd=self.main, check=True,
                       capture_output=True, env=self.env)
        self.assertTrue(self.hook("pre-push").is_file())
        self.assertFalse(self.hook("post-checkout").exists())
        # A later build still installs the rest.
        self.install()
        self.assertTrue(self.hook("post-checkout").is_file())

    def test_keeps_a_hook_that_is_not_ours(self):
        self.hook("pre-push").write_text("#!/bin/sh\necho mine\n")
        self.hook("commit-msg").write_text("#!/bin/sh\necho mine too\n")
        self.assertIn("Keeping your own hook pre-push", self.install())
        self.assertIn("echo mine", self.hook("pre-push").read_text())
        self.assertTrue(self.hook("commit-msg").is_file())
        self.assertTrue(self.hook("post-merge").is_file())

    def test_a_push_runs_preflight_against_the_right_remote(self):
        self.install()
        self.commit()
        _, out = self.git("push", "up", "work")
        self.assertIn("fake preflight --base up/main", out)

    def test_a_failed_check_stops_the_push(self):
        self.install()
        self.commit()
        code, out = self.git("push", "up", "work", check=False, FAKE_EXIT="1")
        self.assertNotEqual(code, 0, out)
        self.assertIn("nothing was pushed", out)
        self.assertNotIn("work", self.git("ls-remote", "--heads", "up")[1])
        self.git("push", "--no-verify", "up", "work", FAKE_EXIT="1")

    def test_a_push_from_a_worktree_runs_that_worktrees_preflight(self):
        self.install()
        tree = self.dir / "tree"
        self.git("worktree", "add", "-q", str(tree), "-b", "other")
        (tree / PREFLIGHT).write_text(FAKE.replace("fake", "worktree"))
        self.commit(cwd=tree)
        self.assertIn("worktree preflight", self.git("push", "up", "other", cwd=tree)[1])

    def test_skips_what_it_cannot_check(self):
        self.install()
        self.commit()
        self.git("branch", "elsewhere", "main")
        self.assertIn("not what is checked out", self.git("push", "up", "elsewhere", FAKE_EXIT="1")[1])
        self.assertIn("not what is checked out", self.git("push", "up", ":elsewhere", FAKE_EXIT="1")[1])
        self.assertNotIn("preflight", self.git("push", "up", "work", GITHUB_ACTIONS="true", FAKE_EXIT="1")[1])
        self.git("rm", "-q", PREFLIGHT)
        self.git("commit", "-q", "-m", "an old branch")
        self.assertIn("has no preflight.py", self.git("push", "up", "work", FAKE_EXIT="1")[1])

    def test_the_hook_does_not_pass_on_gits_own_variables(self):
        self.install()
        (self.main / PREFLIGHT).write_text('import os\nprint("GIT_DIR" in os.environ, "inherited")\n')
        self.commit()
        self.assertIn("False inherited", self.git("push", "up", "work", GIT_DIR=str(self.main / ".git"))[1])


if __name__ == "__main__":
    unittest.main()
