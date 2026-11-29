using System.Collections.Generic;

[System.Serializable]
public class EnemyDef
{
    public string id;
    public string displayName;
    public string tier;        // "Weak" / "Normal" / "Boss"
    public int    maxHp;
    public int    tutorialMaxHp;
    public int    attackPower;
    public int    attackCost;
    public string skillId;     // (구) 단일 스킬 — 호환을 위해 보존
    public string[] skillIds;  // (신규) 다중 적 스킬 ID — enemy_skills.json 의 id 와 매칭
    public string spritePath;  // Resources 기준, 확장자 X
    public float  visualScale; // 카드 시각 크기 배율. 0 또는 미설정이면 1.0 으로 폴백 (DefaultSetting 에서 적용)
    public bool   flipSprite;  // 스프라이트 좌우 반전 — 적 기본 페이싱(좌향)과 반대로 그려진 아트용 (예: 고블린 애니메이션)

    // ── 소환체 메커니즘 (기획 §11 §3 까마귀) — 일반 적은 0 또는 false ──
    public int    hitCountToDie;       // 0 = HP 기반, >0 = N hit 으로 처치
    public int    summonLifeTurns;     // 0 = 영구, >0 = 턴 카운터
    public int    expirePenaltyPower;  // 수명 만료 시 파티 분산 데미지 (1마리당)
    public bool   isPassive;           // true 면 행동 페이즈 스킵
    public int    soulstoneDrop;       // 처치 시 영혼석 드롭 (기획 §15 보상)

    // ── 애니메이션 ─────────────────────────────────────────────────
    //   Resources 기준 경로의 RuntimeAnimatorController. 비어 있으면 sprite 교체 방식 동작.
    public string animatorPath;

    // ── 모션 트리거 매핑 (JSON 으로 지정) ──────────────────────────
    //   컨트롤러 안의 State/Trigger 이름. 비어있으면 기본값 (Idle/Attack/Attack2) 사용.
    public string idleAnim;
    public string attack1Anim;
    public string attack2Anim;
    public string attack3Anim;   // 보스 3번 스킬(수확) 트리거 — 비면 "Attack3" 폴백
    public string attack4Anim;   // 보스 4번 스킬(순간이동) 트리거 — 비면 "Attack4" 폴백
}

[System.Serializable]
public class EnemyDefCollection { public List<EnemyDef> enemies; }