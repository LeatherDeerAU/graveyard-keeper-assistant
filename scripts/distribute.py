"""Verify a candidate, prepare the Nexus handoff and optionally create a GitHub draft."""
import argparse
import io
import json
from pathlib import Path
import subprocess
import tempfile
import zipfile

import authenticode
import bundle
import candidate
import github_draft
import release
import upstream_sources

ROOT = candidate.ROOT
REPOSITORY = "LeatherDeerAU/graveyard-keeper-assistant"
WINDOWS = {"install", "existing-bepinex", "migration", "update", "rollback", "remove", "saves", "launch"}
VORTEX = {"deploy", "launch", "update", "disable", "purge", "saves"}


def asset_names(tag):
    prefix = f"KeeperAssistant-{tag[1:]}-"
    return {key: prefix + suffix for key, suffix in {
        "mac": "macOS.zip", "manual": "Manual-Windows.zip", "setup": "Setup-Windows.exe",
        "sources": "Third-Party-Sources-Windows.zip", "vortex": "Vortex-TEST-Windows.zip"}.items()}


def build_record(folder, tag, revision, target, names, *, snapshot=None):
    record = release.read_json(folder / candidate.PROVENANCE)
    if (record.get("schema"), record.get("tag"), record.get("commit"), record.get("target"),
            record.get("builds"), record.get("matchesInstalledDependencies")) != (1, tag, revision, target, 2, True):
        raise ValueError(f"{target}: supply two matching builds and a comparison with that platform's installed DLLs")
    expected = set(names) | {name + ".sha256" for name in names}
    if set(record["artifacts"]) != expected or {p.name for p in folder.iterdir()} != expected | {candidate.PROVENANCE}:
        raise ValueError(f"{target}: unexpected files in candidate directory")
    for name in names:
        asset = (folder / name).read_bytes()
        digest = release.sha(asset)
        sidecar_name = name + ".sha256"
        sidecar = (folder / sidecar_name).read_bytes()
        if (sidecar != f"{digest}  {name}\n".encode() or digest != record["artifacts"][name]
                or release.sha(sidecar) != record["artifacts"][sidecar_name]):
            raise ValueError(f"{target}: SHA-256 mismatch for {name}")
        if snapshot is not None:
            with (snapshot / name).open("xb") as target_file:
                target_file.write(asset)
    return record


def check_game(archive, diagnostics, record, tag, revision, vortex=False):
    files = release.checked(archive)
    plugin = files[bundle.PLUGIN]
    version, _, digest, _ = bundle.unpack(plugin)
    if (version, bundle.commit(plugin), release.sha(plugin), digest) != (
            tag[1:], revision, record["pluginSha256"], record["runtimeSha256"]):
        raise ValueError("Build record and packaged DLL differ")
    return release.check_diagnostic(files, diagnostics, vortex)


def attestations(paths, revision):
    for path in paths:
        subprocess.run(["gh", "attestation", "verify", str(path), "--repo", REPOSITORY,
                        "--signer-workflow", f"{REPOSITORY}/.github/workflows/candidate.yml",
                        "--source-digest", revision], check=True)


def component(name, kind, data, version=None, license_id=None, source=None):
    info = {"name": name, "type": kind, "hashes": [{"alg": "SHA-256", "content": release.sha(data)}]}
    if version:
        info["version"] = version
    if license_id:
        info["licenses"] = [{"license": {"id": license_id}}]
    if source:
        info["externalReferences"] = [{"type": "vcs", "url": source}]
    return info


def sbom(tag, deps, paths, mac, win, projects):
    framework = release.setup_framework(deps)
    sources = upstream_sources.component_sources(projects, framework)
    bep_repo = "https://github.com/BepInEx/BepInEx/tree/v5.4.23.3"
    files = []
    for name, data in framework.items():
        project = sources[Path(name).name]
        kind = "library" if name.endswith(".dll") else "file"
        url = f"{project['repository']}/tree/{project['commit']}"
        files.append(component(name, kind, data, project.get("version"), project["license"], url))
    installer = component("BepInEx Windows x86", "framework", deps["bepwin.zip"], "5.4.23.3", "MIT", bep_repo)
    installer["components"] = files
    outputs = [component(path.name, "file", path.read_bytes()) for path in paths]
    payloads = [component(f"KeeperAssistant.dll ({target})", "library", release.checked(path)[bundle.PLUGIN], tag[1:], "MIT")
                for target, path in (("macOS", mac), ("Windows", win))]
    for item, path in zip(payloads, (mac, win)):
        item["components"] = [component("KeeperRuntime", "library",
                                        bundle.unpack(release.checked(path)[bundle.PLUGIN])[3], tag[1:], "MIT")]
    return {"bomFormat": "CycloneDX", "specVersion": "1.6", "version": 1,
            "metadata": {"component": {"type": "application", "name": "Keeper Assistant", "version": tag[1:]}},
            "components": [*outputs, *payloads, installer]}


def require_lifecycle(path, setup, vortex):
    evidence = release.read_json(path)
    for name, actions, package in (("windows", WINDOWS, setup), ("vortex", VORTEX, vortex)):
        observed = evidence[name]
        if (set(observed.get("passed", [])) != actions or
                observed.get("artifactSha256") != release.sha(package.read_bytes()) or
                not observed.get("environment")):
            raise ValueError(f"{name}: lifecycle evidence must cover the exact package")
    return {name: {key: evidence[name][key] for key in ("passed", "artifactSha256")}
            for name in ("windows", "vortex")}


def verify_remote_tag(tag, revision):
    def gh(*args):
        return subprocess.check_output(["gh", *args], text=True, cwd=ROOT).strip()

    if gh("api", f"repos/{REPOSITORY}/commits/{tag}", "--jq", ".sha") != revision:
        raise ValueError("Remote GitHub tag differs from the verified commit")
    status = gh("api", f"repos/{REPOSITORY}/compare/{revision}...main", "--jq", ".status")
    if status not in {"identical", "ahead"}:
        raise ValueError("The tag is outside GitHub main")
    result = subprocess.run(["gh", "api", f"repos/{REPOSITORY}/immutable-releases", "--jq", ".enabled"],
                            text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    return {"true": True, "false": False}.get(result.stdout.strip()) if result.returncode == 0 else None


def prepare(args):
    if bool(args.signed_setup) != bool(args.signer_sha256) or (args.signtool and not args.signed_setup):
        raise ValueError("--signed-setup and --signer-sha256 are required together")
    revision = candidate.tagged_commit(args.tag)
    names = asset_names(args.tag)
    out = args.output.resolve()
    if out.exists():
        raise FileExistsError(out)
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out.parent) as temp:
        workspace = Path(temp)
        inputs = workspace / "verified-inputs"
        inputs.mkdir()
        windows = build_record(args.windows.resolve(), args.tag, revision, "Windows",
                               [v for k, v in names.items() if k != "mac"], snapshot=inputs)
        macos = build_record(args.macos.resolve(), args.tag, revision, "macOS", [names["mac"]], snapshot=inputs)
        paths = {kind: inputs / name for kind, name in names.items()}
        deps = release.installer_inputs(args.installer_deps)
        release.verify(paths["mac"], args.previous_macos)
        release.verify(paths["manual"], args.previous_windows)
        release.verify_windows(paths["manual"], paths["setup"], paths["vortex"], sources=paths["sources"],
                               installer_deps=deps)
        mac_result = check_game(paths["mac"], args.macos_report, macos, args.tag, revision)
        win_result = check_game(paths["manual"], args.windows_report, windows, args.tag, revision)
        vortex_result = check_game(paths["manual"], args.vortex_report, windows, args.tag, revision, vortex=True)
        if args.attested:
            attestations(paths.values(), revision)
        signing = None
        if args.signed_setup:
            setup, signing = authenticode.verify(paths["setup"], args.signed_setup.resolve(), args.signer_sha256,
                                                 args.signtool or "signtool.exe")
            paths["setup"].write_bytes(setup)
            release.verify_setup(setup, release.checked(paths["manual"]))
        evidence = require_lifecycle(args.lifecycle, paths["setup"], paths["vortex"])
        stage = workspace / "distribution"
        github = stage / "github"
        github.mkdir(parents=True)
        for key, path in paths.items():
            name = names[key].replace("-Vortex-TEST-", "-Vortex-") if key == "vortex" else names[key]
            path.rename(github / name)
        projects = upstream_sources.locked_sources()
        source_cache = args.installer_deps / "sources"
        upstream_sources.package(github / f"KeeperAssistant-{args.tag[1:]}-Upstream-Sources.zip",
                                 source_cache, deps, projects)
        payloads = sorted(github.iterdir())
        candidate.write_text(github / "sbom.cdx.json", json.dumps(
            sbom(args.tag, deps, payloads, github / names["mac"], github / names["manual"], projects), indent=2) + "\n")
        notes = args.notes.read_text(encoding="utf-8").strip()
        if not notes:
            raise ValueError("Supply the bilingual release notes")
        candidate.write_text(stage / "release-notes.md", notes + f"\n\nGit commit `{revision}`\n")
        record = {"windows": windows, "macOS": macos, "lifecycle": evidence,
                  "inGame": {"macOS": mac_result, "windows": win_result, "vortex": vortex_result},
                  "githubAttestationsVerified": args.attested}
        if signing is not None:
            record["setupAuthenticode"] = signing
        candidate.write_text(github / "build-record.json", json.dumps(record, sort_keys=True, indent=2) + "\n")
        candidate.write_text(github / "SHA256SUMS", "".join(
            f"{release.sha(p.read_bytes())}  {p.name}\n" for p in sorted(github.iterdir())))
        # Read the original tracked gallery bytes from the same commit without invoking its renderer.
        raw = subprocess.check_output(["git", "archive", "--format=zip", revision, "docs/nexus"], cwd=ROOT)
        with zipfile.ZipFile(io.BytesIO(raw)) as snapshot:
            gallery = {name: snapshot.read(name) for name in snapshot.namelist() if not name.endswith("/")}
        nexus = stage / "nexus"
        nexus.mkdir()
        release.write_zip(nexus / "gallery.zip", gallery)
        for p in github.iterdir():
            (nexus / p.name).write_bytes(p.read_bytes())
        try:
            if args.create_draft:
                immutable = verify_remote_tag(args.tag, revision)
                print(f"GitHub Immutable Releases: {immutable if immutable is not None else 'unavailable or not readable'}")
                github_draft.upload(REPOSITORY, args.tag, f"Keeper Assistant {args.tag[1:]}",
                                    stage / "release-notes.md", github.iterdir(), prerelease="-rc." in args.tag)
        finally:
            stage.rename(out)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tag", required=True)
    for name in ("windows", "macos", "windows-report", "macos-report", "vortex-report", "lifecycle",
                 "notes", "installer-deps", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--previous-windows", type=Path)
    parser.add_argument("--previous-macos", type=Path)
    parser.add_argument("--attested", action="store_true", help="Verify attestations on the five reproducible build assets")
    parser.add_argument("--signed-setup", type=Path, help="Signed copy of the reproducible Setup for Windows verification")
    parser.add_argument("--signer-sha256", help="Expected SHA-256 fingerprint of the DER signer certificate")
    parser.add_argument("--signtool", help="Path to Windows SDK SignTool when it is outside PATH")
    parser.add_argument("--create-draft", action="store_true", help="Explicitly create a GitHub draft and attach the verified files")
    prepare(parser.parse_args())


if __name__ == "__main__":
    main()
