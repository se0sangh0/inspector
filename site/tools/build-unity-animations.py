#!/usr/bin/env python3
"""Pack the additional Unity sheets for the web roster. Requires Pillow with WebP support."""

import argparse
import hashlib
import json
from pathlib import Path
import re
from tempfile import TemporaryDirectory

from PIL import Image

SITE = Path(__file__).resolve().parents[1]
MANIFEST = SITE / "animation-assets.json"
DESTINATION = SITE / "preview/assets/animations"
ATTACKER = "RemakeV1/Characters/Attacker"
CROW = "Animators/Enemies/Crow"
REAPER = "RemakeV1/Enemies/Reaper"
ATTACKER_CLIPS = "Animators/Fellows/Attacker"
REAPER_CLIPS = "Animators/Enemies/Reaper"

# The source sheets are normalized, four columns wide, in display order.
# The boss attack previews show the full artwork cycle. Unity's combat clips
# select specific poses and insert an idle pose at each end of the action.
MOTIONS = (
    ("attacker-idle", f"{ATTACKER}/Idle", f"{ATTACKER_CLIPS}/Idle", 512, 4),
    ("attacker-attack", f"{ATTACKER}/Attack", f"{ATTACKER_CLIPS}/Attack", 512, 4),
    ("crow-idle", f"{CROW}/Crow_Idle", f"{CROW}/Idle", 384, 4),
    ("reaper-idle", f"{REAPER}/Idle", f"{REAPER_CLIPS}/Idle", 512, 8),
    ("reaper-swing", f"{REAPER}/Swing", f"{REAPER_CLIPS}/Attack1", 512, 8),
    ("reaper-summon", f"{REAPER}/Summon", f"{REAPER_CLIPS}/Attack2", 512, 8),
    ("reaper-teleport", f"{REAPER}/Teleport", f"{REAPER_CLIPS}/Attack3", 512, 8),
    ("reaper-harvest", f"{REAPER}/Harvest", f"{REAPER_CLIPS}/Attack4", 512, 8),
    ("goblin-ranged", "RemakeV1/Enemies/Goblin/RangedAttack", "Animators/Enemies/Goblin/Attack2", 512, 4),
    ("raider-ranged", "RemakeV1/Enemies/Raider/RangedAttack", "Animators/Enemies/Raider/Attack2", 512, 4),
)


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def encode(source, target):
    source.save(target, "WEBP", lossless=True, method=6, exact=True)
    with Image.open(target) as decoded:
        if decoded.size != source.size or decoded.convert("RGBA").tobytes() != source.tobytes():
            raise ValueError(f"Lossless WebP verification failed for {target.name}")


def build_motion(root, staging, name, source_path, clip_path, frame_height, frame_count):
    resources = root / "Assets/Resources"
    source = (resources / source_path).with_suffix(".png")
    clip = (resources / clip_path).with_suffix(".anim")
    text = clip.read_text(encoding="utf-8")
    stop = re.search(r"^    m_StopTime: ([\d.]+)$", text, re.MULTILINE)
    if not stop or float(stop[1]) <= 0:
        raise ValueError(f"Missing Unity clip duration in {clip}")
    with Image.open(source) as image:
        sheet = image.convert("RGBA")
    columns = 4
    frame_width = sheet.width // columns
    rows = frame_count // columns
    if sheet.size != (columns * frame_width, rows * frame_height):
        raise ValueError(f"Unexpected grid dimensions in {source}")
    frame_hashes = set()
    for frame in range(frame_count):
        x, y = (frame % columns) * frame_width, (frame // columns) * frame_height
        cell = sheet.crop((x, y, x + frame_width, y + frame_height))
        # Negligible semi-transparent pixels can reach a cell edge in the source.
        # A visible silhouette on an edge may mean a neighboring frame leaks in.
        bounds = cell.getchannel("A").point(lambda a: 255 if a >= 16 else 0).getbbox()
        if not bounds or min(bounds[:2]) == 0 or bounds[2] == frame_width or bounds[3] == frame_height:
            raise ValueError(f"Empty or edge-touching silhouette in {source}, cell {frame}")
        digest = hashlib.sha256(cell.tobytes()).digest()
        if digest in frame_hashes:
            raise ValueError(f"Duplicate cell in {source}, cell {frame}")
        frame_hashes.add(digest)

    texture = staging / f"{name}.webp"
    poster = staging / f"{name}-poster.webp"
    encode(sheet, texture)
    encode(sheet.crop((0, 0, frame_width, frame_height)), poster)
    return {
        "id": f"{name.replace('-', '_')}_{frame_count}f",
        "source": source.relative_to(root).as_posix(),
        "source_sha256": sha256(source),
        "sheet": f"assets/animations/{texture.name}",
        "sheet_bytes": texture.stat().st_size,
        "sheet_sha256": sha256(texture),
        "poster": f"assets/animations/{poster.name}",
        "poster_bytes": poster.stat().st_size,
        "poster_sha256": sha256(poster),
        "rgba_pixels_identical": True,
        "frame_size": [frame_width, frame_height],
        "grid": [columns, rows],
        "frame_count": frame_count,
        "clip": clip.relative_to(root).as_posix(),
        "duration_ms": round(1000 * float(stop[1])),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-root", type=Path, default=SITE.parent,
                        help="A local checkout of feat/ten-floor-narration-ui with the Unity sources")
    root = parser.parse_args().unity_root.resolve()
    manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))
    DESTINATION.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=SITE) as directory:
        staging = Path(directory)
        records = [build_motion(root, staging, *motion) for motion in MOTIONS]
        updated = {item["sheet"] for item in records}
        manifest["items"] = [item for item in manifest["items"] if item["sheet"] not in updated] + records
        manifest["source_storage"] = (
            "Original normalized artwork is in art/production. The additional Unity sheets and "
            "playback durations come from the listed Assets/Resources PNGs and animation clips. "
            "The web previews show the full source-sheet cycles."
        )
        for derivative in sorted(staging.glob("*.webp")):
            derivative.replace(DESTINATION / derivative.name)
        new_manifest = staging / MANIFEST.name
        new_manifest.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        new_manifest.replace(MANIFEST)


if __name__ == "__main__":
    main()
