// ============================================================
// Event/EventPanel.cs
// `?` 노드 선택지 이벤트 팝업 — 런타임 생성 UI (PanelBase 페이드)
// ============================================================
//
// [무엇을 하나]
//   NodeSystem 이 `?`(Event) 노드 클릭 시 EventPanel.CreateUnder(canvas) 로
//   런타임 생성 → OpenRandom() 으로 무작위 이벤트를 띄운다.
//
// 왼쪽에는 사건 삽화를, 오른쪽에는 본문과 선택지를 표시한다.
// 선택 뒤에는 같은 삽화를 유지하고 결과와 실제 변화량을 보여 준다.
//
// [블러]
//   URP 파이프라인 무관하게 동작하도록, 팝업이 보이기 직전(alpha 0) 프레임을
//   ScreenCapture 로 캡처 → 다단계 다운샘플(바이리니어)로 블러 → 배경 RawImage 에 표시.
//   (커스텀 셰이더/렌더러 피처 불필요, 노드맵은 정적이라 1회 캡처로 충분)
//
// [흐름]
//   OpenRandom → Bind(evt) → (캡처+블러) → 페이드 인 → 선택지 클릭
//   → EventService.ResolveChoice → 결과 텍스트 + [다음 층] → OnExit + Close
// ============================================================

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class EventPanel : PanelBase
{
    // ── 런타임 참조 ─────────────────────────────────────────────
    private RectTransform _choiceRow;      // 선택지 버튼들의 부모 (세로 목록)
    private Image         _sceneImage;     // 현재 사건 장면
    private TMP_Text      _titleText;
    private TMP_Text      _bodyText;
    private Button        _confirmButton;
    private TMP_FontAsset _font;
    private bool          _built;

    private RawImage      _blurImage;       // 전체 화면 블러 배경 (캡처 텍스처 표시)
    private RenderTexture _blurRt;          // 블러 결과 RT (열릴 때 생성, 닫힐 때 해제)
    private Coroutine     _openRoutine;
    private int _captureFrame;

    private EventDefinition _current;
    private readonly List<GameObject> _choiceButtons = new();
    private readonly Dictionary<GameObject, EventChoice> _choiceByButton = new();
    private bool _choiceProcessing;
    private bool _choiceCompleted;
    private bool _exitInvoked;
    private string _narrationText;

    /// <summary>"다음 층" 클릭 시 NodeSystem 이 구독해 노드맵으로 복귀시킨다. (ChurchPanel 과 동일 패턴)</summary>
    public event Action OnExit;

    public bool PartyWipedOut => _choiceCompleted && EventService.WipedParty(_current);

    // ── 팔레트 ──────────────────────────────────────────────────
    private static readonly Color DimColor      = new Color(0f, 0f, 0f, 0.62f);        // 블러 실패 시 폴백(단색 딤)
    private static readonly Color BlurTint      = new Color(0.55f, 0.55f, 0.58f, 1f);  // 블러 텍스처 위 어둡게 곱하는 틴트
    private static readonly Color Ink = new Color32(18, 25, 27, 255);
    private static readonly Color BodyColor = new Color32(225, 221, 209, 255);

    // ============================================================
    // 생성 — NodeSystem 이 캔버스 아래에 런타임 인스턴스화
    // ============================================================
    public static EventPanel CreateUnder(Transform canvas)
    {
        if (canvas == null)
        {
            Debug.LogWarning("[EventPanel] 부모 캔버스가 없어 생성할 수 없습니다.");
            return null;
        }
        var go = new GameObject("EventPopup", typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasGroup));
        go.layer = canvas.gameObject.layer;
        go.transform.SetParent(canvas, false);
        var panel = go.AddComponent<EventPanel>();
        canvas.root.GetComponentInChildren<LeftPanelToggle>(true)?.TrackBlockingPanel(go.GetComponent<CanvasGroup>());
        return panel;
    }

    protected override void Awake()
    {
        if (!_built) BuildUI();
        base.Awake(); // canvasGroup 을 잡아 alpha=0 으로 숨김
    }

    // ============================================================
    // 열기 — 무작위 이벤트 바인딩 후 페이드 인
    // ============================================================
    public void OpenRandom()
    {
        int floor = NodeSystem.Current != null ? Mathf.Max(1, NodeSystem.Current.CurrentFloor) : 1; // CurrentFloor is already 1-base
        // 10층 개발 빌드는 효과가 실제 연결된 사건 중 런에서 보지 않은 것만 추첨한다.
        var evt = EventCatalog.GetPlayableRandom(floor);
        if (evt == null)
        {
            Debug.LogWarning("[EventPanel] 표시할 이벤트가 없습니다 — 즉시 종료.");
            OnExit?.Invoke();
            return;
        }
        Bind(evt);

        // 팝업이 아직 보이지 않는(alpha 0) 이 시점에 뒤 화면을 캡처→블러→표시한 뒤 페이드 인.
        if (canvasGroup != null) canvasGroup.alpha = 0f;
        CancelCapture();
        _captureFrame = Time.frameCount;
        // 배치 모드에서는 렌더 프레임을 기다리는 코루틴이 재개되지 않는다.
        if (isActiveAndEnabled && !Application.isBatchMode) _openRoutine = StartCoroutine(CaptureBlurThenOpen());
        else Open();
    }

    // A hidden Game view can suspend WaitForEndOfFrame. The event must remain
    // playable even when the decorative blur cannot be captured.
    private void LateUpdate()
    {
        if (_openRoutine == null || Time.frameCount <= _captureFrame + 1) return;
        CancelCapture();
        Open();
    }

    private void CancelCapture()
    {
        if (_openRoutine == null) return;
        StopCoroutine(_openRoutine);
        _openRoutine = null;
    }

    /// <summary>이번 프레임 렌더 후(팝업 미표시 상태) 화면을 캡처·블러해 배경에 깔고 페이드 인.</summary>
    private IEnumerator CaptureBlurThenOpen()
    {
        yield return new WaitForEndOfFrame(); // 팝업이 그려지기 전 프레임(=뒤 화면)을 확보

        Texture2D shot = null;
        try { shot = ScreenCapture.CaptureScreenshotAsTexture(); }
        catch (Exception e) { Debug.LogWarning($"[EventPanel] 화면 캡처 실패 — 단색 딤으로 대체. {e.Message}"); }

        if (shot != null && _blurImage != null)
        {
            ReleaseBlur();
            _blurRt = BuildBlur(shot);
            _blurImage.texture = _blurRt;
            _blurImage.color   = BlurTint;   // 블러 위 어두운 틴트
            Destroy(shot);
        }
        // 캡처 실패 시 _blurImage 는 DimColor(단색 딤) 유지

        _openRoutine = null;
        Open(); // PanelBase 페이드 인
    }

    private void Bind(EventDefinition evt)
    {
        _current = evt;
        _choiceProcessing = false;
        _choiceCompleted = false;
        _exitInvoked = false;

        if (_titleText != null) Loc.Set(_titleText, evt.title);
        if (_bodyText  != null) Loc.Set(_bodyText, evt.bodyText);
        SetScene(evt.id);
        FieldGuideArt.Place(_bodyText.rectTransform, .525f, .535f, .955f, .775f);
        _narrationText = evt.title + "\n" + evt.bodyText;

        // 이전 선택지 정리
        foreach (var b in _choiceButtons) if (b != null) Destroy(b);
        _choiceButtons.Clear();
        _choiceByButton.Clear();

        // 이미 확정된 결과가 있으면 결과 화면으로 복원한다.
        if (EventService.TryGetResolvedOutcome(evt, out var resolvedOutcome) && resolvedOutcome != null)
        {
            _choiceCompleted = true;
            BindResult(resolvedOutcome);
            return;
        }

        // 선택지 버튼 생성
        var choices = evt.choices ?? new List<EventChoice>();
        foreach (var choice in choices)
        {
            var btnGo = BuildChoiceButton(choice);
            _choiceButtons.Add(btnGo);
        }

        if (_choiceRow != null) _choiceRow.gameObject.SetActive(true);
        if (_confirmButton != null) _confirmButton.gameObject.SetActive(false);
    }

    // ── 선택지 클릭 ─────────────────────────────────────────────
    private void OnChoiceClicked(EventChoice choice)
    {
        if (GameplayInputGate.IsBlocked) return;
        if (choice == null || _current == null || _choiceProcessing || _choiceCompleted) return;

        _choiceProcessing = true;

        var outcome = EventService.ResolveChoice(_current, choice);

        if (outcome == null)
        {
            // 비용 부족 등으로 확정되지 않은 선택은 결과 화면으로 전환하지 않는다.
            _choiceProcessing = false;
            RefreshChoiceAffordability();
            if (_choiceRow != null) _choiceRow.gameObject.SetActive(true);
            return;
        }

        _choiceProcessing = false;
        _choiceCompleted = true;
        BindResult(outcome);
    }

    private void OnConfirm()
    {
        if (GameplayInputGate.IsBlocked) return;
        if (!_choiceCompleted || _exitInvoked) return;
        StopNarration();
        _exitInvoked = true;
        EventDiscoveryArchive.RetryPending();
        OnExit?.Invoke();
        Close();
    }

    /// <summary>확정 결과와 효과 요약을 현재 언어로 다시 그린다.</summary>
    private void BindResult(EventOutcome fallbackOutcome)
    {
        FieldGuideArt.Place(_bodyText.rectTransform, .525f, .235f, .955f, .775f);
        _narrationText = fallbackOutcome != null && !string.IsNullOrEmpty(fallbackOutcome.resultText)
            ? fallbackOutcome.resultText : "변화 없음.";
        Loc.Bind(_bodyText, () =>
        {
            var outcome = fallbackOutcome;
            if (_current != null && EventService.TryGetResolvedOutcome(_current, out var cachedOutcome) && cachedOutcome != null)
                outcome = cachedOutcome;

            string result = outcome != null && !string.IsNullOrEmpty(outcome.resultText)
                ? outcome.resultText
                : "변화 없음.";
            var effects = LocalizedMessage.Join("\n", EventService.LastEffectSummary);
            string renderedEffects = effects.Render();
            string message = Loc.Tr(result) + (string.IsNullOrEmpty(renderedEffects) ? "" : "\n\n" + renderedEffects);
            if (EventDiscoveryArchive.HasPending)
                message += "\n\n" + Loc.Tr("도감 기록을 저장하지 못했습니다. 다음으로 넘어갈 때 다시 저장합니다.");
            return message;
        });

        if (_choiceRow != null) _choiceRow.gameObject.SetActive(false);
        if (_confirmButton != null)
        {
            _confirmButton.gameObject.SetActive(true);
            if (!GameplayInputGate.IsBlocked) GameplayInputGate.FocusFirst(_confirmButton.transform);
        }
        if (canvasGroup != null && canvasGroup.alpha > 0f)
            NarrationPlayer.PlayText(_narrationText, this);
    }

    /// <summary>비용 부족으로 확정되지 않은 뒤 현재 자원에 맞춰 선택지를 다시 갱신한다.</summary>
    private void RefreshChoiceAffordability()
    {
        foreach (var go in _choiceButtons)
        {
            if (go == null) continue;
            var button = go.GetComponent<Button>();
            _choiceByButton.TryGetValue(go, out var choice);
            if (choice == null) continue;

            bool affordable = EventService.CanAfford(choice);
            if (button != null) button.interactable = affordable;
            var label = go.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.GetComponent<LocalizedLabel>()?.Refresh();
        }
    }

    // ============================================================
    // UI 구성 (런타임)
    // ============================================================
    private void BuildUI()
    {
        _built = true;
        _font  = ResolveFont();

        // ── 루트 = 전체 화면 블러 배경(모달). 캡처 전엔 단색 딤으로 폴백 ──
        var rootRt = (RectTransform)transform;
        Stretch(rootRt, Vector2.zero, Vector2.one);
        _blurImage = gameObject.AddComponent<RawImage>();
        _blurImage.color = DimColor;      // 텍스처 없을 때: 반투명 검정 딤
        _blurImage.raycastTarget = true;  // 뒤(노드맵) 클릭 차단

        var frame = NewUI("Frame", transform);
        FieldGuideArt.Place(frame.rt, .055f, .085f, .945f, .915f);
        FieldGuideArt.Frame(frame.go.AddComponent<Image>());

        var paper = NewUI("Ink", frame.rt);
        Stretch(paper.rt, Vector2.zero, Vector2.one);
        paper.rt.offsetMin = new Vector2(6f, 6f);
        paper.rt.offsetMax = -paper.rt.offsetMin;
        var surface = paper.go.AddComponent<Image>();
        surface.color = Ink;
        surface.raycastTarget = false;

        _titleText = NewText("Title", frame.rt, 48, FontStyles.Bold,
            BattleHudTheme.Text, TextAlignmentOptions.MidlineLeft);
        FieldGuideArt.Place(_titleText.rectTransform, .045f, .82f, .955f, .955f);
        _titleText.enableAutoSizing = true;
        _titleText.fontSizeMin = 28;
        _titleText.fontSizeMax = 48;
        var rule = NewUI("Rule", frame.rt);
        FieldGuideArt.Place(rule.rt, .045f, .806f, .955f, .806f);
        rule.rt.sizeDelta = new Vector2(0f, 2f);
        var ruleInk = rule.go.AddComponent<Image>();
        ruleInk.color = BattleHudTheme.Bronze;
        ruleInk.raycastTarget = false;

        var plate = NewUI("SceneFrame", frame.rt);
        FieldGuideArt.Place(plate.rt, .045f, .085f, .49f, .775f);
        var edge = plate.go.AddComponent<Image>();
        edge.color = BattleHudTheme.Bronze;
        edge.raycastTarget = false;
        var mat = NewUI("Mat", plate.rt);
        Stretch(mat.rt, Vector2.zero, Vector2.one);
        mat.rt.offsetMin = new Vector2(2f, 2f);
        mat.rt.offsetMax = -mat.rt.offsetMin;
        var matImage = mat.go.AddComponent<Image>();
        matImage.color = BattleHudTheme.Background;
        matImage.raycastTarget = false;
        _sceneImage = NewUI("Scene", mat.rt).go.AddComponent<Image>();
        Stretch(_sceneImage.rectTransform, Vector2.zero, Vector2.one);
        _sceneImage.preserveAspect = true;
        _sceneImage.raycastTarget = false;

        _bodyText = NewText("Body", frame.rt, 32, FontStyles.Normal,
            BodyColor, TextAlignmentOptions.TopLeft);
        _bodyText.enableAutoSizing = true;
        _bodyText.fontSizeMin = 20;
        _bodyText.fontSizeMax = 32;
        _bodyText.lineSpacing = 9;

        var row = NewUI("ChoiceRow", frame.go.transform);
        _choiceRow = row.rt;
        FieldGuideArt.Place(_choiceRow, .525f, .085f, .955f, .497f);
        var choices = row.go.AddComponent<VerticalLayoutGroup>();
        choices.spacing = 12;
        choices.childAlignment = TextAnchor.UpperLeft;
        choices.childControlWidth = choices.childControlHeight = true;
        choices.childForceExpandWidth = true;
        choices.childForceExpandHeight = false;

        _confirmButton = BuildConfirmButton(frame.rt);
        FieldGuideArt.Place(_confirmButton.GetComponent<RectTransform>(), .525f, .085f, .955f, .19f);
        _confirmButton.gameObject.SetActive(false);
    }

    /// <summary>선택지 버튼 1개를 읽기 쉬운 결정 목록 항목으로 만든다.</summary>
    private GameObject BuildChoiceButton(EventChoice choice)
    {
        bool affordable = EventService.CanAfford(choice);

        var btn = NewUI("ChoiceButton", _choiceRow.transform);
        var button = AddEventButton(btn.go);
        button.interactable = affordable;
        var size = btn.go.AddComponent<LayoutElement>();
        size.minHeight = 62;
        size.preferredHeight = 91;

        var label = NewText("Label", btn.go.transform, 32, FontStyles.Normal, BattleHudTheme.Text, TextAlignmentOptions.MidlineLeft);
        FieldGuideArt.Place(label.rectTransform, .045f, .055f, .96f, .945f);
        label.enableAutoSizing = true;
        label.fontSizeMin = 21;
        label.fontSizeMax = 32;
        _choiceByButton[btn.go] = choice;
        Loc.Bind(label, () =>
        {
            string title = Loc.Tr(choice.label);
            if (choice.SoulStoneCost <= 0) return title;
            string color = EventService.CanAfford(choice) ? "#D9C197" : "#E99B87";
            return title + "\n<size=72%><color=" + color + ">" +
                Loc.Tr("(영혼석 {0} 필요)", choice.SoulStoneCost) + "</color></size>";
        });

        button.onClick.AddListener(() => OnChoiceClicked(choice));
        btn.go.AddComponent<NarrationFocus>().SetSource(choice.label);
        return btn.go;
    }

    private void SetScene(string eventId)
    {
        if (_sceneImage == null) return;
        _sceneImage.sprite = FieldGuideArt.Event(eventId);
        _sceneImage.gameObject.SetActive(_sceneImage.sprite != null);
    }

    private static Button AddEventButton(GameObject host)
    {
        var border = host.AddComponent<Image>();
        border.color = BattleHudTheme.Bronze;
        var face = NewUI("Face", host.transform);
        Stretch(face.rt, Vector2.zero, Vector2.one);
        face.rt.offsetMin = new Vector2(2f, 2f);
        face.rt.offsetMax = -face.rt.offsetMin;
        var fill = face.go.AddComponent<Image>();
        fill.raycastTarget = false;
        var button = host.AddComponent<Button>();
        button.targetGraphic = fill;
        var colors = button.colors;
        colors.normalColor = new Color32(26, 45, 47, 255);
        colors.highlightedColor = new Color32(42, 72, 74, 255);
        colors.selectedColor = new Color32(48, 86, 87, 255);
        colors.pressedColor = new Color32(88, 64, 38, 255);
        colors.disabledColor = new Color32(37, 38, 39, 255);
        colors.fadeDuration = .07f;
        button.colors = colors;
        return button;
    }

    private Button BuildConfirmButton(Transform parent)
    {
        var go = NewUI("ConfirmButton", parent);
        var button = AddEventButton(go.go);
        var label = NewText("Label", go.go.transform, 32, FontStyles.Bold, BattleHudTheme.Text, TextAlignmentOptions.Center);
        Stretch(label.rectTransform, Vector2.zero, Vector2.one);
        Loc.Set(label, "다음 층으로");

        button.onClick.AddListener(OnConfirm);
        return button;
    }

    // ============================================================
    // UI 헬퍼
    // ============================================================
    private struct UINode { public GameObject go; public RectTransform rt; }

    private static UINode NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return new UINode { go = go, rt = (RectTransform)go.transform };
    }

    private TMP_Text NewText(string name, Transform parent, float size, FontStyles style, Color color, TextAlignmentOptions align)
    {
        var node = NewUI(name, parent);
        var t = node.go.AddComponent<TextMeshProUGUI>();
        if (_font != null) t.font = _font;
        t.fontSize      = size;
        t.fontStyle     = style;
        t.color         = color;
        t.alignment     = align;
        t.textWrappingMode = TMPro.TextWrappingModes.Normal;
        t.raycastTarget = false;
        return t;
    }

    private static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min; rt.anchorMax = max;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    /// <summary>씬의 기존 TMP 에서 한글 폰트를 확보 (LocationToast 와 동일 방식).</summary>
    private static TMP_FontAsset ResolveFont()
    {
        var anyTmp = FindFirstObjectByType<TMP_Text>(FindObjectsInactive.Include);
        return anyTmp != null ? anyTmp.font : null;
    }

    // ============================================================
    // 블러 — 캡처 텍스처를 셰이더 없이 다단계 다운샘플(바이리니어)로 흐린다
    // ============================================================
    /// <summary>src 를 절반씩 축소(바이리니어 = 2×2 평균)해 소형 RT 로 만든다. RawImage 가 이를 전체 화면으로 업스케일하면 부드러운 블러가 된다.</summary>
    private static RenderTexture BuildBlur(Texture2D src)
    {
        int w = Mathf.Max(1, src.width);
        int h = Mathf.Max(1, src.height);

        RenderTexture cur = RenderTexture.GetTemporary(w, h, 0);
        cur.filterMode = FilterMode.Bilinear;
        Graphics.Blit(src, cur);

        // 최소 변이 ~120px 가 될 때까지 절반씩 (누적 박스 블러)
        while (w > 120 && h > 120)
        {
            w = Mathf.Max(1, w / 2);
            h = Mathf.Max(1, h / 2);
            var next = RenderTexture.GetTemporary(w, h, 0);
            next.filterMode = FilterMode.Bilinear;
            Graphics.Blit(cur, next);
            RenderTexture.ReleaseTemporary(cur);
            cur = next;
        }

        // 표시용 영구 RT 로 복사(임시 RT 는 반납)
        var outRt = new RenderTexture(w, h, 0) { filterMode = FilterMode.Bilinear };
        Graphics.Blit(cur, outRt);
        RenderTexture.ReleaseTemporary(cur);
        return outRt;
    }

    /// <summary>블러 RT 해제 + 배경을 단색 딤으로 되돌림.</summary>
    private void ReleaseBlur()
    {
        if (_blurImage != null) _blurImage.texture = null;
        if (_blurRt != null)
        {
            _blurRt.Release();
            Destroy(_blurRt);
            _blurRt = null;
        }
    }

    protected override void OnOpened() => NarrationPlayer.PlayText(_narrationText, this);

    public override void Close()
    {
        CancelCapture();
        StopNarration();
        base.Close();
    }

    private void StopNarration()
    {
        NarrationPlayer.Stop(this);
        foreach (var choice in _choiceButtons)
            if (choice != null) NarrationPlayer.Stop(choice.GetComponent<NarrationFocus>());
    }

    protected override void OnClosed()
    {
        StopNarration();
        // 닫힐 때 블러 RT 를 반납해 메모리 누수 방지. 다음 열림에서 새로 캡처한다.
        ReleaseBlur();
        if (_blurImage != null) _blurImage.color = DimColor;
    }

    private void OnDestroy()
    {
        CancelCapture();
        ReleaseBlur();
    }
}
