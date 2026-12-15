"""Check the first steps from the repository root without Steam or a browser."""
from html import unescape
import json
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


class OnboardingTests(unittest.TestCase):
    def test_bilingual_guides(self):
        docs = ROOT / "docs"
        en = {page.name for page in docs.glob("*.md")}
        ru = {page.name for page in (docs / "ru").glob("*.md")}
        self.assertTrue(en)
        self.assertEqual(ru, en, "Keep docs and docs/ru in sync")
        for name in sorted(ru):
            with self.subTest(page=name):
                original = (docs / name).read_text(encoding="utf-8")
                translation = (docs / "ru" / name).read_text(encoding="utf-8")
                self.assertIn(f"[Русский](ru/{name})", original)
                self.assertIn(f"[English](../{name})", translation)
                self.assertEqual(re.findall(r"^##+ ", original, re.M),
                                 re.findall(r"^##+ ", translation, re.M),
                                 "Check for missing sections in the translation")

    def test_english_entry_points(self):
        self.assertEqual([p.name for p in ROOT.glob("AGENTS*.md")], ["AGENTS.md"])
        self.assertIn("## Before editing", (ROOT / "AGENTS.md").read_text(encoding="utf-8"))
        for folder in ("", "translations", "tools/ui-review", "tools/dialogue", "tools/sales-audit", "tools/nexus-gallery"):
            for name in ("README.md", "README.ru.md"):
                text = (ROOT / folder / name).read_text(encoding="utf-8")
                switch = "[Русский](README.ru.md)" if name == "README.md" else "[English](README.md)"
                self.assertIn(switch, text, folder)

    def test_build_guide_covers_registered_suites(self):
        suites = [node.attrib["Include"] for node in ET.parse(ROOT / "Sources.props").iter("KeeperTest")]
        for path in ("docs/BUILD.md", "docs/ru/BUILD.md"):
            guide = (ROOT / path).read_text(encoding="utf-8")
            rows = re.findall(r"^\| `(\w+Tests)` \|", guide, re.M)
            self.assertCountEqual(suites, rows, f"Update the test map in {path}")

    def test_documentation_links(self):
        pages = list(ROOT.glob("*.md"))
        for directory in (".github", "docs", "tools", "translations"):
            pages.extend(p for p in (ROOT / directory).rglob("*.md") if "node_modules" not in p.parts)
        for path in pages:
            name = path.relative_to(ROOT)
            for link in re.findall(r"\]\(([^)]+)\)", path.read_text(encoding="utf-8")):
                if "://" in link:
                    continue
                target, _, anchor = link.split(' "', 1)[0].partition("#")
                dest = path.parent / target if target else path
                self.assertTrue(dest.exists(), f"{name}: broken link {link}")
                if anchor and dest.suffix == ".md":
                    headings = re.findall(r"^#+ (.+)$", dest.read_text(encoding="utf-8"), re.M)
                    slugs = {re.sub(r"[^\w -]", "", h.lower()).replace(" ", "-") for h in headings}
                    self.assertIn(anchor, slugs, f"{name}: missing heading for {link}")

    def test_atlas_matches_player_routes(self):
        for folder, page in (("docs", "index.html"), ("docs/ru", "index.ru.html")):
            with self.subTest(page=page):
                self.check_atlas(ROOT / folder, ROOT / "docs/product" / page)

    def check_atlas(self, folder, page):
        source = (folder / "USER_FLOWS.md").read_text(encoding="utf-8")
        atlas = page.read_text(encoding="utf-8")
        routes = re.split(r"^## ", source, flags=re.M)[1:]
        articles = re.findall(r"<h3>(.*?)</h3>(.*?)</article>", atlas, re.S)
        rebuild = "Rebuild the atlas with node docs/tooling/build.cjs"
        self.assertTrue(routes)
        self.assertEqual(len(routes), len(articles), rebuild)
        for route, (heading, body) in zip(routes, articles):
            title, _, steps = route.partition("\n")
            with self.subTest(route=title):
                self.assertEqual(title, unescape(heading), rebuild)
                images = re.findall(r"!\[[^\]]*\]\(([^)]+)\)", steps)
                originals = re.findall(r'<a href="([^"]+)" data-zoom>', body)
                self.assertEqual([(folder / path).resolve() for path in images],
                                 [(page.parent / unescape(path)).resolve() for path in originals], rebuild)

    def test_nexus_gallery_matches_both_readmes(self):
        manifest = json.loads((ROOT / "tools/nexus-gallery/gallery.json").read_text(encoding="utf-8"))
        ids = [row["id"] for row in manifest["slides"]]
        self.assertTrue(ids)
        self.assertEqual(len(set(ids)), len(ids))
        for lang, name, label in (("en", "README.md", "slides"), ("ru", "README.ru.md", "слайда")):
            with self.subTest(lang=lang):
                page = f"docs/nexus/{lang}/nexus-draft.html"
                preview = (ROOT / page).read_text(encoding="utf-8")
                self.assertEqual(ids, re.findall(r'<figure id="([^"]+)"', preview))
                self.assertEqual(len(ids), preview.count("data:image/jpeg;base64,"))
                text = (ROOT / name).read_text(encoding="utf-8")
                self.assertIn(f"]({page})", text)
                self.assertIn(f"{len(ids)} {label}", text)

    def test_nexus_upload_matches_source_and_packaged_instructions(self):
        for lang, source in (("ru", "description.bbcode.txt"), ("en", "description.en.bbcode.txt")):
            with self.subTest(lang=lang):
                page = ROOT / "docs/nexus" / lang
                text = (ROOT / "tools/nexus-gallery" / source).read_text(encoding="utf-8")
                self.assertEqual(text, (page / "description.bbcode.txt").read_text(encoding="utf-8"))
                preview = (page / "nexus-draft.html").read_text(encoding="utf-8")
                for content in (text, preview):
                    self.assertEqual(set(re.findall(r"START-HERE[\w-]*\.txt", content)), {"START-HERE.txt"})
