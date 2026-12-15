"""Fetch the SHA-256 pinned public inputs for the offline installer."""
import argparse
from pathlib import Path
import sys
import tempfile
from urllib.request import Request, urlopen

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parents[1] / "scripts"))
import release
import upstream_sources

BEPINEX = "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x86_5.4.23.3.zip"
NET48 = ("https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/"
         "microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg")
VORTEX = ("https://raw.githubusercontent.com/p1xel8ted/Game-Mods/0ba8ba39a8c589c55d90dd04c1f438da89b99300/"
          "Vortex%20Extensions/Graveyard%20Keeper/index.js")


def fetch(path, url, expected, *, line_endings=None):
    if path.exists():
        if release.sha(path.read_bytes()) != expected:
            raise ValueError(f"{path}: existing file differs from the pinned input")
        return
    with urlopen(Request(url, headers={"User-Agent": "Keeper-Assistant-build"}), timeout=60) as response:
        data = response.read()
    if line_endings:
        data = data.replace(b"\r\n", b"\n")
        if line_endings == "lf-final" and not data.endswith(b"\n"):
            data += b"\n"
    if release.sha(data) != expected:
        raise ValueError(f"{path.name}: public download differs from the pinned input")
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=path.parent) as temp:
        downloaded = Path(temp) / path.name
        downloaded.write_bytes(data)
        downloaded.replace(path)
    print(path, flush=True)


def prepare(cache, net48, vortex=None):
    pins = release.dependency_hashes()
    projects = {p["name"]: p for p in upstream_sources.locked_sources()}
    doorstop = projects["UnityDoorstop"]
    repo = doorstop["repository"].removeprefix("https://github.com/")
    fetch(cache / "bepwin.zip", BEPINEX, pins["bepwin.zip"])
    fetch(cache / "Doorstop-source.zip", f"https://codeload.github.com/{repo}/zip/{doorstop['commit']}",
          pins["Doorstop-source.zip"])
    notices = {
        "beplicense": ("BepInEx", "LICENSE"),
        "bepreadme.md": ("BepInEx", "README.md"),
        "BepHarmony.license": ("BepInEx.Harmony", "LICENSE"),
        "Harmony.license": ("HarmonyX", "LICENSE.Harmony"),
        "HarmonyX.license": ("HarmonyX", "LICENSE"),
        "MonoMod.license": ("MonoMod", "LICENSE"),
        "Cecil.license": ("Mono.Cecil", "LICENSE.txt"),
        "Doorstop.license": ("UnityDoorstop", "LICENSE"),
    }
    line_endings = {"HarmonyX.license": "lf", "Harmony.license": "lf-final"}
    for name in sorted(pins.keys() - {"bepwin.zip", "Doorstop-source.zip"}):
        project, member = notices[name]
        ref = projects[project]
        repo = ref["repository"].removeprefix("https://github.com/")
        fetch(cache / name, f"https://raw.githubusercontent.com/{repo}/{ref['commit']}/{member}",
              pins[name], line_endings=line_endings.get(name))
    fetch(net48, NET48, release.NET48_SHA256)
    if vortex:
        fetch(vortex, VORTEX, (HERE / "vortex.sha256").read_text(encoding="ascii").strip())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--deps", type=Path, required=True)
    parser.add_argument("--net48", type=Path, required=True)
    parser.add_argument("--vortex-extension", type=Path)
    args = parser.parse_args()
    prepare(args.deps, args.net48, args.vortex_extension)
