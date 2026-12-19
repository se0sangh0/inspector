// ============================================================
// DefaultSetting.cs
// 전투 카드 오브젝트 생성 및 동료 이미지/HP 슬라이더 초기 설정
// ============================================================
//
// [이 파일이 하는 일]
//   씬이 시작될 때 오브젝트 프리팹을 지정된 개수만큼 생성하고,
//   생성된 오브젝트에 동료 이미지와 HP 슬라이더를 연결합니다.
//
//   아군(Ally) 오브젝트면 BattleManager.allies 목록에서
//   동료 스프라이트와 HP 슬라이더를 가져옵니다.
//
// [중요: 동적 참조]
//   이 스크립트는 BattleManager.Instance.allies 를 직접 참조합니다.
//   BattleManager 가 먼저 Start() 에서 allies 를 초기화하므로
//   이 스크립트의 Start() 보다 BattleManager.Start() 가 먼저 실행되어야 합니다.
//
// [어디서 쓰이나요?]
//   - 전투 씬에서 아군/적군 오브젝트를 생성하는 오브젝트에 붙임
//
// [인스펙터 설정]
//   - factionType : Ally(아군) 또는 Enemy(적군) 선택
//   - ObjectPrefab  : 생성할 카드 프리팹 연결
//   - ObjectCount   : 생성할 카드 개수
//   - startX      : 첫 카드 X 시작 좌표
//   - spacingX    : 카드 간격
// ============================================================

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;

// ----------------------------------------------------------
// [FactionType 열거형]
// 이 오브젝트가 아군 오브젝트를 생성할지, 적군 오브젝트를 생성할지 선택
// ----------------------------------------------------------
/// <summary>소속 팀 구분 (아군 / 적군)</summary>
public enum FactionType { Ally, Enemy }

/// <summary>
/// 전투 씬 시작 시 오브젝트를 생성하고
/// 동료 이미지/HP 슬라이더를 연결하는 초기 설정 컴포넌트.
/// </summary>
public class DefaultSetting : MonoBehaviour
{
    // ----------------------------------------------------------
    // [소속 설정]
    // ----------------------------------------------------------
    [Header("소속 설정")]
    [Tooltip("이 오브젝트가 아군 오브젝트를 생성할지, 적군 오브젝트를 생성할지 선택하세요.")]
    public FactionType factionType = FactionType.Ally;

    // ----------------------------------------------------------
    // [생성 설정]
    // ----------------------------------------------------------
    [Header("생성 설정")]
    [Tooltip("생성할 오브젝트 프리팹 (Inspector 에서 연결하세요)")]
    public GameObject ObjectPrefab;

    [Tooltip("생성할 오브젝트 개수")]
    public int ObjectCount;

    // ----------------------------------------------------------
    // [위치 설정]
    // ----------------------------------------------------------
    [Header("위치 설정")]
    [Tooltip("첫 번째 오브젝트가 생성될 X 좌표 시작점 (이 오브젝트 위치 기준)")]
    public float startX = -0.3f;

    [Tooltip("카드와 카드 사이 X 축 간격")]
    public float spacingX = 0.15f;

    [Tooltip("Y 축 오프셋 — 이름/HP 텍스트와 캐릭터 겹침 방지용 (음수면 카드 아래로)")]
    public float spawnOffsetY = 0f;

    [Tooltip("적 스프라이트 밝기 배수(>1 이면 밝아짐). 어두운 적(고블린 등)이 배경에 묻히는 문제 보정. 1=원본. (2026-06-08)")]
    [Range(1f, 2.5f)]
    public float enemyBrightness = 1.6f;

    // Full formation span in world units before fitting to a narrow battle area.
    private const float BaseStageWidth = 15.6f;
    private float _stageWidth = BaseStageWidth;
    private Camera _battleCamera;

    // 사망 → 재정렬 이벤트 구독 추적 — 카드 정리 시 안전하게 해제
    private readonly List<System.Action> _diedUnsubscribers = new();

    // ----------------------------------------------------------
    // OnEnable — 화면이 다시 켜질 때마다 카드 오브젝트 재생성
    // ----------------------------------------------------------
    /// <summary>아군 카드 레이아웃 인스턴스 — BattleManager 가 미행동 재정렬 후 RelayoutNow 호출용.</summary>
    public static DefaultSetting AllyLayout { get; private set; }

    /// <summary>외부(BattleManager)에서 진형 재정렬 후 즉시 카드 재배치 트리거.</summary>
    public void RelayoutNow(bool instant = false) => RelayoutCards(instant);

    void OnEnable()
    {
        if (factionType == FactionType.Ally) AllyLayout = this;

        if (BattleManager.Instance == null)
        {
            // 로그 주석 처리 (사용자 요청)
            // Debug.LogWarning("[DefaultSetting] BattleManager.Instance 가 없어 스폰을 건너뜁니다.");
            return;
        }

        _battleCamera = Camera.main;
        FitStage();
        ClearSpawnedObjects();
        SpawnObject();

        // 적 측만 — 전투 중 새로 소환된 적 카드를 자동 append
        if (factionType == FactionType.Enemy)
            BattleManager.Instance.OnEnemySpawned += HandleEnemySpawned;
    }

    void OnDisable()
    {
        if (factionType == FactionType.Enemy && BattleManager.Instance != null)
            BattleManager.Instance.OnEnemySpawned -= HandleEnemySpawned;

        if (factionType == FactionType.Ally && AllyLayout == this) AllyLayout = null;

        foreach (var unsub in _diedUnsubscribers) unsub?.Invoke();
        _diedUnsubscribers.Clear();
    }

    // 신규 소환된 적 1마리만 카드 추가 (기존 살아있는 적 카드는 그대로 유지)
    void HandleEnemySpawned(EnemyData spawned)
    {
        if (factionType != FactionType.Enemy) return;
        var enemies = BattleManager.Instance.enemies;
        int idx = enemies.IndexOf(spawned);
        if (idx < 0) return;
        var arrival = SpawnOneCard(idx);
        RelayoutCards(arrival: arrival); // 소환 후 보스 후열 보장 + 센터 압축
    }

    /// <summary>
    /// 기존에 생성해둔 카드 오브젝트를 정리한다.
    /// (전투 재진입 시 중복 생성 방지)
    /// </summary>
    void ClearSpawnedObjects()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var child = transform.GetChild(i).gameObject;
            // Destroy 는 프레임 끝에 실행 — 같은 프레임의 RelayoutCards 가 자식을 훑을 때 잡히면
            // 이전 카드 + 새 카드 둘 다 위치 재배정 받아 누적되는 현상 발생.
            // → SetParent(null) 로 즉시 분리 후 Destroy 예약.
            child.transform.SetParent(null, false);
            Destroy(child);
        }
    }

    // ----------------------------------------------------------
    // 카드 생성 + 이미지/슬라이더 연결
    // ----------------------------------------------------------

    /// <summary>
    /// ObjectCount 만큼 카드 프리팹을 생성하고
    /// 각 오브젝트에 동료 이미지와 HP 슬라이더를 연결한다.
    /// </summary>
    void SpawnObject()
    {
        var allies  = BattleManager.Instance.allies;
        var enemies = BattleManager.Instance.enemies;

        for (int i = 0; i < ObjectCount; i++)
        {
            // ✨ 실제 엔티티 수보다 많은 슬롯은 빈 카드 생성 안 함 (흰 배경 방지)
            if (factionType == FactionType.Enemy && i >= enemies.Count) continue;
            if (factionType == FactionType.Ally  && i >= allies.Count)  continue;
            SpawnOneCard(i);
        }

        // #4: 스폰 직후 아군 battleSlotIndex 를 allies 순서(연속)로 확정한다.
        //   GetActiveFellows 스탬프 타이밍/빈 슬롯으로 인덱스가 비어 있으면 초기 RelayoutCards 가
        //   카드를 건너뛰어(슬롯<0) 스폰 위치 그대로 남고, 턴 종료 시에야 재정렬되던 문제를 막는다.
        if (factionType == FactionType.Ally)
            for (int k = 0; k < allies.Count; k++)
                if (allies[k] != null) allies[k].battleSlotIndex = k;

        // 시작 시점부터 센터 압축(아군 좌측·적 우측) + 보스 후열 보장 적용 — 즉시 스냅
        RelayoutCards(instant: true);
    }

    // 카드 1장 생성 — SpawnObject 의 for 본문 + 이벤트 기반 신규 소환 양쪽에서 공용.
    BattleCardView SpawnOneCard(int i)
    {
        var allies  = BattleManager.Instance.allies;
        var enemies = BattleManager.Instance.enemies;

        // startX 부터 spacingX 간격으로 X 위치 계산
        // 중앙을 기준으로 아군은 오른쪽에서 왼쪽으로 배치, 적군은 왼쪽에서 오른쪽으로 배치
        float currentX = startX + (factionType == FactionType.Ally ? -1 : 1) * (spacingX * i);
        Vector3 newPos = transform.position + new Vector3(currentX, spawnOffsetY, 0f);

        GameObject newObj = Instantiate(ObjectPrefab, transform, false);
        newObj.transform.position = newPos;
        newObj.name = ObjectPrefab.name + "_" + i;

        // 카드 sprite 적용 — root SpriteRenderer 에 정적 초기 sprite 할당.
        // Animator + .anim 가 있으면 즉시 덮어쓰지만 (아군), 적은 Animator controller 없이 정적 표시 유지.
        var rootSr = newObj.GetComponent<SpriteRenderer>();
        if (rootSr != null) ApplyObjectSprite(i, rootSr, newObj.name);

        if (rootSr != null)
        {
            Color light = BattleBackground.ActorLight();
            float lift = factionType == FactionType.Enemy ? Mathf.Lerp(1f, Mathf.Max(1f, enemyBrightness), 0.15f) : 1f;
            rootSr.color = new Color(light.r * lift, light.g * lift, light.b * lift, rootSr.color.a);
        }

        if (factionType == FactionType.Ally && i < allies.Count)
        {
            var slider = newObj.GetComponentInChildren<UnityEngine.UI.Slider>();
            if (slider != null)
            {
                allies[i].InitHp(slider);
                slider.maxValue = allies[i].maxHp > 0 ? allies[i].maxHp : 100;
                slider.value    = allies[i].CurrentHp;

                var shieldBarUI = newObj.GetComponentInChildren<ShieldBarUI>();
                if (shieldBarUI != null) shieldBarUI.Init(allies[i], slider);

                var deathHider = newObj.AddComponent<AllyCardDeathHider>();
                deathHider.Bind(allies[i]);
            }

            var battleCard = newObj.GetComponent<BattleCardView>();
            if (battleCard != null) battleCard.BindFellow(allies[i]);

            SubscribeRelayoutOnDeath(allies[i]);
        }
        else if (factionType == FactionType.Enemy && i < enemies.Count)
        {
            var slider = newObj.GetComponentInChildren<UnityEngine.UI.Slider>();
            if (slider != null)
            {
                enemies[i].InitHp(slider);
                slider.maxValue = enemies[i].maxHp;
                slider.value    = enemies[i].CurrentHp;
            }

            var deathHider = newObj.AddComponent<EnemyCardDeathHider>();
            deathHider.Bind(enemies[i]);

            var battleCard = newObj.GetComponent<BattleCardView>();
            if (battleCard != null) battleCard.BindEnemy(enemies[i]);

            // 적별 visualScale 적용 — prefab 기본 scale 에 곱셈. enemies.json 의 visualScale 필드.
            float vs = enemies[i].visualScale > 0 ? enemies[i].visualScale : 1.0f;
            newObj.transform.localScale = ObjectPrefab.transform.localScale * vs;

            SubscribeRelayoutOnDeath(enemies[i]);
        }

        // ── Facing: 아군은 오른쪽(적 방향), 적은 왼쪽(아군 방향) 보도록 비주얼만 flip ──
        // ConfigureFaction: Melee dash 방향(아군 +X / 적군 -X) 결정용
        var sprites = newObj.GetComponent<BattleCardSprites>();
        if (sprites != null)
        {
            bool isEnemy = factionType == FactionType.Enemy;
            // 적 데이터 flipSprite=true 면 기본 페이싱과 반대로 — 반대 방향으로 그려진 아트 보정(예: 고블린 애니메이션).
            bool spriteFlip = isEnemy && i < enemies.Count && enemies[i].flipSprite;
            sprites.SetFacing(faceLeft: isEnemy ^ spriteFlip);
            sprites.ConfigureFaction(isEnemy);
        }

        // ── Animator 주입 ────────────────────────────────────────────
        //   데이터의 animatorPath 가 채워져 있으면 Resources 에서 controller 로드,
        //   prefab 의 Animator 컴포넌트에 끼우고 BattleCardSprites 에 전달.
        //   비어 있거나 로드 실패 시 sprite 교체 방식(idleSprite/attackSprite) 으로 fallback.
        string animatorPath = null;
        string[] attackNames = null;
        if (factionType == FactionType.Ally && i < allies.Count)
        {
            animatorPath = allies[i].animatorPath;
            attackNames  = new[] { allies[i].attack1Anim, allies[i].attack2Anim };
        }
        else if (factionType == FactionType.Enemy && i < enemies.Count)
        {
            animatorPath = enemies[i].animatorPath;
            // 보스는 스킬 4종 → Attack1~4 트리거 매핑 (attack3/4 비면 기본값 Attack3/Attack4)
            attackNames  = new[] { enemies[i].attack1Anim, enemies[i].attack2Anim, enemies[i].attack3Anim, enemies[i].attack4Anim };
        }

        if (!string.IsNullOrEmpty(animatorPath))
        {
            var ctrl = Resources.Load<RuntimeAnimatorController>(animatorPath);
            if (ctrl != null)
            {
                var animator = newObj.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.runtimeAnimatorController = ctrl;
                    animator.Update(0f); // 중립 프레임의 실제 pivot과 크기를 읽는다.
                    if (sprites != null) sprites.AttachAnimator(animator, attackNames);
                }
                else Debug.LogWarning($"[DefaultSetting] {newObj.name}: Animator 컴포넌트 없음 — prefab 에 추가 필요");
            }
            else Debug.LogWarning($"[DefaultSetting] AnimatorController 로드 실패: {animatorPath}");
        }
        if (rootSr != null)
        {
            string id = factionType == FactionType.Ally ? allies[i].id : enemies[i].id;
            newObj.AddComponent<BattleActorGrounding>().Bind(rootSr, id);
        }
        StartCoroutine(RefreshActorUiAfterSpawn(newObj));
        return newObj.GetComponent<BattleCardView>();
    }

    private IEnumerator RefreshActorUiAfterSpawn(GameObject actor)
    {
        yield return null;
        if (actor != null) actor.GetComponent<BattleCardView>()?.RefreshActorUiLayout();
    }

    // ============================================================
    // 사망 시 카드 재정렬
    //   기획: 사망 시 빈 슬롯은 중앙(센터) 쪽에 모이고, 생존 카드는 바깥쪽으로 압축.
    //   예: 아군 4명 [3 2 1 0] 배치에서 ally[3](가장 왼쪽) 사망 → 생존 3명이 한 칸씩 바깥(왼쪽)으로 밀려
    //        [A2 A1 A0 _] 로 표시. gap 은 항상 i=0 (센터에 가장 가까운 인덱스).
    // ============================================================
    // 사망 연출(BattleCardSprites.PlayDeathFall) 시간과 동일 — 연출 끝난 후 재배치.
    private const float DeathRelayoutDelay = 0.5f;

    private void SubscribeRelayoutOnDeath(FellowData fellow)
    {
        if (fellow == null) return;
        System.Action handler = () => DOVirtual.DelayedCall(DeathRelayoutDelay, () => RelayoutCards());
        fellow.OnDied += handler;
        _diedUnsubscribers.Add(() => { if (fellow != null) fellow.OnDied -= handler; });
    }

    private void SubscribeRelayoutOnDeath(EnemyData enemy)
    {
        if (enemy == null) return;
        System.Action handler = () => DOVirtual.DelayedCall(DeathRelayoutDelay, () => RelayoutCards());
        enemy.OnDied += handler;
        _diedUnsubscribers.Add(() => { if (enemy != null) enemy.OnDied -= handler; });
    }

    public const float RelayoutDuration = 0.25f;
    // 재정렬 시 카드별 출발 시차 — 동시 직선 이동의 교차 겹침을 시간적으로 분리 (왼쪽 자리부터 한 장씩).
    public const float RelayoutStagger  = 0.1f;

    /// <summary>
    /// 생존 카드만 새 위치로 이동.
    ///   - 아군: 원본 인덱스 오름차순 → 바깥쪽(왼쪽) 부터 채움, gap 은 센터.
    ///   - 적군: 비-보스 먼저 (앞열) → 보스(EnemyTier.Boss) 가장 뒤(오른쪽).
    /// instant=true 면 트윈 없이 즉시 스냅 (전투 시작 시).
    /// </summary>
    private void RelayoutCards(bool instant = false, BattleCardView arrival = null)
    {
        if (BattleManager.Instance == null) return;

        int dir = factionType == FactionType.Ally ? -1 : 1;
        var cards = GetComponentsInChildren<BattleCardView>(true);

        List<(BattleCardView card, int sortKey)> alive = new();

        if (factionType == FactionType.Ally)
        {
            // sortKey = fellow.battleSlotIndex — 사망/노드 진행 후에도 슬롯 위치 영구 보존.
            //   PartyManager.GetActiveFellows 가 _activeFellows 의 인덱스를 fellow.battleSlotIndex 에 stamp.
            //   ally 배열 인덱스 (allies.IndexOf) 를 쓰면 사망 후 인덱스 압축되어 전열/후열 분류가 깨짐.
            foreach (var c in cards)
            {
                if (c.Fellow == null || c.Fellow.isDead) continue;
                int slotIdx = c.Fellow.battleSlotIndex;
                if (slotIdx < 0) continue;
                alive.Add((c, slotIdx));
            }
            alive = alive.OrderBy(t => t.sortKey).ToList();
        }
        else
        {
            var enemies = BattleManager.Instance.enemies;
            // 비-보스 먼저(앞열) → 보스 뒤(후열). 비-보스끼리는 원본 인덱스 순.
            var temp = new List<(BattleCardView card, int origIdx, bool isBoss)>();
            foreach (var c in cards)
            {
                if (c.Enemy == null || c.Enemy.isDead) continue;
                int idx = enemies.IndexOf(c.Enemy);
                if (idx < 0) continue;
                temp.Add((c, idx, c.Enemy.tier == EnemyTier.Boss));
            }
            temp = temp.OrderBy(t => t.isBoss ? 1 : 0).ThenBy(t => t.origIdx).ToList();
            foreach (var t in temp) alive.Add((t.card, t.origIdx));
        }

        int total = ObjectCount > 0 ? ObjectCount : alive.Count;

        // 기획 §02 §피격 순서 = 배치 순서 — 아군/적군 모두 0~3 단일 순번, 행 구분 없음.
        //   alive 는 이미 정렬됨 (아군: sortKey=battleSlotIndex 오름차순 / 적군: 비-보스 먼저).
        //   사망 자리는 뒤에서 앞으로 압축 → 빈 자리는 항상 뒷쪽(3 → 2 → 1).
        //   EnemySkillExecutor FrontFirst(alive[0]) / BackLast(alive.Last) 일관성 유지.
        // Keep the ordering and compress empty places toward the outer edge. Pack the
        // visible silhouettes, including the boss's off-centre scythe and the HP strips.
        float edge = 0.55f + Mathf.Max(0, total - alive.Count) * 0.55f;
        for (int k = 0; k < alive.Count; k++)
        {
            var card = alive[k].card;
            var ground = card.GetComponent<BattleActorGrounding>();
            float width = ground != null ? Mathf.Max(1.45f, ground.SilhouetteWidth) : 1.5f;
            float centerX = dir * (edge + width * 0.5f);
            float depth = k % 2 == 1 ? 0.10f : 0f;
            var target = new Vector3(centerX - (ground != null ? ground.SilhouetteCenter : 0f),
                spawnOffsetY + depth + (ground != null ? ground.OriginHeight : 1f), 0f);
            var actor = card.transform;
            actor.DOKill();
            if (instant || card == arrival) actor.localPosition = target;
            else actor.DOLocalMove(target, RelayoutDuration).SetEase(Ease.OutQuad).SetDelay(RelayoutStagger * k);
            var renderer = card.GetComponent<SpriteRenderer>();
            if (renderer != null) renderer.sortingOrder = depth > 0f ? -1 : 0;
            edge += width + 0.16f;
        }
        _stageWidth = Mathf.Max(BaseStageWidth, 2f * (edge + 0.12f));
        FitStage();
    }

    private void LateUpdate() => FitStage();

    private void FitStage()
    {
        if (!BattleBackground.TryGetStage(_battleCamera, out var center, out float width)) return;
        // The sidebar also moves the shared parent; use an absolute stage origin so this
        // never counts its offset twice. Local movement/dashes keep their own coordinates.
        var origin = transform.position;
        if (!Mathf.Approximately(origin.x, center.x) || !Mathf.Approximately(origin.y, center.y))
            transform.position = new Vector3(center.x, center.y, origin.z);
        float scale = Mathf.Min(1f, width / _stageWidth);
        if (!Mathf.Approximately(transform.localScale.x, scale))
            transform.localScale = new Vector3(scale, scale, 1f);
    }

    // ----------------------------------------------------------
    // 소속에 따라 오브젝트 이미지 적용
    // ----------------------------------------------------------

    /// <summary>
    /// 카드의 root SpriteRenderer 에 sprite 를 적용한다.
    /// 아군: fellowSprite 가 있으면 정적 표시. Animator + .anim 가 있으면 Idle 첫 프레임이 곧 덮어씀.
    /// 적: enemySprite 정적 표시 (현재 적은 Animator controller 없음).
    /// </summary>
    void ApplyObjectSprite(int index, SpriteRenderer sr, string objName)
    {
        if (factionType == FactionType.Ally)
        {
            var allies = BattleManager.Instance.allies;
            if (index < allies.Count && allies[index] != null && allies[index].fellowSprite != null)
                sr.sprite = allies[index].fellowSprite;
        }
        else if (factionType == FactionType.Enemy)
        {
            var enemies = BattleManager.Instance.enemies;
            if (index < enemies.Count && enemies[index].enemySprite != null)
                sr.sprite = enemies[index].enemySprite;
        }
    }
}
