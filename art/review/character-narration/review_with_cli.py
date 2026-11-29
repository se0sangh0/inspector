"""Review catalog metadata with the supplied OpenAI Credit CLI. Requires Python 3 + Pillow."""

import argparse
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

from characters import build_characters
from narration import build_narration


REPO = Path(__file__).resolve().parents[3]
DEFAULT_OUTPUT = REPO / "_workspace/character-narration-reviews"
FIELDS = {
    "characters": ("id", "name", "group", "animatorPath", "spritePath", "source", "clips", "portrait", "note"),
    "narration": ("id", "group", "text", "script", "audio", "seconds", "aliases", "note"),
}
TASKS = {
    "characters": (
        "각 캐릭터의 대기 시트, 애니메이션, 정적 이미지 연결을 검토하세요. "
        "동료는 별도 초상화가 없어도 대기 첫 프레임을 사용합니다. 적의 별도 정적 이미지는 "
        "단일 Sprite를 로드합니다. 연결 누락이 확인되면 replacement에 바로 사용할 새 연결 명세를 "
        "작성하세요. 확인된 원본 경로, 추출할 프레임, 적용할 캐릭터와 대상 필드를 명시하고 "
        "새로 만들 리소스와 실제 존재하는 리소스를 구분하세요."
    ),
    "narration": (
        "화면 원문과 기존 한국어 낭독 대본을 비교하세요. 의미 누락·오역·잘못된 조작 안내나 "
        "명백한 낭독 오류가 있으면 replacement에 이를 바로잡은 낭독 대본 전문을 새로 쓰세요. "
        "게임 용어, 수치, 선택 결과와 서술 시점을 보존하세요. 의도적인 무음 및 보관 문구와 "
        "뜻을 보존하는 구어체는 유지하세요."
    ),
}


def batches(characters, narration):
    yield "characters", sorted(characters, key=lambda row: row["id"])
    groups = defaultdict(list)
    for row in sorted(narration, key=lambda row: (row["group"], row["id"])):
        groups[row["group"]].append(row)
    for group_rows in groups.values():
        for start in range(0, len(group_rows), 6):
            yield "narration", group_rows[start:start + 6]


def selected_batches(selected_id):
    narration = build_narration(REPO)
    if selected_id:
        for row in narration:
            if row["id"] == selected_id:
                yield "narration", [row]
                return
    characters = build_characters(REPO)
    if selected_id:
        for row in characters:
            if row["id"] == selected_id:
                yield "characters", [row]
                return
        raise ValueError(f"목록에 없는 ID입니다: {selected_id}")
    yield from batches(characters, narration)


def prompt_for(kind, rows):
    data = [{key: row[key] for key in FIELDS[kind]} for row in rows]
    return (
        f"괴이탐사국 게임 리소스 편집 검토입니다. {TASKS[kind]}\n"
        "입력은 목록과 대본입니다. 이미지 화질, 음성 발음, 실제 게임 재생은 평가할 수 없습니다. "
        "화면과 낭독의 줄바꿈·구어체 차이는 의미를 보존하면 허용합니다. "
        '각 ID를 키로 {"action":"keep 또는 revise","reason":"한국어 근거","replacement":"생성한 결과"} '
        '형식의 객체를 반환하세요. keep의 replacement는 빈 문자열입니다. revise에는 수정 지시가 아닌 '
        '완성된 대본 또는 연결 명세를 넣으세요. 입력 ID를 모두 담은 JSON 객체 하나만 출력하세요.\n'
        + json.dumps(data, ensure_ascii=False, sort_keys=True)
    )


def complete_review(reply, ids):
    if not isinstance(reply, dict) or set(reply) != set(ids):
        return False
    for item in reply.values():
        if not isinstance(item, dict) or set(item) != {"action", "reason", "replacement"}:
            return False
        if not isinstance(item["reason"], str) or not item["reason"].strip():
            return False
        replacement = item["replacement"]
        if not isinstance(replacement, str) or item["action"] not in ("keep", "revise"):
            return False
        if (item["action"] == "revise") != bool(replacement.strip()):
            return False
    return True


def digest_for(prompt):
    return hashlib.sha256(prompt.encode("utf-8")).hexdigest()


def cached_reviews(output, kind, digest, ids):
    path = output / f"{kind}-{digest}.json"
    try:
        saved = json.loads(path.read_text(encoding="utf-8"))
    except (FileNotFoundError, UnicodeDecodeError, json.JSONDecodeError):
        return {}
    if (isinstance(saved, dict) and saved.get("kind") == kind and saved.get("ids") == ids
            and saved.get("prompt_sha256") == digest and complete_review(saved.get("reviews"), ids)):
        return saved["reviews"]
    return {}


def gallery_reviews(output, characters, narration):
    reviews = {}
    if not output.is_dir():
        return reviews
    for kind, rows in batches(characters, narration):
        digest = digest_for(prompt_for(kind, rows))
        reviews.update(cached_reviews(output, kind, digest, [row["id"] for row in rows]))
        if len(rows) > 1:
            # Prefer the individually requested review when both exact inputs were reviewed.
            for row in rows:
                digest = digest_for(prompt_for(kind, [row]))
                reviews.update(cached_reviews(output, kind, digest, [row["id"]]))
    return reviews


def review_batch(cli, output, kind, rows):
    # The supplied shell launcher and its keychain are macOS-specific. The gallery
    # reader only needs the portable receipt handling above.
    import fcntl

    ids = [row["id"] for row in rows]
    prompt = prompt_for(kind, rows)
    digest = digest_for(prompt)
    path = output / f"{kind}-{digest}.json"
    with (output / ".review.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        if cached_reviews(output, kind, digest, ids):
            print("기존 검토 사용", path.name, flush=True)
            return

        print("검토 요청", ", ".join(ids), flush=True)
        result = subprocess.run([str(cli)], input=prompt, capture_output=True, text=True, encoding="utf-8")
        if result.stderr:
            print(result.stderr.strip(), file=sys.stderr, flush=True)
        if result.returncode or "답변을 일부만 반환" in result.stderr or "incomplete" in result.stderr.lower():
            raise ValueError("호출이 실패했거나 답변이 중단되어 이 묶음을 저장하지 않았습니다.")
        raw = result.stdout.strip()
        if raw.startswith("```json\n") and raw.endswith("\n```"):
            raw = raw[len("```json\n"):-len("\n```")]
        reply = json.loads(raw)
        if not complete_review(reply, ids):
            raise ValueError("응답에서 모든 ID의 검토문을 확인할 수 없어 이 묶음을 저장하지 않았습니다.")

        record = {"kind": kind, "ids": ids, "prompt_sha256": digest, "reviews": reply}
        with tempfile.NamedTemporaryFile("w", encoding="utf-8", dir=output, delete=False) as temp:
            json.dump(record, temp, ensure_ascii=False, indent=2)
            temp.write("\n")
        Path(temp.name).replace(path)
        print("검토 저장", path, flush=True)


def main():
    parser = argparse.ArgumentParser(description="괴이탐사국 캐릭터·내레이션 목록의 텍스트 검토")
    parser.add_argument("cli", type=Path, help="기존 OpenAI-Credit.command 경로")
    parser.add_argument("--id", help="이 리소스 ID 하나만 검토")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT, help="성공한 검토를 저장할 폴더")
    args = parser.parse_args()
    cli = args.cli.expanduser().resolve()
    if not cli.is_file():
        parser.error(f"CLI 파일을 찾을 수 없습니다: {cli}")
    output = args.output.expanduser().resolve()
    output.mkdir(parents=True, exist_ok=True)
    completed = False
    try:
        for kind, rows in selected_batches(args.id):
            review_batch(cli, output, kind, rows)
            completed = True
    except (ValueError, OSError) as exc:
        parser.exit(1, f"{exc}\n")
    finally:
        if completed and output == DEFAULT_OUTPUT.resolve():
            build = Path(__file__).with_name("build.py")
            result = subprocess.run([sys.executable, "-B", str(build)])
            if result.returncode:
                parser.exit(1, "검토 결과를 저장했으나 열람표 갱신에 실패했습니다.\n")


if __name__ == "__main__":
    main()
