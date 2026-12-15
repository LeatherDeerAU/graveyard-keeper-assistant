"""Method coverage from the archived baseline. No probes in the working tree or shipped mod."""
import hashlib
import json
import re
import shutil
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

from capture_macos import sdk
from screen_map import HERE, PRESETS, git


def instrument(folder):
    # The helper writes to each manifest entry. Reject escapes before opening
    # any path for writing, including links inside the archived tree.
    root = (folder / "src").resolve(strict=True)
    for node in ET.parse(folder / "Sources.props").iter():
        if node.tag in ("CoreSource", "RuntimeSource"):
            path = folder / node.attrib["Include"]
            if path.suffix != ".cs" or not path.resolve().is_relative_to(root):
                raise ValueError(f"Expected archived source under src/: {path}")
    dotnet, csc = sdk()
    packs = csc.parents[4] / "packs/Microsoft.NETCore.App.Ref"
    refs = sorted(packs.glob("10.*/ref/net10.0"))[-1]
    helper = folder / "Instrument.dll"
    libraries = [csc.parent / (name + ".dll") for name in ("Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp")]
    for lib in libraries:
        shutil.copy2(lib, folder)
    subprocess.run([dotnet, csc, "-nologo", "-noconfig", "-nostdlib+", "-out:" + str(helper),
                    *("-r:" + str(p) for p in [*refs.glob("*.dll"), *libraries]),
                    HERE / "coverage/Instrument.cs"], check=True)
    helper.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net10.0", "framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}}}))
    subprocess.run([dotnet, helper], cwd=folder, check=True)
    return json.loads((folder / "methods.json").read_text(encoding="utf-8"))


def fingerprint(args, profiles):
    tree = git(args.repo, "ls-tree", args.commit, "--", "src", "Sources.props")
    digest = hashlib.sha256(f"v1 {sys.platform} {args.width} {args.height} {args.opaque_hud} {tree}".encode())
    for path in [*sorted(HERE.glob("*.cs")), HERE / "coverage/Instrument.cs", HERE / "screen-map.json",
                 *(HERE / name for name in PRESETS)]:
        digest.update(path.read_bytes())
    for name, save in sorted(profiles.items()):
        digest.update(name.encode())
        for ext in (".dat", ".info"):
            digest.update(hashlib.sha256(save.with_suffix(ext).read_bytes()).digest())
    return digest.hexdigest()


def read(path, stamp):
    try:
        index = json.loads(path.read_text(encoding="utf-8"))
        if (index["stamp"] == stamp and 0 <= time.time() - index["created"] < 7 * 86400
                and index["methods"] and index["scenarios"]):
            return index
    except (OSError, ValueError, KeyError, TypeError):
        pass
    return None


def collect(methods, runs, expected, stamp):
    entries = [dict(method, cases=[]) for method in methods]
    seen = set()
    for folder in runs:
        for line in (folder / "before/coverage.jsonl").read_text(encoding="utf-8-sig").splitlines():
            row = json.loads(line)
            key = row["id"]
            if key in seen or not row["methods"]:
                raise ValueError(f"Duplicate or empty coverage for {key}")
            seen.add(key)
            for i in row["methods"]:
                if not 0 <= i < len(entries):
                    raise ValueError("Invalid probe id")
                entries[i]["cases"].append(key)
    if seen != set(expected):
        raise ValueError(f"Incomplete coverage: {seen ^ set(expected)}")
    return dict(stamp=stamp, created=time.time(), methods=entries, scenarios=sorted(seen))


def changed_lines(repo, commit, files):
    # Old-side coordinates are relative to the exact tree used for instrumentation.
    # An insertion after line N belongs to a method only inside its braces.
    changes = {}
    for path in sorted(files):
        if not path.startswith("src/") or not path.endswith(".cs"):
            continue
        diff = git(repo, "diff", "-U0", "--no-ext-diff", "--no-color", "--no-renames", commit, "--", path)
        changes[path] = [(int(start), int(count or 1)) for start, count in
                 re.findall(r"^@@ -(\d+)(?:,(\d+))? \+", diff, flags=re.MULTILINE)]
    return changes


def for_hunks(changes, index):
    reasons = {}
    if not index:
        return reasons
    for path, hunks in changes.items():
        for m in index["methods"]:
            if m["file"] != path:
                continue
            if any(start <= m["end"] and start + size > m["start"] if size
                   else m["start"] <= start < m["end"] for start, size in hunks):
                for key in m["cases"]:
                    reasons.setdefault(key, []).append(f'{path}:{m["start"]} → {m["method"]}')
    return reasons


def audit(results, predicted):
    changed, unstable, issues = set(), set(), set()
    for row in results:
        if row["issues"]:
            issues.add(row["id"])
        if not row["comparable"] or row["repeatable"] is not True:
            unstable.add(row["id"])
        elif row["changed"]:
            changed.add(row["id"])
    # A noisy repeat cannot establish a visual regression. Keep it visible and
    # fail strict mode through the checks, independently of selection accuracy.
    missed = (changed | (issues - unstable)) - set(predicted)
    return dict(predicted=sorted(predicted), changed=sorted(changed), issues=sorted(issues),
                inconclusive=sorted(unstable), unselectedIssues=sorted(issues - set(predicted)),
                missed=sorted(missed))
