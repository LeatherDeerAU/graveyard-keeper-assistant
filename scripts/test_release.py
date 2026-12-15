import io
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tarfile
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import authenticode
import candidate
import distribute
import github_draft
import release as rel
import roslyn
import upstream_sources


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        (self.root / "host").write_bytes(b"loader")
        self.current = self.package("a")
        self.archive = self.root / "current.zip"

    def package(self, digit):
        dll = self.root / ("KeeperRuntime_" + digit * 32 + ".dll")
        dll.write_bytes(digit.encode())
        return rel.payload(dll, self.root / "host")

    def test_roundtrip(self):
        old = self.root / "old.zip"
        rel.write_zip(old, self.package("b"))
        rel.write_zip(self.archive, self.current)
        rel.verify(self.archive, old)
        with self.assertRaises(ValueError):
            rel.verify(self.archive, self.archive)

    def test_reject_corruption_and_private_files(self):
        for index, extras in enumerate(({rel.LOADER: b"bad"}, {rel.MARKER: b"../../outside hash"},
                                        {"save.dat": b"data"}, {rel.MANIFEST: b"{}"},
                                        {next(iter(self.current.keys() - rel.FIXED)): b"bad"})):
            with self.subTest(index=index):
                path = self.root / f"{index}.zip"
                rel.write_zip(path, self.current | extras)
                with self.assertRaises(ValueError):
                    rel.checked(path)

    def test_diagnostics(self):
        self.assertFalse(rel.doctor(self.root)["runtime"])
        rel.install(self.root, self.current)
        name, digest = rel.marker(self.current[rel.MARKER])
        path = self.root / rel.DATA / "loader-status.json"
        status = dict(revision=name, runtimeSha256=digest, pid=123, private="secret")
        for err, expected in [(None, "matches"), ("secret", "error")]:
            path.write_text(json.dumps(dict(status, error=err)))
            result = rel.doctor(self.root)
            self.assertTrue(result["runtime"] and result["loader"])
            self.assertEqual(result["last_status"], expected)
            self.assertNotIn("secret", json.dumps(result))
        path.write_text("{}")
        self.assertEqual(rel.doctor(self.root)["last_status"], "different")
        (self.root / rel.DATA / "runtime" / name).write_bytes(b"corrupt")
        self.assertFalse(rel.doctor(self.root)["runtime"])

    def test_release_needs_verified_loader_and_all_passes(self):
        name, digest = rel.marker(self.current[rel.MARKER])
        case = dict(id="sample", changed=False, repeatable=True, issues=[])
        stages = ["before", "after", "repeat"]
        job = dict(cases=[case], width=100, height=100, passes=[dict(name=s) for s in stages])
        (self.root / "results.json").write_text(json.dumps(dict(cases=[case], problems=[], ok=True)))
        (self.root / "capture-job.json").write_text(json.dumps(job))
        with self.assertRaisesRegex(ValueError, "Loader differs"):
            rel.review(self.root, self.current)
        job["loaderSha256"] = rel.sha(self.current[rel.LOADER])
        (self.root / "capture-job.json").write_text(json.dumps(job))
        (self.root / "loader-status.json").write_text(json.dumps(dict(runtimeSha256=digest, revision=name)))
        for stage in stages:
            (self.root / stage).mkdir()
            (self.root / stage / "frames.jsonl").write_text(json.dumps(dict(id="sample", sha256=digest)))
        self.assertTrue(rel.review(self.root, self.current)[1])
        (self.root / "repeat/frames.jsonl").write_text("")
        with self.assertRaisesRegex(ValueError, "Incomplete frames"):
            rel.review(self.root, self.current)

    def embedded(self):
        runtime = b"MZfixture"
        header = "KA-BUNDLE-1 0.5.0-rc.3 KeeperRuntime_" + "b"*32 + ".dll " + rel.sha(runtime) + " 9\n"
        return rel.release_files(b"MZ" + header.encode() + runtime, "Windows")

    def test_single_dll_and_split_rollback(self):
        files = self.embedded()
        self.assertEqual(len([k for k in files if k.startswith("BepInEx/")]), 1)
        old = self.root / "previous.zip"
        rel.write_zip(old, self.current)
        rel.write_zip(self.archive, files)
        rel.verify(self.archive, old)
        for i, bad in enumerate((files | {rel.MARKER: b"dev"}, files | {"START-HERE.txt": b"tampered"},
                                 files | {"save.dat": b"private"}, files | {rel.LOADER: b"duplicate"})):
            path = self.root / f"bad{i}.zip"
            rel.write_zip(path, bad)
            with self.assertRaises(ValueError):
                rel.checked(path)
        files[rel.bundle.PLUGIN] = files[rel.bundle.PLUGIN][:-1] + b"x"
        files["SHA256SUMS"] = rel.checksums(files)
        rel.write_zip(self.root / "invalid.zip", files)
        with self.assertRaisesRegex(ValueError, "embedded runtime"):
            rel.checked(self.root / "invalid.zip")

    def test_nested_manager_deployment_and_conflicts(self):
        files = self.embedded()
        name, digest = rel.identity(files)
        status = dict(version="0.5.0-rc.3", revision=name, runtimeSha256=digest)
        deployed = "BepInEx/plugins/Manager/KeeperAssistant.dll"
        rel.install(self.root, {deployed: files[rel.bundle.PLUGIN],
                                rel.DATA + "loader-status.json": json.dumps(status).encode()})
        result = rel.doctor(self.root, files)
        self.assertEqual((result["version"], result["build"]), (status["version"], digest[:10]))
        self.assertEqual(result["last_status"], "matches")
        self.assertTrue(result["package_matches"])
        rel.install(self.root, {deployed: files[rel.bundle.PLUGIN]+b"modified"})
        self.assertFalse(rel.doctor(self.root, files)["package_matches"])
        rel.install(self.root, self.current)
        self.assertEqual(rel.doctor(self.root)["last_status"], "conflict")

    def test_manager_archive_requires_identical_plugin_and_no_extra_files(self):
        files = self.embedded()
        rel.write_zip(self.archive, files)
        plugin = {"LICENSE": files["LICENSE"], "KeeperAssistant.dll": files[rel.bundle.PLUGIN]}
        valid = self.root / "manager.zip"
        rel.write_zip(valid, plugin)
        rel.verify_windows(self.archive, vortex=valid)
        with self.assertRaisesRegex(ValueError, "Setup contents"):
            rel.verify_windows(self.archive, setup=valid)
        for i, bad in enumerate((plugin | {"extra.exe": b"data"}, plugin | {"KeeperAssistant.dll": b"wrong"})):
            path = self.root / f"manager-{i}.zip"
            rel.write_zip(path, bad)
            with self.assertRaisesRegex(ValueError, "Vortex archive"):
                rel.verify_windows(self.archive, vortex=path)

    def test_installer_matches_manual_notices_and_sources(self):
        files = self.embedded()
        rel.write_zip(self.archive, files)
        exe = self.root / "Setup.exe"
        src = self.root / "KeeperAssistant-0.5.0-rc.3-Third-Party-Sources-Windows.zip"
        rel.write_zip(src, {"LICENSE": b"LGPL", "entrypoint.c": b"source"})
        pins = {"Doorstop-source.zip": rel.sha(src.read_bytes()), "beplicense": rel.sha(b"MIT"),
                "bepreadme.md": rel.sha(b"Credits"), "Doorstop.license": rel.sha(b"LGPL")}
        plugin = files[rel.bundle.PLUGIN]
        image = (b"MZ" + len(plugin).to_bytes(4, "little") + plugin + src.name.encode() +
                 pins["Doorstop-source.zip"].encode() + b"\n--- Keeper Assistant ---\n" + files["LICENSE"] +
                 b"\n\n--- BepInEx ---\nMIT\n\n--- BepInEx README ---\nCredits"
                 b"\n\n--- Doorstop ---\nLGPL\n\n--- End ---\n")
        with patch.object(rel, "dependency_hashes", return_value=pins):
            exe.write_bytes(image)
            rel.verify_windows(self.archive, setup=exe, sources=src)
            for bad in (image.replace(plugin, b"wrong"), image.replace(b"LGPL", b"changed"),
                        image.replace(src.name.encode(), b"old"), image + src.read_bytes()):
                exe.write_bytes(bad)
                with self.assertRaises(ValueError):
                    rel.verify_windows(self.archive, setup=exe)
            exe.write_bytes(image)
            src.write_bytes(b"modified")
            with self.assertRaisesRegex(ValueError, "UnityDoorstop"):
                rel.verify_windows(self.archive, setup=exe, sources=src)
            exe.with_suffix(".exe.sha256").write_text("wrong  Setup.exe")
            with self.assertRaisesRegex(ValueError, "SHA-256"):
                rel.verify_windows(self.archive, setup=exe)

    def test_platform_and_activation_are_required_even_for_identical_payloads(self):
        files = self.embedded()
        mac = rel.release_files(files[rel.bundle.PLUGIN], "macOS")
        version, _, digest, _ = rel.bundle.unpack(files[rel.bundle.PLUGIN])
        env = dict(game="1.407", bepInEx="5.4.23.3", mod=version, platform="WindowsPlayer", processBits=32)
        ok = dict(schema=1, build=digest[:10], runtimeSha256=digest, environment=env, reloads=1,
                  display=dict(language="en"), failed=[], faults=[],
                  components=dict(loader="ok", collector="ok", overlay="ok"))
        rel.write_zip(self.archive, {"report.json": json.dumps(ok).encode()})
        self.assertEqual(rel.check_diagnostic(files, self.archive), ("en", "5.4.23.3"))
        managed = self.root / "vortex-report.zip"
        report = ok | {"environment": env | {"bepInEx": "5.4.23.6"}}
        rel.write_zip(managed, {"report.json": json.dumps(report).encode()})
        with self.assertRaisesRegex(ValueError, "test matrix"):
            rel.check_diagnostic(files, managed)
        self.assertEqual(rel.check_diagnostic(files, managed, vortex=True), ("en", "5.4.23.6"))
        with self.assertRaisesRegex(ValueError, "OSXPlayer"):
            rel.check_diagnostic(mac, self.archive)
        bad = [dict(reloads=True), dict(reloads=2), dict(components={}), dict(failed=["overlay"]),
               dict(faults=[{}]), dict(runtimeSha256=digest[:10]+"c"*54), dict(display={}),
               dict(environment=env | {"mod": "0.5.0-dev"}), dict(environment=env | {"processBits": 64}),
               dict(environment=env | {"game": "1.406"}), dict(environment=env | {"bepInEx": "5.4.22"})]
        for i, patch in enumerate(bad):
            with self.subTest(patch=patch):
                path = self.root / f"report-{i}.zip"
                rel.write_zip(path, {"report.json": json.dumps(ok | patch).encode()})
                with self.assertRaises(ValueError):
                    rel.check_diagnostic(files, path)
        path = self.root / "private.zip"
        rel.write_zip(path, {"report.json": json.dumps(ok).encode(), "save.dat": b"private"})
        with self.assertRaisesRegex(ValueError, "Invalid diagnostic ZIP"):
            rel.check_diagnostic(files, path)

    def test_zip_bytes_are_independent_of_entry_order(self):
        second = self.root / "second.zip"
        rel.write_zip(self.archive, self.current)
        rel.write_zip(second, dict(reversed(list(self.current.items()))))
        self.assertEqual(self.archive.read_bytes(), second.read_bytes())

    def test_candidate_report_requires_the_full_source_commit(self):
        revision = "a" * 40
        image = self.embedded()[rel.bundle.PLUGIN] + f"KA-SOURCE-1 {revision}\n".encode()
        files = rel.release_files(image, "macOS")
        version, _, digest, _ = rel.bundle.unpack(image)
        env = dict(game="1.407", bepInEx="5.4.23.3", mod=version, platform="OSXPlayer", processBits=64)
        report = dict(schema=1, build=digest[:10], runtimeSha256=digest, reloads=1,
                      display=dict(language="en"), failed=[], faults=[],
                      components=dict(loader="ok", collector="ok", overlay="ok"))
        for index, commit in enumerate((None, revision[:10], "b" * 40, revision)):
            path = self.root / f"source-{index}.zip"
            report["environment"] = env | {"commit": commit}
            rel.write_zip(path, {"report.json": json.dumps(report).encode()})
            if commit == revision:
                self.assertEqual(rel.check_diagnostic(files, path), ("en", "5.4.23.3"))
            else:
                with self.assertRaisesRegex(ValueError, "Git SHA"):
                    rel.check_diagnostic(files, path)

    def test_distribution_rejects_trials_and_mismatched_hashes(self):
        folder = self.root / "candidate"
        folder.mkdir()
        name = "Manual.zip"
        target = folder / name
        target.write_bytes(b"fixture")
        sidecar = target.with_suffix(".zip.sha256")
        digest = rel.sha(target.read_bytes())
        sidecar.write_bytes(f"{digest}  {name}\n".encode())
        tag, revision = "v0.5.0", "a" * 40
        record = dict(schema=1, tag=tag, commit=revision, target="Windows-UNVERIFIED",
                      builds=2, matchesInstalledDependencies=True,
                      artifacts={name: digest, sidecar.name: rel.sha(sidecar.read_bytes())})
        provenance = folder / candidate.PROVENANCE
        provenance.write_text(json.dumps(record))
        with self.assertRaisesRegex(ValueError, "matching builds"):
            distribute.build_record(folder, tag, revision, "Windows", [name])
        record["target"] = "Windows"
        provenance.write_text(json.dumps(record))
        snapshot = self.root / "private-snapshot"
        snapshot.mkdir()
        self.assertEqual(record, distribute.build_record(folder, tag, revision, "Windows", [name], snapshot=snapshot))
        target.write_bytes(b"tampered")
        self.assertEqual((snapshot / name).read_bytes(), b"fixture")
        with self.assertRaisesRegex(ValueError, "SHA-256"):
            distribute.build_record(folder, tag, revision, "Windows", [name])

    @unittest.skipUnless(shutil.which(os.environ.get("KEEPER_DOTNET", "dotnet")), "Requires the pinned .NET SDK")
    def test_setup_resource_table_rejects_replaced_native_payload(self):
        framework = self.root / "framework.zip"
        native = b"synthetic stand-in for winhttp.dll"
        rel.write_zip(framework, {"winhttp.dll": native})
        deps = {"bepwin.zip": framework.read_bytes(), "beplicense": b"synthetic license",
                "bepreadme.md": b"synthetic README", "Doorstop-source.zip": b"synthetic sources"}
        files = self.embedded()
        payload = rel.setup_payload(files, deps, rel.setup_sources_name(files))
        source = self.root / "Fixture.cs"
        source.write_text("class Fixture { static void Main() {} }")
        exe = self.root / "Setup.exe"
        resources = []
        for index, (name, data) in enumerate(payload.items()):
            path = self.root / f"payload-{index}"
            path.write_bytes(data)
            resources.append(f"-resource:{path},{name}")
        subprocess.run([*roslyn.compiler(), "-target:winexe", "-out:" + str(exe), *roslyn.net10_refs(),
                        *resources, source], check=True)
        image = exe.read_bytes()
        rel.verify_setup_resources(image, files, deps)
        self.assertEqual(image.count(native), 1)
        with self.assertRaisesRegex(ValueError, "Setup resource hashes differ: winhttp.dll"):
            rel.verify_setup_resources(image.replace(native, native[:-1] + b"m"), files, deps)


    def test_upstream_source_zip_only_uses_locked_source_files(self):
        cache = self.root / "source-cache"
        cache.mkdir()
        revision = "a" * 40
        tar = cache / "Library.tar.gz"
        with tarfile.open(tar, "w:gz") as archive:
            for path, data in {"main.cs": b"source", "test/fixture.dll": b"binary fixture"}.items():
                entry = tarfile.TarInfo(f"Library-{revision}/{path}")
                entry.size = len(data)
                archive.addfile(entry, io.BytesIO(data))
        pinned = tar.read_bytes()
        project = dict(name="Library", commit=revision, cacheFile=tar.name, sha256=rel.sha(pinned),
                       omit=["test/"], components=["Library.dll"])
        framework = {"BepInEx/core/Library.dll": b"compiled library"}
        self.assertEqual(upstream_sources.component_sources([project], framework), {"Library.dll": project})
        with self.assertRaisesRegex(ValueError, "coverage"):
            upstream_sources.component_sources([project], framework | {"winhttp.dll": b"native"})
        upstream_sources.package(self.archive, cache, {}, [project])
        with ZipFile(self.archive) as source:
            self.assertEqual(set(source.namelist()), {"UPSTREAM-SOURCES.json", "Library/main.cs"})
            self.assertEqual(source.read("Library/main.cs"), b"source")
        tar.write_bytes(pinned + b"changed")
        with self.assertRaisesRegex(ValueError, "archive SHA-256 mismatch"):
            upstream_sources.package(self.root / "untrusted.zip", cache, {}, [project])


    def test_authenticode_preserves_the_exact_unsigned_body(self):
        image = bytearray(513)
        image[:2] = b"MZ"
        pe = 128
        optional = pe + 24
        struct.pack_into("<I", image, 60, pe)
        image[pe:pe + 4] = b"PE\0\0"
        struct.pack_into("<H", image, pe + 20, 224)
        struct.pack_into("<H", image, optional, 0x10b)
        struct.pack_into("<I", image, optional + 92, 16)
        original = bytes(image)
        checksum, security = authenticode.pe_signature_fields(image)
        start = (len(image) + 7) & ~7
        cms = b"\x30\x03\x02\x01\x01"
        entry = struct.pack("<IHH", 16, 0x0200, 0x0002) + cms + bytes(3)
        signed = bytearray(original + bytes(start - len(original)) + entry)
        struct.pack_into("<I", signed, checksum, 1234)
        struct.pack_into("<II", signed, security, start, len(entry))
        certificate = authenticode.signing_certificate(original, signed)
        self.assertEqual(authenticode.cms_content(certificate), cms)
        for offset in (500, start - 1, start + len(entry) - 1):
            with self.subTest(offset=offset):
                modified = bytearray(signed)
                modified[offset] ^= 1
                with self.assertRaises(ValueError):
                    authenticode.cms_content(authenticode.signing_certificate(original, modified))
        with self.assertRaisesRegex(ValueError, "appended Setup certificate table"):
            authenticode.signing_certificate(original, signed + b"overlay")
        with self.assertRaisesRegex(ValueError, "unsigned Setup"):
            authenticode.signing_certificate(signed, signed)
        with self.assertRaisesRegex(ValueError, "CMS padding"):
            authenticode.cms_content(cms + b"other data")


    def test_existing_draft_resumes_only_missing_assets_after_upload_failure(self):
        notes = self.root / "notes.md"
        notes.write_text("Test release\n")
        first, second = self.root / "first.zip", self.root / "second.zip"
        first.write_bytes(b"first fixture")
        second.write_bytes(b"second fixture")
        tag, title, repo = "v0.5.0-rc.3", "Keeper Assistant 0.5.0-rc.3", "owner/project"
        entries, uploads = [], []

        def gh_get(command):
            if command[:3] == ["gh", "api", "graphql"]:
                self.assertIn("tag=" + tag, command)
                entry = {"databaseId": 12} if entries else None
                return json.dumps({"data": {"repository": {"release": entry}}}).encode()
            self.assertEqual(command, ["gh", "api", "repos/owner/project/releases/12"])
            return json.dumps(entries[0]).encode()

        def gh_run(command, **_):
            if command[:3] == ["gh", "release", "create"]:
                self.assertIn("--draft", command)
                self.assertIn("--verify-tag", command)
                entries.append(dict(id=12, tag_name=tag, name=title, draft=True, prerelease=True,
                                    body="Test release", assets=[], html_url="https://example.invalid/draft"))
                return
            self.assertEqual(command[:4], ["gh", "release", "upload", tag])
            self.assertNotIn("--clobber", command)
            uploads.append(command[4:-2])
            for index, asset in enumerate(command[4:-2]):
                if len(uploads) == 1 and index > 0:
                    raise subprocess.CalledProcessError(1, command)
                data = asset.read_bytes()
                entries[0]["assets"].append(dict(name=asset.name, state="uploaded", size=len(data),
                                                  digest="sha256:" + rel.sha(data)))

        with patch.object(github_draft.subprocess, "check_output", side_effect=gh_get), \
                patch.object(github_draft.subprocess, "run", side_effect=gh_run):
            with self.assertRaises(subprocess.CalledProcessError):
                github_draft.upload(repo, tag, title, notes, [second, first], prerelease=True)
            github_draft.upload(repo, tag, title, notes, [first, second], prerelease=True)
            github_draft.upload(repo, tag, title, notes, [first, second], prerelease=True)
            self.assertEqual(uploads, [[first, second], [second]])

    def test_draft_conflict_never_overwrites_or_uploads(self):
        notes = self.root / "notes.md"
        notes.write_text("Test release")
        self.archive.write_bytes(b"fixture")
        draft = dict(id=22, tag_name="v0.5.0", name="Keeper Assistant", draft=False, prerelease=False,
                     body="Test release", assets=[], html_url="https://example.invalid/draft")
        def gh_get(command):
            if command[:3] == ["gh", "api", "graphql"]:
                return json.dumps({"data": {"repository": {"release": {"databaseId": 22}}}})
            self.assertEqual(command, ["gh", "api", "repos/owner/project/releases/22"])
            return json.dumps(draft)

        with patch.object(github_draft.subprocess, "check_output", side_effect=gh_get), \
                patch.object(github_draft.subprocess, "run") as mutation:
            with self.assertRaisesRegex(ValueError, "unpublished"):
                github_draft.upload("owner/project", "v0.5.0", "Keeper Assistant", notes, [self.archive])
            draft["draft"] = True
            draft["assets"] = [dict(name=self.archive.name, state="uploaded", size=7, digest="sha256:" + "a" * 64)]
            with self.assertRaisesRegex(ValueError, "differs from"):
                github_draft.upload("owner/project", "v0.5.0", "Keeper Assistant", notes, [self.archive])
            mutation.assert_not_called()
