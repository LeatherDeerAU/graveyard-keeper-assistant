"""Source files, reproducible Unity cases and the illustrations they can affect."""
from fnmatch import fnmatchcase
import json
from pathlib import Path
import re
import subprocess

from report_text import guide_path, tr

# Match WorldClock.Fraction so a later capture never seeks back to next week.
PHASE_ORDER = {"night": 0, "morning": 1, "day": 2, "evening": 3}
HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
PRESETS = ("cases-full.json", "cases-world.json", "cases-npc.json", "cases-states.json", "cases-rd.json")


def git(repo, *args):
    return subprocess.check_output(["git", "-C", repo, *args]).decode("utf-8")


def revision(repo, ref):
    return git(repo, "rev-parse", "--verify", "--end-of-options", ref + "^{commit}").strip()


def changed_files(repo, base):
    # Both sides of a rename matter. Diff against the tree includes staged edits too.
    diff = git(repo, "diff", "--name-only", "-z", "--no-renames", base, "--")
    new = git(repo, "ls-files", "-z", "--others", "--exclude-standard")
    return sorted(set((diff + new).split("\0")) - {""})


def translation_groups(repo, base, files, groups):
    # Only narrow the broad smoke rule for edits entirely made up of known keys.
    result = {}
    for path in {"src/Localization/InterfaceText.cs", "src/Localization/GoalText.cs", "translations/en.template.json"}.intersection(files):
        diff = git(repo, "diff", "-U0", "--no-ext-diff", "--no-color", base, "--", path)
        lines = [line[1:].strip() for line in diff.splitlines()
                 if line.startswith(("+", "-")) and not line.startswith(("+++", "---")) and line[1:].strip()]
        selected = set()
        for line in lines:
            key = re.match(r'(?:Add\(\s*)?"([^"]+)"\s*[:,]', line)
            names = {name for name, g in groups.items() if key and key[1].startswith(tuple(g.get("keys", [])))}
            if not names:
                break
            selected.update(names)
        else:
            if selected:
                result[path] = selected
    return result


def registry():
    groups = json.loads((HERE / "screen-map.json").read_text(encoding="utf-8-sig"))
    cases = {}
    for preset in PRESETS:
        for case in json.loads((HERE / preset).read_text(encoding="utf-8-sig")):
            key = case["id"]
            if key in cases:
                raise ValueError(f"Duplicate capture ID: {key}")
            cases[key] = case
    for name, group in groups.items():
        if not re.fullmatch("[a-z][a-z0-9-]*", name) or not set(group.get("also", ())) <= groups.keys():
            raise ValueError(f"Invalid group name or reference: {name}")
        ids = []
        for stem in group["cases"]:
            keys = [stem] if stem in cases else [stem + "-ru", stem + "-en"]
            for key in keys:
                if key not in cases:
                    raise ValueError(f"Missing case {key} in group {name}")
                if "scales" not in group:
                    ids.append(key)
                    continue
                for percent in group["scales"]:
                    variant = f"{name}-{key}-{percent}"
                    if variant in cases:
                        raise ValueError(f"Duplicate variant {variant}")
                    cases[variant] = dict(cases[key], id=variant, percent=percent)
                    ids.append(variant)
        group["cases"] = ids
        if group.get("quick"):
            stems = group["quick"]
            group["quick"] = []
            for stem in [stems] if isinstance(stems, str) else stems:
                sample = [k for k in ids if k in {stem, stem + "-ru", stem + "-en"}]
                if {cases[k]["language"] for k in sample} != {"ru", "en"}:
                    raise ValueError(f"Missing quick pair for {name}: {stem}")
                group["quick"].extend(sample)
    return groups, cases


def matches(path, patterns):
    return any(fnmatchcase(path.lower(), pattern.lower()) for pattern in patterns)


def source_path(repo, value):
    path = Path(value.replace("\\", "/"))
    if path.is_absolute():
        path = path.resolve().relative_to(repo)
    elif len(path.parts) == 1:
        found = list((repo / "src").rglob(path.name))
        if len(found) != 1:
            raise ValueError(f"Use an unambiguous path relative to the repository: {value}")
        path = found[0].relative_to(repo)
    if ".." in path.parts:
        raise ValueError(f"Path outside repository: {value}")
    return path.as_posix()


def select(groups, cases, files=(), names=(), ids=(), language=None, overrides=None, quick=False):
    overrides = overrides or {}
    unknown = (set(names) - groups.keys()) | (set(ids) - cases.keys())
    if unknown:
        raise ValueError("Unknown group or case: " + ", ".join(sorted(unknown)) + ". See --list")
    picked, details = set(), {}
    unmatched = set(files)
    for name, group in groups.items():
        reasons = [p for p in files if (name in overrides[p] if p in overrides else
                   matches(p, group["sources"]) and p not in group.get("exclude", []))]
        unmatched.difference_update(reasons)
        all_cases = reasons or name in names
        pool = group.get("quick", group["cases"]) if quick else group["cases"]
        keys = [k for k in group["cases"] if ((all_cases and k in pool) or k in ids)
                and (not language or cases[k]["language"] == language)]
        if keys:
            picked.update(keys)
            details[name] = dict(group, cases=keys, matched=reasons)
    # An unmapped runtime edit must never produce a misleading empty green report.
    missing = sorted(p for p in unmatched if p.lower().startswith("src/") and p.lower().endswith(".cs")
                     and not p.lower().startswith("src/host/"))
    if missing and "smoke" not in details:
        group = groups["smoke"]
        keys = [k for k in group["cases"] if not language or cases[k]["language"] == language]
        details["smoke"] = dict(group, cases=keys, matched=[])
        picked.update(keys)
    # Keep one stable language batch per locale. Simulated time advances only at the end.
    ordered = [c for k, c in cases.items() if k in picked]
    ordered.sort(key=lambda c: (c.get("weekday", -1), PHASE_ORDER.get(c.get("phase"), -1), c["language"] != "ru"))
    return ordered, dict(groups=details, quick=quick, fallback=missing, ignored=sorted(unmatched - set(missing)))


def describe(plan):
    lines = [f"{tr('Quick check')} (--quick)"] if plan.get("quick") else []
    for name, group in plan["groups"].items():
        source = ", ".join(group["matched"] or group["sources"])
        lines.append(f'{name} · {tr(group["title"])} ({len(group["cases"])})')
        if source:
            lines.append("  " + source)
        lines.append("  → " + ", ".join(group["cases"]))
        for shared, path in (("guide", guide_path("UI_GUIDE.md")), ("flows", guide_path("USER_FLOWS.md"))):
            lines.append(f'  {path} → ' + " / ".join(map(tr, group[shared])))
    methods = {}
    for key, sources in plan.get("coverage", {}).items():
        for source in sources:
            methods.setdefault(source, []).append(key)
    for source, keys in methods.items():
        lines.append("  " + source + " → " + ", ".join(keys))
    if plan["fallback"]:
        lines.append(f"{tr('No matching rule, running smoke checks')} → " + ", ".join(plan["fallback"]))
    if plan["ignored"]:
        lines.append(f"{tr('Outside runtime checks')} → " + ", ".join(plan["ignored"]))
    return "\n".join(lines)


def reminders(plan):
    groups = plan["groups"]
    def collect(field):
        return sorted({key for g in groups.values() for key in g.get(field, [])})
    lines = [label + " → " + ", ".join(collect(field)) for field, label in
             (("screenshots", tr("Check screenshots")), ("gallery", tr("Slides in gallery.json"))) if collect(field)]
    extra = sorted(set(collect("also")) - groups.keys())
    if extra:
        lines.append(f"{tr('Run separately with fast-forward')} → --group " + ",".join(extra))
    return "\n".join(lines)
