// EnemyData.cs
// 적 데이터 + 런타임 상태 통합 ScriptableObject (partial 루트)
//
// ── 분리된 partial 파일 ─────────────────────────────────────────
//   EnemyData.Hp.cs    : HP 시스템 (CurrentHp, InitHp, TakeDamage, OnHpChanged, OnDied)
//   EnemyData.Skill.cs : 스킬 조회 (GetSkill)

using System.Collections.Generic;
using UnityEngine;

public enum EnemyTier
{
    Weak   = 0,
    Normal = 1,
    Boss   = 2,
}

public partial class EnemyData : ScriptableObject
{
    // ── 정의 데이터 ──────────────────────────────────────────────
    [Header("ID / 표시")]
    public string id;
    public string displayName;

    [Header("전투 정보")]
    public EnemyTier tier        = EnemyTier.Normal;
    public int       maxHp       = 50;
    public int       attackPower = 15;
    public int       attackCost  = 1;

    [Header("스킬")]
    public string skillId;              // (구) 단일 스킬 — 호환 유지용
    public string[] skillIds;           // (신규) 다중 적 스킬 ID — BattleManager.EnemyAction 가 가중치 랜덤 선택

    [Header("시각")]
    public Sprite portrait;
    public string spritePath;

    [Tooltip("카드 시각 크기 배율. 0 또는 미설정이면 1.0 폴백.")]
    public float visualScale = 1.0f;

    [Tooltip("스프라이트 좌우 반전 — 적 기본 페이싱(좌향)과 반대로 그려진 아트용 (예: 고블린 애니메이션).")]
    public bool flipSprite = false;

    [Tooltip("RuntimeAnimatorController 의 Resources 기준 경로. 비면 Animator 비활성.")]
    public string animatorPath;

    [Tooltip("모션 트리거 이름. 비면 기본값 Idle/Attack/Attack2/Attack3/Attack4 사용.")]
    public string idleAnim;
    public string attack1Anim;
    public string attack2Anim;
    public string attack3Anim;
    public string attack4Anim;

    [Header("메모")]
    [TextArea(2, 4)]
    public string note;

    // ── 소환체/특수 적 (기획 §11 §3 보스 까마귀) ──────────────
    [Header("소환체 메커니즘 (까마귀 등)")]
    [Tooltip("hit-count 기반 처치. 0 = 비활성(HP 기반), >0 = 이만큼 맞으면 사망")]
    public int hitCountToDie = 0;

    [Tooltip("소환 후 N턴 생존. 0 = 영구, >0 = 턴 카운터")]
    public int summonLifeTurns = 0;

    /// <summary>처치 시 영혼석 드롭량. 기획 §15 보상 시스템 명세.</summary>
    public int soulstoneDrop = 0;

    [Tooltip("수명 만료 시 파티 전체에 분산되는 데미지 (1마리당)")]
    public int expirePenaltyPower = 0;

    [Tooltip("true 면 행동 페이즈에서 스킵 (까마귀처럼 공격 안 함)")]
    public bool isPassive = false;

    // ── 런타임 상태 ──────────────────────────────────────────────
    [Header("런타임 상태")]
    public bool   isDead      = false;
    /// <summary>이번 전투의 사망 처리를 마쳤는지. 보상과 로그를 한 번만 적용한다.</summary>
    [System.NonSerialized] public bool deathHandled = false;
    public Sprite enemySprite;

    /// <summary>이번 전투에서 이미 1회 사용된 스킬 ID 집합 (조건부 강제 스킬용).</summary>
    [System.NonSerialized] public HashSet<string> usedOnceSkills = new HashSet<string>();

    /// <summary>현재까지 누적된 hit 수 (hitCountToDie > 0 일 때만 유효).</summary>
    [System.NonSerialized] public int currentHits = 0;

    /// <summary>남은 생존 턴 (summonLifeTurns > 0 일 때만 유효). 0 도달 시 만료.</summary>
    [System.NonSerialized] public int currentLifeTurns = 0;

    /// <summary>도발 — 남은 턴. 0 보다 크면 SingleEnemy/FrontFirst/BackLast 타겟팅 시 taunter 우선.</summary>
    [System.NonSerialized] public int tauntTurnsLeft = 0;

    /// <summary>도발 시전자 — 이 적의 우선 타격 대상. taunter가 사망/null 이면 도발 무효.</summary>
    [System.NonSerialized] public FellowData taunter = null;

    /// <summary>적 스킬별 남은 쿨다운 (턴). 0 또는 키 없음 = 사용 가능.</summary>
    [System.NonSerialized] private Dictionary<string, int> _skillCooldowns = new Dictionary<string, int>();

    public int GetSkillCooldown(string skillId)
    {
        if (string.IsNullOrEmpty(skillId)) return 0;
        return _skillCooldowns != null && _skillCooldowns.TryGetValue(skillId, out int v) ? v : 0;
    }

    public void StartSkillCooldown(string skillId, int turns)
    {
        if (string.IsNullOrEmpty(skillId) || turns <= 0) return;
        if (_skillCooldowns == null) _skillCooldowns = new Dictionary<string, int>();
        _skillCooldowns[skillId] = turns;
    }

    /// <summary>매 턴 종료 시 호출 — 모든 쿨다운 -1, 0 이하면 제거.</summary>
    public void TickSkillCooldowns()
    {
        if (_skillCooldowns == null || _skillCooldowns.Count == 0) return;
        var keys = new List<string>(_skillCooldowns.Keys);
        foreach (var k in keys)
        {
            int next = _skillCooldowns[k] - 1;
            if (next <= 0) _skillCooldowns.Remove(k);
            else           _skillCooldowns[k] = next;
        }
    }

    /// <summary>현재 HP 비율 (0~1). maxHp 가 0 이하면 0.</summary>
    public float HpRatio => maxHp > 0 ? (float)CurrentHp / maxHp : 0f;

    public int StackValue => attackCost;
}