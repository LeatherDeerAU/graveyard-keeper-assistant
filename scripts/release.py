"""Portable archive and runtime evidence checks."""
from collections import Counter
import hashlib
import io
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile
import zipfile

import bundle
import reproduce
import roslyn

ROOT = Path(__file__).resolve().parents[1]
DATA = "BepInEx/KeeperAssistant/"
LOADER = "BepInEx/plugins/KeeperAssistant/KeeperLoader.dll"
MANIFEST = LOADER + ".manifest.json"
MARKER = DATA + "current.txt"
FIXED = {"LICENSE", "START-HERE.txt", LOADER, MANIFEST, MARKER}
NET48_SHA256 = "8a7e348538e7eb91351696911689f49e3d4f63f8bab517432bbe159b8b1104a2"


def sha(data):
    return hashlib.sha256(data).hexdigest()


def marker(data):
    match = re.fullmatch(rb"(KeeperRuntime_[0-9a-f]{32}\.dll) ([0-9a-f]{64})", data.strip())
    if not match:
        raise ValueError("Invalid runtime marker")
    return match[1].decode(), match[2].decode()


def loader_ok(loader, manifest):
    return json.loads(manifest) == {"markerVersion": 1, "sha256": sha(loader)}


def checked(path):
    with zipfile.ZipFile(path) as archive:
        items = archive.infolist()
        if set(archive.namelist()) == {"LICENSE", "START-HERE.txt", bundle.PLUGIN, "SHA256SUMS"}:
            if len(items) != 4 or sum(i.file_size for i in items) > 32 * 1024 * 1024 or any(
                    not i.file_size or stat.S_ISLNK(i.external_attr >> 16) for i in items):
                raise ValueError("Invalid release archive")
            files = {i.filename: archive.read(i) for i in items}
            if files["SHA256SUMS"] != checksums(files):
                raise ValueError("Archive hash mismatch")
            bundle.unpack(files[bundle.PLUGIN])
            return files
        if len(items) != 6 or sum(i.file_size for i in items) > 32 * 1024 * 1024:
            raise ValueError("Unexpected archive size or entry count")
        names = set(archive.namelist())
        if not FIXED <= names or any(not i.file_size or stat.S_ISLNK(i.external_attr >> 16) for i in items):
            raise ValueError("Missing or empty archive entry")
        name, digest = marker(archive.read(MARKER))
        runtime = DATA + "runtime/" + name
        if names != FIXED | {runtime}:
            raise ValueError("Unexpected archive paths")
        files = {key: archive.read(key) for key in names}
        if not loader_ok(files[LOADER], files[MANIFEST]) or sha(files[runtime]) != digest:
            raise ValueError("Loader or runtime hash mismatch")
        return files


def checksums(files):
    return "".join(f"{sha(files[key])}  {key}\n" for key in sorted(files) if key != "SHA256SUMS").encode()


def release_files(image, platform, source=ROOT):
    suffix = "-macOS" if platform == "macOS" else ""
    files = {"LICENSE": (source / "LICENSE").read_bytes(),
             "START-HERE.txt": (bundle.unpack(image)[0] + "\n").encode() +
                               (source / f"docs/reference/START-HERE{suffix}.txt").read_bytes(),
             bundle.PLUGIN: image}
    files["SHA256SUMS"] = checksums(files)
    return files


def identity(files):
    if bundle.PLUGIN in files:
        return bundle.unpack(files[bundle.PLUGIN])[1:3]
    return marker(files[MARKER])


def install(root, files):
    # Only called in newly created temporary directories, never in the Steam tree.
    for name, content in files.items():
        if name.startswith("BepInEx/"):
            path = root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(content)


def verify(path, previous=None):
    current = checked(path)
    prior = checked(previous) if previous else None
    if prior and identity(prior) == identity(current):
        raise ValueError("Expected a distinct previous release")
    keep = {DATA + "user-state/settings.json": b'{"activeTab":2}',
            DATA + "languages/fr.json": b'{}', "BepInEx/config/local.keeper.loader.cfg": b"[Hotkeys]",
            "BepInEx/plugins/Other.dll": b"other"}
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp)
        install(root, keep)
        for version in ([prior, current, prior] if prior else [current]):
            # Rehearse switching formats in an isolated tree. Never leave two plugin IDs active.
            for obsolete in (current.keys() | (prior or {}).keys()) - version.keys():
                if obsolete.startswith("BepInEx/"):
                    (root / obsolete).unlink(missing_ok=True)
            install(root, version)
            for name, data in (version | keep).items():
                if name.startswith("BepInEx/") and (root / name).read_bytes() != data:
                    raise ValueError("Install or rollback mismatch")
        for name in current.keys() | (prior or {}).keys():
            if name.startswith("BepInEx/"):
                (root / name).unlink(missing_ok=True)
        if {p.relative_to(root).as_posix(): p.read_bytes() for p in root.rglob("*") if p.is_file()} != keep:
            raise ValueError("Unexpected uninstall result")
    print("PASS install, " + ("upgrade, rollback, " if prior else "") + "remove, preserve user files")
    print(sha(path.read_bytes()), path.name)


def dependency_hashes():
    lines = (ROOT / "tools/installer/dependencies.sha256").read_text(encoding="ascii").splitlines()
    return {name: digest for digest, name in (line.split() for line in lines)}


def installer_inputs(cache):
    result = {}
    for name, digest in dependency_hashes().items():
        binary = (cache / name).read_bytes()
        if sha(binary) != digest:
            raise ValueError(f"Incorrect dependency: {name}")
        result[name] = binary
    return result


def net48_references(package, folder):
    data = package.read_bytes()
    if sha(data) != NET48_SHA256:
        raise ValueError("Expected Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3")
    result = []
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        for lib in ("mscorlib", "System", "System.Core", "System.Windows.Forms", "System.Drawing"):
            path = folder / (lib + ".dll")
            path.write_bytes(archive.read("build/.NETFramework/v4.8/" + path.name))
            result.append("-r:" + str(path))
    return sorted(result)


def setup_framework(dependencies):
    with zipfile.ZipFile(io.BytesIO(dependencies["bepwin.zip"])) as archive:
        framework = {name: archive.read(name) for name in archive.namelist() if name != "changelog.txt"}
    for name in framework:
        if not re.fullmatch(r"BepInEx/core/[A-Za-z0-9._-]+\.(dll|xml)|winhttp\.dll|doorstop_config\.ini|\.doorstop_version", name):
            raise ValueError(f"Unexpected BepInEx path: {name}")
    return framework


def setup_payload(files, deps, source_name):
    notices = {"Keeper Assistant": files["LICENSE"], "BepInEx": deps["beplicense"],
               "BepInEx README": deps["bepreadme.md"]}
    notices.update((name.removesuffix(".license"), data) for name, data in deps.items() if name.endswith(".license"))
    header = (ROOT / "tools/installer/START-HERE.txt").read_bytes().replace(b"\r\n", b"\n")
    text = header + (
        f"\n\nUnityDoorstop 4.4.0 (winhttp.dll) · LGPL 2.1 · unmodified / без изменений\n"
        f"Source / Исходники · Third-Party Sources · {source_name}\n"
        f"SHA-256 {sha(deps['Doorstop-source.zip'])}\n"
        "https://github.com/NeighTools/UnityDoorstop/tree/851712bfef21c90e01c951e024609e76716d55f9\n"
    ).encode()
    for title, data in notices.items():
        text += f"\n--- {title} ---\n".encode() + data + b"\n"
    text += b"\n--- End ---\n"
    return setup_framework(deps) | {bundle.PLUGIN: files[bundle.PLUGIN], "Notices.txt": text}


def verify_setup_resources(image, files, deps):
    # Read the managed resource table with PEReader. The supplied EXE is never loaded for execution.
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        tool = folder / "SetupResources.dll"
        subprocess.run([*roslyn.compiler(), "-target:exe", "-out:" + str(tool), *roslyn.net10_refs(),
                        ROOT / "tools/installer/SetupResources.cs"], check=True)
        roslyn.net10_runtime_config(tool)
        target = folder / "Setup.exe"
        target.write_bytes(image)
        dotnet, _ = roslyn.sdk()
        result = subprocess.run([dotnet, tool, target], capture_output=True, check=False)
        if result.returncode:
            raise ValueError("Invalid Setup resource table")
        actual = json.loads(result.stdout)
    expected = setup_payload(files, deps, setup_sources_name(files))
    if actual != {name: sha(data) for name, data in expected.items()}:
        differences = sorted(name for name in expected.keys() | actual.keys()
                             if name not in expected or actual.get(name) != sha(expected[name]))
        raise ValueError("Setup resource hashes differ: " + ", ".join(differences))


def setup_sources_name(files):
    version = bundle.unpack(files[bundle.PLUGIN])[0]
    suffix = "Windows-UNVERIFIED" if b"Windows unverified" in files["START-HERE.txt"] else "Windows"
    return f"KeeperAssistant-{version}-Third-Party-Sources-{suffix}.zip"


def verify_setup(image, files):
    plugin = files[bundle.PLUGIN]
    embedded = len(plugin).to_bytes(4, "little") + plugin
    if not image.startswith(b"MZ") or image.count(embedded) != 1 or zipfile.is_zipfile(io.BytesIO(image)):
        raise ValueError("Unexpected Setup contents or mismatched plugin")
    pins = dependency_hashes()
    source = setup_sources_name(files)
    if (source.encode() not in image or pins["Doorstop-source.zip"].encode() not in image):
        raise ValueError("Setup has no matching source reference")
    licenses = {"Keeper Assistant": sha(files["LICENSE"]), "BepInEx": pins["beplicense"],
                "BepInEx README": pins["bepreadme.md"]}
    licenses.update((k.removesuffix(".license"), v) for k, v in pins.items() if k.endswith(".license"))
    for name, digest in licenses.items():
        marker = f"\n--- {name} ---\n".encode()
        pos = image.find(marker)
        if pos < 0:
            raise ValueError("Missing license: " + name)
        start = pos + len(marker)
        end = image.find(b"\n\n--- ", start)
        if end == -1 or sha(image[start:end]) != digest:
            raise ValueError("Invalid license: " + name)


def verify_windows(archive, setup=None, vortex=None, extension=None, sources=None, installer_deps=None):
    """Check artifacts without running Setup, Vortex or the game."""
    files = checked(archive)
    if bundle.PLUGIN not in files or b"Windows x86" not in files["START-HERE.txt"]:
        raise ValueError("Provide the manual Windows release ZIP")
    if setup:
        image = setup.read_bytes()
        verify_setup(image, files)
        checksum = Path(str(setup) + ".sha256")
        if checksum.exists() and checksum.read_text(encoding="ascii").split() != [sha(image), setup.name]:
            raise ValueError("Setup SHA-256 mismatch")
        if installer_deps is not None:
            verify_setup_resources(image, files, installer_deps)
            print("PASS Setup resource table, plugin, notices and pinned framework")
        else:
            print("PASS Setup embedded plugin and notices")
    if sources:
        if sha(sources.read_bytes()) != dependency_hashes()["Doorstop-source.zip"]:
            raise ValueError("Expected the original UnityDoorstop 4.4.0 sources")
        print("PASS pinned UnityDoorstop source archive")
    if vortex:
        with zipfile.ZipFile(vortex) as z:
            expected = {"KeeperAssistant.dll": files[bundle.PLUGIN], "LICENSE": files["LICENSE"]}
            members = z.namelist()
            if (sorted(members) != sorted(expected) or any(
                    stat.S_ISLNK(i.external_attr >> 16) or i.file_size != len(expected[i.filename])
                    or z.read(i) != expected[i.filename] for i in z.infolist())):
                raise ValueError("Vortex archive differs from the manual ZIP")
        print("PASS Vortex test ZIP, plugin and license match", flush=True)
        if extension:
            subprocess.run(["node", ROOT / "tools/installer/check-vortex.cjs", extension, *members], check=True)


def payload(runtime, loader):
    binary = runtime.read_bytes()
    host = loader.read_bytes()
    return {"LICENSE": (ROOT / "LICENSE").read_bytes(),
            "START-HERE.txt": (ROOT / "docs/reference/START-HERE-macOS.txt").read_bytes(),
            LOADER: host, MANIFEST: json.dumps({"markerVersion": 1, "sha256": sha(host)}).encode(),
            MARKER: (runtime.name + " " + sha(binary)).encode(),
            DATA + "runtime/" + runtime.name: binary}


def write_zip(path, files):
    # Stored entries keep bytes independent of the host zlib and its version.
    with zipfile.ZipFile(path, "x") as archive:
        for name in sorted(files):
            entry = zipfile.ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
            entry.create_system = 3
            entry.external_attr = (stat.S_IFREG | 0o644) << 16
            archive.writestr(entry, files[name])


def doctor(game, expected=None):
    # Never echo paths, exception messages, user state or raw loader diagnostics.
    result = {"platform": sys.platform, "bepinex": (game / "BepInEx/core/BepInEx.dll").is_file(),
              "loader": False, "runtime": False, "last_status": "unknown"}
    plugins = game / "BepInEx/plugins"
    candidates = [p for p in plugins.rglob("*") if p.name.lower() in ("keeperassistant.dll", "keeperloader.dll") and p.is_file()]
    if expected is not None:
        result["package_matches"] = False
    if len(candidates) > 1:
        result["last_status"] = "conflict"
        return result
    if candidates and candidates[0].name.lower() == "keeperassistant.dll":
        try:
            image = candidates[0].read_bytes()
            version, name, digest, _ = bundle.unpack(image)
            revision = bundle.commit(image)
            result.update(version=version, commit=revision, build=digest[:10], runtime=True, loader=True)
            if expected is not None:
                result["package_matches"] = expected.get(bundle.PLUGIN) == image
            status = read_json(game / DATA / "loader-status.json")
            if isinstance(status, dict):
                matches = (status.get("version"), status.get("revision"), status.get("runtimeSha256")) == (
                    version, name, digest) and (revision is None or status.get("commit") == revision)
                result["last_status"] = "error" if status.get("error") else "matches" if matches else "different"
        except (OSError, ValueError):
            pass
        return result
    try:
        result["loader"] = loader_ok((game / LOADER).read_bytes(), (game / MANIFEST).read_bytes())
    except (OSError, ValueError):
        pass
    try:
        name, digest = marker((game / MARKER).read_bytes())
        result["runtime"] = sha((game / DATA / "runtime" / name).read_bytes()) == digest
        status = json.loads((game / DATA / "loader-status.json").read_bytes())
        if isinstance(status, dict):
            result["last_status"] = ("error" if status.get("error") else
                                     "matches" if status.get("revision") == name and
                                     status.get("runtimeSha256") == digest else "different")
    except (OSError, ValueError):
        pass
    return result


def read_json(path):
    return json.loads(path.read_bytes())


def check_diagnostic(package, path, vortex=False):
    """Match the running payload to the manual ZIP. Do not print untrusted report fields."""
    if bundle.PLUGIN not in package:
        raise ValueError("Expected a single-plugin package")
    version, _, digest, _ = bundle.unpack(package[bundle.PLUGIN])
    guide = package["START-HERE.txt"]
    if b"Windows x86" in guide:
        platform, bits = "WindowsPlayer", 32
    elif b"macOS x64" in guide:
        platform, bits = "OSXPlayer", 64
    else:
        raise ValueError("Unknown package target")
    try:
        report, _ = reproduce.read_report(path)
    except (ValueError, zipfile.BadZipFile, RuntimeError) as error:
        raise ValueError("Invalid diagnostic ZIP") from error
    env = report.get("environment")
    if not isinstance(env, dict) or (env.get("mod"), report.get("build"), report.get("runtimeSha256")) != (
            version, digest[:10], digest):
        raise ValueError("Report identity differs from package")
    commit = bundle.commit(package[bundle.PLUGIN])
    if commit and env.get("commit") != commit:
        raise ValueError("Report Git SHA differs from package")
    if env.get("platform") != platform or env.get("processBits") != bits:
        raise ValueError(f"Expected a report from {platform} {bits}-bit")
    loaders = ("5.4.23.3", "5.4.23.6") if vortex and platform == "WindowsPlayer" else ("5.4.23.3",)
    if env.get("game") != "1.407" or env.get("bepInEx") not in loaders:
        raise ValueError("Report is outside the Steam 1.407 / BepInEx " + " or ".join(loaders) + " test matrix")
    components = report.get("components")
    if (type(report.get("reloads")) is not int or report["reloads"] != 1
            or not isinstance(components, dict)
            or any(components.get(key) != "ok" for key in ("loader", "collector", "overlay"))
            or report.get("failed") != [] or report.get("faults") != []):
        raise ValueError("Check activation, component health and failures in the report")
    display = report.get("display")
    if not isinstance(display, dict) or display.get("language") not in ("en", "ru"):
        raise ValueError("Missing supported UI language")
    return display["language"], env["bepInEx"]


def review(folder, package=None):
    """Check capture provenance without copying game data into the PR."""
    job = read_json(folder / "capture-job.json")
    results = read_json(folder / "results.json")
    cases = results["cases"]
    expected = {c["id"] for c in job["cases"]}
    if not expected or len(cases) != len(expected) or {c["id"] for c in cases} != expected:
        raise ValueError("Incomplete comparison")
    if package:
        name, digest = identity(package)
        if bundle.PLUGIN in package:
            version, _, _, _ = bundle.unpack(package[bundle.PLUGIN])
            status = read_json(folder / "loader-status.json")
            if not job.get("embedded") or status.get("version") != version or status.get("reloadCount") != 1:
                raise ValueError("Expected a single activation of the embedded release build")
            reports = list((folder / "reports").glob("report-*.zip"))
            required_reports = Counter(c["language"] for c in job["cases"] for _ in job["passes"]
                                       if c.get("experiment") == "report" and c.get("percent") == 150)
            observed_reports = Counter(check_diagnostic(package, path)[0] for path in reports)
            if observed_reports != required_reports:
                raise ValueError("Diagnostic ZIP count or language does not match the capture passes")
        if job.get("loaderSha256") != sha(package[bundle.PLUGIN if bundle.PLUGIN in package else LOADER]):
            raise ValueError("Loader differs from package")
        if [p["name"] for p in job["passes"]] != ["before", "after", "repeat"]:
            raise ValueError("Missing package repeat pass")
        for stage in ("before", "after", "repeat"):
            rows = (folder / stage / "frames.jsonl").read_text(encoding="utf-8-sig").splitlines()
            frames = [json.loads(line) for line in rows]
            if (len(frames) != len(expected) or {r["id"] for r in frames} != expected or
                    any(r["sha256"] != digest for r in frames)):
                raise ValueError("Incomplete frames or runtime differs from package")
        status = read_json(folder / "loader-status.json")
        if status["runtimeSha256"] != digest or status.get("revision") != name or status.get("error"):
            raise ValueError("Loader did not confirm the runtime")
    repeated = sum(c.get("repeatable") is True for c in cases)
    changed = sum(bool(c["changed"]) for c in cases)
    passed = results["ok"] and not results["problems"] and all(not c["issues"] for c in cases)
    if package:
        passed = passed and repeated == len(cases)
    width, height = int(job["width"]), int(job["height"])
    print(f"- Unity {width}×{height} | {'PASS' if passed else 'REVIEW'} | {len(cases)} cases | "
          f"{changed} changed | {repeated} stable repeats")
    return expected, passed


def report(args):
    package = checked(args.archive) if args.archive else None
    covered = set()
    ok = True
    for folder in args.runs:
        names, passed = review(folder, package)
        covered.update(names)
        ok &= passed
    if package:
        required = read_json(ROOT / "tools/ui-review/capture/cases-rd.json")
        missing = {c["id"] for c in required} - covered
        if missing:
            raise ValueError(f"{len(missing)} release scenarios missing")
        print(f"- ZIP SHA-256 `{sha(args.archive.read_bytes())}`")
    if args.game:
        source = args.runs[0].resolve()
        target = source / "benchmark.json"
        subprocess.run([sys.executable, ROOT / "tools/Benchmark.py", "--dotnet",
                        os.environ.get("KEEPER_DOTNET", "dotnet"), "--game-root", args.game.resolve(),
                        "--state", source / "state.json", "--catalog", source / "recipes.json",
                        "--json", target], cwd=ROOT, check=True, stdout=subprocess.DEVNULL)
        print("\n.NET 10 microbenchmarks\n\n| Operation | ms/op | bytes/op |\n|---|---:|---:|")
        for name, row in read_json(target)["metrics"].items():
            print(f"| {name} | {row['ms']:.6f} | {row['bytes']} |")
    if not ok:
        raise SystemExit(2)
