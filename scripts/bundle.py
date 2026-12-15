"""Release builds embed the tested runtime. Development builds still use current.txt."""
import hashlib
import re
import subprocess
import xml.etree.ElementTree as ET

import roslyn

ROOT = roslyn.ROOT
PLUGIN = "BepInEx/plugins/KeeperAssistant/KeeperAssistant.dll"
HEADER = re.compile(rb"KA-BUNDLE-1 ([0-9]+\.[0-9]+\.[0-9]+(?:-rc\.[0-9]+)?) "
                    rb"(KeeperRuntime_[a-f0-9]{32}\.dll) ([a-f0-9]{64}) ([0-9]{1,8})\n")

SOURCE = re.compile(rb"KA-SOURCE-1 ([0-9a-f]{40})\n")


def commit(image):
    matches = SOURCE.findall(image)
    if len(matches) > 1:
        raise ValueError("Multiple source revisions in one plugin")
    return matches[0].decode("ascii") if matches else None


def unpack(image):
    matches = list(HEADER.finditer(image))
    if len(matches) != 1 or not image.startswith(b"MZ"):
        raise ValueError("Invalid Keeper Assistant release")
    match, = matches
    version, name, digest, size = (part.decode("ascii") for part in match.groups())
    runtime = image[match.end():match.end() + int(size)]
    if not runtime.startswith(b"MZ") or len(runtime) != int(size) or hashlib.sha256(runtime).hexdigest() != digest:
        raise ValueError("Invalid embedded runtime")
    return version, name, digest, runtime


def compile_mod(source, folder, references, version, revision):
    if not re.fullmatch(r"[0-9a-f]{40}", revision):
        raise ValueError("Expected the full Git SHA")
    folder.mkdir()
    graph = ET.parse(source / "Sources.props")

    def build(target, tags, options=(), generated=()):
        sources = [source / node.attrib["Include"] for tag in tags for node in graph.iter(tag)]
        subprocess.run([*roslyn.compiler(), "-target:library", "-out:" + str(target),
                        f"-pathmap:{source}=/_/src,{folder}=/_/obj", *options,
                        *("-r:" + str(path) for path in references), *sources, *generated],
                       cwd=source, check=True)

    # The assembly name is part of the loader contract. Its identity is stable for this tag.
    identity = hashlib.sha256(f"{version} {revision}".encode("ascii")).hexdigest()[:32]
    runtime = folder / f"KeeperRuntime_{identity}.dll"
    build(runtime, ("CoreSource", "RuntimeSource"))

    binary = runtime.read_bytes()
    marker = f"{runtime.name} {hashlib.sha256(binary).hexdigest()}"
    header = f"KA-BUNDLE-1 {version} {marker} {len(binary)}\n".encode("ascii")
    if not HEADER.fullmatch(header):
        raise ValueError("Invalid release metadata")
    resource = folder / "runtime.bin"
    resource.write_bytes(header + binary)
    provenance = folder / "commit.txt"
    provenance.write_bytes(f"KA-SOURCE-1 {revision}\n".encode("ascii"))
    info = folder / "BundleInfo.cs"
    info.write_text('internal static class BundleInfo {\n'
                    f'    internal const string Label = "{version}", Marker = "{marker}";\n'
                    f'    internal const string Commit = "{revision}";\n'
                    f'    internal const int HeaderSize = {len(header)}, Size = {len(binary)};\n'
                    '}\n', encoding="ascii", newline="\n")
    host = folder / "KeeperAssistant.dll"
    build(host, ("HostSource",), ("-define:KEEPER_RELEASE", f"-resource:{resource},KeeperAssistant.runtime",
                                   f"-resource:{provenance},KeeperAssistant.commit"), (info,))
    image = host.read_bytes()
    if unpack(image)[3] != binary or commit(image) != revision:
        raise ValueError("Embedded runtime or commit differs from the inputs")
    return host
