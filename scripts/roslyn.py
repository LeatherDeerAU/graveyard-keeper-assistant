"""Use the same pinned compiler for all release payloads."""
from functools import lru_cache
import json
import os
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


@lru_cache
def sdk():
    executable = os.environ.get("KEEPER_DOTNET", "dotnet")
    configuration = json.loads((ROOT / "global.json").read_bytes())["sdk"]
    version = subprocess.check_output([executable, "--version"], cwd=ROOT, text=True).strip()
    if version != configuration["version"]:
        raise ValueError(f"Expected .NET SDK {configuration['version']}, got {version}")
    entries = subprocess.check_output([executable, "--list-sdks"], cwd=ROOT, text=True)
    location, = [line.split(" [", 1)[1][:-1] for line in entries.splitlines()
                 if line.startswith(version + " [") and line.endswith("]")]
    return executable, Path(location) / version


def compiler():
    executable, tools = sdk()
    return [executable, tools / "Roslyn/bincore/csc.dll", "-nologo", "-noconfig", "-nostdlib+",
            "-deterministic+", "-optimize+", "-langversion:5"]


def net10_reference_paths():
    _, tools = sdk()
    bundles = ET.parse(tools / "Microsoft.NETCoreSdk.BundledVersions.props")
    reference, = [node for node in bundles.iter("KnownFrameworkReference")
                  if node.get("Include") == "Microsoft.NETCore.App" and node.get("TargetFramework") == "net10.0"]
    pack = tools.parents[1] / "packs" / reference.get("TargetingPackName") / reference.get("TargetingPackVersion")
    references = sorted((pack / "ref/net10.0").glob("*.dll"))
    if not references:
        raise ValueError(f"Missing SDK targeting pack {pack.name}")
    return references


def net10_refs():
    return ["-r:" + str(path) for path in net10_reference_paths()]


def net10_runtime_config(tool):
    tool.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net10.0", "framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}}}))
