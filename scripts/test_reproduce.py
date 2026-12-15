import json
from pathlib import Path
import tempfile
import unittest
import warnings
import zipfile
import reproduce


class ReplayTests(unittest.TestCase):
    def test_strict_archive(self):
        with tempfile.TemporaryDirectory() as tmp:
            archive = Path(tmp) / "report.zip"
            for name, payload in [("../budget.json", "[]"), ("budget.json", "[[2],[1]]"),
                                  ("budget.json", "[[1],[99999999999]]"), ("budget.json", "[" * 5000),
                                  ("budget.json", "0" * 66000), ("budget.json", '[["name"]]'),
                                  ("report.json", "{}"), ("save.dat", "secret")]:
                with self.subTest(name=name, length=len(payload)), warnings.catch_warnings():
                    warnings.simplefilter("ignore", UserWarning)
                    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as z:
                        z.writestr("report.json", '{"schema":1}')
                        z.writestr(name, payload)
                    with self.assertRaises(ValueError):
                        reproduce.inputs(archive)
            self.assertFalse((Path(tmp) / "budget.json").exists())

    def test_bad_schema_and_graph(self):
        valid = "[[1],[1,0,6,1,1,1,1]]"
        with tempfile.TemporaryDirectory() as tmp:
            archive = Path(tmp) / "report.zip"
            for meta, rows in [('{"schema":2}', valid), ('{"schema":true}', valid),
                               ('{"schema":1,"schema":1}', valid),
                               ('{"schema":1}', "[[1],[2,1,5,1,1]]"),
                               ('{"schema":1}', "[[1],[1,0,1,1,1,1],[2,1,4,0,3]]"),
                               ('{"schema":1}', "[[1],[1,0,1,1,1,1],[1,0,1,1,1,2]]")]:
                with zipfile.ZipFile(archive, "w") as z:
                    z.writestr("report.json", meta)
                    z.writestr("budget.json", rows)
                with self.assertRaises(ValueError):
                    reproduce.inputs(archive)

    def test_fixture(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "tests/fixtures").mkdir(parents=True)
            zpath = root / "report.zip"
            with zipfile.ZipFile(zpath, "w") as z:
                z.writestr("report.json", '{"schema":1,"other":"private"}')
                z.writestr("budget.json", "[[1],[1,0,6,1,1,1,1]]")
            rows = reproduce.inputs(zpath)
            with self.assertRaises(ValueError):
                reproduce.save(root, "../escape", rows, [])
            reproduce.save(root, "first", rows, [[6, 0, 0]])
            data = json.loads((root / "tests/fixtures/budget-first.json").read_bytes())
            self.assertEqual(data, dict(inputs=rows, expected=[[6, 0, 0]]))
            with self.assertRaises(FileExistsError):
                reproduce.save(root, "first", rows, [])
