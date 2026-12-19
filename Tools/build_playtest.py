#!/usr/bin/env python3
"""Build a committed game revision on a licensed Mac with both Unity editors installed.

Example (run in a current clone with origin/main fetched):
  python3 Tools/build_playtest.py --ref HEAD --output ~/Desktop/INSPECTOR-release

Creates verified ZIPs, reports, a gh release command and a main-branch Pages patch.
The output directory must be new. The source checkout and GitHub are never modified.
"""

import argparse
import difflib
import gzip
import hashlib
import json
import os
from pathlib import Path
import re
import shlex
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile


DESKTOP = "6000.3.9f1"
WEB = "6000.6.0f1"
SCENES = ["Assets/Scenes/GameStartScene.unity", "Assets/Scenes/GamePlayScene.unity"]
WORKFLOW = ".github/workflows/deploy-pages.yml"
REPOSITORY = "se0sangh0/inspector"
# The output folder WebGL determines the build file prefix used by the web template.
TARGETS = [
    ("macOS-Universal", DESKTOP, "StandaloneOSX", "OSXUniversal", "BuildMacRelease", "macOS/INSPECTOR.app"),
    ("Windows-x64", DESKTOP, "StandaloneWindows64", "Win64", "BuildWindowsRelease", "Windows/INSPECTOR.exe"),
    ("WebGL", WEB, "WebGL", "WebGL", "BuildWebRelease", "WebGL"),
]


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_git(repo, *args):
    return subprocess.check_output(["git", "-C", str(repo), *args], text=True).strip()


def snapshot(repo, commit, project):
    project.mkdir()
    with subprocess.Popen(["git", "-C", str(repo), "archive", commit,
                           "Assets", "Packages", "ProjectSettings"], stdout=subprocess.PIPE) as archive:
        try:
            subprocess.run(["tar", "-xf", "-", "-C", str(project)], stdin=archive.stdout, check=True)
        finally:
            archive.stdout.close()
        require(archive.wait() == 0, "Could not export the committed project.")
    version = (project / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()
    require("m_EditorVersion: " + DESKTOP in version, "Unexpected project editor version.")


def check_player(label, player, report_path):
    report = json.loads(report_path.read_text())
    _, version, target, _, _, _ = next(row for row in TARGETS if row[0] == label)
    expected = {"result": "Succeeded", "target": target, "unityVersion": version, "errors": 0,
                "development": False, "scenes": SCENES, "product": "INSPECTOR", "output": str(player)}
    for field, value in expected.items():
        require(report.get(field) == value, f"{label} report {field}: expected {value!r}, got {report.get(field)!r}")
    require(report.get("bytes", 0) > 0, f"{label} build report is empty.")
    if label == "macOS-Universal":
        binary = player / "Contents/MacOS/INSPECTOR"
        subprocess.run(["lipo", str(binary), "-verify_arch", "x86_64", "arm64"], check=True)
        subprocess.run(["codesign", "--verify", "--deep", "--strict", str(player)], check=True)
        return
    if label == "Windows-x64":
        for name in ("UnityPlayer.dll", "UnityCrashHandler64.exe"):
            require((player.parent / name).stat().st_size > 0, "Missing Windows component " + name)
        for name in ("INSPECTOR_Data", "MonoBleedingEdge", "D3D12"):
            require(any((player.parent / name).iterdir()), "Missing Windows component " + name)
        with player.open("rb") as binary:
            require(binary.read(2) == b"MZ", "Invalid Windows executable.")
            binary.seek(60)
            binary.seek(struct.unpack("<I", binary.read(4))[0])
            require(binary.read(6) == b"PE\0\0\x64\x86", "Expected a Windows x86-64 player.")
        return
    index = (player / "index.html").read_text()
    require((player / "StreamingAssets").is_dir(), "Missing WebGL StreamingAssets.")
    for suffix in ("loader.js", "framework.js.unityweb", "data.unityweb", "wasm.unityweb"):
        name = "WebGL." + suffix
        asset = player / "Build" / name
        require(asset.stat().st_size > 0 and name in index, "Web template or payload missing " + name)
    with gzip.open(player / "Build/WebGL.wasm.unityweb", "rb") as wasm:
        require(wasm.read(8) == b"\0asm\x01\0\0\0", "Invalid gzip WebAssembly player.")


def make_zip(label, player, output):
    package = output / ("INSPECTOR-" + label + ".zip")
    if label == "macOS-Universal":
        source, flags, member = player, ["--sequesterRsrc", "--keepParent"], "INSPECTOR.app/Contents/MacOS/INSPECTOR"
    elif label == "Windows-x64":
        source, flags, member = player.parent, ["--norsrc"], player.name
    else:
        source, flags, member = player, ["--norsrc"], "index.html"
    subprocess.run(["ditto", "-c", "-k", *flags, str(source), str(package)], check=True)
    with zipfile.ZipFile(package) as archive:
        require(archive.getinfo(member).file_size > 0, f"{package.name} has the wrong package layout.")
        corrupt = archive.testzip()
        require(corrupt is None, f"{package.name} CRC failed for {corrupt}.")
    digest = hashlib.sha256()
    with package.open("rb") as data:
        for block in iter(lambda: data.read(1024 * 1024), b""):
            digest.update(block)
    return package.name, digest.hexdigest()


def pages_patch(original, tag, digest):
    # Only replace the two pins consumed by the existing production workflow.
    tag_pattern = r"(gh release download )web-playtest-[\w.-]+( --repo \"\$GITHUB_REPOSITORY\" --pattern INSPECTOR-WebGL\.zip)"
    sha_pattern = r"(echo ')[0-9a-f]{64}(  INSPECTOR-WebGL\.zip' \| sha256sum --check)"
    updated, tags = re.subn(tag_pattern, lambda m: m[1] + tag + m[2], original)
    updated, hashes = re.subn(sha_pattern, lambda m: m[1] + digest + m[2], updated)
    require(tags == hashes == 1, "Expected the release download and SHA-256 pins in main's Pages workflow.")
    return "".join(difflib.unified_diff(original.splitlines(True), updated.splitlines(True),
                                        "a/" + WORKFLOW, "b/" + WORKFLOW))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--ref", required=True, help="Committed source branch or SHA")
    parser.add_argument("--output", required=True, type=Path, help="New local directory for logs and packages")
    parser.add_argument("--pages-ref", default="origin/main", help="Current main-branch ref for the workflow patch")
    parser.add_argument("--hub", type=Path, default=Path("/Applications/Unity/Hub/Editor"), help="Unity Hub editors directory")
    args = parser.parse_args()
    repo = Path(read_git(".", "rev-parse", "--show-toplevel"))
    commit = read_git(repo, "rev-parse", "--verify", "--end-of-options", args.ref + "^{commit}")
    pages_commit = read_git(repo, "rev-parse", "--verify", "--end-of-options", args.pages_ref + "^{commit}")
    workflow = subprocess.check_output(["git", "-C", str(repo), "show", pages_commit + ":" + WORKFLOW], text=True)
    tag = "web-playtest-" + commit[:12]
    pages_patch(workflow, tag, "0" * 64)
    for command in ("git", "tar", "ditto", "lipo", "codesign", "shasum"):
        require(shutil.which(command), "Missing command: " + command)
    editors = {v: args.hub.expanduser().resolve() / v / "Unity.app/Contents/MacOS/Unity" for v in (DESKTOP, WEB)}
    for editor in editors.values():
        require(editor.is_file() and os.access(editor, os.X_OK), f"Missing Unity executable: {editor}")
    destination = args.output.expanduser().resolve()
    destination.mkdir(parents=True, exist_ok=False)
    logs = destination / "logs"
    logs.mkdir()
    print(f"Source {commit}\nLogs {logs}", flush=True)
    with tempfile.TemporaryDirectory(prefix=".build-", dir=destination) as tmp:
        work = Path(tmp)
        packages = work / "verified"
        packages.mkdir()
        sums = {}
        for version in (DESKTOP, WEB):
            with tempfile.TemporaryDirectory(prefix="unity-", dir=work) as folder:
                project = Path(folder) / "project"
                snapshot(repo, commit, project)
                for label, build_version, _, build_target, method, relative in TARGETS:
                    if version != build_version:
                        continue
                    player = Path(folder) / "players" / relative
                    report = logs / (label + ".json")
                    log = logs / (label + ".log")
                    prefix = "INSPECTOR_WEB_BUILD_" if version == WEB else "INSPECTOR_BUILD_"
                    env = dict(os.environ, **{prefix + "PATH": str(player), prefix + "REPORT": str(report)})
                    print(f"Building {label} with {version} — {log}", flush=True)
                    subprocess.run([str(editors[version]), "-batchmode", "-nographics", "-accept-apiupdate",
                                    "-projectPath", str(project), "-buildTarget", build_target,
                                    "-executeMethod", "InspectorPlayerBuild." + method, "-logFile", str(log)],
                                   env=env, check=True)
                    check_player(label, player, report)
                    name, sums_value = make_zip(label, player, packages)
                    sums[name] = sums_value
        checksums = "".join(digest + "  " + name + "\n" for name, digest in sums.items())
        (packages / "SHA256SUMS").write_text(checksums)
        subprocess.run(["shasum", "-a", "256", "-c", "SHA256SUMS"], cwd=packages, check=True)
        (packages / "pages.patch").write_text(pages_patch(workflow, tag, sums["INSPECTOR-WebGL.zip"]))
        command = ["gh", "release", "create", tag, "--repo", REPOSITORY, "--target", commit, "--prerelease",
                   "--latest=false", "--title", f"INSPECTOR · {commit[:12]}", "--notes", f"Build {commit}",
                   *sums, "SHA256SUMS"]
        instructions = ("Build source " + commit + "\nPages baseline " + pages_commit
                        + "\n\nFrom the verified directory, verify the packages and publish a new prerelease:\n"
                        + "shasum -a 256 -c SHA256SUMS && " + " ".join(map(shlex.quote, command))
                        + "\n\nApply pages.patch to the current main workflow after publishing the release. "
                        + "Review the changes and merge into main to trigger deploy-pages.yml.\n")
        (packages / "release.txt").write_text(instructions)
        packages.rename(destination / "verified")
    print("Verified packages and release instructions: " + str(destination / "verified"))


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, struct.error, zipfile.BadZipFile, subprocess.CalledProcessError) as error:
        sys.exit("Build stopped: " + str(error))
