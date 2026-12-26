"""Capture the production notebook in a disposable Windows or macOS copy of Graveyard Keeper."""
import argparse
import copy
import hashlib
from contextlib import ExitStack, contextmanager
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
import xml.etree.ElementTree as ET

from report_text import set_language, tr
import capture_macos as mac
import screen_map
import coverage_map
import auto_review as auto
from auto_review import source_state
from capture_cases import expand_cases, validate_state
from capture_report import TITLES, order_evidence, report, save_comparison

MAC = sys.platform == "darwin"
HERE = Path(__file__).resolve().parent
DEFAULT_CASES = {"ink": 100, "chain": 150, "sales": 150, "calendar": 176, "quests": 200}
FILTERS = {"quests": ("active", "available", "hud", "completed"),
           "recipes-catalog": ("all", "now", "missing", "no-station")}


def inventory(game):
    return {str(p.relative_to(game)): (p.stat().st_size, p.stat().st_mtime_ns)
            for name in ("MonoBleedingEdge", "Graveyard Keeper_Data")
            for p in (game / name).rglob("*") if p.is_file()}


@contextmanager
def sandbox(game):
    # _winapi.CreateJunction is the NTFS mount-point operation used by mklink /J.
    from _winapi import CreateJunction
    game = game.resolve(strict=True)
    original = inventory(game)
    try:
        with tempfile.TemporaryDirectory(prefix="KeeperCapture-") as temp:
            root = Path(temp)
            # Unlink both junctions before TemporaryDirectory walks the sandbox.
            with ExitStack() as links:
                for name in ("MonoBleedingEdge", "Graveyard Keeper_Data"):
                    target, link = game / name, root / name
                    CreateJunction(str(target), str(link))
                    links.callback(os.rmdir, link)
                    if not link.is_junction() or not link.samefile(target):
                        raise RuntimeError(f"Incorrect junction: {link}")
                yield root
    finally:
        verify_inventory(game, original)


def verify_inventory(game, original):
    if inventory(game) != original:
        raise RuntimeError("The installed game data inventory changed during capture")
    print("Junction cleanup verified:", len(original), "source files")


def checksum(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compile_dll(target, sources, references):
    if MAC:
        return mac.compile_dll(target, sources, references)
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([compiler, "/nologo", "/langversion:5", "/target:library", "/out:" + str(target),
                    *("/reference:" + str(p) for p in references), *sources], check=True)


def prepare(args, root):
    game = args.game.resolve()
    if MAC:
        managed = root / mac.APP / "Contents/Resources/Data/Managed"
    else:
        for name in ("Graveyard Keeper.exe", "UnityPlayer.dll", "winhttp.dll", "doorstop_config.ini"):
            shutil.copy2(game / name, root / name)
        managed = root / "Graveyard Keeper_Data/Managed"
    shutil.copytree(game / "BepInEx/core", root / "BepInEx/core")
    bep = root / "BepInEx"
    plugins = bep / "plugins"
    plugins.mkdir()
    if getattr(args, "agent_plugin", None):
        shutil.copyfile(args.agent_plugin, plugins / "Agent.dll")
    fixture = root / "fixture"
    fixture.mkdir()
    for ext in (".dat", ".info"):
        shutil.copy2(args.save.with_suffix(ext), fixture / ("25" + ext))
    data = bep / "KeeperAssistant"
    runtime = data / "runtime"
    (data if getattr(args, "embedded", False) else runtime).mkdir(parents=True)
    (bep / "config").mkdir()
    config = "[Startup]\nSkipPublisherLogos = true\n"
    if MAC:
        config += "BoostInitialLoading = true\n"
    if args.export:
        config += "[Diagnostics]\nExportSnapshotJson = true\n"
    (bep / "config/local.keeper.loader.cfg").write_text(config)
    refs = [managed / (n + ".dll") for n in (
        "Assembly-CSharp", "Assembly-CSharp-firstpass", "UnityEngine", "UnityEngine.CoreModule",
        "UnityEngine.AudioModule", "UnityEngine.IMGUIModule", "UnityEngine.ImageConversionModule", "UnityEngine.ScreenCaptureModule",
        "Newtonsoft.Json", "netstandard", "System.IO.Compression")]
    refs.extend(bep / "core" / n for n in ("BepInEx.dll", "0Harmony.dll"))
    packaged = bool(getattr(args, "package", None))
    if MAC:
        local_loader = getattr(args, "assistant_loader", None)
        mac.prepare_loader(args.repo, plugins, managed, refs, packaged or local_loader is not None)
        if local_loader is not None:
            target = plugins / "KeeperAssistant/KeeperLoader.dll"
            target.parent.mkdir()
            shutil.copyfile(local_loader, target)
    elif not packaged:
        host = ET.parse(args.repo / "Sources.props").findall("./ItemGroup/HostSource")
        compile_dll(plugins / "KeeperLoader.dll", [args.repo / node.attrib["Include"] for node in host],
                    refs + [managed / "UnityEngine.InputLegacyModule.dll", managed / "UnityEngine.TextRenderingModule.dll"])
    if not MAC:
        refs.append(managed / "UnityEngine.InputLegacyModule.dll")
    if packaged:
        target = plugins / "KeeperAssistant" / args.release_loader.name
        target.parent.mkdir()
        shutil.copyfile(args.release_loader, target)
    plugin = plugins / "CapturePlugin.dll"
    compile_dll(plugin, [HERE / name for name in ("CapturePlugin.cs", "WorldClock.cs", "WorldLocation.cs", "TextAudit.cs",
                                                "ButtonProbe.cs", "AgentOrderCapture.cs", "OrderChestSetup.cs",
                                                "OrderReplaySpeed.cs", "AgentErrandCapture.cs", "AgentGardenCapture.cs", "ErrandStockAudit.cs",
                                                "NotebookOperator.cs", "NotebookOperatorGui.cs", "NotebookOperatorProtocol.cs")], refs)
    return data, refs, plugin


def read_cases(args, index=None, full=False):
    args.selection = None
    if args.changed or args.group or args.file or args.case:
        groups, catalog = screen_map.registry()
        files = set(screen_map.changed_files(args.repo, args.commit) if args.changed else ())
        files.update(screen_map.source_path(args.repo, v) for v in args.file)
        overrides = screen_map.translation_groups(args.repo, args.commit, files, groups) if args.changed else {}
        args.hunks = coverage_map.changed_lines(args.repo, args.commit, files - overrides.keys()) if args.changed else {}
        hits = coverage_map.for_hunks(args.hunks, index)

        def select(ids):
            return screen_map.select(groups, catalog, sorted(files), args.group, ids, args.lang, overrides, args.quick)

        cases, plan = select(args.case)
        args.static_cases = [c["id"] for c in cases]
        if hits and not args.quick:
            cases, plan = select(set(args.case) | hits.keys())
        args.predicted = [c["id"] for c in cases]
        if full:
            cases, plan = screen_map.select(groups, catalog, sorted(files), list(groups), overrides=overrides)
        picked = {c["id"] for c in cases}
        plan.update(coverage={k: v for k, v in hits.items() if k in picked}, indexed=bool(index), full=bool(full))
        empty_diff = args.changed and not (files or args.group or args.case)
        if not cases and (args.watch or getattr(args, "mode", None) == "auto"
                          or (empty_diff and getattr(args, "plan", False))):
            return []
        if not cases:
            raise ValueError("No matching cases. Use --group or --base <revision>. " + screen_map.describe(plan))
        args.selection = dict(plan, repo=str(args.repo), base=args.commit, files=sorted(files))
    elif args.cases:
        cases = []
        # read_cases is also used directly by the offline selectors.
        paths = [args.cases] if isinstance(args.cases, Path) else args.cases
        for path in paths:
            batch = json.loads(path.read_text(encoding="utf-8-sig"))
            if not isinstance(batch, list) or not all(isinstance(case, dict) for case in batch):
                raise ValueError(f"Expected a JSON array of case objects in {path}")
            cases.extend(batch)
    else:
        cases = [{"id": f"{screen}-{lang}-{percent}", "screen": screen, "language": lang, "percent": percent}
                 for lang in ("ru", "en") for screen, percent in DEFAULT_CASES.items()]
    cases = list(expand_cases(cases))
    if args.opaque_hud:
        cases = [dict(c, opaqueHud=True) if c["screen"] == "goal-hud" else c for c in cases]
    if args.lang and not args.selection:
        cases = [c for c in cases if c["language"] == args.lang]
    if not cases or len({c["id"] for c in cases}) != len(cases):
        raise ValueError("Cases must have unique IDs")
    for case in cases:
        try:
            validate_state(case)
        except ValueError as exc:
            raise ValueError(f"{case['id']}: {exc}") from exc
        if not (type(case["percent"]) is int and re.fullmatch("[a-z0-9][a-z0-9-]*", case["id"]) and case["screen"] in TITLES
                and case["language"] in ("ru", "en") and 100 <= case["percent"] <= 200):
            raise ValueError(f"Invalid case: {case}")
        for field in ("query", "location", "item", "questId", "storage", "expandItem", "npc", "title"):
            if field in case and not isinstance(case[field], str):
                raise ValueError(f"Expected a string for {field}: {case}")
        for field in ("expandFinder", "expandDialogue", "showHud", "hideWindow", "worldLabels", "markStorage", "pinDraft"):
            if field in case and not isinstance(case[field], bool):
                raise ValueError(f"Expected a boolean for {field}: {case}")
        if case.get("pinDraft") and case["screen"] != "recipe-craft":
            raise ValueError(f"pinDraft requires recipe-craft: {case}")
        if case.get("markStorage") and not (case.get("item") or case.get("expandItem")):
            raise ValueError(f"markStorage requires an item: {case}")
        if "quantity" in case and (type(case["quantity"]) is not int or not 1 <= case["quantity"] <= 2147483647):
            raise ValueError(f"Invalid quantity: {case}")
        for field in ("dayOffset", "weekday"):
            if field in case and (type(case[field]) is not int or case[field] not in range(6)):
                raise ValueError(f"Invalid {field}: {case}")
        if "filter" in case and case["filter"] not in FILTERS.get(case["screen"], ()):
            raise ValueError(f"Invalid filter: {case}")
        if "phase" in case and case["phase"] not in screen_map.PHASE_ORDER:
            raise ValueError(f"Invalid phase: {case}")
    agent_cases = [c for c in cases if c.get("agentOrder") or c.get("agentErrand") or c.get("agentGarden")]
    if getattr(args, "order_replay", False):
        if len(agent_cases) != len(cases):
            raise ValueError("An order replay accepts only Agent orders")
    elif agent_cases:
        if not getattr(args, "agent_plugin", None) or len(cases) != 1:
            raise ValueError("An Agent order requires --agent-plugin and one case per save copy")
    return cases


def make_job(args, output, data, refs, plugin, baseline=None):
    runtime = data / "runtime"
    embedded = getattr(args, "embedded", False)
    passes = []
    builds = [("after", args.after)]
    if not args.single and baseline is None:
        builds.insert(0, ("before", args.before))
    for name, path in builds:
        digest = checksum(path)
        target = path if embedded else runtime / path.name
        if target.exists() and checksum(target) != digest:
            raise ValueError("Different runtime binaries must have distinct assembly names")
        if not target.exists():
            shutil.copy2(path, target)
        driver = data / ("Driver_" + digest[:20] + ".dll")
        if not driver.exists():
            compile_dll(driver, [HERE / "NotebookCapture.cs", HERE / "NotebookFixtures.cs", HERE / "Experiments.cs"], refs + [plugin, target])
        passes.append(dict(name=name, revision=target.name, sha256=digest, driver=driver.name))
    if not embedded and not (data / "current.txt").exists():
        (data / "current.txt").write_text(passes[0]["revision"] + " " + passes[0]["sha256"], encoding="ascii")
    if args.verify_repeat:
        passes.append(dict(passes[-1], name="repeat"))
    job = dict(output=str(output), probes=len(getattr(args, "methods", [])), passes=passes, cases=args.scenarios, scan=args.scan,
               width=args.width, height=args.height, baseline=baseline,
               saveSha256=checksum(data.parents[1] / "fixture/25.dat"))
    if getattr(args, "agent_plugin", None):
        job["agentSha256"] = checksum(data.parent / "plugins/Agent.dll")
        if getattr(args, "assistant_loader", None):
            job["loaderSha256"] = checksum(data.parent / "plugins/KeeperAssistant/KeeperLoader.dll")
    if getattr(args, "order_replay", False):
        job.update(orderReplay=True, orderSpeed=args.fast_order_waits,
                   saveInfoSha256=checksum(data.parents[1] / "fixture/25.info"))
        for index, scenario in enumerate(job["cases"], 1):
            stage = output / order_stage(index, scenario)
            stage.mkdir()
            stage_job = dict(job, output=str(stage), cases=[scenario], orderReplay=False,
                             replayWorld="shared", replayStage=index)
            (stage / "capture-job.json").write_text(json.dumps(stage_job, indent=2), encoding="utf-8")
    if getattr(args, "operator", False):
        job.update(operatorMode=True, operatorLanguage=args.lang,
                   saveInfoSha256=checksum(data.parents[1] / "fixture/25.info"))
        (output / "operator").mkdir(mode=0o700)
    if getattr(args, "package", None):
        job["embedded"] = embedded
        job["loaderSha256"] = checksum(data.parent / "plugins/KeeperAssistant" / args.release_loader.name)
    if args.selection:
        job["selection"] = args.selection
        (output / "impact.json").write_text(json.dumps(args.selection, ensure_ascii=False, indent=2), encoding="utf-8")
        (output / "selected-cases.json").write_text(json.dumps(args.scenarios, ensure_ascii=False, indent=2), encoding="utf-8")
    (output / "capture-job.json").write_text(json.dumps(job, indent=2), encoding="utf-8")
    return job


def powershell(repo, command, game=None):
    shell = shutil.which("pwsh") or shutil.which("powershell")
    result = subprocess.run([shell, "-NoProfile", "-Command",
                             "$ErrorActionPreference='Stop'; [Console]::OutputEncoding = [Text.UTF8Encoding]::new(); " + command],
                            cwd=repo, env=dict(os.environ, KEEPER_GAME_ROOT=str(game)) if game else None,
                            check=True, stdout=subprocess.PIPE, encoding="utf-8-sig")
    return Path(result.stdout.strip().splitlines()[-1])


def rebuild(repo, game):
    if MAC:
        return mac.rebuild(repo, game)
    return powershell(repo, "$a = & ./scripts/windows/Build.ps1 -CheckOnly -PassThru; if (!$a.path) { exit 1 }; $a.path", game)


def build_before(args, folder, trace=False):
    # Export just the source tree. No checkout, stash, index update or installation.
    folder.mkdir()
    with tempfile.TemporaryFile() as stream:
        subprocess.run(["git", "archive", "--format=tar", args.commit, "--", "Sources.props", "src"],
                       cwd=args.repo, stdout=stream, check=True)
        stream.seek(0)
        with tarfile.open(fileobj=stream) as archive:
            archive.extractall(folder, filter="data")
    if trace:
        args.methods = coverage_map.instrument(folder)
    if MAC:
        scripts = folder / "scripts/macos"
        scripts.mkdir(parents=True)
        shutil.copy2(args.repo / "scripts/macos/Build-macos.py", scripts)
        return rebuild(folder, args.game)
    scripts = folder / "scripts/windows"
    scripts.mkdir(parents=True)
    for name in ("Build.ps1", "Config.ps1", "SourceGraph.ps1"):
        shutil.copy2(args.repo / "scripts/windows" / name, scripts)
    return rebuild(folder, args.game)


def wait_for_capture(process, output, seconds):
    deadline = time.monotonic() + seconds
    while not (output / "complete.txt").exists():
        if (output / "failure.txt").exists():
            raise RuntimeError((output / "failure.txt").read_text(encoding="utf-8-sig"))
        code = process.poll()
        if code is not None or time.monotonic() > deadline:
            reason = "timeout" if code is None else f"player exit {code}"
            raise RuntimeError(f"Capture stopped before completion ({reason}). Logs: {output}")
        time.sleep(.15)


def order_stage(index, scenario):
    return f"{index:02d}-{scenario['id']}"


def finish_order_replay(process, output, job, start):
    stages = []
    failure = None
    passed = True
    try:
        wait_for_capture(process, output, 260 + len(job["cases"]) * 245)
    except RuntimeError as exc:
        failure = exc
    finally:
        for index, scenario in enumerate(job["cases"], 1):
            name = order_stage(index, scenario)
            folder = output / name
            row = dict(id=scenario["id"], directory=name, status="not-started")
            stages.append(row)
            if (folder / "complete.txt").is_file():
                try:
                    stage_job = json.loads((folder / "capture-job.json").read_text(encoding="utf-8"))
                    duration = float((folder / "complete.txt").read_text(encoding="ascii"))
                    audit = folder / "after" / f"{scenario['id']}-order.jsonl"
                    if not audit.is_file() or audit.stat().st_size == 0:
                        raise ValueError(f"Missing order audit for {scenario['id']}")
                    row.update(elapsed=duration, status="complete")
                    verified = write_report(folder, stage_job, time.monotonic() - duration)
                    row.update(report="compare.html", checksPassed=verified)
                    passed = passed and verified
                except (ValueError, KeyError, OSError) as exc:
                    failure = failure or RuntimeError(f"Order report {name}: {exc}")
                    row.update(status="report-failed", error=str(exc))
            elif (folder / "started.txt").is_file():
                row["status"] = "interrupted"
                if (folder / "failure.txt").is_file():
                    row.update(status="failed", failure="failure.txt")
            if row["status"] != "complete":
                passed = False
        summary = dict(mode="shared-world", initialSaveSha256=job["saveSha256"],
                       initialSaveInfoSha256=job["saveInfoSha256"], fastWaits=job["orderSpeed"],
                       elapsed=time.monotonic() - start, stages=stages, ok=passed and failure is None)
        path = output / "order-replay.json"
        path.write_text(json.dumps(summary, indent=2), encoding="utf-8")
        print(path, flush=True)
    if failure:
        raise failure
    if any(row["status"] != "complete" for row in stages):
        raise RuntimeError(f"Incomplete order replay. Logs: {output}")
    return passed


def finish_batch(process, output, job, start):
    if job.get("orderReplay"):
        return finish_order_replay(process, output, job, start)
    if job.get("operatorMode"):
        print(f"Notebook operator session: {output / 'operator'}", flush=True)
        wait_for_capture(process, output, 260 + 1200)
        status = json.loads((output / "operator/closed.json").read_text(encoding="utf-8"))
        print(f"Notebook operator closed: {status['reason']}", flush=True)
        return status["reason"] == "operator-closed"
    seeks = sum("phase" in c or "weekday" in c for c in job["cases"])
    seconds = (260 if MAC else 160) + len(job["cases"]) * 10 + 1200 * (job["scan"] + seeks * len(job["passes"]))
    wait_for_capture(process, output, seconds)
    if job["scan"]:
        return
    return write_report(output, job, start)


def write_report(output, job, start):
    result = report(output, job, start)
    print(output / "compare.html", flush=True)
    if not result["ok"]:
        print(f"{tr('Review comparison')}:", ", ".join(r["id"] for r in result["cases"] if r["issues"]), flush=True)
    if job.get("selection"):
        reminders = screen_map.reminders(job["selection"])
        if reminders:
            print(reminders, flush=True)
    return result["ok"]


@contextmanager
def session(args, output, start):
    with (mac.sandbox(args.game, args.temp) if MAC else sandbox(args.game)) as root:
        setup = prepare(args, root)
        job = make_job(args, output, *setup)
        shutil.copy2(output / "capture-job.json", root / "capture-job.json")
        env = dict(os.environ, KEEPER_CAPTURE_JOB=str(root / "capture-job.json"),
                   KEEPER_CAPTURE_WATCH="1" if args.watch else "0",
                   KEEPER_CAPTURE_FAST_WAIT="1" if job.get("orderReplay") and job.get("orderSpeed") else "0",
                   KEEPER_CAPTURE_OPERATOR="1" if job.get("operatorMode") else "0")
        if MAC:
            process = mac.launch(args, root, output, env)
        else:
            command = [root / "Graveyard Keeper.exe", "-screen-fullscreen", "0", "-screen-width", str(args.width),
                       "-screen-height", str(args.height), "-popupwindow", "-logFile", output / "player.log"]
            startup = subprocess.STARTUPINFO()
            startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
            startup.wShowWindow = 0
            process = subprocess.Popen(command, cwd=root, startupinfo=startup, env=env)
        try:
            args.passed = finish_batch(process, output, job, start)
            yield process, root, setup
        finally:
            (root / "stop").touch()
            try:
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
            if args.export:
                for path in (setup[0] / "reports").glob("report-*.zip"):
                    (output / "reports").mkdir(exist_ok=True)
                    shutil.copy2(path, output / "reports" / path.name)
                for name in ("recipes.json", "state.json", "blueprints.json", "loader-status.json"):
                    if (setup[0] / name).is_file():
                        shutil.copy2(setup[0] / name, output / name)
            log = root / "BepInEx/LogOutput.log"
            if log.exists():
                shutil.copy2(log, output / "loader.log")


def load_index(args):
    try:
        args.stamp = coverage_map.fingerprint(args, args.profiles)
    except FileNotFoundError:
        if args.plan or not args.mode:
            return None
        raise
    args.index_path = screen_map.REPO / ".cache/qa-coverage" / (args.stamp + ".json")
    return coverage_map.read(args.index_path, args.stamp)


def describe(args, cases):
    if args.selection:
        print(screen_map.describe(args.selection))
        if args.changed:
            print(tr("Coverage index"), tr("loaded") if args.selection["indexed"] else tr("missing"))
    if args.mode:
        for profile, batch in auto.partition(cases, args.profiles).items():
            slot = args.profiles[profile]
            print(f"{profile} · {slot.name if slot else tr('no save')} · {len(batch)}")
    print(f"{tr('Frames per pass')} — {len(cases)}" if not args.scan else tr("NPC scan"), flush=True)


class Player:
    """One sandbox with a fixed save. Never reuse a baseline across cold starts."""
    def __init__(self):
        self.stack = ExitStack()
        self.active = None

    def close(self):
        self.active = None
        self.stack.close()

    def capture(self, args, folder, state, cold):
        start = time.monotonic()
        if self.active and (cold or self.active[0].poll() is not None or
                            auto.restart(self.state, state, self.cases, args.scenarios)):
            self.close()
        if not self.active:
            print(tr("New sandbox"), folder, flush=True)
            self.active = self.stack.enter_context(session(args, folder, start))
            self.cached = folder
        else:
            process, root, setup = self.active
            baseline = None
            if self.cases == args.scenarios and not args.single:
                baseline = Path(os.path.relpath(self.cached, folder)).as_posix()
            else:
                self.cached = folder
            print(tr("Hot reload"), folder, flush=True)
            job = make_job(args, folder, *setup, baseline=baseline)
            request = root / "next-job.tmp"
            shutil.copy2(folder / "capture-job.json", request)
            request.replace(root / "next-job.json")
            try:
                args.passed = finish_batch(process, folder, job, start)
            except RuntimeError as exc:
                # The player may have rejected a handoff. Preserve its logs and retry once.
                self.close()
                print(f"{exc} {tr('Retrying from the original save.')}", flush=True)
                failed = folder.with_name(folder.name + "-failed")
                folder.rename(failed)
                folder.mkdir()
                self.active = self.stack.enter_context(session(args, folder, time.monotonic()))
                self.cached = folder
        self.state, self.cases = state, args.scenarios
        if cold or not args.watch:
            self.close()
        return args.passed


def finish_audit(args, target, runs, cases):
    folders = [folder for _, folder in runs]
    index = coverage_map.collect(args.methods, folders, [c["id"] for c in cases], args.stamp)
    rows = [r for f in folders for r in json.loads((f / "results.json").read_text(encoding="utf-8"))["cases"]]
    result = coverage_map.audit(rows, args.predicted)
    result.update(base=args.commit, stamp=args.stamp, files=args.selection["files"])
    # The source tree can change while a full sweep is running. Evaluate both
    # predictions against the same captured diff, never against a newer edit.
    hits = coverage_map.for_hunks(args.hunks, index)
    result["refreshed"] = coverage_map.audit(rows, set(args.static_cases) | hits.keys())
    result["coverage"] = hits
    auto.write_json(target / "audit.json", result)
    if coverage_map.fingerprint(args, args.profiles) != args.stamp:
        raise RuntimeError("Capture inputs changed during audit. Index was not published.")
    args.index_path.parent.mkdir(exist_ok=True, parents=True)
    auto.write_json(args.index_path, index)
    print(tr("Index"), args.index_path, f"· {tr('methods called')}", sum(bool(m["cases"]) for m in index["methods"]),
          f"· {tr('missed')}", result["missed"], flush=True)
    return result


def monitor(args, output):
    args.report_root = output
    players = {name: Player() for name in args.profiles}
    iteration, since_audit = 0, 0
    passed = True
    original_before = args.before
    normal = built = None
    if args.watch or args.mode:
        auto.dashboard(output, tr("Waiting for edits") if args.watch else tr("Preparing run"))
    try:
        for state in auto.events(args, output, args.profiles.values()):
            try:
                index = load_index(args) if args.changed else None
                cases = read_cases(args, index, args.audit)
                if not cases:
                    for player in players.values():
                        player.close()
                    auto.dashboard(output, tr("No affected screens"))
                    passed = True
                    continue
                full = args.audit or (args.mode and args.watch and not args.lang and not args.quick and
                                      (not index or since_audit + 1 >= args.audit_every))
                if full and not args.audit:
                    cases = read_cases(args, index, True)
                selection = args.selection
                describe(args, cases)
                target = output if not iteration else output / f"iteration-{iteration:03d}"
                if iteration:
                    target.mkdir()
                iteration += 1
                args.methods = []
                if args.mode:
                    task = tr("Full audit") if full else tr("Capturing")
                    auto.dashboard(output, f"{task} · {len(cases)} {tr('cases')}")
                if full:
                    args.before = build_before(args, Path(args.temp) / f"audit-{iteration}", trace=True)
                elif not args.single and not original_before:
                    if not normal:
                        normal = build_before(args, Path(args.temp) / f"baseline-{iteration}")
                    args.before = normal
                custom_only = args.cases and built is not None and built[:-1] == state[:-1]
                if not args.after or (iteration > 1 and not custom_only):
                    args.after = rebuild(args.repo, args.game)
                built = state
                batches = auto.partition(cases, args.profiles)
                runs, passed = [], True
                for name, player in players.items():
                    if name not in batches or full:
                        player.close()
                for name, batch in batches.items():
                    run = copy.copy(args)
                    run.save, run.scenarios = args.profiles[name], batch
                    run.selection = auto.subset(selection, batch)
                    folder = target / name if args.mode else target
                    if folder != target:
                        folder.mkdir()
                    passed = players[name].capture(run, folder, state, full) and passed
                    runs.append((name, folder))
                audit = None
                since_audit += 1
                if full:
                    audit = finish_audit(args, target, runs, cases)
                    passed = passed and not audit["missed"]
                    audit["href"] = (target / "audit.json").relative_to(output).as_posix()
                    since_audit = 0
                auto.dashboard(output, f"{tr('Run')} {iteration} · " + (tr("checks passed") if passed else tr("needs review")),
                               runs, audit)
            except (ValueError, KeyError, OSError, RuntimeError, subprocess.CalledProcessError) as exc:
                for player in players.values():
                    player.close()
                auto.dashboard(output, f"{tr('Error')} · " + str(exc))
                if not args.watch:
                    raise
                passed = False
    finally:
        for player in players.values():
            player.close()
    return passed


def recheck(source, output):
    """Rebuild a self-contained comparison from stored originals, including cached watch passes."""
    start = time.monotonic()
    source = source.resolve(strict=True)
    job = json.loads((source / "capture-job.json").read_text(encoding="utf-8-sig"))
    if job.get("orderReplay"):
        raise ValueError("Select one completed order stage directory for --recheck")
    if job.get("replayWorld") == "shared" and not (source / "complete.txt").is_file():
        raise ValueError("The replay stage did not finish its in-game checks")
    baseline = source
    if job.get("baseline"):
        baseline = (source / job["baseline"]).resolve(strict=True)
        root = source.parent
        if source.name in ("early", "late") and re.fullmatch(r"iteration-[0-9]+", root.name):
            root = root.parent
            if baseline.name != source.name:
                raise ValueError("Unexpected watch profile")
            parent = baseline.parent
        else:
            parent = baseline
        if parent != root and (parent.parent != root or not re.fullmatch(r"iteration-[0-9]+", parent.name)):
            raise ValueError("Expected watch baseline in the same run")
        initial = json.loads((baseline / "capture-job.json").read_text(encoding="utf-8-sig"))
        if any(initial[k] != job[k] for k in ("cases", "width", "height", "saveSha256")):
            raise ValueError("Incompatible baseline")
        job["passes"].insert(0, initial["passes"][0])
    names = [entry["name"] for entry in job["passes"]]
    if names not in (["after"], ["before", "after"], ["before", "after", "repeat"]) or job.get("scan"):
        raise ValueError("Expected a screenshot report")
    ids = [c["id"] for c in job["cases"]]
    if not ids or not all(re.fullmatch("[a-z0-9][a-z0-9-]*", k) for k in ids) or len(set(ids)) != len(ids):
        raise ValueError("Invalid stored case IDs")
    output.mkdir(parents=True, exist_ok=False)
    for name in names:
        folder = (baseline if name == "before" else source) / name
        (output / name).mkdir()
        for filename in ["frames.jsonl"] + [k + ".png" for k in ids]:
            shutil.copy2(folder / filename, output / name / filename)
    for case in job["cases"]:
        for path in order_evidence(source, case):
            shutil.copy2(source / path, output / path)
    if job.get("replayWorld") == "shared":
        shutil.copy2(source / "complete.txt", output / "complete.txt")
    job.update(output=str(output), baseline=None, rechecked=True)
    for filename in ("impact.json", "selected-cases.json"):
        if (source / filename).is_file():
            shutil.copy2(source / filename, output / filename)
    (output / "capture-job.json").write_text(json.dumps(job, indent=2), encoding="utf-8")
    return write_report(output, job, start)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", nargs="?", choices=["auto"], help="Watch Git changes with repeat checks and periodic audits")
    parser.add_argument("--once", action="store_true", help="Run auto once")
    parser.add_argument("--early-save", type=Path, help="Early-game slot for calendar scenarios in auto mode")
    parser.add_argument("--audit", action="store_true", help="Compare the entire registry, rebuild coverage and test selection")
    parser.add_argument("--audit-every", type=int, default=20, help="Full sweep every N auto iterations")
    parser.add_argument("--width", type=int, default=2048 if MAC else 2560)
    parser.add_argument("--height", type=int, default=1280 if MAC else 1440)
    parser.add_argument("--single", action="store_true", help="Capture only the current build")
    parser.add_argument("--agent-plugin", type=Path, help="Also load a trusted local Agent.dll in the silent macOS --single sandbox")
    parser.add_argument("--order-replay", action="store_true", help="Run Agent orders in manifest order in one loaded QA world")
    parser.add_argument("--fast-order-waits", action="store_true", help="Allow 2x during observed Agent crafting waits in an order replay")
    parser.add_argument("--operator", action="store_true", help="Open a local notebook operator session in a silent macOS --single sandbox")
    parser.add_argument("--assistant-loader", type=Path, help="Run the same dev loader as the local Agent test bundle")
    parser.add_argument("--sandbox-parent", type=Path, help="Temporary build and game copy directory on macOS")
    parser.add_argument("--scan", action="store_true", help="Record a six-day NPC trace with the current build")
    parser.add_argument("--verify-repeat", action="store_true")
    parser.add_argument("--opaque-hud", action="store_true", help="Set goal HUD opacity to 100 for goal-hud cases")
    parser.add_argument("--recheck", type=Path, metavar="RUN", help="Recheck saved frames offline into a new output directory")
    parser.add_argument("--strict", action="store_true",
                        help="Return 2 after writing a report with state mismatches, failed checks or unstable repeats")
    parser.add_argument("--before", type=Path)
    parser.add_argument("--package", type=Path, help="Smoke-test a trusted release ZIP and repeat each case")
    parser.add_argument("--export", action="store_true", help="Keep diagnostics and fresh catalog in the report")
    parser.add_argument("--save", type=Path, action="append", help="Slot .dat file. Repeat for independent sessions")
    for name in ("game", "after", "output"):
        parser.add_argument("--" + name, type=Path)
    parser.add_argument("--repo", type=Path, default=screen_map.REPO, help="Checkout to inspect and build")
    parser.add_argument("--changed", action="store_true", help="Select by Git diff including untracked files")
    parser.add_argument("--base", default="HEAD", help="Git reference for diff and automatic before build")
    parser.add_argument("--group", default="", help="Comma-separated group IDs")
    parser.add_argument("--case", default="", help="Comma-separated exact case IDs")
    parser.add_argument("--file", action="append", default=[], help="Map a source file even without a diff")
    parser.add_argument("--quick", action="store_true", help="One RU/EN pair per group, except shared smoke")
    parser.add_argument("--lang", choices=["ru", "en"], help="Filter game screens by language")
    parser.add_argument("--report-lang", choices=["en", "ru"], default="en", help="Plan and report language (default: en)")
    parser.add_argument("--plan", action="store_true", help="Print selected cases without building or running Unity")
    parser.add_argument("--list", action="store_true", help="Show groups and case IDs")
    parser.add_argument("--cases", type=Path, action="append", help="JSON array with id, screen, language, percent. Repeat for ordered replay")
    parser.add_argument("--watch", action="store_true", help="Rebuild on source edits in the same game session")
    args = parser.parse_args()
    set_language(args.report_lang)
    if args.agent_plugin and (not MAC or not args.single or not args.agent_plugin.is_file() or
                              any((args.scan, args.mode, args.watch, args.audit, args.package, args.recheck))):
        parser.error("--agent-plugin requires a local DLL and a single macOS sandbox run")
    if args.operator:
        if not MAC or not args.single or not args.agent_plugin or len(args.save or []) != 1:
            parser.error("--operator requires --single, a local --agent-plugin and one explicit copied --save on macOS")
        if any((args.order_replay, args.fast_order_waits, args.cases, args.case, args.group, args.file, args.changed,
                args.plan, args.list, args.export, args.opaque_hud, args.quick)):
            parser.error("--operator has its own live notebook view and accepts no cases or state exports")
        if not mac.is_copied_slot(args.save[0]):
            parser.error("--operator needs a disposable copy of the slot outside the personal saves folders")
    if args.order_replay and (not args.agent_plugin or not args.cases or args.list):
        parser.error("--order-replay requires --single --agent-plugin and an explicit --cases manifest")
    if args.fast_order_waits and not args.order_replay:
        parser.error("--fast-order-waits requires --order-replay")
    if len(args.cases or []) > 1 and not args.order_replay:
        parser.error("Repeating --cases requires --order-replay")
    if args.assistant_loader and (not args.agent_plugin or not args.after or not args.assistant_loader.is_file()):
        parser.error("--assistant-loader needs a trusted local loader, --agent-plugin and --after")
    if args.sandbox_parent and (not MAC or not args.sandbox_parent.is_dir()):
        parser.error("--sandbox-parent requires an existing macOS directory")
    if args.package:
        if any((args.before, args.after, args.single, args.mode, args.watch, args.audit, args.scan, args.recheck)):
            parser.error("--package runs a standalone comparison of the packaged binaries with themselves")
        args.verify_repeat = args.export = args.strict = True
    review = screen_map.REPO / "review"
    if not (args.plan or args.list or args.operator):
        try:
            from PIL import Image, ImageChops
        except ImportError:
            parser.error("Pillow is required for screenshots. Run scripts/keeper.py check and use keeper-qa or capture.ps1.")
    if args.audit:
        args.mode = "auto"
        args.once = True
    if args.mode:
        if not args.early_save and os.environ.get("KEEPER_QA_EARLY_SAVE"):
            args.early_save = Path(os.environ["KEEPER_QA_EARLY_SAVE"])
        if any((args.recheck, args.single, args.before, args.after, args.cases, args.scan, len(args.save or []) > 1)):
            parser.error("auto uses the registry, Git baseline and one --save with optional --early-save")
        if args.audit_every < 1 or args.audit and (args.lang or args.quick):
            parser.error("Use a positive --audit-every and no --lang or --quick for --audit")
        args.changed = args.verify_repeat = args.strict = True
        args.watch = not args.once
    elif args.once or args.early_save:
        parser.error("--once and --early-save require auto")
    if args.recheck:
        if any((args.scan, args.single, args.before, args.after, args.cases, args.verify_repeat, args.watch,
                args.changed, args.group, args.case, args.file, args.lang, args.quick, args.opaque_hud, args.plan, args.list, args.export, args.save)):
            parser.error("--recheck accepts an existing report directory, --output and --strict")
        try:
            target = args.output or review / (time.strftime("recheck-%Y%m%d-%H%M%S-") + str(os.getpid()))
            passed = recheck(args.recheck, target.resolve())
        except (ValueError, KeyError, OSError) as exc:
            parser.error(str(exc))
        if args.strict and not passed:
            raise SystemExit(2)
        return
    if args.list:
        for name, group in screen_map.registry()[0].items():
            print(f'{name} · {tr(group["title"])} → ' + ", ".join(group["cases"]))
        return
    args.repo = args.repo.resolve()
    args.group = [v.strip() for v in args.group.split(",") if v.strip()]
    args.case = [v.strip() for v in args.case.split(",") if v.strip()]
    mapped = args.changed or args.group or args.file or args.case
    if args.quick and not mapped:
        parser.error("--quick requires --group, --changed, --file or --case")
    if mapped and (args.cases or args.scan):
        parser.error("Select from the registry or use a custom --cases / --scan run")
    if args.scan:
        if args.watch or args.cases:
            parser.error("--scan runs separately from --watch and --cases")
        args.single = True
    if args.strict and args.scan:
        parser.error("--strict requires screenshots")
    if args.single and (args.before or args.verify_repeat):
        parser.error("--single and --scan accept only --after")
    if min(args.width, args.height) < 64:
        parser.error("Expected positive viewport dimensions of at least 64 px")
    try:
        need_base = args.changed or (not args.plan and not args.single and not args.before)
        args.commit = screen_map.revision(args.repo, args.base) if need_base else None
        saves = args.save or []
        if not saves and os.environ.get("KEEPER_QA_SAVE"):
            saves = [Path(os.environ["KEEPER_QA_SAVE"])]
        if not saves and not args.plan:
            parser.error("Provide --save /path/to/copy.dat or KEEPER_QA_SAVE with the matching .info beside it")
        args.profiles = {"late": saves[0] if saves else None}
        if args.early_save:
            args.profiles["early"] = args.early_save
        if args.plan:
            index = load_index(args) if args.changed and saves else None
            cases = read_cases(args, index, args.audit)
            if not cases:
                print(tr("No affected screens. Try --group rd --quick --plan for a sample."))
                return
            describe(args, cases)
            if args.mode and args.watch and not index and not (args.lang or args.quick):
                print(tr("The first run also performs a full audit to build the index."))
            print(screen_map.reminders(args.selection) if args.selection else ", ".join(c["id"] for c in cases))
            return
        if args.operator:
            args.scenarios, args.selection = [], None
        elif not args.watch and not args.mode:
            args.scenarios = read_cases(args, load_index(args) if args.changed else None)
    except (ValueError, KeyError, subprocess.CalledProcessError) as exc:
        parser.error(str(exc))
    if not args.game:
        args.game = mac.game_root() if MAC else powershell(args.repo, ". ./scripts/windows/Config.ps1; Get-KeeperGameRoot")
    args.game = args.game.resolve(strict=True)
    if args.watch and len(saves) > 1:
        parser.error("--watch requires a single save")
    for save in saves + ([args.early_save] if args.early_save else []):
        if not all(save.with_suffix(ext).is_file() for ext in (".dat", ".info")):
            parser.error(f"Missing QA slot pair near {save}. Provide --save")
    args.output = args.output or review / (time.strftime("ui-%Y%m%d-%H%M%S-") + str(os.getpid()))
    output = args.output.resolve()
    output.mkdir(mode=0o700 if args.operator else 0o777, parents=True, exist_ok=False)
    temp = (args.sandbox_parent or screen_map.REPO / ".cache") if MAC else None
    if temp:
        temp.mkdir(exist_ok=True)
    passed = True
    runs = []
    with tempfile.TemporaryDirectory(prefix="KeeperBuild-", dir=temp) as builds:
        args.temp = builds
        if args.watch or args.mode:
            if not monitor(args, output) and args.strict:
                raise SystemExit(2)
            return
        if not args.operator:
            describe(args, args.scenarios)
        if args.package:
            sys.path.insert(0, str(HERE.parents[2] / "scripts"))
            import release
            files = release.checked(args.package)
            release.install(Path(builds), files)
            args.embedded = release.bundle.PLUGIN in files
            if args.embedded:
                args.release_loader = Path(builds) / release.bundle.PLUGIN
                # Compile the capture driver against the payload outside the game's tree.
                _, revision, _, binary = release.bundle.unpack(files[release.bundle.PLUGIN])
                args.before = args.after = Path(builds) / revision
                args.after.write_bytes(binary)
            else:
                args.release_loader = Path(builds) / release.LOADER
                revision, _ = release.marker(files[release.MARKER])
                args.before = args.after = Path(builds) / release.DATA / "runtime" / revision
        if not args.single and not args.before:
            args.before = build_before(args, Path(builds) / "baseline")
        if not args.after:
            args.after = mac.rebuild(args.repo, args.game, Path(builds) / "operator-runtime") if args.operator else rebuild(args.repo, args.game)
        for index, save in enumerate(saves, 1):
            start = time.monotonic()
            args.save = save
            target = output if len(saves) == 1 else output / f"{index:02d}-{save.stem}"
            if target != output:
                target.mkdir()
            print(f"Save {index}/{len(saves)} · {save.name} → {target}", flush=True)
            with session(args, target, start):
                passed = passed and args.passed
            runs.append((save, target))
    if len(runs) > 1 and not (args.scan or args.order_replay):
        print(save_comparison(output, runs), flush=True)
    if args.strict and not passed:
        raise SystemExit(2)


if __name__ == "__main__":
    if not sys.stdout.isatty():
        sys.stdout.reconfigure(encoding="utf-8")
    main()
