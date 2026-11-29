"""Rebuild the local gallery from the Unity assets. Run with Python 3 and Pillow."""

from collections import Counter
from html import escape
from pathlib import Path
import tempfile
from urllib.parse import quote

from characters import build_characters
from narration import build_narration
from review_with_cli import DEFAULT_OUTPUT, gallery_reviews


HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]


def link(path, label):
    href = "../../../" + quote(path)
    return f'<a href="{href}" title="{escape(path, quote=True)}">{escape(label)}</a>'


def file_list(paths):
    return "".join(f"<li>{link(path, Path(path).name)}</li>" for path in paths)


def review_note(feedback):
    if not feedback:
        return ""
    label = "API 검토 · 유지"
    replacement = ""
    if feedback["action"] == "revise":
        label = "API 검토 · 새 수정안"
        replacement = f'<blockquote style="white-space:pre-line">{escape(feedback["replacement"])}</blockquote>'
    return f'<details><summary>{label}</summary><p>{escape(feedback["reason"])}</p>{replacement}</details>'


def character_card(row, feedback=""):
    source = link(row["source"], "대기 시트")
    if row["portrait"]:
        source += " · " + link(row["portrait"], "별도 초상화")
    history = row.get("production", [])
    archive = ""
    if history:
        archive = (f'<details><summary>제작 원본·이전 자료 {len(history)}개</summary>'
                   f'<ul>{file_list(history)}</ul></details>')
    name = escape(row["name"])
    label = " · ".join(filter(None, [row["group"], row.get("job", "")]))
    return f"""
    <article class="card item" data-group="{escape(row['group'])}">
      <div class="specimen"><img src="{row['image']}" alt="{name}의 첫 대기 프레임"></div>
      <div class="card-body"><span class="kind">{escape(label)}</span>
      <h3>{name}</h3><code>{escape(row['id'])}</code>
      <p>{escape(row['note'])}</p><div class="sources">{source}</div>
      <details><summary>연결된 클립·시트 {len(row['clips'])}개</summary>
      <ul>{file_list(row['clips'])}</ul></details>{archive}{review_note(feedback)}</div>
    </article>"""


def narration_card(row, feedback=""):
    title = row["text"].splitlines()[0]
    different = row["script"] and row["text"] != row["script"]
    reading = ""
    if different:
        reading = (f'<div><dt>낭독 대본</dt><dd>{escape(row["script"])}</dd></div>')
    label = "화면 문구" if different or not row["script"] else "화면 문구 · 낭독 대본"
    player = ""
    source = ""
    if row["audio"]:
        source = " · " + link(row["audio"], "WAV 원본")
        audio_url = "../../../" + quote(row["audio"])
        player = (f'<audio controls preload="none" aria-label="{escape(title)} 나레이션" '
                  f'src="{audio_url}"></audio>')
    note = f'<p class="remark">{escape(row["note"])}</p>' if row["note"] else ""
    aliases = [value for value in row["aliases"] if value != row["id"]]
    shared = f'<p>같은 음성을 쓰는 ID · <code>{escape(", ".join(aliases))}</code></p>' if aliases else ""
    return f"""
    <article class="entry item" data-group="{escape(row['group'])}" data-diff="{int(bool(different))}">
      <div class="entry-top"><div><span class="kind">{escape(row['group'])} · {row['seconds']:.1f}초</span>
      <h3>{escape(title)}</h3><code>{escape(row['id'])}</code>{source}</div>{player}</div>
      <dl><div><dt>{label}</dt><dd>{escape(row['text'])}</dd></div>{reading}</dl>{note}{shared}{review_note(feedback)}
    </article>"""


def options(rows):
    groups = Counter(row["group"] for row in rows)
    return "".join(f'<option value="{escape(group)}">{escape(group)} ({count})</option>'
                   for group, count in groups.items())


def main():
    characters = build_characters(REPO)
    narration = build_narration(REPO)
    feedback = gallery_reviews(DEFAULT_OUTPUT, characters, narration)
    seconds = round(sum(row["seconds"] for row in narration))
    unequal = sum(bool(row["script"]) and row["text"] != row["script"] for row in narration)
    fields = {
        "CHARACTERS": "".join(character_card(row, feedback.get(row["id"])) for row in characters),
        "NARRATION": "".join(narration_card(row, feedback.get(row["id"])) for row in narration),
        "CHARACTER_COUNT": str(len(characters)),
        "AUDIO_COUNT": str(len(narration)),
        "CHARACTER_OPTIONS": options(characters),
        "AUDIO_OPTIONS": options(narration),
        "DURATION": f"{seconds // 60}분 {seconds % 60:02d}초",
        "DIFFERENT": str(unequal),
    }
    page = (HERE / "gallery.template.html").read_text(encoding="utf-8")
    for key, value in fields.items():
        page = page.replace("{{" + key + "}}", value)
    output = HERE / "index.html"
    with tempfile.NamedTemporaryFile("w", encoding="utf-8", dir=HERE, delete=False) as temporary:
        temporary.write(page)
    temporary_file = Path(temporary.name)
    temporary_file.chmod(output.stat().st_mode & 0o777 if output.exists() else 0o644)
    temporary_file.replace(output)
    print(f"{output.name} · 캐릭터 {len(characters)}종 · 나레이션 {len(narration)}개")


if __name__ == "__main__":
    main()
