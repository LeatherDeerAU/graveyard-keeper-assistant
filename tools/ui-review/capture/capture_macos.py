"""macOS backend for capture.py. Only the disposable copy runs Unity."""
from contextlib import contextmanager
from functools import cache
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

APP = "Graveyard Keeper.app"
DEFAULT_GAME = Path.home() / "Library/Application Support/Steam/steamapps/common/Graveyard Keeper"


def game_root():
    return Path(os.environ.get("KEEPER_GAME_ROOT", DEFAULT_GAME))


@cache
def sdk():
    dotnet = os.environ.get("KEEPER_DOTNET", "dotnet")
    lines = subprocess.check_output([dotnet, "--list-sdks"], text=True).splitlines()
    versions = [s for s in lines if s.startswith("10.")]
    if not versions:
        raise RuntimeError("Set KEEPER_DOTNET to the executable of a .NET 10 SDK")
    version, location = versions[-1].split(" [", 1)
    return dotnet, Path(location.rstrip("]")) / version / "Roslyn/bincore/csc.dll"


def compile_dll(target, sources, references):
    dotnet, csc = sdk()
    subprocess.run([dotnet, csc, "-nologo", "-noconfig", "-nostdlib+", "-langversion:5",
                    "-target:library", "-out:" + str(target),
                    *("-r:" + str(p) for p in references), *sources], check=True)


def rebuild(repo, game, output=None):
    command = [sys.executable, repo / "scripts/macos/Build-macos.py",
               "--dotnet", sdk()[0], "--check-only", "--game-root", game]
    if output is not None:
        command.extend(("--output", output))
    result = subprocess.run(command,
                            text=True, stdout=subprocess.PIPE)
    if result.returncode:
        print(result.stdout, file=sys.stderr)
        result.check_returncode()
    line = result.stdout.splitlines()[-1]
    path = Path(line.removeprefix("Compiled without installing: "))
    return path.resolve(strict=True)


@contextmanager
def sandbox(game, temp):
    with tempfile.TemporaryDirectory(prefix="KeeperCapture-", dir=temp) as folder:
        root = Path(folder).resolve()
        app = root / APP
        # APFS clone on the same volume, ordinary copy on other filesystems.
        subprocess.run(["/bin/cp", "-cR", game / APP, app], check=True)
        info = app / "Contents/Info.plist"
        props = plistlib.loads(info.read_bytes())
        props.update(LSBackgroundOnly=True, CFBundleIdentifier="local.keeper.capture",
                     CFBundleExecutable="KeeperQA")
        subprocess.run(["clang++", "-arch", "x86_64", "-std=c++14", "-framework", "AppKit",
                        Path(__file__).with_name("BackgroundPlayer.mm"),
                        app / "Contents/Frameworks/UnityPlayer.dylib",
                        "-Wl,-rpath,@executable_path/../Frameworks", "-Wl,-export_dynamic",
                        "-o", app / "Contents/MacOS/KeeperQA"], check=True)
        info.write_bytes(plistlib.dumps(props))
        shutil.copy2(game / "libdoorstop.dylib", root)
        yield root


def prepare_loader(repo, plugins, managed, refs, packaged=False):
    refs.extend(managed / (name + ".dll") for name in (
        "mscorlib", "System", "System.Core", "UnityEngine.InputLegacyModule",
        "UnityEngine.TextRenderingModule"))
    if packaged:
        return
    host = ET.parse(repo / "Sources.props").findall("./ItemGroup/HostSource")
    compile_dll(plugins / "KeeperLoader.dll", [repo / node.attrib["Include"] for node in host], refs)


# Fail closed even if Unity starts without the QA plugin. HOME alone does not
# redirect every macOS API. Restrict writes to the copy and the new report.
PROFILE = """
(version 1)
(allow default)
(deny network*)
; Keep FMOD off the physical output even before the capture plugin starts.
(deny mach-lookup (global-name "com.apple.audio.coreaudiod") (global-name "com.apple.audio.audiohald"))
(deny file-write*)
(allow file-write* (subpath (param "ROOT")) (subpath (param "REPORT")) (literal "/dev/null"))
(deny file-read* (subpath (param "SAVES")) (subpath (param "LEGACY")) (subpath (param "STEAM")))
"""


def personal_saves(support):
    return (support / "Lazy Bear Games/Graveyard Keeper",
            support / "unity.Lazy Bear Games.Graveyard Keeper", support / "Steam/userdata")


def is_copied_slot(save):
    support = Path.home() / "Library/Application Support"
    denied = [path.resolve() for path in personal_saves(support)]
    return all(not any(save.with_suffix(ext).resolve().is_relative_to(path) for path in denied) for ext in (".dat", ".info"))


def launch(args, root, output, env):
    support = Path.home() / "Library/Application Support"
    saves, legacy, steam = personal_saves(support)
    home = root / "home"
    home.mkdir()
    temp = root / "tmp"
    temp.mkdir()
    app = root / APP
    binary = app / "Contents/MacOS/KeeperQA"
    sandbox_command = [
        "/usr/bin/sandbox-exec", "-D", f"ROOT={root}", "-D", f"REPORT={getattr(args, 'report_root', output)}",
        "-D", f"SAVES={saves}", "-D", f"LEGACY={legacy}", "-D", f"STEAM={steam}", "-p", PROFILE,
    ]
    player = [binary, "-force-metal", "-screen-fullscreen", "0",
              "-screen-width", str(args.width), "-screen-height", str(args.height),
              "-logFile", output / "player.log"]
    if env.get("KEEPER_CAPTURE_OPERATOR") == "1":
        player.insert(1, "-noaudio")
    # sandbox-exec is a system binary. Set Doorstop variables after it starts.
    variables = dict(HOME=str(home), CFFIXED_USER_HOME=str(home), TMPDIR=str(temp) + "/",
                     PATH="/usr/bin:/bin", KEEPER_CAPTURE_JOB=env["KEEPER_CAPTURE_JOB"],
                     KEEPER_CAPTURE_WATCH=env["KEEPER_CAPTURE_WATCH"],
                     KEEPER_CAPTURE_FAST_WAIT=env.get("KEEPER_CAPTURE_FAST_WAIT", "0"),
                     KEEPER_CAPTURE_OPERATOR=env.get("KEEPER_CAPTURE_OPERATOR", "0"),
                     DYLD_INSERT_LIBRARIES=str(root / "libdoorstop.dylib"),
                     DYLD_LIBRARY_PATH=str(root), DOORSTOP_ENABLED="1",
                     DOORSTOP_TARGET_ASSEMBLY=str(root / "BepInEx/core/BepInEx.Preloader.dll"))
    command = [*sandbox_command, "/usr/bin/env", "-i", *(f"{k}={v}" for k, v in variables.items()), *player]
    with (output / "console.log").open("wb") as stream:
        return subprocess.Popen(command, cwd=root, env={"PATH": "/usr/bin:/bin"},
                                stdout=stream, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL)
