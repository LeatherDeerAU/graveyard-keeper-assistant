"""Build offline Windows Setup and run its maintenance tests on temporary Steam libraries."""
import argparse
import io
import json
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "scripts"))
import release
from release import bundle, sha
import roslyn

EXE = "KeeperAssistant-Setup.exe"
COMMON = ["Setup.cs", "Maintenance.cs", "Transaction.cs"]


def resources(tmp, files, deps, source_name):
    payload = release.setup_payload(files, deps, source_name)
    args = []
    for index, (name, data) in enumerate(payload.items()):
        path = tmp / f"payload{index}"
        path.write_bytes(data)
        args.append(f"-resource:{path},{name}")
    return payload, args


def build(tmp, mod, deps, source_name, info, net48, trial, previous):
    payload, resource_args = resources(tmp, mod, deps, source_name)
    framework = {name: data for name, data in payload.items() if name not in {bundle.PLUGIN, "Notices.txt"}}
    dotnet, _ = roslyn.sdk()
    net48_refs = release.net48_references(net48, tmp)
    generated = tmp / "Build.cs"
    generated.write_text(
        "static class Build {\n"
        f'    internal const string Label = "{info[0]}", ShortHash = "{info[2][:10]}";\n'
        '    internal static readonly string[] Framework = {' + ", ".join(map(json.dumps, framework)) + '};\n'
        '    internal static readonly System.Collections.Generic.Dictionary<string,string> Hashes = '
        'new System.Collections.Generic.Dictionary<string,string> {\n' +
        "".join(f'        {{"{name}", "{sha(data)}"}},\n' for name, data in payload.items()) + '    };\n'
        f'    internal const bool Trial = {str(trial).lower()};\n'
        "}\n", encoding="ascii", newline="\n")
    base = [*roslyn.compiler(), f"-pathmap:{ROOT}=/_/src,{tmp}=/_/obj",
            *resource_args, *[HERE / p for p in COMMON], generated]
    exe = tmp / EXE
    subprocess.run(base + ["-target:winexe", "-win32manifest:" + str(HERE / "Setup.manifest"),
                           "-out:" + str(exe), HERE / "Window.cs", *net48_refs], check=True)
    test = tmp / "Tests.dll"
    subprocess.run(base + ["-define:TEST", "-target:exe", "-out:" + str(test), HERE / "Tests.cs",
                           HERE / "SetupResources.cs", *roslyn.net10_refs()], check=True)
    roslyn.net10_runtime_config(test)
    root = tmp / "fixtures"
    root.mkdir()
    (root / "test-bep.dll").write_bytes(framework["BepInEx/core/BepInEx.dll"])
    if previous:
        prior = release.checked(previous)
        if release.LOADER not in prior:
            raise ValueError("Expected a split build for --legacy")
        release.install(root / "previous", prior)
    subprocess.run([dotnet, test, root, exe], check=True)
    for library in ["Библиотека игр", "Existing"]:
        game = root / library / "steamapps/common/Graveyard Keeper"
        for name, data in payload.items():
            if name != "Notices.txt" and (game / name).read_bytes() != data:
                raise ValueError("Installed file mismatch: " + name)
        if library == "Existing" and any((game / path).read_text() != "preserve" for path in
                                         ["BepInEx/plugins/Other.dll", "changelog.txt"]):
            raise ValueError("Unrelated file changed")
    return exe.read_bytes()


def output(path, data):
    with path.open("xb") as target:
        target.write(data)
    if path.read_bytes() != data:
        raise ValueError(f"Write failed: {path}")
    with Path(str(path) + ".sha256").open("x", encoding="ascii", newline="\n") as checksum:
        checksum.write(f"{sha(data)}  {path.name}\n")
    print(path, sha(data), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("--deps", type=Path, required=True)
    parser.add_argument("--net48", type=Path, default=ROOT / ".cache/net48-refs.zip")
    parser.add_argument("--output", type=Path)
    parser.add_argument("--vortex-extension", type=Path, help="Test against the pinned extension with Node")
    parser.add_argument("--legacy", type=Path, help="Rehearse migration and rollback of a real split ZIP")
    args = parser.parse_args()
    archive = args.archive.resolve()
    out = args.output or archive.parent
    out.mkdir(parents=True, exist_ok=True)
    original = archive.read_bytes()
    files = release.checked(io.BytesIO(original))
    license_text = (ROOT / "LICENSE").read_text(encoding="utf-8").encode()
    if bundle.PLUGIN not in files or files["LICENSE"].replace(b"\r\n", b"\n") != license_text:
        raise ValueError("Expected the release plugin and original license")
    info = bundle.unpack(files[bundle.PLUGIN])
    version = info[0]
    trial = b"Windows unverified" in files["START-HERE.txt"]
    suffix = "Windows-UNVERIFIED" if trial else "Windows"
    prefix = f"KeeperAssistant-{version}-"
    manual = out / f"{prefix}Manual-{suffix}.zip"
    setup = out / f"{prefix}Setup-{suffix}.exe"
    sources = out / f"{prefix}Third-Party-Sources-{suffix}.zip"
    vortex = out / f"{prefix}Vortex-TEST-{suffix}.zip"
    if archive.name not in (f"{prefix}{suffix}.zip", manual.name) or b"Windows x86" not in files["START-HERE.txt"]:
        raise ValueError("Use the original Windows archive")
    copy_manual = manual.resolve() != archive
    outputs = [setup, sources, vortex] + ([manual] if copy_manual else [])
    for path in outputs:
        if path.exists() or Path(str(path) + ".sha256").exists():
            raise FileExistsError(f"Choose a fresh output directory: {path}")
    deps = release.installer_inputs(args.deps)
    with tempfile.TemporaryDirectory() as folder:
        tmp = Path(folder)
        # Reuse the exact bytes that passed validation even if the input is replaced mid-build.
        staged = tmp / manual.name
        staged.write_bytes(original)
        image = build(tmp, files, deps, sources.name, info, args.net48, trial, args.legacy)
        release.write_zip(tmp / vortex.name, {"KeeperAssistant.dll": files[bundle.PLUGIN], "LICENSE": files["LICENSE"]})
        (tmp / setup.name).write_bytes(image)
        (tmp / sources.name).write_bytes(deps["Doorstop-source.zip"])
        release.verify_windows(staged, tmp / setup.name, tmp / vortex.name, args.vortex_extension, tmp / sources.name)
        if copy_manual:
            output(manual, original)
        for path in (sources, vortex, setup):
            output(path, (tmp / path.name).read_bytes())


if __name__ == "__main__":
    main()
