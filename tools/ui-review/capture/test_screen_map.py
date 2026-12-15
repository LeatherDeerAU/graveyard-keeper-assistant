"""Registry, documentation, Git selection and report navigation contracts."""
import json
from pathlib import Path
import subprocess
import tempfile
import unittest

from capture_report import TITLES, impact_html
from report_text import guide_path, set_language, tr
from screen_map import REPO, changed_files, registry, revision, select, source_path, translation_groups


class ScreenMapTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.groups, cls.cases = registry()

    def pick(self, **kwargs):
        return select(self.groups, self.cases, **kwargs)

    def test_map_references(self):
        def read(name):
            return (REPO / name).read_text(encoding="utf-8-sig")
        guide = read("docs/UI_GUIDE.md")
        flows = read("docs/USER_FLOWS.md") + read("docs/ru/USER_FLOWS.md")
        slides = {s["id"] for s in json.loads(read("tools/nexus-gallery/gallery.json"))["slides"]}
        mapped = {s for g in self.groups.values() for s in g["gallery"]}
        self.assertFalse(slides - mapped, f"Missing from screen-map.json: {sorted(slides - mapped)}")
        self.assertEqual(set(self.cases), {k for g in self.groups.values() for k in g["cases"]})
        for case in self.cases.values():
            self.assertIn(case["screen"], TITLES)
        for name, g in self.groups.items():
            with self.subTest(group=name):
                self.assertEqual(len(g["cases"]), len(set(g["cases"])))
                self.assertTrue(set(g.get("also", [])) <= self.groups.keys())
                for pattern in g["sources"]:
                    self.assertTrue(any(REPO.glob(pattern)), pattern)
                for heading in g["guide"]:
                    self.assertIn("### " + heading, guide.splitlines())
                for heading in g["flows"]:
                    self.assertIn("## " + heading, flows.splitlines())
                for image in g["screenshots"]:
                    self.assertTrue((REPO / image).is_file(), image)
                    self.assertIn(image.removeprefix("docs/"), flows)
                stale = set(g["gallery"]) - slides
                self.assertFalse(stale, f"Unknown Nexus slides in {name}: {sorted(stale)}")

    def test_report_labels_and_guide_links(self):
        cases, plan = self.pick(names=["rd"], quick=True)
        self.assertEqual(len(cases), 6)
        self.assertEqual({case["language"] for case in cases}, {"ru", "en"})
        markup = impact_html(dict(plan, repo=str(REPO)), REPO)
        self.assertIn("docs/USER_FLOWS.md", markup)
        self.assertNotRegex(markup, "[а-яА-Я]")
        self.addCleanup(set_language, "en")
        set_language("ru")
        self.assertIn("docs/ru/USER_FLOWS.md", impact_html(dict(plan, repo=str(REPO)), REPO))
        for field, page, prefix in [("guide", "UI_GUIDE.md", "### "), ("flows", "USER_FLOWS.md", "## ")]:
            lines = (REPO / guide_path(page)).read_text(encoding="utf-8").splitlines()
            for group in self.groups.values():
                for label in group[field]:
                    self.assertIn(prefix + tr(label), lines)
        labels = [g["title"] for g in self.groups.values()] + list(TITLES.values())
        for path in Path(__file__).parent.glob("cases-*.json"):
            labels.extend(case["title"] for case in json.loads(path.read_text(encoding="utf-8-sig")) if "title" in case)
        for label in labels:
            self.assertNotRegex(label, "[а-яА-Я]")
            self.assertNotEqual(label, tr(label), label)

    def test_focus_and_use_groups_are_visible_in_affected_screens(self):
        for source, stem in [("src/UI/NotebookLayout.cs", "rd-focus-pin"),
                             ("src/Features/Recipes/RecipesPanel.cs", "rd-inspect")]:
            cases, _ = self.pick(files=[source])
            self.assertLessEqual({stem + "-ru", stem + "-en"}, {c["id"] for c in cases})

    def test_sales_and_quests_union(self):
        cases, plan = self.pick(files=["src/Features/Recipes/ItemSalesPanel.cs", "src/Game/VendorQuoteReader.cs"],
                                names=["sales", "quests"])
        self.assertEqual(set(plan["groups"]), {"sales", "quests"})
        self.assertEqual(len(cases), len({c["id"] for c in cases}))
        sales = plan["groups"]["sales"]
        self.assertEqual(set(sales["cases"]), {"firewood-ru", "firewood-en", "wine-ru", "wine-en"})
        self.assertCountEqual(["wine", "prices"], sales["gallery"])
        self.assertIn("docs/product/screenshots/routes/buyers.webp", sales["screenshots"])

    def test_quick_preserves_explicit_ids_and_scales(self):
        cases, plan = self.pick(names=["sales", "quests"], ids=["firewood-ru"], quick=True)
        self.assertEqual({c["id"] for c in cases},
                         {"wine-en", "wine-ru", "quests-active-en", "quests-active-ru", "firewood-ru"})
        self.assertTrue(plan["quick"])
        cases, _ = self.pick(names=["smoke"], quick=True, language="en")
        self.assertEqual(len(cases), 16)

    def test_reverse_lookup_and_language(self):
        path = source_path(REPO, "NpcLocations.cs")
        cases, plan = self.pick(files=[path], language="en")
        self.assertIn("farmer-en", {c["id"] for c in cases})
        self.assertTrue(all(c["language"] == "en" for c in cases))
        cases, plan = self.pick(ids=["firewood-ru"])
        self.assertEqual([c["id"] for c in cases], ["firewood-ru"])
        self.assertEqual(list(plan["groups"]), ["sales"])
        for bad in (dict(ids=["typo"]), dict(names=["typo"])):
            with self.assertRaises(ValueError):
                self.pick(**bad)

    def test_shared_layout_and_fallback(self):
        cases, _ = self.pick(files=["src/UI/OverlayWindow.cs", "src/UI/NotebookTheme.cs"])
        diagnostics = [c for c in cases if c["id"].startswith("diagnostics-")]
        self.assertEqual({(c["language"], c["percent"], c["experiment"]) for c in diagnostics},
                         {(lang, scale, mode) for lang in ("ru", "en") for scale in (100, 150, 200)
                          for mode in ("scale", "report", "about")})
        cases = [c for c in cases if c not in diagnostics]
        self.assertEqual(len(cases), 32)
        self.assertEqual({(c["language"], c["percent"], c["screen"]) for c in cases},
                         {(lang, scale, screen) for lang in ("ru", "en") for scale in (100, 150, 176, 200)
                          for screen in ("calendar", "quests", "recipe-craft", "stock-items")})
        fallback, plan = self.pick(files=["src/Features/New.cs", "tests/ItemSalesTests.cs"])
        self.assertEqual(fallback, cases)
        self.assertEqual(plan["fallback"], ["src/Features/New.cs"])
        self.assertEqual(plan["ignored"], ["tests/ItemSalesTests.cs"])

    def test_same_weekday_advances_in_world_clock_order(self):
        cases = {}
        for phase in ("day", "evening", "morning", "night"):
            for lang in ("en", "ru"):
                key = f"{phase}-{lang}"
                cases[key] = dict(id=key, weekday=2, phase=phase, language=lang)
        groups = {"clock": {"cases": list(cases), "sources": []}}
        ordered, _ = select(groups, cases, names=["clock"])
        self.assertEqual([c["id"] for c in ordered],
                         ["night-ru", "night-en", "morning-ru", "morning-en",
                          "day-ru", "day-en", "evening-ru", "evening-en"])

    def test_impact_links_and_clock_order(self):
        cases, plan = self.pick(names=["visits", "night", "sales"])
        self.assertEqual([c.get("weekday", -1) for c in cases], sorted(c.get("weekday", -1) for c in cases))
        markup = impact_html(dict(plan, repo=str(REPO)), REPO)
        self.assertIn('href="#firewood-en"', markup)
        self.assertIn("buyers.webp", markup)
        self.assertNotIn("--group night", markup)

    def test_git_diff_and_translation_keys(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            def run(*args):
                subprocess.run(["git", "-c", "core.autocrlf=false", "-c", "user.name=QA",
                                "-c", "user.email=qa@localhost", *args], cwd=root, check=True)
            run("init", "-q")
            path = "src/Localization/InterfaceText.cs"
            src = root / path
            src.parent.mkdir(parents=True)
            src.write_text('Add("npc.status", "a", "a");\n')
            (root / "old.cs").write_text("staged")
            run("add", ".")
            run("commit", "-qm", "base")
            base = revision(root, "HEAD")
            run("mv", "old.cs", "renamed.cs")
            src.write_text('Add("npc.status", "a", "b");\n')
            (root / "new file.cs").write_text("new")
            files = changed_files(root, base)
            self.assertEqual(set(files), {"old.cs", "renamed.cs", path, "new file.cs"})
            overrides = translation_groups(root, base, files, self.groups)
            _, plan = self.pick(files=files, overrides=overrides)
            self.assertEqual(list(plan["groups"]), ["npc"])
            src.write_text('Add("npc.status", "a", "b");\nDoOtherWork();\n')
            self.assertEqual(translation_groups(root, base, files, self.groups), {})
