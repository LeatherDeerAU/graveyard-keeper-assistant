"""Portable checks and maintainer commands for Keeper Assistant."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

import candidate
import release
import reproduce

ROOT = Path(__file__).resolve().parents[1]
DOTNET = os.environ.get("KEEPER_DOTNET", "dotnet")


def run(*args, **kwargs):
    subprocess.run(args, cwd=ROOT, check=True, **kwargs)


def manifest():
    graph = ET.parse(ROOT / "Sources.props")
    sources = [n.attrib["Include"] for n in graph.iter() if n.tag.endswith("Source") and "Include" in n.attrib]
    suites = {n.attrib["Include"]: n for n in graph.iter("KeeperTest")}
    if not suites or len(suites) != len(list(graph.iter("KeeperTest"))) or len(sources) != len(set(sources)):
        raise ValueError("Empty or duplicate entries in Sources.props")
    for folder, declared in (("src", {s for s in sources if s.startswith("src/")}),
                             ("tests", {f"tests/{name}.cs" for name in suites})):
        files = {p.relative_to(ROOT).as_posix() for p in (ROOT / folder).rglob("*.cs")}
        if files != declared:
            raise ValueError(f"Update Sources.props for {sorted(files ^ declared)}")
    locales = set()
    for path in (ROOT / "translations").glob("*.json"):
        if path.name == "en.template.json":
            continue
        locale = path.stem.lower().replace("_", "-")
        if locale in locales:
            raise ValueError(f"Duplicate language: {locale}")
        locales.add(locale)
        if not re.fullmatch(r"[a-zA-Z]{2,3}([-_][a-zA-Z0-9]{2,8})*", path.stem):
            raise ValueError(f"Invalid translation filename: {path.name}")
    return [k for k, v in suites.items() if v.findtext("NeedsRuntime") != "true"]


def build_suite(name):
    if not shutil.which(DOTNET):
        raise ValueError("Install the .NET 10 SDK and add dotnet to PATH or set KEEPER_DOTNET")
    cmd = [DOTNET, "build", "KeeperTests.csproj", "-p:TestSuite=" + name, "-v:q", "--nologo", "--disable-build-servers"]
    if os.environ.get("KEEPER_JSON_PATH"):
        cmd.append("-p:KeeperJsonPath=" + os.environ["KEEPER_JSON_PATH"])
    build = subprocess.run(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if build.returncode:
        sys.stdout.buffer.write(build.stdout)
        build.check_returncode()
    return ROOT / "builds/msbuild/KeeperTests" / name / "Debug/net10.0/KeeperTests.dll"


def check(suite=None):
    names = manifest()
    if suite and suite not in names:
        raise ValueError("Expected a portable suite from Sources.props")
    selected = [suite] if suite else names
    for name in selected:
        dll = build_suite(name)
        result = subprocess.run([DOTNET, dll], cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        if result.returncode or name == "LanguagePackTests":
            sys.stdout.buffer.write(result.stdout)
        result.check_returncode()
        print(f"PASS {name}", flush=True)
    if suite:
        return
    print(f"{len(names)} portable suites passed. Runtime and game catalog checks excluded.", flush=True)
    run(sys.executable, "-m", "unittest", "discover", "-s", "scripts", "-p", "test_*.py")
    run(sys.executable, "tools/dialogue/test-quest-dialogue.py")
    run(python_with_pillow(), "-m", "unittest", "discover", "-s", "tools/ui-review/capture")


def python_with_pillow():
    import importlib.util
    if importlib.util.find_spec("PIL"):
        return sys.executable
    exe = "Scripts/python.exe" if os.name == "nt" else "bin/python"
    for folder in ("capture-env", "check-env"):
        python = ROOT / ".cache" / folder / exe
        if python.is_file() and subprocess.run(
                [python, "-c", "import sys, PIL; sys.exit(sys.version_info < (3, 12))"],
                stderr=subprocess.DEVNULL).returncode == 0:
            return python
    env = ROOT / ".cache/check-env"
    python = env / exe
    run(sys.executable, "-m", "venv", env)
    run(python, "-m", "pip", "install", "--disable-pip-version-check", "Pillow==13.0.0")
    return python


def replay(args):
    rows = reproduce.inputs(args.archive)
    if args.save_fixture and not args.expect:
        raise ValueError("Specify independent --expect REQUIRED WORLD LOCAL for each line")
    dll = build_suite("BudgetReplayTests")
    run_result = subprocess.run([DOTNET, dll, "--replay"], cwd=ROOT, input=json.dumps(rows),
                                text=True, capture_output=True, timeout=15)
    if run_result.returncode:
        raise ValueError("Invalid budget data")
    actual = json.loads(run_result.stdout)
    print("Line | Required | World | At station (-1 = unknown)")
    for i, row in enumerate(actual, 1):
        print(i, *row, sep=" | ")
    if args.expect:
        if len(actual) != len(args.expect) or any(r < 1 or not 0 <= w <= r or not -1 <= s <= r
                                                  for r, w, s in args.expect):
            raise ValueError("Expected one valid --expect triple per line")
        if args.save_fixture:
            reproduce.save(ROOT, args.save_fixture, rows, args.expect)
        mismatches = [f"Line {i}: expected {expected}, got {observed}"
                      for i, (expected, observed) in enumerate(zip(args.expect, actual), 1)
                      if expected != observed]
        if mismatches:
            raise ValueError("\n".join(mismatches))
        print("PASS independent expectations")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("check", help="Run without Steam or Unity").add_argument("--suite")
    package = commands.add_parser("package", help="Compare and package two clean builds of a tagged main commit")
    package.add_argument("--tag", required=True, help="Local tag vX.Y.Z or vX.Y.Z-rc.N on main")
    package.add_argument("--target", choices=("Windows", "macOS"), required=True)
    package.add_argument("--references", type=Path, required=True, help="Local reference kit for the target")
    package.add_argument("--output", type=Path, required=True, help="New directory for the candidate")
    package.add_argument("--compare-game", type=Path, help="Compare exact build against this installed game and BepInEx")
    package.add_argument("--previous", type=Path, help="Previous verified Manual or macOS ZIP")
    package.add_argument("--windows-trial", action="store_true", help="Mark Windows artifacts built with a Mac kit UNVERIFIED")
    package.add_argument("--installer-deps", type=Path, help="Pinned Windows Setup input directory")
    package.add_argument("--net48", type=Path, help="Pinned .NET Framework 4.8 reference package for Setup")
    package.add_argument("--legacy", type=Path, help="Test Setup migration with a previous split ZIP")
    package.add_argument("--vortex-extension", type=Path, help="Test pinned Vortex extension callbacks with Node")
    verify = commands.add_parser("verify", help="Check archive and rehearse install in a temporary directory")
    verify.add_argument("archive", type=Path)
    verify.add_argument("--previous", type=Path)
    verify.add_argument("--setup", type=Path, help="Compare the offline installer with the manual ZIP")
    verify.add_argument("--installer-deps", type=Path, help="Check all Setup resources against the pinned inputs")
    verify.add_argument("--sources", type=Path, help="Verify the matching UnityDoorstop source ZIP")
    verify.add_argument("--vortex", type=Path, help="Compare the Vortex test archive with the manual ZIP")
    verify.add_argument("--vortex-extension", type=Path, help="Check --vortex with the pinned extension index.js")
    verify.add_argument("--diagnostic", type=Path, help="Match a tester report to the package and target platform")
    doctor = commands.add_parser("doctor", help="Read-only diagnostics")
    doctor.add_argument("--game", type=Path, required=True)
    doctor.add_argument("--archive", type=Path, help="Require a single active DLL matching this manual ZIP")
    report = commands.add_parser("report", help="Summarize trusted visual checks for a PR or release")
    report.add_argument("runs", type=Path, nargs="+")
    report.add_argument("--archive", type=Path, help="Require full RD coverage using these exact binaries")
    report.add_argument("--game", type=Path, help="Benchmark the first exported run")
    replay_args = commands.add_parser("reproduce", help="Run the real material allocator on anonymous report inputs")
    replay_args.add_argument("archive", type=Path)
    replay_args.add_argument("--expect", nargs=3, type=int, action="append", metavar=("REQUIRED", "WORLD", "LOCAL"))
    replay_args.add_argument("--save-fixture", metavar="NAME")
    args = parser.parse_args()
    if args.command == "check":
        check(args.suite)
    elif args.command == "reproduce":
        replay(args)
    elif args.command == "package":
        candidate.package(args)
    elif args.command == "verify":
        release.verify(args.archive, args.previous)
        if args.vortex_extension and not args.vortex:
            raise ValueError("--vortex-extension requires --vortex")
        if args.installer_deps and not args.setup:
            raise ValueError("--installer-deps requires --setup")
        if args.setup or args.vortex or args.sources:
            deps = release.installer_inputs(args.installer_deps) if args.installer_deps else None
            release.verify_windows(args.archive, args.setup, args.vortex, args.vortex_extension, args.sources, deps)
        if args.diagnostic:
            language, bep = release.check_diagnostic(release.checked(args.archive), args.diagnostic, bool(args.vortex))
            print(f"PASS diagnostic ZIP, target OS, runtime, game, BepInEx {bep} and components ({language})")
    elif args.command == "report":
        release.report(args)
    elif args.command == "doctor":
        state = release.doctor(args.game, release.checked(args.archive) if args.archive else None)
        print(json.dumps(state, indent=2))
        if args.archive and not (state["package_matches"] and state["bepinex"] and state["last_status"] == "matches"):
            raise SystemExit(2)


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, zipfile.BadZipFile, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
