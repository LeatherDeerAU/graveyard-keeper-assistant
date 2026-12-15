"""Offline checks for screen selection, coverage collection, watcher and audit."""
import json
from pathlib import Path
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import auto_review as auto
import capture
import coverage_map
import screen_map


class AutoTests(unittest.TestCase):
    def test_instrument_only_archived_sources(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "src").mkdir()
            (root / "Sources.props").write_text('<Project><RuntimeSource Include="../outside.cs"/></Project>')
            with self.assertRaisesRegex(ValueError, "archived source"):
                coverage_map.instrument(root)

    def test_feature_groups_and_representatives(self):
        groups, cases = screen_map.registry()
        examples = {"NativeItemShortcut.cs": "pack", "MaterialBudget.cs": "budget",
                    "NotebookCursor.cs": "focus", "OverlayWindow.Navigation.cs": "focus"}
        for file, stem in examples.items():
            path = screen_map.source_path(screen_map.REPO, file)
            with self.subTest(path=path):
                subset, _ = screen_map.select(groups, cases, files=[path], quick=True)
                self.assertEqual({c["id"] for c in subset}, {f"rd-{stem}-ru", f"rd-{stem}-en"})
        smoke, _ = screen_map.select(groups, cases, files=["src/Host/RuntimeArtifact.cs"])
        self.assertEqual(len(smoke), 32)
        all_rd, _ = screen_map.select(groups, cases, names=["rd"])
        feature_cases, _ = screen_map.select(groups, cases, names=["budget", "navigation", "shortcut"])
        self.assertLessEqual({c["id"] for c in all_rd}, {c["id"] for c in feature_cases})
        quick, _ = screen_map.select(groups, cases, names=["rd"], quick=True)
        self.assertEqual(len(quick), 6)

    def test_auto_routes_each_case_once(self):
        groups, cases = screen_map.registry()
        selected, plan = screen_map.select(groups, cases, names=groups)
        batches = auto.partition(selected, {"early": "one", "late": "two"})
        self.assertEqual(len(batches["early"]) + len(batches["late"]), len(selected))
        for key in ["calendar-ru", "tomorrow-en", "rd-focus-day-ru"]:
            self.assertIn(cases[key], batches["early"])
        for key in ["rd-budget-ru", "rd-focus-map-en", "rd-workbench-ru"]:
            self.assertIn(cases[key], batches["late"])
        early = auto.subset(plan, batches["early"])
        self.assertNotIn("budget", early["groups"])
        self.assertEqual(set(auto.partition(selected, {"late": "two"})), {"late"})

    def test_index_join_and_incomplete_batches(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "before").mkdir()
            path = root / "before/coverage.jsonl"
            lines = [dict(id="a", methods=[0, 1]), dict(id="b", methods=[1])]
            path.write_text("\n".join(map(json.dumps, lines)))
            methods = [dict(method="Private"), dict(method="Common")]
            data = coverage_map.collect(methods, [root], ["a", "b"], "stamp")
            self.assertEqual(data["methods"][0]["cases"], ["a"])
            self.assertEqual(data["methods"][1]["cases"], ["a", "b"])
            cache = root / "cache.json"
            auto.write_json(cache, data)
            self.assertEqual(coverage_map.read(cache, "stamp"), data)
            self.assertIsNone(coverage_map.read(cache, "different"))
            with patch.object(coverage_map.time, "time", return_value=data["created"] + 8 * 86400):
                self.assertIsNone(coverage_map.read(cache, "stamp"))
            for entries in [lines[:1], lines + lines, [dict(id="a", methods=[])], [dict(id="b", methods=[-1])]]:
                path.write_text("\n".join(map(json.dumps, entries)))
                with self.assertRaises(ValueError):
                    coverage_map.collect(methods, [root], ["a", "b"], "stamp")

    def test_diff_insertion_deletion_and_overloads(self):
        path = "src/Features/Now/NowPanel.cs"
        index = {"methods": [dict(method="NowPanel.Action", file=path, start=4, end=8, cases=["a"]),
                             dict(method="NowPanel.Action", file=path, start=10, end=20, cases=["b"])]}
        for hunk, keys in [("@@ -7,0 +8,2 @@", {"a"}), ("@@ -8,0 +9 @@", set()),
                           ("@@ -7,5 +7,0 @@", {"a", "b"}), ("@@ -11 +11 @@", {"b"})]:
            with patch.object(coverage_map, "git", return_value=hunk):
                self.assertEqual(set(coverage_map.for_hunks(coverage_map.changed_lines(".", "base", [path]), index)), keys)

    def test_index_adds_cases_without_losing_safety_rules(self):
        file = "src/Features/Goals/MaterialBudget.cs"
        args = SimpleNamespace(changed=True, quick=False, case=[], group=[], file=[], lang=None,
                               commit="base", repo=Path("."), opaque_hud=False)
        with patch.object(screen_map, "changed_files", return_value=[file]), \
                patch.object(coverage_map, "changed_lines", return_value={}), \
                patch.object(coverage_map, "for_hunks", return_value={"wine-en": ["Extra.Method"]}):
            chosen = capture.read_cases(args, {"methods": []})
        keys = {c["id"] for c in chosen}
        self.assertLessEqual({"rd-budget-ru", "rd-budget-ready-en", "wine-en"}, keys)
        self.assertEqual(args.selection["coverage"]["wine-en"], ["Extra.Method"])

    def test_audit_reports_misses_and_uncertainty(self):
        def row(key, repeat=True, failed=False):
            return dict(id=key, issues=["problem"] if failed else [], repeatable=repeat,
                        comparable=True, changed=True)
        audit = coverage_map.audit([row("known"), row("outside"), row("noise", False, True)], ["known"])
        self.assertEqual(audit["changed"], ["known", "outside"])
        self.assertEqual(audit["inconclusive"], ["noise"])
        self.assertEqual(audit["missed"], ["outside"])
        self.assertEqual(audit["unselectedIssues"], ["noise"])

    def test_watch_invalidation(self):
        basic = [dict(screen="calendar")]
        def cold(path):
            return auto.restart([], [(path, 1, 10)], basic, basic)
        self.assertFalse(cold(Path("src/UI/OverlayWindow.cs")))
        for file in ("src/Host/KeeperLoader.cs", "Sources.props", "slot.info", "slot.dat"):
            self.assertTrue(cold(Path(file)))
        for file in ("CapturePlugin.cs", "WorldClock.cs", "NotebookCapture.cs", "Experiments.cs", "BackgroundPlayer.mm"):
            self.assertTrue(cold(screen_map.HERE / file))
        for case in (dict(phase="day"), dict(weekday=0), dict(location="yard")):
            self.assertTrue(auto.restart([], [], [case], basic))
            self.assertTrue(auto.restart([], [], basic, [case]))

    def test_clean_watch_waits_for_edits_without_starting_game(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            args = SimpleNamespace(watch=True, repo=root, cases=None, profiles={"late": root / "slot.dat"},
                                   before=None, changed=True, audit=False)
            with patch.object(capture, "load_index", return_value=None), \
                    patch.object(capture, "read_cases", return_value=[]), \
                    patch.object(capture, "session") as session, \
                    patch.object(auto.time, "sleep", side_effect=lambda _: (root / "stop").touch()):
                self.assertTrue(capture.monitor(args, root))
            session.assert_not_called()
            self.assertTrue((root / "index.html").is_file())

    def test_auto_refresh_schedule_and_build_failure_recovery(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            args = SimpleNamespace(watch=True, repo=root, cases=None, profiles={"late": root / "slot.dat"},
                                   before=None, after=None, game=root, temp=tmp, changed=True, audit=False,
                                   single=False, selection=None, mode="auto", lang=None, quick=False, audit_every=2)
            events = [("a",), ("b",), ("c",), ("d",)]
            with patch.object(auto, "events", return_value=events), \
                    patch.object(auto, "dashboard"), patch.object(capture, "describe"), \
                    patch.object(capture, "load_index", side_effect=[None, True, True, True]), \
                    patch.object(capture, "read_cases", return_value=[dict(id="a")]), \
                    patch.object(capture, "build_before", return_value=root / "baseline.dll"), \
                    patch.object(capture, "rebuild", side_effect=["ok", ValueError("bad edit"), "ok", "ok"]), \
                    patch.object(capture.Player, "capture", return_value=True) as launch, \
                    patch.object(capture, "finish_audit", return_value={"missed": []}) as audit:
                self.assertTrue(capture.monitor(args, root))
                self.assertEqual([call.args[-1] for call in launch.call_args_list], [True, False, True])
                self.assertEqual(audit.call_count, 2)

    def test_full_audit_replays_original_diff_and_publishes_index(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "before").mkdir()
            (root / "before/coverage.jsonl").write_text(json.dumps(dict(id="a", methods=[0])))
            row = dict(id="a", changed=True, comparable=True, repeatable=True, issues=[])
            auto.write_json(root / "results.json", dict(cases=[row]))
            file = "src/Panel.cs"
            args = SimpleNamespace(methods=[dict(file=file, method="Panel.Draw", start=10, end=20)],
                                   stamp="stamp", index_path=root / "index.json", predicted=[], static_cases=[],
                                   hunks={file: [(13, 1)]}, selection={"files": [file]}, profiles={}, commit="base")
            with patch.object(coverage_map, "fingerprint", return_value="stamp"):
                result = capture.finish_audit(args, root, [("late", root)], [row])
            self.assertEqual(result["missed"], ["a"])
            self.assertEqual(result["refreshed"]["missed"], [])
            self.assertEqual(result["coverage"]["a"], ["src/Panel.cs:10 → Panel.Draw"])
            self.assertEqual(coverage_map.read(args.index_path, "stamp")["scenarios"], ["a"])
            args.index_path = root / "invalid.json"
            with patch.object(coverage_map, "fingerprint", return_value="changed"), self.assertRaises(RuntimeError):
                capture.finish_audit(args, root, [("late", root)], [row])
            self.assertFalse(args.index_path.exists())

    def test_hot_reload_error_retries_once_on_fresh_copy(self):
        with tempfile.TemporaryDirectory() as tmp:
            from contextlib import nullcontext
            from unittest.mock import Mock
            root = Path(tmp)
            folder = root / "iteration-001"
            folder.mkdir()
            (folder / "capture-job.json").write_text("{}")
            player = capture.Player()
            proc = Mock()
            proc.poll.return_value = None
            player.active = proc, root, ()
            player.cached, player.cases, player.state = root, [{}], []
            args = SimpleNamespace(scenarios=[{}], single=False, watch=True, passed=True)
            with patch.object(capture, "make_job", return_value={}), \
                    patch.object(capture, "finish_batch", side_effect=RuntimeError("handoff failed")), \
                    patch.object(capture, "session", return_value=nullcontext((proc, root, ()))) as session:
                self.assertTrue(player.capture(args, folder, [], False))
                session.assert_called_once()
                self.assertEqual(player.cached, folder)
                self.assertTrue((root / "iteration-001-failed/capture-job.json").exists())
                player.close()


class CaptureSetupTests(unittest.TestCase):
    def test_planning_without_pillow_or_save(self):
        import os
        import subprocess
        import sys
        env = {k: v for k, v in os.environ.items() if not k.startswith("KEEPER_QA_")}
        env["PYTHONIOENCODING"] = "utf-8"
        for options in (["--help"], ["--list"], ["--group", "rd", "--plan", "--quick"]):
            result = subprocess.run([sys.executable, "-S", str(Path(capture.__file__)), *options],
                                    env=env, capture_output=True, encoding="utf-8")
            self.assertEqual(result.returncode, 0, result.stderr)
            if "--plan" in options:
                self.assertIn("rd-budget-ru", result.stdout)

    def test_plan_on_clean_checkout(self):
        import contextlib
        import io
        import sys
        with patch.object(screen_map, "changed_files", return_value=[]), \
                patch.object(screen_map, "revision", return_value="HEAD"), \
                patch.object(sys, "argv", ["capture.py", "--changed", "--plan"]), \
                contextlib.redirect_stdout(io.StringIO()) as output:
            capture.main()
        self.assertIn("--group rd --quick --plan", output.getvalue())

    def test_windows_short_checkout(self):
        import sys
        from pathlib import PureWindowsPath
        with patch.object(capture, "MAC", False), patch.object(screen_map, "REPO", PureWindowsPath("C:/repo")), \
                patch.object(sys, "argv", ["capture.py", "--list"]), patch.object(screen_map, "registry", return_value=({}, {})):
            capture.main()

    def test_recheck_uses_checkout_review_dir(self):
        import sys
        with patch.object(capture, "MAC", False), patch.object(sys, "argv", ["capture.py", "--recheck", "saved"]), \
                patch.object(capture, "recheck", return_value=True) as recheck:
            capture.main()
            self.assertEqual(recheck.call_args.args[1].parent, screen_map.REPO / "review")
