"""Exercise the local notebook mailbox without starting Unity."""

import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import capture_macos as mac
from notebook_operator import make_command, publish, read_frame, wait_for_frame


FRAME = "1234567890abcdef1234567890abcdef"
NEXT = "abcdef1234567890abcdef1234567890"


def visible(frame=FRAME):
    return {"protocol": 1, "frame": frame, "scroll": {"x": 1, "y": 1, "width": 50, "height": 50}, "controls": [
        {"id": 1, "kind": "button", "text": "Доставить"},
        {"id": 2, "kind": "text", "focused": True},
        {"id": 3, "kind": "text", "focused": False},
    ]}


class OperatorTests(unittest.TestCase):
    def test_requires_the_fresh_visible_control(self):
        args = SimpleNamespace(action="press", frame=FRAME, control=1)
        self.assertEqual(make_command(visible(), args), {"action": "press", "frame": FRAME, "control": 1})
        with self.assertRaisesRegex(ValueError, "stale"):
            make_command(visible(NEXT), args)
        for control in (0, 2, 4, 279):
            with self.subTest(control=control), self.assertRaisesRegex(ValueError, "visible button"):
                make_command(visible(), SimpleNamespace(action="press", frame=FRAME, control=control))

    def test_commands_type_only_into_a_visible_text_field(self):
        for value in ("железная руда", "4", "", "Элёк-5"):
            with self.subTest(value=value):
                args = SimpleNamespace(action="type", frame=FRAME, control=2, text=value)
                self.assertEqual(make_command(visible(), args)["text"], value)
        for value in ("a/b", "a\\b", "x\n", "red; $(command)", "A" * 101, "🙂", "¹"):
            with self.subTest(value=value), self.assertRaisesRegex(ValueError, "plain notebook text"):
                make_command(visible(), SimpleNamespace(action="type", frame=FRAME, control=2, text=value))

    def test_key_gestures_require_a_focused_visible_text_field(self):
        for key in ("enter", "esc", "tab"):
            with self.subTest(key=key):
                self.assertEqual(make_command(visible(), SimpleNamespace(action="key", frame=FRAME, control=2, key=key))["key"], key)
                with self.assertRaisesRegex(ValueError, "Focus"):
                    make_command(visible(), SimpleNamespace(action="key", frame=FRAME, control=3, key=key))
        with self.assertRaisesRegex(ValueError, "Unknown local"):
            make_command(visible(), SimpleNamespace(action="key", frame=FRAME, control=2, key="f9"))

    def test_only_one_complete_command_can_be_pending(self):
        with TemporaryDirectory() as root:
            folder = Path(root)
            first = {"action": "press", "frame": FRAME, "control": 1}
            publish(folder, first)
            with self.assertRaisesRegex(ValueError, "already pending"):
                publish(folder, {"action": "close", "frame": NEXT})
            self.assertEqual(json.loads((folder / "command.json").read_text()), first)
            self.assertEqual(sorted(path.name for path in folder.iterdir()), ["command.json"])

    def test_show_uses_the_generated_frame_path_and_reports_close(self):
        with TemporaryDirectory() as root:
            folder = Path(root) / "operator"
            frames = folder / "frames"
            frames.mkdir(parents=True)
            (frames / f"{FRAME}.png").touch()
            (folder / "latest.json").write_text(json.dumps(dict(visible(), image="../../foreign.png")))
            self.assertEqual(Path(read_frame(folder)["image"]), frames / f"{FRAME}.png")
            with self.assertRaisesRegex(ValueError, "No new notebook frame"):
                wait_for_frame(folder, after=FRAME, seconds=0)
            (folder / "closed.json").write_text('{"closed": true, "reason": "operator-closed"}')
            self.assertTrue(wait_for_frame(folder, seconds=0)["closed"])

    def test_launch_adds_the_opt_in_and_disables_audio_under_the_existing_profile(self):
        with TemporaryDirectory() as temp, patch.object(mac.subprocess, "Popen") as start:
            root = Path(temp) / "sandbox"
            root.mkdir()
            env = dict(KEEPER_CAPTURE_JOB=str(root / "capture-job.json"), KEEPER_CAPTURE_WATCH="0",
                       KEEPER_CAPTURE_OPERATOR="1")
            mac.launch(SimpleNamespace(width=1920, height=1200), root, Path(temp), env)
            command = start.call_args.args[0]
            self.assertEqual(command[0], "/usr/bin/sandbox-exec")
            self.assertIn(mac.PROFILE, command)
            self.assertIn("-noaudio", command)
            self.assertIn("KEEPER_CAPTURE_OPERATOR=1", command)
            self.assertIn("KEEPER_CAPTURE_FAST_WAIT=0", command)

    def test_operator_slot_must_not_resolve_into_personal_saves(self):
        with TemporaryDirectory() as temp, patch.object(mac.Path, "home", return_value=Path(temp)):
            support = Path(temp) / "Library/Application Support"
            _, legacy, _ = mac.personal_saves(support)
            legacy.mkdir(parents=True)
            copy = Path(temp) / "copy.dat"
            protected = legacy / "9.info"
            protected.touch()
            self.assertTrue(mac.is_copied_slot(copy))
            copy.with_suffix(".info").symlink_to(protected)
            self.assertFalse(mac.is_copied_slot(copy))
            self.assertFalse(mac.is_copied_slot(legacy / "9.dat"))
