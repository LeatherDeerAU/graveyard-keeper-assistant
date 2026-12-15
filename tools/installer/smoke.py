"""Rehearse release packaging with a synthetic mod on public dependencies."""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parents[1] / "scripts"))
import bundle
import release
import roslyn

VERSION = "0.99.0-rc.1"
PREFIX = f"KeeperAssistant-{VERSION}"
TRIAL = "Windows-UNVERIFIED"


def fixture(source):
    source.mkdir()
    (source / "Sources.props").write_text(
        '<Project><ItemGroup><CoreSource Include="Fixture.cs" />'
        '<HostSource Include="Fixture.cs" /></ItemGroup></Project>', encoding="ascii", newline="\n")
    (source / "Fixture.cs").write_text(
        'public static class Fixture { public const string Purpose = "Installer fixture only"; }\n',
        encoding="ascii", newline="\n")


def sample(work, args, deps):
    work.mkdir()
    source = work / "source"
    fixture(source)
    refs = roslyn.net10_reference_paths()
    obj = work / "obj"
    host = bundle.compile_mod(source, obj, refs, VERSION, "0" * 40)
    legacy = work / "legacy"
    old_host = bundle.compile_mod(source, legacy, refs, "0.98.0", "1" * 40)
    old_runtime, = legacy.glob("KeeperRuntime_*.dll")
    previous = work / "previous.zip"
    release.write_zip(previous, release.payload(old_runtime, old_host))
    files = release.release_files(host.read_bytes(), "Windows")
    files["START-HERE.txt"] = b"TEST ONLY. Synthetic DLL. Windows unverified.\n" + files["START-HERE.txt"]
    files["SHA256SUMS"] = release.checksums(files)
    archive = work / f"{PREFIX}-{TRIAL}.zip"
    release.write_zip(archive, files)
    out = work / "packages"
    command = [sys.executable, HERE / "build.py", archive, "--deps", args.deps.resolve(),
               "--net48", args.net48.resolve(), "--output", out, "--legacy", previous]
    if args.vortex_extension:
        command.extend(["--vortex-extension", args.vortex_extension.resolve()])
    subprocess.run(command, cwd=release.ROOT, check=True)
    manual = out / f"{PREFIX}-Manual-{TRIAL}.zip"
    setup = out / f"{PREFIX}-Setup-{TRIAL}.exe"
    release.verify(manual, previous)
    release.verify_windows(manual, setup, out / f"{PREFIX}-Vortex-TEST-{TRIAL}.zip",
                           sources=out / f"{PREFIX}-Third-Party-Sources-{TRIAL}.zip", installer_deps=deps)
    return out, setup, host


def native_smoke(work, net48, setup, host, deps):
    work.mkdir()
    runner = work / "NativeSetupSmoke.exe"
    subprocess.run([*roslyn.compiler(), "-target:exe", "-out:" + str(runner),
                    *release.net48_references(net48, work), HERE / "NativeSetupSmoke.cs"], check=True)
    if os.name == "nt":
        game = work / "Steam Fixture"
        managed = game / "Graveyard Keeper_Data/Managed"
        managed.mkdir(parents=True)
        (managed / "Assembly-CSharp.dll").write_bytes(b"synthetic path marker")
        (game / "Graveyard Keeper.exe").write_bytes(release.setup_framework(deps)["BepInEx/core/BepInEx.dll"])
        subprocess.run([runner, setup, game, host], check=True)
    else:
        print("PASS Windows .NET Framework smoke runner compiled; execution requires Windows")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--deps", type=Path, required=True)
    parser.add_argument("--net48", type=Path, required=True)
    parser.add_argument("--vortex-extension", type=Path)
    args = parser.parse_args()
    deps = release.installer_inputs(args.deps)
    with tempfile.TemporaryDirectory(prefix="keeper-setup-smoke-") as directory:
        root = Path(directory).resolve()
        first, setup, host = sample(root / "first", args, deps)
        second, _, _ = sample(root / "second", args, deps)
        expected = {p.name: release.sha(p.read_bytes()) for p in first.iterdir()}
        if expected != {p.name: release.sha(p.read_bytes()) for p in second.iterdir()}:
            raise ValueError("Synthetic Windows packages differ across the two builds")
        print("PASS two byte-identical Windows packages built and tested on synthetic inputs")
        native_smoke(root / "native", args.net48, setup, host, deps)


if __name__ == "__main__":
    main()
