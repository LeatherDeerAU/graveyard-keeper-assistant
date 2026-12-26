"""Offline, pixel-aligned comparisons of Unity screenshots."""
from concurrent.futures import ThreadPoolExecutor
from html import escape
import json
import os
from pathlib import Path
from urllib.parse import quote
import time

from report_text import guide_path, localize, template, tr
from screen_map import REPO
from capture_checks import condition_html, frame_issues, inspect_case

TITLES = {
    "ink": "Ink recipe", "chain": "Ink recipe chain", "sales": "Firewood sale",
    "calendar": "Calendar", "npc-search": "Character search", "quests": "Quest journal",
    "quest-card": "Quest details", "recipes-catalog": "Recipe catalog",
    "recipe-craft": "Crafting", "recipe-chain": "Recipe chain", "recipe-methods": "Methods",
    "recipe-uses": "Uses", "recipe-sales": "Sales", "stock-items": "Stock by item",
    "stock-storages": "Stock by storage", "goal-page": "Goal", "goal-hud": "Goal on the HUD",
    "world-f7": "F7 labels", "world-crop": "Garden bed", "native-map": "Map", "native-chest": "Chest",
}


def measure(left, right, path=None):
    from PIL import Image, ImageChops

    size = tuple(map(max, left.size, right.size))
    # Alpha distinguishes an absent pixel from opaque black in the other window.
    def pad(image):
        canvas = Image.new("RGBA", size)
        canvas.paste(image, (0, 0))
        return canvas

    before, after = pad(left), pad(right)
    red, green, blue, alpha = ImageChops.difference(before, after).split()
    mask = ImageChops.lighter(ImageChops.lighter(red, green), ImageChops.lighter(blue, alpha))
    if path:
        after.putalpha(after.getchannel("A").point(lambda x: x // 2))
        after.paste((255, 54, 105, 255), (0, 0, *size), mask.point(lambda x: 255 if x else 0))
        after.save(path, compress_level=1)
    return mask.width * mask.height - mask.histogram()[0], mask.getbbox()


def compare(left, right, path=None):
    return measure(left, right, path)[0]


def focus_box(box, width, height):
    """Add context around a change, keeping identical coordinates for both views."""
    if not box:
        return None
    x1, y1, x2, y2 = box
    w = min(width, max(440, x2 - x1 + 140))
    h = min(height, max(145, y2 - y1 + 90))
    if w * h > .74 * width * height:
        return None
    x = max(0, min((x1 + x2 - w) // 2, width - w))
    y = max(0, min((y1 + y2 - h) // 2, height - h))
    return x, y, w, h


def check_focus_release(output, cases, records, case, released):
    from PIL import Image, ImageChops

    """Compare settled notebook pixels, ignoring scenery and the window's screen position."""
    keys = ("language", "percent", "screen", "windowWidth", "windowHeight", "query")
    focused = next((c for c in cases if c.get("experiment") == "focus"
                    and all(c.get(key) == case.get(key) for key in keys)), None)
    if focused is None:  # Single-case capture has no reference.
        return []
    row = records[focused["id"]]
    x, y = row["x"], row["y"]
    # Read the source, not a crop that another render worker may still be writing.
    with Image.open(output / "after" / (focused["id"] + ".png")) as source:
        before = source.crop((x, y, x + row["width"], y + row["height"])).convert("RGB")
    if before.size != released.size:
        return [tr("Notebook size changed after releasing focus")]
    split = round(48 * case["percent"] / 100)
    diff = ImageChops.difference(before, released)
    issues = []
    if not diff.crop((0, 0, before.width, split)).getbbox():
        issues.append(tr("Notebook header did not change after releasing focus"))
    if not diff.crop((0, split, before.width, before.height)).getbbox():
        issues.append(tr("Row highlight did not change after releasing focus"))
    return issues


def order_evidence(output, case):
    if not (case.get("agentOrder") or case.get("agentErrand") or case.get("agentGarden")):
        return []
    key = case["id"]
    after = output / "after"
    files = [after / f"{key}-order.jsonl", after / f"{key}-timing.json"]
    files.extend(path for path in sorted(after.glob(f"{key}-*.png")) if path.name != f"{key}-window.png")
    if case.get("agentStoreBefore"):
        files.extend((output / "chest.jsonl", output / "chest-before-order.png"))
    return [path.relative_to(output).as_posix() for path in files if path.is_file()]


def render_case(output, job, records, case):
    from PIL import Image

    key = case["id"]
    images, links = {}, []
    labels = {"before": tr("Before"), "after": tr("After"), "diff": tr("Diff"), "repeat": tr("Repeat")}
    rows = {name: records[name][key] for name in records}
    for name, row in rows.items():
        base = job["baseline"] + "/before" if name == "before" and job.get("baseline") else name
        frame = f"{base}/{key}.png"
        box = (row["x"], row["y"], row["x"] + row["width"], row["y"] + row["height"])
        preview = f"{base}/{key}-window.png"
        if base != name:
            with Image.open(output / preview) as im:
                images[name] = im.convert("RGB")
                if im.size != (row["width"], row["height"]):
                    raise ValueError(f"Cached image and journal disagree: {preview}")
        else:
            with Image.open(output / frame) as im:
                if im.size != (job["width"], job["height"]) or not (
                        0 <= box[0] < box[2] <= im.width and 0 <= box[1] < box[3] <= im.height):
                    raise ValueError(f"Invalid frame: {frame}")
                images[name] = im.crop(box).convert("RGB")
            if name != "repeat":
                images[name].save(output / preview, compress_level=1)
        links.append(f'<a href="{frame}" target="_blank">{labels[name]} ↗</a>')
    after = images["after"]
    repeated = compare(after, images["repeat"]) if "repeat" in images else None
    checks, notes = inspect_case(case, rows, repeated)
    if case.get("experiment") == "focus-release":
        checks["issues"].extend(check_focus_release(output, job["cases"], records["after"], case, after))
    for name, image in images.items():
        for issue in frame_issues(image):
            (notes if name == "before" else checks["issues"]).append(labels[name] + " · " + issue)
    changed = bounds = None
    moved = resized = False
    views = {"after": f"after/{key}-window.png"}
    if "before" in images:
        before = images["before"]
        changed, bounds = measure(before, after, output / "diff" / (key + ".png"))
        resized = before.size != after.size
        if resized:
            notes.append(f"{tr('Window resized')}: {before.width}×{before.height} → {after.width}×{after.height}")
        moved = any(rows["before"][k] != rows["after"][k] for k in ("x", "y"))
        if moved:
            notes.append(tr("Window moved"))
        if checks["comparable"]:
            notes.append(f"{changed:,} {tr('changed pixels')}" if changed else tr("Identical content"))
        if changed and after.size == (job["width"], job["height"]):
            notes.append(tr("Comparison includes the game background"))
        elif changed and rows["after"].get("scope") == "hud" and not case.get("opaqueHud"):
            notes.append(tr("Background visible through HUD"))
        prefix = job["baseline"] + "/" if job.get("baseline") else ""
        views = dict(before=prefix + f"before/{key}-window.png", **views, diff=f"diff/{key}.png")
        links.append(f'<a href="diff/{key}.png" target="_blank">{tr("Diff")} ↗</a>')
    if repeated:
        views["repeat"] = f"repeat/{key}-window.png"
        images["repeat"].save(output / views["repeat"], compress_level=1)
    title = escape(tr(case.get("title") or TITLES[case["screen"]]))
    title += f' · {case["language"].upper()} · {case["percent"]}%'
    width = max(im.width for im in images.values())
    height = max(im.height for im in images.values())
    focus = focus_box(bounds, width, height) if checks["comparable"] and not resized and not repeated else None
    style = f"--ratio:{width}/{height}"
    if focus:
        x, y, w, h = focus
        style += f";--focus:{w}/{h};--zoom:{100 * width / w:.6f}%;--left:{-100 * x / w:.6f}%;--top:{-100 * y / h:.6f}%"
    tabs = ""
    if "before" in views:
        tabs = f'<button data-mode="pair" aria-pressed="true">{tr("Side by side")}</button>'
        tabs += "".join(f'<button data-mode="{k}" aria-pressed="false">{labels[k]}</button>' for k in views)
        tabs += f'<button data-mode="flip" aria-pressed="false">{tr("Before ↔ After")}</button>'
    if focus:
        tabs += f'<button class="focus" aria-pressed="false">{tr("Zoom to change")}</button>'
    figures = "".join(f'<figure data-view="{mode}" {"hidden" if mode in ("diff", "repeat") else ""}>'
                      f'<figcaption>{labels[mode]}</figcaption><div class="viewport">'
                      f'<img loading="lazy" src="{url}" style="--width:{100 * images[mode].width / width if mode in images else 100}%" '
                      f'alt="{labels[mode]}"></div></figure>' for mode, url in views.items())
    different = bool(changed or moved or resized)
    problem = bool(checks["issues"])
    groups = job.get("selection", {}).get("groups", {})
    tags = "".join(f' · <a href="#group-{name}">{name}</a>' for name, g in groups.items() if key in g["cases"])
    trace = f'<div class="trace"><a href="#{key}"><code>{key}</code></a>{tags}</div>'
    methods = job.get("selection", {}).get("coverage", {}).get(key, [])
    paths = sorted({path for g in groups.values() if key in g["cases"] for path in g["matched"]})
    if methods or paths:
        trace += '<div class="trace">' + " · ".join(escape(v) for v in methods + paths) + "</div>"
    warnings = "".join(f'<p class="warning">{escape(item)}</p>' for item in checks["issues"])
    conditions = condition_html(case, rows["after"])
    evidence = order_evidence(output, case)
    audit = ""
    if evidence:
        audit_links = " &nbsp; ".join(f'<a href="{quote(path)}">{escape(Path(path).name)}</a>' for path in evidence)
        audit = f'<details><summary>{tr("Order evidence")}</summary>{audit_links}</details>'
    section = (f'<section id="{key}" data-changed="{int(different)}" data-issue="{int(problem)}" '
               f'data-comparable="{int(checks["comparable"])}" data-lang="{case["language"]}" style="{style}">'
               f'{trace}<h2>{title}</h2><p>{conditions}</p>{warnings}<nav>{tabs}</nav>'
               f'<div class="frames">{figures}</div><p>{escape(" · ".join(notes))}</p>'
               f'{audit}<footer>{tr("Full frame")} &nbsp; {" &nbsp; ".join(links)}</footer></section>')
    return section, dict(id=key, changedPixels=changed, repeatChangedPixels=repeated, changed=different,
                         moved=moved, resized=resized, scope=rows["after"].get("scope"),
                         changeBounds=bounds, focus=focus, **checks)


def impact_html(plan, output):
    if not plan:
        return ""
    repo = Path(plan["repo"])
    def link(path, label=None):
        # Guide headings and slide IDs belong to the registry checkout, which may
        # differ from the source branch being tested.
        target = (repo if path.startswith(("src/", "translations/")) or path == "Sources.props" else REPO) / path
        text = escape(label or path)
        if "*" in path or not target.is_file():
            return text
        try:
            url = quote(Path(os.path.relpath(target, output)).as_posix())
        except ValueError:  # Archive and checkout on different Windows drives.
            url = target.as_uri()
        return f'<a href="{escape(url)}" target="_blank">{text}</a>'
    def lines(items):
        return " · ".join(escape(s) for s in items)
    def cases(group):
        return " ".join(f'<a href="#{key}">{key}</a>' for key in group["cases"])
    cards = []
    for name, group in plan["groups"].items():
        sources = group["matched"] or group["sources"]
        parts = [f'<details id="group-{name}"><summary><b>{name}</b> · {escape(tr(group["title"]))}'
                 f' ({len(group["cases"])})</summary>']
        if sources:
            parts.append(f'<p><code>{" · ".join(link(path) for path in sources)}</code></p>')
        parts.extend([f'<p class="links">{cases(group)}</p>',
                      f'<p>{link(guide_path("UI_GUIDE.md"), "UI_GUIDE.md")} → {lines(map(tr, group["guide"]))}<br>'
                      f'{link(guide_path("USER_FLOWS.md"), "USER_FLOWS.md")} → {lines(map(tr, group["flows"]))}</p>',
                      f'<p>{tr("Check images")} → {" · ".join(link(p, Path(p).name) for p in group["screenshots"])}<br>'
                      f'{link("tools/nexus-gallery/gallery.json", "gallery.json")} → {lines(group["gallery"])}</p>'])
        extra = [key for key in group.get("also", []) if key not in plan["groups"]]
        if extra:
            parts.append(f'<p>{tr("Fast-forward")} → <code>--group {",".join(extra)}</code></p>')
        cards.append("".join(parts) + "</details>")
    warning = f'<p>{tr("No matching rule, running smoke checks")} → {lines(plan["fallback"])}</p>' if plan["fallback"] else ""
    mode = f" · {tr('Quick check')}" if plan.get("quick") else ""
    base = f' · Git {escape(plan["base"][:10])}' if plan.get("base") else ""
    return (f'<div class="impact"><b>{tr("Code and screens")}</b>{mode}{base} · <a href="impact.json">{tr("Impact map")}</a> · '
            f'<a href="selected-cases.json">{tr("Replay cases")}</a>{warning}{"".join(cards)}</div>')


def report(output, job, start=None):
    if start is None:
        start = time.monotonic()
    passes = list(job["passes"])
    if job.get("baseline"):
        initial = json.loads((output / job["baseline"] / "capture-job.json").read_text(encoding="utf-8"))
        if any(initial[k] != job[k] for k in ("cases", "width", "height", "saveSha256")):
            raise ValueError("Incompatible baseline")
        passes.insert(0, initial["passes"][0])
    records, timings = {}, {}
    for entry in passes:
        name = entry["name"]
        cached = name == "before" and job.get("baseline")
        path = (output / job["baseline"] if cached else output) / name / "frames.jsonl"
        rows = [json.loads(s) for s in path.read_text(encoding="utf-8-sig").splitlines()]
        if [r["id"] for r in rows] != [c["id"] for c in job["cases"]] or any(
                r["sha256"] != entry["sha256"] for r in rows):
            raise ValueError(f"Incomplete or mismatched pass: {name}")
        records[name] = {r["id"]: r for r in rows}
        if not cached:
            timings[name] = {"first": rows[0]["elapsed"], "total": rows[-1]["elapsed"]}
    if "before" in records:
        (output / "diff").mkdir(exist_ok=True)
    with ThreadPoolExecutor(max_workers=4) as pool:
        sections, results = zip(*pool.map(lambda c: render_case(output, job, records, c), job["cases"]))
    count = len(results)
    changed = sum(row["changed"] and row["comparable"] for row in results)
    flagged = [r for r in results if r["issues"]]
    repeatable = None
    summary = ""
    if "repeat" in records:
        matched = sum(r["repeatable"] for r in results)
        repeatable = matched == count
        summary = tr("Repeat matches: {matched} of {count}.").format(matched=matched, count=count)
    controls = ""
    if "before" in records:
        review = sum(bool(r["issues"]) or (r["changed"] and r["comparable"]) for r in results)
        controls = f'<button data-filter="review" aria-pressed="true">{tr("Review")} ({review})</button>'
    show_all = "false" if controls else "true"
    controls += f'<button data-filter="all" aria-pressed="{show_all}">{tr("All")} ({count})</button>'
    if "before" in records:
        controls += f'<button data-filter="changed" aria-pressed="false">{tr("Changed only")} ({changed})</button>'
    controls += f'<button data-filter="issues" aria-pressed="false">{tr("Issues")} ({len(flagged)})</button>'
    if len({c["language"] for c in job["cases"]}) > 1:
        controls += (f'<select id="lang" aria-label="{tr("Language")}"><option value="">RU + EN</option>'
                     '<option value="ru">RU</option><option value="en">EN</option></select>')
    jump = "".join(f'<option value="{c["id"]}">{escape(tr(c.get("title") or TITLES[c["screen"]]))}'
                   f' · {c["language"].upper()} · {c["percent"]}%</option>' for c in job["cases"])
    controls += f'<select id="jump" aria-label="{tr("Jump to case")}"><option value="">{tr("Jump to case…")}</option>{jump}</select>'
    page = template("report.html")
    elapsed = time.monotonic() - start
    result = dict(timings=timings, cases=results, repeatable=repeatable, elapsed=elapsed,
                  ok=not flagged, problems=[r["id"] for r in flagged], changedComparable=changed,
                  incomparable=[r["id"] for r in results if not r["comparable"]])
    (output / "results.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    revisions = " → ".join(escape(p["revision"]) for p in passes if p["name"] != "repeat")
    warnings = ""
    if flagged:
        warnings = f'<p class="warning">{tr("Needs review")} · ' + " · ".join(
            f'<a href="#{r["id"]}">{r["id"]}</a>' for r in flagged) + '</p>'
    heading = tr("Comparison") if "before" in records else tr("Screenshots")
    timing = tr("Archive recheck") if job.get("rechecked") else tr("Run")
    slot = tr("Slot 25")
    if job.get("replayWorld") == "shared":
        slot = f'{tr("Shared QA world")} · {tr("Slot 25")} · {tr("Order stage")} {job["replayStage"]}'
    header = (f'<h1>{tr("Keeper Assistant")} · {heading}</h1>'
              f'<p>{slot} · {job["width"]} × {job["height"]} · {timing} · {elapsed:.2f} {tr("s")} {summary}</p>'
              f'<details><summary>{tr("Builds")}</summary>{revisions}</details>{impact_html(job.get("selection"), output)}'
              f'{warnings}<nav class="filters">{controls}</nav>')
    (output / "compare.html").write_text(page.replace("<!--cases-->", "".join(sections))
        .replace("<!--header-->", header, 1), encoding="utf-8")
    return result


def save_comparison(output, runs):
    """Show the same scenario across independent saves without treating progress as pixel drift."""
    columns = []
    for save, folder in runs:
        result = json.loads((folder / "results.json").read_text(encoding="utf-8"))
        frames = (folder / "after/frames.jsonl").read_text(encoding="utf-8-sig").splitlines()
        rows = {r["id"]: r for r in map(json.loads, frames)}
        issues = {r["id"]: r["issues"] for r in result["cases"]}
        columns.append((escape(save.name), quote(folder.name), rows, issues))
    job = json.loads((runs[0][1] / "capture-job.json").read_text(encoding="utf-8"))
    sections = []
    for case in job["cases"]:
        key = case["id"]
        cards = []
        for label, base, rows, issues in columns:
            frame = rows[key]
            image = f"{base}/after/{quote(key)}.png"
            warnings = "".join(f'<p>{escape(item)}</p>' for item in issues[key])
            status = warnings or f'<span>{tr("Checks passed")}</span>'
            cards.append(f'<article><div><a href="{base}/compare.html">{tr("Slot")} {label}</a>'
                         f' · {tr("Day")} {frame["day"]} · {escape(frame["phase"])}</div>'
                         f'<a href="{image}"><img loading="lazy" src="{image}" alt="{escape(key)}"></a>'
                         f'{status}</article>')
        title = tr(case.get("title") or TITLES[case["screen"]])
        sections.append(f'<h2>{escape(title)} <small>{escape(key)}</small></h2><section>{"".join(cards)}</section>')
    page = localize("""<!doctype html><html lang="{{lang}}"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1"><title>{{Keeper Assistant}} · {{Saves}}</title>
<style>
body{background:#161b26;color:#f1eee9;font:16px/1.5 system-ui;margin:3vw}
h1,h2{color:#ffcf80}h2{font-size:21px;margin:2em 0 .6em}small{color:#aab1c5;font-weight:400}
section{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(520px,100%),1fr));gap:18px}
article{background:#242b3b;border:1px solid #3c465d;padding:16px;border-radius:12px}
a{color:#a9d8ff}img{width:100%;margin:12px 0}span{color:#95dfb5}p{color:#ffc49c;margin:0}
</style><body><h1>{{Keeper Assistant}} · {{Saves}}</h1>
{{Compare the same case at different stages of play. Click a frame to open the original or a slot to see all checks.}}
""")
    index = output / "index.html"
    index.write_text(page + "".join(sections) + "</body></html>", encoding="utf-8")
    return index
