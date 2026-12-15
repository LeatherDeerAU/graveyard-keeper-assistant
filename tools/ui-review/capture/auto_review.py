"""Automatic save routing, watch invalidation and the local review dashboard."""
import json
from pathlib import Path
import time
import tempfile

from report_text import template
from screen_map import HERE, PRESETS

EARLY = {"calendar", "tomorrow", "rd-focus-day"}


def partition(cases, profiles):
    batches = {}
    for case in cases:
        key = "early" if "early" in profiles and case["id"].rsplit("-", 1)[0] in EARLY else "late"
        batches.setdefault(key, []).append(case)
    return batches


def subset(plan, cases):
    if not plan:
        return None
    ids = {c["id"] for c in cases}
    groups = {k: dict(g, cases=[i for i in g["cases"] if i in ids])
              for k, g in plan["groups"].items() if ids.intersection(g["cases"])}
    return dict(plan, groups=groups, coverage={k: v for k, v in plan.get("coverage", {}).items() if k in ids})


def source_state(repo, cases=None, saves=()):
    files = sorted((repo / "src").rglob("*.cs")) + [repo / "Sources.props"]
    files += [repo / "translations/en.template.json", HERE / "BackgroundPlayer.mm",
              *sorted(HERE.glob("*.cs")), HERE / "screen-map.json", *(HERE / name for name in PRESETS)]
    files += [s.with_suffix(ext) for s in saves for ext in (".dat", ".info")]
    if cases is not None:
        files.append(cases)
    return tuple((f, f.stat().st_mtime_ns, f.stat().st_size) for f in files if f.exists())


def restart(previous, current, old_cases, new_cases):
    if any("weekday" in c or "phase" in c or c.get("location") for c in old_cases + new_cases):
        return True
    for path, *_ in set(previous) ^ set(current):
        if path.suffix in (".dat", ".info", ".mm", ".props") or path.parent.name == "Host":
            return True
        if path.parent == HERE and path.suffix == ".cs":
            return True
    return False


def events(args, output, saves):
    previous = None
    while not (output / "stop").exists():
        try:
            state = source_state(args.repo, args.cases, saves)
            if previous != state:
                if previous is not None:
                    time.sleep(.25)
                    if state != source_state(args.repo, args.cases, saves):
                        continue
                yield state
                previous = state
        except FileNotFoundError:  # Editor performing a replace.
            pass
        if not args.watch:
            break
        time.sleep(.4)


def write_json(path, data):
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False, mode="w", encoding="utf-8") as tmp:
        json.dump(data, tmp, ensure_ascii=False, indent=2)
    Path(tmp.name).replace(path)


def dashboard(output, message, runs=(), audit=None):
    panels = []
    for name, folder in runs:
        result = json.loads((folder / "results.json").read_text(encoding="utf-8"))
        panels.append(dict(name=name, href=(folder / "compare.html").relative_to(output).as_posix(),
                           total=len(result["cases"]), changed=result["changedComparable"],
                           issues=len(result["problems"])))
    if not (output / "index.html").exists():
        (output / "index.html").write_text(template("dashboard.html"), encoding="utf-8")
    payload = dict(version=time.time_ns(), message=message, runs=panels, audit=audit)
    tmp = output / "latest.tmp"
    tmp.write_text("showRun(" + json.dumps(payload, ensure_ascii=True) + ")", encoding="utf-8")
    tmp.replace(output / "latest.js")
    print(message, output / "index.html", flush=True)
