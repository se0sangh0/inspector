// ============================================================
// UI/BattleBackground.cs
// 전투 배경 — RoomType 별 월드 배경 스프라이트 적용 (2026-06-08)
// ============================================================
//
// [구조 메모]
//   전투 캐릭터(EnemyCharacter/MyCharacter)는 월드 스프라이트(InGameObjects, Main Camera 렌더)다.
//   배경을 오버레이 Canvas 에 깔면 캐릭터를 덮어버리므로, 배경은 반드시
//   캐릭터보다 뒤(낮은 sortingOrder)인 "월드 배경 SpriteRenderer"(씬 루트 Background)에 적용한다.
//
// [부착/동작]
//   전투 화면 컨테이너(GamePlayScene_RightMainArea)에 부착한다.
//   전투 화면이 활성화될 때(OnEnable) NodeSystem.Current.CurrentRoomType 을 읽어
//   성소에서는 보스 배경을, 일반·엘리트 전투에서는 현재 층의 지형을 사용한다.
// ============================================================

using UnityEngine;

public class BattleBackground : MonoBehaviour
{
    [SerializeField] private string normalSpritePath = "RemakeV1/Backgrounds/Battle_Canyon_Floor4_v1";
    [SerializeField] private string bossSpritePath   = "RemakeV1/FieldGuide/Sanctum";

    [Tooltip("월드 배경 SpriteRenderer (씬 루트 Background). 비우면 'Background' 이름으로 자동 검색.")]
    [SerializeField] private SpriteRenderer worldBackground;

    [Tooltip("배경 sortingOrder — 캐릭터(0)보다 뒤가 되도록 음수.")]
    [SerializeField] private int worldSortingOrder = -100;

    [Tooltip("보스 배경 명도(0~1).")]
    [Range(0f, 1f)]
    [SerializeField] private float backgroundBrightness = 0.9f;

    [Tooltip("일반·엘리트 배경 명도(0~1). 1=원본.")]
    [Range(0f, 1f)]
    [SerializeField] private float normalBackgroundBrightness = 0.85f;

    private static BattleBackground _active;
    private RectTransform _battleArea;
    private Canvas _hud;
    private LeftPanelView _sidebar;
    private readonly Vector3[] _corners = new Vector3[4];
    private Camera _camera;
    private Vector3 _lastCameraPosition;
    private float _lastHeight, _lastAspect;
    private float _groundFraction = 0.34f;

    private Sprite   _normal;
    private Sprite   _boss;
    private Material _unlit;   // 2D 라이트가 없는 씬에서 Lit 머티리얼은 검게 렌더되므로 언릿 강제
    private Sprite Normal => _normal != null ? _normal : (_normal = Resources.Load<Sprite>(normalSpritePath));
    private Sprite Boss   => _boss   != null ? _boss   : (_boss   = Resources.Load<Sprite>(bossSpritePath));

    private void OnEnable()
    {
        _active = this;
        _battleArea = transform as RectTransform;
        _hud = GetComponentInParent<Canvas>()?.rootCanvas;
        if (_hud != null) _sidebar = _hud.GetComponentInChildren<LeftPanelView>(true);
        _camera = Camera.main;
        var room = NodeSystem.Current != null ? NodeSystem.Current.CurrentRoomType : RoomType.Combat;
        Apply(room);
    }

    private void OnDisable()
    {
        if (_active == this) _active = null;
    }

    private void OnDestroy()
    {
        if (_unlit != null) Destroy(_unlit);
    }

    private void LateUpdate()
    {
        if (_camera == null || worldBackground == null || worldBackground.sprite == null) return;
        if (_lastHeight != _camera.orthographicSize || _lastAspect != _camera.aspect ||
            _lastCameraPosition != _camera.transform.position)
            FitToCamera(worldBackground, worldBackground.sprite);
    }

    // World-space center/width of the visible combat area. The HUD moves its left edge
    // during the sidebar animation; camera pixels also work in scenes with no HUD.
    public static bool TryGetStage(Camera camera, out Vector2 center, out float width)
    {
        center = Vector2.zero;
        width = 0f;
        if (camera == null || !camera.orthographic) return false;
        Rect pixels = camera.pixelRect;
        if (pixels.width <= 1 || pixels.height <= 1) return false;
        float left = pixels.xMin, right = pixels.xMax;
        var stage = _active;
        if (stage != null && stage._battleArea != null && stage._hud != null &&
            stage._sidebar != null && stage._sidebar.gameObject.activeInHierarchy)
        {
            stage._battleArea.GetWorldCorners(stage._corners);
            Camera uiCamera = stage._hud.renderMode == RenderMode.ScreenSpaceOverlay ? null : stage._hud.worldCamera;
            float areaLeft = RectTransformUtility.WorldToScreenPoint(uiCamera, stage._corners[0]).x;
            float areaRight = RectTransformUtility.WorldToScreenPoint(uiCamera, stage._corners[2]).x;
            if (areaRight - areaLeft > pixels.width * 0.3f)
            {
                left = Mathf.Clamp(areaLeft, pixels.xMin, pixels.xMax);
                right = Mathf.Clamp(areaRight, left, pixels.xMax);
            }
        }
        float worldHeight = camera.orthographicSize * 2f;
        float worldWidth = worldHeight * camera.aspect;
        width = worldWidth * (right - left) / pixels.width;
        float midpoint = ((left + right) * 0.5f - pixels.xMin) / pixels.width;
        center.x = camera.transform.position.x + (midpoint - 0.5f) * worldWidth;
        float ground = stage != null ? stage._groundFraction : 0.34f;
        center.y = camera.transform.position.y + (ground - 0.5f) * worldHeight;
        return width > 0f;
    }

    // Soft ambient colour from the actual terrain. Apply only on spawn so hit flashes,
    // status colours and the boss teleport remain in control during combat.
    public static Color ActorLight()
    {
        var node = NodeSystem.Current;
        if (node == null) return Color.white;
        if (node.CurrentRoomType == RoomType.Boss) return new Color(1f, 0.95f, 0.89f);
        if (node.CurrentFloor >= 2 && node.CurrentFloor <= 3) return new Color(0.87f, 0.96f, 1f);
        if (node.CurrentFloor >= 7 && node.CurrentFloor <= 8) return new Color(1f, 0.94f, 0.85f);
        return new Color(0.99f, 0.94f, 0.91f);
    }

    private Sprite Landscape()
    {
        var node = NodeSystem.Current;
        if (node == null || TutorialManager.Instance != null && TutorialManager.Instance.IsTutorial) return Normal;
        int floor = node.CurrentFloor;
        if (floor >= 2 && floor <= 3) return Resources.Load<Sprite>("RemakeV1/FieldGuide/Forest") ?? Normal;
        if (floor >= 7 && floor <= 8) return Resources.Load<Sprite>("RemakeV1/FieldGuide/Farmland") ?? Normal;
        return Normal;
    }

    /// <summary>현재 전투의 지형을 월드 스프라이트에 적용한다.</summary>
    public void Apply(RoomType room)
    {
        var sr = ResolveWorldBg();
        if (sr == null)
        {
            Debug.LogWarning("[BattleBackground] 월드 배경 SpriteRenderer 를 찾지 못함 (씬 루트 'Background').");
            return;
        }

        Sprite s = (room == RoomType.Boss) ? Boss : Landscape();
        if (s == null)
        {
            Debug.LogWarning($"[BattleBackground] 배경 스프라이트 로드 실패 (room={room}) — 경로: {normalSpritePath}/{bossSpritePath}");
            return;
        }

        sr.sprite = s;
        _groundFraction = s.name == "Forest" ? 0.297f : s.name == "Farmland" ? 0.313f : 0.335f;
        float b   = Mathf.Clamp01(room == RoomType.Boss ? backgroundBrightness : normalBackgroundBrightness);
        sr.color  = new Color(b, b, b, 1f);  // 명도 낮춰 캐릭터가 도드라지게
        sr.sortingOrder = worldSortingOrder; // 캐릭터(0) 뒤로

        // 2D 라이트가 없는 씬에서 Lit 머티리얼은 검게 렌더됨 → 언릿(Sprites/Default) 강제.
        if (_unlit == null)
        {
            var sh = Shader.Find("Sprites/Default");
            if (sh != null) _unlit = new Material(sh);
        }
        if (_unlit != null) sr.sharedMaterial = _unlit;

        FitToCamera(sr, s);
    }

    private SpriteRenderer ResolveWorldBg()
    {
        if (worldBackground != null) return worldBackground;
        var go = GameObject.Find("Background");
        if (go != null) worldBackground = go.GetComponent<SpriteRenderer>();
        return worldBackground;
    }

    /// <summary>
    /// 배경을 카메라 화면 '전체'를 덮도록(cover) 균일 스케일·중앙 배치한다.
    /// 좌패널을 펼치면 패널(불투명)이 왼쪽을 가리고, 접으면 배경이 끝까지 채워진다.
    /// </summary>
    private void FitToCamera(SpriteRenderer sr, Sprite s)
    {
        var cam = _camera != null ? _camera : Camera.main;
        if (cam == null || !cam.orthographic || s == null) return;

        _camera = cam;
        _lastHeight = cam.orthographicSize;
        _lastAspect = cam.aspect;
        _lastCameraPosition = cam.transform.position;
        float camH = cam.orthographicSize * 2f;
        float camW = camH * cam.aspect;
        float sw   = s.bounds.size.x;
        float sh   = s.bounds.size.y;
        if (sw <= 0f || sh <= 0f) return;

        float scale = Mathf.Max(camW / sw, camH / sh); // cover (큰 쪽 기준, 넘침 허용)
        sr.transform.localScale = new Vector3(scale, scale, 1f);
        sr.transform.position   = new Vector3(cam.transform.position.x, cam.transform.position.y, 0f);
    }
}
