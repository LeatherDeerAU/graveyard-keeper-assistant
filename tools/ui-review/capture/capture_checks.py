"""Separate changes in the rendered UI from changes in the test conditions."""
from html import escape

from report_text import tr

FIELDS = {
    "screen": "screen", "scope": "scope", "language": "language", "percent": "scale",
    "day": "day", "weekday": "weekday", "phase": "phase", "zone": "zone",
}
VIEW = {
    "tab": "tab", "item": "item", "quest": "quest", "scale": "window scale",
    "scrollX": "horizontal scroll", "scrollY": "vertical scroll", "query": "search", "fixture": "fixture",
}


def state_differences(a, b):
    # Older journals have no view object. Never compare the exact sub-frame clock (k).
    result = []
    for left, right, labels in ((a, b, FIELDS), (a.get("view", {}), b.get("view", {}), VIEW)):
        for key, title in labels.items():
            if left.get(key) != right.get(key) or (key in left) != (key in right):
                result.append(f"{tr(title)} · {left.get(key)} → {right.get(key)}")
    return result


def frame_issues(image):
    if min(image.size) >= 96 and all(lo == hi for lo, hi in image.getextrema()):
        return [tr("Solid color frame")]
    return []


def inspect_case(case, rows, repeated):
    issues, notes = [], []
    after = rows["after"]
    reasons = state_differences(rows["before"], after) if "before" in rows else []
    # A growing HUD is valid output. Different notebook viewports, however,
    # invalidate a layout comparison even if the padded pixels look identical.
    if "before" in rows and after.get("scope") == "window":
        before = rows["before"]
        if any(before[k] != after[k] for k in ("width", "height")):
            reasons.append(tr("window size"))
    # The captured result must also match the requested screen (including single runs).
    for name, row in rows.items():
        for key in ("screen", "language", "percent"):
            if key in row and row[key] != case[key]:
                reasons.append(f"{name} · {tr(FIELDS[key])} · {row[key]} ≠ {case[key]}")
        if "compare" in case and row.get("scope") != case["compare"]:
            reasons.append(f"{name} · {tr('wrong comparison region')}")
    if reasons:
        issues.append(f"{tr('Incomparable frames')} — " + ", ".join(reasons))
    audits = {k: row["textAudit"] for k, row in rows.items() if row.get("textAudit") is not None}
    for name, audit in audits.items():
        label = {"before": tr("Before"), "after": tr("After"), "repeat": tr("Repeat")}[name]
        target = notes if name == "before" else issues
        if not audit["samples"]:
            target.append(label + f" · {tr('Could not read IMGUI labels')}")
        names = {s["name"] for s in case.get("fixture", {}).get("storageNames", [])}
        candidates = [s for s in audit.get("identifiers", []) if s not in names]
        if candidates:
            target.append(label + f" · {tr('Possible internal IDs')} · " + ", ".join(candidates))
        if name == "after" and audit.get("overflow"):
            notes.append(f"{tr('Check text width')} · " + ", ".join(audit["overflow"]))
    checks = {name: row.get("checks", []) for name, row in rows.items()}
    for name, items in checks.items():
        for item in items:
            if not item["passed"]:
                label = {"before": tr("Before"), "after": tr("After"), "repeat": tr("Repeat")}[name]
                detail = f'{label} · {item["name"]} · {tr("expected")} {item["expected"]}, {tr("got")} {item["actual"]}'
                # A failing assertion in the reference build may be the very bug being fixed.
                (notes if name == "before" else issues).append(detail)
    if case.get("steps") or case.get("fixture", {}).get("markedNpc"):
        def marker(view):
            return view.get("markerLabel") or view.get("markedNpc") or tr("none")
        if all("markedNpc" in r.get("view", {}) for r in rows.values()):
            before = marker(rows["before"]["view"]) if "before" in rows else None
            now = marker(after["view"])
            notes.append(f"{tr('Marker')} · {before} → {now}" if before and before != now else f"{tr('Marker')} · {now}")
    if checks["after"]:
        passed = sum(c["passed"] for c in checks["after"])
        notes.append(f'{tr("Checks after")} · {passed} {tr("of")} {len(checks["after"])}')
    repeat_ok = None
    if "repeat" in rows:
        other = rows["repeat"]
        changes = state_differences(after, other)
        if any(other[k] != after[k] for k in ("x", "y", "width", "height")):
            changes.append(tr("geometry"))
        if checks["repeat"] != checks["after"]:
            changes.append(tr("check results"))
        if repeated:
            changes.append(f"{repeated:,} {tr('pixels')}")
        repeat_ok = not changes
        if changes:
            issues.append(f"{tr('Repeat differs')} — " + ", ".join(changes))
    return dict(comparable=not reasons, stateDifferences=reasons, checks=checks, textAudit=audits,
                repeatable=repeat_ok, issues=issues), notes


def condition_html(case, row):
    view, parts = row.get("view", {}), []
    if "day" in row:
        parts.append(f'{tr("Day")} {row["day"]}')
    if row.get("phase"):
        phases = {"night": tr("night"), "morning": tr("morning"), "day": tr("day"), "evening": tr("evening")}
        parts.append(phases.get(row["phase"].lower(), row["phase"]))
    if row.get("zone"):
        places = {"home": tr("home"), "mf_wood": tr("workyard")}
        parts.append(places.get(row["zone"], row["zone"]))
    if row.get("scope") == "hud":
        parts.append(tr("Opaque HUD") if case.get("opaqueHud") else "HUD")
    if case.get("pinDraft") or case.get("goalMode"):
        mode = tr("Have") if case.get("goalMode") == "have" else tr("Craft more")
        parts.append(f'{mode} {case.get("quantity", 10)}')
    if view.get("fixture"):
        parts.append(f"{tr('Fixture')} · " + ", ".join(view["fixture"]))
    fixture = case.get("fixture", {})
    if fixture.get("markedNpc"):
        parts.append(f"{tr('Initial marker')} · " + fixture["markedNpc"])
    if fixture.get("hideGoal"):
        parts.append(tr("Goal hidden"))
    if fixture.get("hudVisible") is False:
        parts.append(tr("HUD disabled"))
    if case.get("steps"):
        names = {"markNpc": tr("mark character"), "clearMark": tr("clear marker"),
                 "inspectNpc": tr("select character"), "searchNpc": tr("find character"),
                 "markSource": tr("mark material source"), "chooseRecipe": tr("choose recipe"), "openQuests": tr("open quests"), "backToNow": tr("return to Now")}
        actions = [names.get(s["action"], s["action"]) for s in case["steps"] if "action" in s]
        if actions:
            parts.append(" → ".join(actions))
    return escape(" · ".join(parts))
