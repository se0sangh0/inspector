"""Build review thumbnails from the Unity controllers used by the active roster."""

import base64
import io
import json
import re
from pathlib import Path

from PIL import Image


def _guid_index(resources):
    assets = {}
    for meta in resources.rglob("*.meta"):
        asset = meta.with_suffix("")
        if asset.suffix.lower() not in {".anim", ".png", ".jpg", ".jpeg", ".tga", ".psd"}:
            continue
        with meta.open(encoding="utf-8") as stream:
            for line in stream:
                if line.startswith("guid: "):
                    assets[line.split()[1]] = asset
                    break
    return assets


def _controller_clips(controller, assets):
    content = controller.read_text(encoding="utf-8")
    default = re.search(r"^  m_DefaultState: \{fileID: (-?\d+)\}", content, re.M)
    if default is None:
        raise ValueError(f"Missing default animator state: {controller}")
    states = []
    for state in re.finditer(r"^--- !u!1102 &(-?\d+)\n(.*?)(?=^--- |\Z)", content, re.M | re.S):
        state_id, fields = state.groups()
        motion = re.search(r"^  m_Motion: \{fileID: 7400000, guid: ([a-f0-9]+),", fields, re.M)
        if motion is None or motion[1] not in assets:
            raise ValueError(f"Missing animation for state {state_id}: {controller}")
        clip = assets[motion[1]]
        states.append((state_id != default[1], clip))
    if not states or all(other_state for other_state, clip in states):
        raise ValueError(f"Unresolved default animator state: {controller}")
    return [clip for other_state, clip in sorted(states)]


def _sprite_keys(clip):
    content = clip.read_text(encoding="utf-8")
    # Unity stores each object curve's keyframes immediately before its attribute.
    for curve in re.findall(r"^    curve:\n(.*?)^    attribute: ([^\n]+)", content, re.M | re.S):
        keys, attribute = curve
        if attribute == "m_Sprite":
            frames = re.findall(r"^      value: \{fileID: (-?\d+), guid: ([a-f0-9]+),", keys, re.M)
            if frames:
                return frames
    raise ValueError(f"Missing sprite keyframes: {clip}")


def _thumbnail(sheet, sprite_id):
    meta = Path(f"{sheet}.meta").read_text(encoding="utf-8")
    for sprite in re.split(r"^    - serializedVersion: \d+\n", meta, flags=re.M)[1:]:
        if not re.search(rf"^      internalID: {sprite_id}$", sprite, re.M):
            continue
        rect = dict(re.findall(r"^        (x|y|width|height): (\d+)$", sprite, re.M))
        x, y, w, h = (int(rect[key]) for key in ("x", "y", "width", "height"))
        with Image.open(sheet) as image:
            # Unity's rect is measured from bottom left; PIL measures from top left.
            box = (x, image.height - y - h, x + w, image.height - y)
            if w <= 0 or h <= 0 or min(box) < 0 or box[2] > image.width or box[3] > image.height:
                raise ValueError(f"Invalid sprite rectangle {box}: {sheet}")
            thumbnail = image.crop(box).convert("RGBA")
        thumbnail.thumbnail((280, 280), Image.Resampling.NEAREST)
        buffer = io.BytesIO()
        thumbnail.save(buffer, format="PNG")
        return "data:image/png;base64," + base64.b64encode(buffer.getvalue()).decode("ascii")
    raise ValueError(f"Missing sprite rectangle for fileID {sprite_id}: {sheet}")


def _production_sources(repo, controller, runtime_files):
    art = repo / "art"
    wave_a = art / "production/graphics-remake/wave-a"
    actor = controller.stem
    slug = actor.lower()
    family = "character" if controller.parent.parent.name == "Fellows" else "enemy"
    sheets = wave_a / f"{family}-sheets" / slug
    eight_frame = wave_a / "animation-8f"
    # Only named sheets are included. Numbered frame exports and contact sheets
    # are derivatives and can also depict more than one character.
    paths = [
        *sorted((wave_a / f"{family}-anchors").glob(f"{actor}_*.png")),
        *sorted(sheets.glob(f"{actor}_*.png")),
        *sorted((sheets / "source").glob(f"{actor}_*.png")),
        *sorted(eight_frame.glob(f"*/raw/{slug}_*.png")),
        *sorted(eight_frame.glob(f"*/normalized_v*/{slug}_*.png")),
        *sorted(controller.parent.glob(f"{actor}*.png")),
    ]
    if actor == "Reaper":
        drafts = art / "review/2026-09-13-reaper-animation/production-drafts/reaper"
        paths.extend(sorted(drafts.glob("reaper_*.png")))
        paths.extend(sorted(drafts.glob("rgba_v*/reaper_idle_float_8f_*.png")))
        releases = art / "production/graphics-remake/wave-b/reaper"
        for entry in sorted(releases.glob("*/provenance.json")):
            provenance = json.loads(entry.read_text(encoding="utf-8"))
            for sheet in provenance["sources"]:
                paths.extend((repo / sheet["source"], entry.parent / sheet["file"]))
            paths.append(entry.parent / provenance["portrait"]["file"])
    return [p.relative_to(repo).as_posix() for p in dict.fromkeys(paths)
            if p not in runtime_files and p.is_file()]


def build_characters(repo: Path) -> list[dict]:
    resources = repo / "Assets" / "Resources"
    assets = _guid_index(resources)
    characters = []
    for filename, key, group in (("fellow", "fellows", "동료"), ("enemies", "enemies", "적")):
        definitions = json.loads((resources / "Data" / f"{filename}.json").read_text(encoding="utf-8"))
        for definition in definitions[key]:
            controller = (resources / definition["animatorPath"]).with_suffix(".controller")
            clips = _controller_clips(controller, assets)
            files = {}
            for clip in clips:
                frames = _sprite_keys(clip)
                files[clip] = None
                for sprite_id, sheet_guid in frames:
                    files[assets[sheet_guid]] = None
                if clip == clips[0]:
                    first_id, first_sheet = frames[0]
                    source = assets[first_sheet]
                    image = _thumbnail(source, first_id)

            portrait = ""
            sprite_path = definition.get("spritePath")
            if sprite_path:
                portrait_asset = next((p for p in assets.values() if p.with_suffix("") == resources / sprite_path), None)
                if portrait_asset is not None:
                    portrait = portrait_asset.relative_to(repo).as_posix()
                    note = "전투 시작용 정적 이미지가 별도로 연결되어 있습니다."
                else:
                    note = f"전투 애니메이션은 연결되어 있습니다. 정적 이미지 경로 {sprite_path}에 파일이 없습니다."
            elif group == "동료":
                note = "모집·편성 카드와 파티 목록에 대기 첫 프레임을 초상으로 표시합니다."
            else:
                note = "별도 정적 이미지를 지정하지 않았습니다."

            characters.append({
                "id": definition["id"],
                "name": definition.get("displayName") or definition.get("jobClass") or definition["id"],
                "group": group,
                "job": definition.get("jobClass", ""),
                "image": image,
                "source": source.relative_to(repo).as_posix(),
                "animatorPath": definition["animatorPath"],
                "spritePath": definition.get("spritePath", ""),
                "clips": [p.relative_to(repo).as_posix() for p in files],
                "portrait": portrait,
                "note": note,
                "production": _production_sources(repo, controller, files),
            })
    return characters
