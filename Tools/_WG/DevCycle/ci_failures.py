#!/usr/bin/env python3
"""Says why a pull request's checks are red, and whether main fails the same way.

Reads the checks of a pull request, pulls the log of every failed job, and prints the tests that failed with their
messages. Each failed test is compared with the last complete runs of Build & Test Debug on main, so a failure that
main has too is told apart from one the pull request caused.

    python Tools/_WG/DevCycle/ci_failures.py              the pull request of the current branch
    python Tools/_WG/DevCycle/ci_failures.py 1452         that pull request
    python Tools/_WG/DevCycle/ci_failures.py --run <id>   one workflow run
    python Tools/_WG/DevCycle/ci_failures.py --main       the last complete runs on main and what fails there
    python Tools/_WG/DevCycle/ci_failures.py --flakes 40  failed tests over the last 40 failed runs, by branch count

Exits 0 when nothing failed, 1 when something did, 2 while checks are still running. Needs the GitHub CLI (gh).
Job logs are kept in the temp folder, so a second call is quick.
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
import tempfile
from collections import defaultdict
from pathlib import Path

GH_REPO = "VanguardControl/Wolfgate"
WORKFLOW = "build-test-debug.yml"
CACHE = Path(tempfile.gettempdir()) / "wolfgate-ci-logs"
# How many complete runs on main a failure is compared with.
MAIN_RUNS = 8
MESSAGE_LINES = 6

ANSI = re.compile(r"\x1b\[[0-9;]*[A-Za-z]")
STAMP = re.compile(r"^\ufeff?\d{4}-\d\d-\d\dT[\d:.]+Z ?")
FAILED = re.compile(r"^\s{2}Failed (\S.*?) \[[^\]]*\]\s*$")
# The line that ends a failed test's block: the next test's result, a memory line or the run's summary.
RESULT = re.compile(r"^\s{2}(?:Failed|Passed|Skipped) \S|^\[memory\]|^(?:Passed|Failed|Skipped)!|^Results File|^##\[")
BLOCK_LINES = 120
FRAME = re.compile(r"\bat (Content\.(?:IntegrationTests|Tests)\.[\w.]+?)\.(?:<|(\w+)\()")
JOB_URL = re.compile(r"/actions/runs/(\d+)/job/(\d+)")
# What a job says when it died without naming a test.
ABORTS = ("The active test run was aborted", "Test host process crashed", "lost communication with the server",
          "The operation was canceled", "exceeded the maximum execution time", "hang timeout")


def gh(*args: str, check: bool = True) -> str:
    proc = subprocess.run(["gh", *args], capture_output=True)
    if check and proc.returncode != 0:
        sys.exit(f"gh {' '.join(args)}\n{proc.stderr.decode('utf-8', 'replace').strip()}")
    return proc.stdout.decode("utf-8", "replace")


def api(path: str, check: bool = True):
    out = gh("api", f"repos/{GH_REPO}/{path}", check=check)
    return json.loads(out) if out.strip() else None


def job_log(job_id: int) -> list[str]:
    """A finished job's log, one entry per line without its timestamp."""
    CACHE.mkdir(parents=True, exist_ok=True)
    cached = CACHE / f"{job_id}.log"
    if not cached.exists():
        # gh refuses a response with colour codes unless told to pass it on.
        text = gh("api", "--allow-escape-sequences", f"repos/{GH_REPO}/actions/jobs/{job_id}/logs", check=False)
        if not text:
            return []
        cached.write_text(text, encoding="utf-8")
    return [STAMP.sub("", ANSI.sub("", line)) for line in cached.read_text(encoding="utf-8").splitlines()]


def fixture_of(test: str, trace: list[str]) -> str:
    """The test's class, from the stack frame that names the test, else the first frame under a Tests namespace."""
    method = test.split("(")[0]
    fallback = ""
    for line in trace:
        for match in FRAME.finditer(line):
            name = match[1].rsplit(".", 1)[-1]
            if match[2] == method or f"<{method}>" in line:
                return name
            if not fallback and ".Tests." in match[1]:
                fallback = name
    return fallback


def failed_tests(lines: list[str]) -> list[tuple[str, list[str]]]:
    """(Fixture.Test, message lines) for every test the log reports as failed."""
    found = []
    i = 0
    while i < len(lines):
        match = FAILED.match(lines[i])
        if match is None:
            i += 1
            continue
        message, trace, part = [], [], None
        i += 1
        # The block runs to the next test's result line. The assertion text inside it isn't indented.
        end = min(len(lines), i + BLOCK_LINES)
        while i < end and not RESULT.match(lines[i]):
            text = lines[i].strip()
            if text == "Error Message:":
                part = message
            elif text == "Stack Trace:":
                part = trace
            elif part is not None and text:
                part.append(text)
            i += 1
        fixture = fixture_of(match[1], trace)
        found.append((f"{fixture}.{match[1]}" if fixture else match[1], message))
    return found


def other_errors(lines: list[str]) -> list[str]:
    """What a failed job without a failed test says: its error annotations and abort notices."""
    out = []
    for line in lines:
        if "##[error]" in line:
            out.append(line.split("##[error]", 1)[1].strip())
        elif any(a in line for a in ABORTS):
            out.append(line.strip())
    seen: set[str] = set()
    return [x for x in out if x and not (x in seen or seen.add(x))][:12]


def failed_jobs(run_id: int) -> list[dict]:
    jobs = api(f"actions/runs/{run_id}/jobs?per_page=100&filter=latest")["jobs"]
    # The job that only sums up the others has nothing of its own to say.
    return [j for j in jobs if j["conclusion"] in ("failure", "timed_out") and j["name"] != "Build & Test Debug"]


def run_failures(run_id: int) -> dict[str, list[str]]:
    """Every failed test of a run, with its message."""
    tests: dict[str, list[str]] = {}
    for job in failed_jobs(run_id):
        for name, message in failed_tests(job_log(job["id"])):
            tests.setdefault(name, message)
    return tests


def main_runs() -> list[dict]:
    """The last complete runs of the test workflow on main, newest first, each with its failed tests."""
    runs = api(f"actions/workflows/{WORKFLOW}/runs?branch=main&event=push&status=completed&per_page=30")
    done = [r for r in runs["workflow_runs"] if r["conclusion"] in ("success", "failure")][:MAIN_RUNS]
    for run in done:
        run["tests"] = run_failures(run["id"]) if run["conclusion"] == "failure" else {}
    return done


def when(run: dict) -> str:
    return run["created_at"][5:16].replace("T", " ") + " UTC"


def describe(run: dict) -> str:
    title = run["head_commit"]["message"].splitlines()[0][:60]
    return f"{run['head_sha'][:10]} {when(run)} {title}"


def compare(test: str, mains: list[dict]) -> str:
    """One line placing a failed test against main."""
    if not mains:
        return "no complete run on main to compare with"
    failing = [r for r in mains if test in r["tests"]]
    if not failing:
        return f"passes on main in its last {len(mains)} complete runs: this pull request's, or a test that fails by chance"
    if failing[0] is mains[0]:
        return f"main fails this too, as of {describe(mains[0])}: not this pull request's"
    return (f"failed on main at {describe(failing[0])}, passes since {mains[0]['head_sha'][:10]}: "
            f"merge main into the branch")


def print_job(title: str, job_id: int, mains: list[dict] | None) -> int:
    lines = job_log(job_id)
    tests = failed_tests(lines)
    print(f"\nFAILED  {title}")
    for name, message in tests:
        print(f"  {name}")
        for text in message[:MESSAGE_LINES]:
            print(f"      {text[:200]}")
        if mains is not None:
            print(f"    > {compare(name, mains)}")
    if not tests:
        errors = other_errors(lines)
        for text in errors:
            print(f"  {text[:300]}")
        if not errors:
            print("  no failed test or error line in the log; open the job on GitHub" if lines
                  else "  no log yet")
    return len(tests)


def show_pr(number: str | None) -> int:
    fields = "number,title,headRefOid,headRefName,baseRefName,isDraft,state,statusCheckRollup"
    args = ["pr", "view", "--repo", GH_REPO, "--json", fields] + ([number] if number else [])
    out = subprocess.run(["gh", *args], capture_output=True)
    if out.returncode != 0:
        sys.exit(out.stderr.decode("utf-8", "replace").strip() or "no pull request found for this branch")
    pr = json.loads(out.stdout.decode("utf-8", "replace"))
    notes = [f"head {pr['headRefOid'][:10]}", f"base {pr['baseRefName']}", pr["state"].lower()]
    if pr["isDraft"]:
        notes.append("draft: the build, tests, linter and packaging wait until it is marked ready")
    if pr["baseRefName"] not in ("main", "staging", "stable"):
        notes.append("base is not main: Build & Test Debug and Test Packaging do not run")
    print(f"#{pr['number']} {pr['title']}\n  {'; '.join(notes)}")

    checks = [c for c in pr["statusCheckRollup"] if c.get("__typename") == "CheckRun"]
    failed = [c for c in checks if c["conclusion"] in ("FAILURE", "TIMED_OUT")]
    running = [c for c in checks if c["status"] != "COMPLETED"]
    passed = [c for c in checks if c["conclusion"] in ("SUCCESS", "NEUTRAL", "SKIPPED")]
    cancelled = [c for c in checks if c["conclusion"] == "CANCELLED"]
    print(f"  checks: {len(passed)} passed, {len(failed)} failed, {len(running)} running or queued"
          + (f", {len(cancelled)} cancelled" if cancelled else ""))
    if not checks:
        print("  no checks have started for this commit")

    failed = [c for c in failed if c["name"] != "Build & Test Debug" or c.get("workflowName") != "Build & Test Debug"]
    mains = main_runs() if any(c.get("workflowName") == "Build & Test Debug" for c in failed) else None
    for check in failed:
        match = JOB_URL.search(check.get("detailsUrl") or "")
        title = f"{check.get('workflowName') or ''} / {check['name']}".strip(" /")
        if match is None:
            print(f"\nFAILED  {title}\n  {check.get('detailsUrl')}")
            continue
        print_job(title, int(match[2]), mains if check.get("workflowName") == "Build & Test Debug" else None)
    if running:
        print("\nstill running or queued: " + ", ".join(sorted({c["name"] for c in running})))
    if mains:
        print(f"\nmain: last complete run {mains[0]['conclusion']}, {describe(mains[0])}")
    return 1 if failed else 2 if running else 0


def show_run(run_id: int) -> int:
    run = api(f"actions/runs/{run_id}")
    print(f"{run['name']} run {run_id}: {run['conclusion'] or run['status']}, {run['event']} on {run['head_branch']}")
    jobs = failed_jobs(run_id)
    mains = main_runs() if jobs and run["path"].endswith(WORKFLOW) and run["head_branch"] != "main" else None
    for job in jobs:
        print_job(job["name"], job["id"], mains)
    return 1 if jobs else 2 if run["status"] != "completed" else 0


def show_main() -> int:
    mains = main_runs()
    for run in mains:
        print(f"{run['conclusion']:8} {describe(run)}")
        for name, message in run["tests"].items():
            print(f"    {name}" + (f": {message[0][:150]}" if message else ""))
    if mains and mains[0]["conclusion"] == "failure":
        first = mains[0]
        for run in mains[1:]:
            if run["conclusion"] != "failure" or not set(run["tests"]) & set(mains[0]["tests"]):
                break
            first = run
        print(f"\nmain is failing. The oldest of these runs with the same failure: {describe(first)}")
        return 1
    return 0


def show_flakes(count: int) -> int:
    runs = api(f"actions/workflows/{WORKFLOW}/runs?status=failure&per_page={min(count, 100)}")["workflow_runs"]
    branches: dict[str, set[str]] = defaultdict(set)
    hits: dict[str, int] = defaultdict(int)
    for run in runs:
        for name in run_failures(run["id"]):
            hits[name] += 1
            branches[name].add(run["head_branch"])
    print(f"{len(runs)} failed runs of Build & Test Debug, {runs[-1]['created_at'][:16]} to {runs[0]['created_at'][:16]} UTC"
          if runs else "no failed runs")
    print("runs  branches  test   (several branches: fails by chance, or main had it)")
    for name in sorted(hits, key=lambda n: (-len(branches[n]), -hits[n], n)):
        on_main = "  [also on main]" if "main" in branches[name] else ""
        print(f"{hits[name]:4}  {len(branches[name]):8}  {name}{on_main}")
    return 0


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("pr", nargs="?", help="pull request number; the current branch's when left out")
    parser.add_argument("--run", type=int, metavar="ID", help="a workflow run id instead of a pull request")
    parser.add_argument("--main", action="store_true", help="the last complete runs on main")
    parser.add_argument("--flakes", type=int, nargs="?", const=30, metavar="N",
                        help="tally failed tests over the last N failed runs (30)")
    args = parser.parse_args()
    if args.main:
        return show_main()
    if args.flakes:
        return show_flakes(args.flakes)
    if args.run:
        return show_run(args.run)
    return show_pr(args.pr)


if __name__ == "__main__":
    sys.exit(main())
