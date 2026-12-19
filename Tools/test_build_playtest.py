"""Release checks without Unity or GitHub. Run with python3 Tools/test_build_playtest.py."""
import hashlib
import json
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch
import zipfile

if __package__:
    from . import build_playtest as build
else:
    import build_playtest as build


TAG = "web-playtest-0123456789ab"
DIGEST = "f" * 64


def workflow(name):
    return (f'  gh release download web-playtest-2026-11-28 --repo "$GITHUB_REPOSITORY" --pattern {name}\n'
            f"  echo '{'a' * 64}  {name}' | sha256sum --check\n"
            f'  unzip -q {name} -d "$GITHUB_WORKSPACE/site/preview/play"\n')


class ReleaseTests(unittest.TestCase):
    def test_pages_upgrades_both_archive_formats(self):
        for name in ("INSPECTOR-WebGL.zip", "INSPECTOR-WebGL-aad354bc9bf5.zip"):
            with self.subTest(name=name):
                diff = build.pages_patch(workflow(name), TAG, DIGEST)
                package = build.package_name("WebGL", TAG)
                self.assertEqual(package, "INSPECTOR-WebGL-0123456789ab.zip")
                self.assertEqual(diff.count(package), 3)
                self.assertIn("gh release download " + TAG, diff)
                self.assertIn(DIGEST + "  " + package, diff)

    def test_pages_rejects_partial_inconsistent_or_duplicate_steps(self):
        pins = workflow("INSPECTOR-WebGL.zip")
        for invalid in (pins.split("unzip")[0], pins.replace("WebGL", "WebGL-aad354bc9bf5", 1), pins * 2):
            with self.assertRaises(ValueError):
                build.pages_patch(invalid, TAG, DIGEST)
        with self.assertRaises(ValueError):
            build.pages_patch(pins, TAG, DIGEST[:-1])

    def test_only_web_snapshot_gets_the_web_editor_and_packages(self):
        with tempfile.TemporaryDirectory() as folder:
            project = Path(folder)
            desktop = {}
            for rel in build.WEB_FILES:
                path = project / rel
                path.parent.mkdir(exist_ok=True)
                path.write_text("m_EditorVersion: " + build.DESKTOP if rel.endswith(".txt") else "{}")
                desktop[rel] = path.read_bytes()
            build.configure_editor(project, build.DESKTOP)
            self.assertEqual({rel: (project / rel).read_bytes() for rel in desktop}, desktop)
            build.configure_editor(project, build.WEB)
            for rel in desktop:
                self.assertEqual((project / rel).read_bytes(), (build.WEB_SETTINGS / rel).read_bytes())
            lock = json.loads((project / "Packages/packages-lock.json").read_text())
            for package in lock["dependencies"].values():
                self.assertIn(package["source"], ("builtin", "registry"))
                if package["source"] == "registry":
                    self.assertEqual(package["url"], "https://packages.unity.com")

    def test_mac_requires_universal_binary_before_verifying_signature(self):
        with tempfile.TemporaryDirectory() as folder:
            player = Path(folder) / "INSPECTOR.app"
            report = Path(folder) / "report.json"
            report.write_text(json.dumps(dict(result="Succeeded", target="StandaloneOSX", unityVersion=build.DESKTOP,
                                              errors=0, development=False, scenes=build.SCENES, product="INSPECTOR",
                                              output=str(player), bytes=1)))
            with patch.object(build.subprocess, "check_output") as lipo, patch.object(build.subprocess, "run") as sign:
                lipo.return_value = "arm64\n"
                with self.assertRaisesRegex(ValueError, "architectures"):
                    build.check_player("macOS-Universal", player, report)
                sign.assert_not_called()
                lipo.return_value = "arm64 x86_64\n"
                build.check_player("macOS-Universal", player, report)
                lipo.assert_called_with(["lipo", "-archs", str(player / "Contents/MacOS/INSPECTOR")], text=True)
                sign.assert_called_once_with(["codesign", "--verify", "--deep", "--strict", str(player)], check=True)

    def test_windows_package_excludes_debug_files_and_local_report(self):
        def fake_ditto(args, check):
            shutil.make_archive(args[-1][:-4], "zip", args[-2])

        with tempfile.TemporaryDirectory() as folder:
            output = Path(folder)
            player = output / "Windows" / "INSPECTOR.exe"
            debug = player.parent / "INSPECTOR_BurstDebugInformation_DoNotShip"
            debug.mkdir(parents=True)
            for file in (player, debug / "symbols", player.parent / "build-report.json"):
                file.write_bytes(b"fixture")
            with patch.object(build.subprocess, "run", fake_ditto):
                name, digest = build.make_zip("Windows-x64", player, output, TAG)
            self.assertEqual(name, "INSPECTOR-Windows-x64-0123456789ab.zip")
            self.assertEqual(digest, hashlib.sha256((output / name).read_bytes()).hexdigest())
            with zipfile.ZipFile(output / name) as archive:
                self.assertEqual(archive.namelist(), ["INSPECTOR.exe"])


if __name__ == "__main__":
    unittest.main()
