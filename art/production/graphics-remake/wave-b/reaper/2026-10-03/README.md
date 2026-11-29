# 거두는 자 게임 아트 · 2026-10-03

대기·휘두르기·까마귀 부름·수확·순간이동 준비 시트와 초기 그림의 정본입니다.
검토 원본을 바이트 그대로 복사했습니다. 원본 위치와 해시는 [provenance.json](provenance.json)에 있습니다.

- 원본 프레임: 384×512, 모션마다 4×2 시트 8프레임
- 표시 크기: 게임의 보스 배율 1.5
- 임포트 기준: [manifest.json](manifest.json)과 [import-proposal.json](import-proposal.json)
- 재생성: Unity 메뉴 `Tools/Graphics Remake/Build Reaper Visuals`, 또는 `ReaperVisualBuilder.RunBatch`
- 출력: `Assets/Resources/RemakeV1/Enemies/Reaper/`와 `Assets/Resources/Animators/Enemies/Reaper/`

재생성 도구는 PNG 원본을 바꾸지 않고 임포트·피벗·애니메이션을 만듭니다.
적 데이터의 스탯이나 스킬 효과를 수정하지 않습니다.

Unity 임포트와 스킬·배치·경계 검사 총 80개를 통과했고 native UI에서 Idle·4스킬 5종을 확인했습니다.
정상 10층 완주와 전투 밸런스는 미검증입니다. `Builds/2026-10-03_Reaper_Clean` 일반 Universal 빌드가 완료됐고 Development false·오류 0·경고 1입니다. 패키지 캐시의 0바이트 중복 ModuleCompilationTrigger 2개를 격리해 메타 오류를 수정했으며, 새 앱의 서명·두 CPU 구성·ZIP 453개 파일의 무결성 확인도 마쳤습니다. 기존 빌드와 무결성 이력은 보존합니다.
[적용 범위·빌드·남은 확인](../../../../../../docs/handoff/보스_거두는자_적용_2026-10-03.md)을 참고합니다.
