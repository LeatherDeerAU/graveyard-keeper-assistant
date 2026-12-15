import tempfile
from pathlib import Path
import unittest
from unittest.mock import patch

import keeper


class ManifestTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        patched = patch.object(keeper, "ROOT", self.root)
        patched.start()
        self.addCleanup(patched.stop)
        for folder in ("src", "tests", "translations"):
            (self.root / folder).mkdir()
        (self.root / "Sources.props").write_text(
            '<Project><KeeperTest Include="Pure"/><KeeperTest Include="Game">'
            '<NeedsRuntime>true</NeedsRuntime></KeeperTest></Project>')
        for name in ("Game", "Pure"):
            (self.root / "tests" / (name + ".cs")).touch()

    def test_requires_registration(self):
        self.assertEqual(["Pure"], keeper.manifest())
        (self.root / "src/New.cs").touch()
        with self.assertRaisesRegex(ValueError, "New.cs"):
            keeper.manifest()

    def test_regional_collision(self):
        for name in ("fr-CA", "fr_ca"):
            (self.root / "translations" / (name + ".json")).touch()
        with self.assertRaisesRegex(ValueError, "Duplicate language"):
            keeper.manifest()


class ReplayCommandTests(unittest.TestCase):
    def test_replay_does_not_run_existing_regressions(self):
        from types import SimpleNamespace
        import contextlib
        import io
        import json
        import zipfile
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "tests/fixtures").mkdir(parents=True)
            args = SimpleNamespace(archive=root / "report.zip", expect=[[6, 0, 0]], save_fixture="red")
            with zipfile.ZipFile(args.archive, "w") as archive:
                archive.writestr("report.json", '{"schema":1}')
                archive.writestr("budget.json", "[[1],[1,0,6,1,1,1,1],[2,1,2,0,0]]")
            with patch.object(keeper, "ROOT", root), patch.object(keeper, "build_suite", return_value="tests.dll"), \
                    patch.object(keeper.subprocess, "run") as run, contextlib.redirect_stdout(io.StringIO()):
                run.return_value = SimpleNamespace(returncode=0, stdout="[[6,2,2]]")
                with self.assertRaisesRegex(ValueError, "Line 1: expected .*got"):
                    keeper.replay(args)
                failed = json.loads((root / "tests/fixtures/budget-red.json").read_bytes())
                self.assertEqual(failed["expected"], args.expect)
                args.expect, args.save_fixture = [[6, 2, 2]], None
                keeper.replay(args)
                self.assertEqual(run.call_count, 2)
                for call in run.call_args_list:
                    self.assertEqual(call.args[0][-1], "--replay")
