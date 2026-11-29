"""Build the offline review list from Unity's narration catalog and reviewed scripts."""

import json
import re
import wave
from pathlib import Path


SCRIPT_REVIEW = Path("docs/handoff/게임_TTS_대본_검토현황.md")

GROUPS = {
    "opening": "오프닝",
    "combat": "전투 안내",
    "route": "이동 경로",
    "observation": "전투 후 관찰",
    "clue": "현장 단서",
    "fixed": "진행 안내 및 결과",
}

PLAYBACK_NOTES = {
    "fixed_cad1170358": "경로 기록이 갱신될 때 잠깐 표시되는 문구로, 게임에서 자동 재생하지 않습니다.",
    "observation_OBS_FOREST_BARRICADE": (
        "이전 목책 관찰 문안입니다. 현재 5층 R03-C 단서 화면은 전투 여부에 관계없이 "
        "clue_8161e70503을 재생합니다."
    ),
}


def _approved_scripts(review_file):
    if not review_file.exists():
        return {}
    sections = re.split(r"^### ([\w-]+)[ \t]*$", review_file.read_text(encoding="utf-8"), flags=re.M)
    scripts = {}
    for clip_id, section in zip(sections[1::2], sections[2::2]):
        # The first text block is the approved reading. Later blocks quote screen copy.
        reading = section.partition("<details>")[0]
        block = re.search(r"^```text\n(.*?)^```[ \t]*$", reading, flags=re.M | re.S)
        if "문단 검토 완료" in reading and block:
            scripts[clip_id] = block.group(1).rstrip("\n")
    return scripts


def _group(clip_id):
    if clip_id.startswith("evt_"):
        if "_result_" in clip_id:
            return "사건 결과"
        if "_choice_" in clip_id:
            return "사건 선택지"
        return "사건 도입"
    return GROUPS.get(clip_id.split("_", 1)[0], "기타 내레이션")


def build_narration(repo: Path) -> list[dict]:
    resources = repo / "Assets/Resources"
    catalog_file = resources / "Audio/Narration/Catalog.json"
    entries = json.loads(catalog_file.read_text(encoding="utf-8"))["entries"]
    scripts = _approved_scripts(repo / SCRIPT_REVIEW)
    rows = []
    for entry in entries:
        clip_id = entry["id"]
        resource = entry.get("koResource")
        audio = ""
        seconds = 0.0
        notes = []
        if resource:
            audio_file = (resources / resource).with_suffix(".wav")
            if audio_file.is_file():
                with wave.open(str(audio_file), "rb") as clip:
                    seconds = round(clip.getnframes() / clip.getframerate(), 3)
                audio = audio_file.relative_to(repo).as_posix()
            else:
                notes.append("카탈로그에 연결된 한국어 WAV 파일이 없습니다.")
        else:
            notes.append("한국어 음성이 등록되지 않았습니다.")

        if clip_id in PLAYBACK_NOTES:
            notes.append(PLAYBACK_NOTES[clip_id])
        script = scripts.get(clip_id, "")
        if not script:
            notes.append("검토 기록에서 승인된 낭독 대본을 확인할 수 없습니다.")

        rows.append({
            "id": clip_id,
            "group": _group(clip_id),
            "text": entry["sourceKo"],
            "script": script,
            "audio": audio,
            "seconds": seconds,
            "aliases": entry.get("aliases", []),
            "note": " ".join(notes),
        })
    return rows
