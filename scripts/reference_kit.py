"""Prepare and consume a private compile kit from a licensed local installation."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile

import roslyn

ROOT = roslyn.ROOT
REFASMER_SHA256 = "5201a0ef68eb0695886912fb78c07b7e58f1b547280e3a1bd916b5c28fcd6ebd"
REFASMER_URL = ("https://api.nuget.org/v3-flatcontainer/jetbrains.refasmer.clitool/2.0.3/"
               "jetbrains.refasmer.clitool.2.0.3.nupkg")
GAME_ASSEMBLIES = ("Assembly-CSharp.dll", "Assembly-CSharp-firstpass.dll")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def names():
    graph = ET.parse(ROOT / "GameReferences.props")
    return [name + ".dll" for name in graph.find(".//GameReference").attrib["Include"].split(";")]


def installed(game, platform):
    folder = ("Graveyard Keeper.app/Contents/Resources/Data/Managed" if platform == "macOS"
              else "Graveyard Keeper_Data/Managed")
    return [game / folder / name for name in names()] + [
        game / "BepInEx/core" / name for name in ("BepInEx.dll", "0Harmony.dll")]


def read(kit, platform):
    manifest = json.loads((kit / "inputs.json").read_bytes())
    expected = names() + ["BepInEx.dll", "0Harmony.dll"]
    if (manifest.get("schema"), manifest.get("target"), manifest.get("refasmer")) != (1, platform, REFASMER_SHA256):
        raise ValueError(f"Expected a local reference kit for {platform}")
    files = manifest["files"]
    if set(files) != set(expected) or {p.name for p in kit.iterdir()} != set(expected) | {"inputs.json"}:
        raise ValueError("Unexpected files in the local reference kit")
    paths = [kit / name for name in expected]
    if any(path.is_symlink() or digest(path) != files[path.name] for path in paths):
        raise ValueError("Reference kit differs from its manifest")
    return paths


def create(game, platform, package, output):
    if digest(package) != REFASMER_SHA256:
        raise ValueError("Expected the pinned JetBrains.Refasmer.CliTool 2.0.3 package")
    output.parent.mkdir(parents=True, exist_ok=True)
    if output.exists():
        raise FileExistsError(output)
    original = installed(game, platform)
    with tempfile.TemporaryDirectory(dir=output.parent, prefix="reference-kit-") as directory:
        stage = Path(directory)
        tools = stage / "tools"
        kit = stage / "kit"
        kit.mkdir()
        staging = stage / "input"
        staging.mkdir()
        prefix = "tools/net6.0/any/"
        with zipfile.ZipFile(package) as archive:
            for name in archive.namelist():
                if name.startswith(prefix) and not name.endswith("/"):
                    archive.extract(name, tools)
        for path in original:
            shutil.copyfile(path, staging / path.name)
        dotnet, _ = roslyn.sdk()
        compiler = [dotnet, "--roll-forward", "Major", tools / prefix / "RefasmerCliTool.dll", "--outputdir", kit]
        # Roslyn needs the complete core-library metadata to emit the same runtime.
        core = "mscorlib.dll"
        subprocess.run([*compiler, "--all", staging / core], check=True)
        subprocess.run([*compiler, "--omit-non-api-members=true",
                        *(staging / path.name for path in original if path.name != core)], check=True)
        for name in (*GAME_ASSEMBLIES, core):
            if (kit / name).stat().st_size >= (staging / name).stat().st_size:
                raise ValueError(f"Expected a stripped reference: {name}")
        files = {path.name: digest(path) for path in kit.iterdir()}
        manifest = {"schema": 1, "target": platform, "refasmer": REFASMER_SHA256,
                    "metadataOnly": True, "files": files}
        (kit / "inputs.json").write_text(json.dumps(manifest, sort_keys=True) + "\n", encoding="ascii", newline="\n")
        read(kit, platform)
        kit.rename(output)


def main():
    parser = argparse.ArgumentParser(description=__doc__, epilog=REFASMER_URL)
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--target", choices=("Windows", "macOS"), required=True)
    parser.add_argument("--refasmer", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    create(args.game.resolve(), args.target, args.refasmer.resolve(), args.output.resolve())


if __name__ == "__main__":
    main()
