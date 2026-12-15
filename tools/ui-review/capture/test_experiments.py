"""Validation of isolated slot-25 scenarios. No game installation required."""
import unittest

from capture_cases import validate_state
from screen_map import registry, select


class ExperimentTests(unittest.TestCase):
    def test_registered_pairs(self):
        groups, cases = registry()
        chosen, _ = select(groups, cases, names=["rd"])
        pairs = {}
        for case in chosen:
            validate_state(case)
            pairs.setdefault(case["id"].rsplit("-", 1)[0], set()).add(case["language"])
        self.assertEqual(len(chosen), 2 * len(pairs))
        self.assertTrue(all(pair == {"ru", "en"} for pair in pairs.values()))
        self.assertEqual(len(pairs), 28)
        self.assertEqual(cases["rd-focus-narrow-ru"]["windowWidth"], 540)
        for stem, area in [("pack-tip", "tooltip"), ("launcher", "launcher")]:
            for lang in ("ru", "en"):
                case = cases[f"rd-{stem}-{lang}"]
                self.assertEqual(case["compare"], area)
                with self.assertRaises(ValueError):
                    validate_state(dict(case, hideWindow=False))
        quick, _ = select(groups, cases, files=["src/Game/NativeItemShortcut.cs"], quick=True)
        self.assertEqual({"rd-pack-ru", "rd-pack-en"}, {c["id"] for c in quick})

    def test_shortcut_budget_and_cursor_changes_select_experiment_cases(self):
        groups, cases = registry()
        all_rd, _ = select(groups, cases, names=["rd"])
        for source in ("src/Game/NativeItemShortcut.cs", "src/Features/Goals/MaterialBudget.cs", "src/UI/NotebookCursor.cs"):
            with self.subTest(source=source):
                chosen, plan = select(groups, cases, files=[source])
                self.assertFalse(plan["fallback"])
                self.assertEqual(len(plan["groups"]), 1)
                self.assertTrue({c["id"] for c in chosen} < {c["id"] for c in all_rd})

    def test_wrong_screen_and_unsupported_transition(self):
        base = dict(screen="calendar", experiment="pack")
        for changed in [dict(experiment="unknown"), dict(screen="native-map"),
                        dict(steps=[]), dict(experiment=123)]:
            with self.subTest(changed=changed), self.assertRaisesRegex(ValueError, "experiment"):
                validate_state(dict(base, **changed))

    def test_native_target_required(self):
        for name in ("workbench", "pack", "pack-sale", "retarget", "inspect"):
            screen = "native-chest" if name == "inspect" else "calendar"
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, "requires"):
                validate_state(dict(screen=screen, experiment=name))
