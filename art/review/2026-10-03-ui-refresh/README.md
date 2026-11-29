# 전투 UI 적용 검수 · 2026-10-03

전투 UI 가독성 개선안을 실제 게임에 적용했습니다. 기존 좌측 HUD·중앙 전투·하단 손패 구조와 배경·캐릭터 순서·보스 1.5배·게임 규칙은 유지했습니다.

## 적용 범위

- 좌측 사이드바 폭을 약 600px에서 360px로 줄이고, 기존 재화·파티·덱 상세와 스크롤을 유지했습니다.
- 실데이터 파티 이름·HP 4줄 요약과 조사관 수첩 진입점을 연결했습니다.
- 상단 78px 영역에 기존 스택 3종, 턴, 턴 종료 버튼을 배치했습니다.
- 손패 카드는 약 246×156 기준으로 숫자 최대 68px, 좌상단 40×40 역할 아이콘, 하단 설명 영역을 사용합니다. 역할별 카드 원화는 유지합니다.
- 보스 이름·HP 바와 숫자, 까마귀 수·자폭 카운트다운을 전투 필드에 표시합니다.
- 접힌 사이드바에서도 작은 탭이 남아 다시 열 수 있습니다.
- 대규모 씬·프리팹 재직렬화와 게임 데이터 변경은 하지 않았습니다. 새 정적 뷰를 `LeftPanelView`에 연결했습니다.

기존 비교 시안은 [preview/index.html](preview/index.html)에 제작 자료로 보존합니다. 시안의 레이아웃 아이디어와 실제 적용 상태를 구분해 확인할 수 있습니다.

## 검증

최종 검사는 47 통과·0 실패·0 실행 오류입니다. 별도 저장 식별자의 보스 방 fixture에서 진행했으며 정상 10층 완주와 전투 밸런스 검증은 포함하지 않았습니다.

- [headless HUD 검사](evidence/headless-hud-checks.json)
- [Native UI 근거: 한국어 1920](evidence/native-layout/01-korean-1920.jpg), [까마귀 1280](evidence/native-layout/09-crows-1280.jpg), [2턴 재드로우 1280](evidence/native-layout/12-turn-two-redraw-1280.jpg)
- 실제 앱에서 한국어·영어·번체, 수첩 열기·닫기, 설정, 1920·1280 배치, 카드 선택·스택 복귀, 사이드바 접기·복원, 파티 상세 스크롤, 소환·수확 HP 요약 갱신, 2턴 재드로우를 확인했습니다.
- [일반 Universal 빌드 기록](evidence/release-build.json): `Builds/2026-10-03_BattleUI_Applied/INSPECTOR-BattleUI-macOS-Universal.zip`, 오류 0·경고 18·x86_64/arm64·codesign 확인
- [전달 기록](evidence/delivery.json): QA 전용 클래스 미포함. ZIP 453개 파일의 무결성 검사와 SHA-256 기록을 완료했습니다.

커밋·push·배포는 하지 않았습니다.
