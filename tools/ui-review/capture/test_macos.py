"""Isolation and launch checks without a game installation or WindowServer."""
from pathlib import Path
import plistlib
import shutil
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import capture
import capture_macos as mac


class MacCaptureTests(unittest.TestCase):
    def test_isolated_copy_and_cleanup_on_failure(self):
        def build(command, check):
            if command[0] == "/bin/cp":
                shutil.copytree(*command[-2:])
            else:
                self.assertEqual(command[0], "clang++")
                Path(command[-1]).touch()

        with tempfile.TemporaryDirectory() as temp, patch.object(mac.subprocess, "run", build):
            game = Path(temp) / "game"
            contents = game / mac.APP / "Contents"
            (contents / "MacOS").mkdir(parents=True)
            (game / "libdoorstop.dylib").touch()
            original = plistlib.dumps({"CFBundleExecutable": "Original"})
            (contents / "Info.plist").write_bytes(original)
            with self.assertRaisesRegex(RuntimeError, "test failure"):
                with mac.sandbox(game, temp) as root:
                    info = plistlib.loads((root / mac.APP / "Contents/Info.plist").read_bytes())
                    self.assertTrue(info["LSBackgroundOnly"])
                    self.assertEqual(info["CFBundleExecutable"], "KeeperQA")
                    self.assertEqual(info["CFBundleIdentifier"], "local.keeper.capture")
                    raise RuntimeError("test failure")
            self.assertFalse(root.exists())
            self.assertEqual((contents / "Info.plist").read_bytes(), original)
            self.assertFalse((contents / "MacOS/KeeperQA").exists())

    def test_private_home_and_no_inherited_steam_environment(self):
        with tempfile.TemporaryDirectory() as temp, patch.object(mac.subprocess, "Popen") as start:
            root = Path(temp) / "QA copy"
            root.mkdir()
            env = dict(KEEPER_CAPTURE_JOB=str(root / "capture-job.json"), KEEPER_CAPTURE_WATCH="1",
                       SteamAppId="599140")
            mac.launch(SimpleNamespace(width=1920, height=1200), root, Path(temp), env)
            command = start.call_args.args[0]
            self.assertEqual(command[0], "/usr/bin/sandbox-exec")
            self.assertIn(mac.PROFILE, command)
            self.assertIn('(deny mach-lookup (global-name "com.apple.audio.coreaudiod")', mac.PROFILE)
            self.assertIn('(global-name "com.apple.audio.audiohald")', mac.PROFILE)
            self.assertIn(root / mac.APP / "Contents/MacOS/KeeperQA", command)
            self.assertIn("HOME=" + str(root / "home"), command)
            self.assertIn("CFFIXED_USER_HOME=" + str(root / "home"), command)
            self.assertIn("KEEPER_CAPTURE_FAST_WAIT=0", command)
            self.assertNotIn("SteamAppId=599140", command)
            self.assertNotIn("SteamAppId", start.call_args.kwargs["env"])
            self.assertEqual(start.call_args.kwargs["cwd"], root)

    def test_slot_copy_uses_both_files_and_builds_private_loader(self):
        with tempfile.TemporaryDirectory() as temp, patch.object(capture, "MAC", True), \
                patch.object(mac, "prepare_loader") as loader, patch.object(capture, "compile_dll"):
            game = Path(temp)
            (game / "BepInEx/core").mkdir(parents=True)
            root = game / "sandbox"
            for ext in (".dat", ".info"):
                (game / ("2" + ext)).write_text(ext)
            args = SimpleNamespace(game=game, repo=game, save=game / "2.dat", export=True)
            data, references, _ = capture.prepare(args, root)
            self.assertIn("UnityEngine.AudioModule.dll", {ref.name for ref in references})
            loader.assert_called_once()
            self.assertEqual(data, root / "BepInEx/KeeperAssistant")
            for ext in (".dat", ".info"):
                copy = root / "fixture" / ("25" + ext)
                self.assertEqual(copy.read_text(), ext)
                copy.write_text("changed")
                self.assertEqual((game / ("2" + ext)).read_text(), ext)
