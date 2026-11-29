# 아트 검토

- [2026-09-08 에셋 교체·추가 제작 계획](01_에셋_교체_및_추가제작_계획.md)
- [캐릭터 이미지·한국어 나레이션 열람표](character-narration/index.html) · 캐릭터별 원본과 전투 동작, 장면별 음성 재생과 대본 비교
- 열람표 갱신은 저장소 루트에서 `python3 -B art/review/character-narration/build.py`를 실행한다(Python 3.9 이상, Pillow 필요). 텍스트 API 검토는 `python3 -B art/review/character-narration/review_with_cli.py "/경로/OpenAI-Credit.command"`로 실행한다. 한 건만 확인하려면 `--id opening_01`을 붙인다. 성공한 응답은 `_workspace/character-narration-reviews/`에 저장하며 현재 항목과 검토 입력이 일치하면 열람표에 자동으로 표시한다.
- [그림 비교 화면](asset-comparison.html)
- [파일별 목록과 해시](asset-plan-2026-09-08.json)

실제 교체 전에는 Notion의 현재 승인 상태를 다시 확인합니다.
