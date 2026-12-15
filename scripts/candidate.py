"""Build and compare two clean snapshots of a tagged main commit."""
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import zipfile

import bundle
import reference_kit
import release
import roslyn

ROOT = roslyn.ROOT
TAG = re.compile(r"v([0-9]+\.[0-9]+\.[0-9]+(?:-rc\.[1-9][0-9]*)?)")
PROVENANCE = "build-provenance.json"


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, text=True).strip()


def tagged_commit(tag):
    if not TAG.fullmatch(tag):
        raise ValueError("Expected vMAJOR.MINOR.PATCH or vMAJOR.MINOR.PATCH-rc.N")
    revision = git("rev-parse", "--verify", f"refs/tags/{tag}^{{commit}}")
    if git("merge-base", revision, "refs/heads/main") != revision:
        raise ValueError("The tag must point to a commit on main")
    return revision


def archive(revision, destination):
    destination.mkdir()
    with tempfile.TemporaryFile() as stream:
        subprocess.run(["git", "archive", "--format=zip", revision], cwd=ROOT, stdout=stream, check=True)
        with zipfile.ZipFile(stream) as snapshot:
            snapshot.extractall(destination)


def stage(work, source, references, version, revision, args, platform):
    output = work / "packages"
    output.mkdir()
    host = bundle.compile_mod(source, work / "obj", references, version, revision)
    image = host.read_bytes()
    files = release.release_files(image, platform, source)
    if args.windows_trial:
        files["START-HERE.txt"] = ("TEST ONLY / ТЕСТ. Mac game references. Windows unverified.\n".encode()
                                   + files["START-HERE.txt"])
        files["SHA256SUMS"] = release.checksums(files)
    manual = output / f"KeeperAssistant-{version}-{platform}.zip"
    release.write_zip(manual, files)
    release.verify(manual, args.previous)
    if args.installer_deps:
        command = [sys.executable, source / "tools/installer/build.py", manual,
                   "--deps", args.installer_deps.resolve(), "--net48", args.net48.resolve()]
        if args.legacy:
            command.extend(["--legacy", args.legacy.resolve()])
        if args.vortex_extension:
            command.extend(["--vortex-extension", args.vortex_extension.resolve()])
        subprocess.run(command, cwd=source, check=True)
        manual.unlink()
    else:
        write_text(output / (manual.name + ".sha256"), release.sha(manual.read_bytes()) + "  " + manual.name + "\n")
    return image, output


def write_text(path, text):
    with path.open("x", encoding="utf-8", newline="\n") as stream:
        stream.write(text)


def package(args):
    if any([args.net48, args.legacy, args.vortex_extension]) and not args.installer_deps:
        raise ValueError("--net48, --legacy and --vortex-extension require --installer-deps")
    if args.installer_deps and (args.target != "Windows" or not args.net48):
        raise ValueError("Setup requires --target Windows and --net48")
    if args.windows_trial and args.target != "Windows":
        raise ValueError("--windows-trial requires --target Windows")
    revision = tagged_commit(args.tag)
    version = args.tag[1:]
    platform = "Windows-UNVERIFIED" if args.windows_trial else args.target
    reference_target = "macOS" if args.windows_trial else args.target
    references = reference_kit.read(args.references.resolve(), reference_target)
    kit_digest = reference_kit.digest(args.references / "inputs.json")
    destination = args.output.resolve()
    if destination.exists():
        raise FileExistsError(destination)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=destination.parent, prefix="candidate-") as directory:
        work = Path(directory)
        results = []
        for label in ("first", "second"):
            folder = work / label
            source = folder / "source"
            folder.mkdir()
            archive(revision, source)
            base_version = re.search(rb'ReleaseVersion = "([0-9]+\.[0-9]+\.[0-9]+)"',
                                     (source / "src/Host/KeeperLoader.cs").read_bytes())[1].decode("ascii")
            if base_version != version.split("-")[0]:
                raise ValueError("Tag version differs from KeeperLoader.ReleaseVersion")
            # Execute only a matching release tool tree while allowing other uncommitted workspace files.
            helpers = ("candidate.py", "bundle.py", "release.py", "reference_kit.py", "roslyn.py")
            if any((ROOT / "scripts" / p).read_bytes() != (source / "scripts" / p).read_bytes() for p in helpers):
                raise ValueError("Run the packager from the tagged source tree")
            for name in ("global.json", "GameReferences.props"):
                if (ROOT / name).read_bytes() != (source / name).read_bytes():
                    raise ValueError(f"{name} differs from tagged source")
            results.append(stage(folder, source, references, version, revision, args, platform))
        (first, artifacts), (second, repeated) = results
        hashes = {p.name: reference_kit.digest(p) for p in sorted(artifacts.iterdir())}
        if first != second or hashes != {p.name: reference_kit.digest(p) for p in repeated.iterdir()}:
            raise ValueError("Independent builds differ")
        if reference_kit.read(args.references.resolve(), reference_target) != references or (
                reference_kit.digest(args.references / "inputs.json") != kit_digest):
            raise ValueError("Reference kit changed during build")
        if args.compare_game:
            original = reference_kit.installed(args.compare_game.resolve(), reference_target)
            comparison = bundle.compile_mod(source, work / "compare", original, version, revision).read_bytes()
            if comparison != first:
                raise ValueError("Build with real dependencies differs from the reference build")
        runtime = bundle.unpack(first)[3]
        evidence = {"schema": 1, "tag": args.tag, "commit": revision, "target": platform,
                    "sdk": roslyn.sdk()[1].name, "referenceManifestSha256": kit_digest,
                    "builds": 2, "matchesInstalledDependencies": bool(args.compare_game),
                    "pluginSha256": release.sha(first), "runtimeSha256": release.sha(runtime),
                    "artifacts": hashes}
        write_text(artifacts / PROVENANCE, json.dumps(evidence, indent=2, sort_keys=True) + "\n")
        artifacts.rename(destination)
        print(f"PASS two clean {platform} builds, plugin {evidence['pluginSha256']}")
        if args.compare_game:
            print("PASS byte-for-byte comparison with the installed game and BepInEx/Harmony")
