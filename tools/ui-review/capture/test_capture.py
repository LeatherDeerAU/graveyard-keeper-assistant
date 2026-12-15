"""Run with python -m unittest discover -s tools/ui-review/capture."""
import json
from pathlib import Path
import sys
import tempfile
import unittest

from PIL import Image

from capture import sandbox
from report_text import set_language, template
from capture_report import check_focus_release, compare, report


class CaptureTests(unittest.TestCase):
    @unittest.skipUnless(sys.platform == "win32", "NTFS junctions require Windows")
    def test_junction_cleanup_on_failure(self):
        with tempfile.TemporaryDirectory() as temp:
            game = Path(temp)
            names = ("MonoBleedingEdge", "Graveyard Keeper_Data")
            for name in names:
                (game / name).mkdir()
                (game / name / "source").write_bytes(b"untouched")
            with self.assertRaisesRegex(RuntimeError, "aborted"):
                with sandbox(game) as root:
                    for name in names:
                        self.assertTrue((root / name).is_junction())
                        self.assertTrue((root / name).samefile(game / name))
                    raise RuntimeError("aborted")
            self.assertFalse(root.exists())
            for name in names:
                self.assertEqual((game / name / "source").read_bytes(), b"untouched")

    def test_single_pixel(self):
        left = Image.new("RGB", (4, 3))
        right = left.copy()
        self.assertEqual(compare(left, right), 0)
        right.putpixel((1, 2), (0, 0, 1))
        self.assertEqual(compare(left, right), 1)

    def test_release_requires_fresh_title_and_row_pixels(self):
        with tempfile.TemporaryDirectory() as temp:
            output = Path(temp)
            (output / "after").mkdir()
            props = dict(screen="recipes-catalog", language="ru", percent=100)
            focus = dict(props, experiment="focus", id="row")
            release = dict(props, experiment="focus-release", id="released")
            rows = {"row": dict(x=8, y=4, width=80, height=100)}
            source = Image.new("RGB", (110, 108))
            source.putpixel((0, 0), (255, 255, 255))  # Different scenery alone must not pass.
            source.save(output / "after/row.png")
            image = Image.new("RGB", (80, 100))

            def issues():
                return check_focus_release(output, [dict(focus, language="en", id="other"), focus],
                                           rows, release, image)

            self.assertEqual(len(issues()), 2)
            image.putpixel((4, 20), (1, 1, 1))
            self.assertEqual(len(issues()), 1)
            image.putpixel((4, 96), (255, 180, 34))
            self.assertFalse(issues())
            self.assertFalse(check_focus_release(output, [dict(focus, percent=150)], rows, release, image))

    def test_resized_black_windows(self):
        with tempfile.TemporaryDirectory() as temp:
            output = Path(temp)
            job = dict(width=16, height=12, passes=[],
                       cases=[dict(id="size", screen="calendar", percent=100, language="ru")])
            for name, x, width, height in (("before", 1, 8, 7), ("after", 2, 9, 5)):
                job["passes"].append(dict(name=name, revision=name, sha256=name))
                folder = output / name
                folder.mkdir()
                Image.new("RGB", (16, 12)).save(folder / "size.png")
                row = dict(id="size", sha256=name, elapsed=1, x=x, y=1, width=width, height=height)
                (folder / "frames.jsonl").write_text(json.dumps(row), encoding="utf-8")
            report(output, job)
            page = (output / "compare.html").read_text(encoding="utf-8")
            self.assertIn('<html lang="en">', page)
            self.assertIn('data-lang="ru"', page)
            self.assertIn("Calendar · RU", page)
            self.assertIn("Window resized: 8×7 → 9×5", page)
            self.assertIn("Changed only (1)", page)
            result = json.loads((output / "results.json").read_text())["cases"][0]
            self.assertTrue(result["moved"] and result["resized"])
            self.assertEqual(result["changedPixels"], 21)
            with Image.open(output / "diff/size.png") as diff:
                self.assertEqual(diff.size, (9, 7))
                self.assertEqual(diff.getpixel((8, 6))[3], 0)
                self.assertEqual(diff.getpixel((8, 0))[3], 255)
                self.assertEqual(diff.getpixel((0, 0))[3], 127)

            self.addCleanup(set_language, "en")
            set_language("ru")
            self.assertIn("Сравнение кадров", template("dashboard.html"))
            report(output, job)
            localized = json.loads((output / "results.json").read_text(encoding="utf-8"))
            page = (output / "compare.html").read_text(encoding="utf-8")
            self.assertIn('<html lang="ru">', page)
            self.assertIn("Календарь · RU", page)
            self.assertIn("Размер окна изменился: 8×7 → 9×5", page)
            self.assertIn("Только изменённые (1)", page)
            self.assertEqual(localized["cases"][0], result)
