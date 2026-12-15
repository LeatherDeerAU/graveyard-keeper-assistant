"""Verify the locked upstream trees and collect source files for the handoff."""
import argparse
import io
import json
from pathlib import Path, PurePosixPath
import tarfile
from urllib.request import urlopen

import release

LOCK = release.ROOT / "tools/installer/source-lock.json"


def locked_sources():
    return release.read_json(LOCK)


def verify(project, content):
    if release.sha(content) != project["sha256"]:
        raise ValueError(f"{project['name']}: upstream source archive SHA-256 mismatch")
    return content


def download(cache):
    cache.mkdir(parents=True, exist_ok=True)
    for project in locked_sources():
        if "installerInput" in project:
            continue
        path = cache / project["cacheFile"]
        if path.is_file():
            verify(project, path.read_bytes())
        else:
            with urlopen(project["url"], timeout=60) as response:
                content = verify(project, response.read())
            with path.open("xb") as target:
                target.write(content)
        print(path)


def component_sources(projects, framework):
    source_by_name = {}
    for project in projects:
        for name in project["components"]:
            if name in source_by_name:
                raise ValueError(f"Duplicate upstream source for {name}")
            source_by_name[name] = project
    expected = {PurePosixPath(name).name for name in framework}
    if set(source_by_name) != expected:
        raise ValueError("Upstream source coverage differs from the bundled framework")
    return source_by_name


def source_tree(project, content):
    with tarfile.open(fileobj=io.BytesIO(content), mode="r:gz") as archive:
        for member in archive:
            if member.isdir():
                continue
            path = PurePosixPath(member.name)
            parts = path.parts
            if (not member.isfile() or path.is_absolute() or "\\" in member.name or ".." in parts
                    or len(parts) < 2 or not parts[0].endswith("-" + project["commit"])):
                raise ValueError(f"Unexpected member in {project['name']}: {member.name}")
            relative = "/".join(parts[1:])
            if any(relative.startswith(rule) if rule.endswith("/") else relative == rule
                   for rule in project.get("omit", [])):
                continue
            with archive.extractfile(member) as stream:
                yield project["name"] + "/" + relative, stream.read()


def package(path, cache, deps, projects):
    files = {"UPSTREAM-SOURCES.json": (json.dumps(projects, indent=2, sort_keys=True) + "\n").encode()}
    for project in projects:
        native = project.get("installerInput")
        if native:
            files[project["name"] + "/" + native] = verify(project, deps[native])
        else:
            content = verify(project, (cache / project["cacheFile"]).read_bytes())
            for name, data in source_tree(project, content):
                if name in files:
                    raise ValueError(f"Duplicate upstream source path: {name}")
                files[name] = data
    release.write_zip(path, files)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Fetch only the locked public upstream source archives")
    parser.add_argument("cache", type=Path)
    download(parser.parse_args().cache)
