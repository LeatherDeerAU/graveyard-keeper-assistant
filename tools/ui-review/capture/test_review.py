"""Offline regression tests for fixtures, checkpoints, report states and cached comparisons."""
import json
from pathlib import Path
from types import SimpleNamespace
import tempfile
import time
import unittest
from unittest.mock import patch

from PIL import Image

from capture import finish_order_replay, read_cases, recheck, source_state
from capture_cases import expand_cases, validate_state
from capture_checks import inspect_case, state_differences
from capture_report import focus_box, report, save_comparison
from screen_map import registry


def scenario(**changes):
    case = dict(id="sample", language="ru", percent=150, screen="npc-search")
    case.update(changes)
    return case


class ScenarioTests(unittest.TestCase):
    def test_checked_in_agent_cases_are_independent(self):
        samples = Path(__file__).parent / "cases-orders"
        paths = sorted(samples.glob("*.json"))
        self.assertTrue(paths)
        for path in paths:
            with self.subTest(case=path.stem):
                args = SimpleNamespace(group="", changed=False, file="", case="", cases=path,
                                       lang=None, opaque_hud=False, agent_plugin=Path("Agent.dll"))
                cases = read_cases(args)
                self.assertEqual([case["id"] for case in cases], [path.stem])
                self.assertTrue(cases[0]["agentOrder"])

    def test_chest_requires_execution_and_both_balances(self):
        order = scenario(screen="recipe-craft", item="bread", agentRecipe="bake", quantity=2, agentOrder="execute",
                         agentStoreBefore="flour", agentExpect={"bread": 2, "flour": 0})
        validate_state(order)
        for patch in ({"agentOrder": "preview"}, {"agentOrder": "cancel"}, {"agentOrder": "resume"},
                      {"agentStoreBefore": ""}, {"agentStoreBefore": "bread"}, {"agentStoreBefore": 1},
                      {"agentExpect": {"flour": 0}}, {"agentExpect": {"flour": -1, "bread": 2}},
                      {"agentExpect": {"bread": 2}}, {"agentExpect": {"flour": 0, "bread": 0}}):
            with self.subTest(patch=patch), self.assertRaises(ValueError):
                validate_state(dict(order, **patch))

    def test_orders_need_explicit_plugin_one_clean_copy_and_exact_changes(self):
        order = scenario(screen="recipe-craft", item="bread", agentRecipe="bake", quantity=2, agentOrder="execute",
                         agentExpect={"bread": 2, "flour": -1})
        validate_state(order)
        validate_state(dict(order, agentOrder="resume", agentStopAfter="flour", goalMode="have"))
        validate_state(dict(order, agentOrder="cancel", agentStopAfter="flour", agentExpect={"flour": -1, "bread": 0}))
        validate_state(dict(order, agentOrder="reopen"))
        for patch in ({"agentOrder": "typo"}, {"agentRecipe": ""}, {"agentExpect": {}},
                      {"agentExpect": {"flour": False}}, {"agentReserve": -1}, {"agentStopAfter": "bread"},
                      {"agentOrder": "resume", "agentStopAfter": "bread"}, {"fixture": {}},
                      {"pinDraft": True}, {"location": "home"}, {"screen": "calendar"}):
            with self.assertRaises(ValueError, msg=str(patch)):
                validate_state(dict(order, **patch))
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "orders.json"
            args = SimpleNamespace(group="", changed=False, file="", case="", cases=path, lang=None, opaque_hud=False)
            path.write_text(json.dumps([order]))
            with self.assertRaisesRegex(ValueError, "agent-plugin"):
                read_cases(args)
            args.agent_plugin = Path(folder) / "Agent.dll"
            self.assertEqual(read_cases(args), [order])
            path.write_text(json.dumps([order, dict(order, id="second")]))
            with self.assertRaisesRegex(ValueError, "one case"):
                read_cases(args)

    def test_order_replay_reads_manifests_in_order(self):
        order = scenario(screen="recipe-craft", item="bread", agentRecipe="bake", agentOrder="preview")
        with tempfile.TemporaryDirectory() as folder:
            start = Path(folder) / "z.json"
            finish = Path(folder) / "a.json"
            start.write_text(json.dumps([dict(order, id="first"), dict(order, id="second")]))
            finish.write_text(json.dumps([dict(order, id="third")]))
            args = SimpleNamespace(group="", changed=False, file=[], case=[], cases=[start, finish],
                                   lang=None, opaque_hud=False, order_replay=True, agent_plugin=Path("Agent.dll"))
            self.assertEqual([case["id"] for case in read_cases(args)], ["first", "second", "third"])
            finish.write_text(json.dumps([scenario(id="third")]))
            with self.assertRaisesRegex(ValueError, "only Agent orders"):
                read_cases(args)

    def test_errand_manifests_verify_every_selected_inventory(self):
        root = Path(__file__).parent / "cases-errands"
        cases = [case for path in sorted(root.glob("*.json")) for case in json.loads(path.read_text(encoding="utf-8"))]
        self.assertTrue(cases)
        for case in cases:
            validate_state(case)
        move = next(case for case in cases if case["agentErrand"]["source"] and case["agentErrand"]["destination"])
        errand = move["agentErrand"]
        with self.assertRaisesRegex(ValueError, "each selected chest"):
            validate_state(dict(move, agentErrand=dict(errand, chests={"3435": {"fruit:apple_red_crop": -1}})))
        with self.assertRaisesRegex(ValueError, "must conserve"):
            validate_state(dict(move, agentErrand=dict(errand, bag={"fruit:apple_red_crop": 1})))
        with self.assertRaisesRegex(ValueError, "unmodified"):
            validate_state(dict(move, fixture={"inventory": [{"item": "fruit:apple_red_crop", "count": 100}]}))
        produce = next(case for case in cases if case["agentErrand"].get("allowCraft"))
        production = produce["agentErrand"]
        with self.assertRaisesRegex(ValueError, "every item and location"):
            validate_state(dict(produce, agentErrand=dict(production, allowCraft=False)))
        with self.assertRaisesRegex(ValueError, "spent bag inputs"):
            validate_state(dict(produce, agentErrand=dict(production, bag=dict(production["bag"], stick=10))))
        cancel = next(case for case in cases if case["agentErrand"].get("interrupt") == "cancel")
        cancelled = cancel["agentErrand"]
        with self.assertRaisesRegex(ValueError, "Pause and then resume or cancel"):
            validate_state(dict(cancel, agentErrand=dict(cancelled, interrupt="resume")))
        with self.assertRaisesRegex(ValueError, "cancellation before transfer"):
            validate_state(dict(cancel, agentErrand=dict(cancelled, bag={"pail_water": -1}, chests={"3510": {"pail_water": 1}})))

    def test_garden_manifests_use_an_unmodified_catalogue(self):
        root = Path(__file__).parent / "cases-garden"
        cases = [case for path in sorted(root.glob("*.json")) for case in json.loads(path.read_text(encoding="utf-8"))]
        self.assertEqual({case["agentGarden"]["outcome"] for case in cases}, {"refused", "stopped", "done"})
        for case in cases:
            validate_state(case)
            with self.assertRaisesRegex(ValueError, "unmodified recipe catalogue"):
                validate_state(dict(case, location="garden"))

    def test_registered_fixtures(self):
        groups, cases = registry()
        self.assertEqual(len(groups["states"]["cases"]), 20)
        for case in expand_cases(list(cases.values())):
            with self.subTest(case=case["id"]):
                validate_state(case)

    def test_fixture_selectors_are_exclusive_and_typed(self):
        for entry in ({"output": True, "item": "ink", "count": 5}, {"ingredientIndex": -1, "count": 1},
                      {"item": "", "count": 1}, {"count": 1}, {"item": "ink", "count": True},
                      {"item": "ink", "count": -1}, {"output": False, "count": 1}):
            with self.subTest(entry=entry), self.assertRaises(ValueError):
                validate_state(scenario(screen="recipe-craft", fixture={"inventory": [entry]}))
        for entry in ({"contains": "honey", "id": "10", "name": "a"}, {"empty": False, "name": "a"},
                      {"id": 10, "name": "a"}, {"id": "10", "name": ""}):
            with self.subTest(entry=entry), self.assertRaises(ValueError):
                validate_state(scenario(fixture={"storageNames": [entry]}))

    def test_opened_storages_require_distinct_save_ids(self):
        validate_state(scenario(fixture={"openedStorages": ["3559", "3562"]}))
        for invalid in ([], "3562", [3562], ["3562", "3562"], ["-1"], ["0"], [" 3562"], ["03562"], ["home"]):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                validate_state(scenario(fixture={"openedStorages": invalid}))

    def test_impossible_hud_and_window_states(self):
        for options in (dict(screen="goal-hud", compare="window"), dict(compare="hud"),
                        dict(screen="goal-hud", fixture={"hideGoal": True}), dict(compare="panel"),
                        dict(opaqueHud=True), dict(hideWindow=True, compare="window"),
                        dict(goalMode="have"), dict(fixture={"hudVisible": False}),
                        dict(fixture={"unknown": True}), dict(scroll=-1), dict(windowHeight=0)):
            with self.subTest(options=options), self.assertRaises(ValueError):
                validate_state(scenario(**options))
        validate_state(scenario(screen="goal-hud", compare="screen", goalMode="have"))
        validate_state(scenario(screen="calendar", pinGoal=True, fixture={"hideGoal": True}))

    def test_checkpoints_replay_only_previous_steps(self):
        search = {"action": "searchNpc", "query": "Адам"}
        inspect = {"action": "inspectNpc", "npc": "npc_potter"}
        check = {"expect": {"query": "", "marked": False}}
        case = scenario(steps=[search, {"capture": "found"}, inspect, check, {"capture": "selected"}])
        before, after = expand_cases([case])
        self.assertEqual((before["id"], after["id"]), ("found", "selected"))
        self.assertEqual(before["steps"], [search])
        self.assertEqual(after["steps"], [search, inspect, check])
        self.assertEqual(len(case["steps"]), 5)

    def test_gathering_button_indices(self):
        valid = dict(action="markSource", ingredientIndex=2, sourceIndex=1)
        case = scenario(screen="recipe-craft", item="crate", steps=[valid])
        self.assertEqual(list(expand_cases([case])), [case])
        for change in (dict(sourceIndex=-1), dict(ingredientIndex=True), dict(sourceIndex=1.5), dict(action="markNpc")):
            with self.assertRaises(ValueError):
                list(expand_cases([dict(case, steps=[dict(valid, **change)])]))
        for change in (dict(hideWindow=True), dict(steps=[valid, valid]), dict(scroll=90)):
            with self.assertRaises(ValueError):
                list(expand_cases([dict(case, **change)]))

    def test_button_preset(self):
        path = Path(__file__).with_name("cases-buttons.json")
        cases = list(expand_cases(json.loads(path.read_text(encoding="utf-8"))))
        self.assertEqual(len(set(c["id"] for c in cases)), 8)
        for case in cases:
            validate_state(case)
            self.assertEqual(case["screen"], "calendar")
            self.assertIn(case["language"], ("ru", "en"))

    def test_construction_and_batch_states(self):
        validate_state(scenario(screen="recipe-craft", item="build:box", buildZone="garden"))
        validate_state(scenario(screen="goal-page", item="ink", quantity=10, fixture={"crafted": 5}))
        validate_state(scenario(screen="recipe-craft", item="juice", markStation=True, hideWindow=True))
        for args in (dict(screen="goal-page", fixture={"crafted": True}),
                     dict(screen="goal-page", quantity=2, fixture={"crafted": 3}),
                     dict(screen="goal-page", goalMode="have", fixture={"crafted": 1}),
                     dict(screen="goal-hud", questId="task", fixture={"crafted": 1}),
                     dict(screen="recipe-craft", buildZone="garden"),
                     dict(screen="recipe-craft", item="box", buildZone="garden", pinDraft=True),
                     dict(screen="calendar", markStation=True)):
            with self.subTest(args=args), self.assertRaises(ValueError):
                validate_state(scenario(**args))

    def test_calendar_button_routes(self):
        for action in ("chooseRecipe", "openQuests"):
            case = scenario(screen="calendar", steps=[{"action": action}, {"capture": "opened"},
                                                     {"action": "backToNow"}, {"capture": "returned"}])
            self.assertEqual([len(c["steps"]) for c in expand_cases([case])], [1, 2])
        for steps in (["backToNow"], ["chooseRecipe", "openQuests"], ["clearMark"], ["openQuests", "backToNow", "backToNow"]):
            with self.assertRaises(ValueError):
                list(expand_cases([scenario(screen="calendar", steps=[dict(action=a) for a in steps])]))
        with self.assertRaises(ValueError):
            list(expand_cases([scenario(steps=[dict(action="chooseRecipe")])]))

    def test_invalid_steps(self):
        for step in ({"action": "unknown"}, {"action": "inspectNpc"}, {"capture": ""},
                     {"expect": {"unmarked": True}}, {"expect": {"marked": 1}},
                     {"action": "clearMark", "expect": {"marked": False}}):
            with self.subTest(step=step), self.assertRaises(ValueError):
                list(expand_cases([scenario(steps=[step])]))

    def test_custom_cases_watch_and_duplicate_ids(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "states.json"
            (Path(temp) / "Sources.props").touch()
            path.write_text(json.dumps([scenario(steps=[{"capture": "x"}, {"capture": "x"}])]))
            stamp = source_state(Path(temp), path)
            args = SimpleNamespace(group="", changed=False, file="", case="", cases=path, lang=None, opaque_hud=True)
            with self.assertRaisesRegex(ValueError, "unique IDs"):
                read_cases(args)
            path.write_text(json.dumps([scenario(screen="goal-hud")]))
            self.assertTrue(read_cases(args)[0]["opaqueHud"])
            self.assertNotEqual(stamp, source_state(Path(temp), path))


class ConditionsTests(unittest.TestCase):
    def test_compare_world_and_actual_view(self):
        base = dict(zone="home", day=143, weekday=5, phase="Day", language="ru",
                    screen="calendar", scope="window", percent=150, k=.37)
        self.assertFalse(state_differences(base, dict(base, k=.38)))
        for key in base.keys() - {"k"}:
            with self.subTest(key=key):
                self.assertTrue(state_differences(base, dict(base, **{key: "different"})))
        for key in ("tab", "item", "quest", "scale", "scrollX", "scrollY", "fixture", "query"):
            with self.subTest(key=key):
                self.assertTrue(state_differences(dict(view={key: 1}), dict(view={key: 2})))

    def test_hud_can_grow_but_not_notebook(self):
        for scope in ("window", "hud"):
            a = dict(scope=scope, width=50, height=60, x=2, y=2)
            result, _ = inspect_case(scenario(), {"before": a, "after": dict(a, height=65)}, None)
            self.assertEqual(result["comparable"], scope == "hud")

    def test_repeat_detects_movement_even_when_pixels_match(self):
        a = dict(x=1, y=2, width=3, height=4)
        result, _ = inspect_case(scenario(), {"after": a, "repeat": dict(a, x=2)}, 0)
        self.assertFalse(result["repeatable"])
        self.assertTrue(result["issues"])

    def test_assertions_in_reference_do_not_hide_fixes(self):
        result = dict(name="marked", expected=True, actual=False, passed=False)
        old = dict(checks=[result])
        fixed = dict(checks=[dict(result, actual=True, passed=True)])
        outcome, notes = inspect_case(scenario(), dict(before=old, after=fixed), None)
        self.assertFalse(outcome["issues"])
        self.assertIn("marked", notes[0])
        outcome, _ = inspect_case(scenario(), dict(before=fixed, after=old), None)
        self.assertTrue(outcome["issues"])

    def test_frame_quality_checks_only_fail_the_candidate(self):
        from capture_checks import frame_issues
        row = dict(scope="hud", width=170, height=135, x=0, y=0)
        frame = Image.new("RGB", (170, 135), "white")
        self.assertTrue(frame_issues(frame))
        frame.putpixel((0, 0), (0, 0, 0))
        self.assertFalse(frame_issues(frame))
        bad = dict(row, textAudit=dict(samples=1, identifiers=["wood_plank"], overflow=["Pin (+5 px)"]))
        fixed = dict(row, textAudit=dict(samples=1, identifiers=[], overflow=[]))
        outcome, notes = inspect_case(scenario(), dict(before=bad, after=fixed), None)
        self.assertFalse(outcome["issues"])
        self.assertIn("wood_plank", " ".join(notes))
        outcome, notes = inspect_case(scenario(), dict(before=fixed, after=bad), None)
        self.assertIn("wood_plank", " ".join(outcome["issues"]))
        self.assertIn("Pin", " ".join(notes))
        named, _ = inspect_case(scenario(fixture={"storageNames": [{"name": "wood_plank", "empty": True}]}),
                                {"after": bad}, None)
        self.assertFalse(named["issues"])
        self.assertIn("Pin (+5 px)", outcome["textAudit"]["after"]["overflow"])
        outcome, _ = inspect_case(scenario(), {"after": dict(row, textAudit={"samples": 0})}, None)
        self.assertTrue(outcome["issues"])
        outcome, _ = inspect_case(scenario(), {"after": row}, None)
        self.assertFalse(outcome["issues"])  # Legacy journal.

    def test_focus_preserves_context_and_bounds(self):
        self.assertIsNone(focus_box(None, 800, 600))
        self.assertIsNone(focus_box((1, 1, 790, 590), 800, 600))
        for box in ((0, 0, 3, 5), (796, 598, 800, 600), (200, 190, 310, 240)):
            x, y, w, h = focus_box(box, 800, 600)
            self.assertTrue(0 <= x <= box[0] < box[2] <= x + w <= 800)
            self.assertTrue(0 <= y <= box[1] < box[3] <= y + h <= 600)


class ArchiveTests(unittest.TestCase):
    def test_order_replay_preserves_reports_before_a_failure(self):
        order = scenario(screen="recipe-craft", item="bread", agentRecipe="bake", agentOrder="preview")
        cases = [dict(order, id=key) for key in ("first", "second", "third")]
        job = dict(cases=cases, saveSha256="dat", saveInfoSha256="info", orderSpeed=False)
        with tempfile.TemporaryDirectory() as folder, patch("capture.write_report", return_value=True) as report_stage:
            output = Path(folder)
            first, second = output / "01-first", output / "02-second"
            first.mkdir()
            second.mkdir()
            stage_job = dict(job, cases=cases[:1], replayWorld="shared", replayStage=1)
            (first / "capture-job.json").write_text(json.dumps(stage_job))
            (first / "complete.txt").write_text("12.5")
            (first / "after").mkdir()
            (first / "after/first-order.jsonl").write_text('{"phase":"result"}\n')
            (second / "started.txt").touch()
            (second / "failure.txt").write_text("Second order failed")
            (output / "failure.txt").write_text("Second order failed")
            with self.assertRaisesRegex(RuntimeError, "Second order failed"):
                finish_order_replay(SimpleNamespace(poll=lambda: None), output, job, time.monotonic())
            self.assertEqual(report_stage.call_args.args[:2], (first, stage_job))
            summary = json.loads((output / "order-replay.json").read_text())
            self.assertEqual(summary["mode"], "shared-world")
            self.assertEqual([row["status"] for row in summary["stages"]], ["complete", "failed", "not-started"])
            self.assertEqual(summary["stages"][0]["elapsed"], 12.5)
            self.assertFalse(summary["ok"])

    def build(self, root, zone="home"):
        job = dict(width=24, height=18, passes=[], saveSha256="save", cases=[scenario(title="<test>")])
        for name in ("before", "after", "repeat"):
            job["passes"].append(dict(name=name, revision=name, sha256=name))
            folder = root / name
            folder.mkdir()
            image = Image.new("RGB", (24, 18))
            image.putpixel((0, 0), (0, 0, 5 if name == "repeat" else 10))
            image.save(folder / "sample.png")
            row = dict(id="sample", sha256=name, elapsed=1, x=4, y=5, width=8, height=7,
                       scope="hud", zone="home" if name == "before" else zone)
            (folder / "frames.jsonl").write_text(json.dumps(row))
        (root / "capture-job.json").write_text(json.dumps(job))
        return job

    def test_multi_save_index_keeps_each_day_and_failure_separate(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            runs = []
            for slot, day in [(1, 6), (2, 140)]:
                folder = root / str(slot)
                folder.mkdir()
                job = self.build(folder, "yard" if slot == 1 else "home")
                for path in folder.glob("*/frames.jsonl"):
                    row = json.loads(path.read_text())
                    path.write_text(json.dumps(dict(row, day=day, phase="Day")))
                report(folder, job)
                runs.append((Path(str(slot) + ".dat"), folder))
            html = save_comparison(root, runs).read_text(encoding="utf-8")
            self.assertIn("Day 6", html)
            self.assertIn("Day 140", html)
            self.assertIn("&lt;test&gt;", html)
            self.assertIn("Incomparable frames", html)
            self.assertEqual(html.count("Checks passed"), 1)
            self.assertIn('href="2/after/sample.png"', html)

    def test_new_zone_marks_identical_pixels_invalid_and_offline_recheck(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            job = self.build(root, "mf_wood")
            result = report(root, job)
            self.assertFalse(result["ok"])
            self.assertEqual(result["incomparable"], ["sample"])
            self.assertEqual(result["cases"][0]["changedPixels"], 0)
            self.assertTrue(result["repeatable"])  # Different world pixel lies outside HUD.
            html = (root / "compare.html").read_text(encoding="utf-8")
            self.assertIn("home → mf_wood", html)
            self.assertIn("&lt;test&gt;", html)
            self.assertFalse(recheck(root, root / "new"))
            self.assertEqual(html, (root / "compare.html").read_text(encoding="utf-8"))
            with self.assertRaises(FileExistsError):
                recheck(root, root / "new")

    def test_cached_watch_result_can_be_copied_independently(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            job = self.build(root)
            iteration = root / "iteration-001"
            iteration.mkdir()
            job["passes"].pop(0)
            job["baseline"] = ".."
            for name in ("after", "repeat"):
                (root / name).rename(iteration / name)
            (iteration / "capture-job.json").write_text(json.dumps(job))
            self.assertTrue(recheck(iteration, root / "new"))
            self.assertTrue((root / "new/before/sample-window.png").is_file())
            job["saveSha256"] = "other"
            (iteration / "capture-job.json").write_text(json.dumps(job))
            with self.assertRaisesRegex(ValueError, "Incompatible"):
                recheck(iteration, root / "bad")
