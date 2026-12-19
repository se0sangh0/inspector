// ============================================================
// Log/RunReportPanel.cs
// 탐사 보고서 — 클리어/전멸 요약 + 다음 탐사·타이틀 선택 (P0-05)
// ============================================================
//
// [이 파일이 하는 일]
//   런 종료(보스 클리어/전멸) 직후 후면을 어둡게 딤 처리하고
//   이번 런의 요약 보고서 한 장을 표시합니다.
//   [확인] 클릭 시 런을 한 번만 정산·초기화(FinalizeRun)한 뒤,
//   사전 플레이 감사 화면을 거쳐 다음 탐사·타이틀 선택 화면을 보여 줍니다.
//
// [계약 — 16-A §5 탐사 보고서 / 16-B §4 마감과 영속 경계]
//   - 보고서는 이미 적용한 사건·재화·소실을 요약할 뿐 결과를 다시 적용하지 않는다.
//   - 확인 버튼 하나로 출력을 완료한다.
//   - 확인 뒤 런을 한 번만 정산·초기화하고 감사 화면을 표시한다.
//   - 감사 화면의 [계속] 뒤 다음 탐사·타이틀 선택 화면을 표시한다.
//   - 다음 탐사는 본 런 1층으로, 타이틀은 타이틀 화면으로 이동한다.
//   - 감사 화면에는 감사 문구와 [계속]만 표시한다.
//   - 정답·오답·도덕 판정을 표시하지 않는다.
//
// [문안 — 16-E §3 T0 초안 (프로토타입 임시 문안, 16 §4 허용)]
//   제 N차 정기 탐사 · 보고 / 탐사 구역 / 도달 구역 / 기록 요약 / 획득 영혼석 / 비고.
//   N·도달 구역·요약·영혼석은 런 기록에서 자동 삽입한다.
//
// 사용:
//   RunReportPanel.Show(result, onConfirmed, onNextExploration, onTitle);
//   - onConfirmed : 보고서 확인 클릭 시 정확히 1회 (FinalizeRun 을 여기서 호출)
//   - onNext/onTitle : 각 선택 시 씬 전환
//   - 씬 배치 불필요 (자체 생성, DontDestroyOnLoad). 최상단 오버레이.
// ============================================================

using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class RunReportPanel : MonoBehaviour
{
    public static RunReportPanel Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance._group != null
        && Instance._group.isActiveAndEnabled && Instance._group.blocksRaycasts && Instance._group.alpha > 0f;

    private CanvasGroup _group;
    private GameObject  _reportStage, _thanksStage, _choiceStage;
    private TMP_Text    _reportTitle, _reportText;
    private System.Action _onConfirmed, _onNext, _onTitle;
    private bool _confirmed; // 확인 1회 가드 (연타로 FinalizeRun 이 두 번 불리지 않게)

    private static readonly Color Ink   = new Color(0.90f, 0.87f, 0.80f, 1f);
    private static readonly Color Gold  = new Color(1f, 0.84f, 0.40f, 1f);

    public static void ShowForCurrentRun(RunResult result)
    {
        Show(result,
            () => RunSessionManager.Instance?.FinalizeRun(result),
            StartNextExploration,
            () => SceneTransition.Go("GameStartScene"));
    }

    private static void StartNextExploration()
    {
        if (RunSessionManager.Instance != null && RunSessionManager.Instance.StartNewRun())
            UnityEngine.SceneManagement.SceneManager.LoadScene("GamePlayScene");
        else
        {
            Debug.LogError("[RunReportPanel] 새 런 초기화 실패 — 타이틀로 복귀");
            SceneTransition.Go("GameStartScene");
        }
    }

    public static void Show(RunResult result, System.Action onConfirmed, System.Action onNextExploration, System.Action onTitle)
    {
        Ensure();
        Instance._Show(result, onConfirmed, onNextExploration, onTitle);
    }

    private static void Ensure()
    {
        if (Instance != null) return;
        new GameObject("RunReportPanel").AddComponent<RunReportPanel>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Build();
    }

    private void OnEnable() => CoreClueCollectionPanel.RefreshReadingEntryLayer();

    private void OnDisable()
    {
        CoreClueCollectionPanel.RefreshReadingEntryLayer();
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        CoreClueCollectionPanel.RefreshReadingEntryLayer();
    }

    private void _Show(RunResult result, System.Action onConfirmed, System.Action onNext, System.Action onTitle)
    {
        _onConfirmed = onConfirmed;
        _onNext      = onNext;
        _onTitle     = onTitle;
        _confirmed   = false;

        // 보고서 텍스트는 지금(FinalizeRun 전) 시점의 기록으로 만든다 —
        // 확인 시 FinalizeRun 이 Records·영혼석을 초기화해도 표시 내용은 유지된다.
        var session = RunSessionManager.Instance;
        var records = session != null ? session.Records : null;
        int runNumber = session != null ? session.CurrentRunNumber : 1;
        int soul = records != null ? records.SoulstoneGained : 0;
        Loc.Bind(_reportTitle, () => Loc.Tr("제 {0}차 정기 탐사 보고", runNumber));
        Loc.Bind(_reportText, () => BuildReportText(result, records, soul));

        _reportStage.SetActive(true);
        _thanksStage.SetActive(false);
        _choiceStage.SetActive(false);
        Loc.Localize(_reportStage); // 정적 라벨(확인 버튼 등)을 현재 언어로 (본문은 이미 Tr 완료)
        _group.alpha = 1f;
        _group.interactable = true;
        _group.blocksRaycasts = true;
        FocusCurrentStage();
        CoreClueCollectionPanel.RefreshReadingEntryLayer();
        if (result == RunResult.Victory)
            NarrationPlayer.PlaySequence(this, NarrationCatalog.FindId("임무 완수"), NarrationCatalog.FindId("그들은 무엇을 지키고 있었나."));
        else
            NarrationPlayer.PlayText("임무 실패", this);
    }

    internal void FocusCurrentStage()
    {
        var stage = _reportStage.activeSelf ? _reportStage : (_thanksStage.activeSelf ? _thanksStage : _choiceStage);
        GameplayInputGate.FocusFirst(stage.transform);
    }

    // ── 확인 → FinalizeRun 1회 → 선택 화면 ──
    private void OnConfirm()
    {
        if (GameplayInputGate.IsBlocked) return;
        if (!_reportStage.activeSelf || _confirmed) return; // 연타·단계 중복 차단
        NarrationPlayer.Stop(this);
        _confirmed = true;
        _onConfirmed?.Invoke();         // 런 정산·초기화 (완료 런 수 +1)
        _reportStage.SetActive(false);
        _thanksStage.SetActive(true);
        _choiceStage.SetActive(false);
        FocusCurrentStage();
        Loc.Localize(_thanksStage);     // 감사 문구와 계속 라벨을 현재 언어로
    }

    private void OnThanksContinue()
    {
        if (GameplayInputGate.IsBlocked) return;
        if (!_confirmed || !_thanksStage.activeSelf) return;
        _thanksStage.SetActive(false);
        _choiceStage.SetActive(true);
        FocusCurrentStage();
        Loc.Localize(_choiceStage);     // 다음 탐사/타이틀/안내 라벨을 현재 언어로
    }

    private void OnNext()
    {
        if (GameplayInputGate.IsBlocked) return;
        if (!_choiceStage.activeSelf) return;
        var cb = _onNext;
        Hide();
        cb?.Invoke();                   // 다음 탐사 (StartNewRun → GamePlayScene)
    }

    private void OnTitle()
    {
        if (GameplayInputGate.IsBlocked) return;
        if (!_choiceStage.activeSelf) return;
        var cb = _onTitle;
        Hide();
        cb?.Invoke();                   // 타이틀 화면
    }

    private void Hide()
    {
        NarrationPlayer.Stop(this);
        _group.alpha = 0f;
        _group.interactable = false;
        _group.blocksRaycasts = false;
        _reportStage.SetActive(false);
        _thanksStage.SetActive(false);
        _choiceStage.SetActive(false);
        CoreClueCollectionPanel.RefreshReadingEntryLayer();
    }

    // ── 보고서 문안 생성 (16-E §3 템플릿 + 기록 자동 삽입) ──
    private static string BuildReportText(RunResult result, RunRecord records, int soul)
    {

        // 기록 집계
        int battles = 0, choices = 0, recruits = 0, recoveries = 0, observations = 0, reached = 0;
        bool cleared = result == RunResult.Victory;
        if (records != null)
        {
            foreach (var e in records.Entries)
            {
                switch (e.type)
                {
                    case RunRecordType.BattleResolved:      battles++;    break;
                    case RunRecordType.ChoiceResolved:      choices++;    break;
                    case RunRecordType.RecruitmentResolved: recruits++;   break;
                    case RunRecordType.RecoveryResolved:    recoveries++; break;
                }
                if (e.floor > reached) reached = e.floor;
                // 현장 관찰 — 사후 관찰 문장이 기록에 포함됐는지로 카운트
                foreach (var line in e.lines)
                    if (line.Key.StartsWith("주변 탐색 결과")) { observations++; break; }
            }
        }

        string zone = cleared ? Loc.Tr("성소") : (reached > 0 ? Loc.Tr("제 {0}구역", reached) : Loc.Tr("미상"));

        var sb = new StringBuilder();
        sb.Append("<b><color=#E8CA90>").Append(Loc.Tr("결과: {0}", cleared ? Loc.Tr("임무 완수") : Loc.Tr("임무 실패"))).AppendLine("</color></b>");
        sb.AppendLine(Loc.Tr("탐사 구역: 야생림—협곡—경작지—성소"));
        sb.AppendLine(Loc.Tr("도달 구역: {0}", zone));
        sb.AppendLine(Loc.Tr("기록 요약: 전투 {0}건, 사건 {1}건, 정비/회복 {2}건, 현장 관찰 {3}건 확인.", battles, choices, recoveries, observations));
        if (recruits > 0) sb.AppendLine(Loc.Tr("          동료 편성 변동 {0}건.", recruits));
        sb.Append("<b>").Append(Loc.Tr("획득 영혼석: {0}개", soul)).Append("</b>");
        if (cleared)
        {
            sb.AppendLine().AppendLine();
            sb.Append("<color=#D7C5A6>").Append(Loc.Tr("그들은 무엇을 지키고 있었나.")).Append("</color>");
        }
        return sb.ToString();
    }

    // ── UI 구성 (런타임 자체 생성) ──
    private void Build()
    {
        var canvasGo = new GameObject("ReportCanvas", typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode  = RenderMode.ScreenSpaceOverlay;
        ResponsiveUi.Configure(canvas);
        canvas.sortingOrder = 10050; // BattleResultScreen(9990)·관찰(10000) 위
        _group = canvasGo.GetComponent<CanvasGroup>();
        _group.alpha = 0f; _group.blocksRaycasts = false;

        var font = TMP_Settings.defaultFontAsset;

        // 후면 어둡게 딤 (16-A §5: 후면 어둡게 처리)
        var dim = NewImage("Dim", canvasGo.transform);
        Stretch(dim.rectTransform);
        dim.sprite = FieldGuideArt.Desk;
        dim.color = dim.sprite != null ? new Color(.72f, .76f, .73f) : BattleHudTheme.Background;
        dim.raycastTarget = true;

        // ── Stage 1: 보고서 ──
        _reportStage = NewUI("ReportStage", canvasGo.transform);
        Stretch((RectTransform)_reportStage.transform);

        var paper = NewFolio(_reportStage.transform, .11f, .93f, .67f);
        _reportTitle = NewText("ReportTitle", paper.transform, "", font, 50, BattleHudTheme.Text, FontStyles.Bold);
        FieldGuideArt.Place(_reportTitle.rectTransform, .065f, .818f, .935f, .946f);
        _reportTitle.alignment = TextAlignmentOptions.MidlineLeft;

        var rule = NewImage("Rule", paper.transform);
        FieldGuideArt.Place(rule.rectTransform, .065f, .805f, .935f, .808f);
        rule.color = BattleHudTheme.Bronze;
        rule.raycastTarget = false;

        _reportText = NewText("Report", paper.transform, "", font, 34, Ink, FontStyles.Normal);
        FieldGuideArt.Place(_reportText.rectTransform, .065f, .15f, .935f, .76f);
        _reportText.alignment = TextAlignmentOptions.TopLeft;
        _reportText.textWrappingMode = TextWrappingModes.Normal;
        _reportText.enableAutoSizing = true;
        _reportText.fontSizeMin = 26f;
        _reportText.fontSizeMax = 34f;
        _reportText.lineSpacing = 8f;
        _reportText.paragraphSpacing = 18f;

        var confirmBtn = NewButton("ConfirmButton", paper.transform, "확인", font, new Vector2(0, 34));
        confirmBtn.onClick.AddListener(OnConfirm);

        // ── Stage 2: 사전 플레이 감사 ──
        _thanksStage = NewUI("ThanksStage", canvasGo.transform);
        Stretch((RectTransform)_thanksStage.transform);

        var thanksPaper = NewFolio(_thanksStage.transform, .26f, .74f);
        var thanksText = NewText("ThanksText", thanksPaper.transform, "", font, 48, BattleHudTheme.Text, FontStyles.Bold);
        FieldGuideArt.Place(thanksText.rectTransform, .10f, .31f, .90f, .83f);
        thanksText.alignment = TextAlignmentOptions.Center;
        thanksText.textWrappingMode = TextWrappingModes.Normal;
        Loc.Set(thanksText, "사전 플레이 참여해주셔서 감사합니다");

        var thanksContinueBtn = NewButton("ThanksContinueButton", thanksPaper.transform, "계속", font, new Vector2(0, 34));
        thanksContinueBtn.onClick.AddListener(OnThanksContinue);

        // ── Stage 3: 다음 탐사 / 타이틀 선택 ──
        _choiceStage = NewUI("ChoiceStage", canvasGo.transform);
        Stretch((RectTransform)_choiceStage.transform);

        var choicePaper = NewFolio(_choiceStage.transform, .31f, .69f);
        var prompt = NewText("Prompt", choicePaper.transform, "다음 행동을 선택하십시오", font, 34, Ink, FontStyles.Bold);
        var ptr = (RectTransform)prompt.transform;
        ptr.anchorMin = ptr.anchorMax = new Vector2(0.5f, 0.5f); ptr.pivot = new Vector2(0.5f, 0.5f);
        FieldGuideArt.Place(ptr, .06f, .55f, .94f, .83f);
        prompt.alignment = TextAlignmentOptions.Center;
        Loc.Set(prompt, "다음 행동을 선택하십시오");

        var nextBtn = NewButton("NextButton", choicePaper.transform, "다음 탐사", font, new Vector2(-144, -42));
        ((RectTransform)nextBtn.transform).anchorMin = ((RectTransform)nextBtn.transform).anchorMax = new Vector2(0.5f, 0.5f);
        nextBtn.onClick.AddListener(OnNext);

        var titleBtn = NewButton("TitleButton", choicePaper.transform, "타이틀", font, new Vector2(144, -42));
        ((RectTransform)titleBtn.transform).anchorMin = ((RectTransform)titleBtn.transform).anchorMax = new Vector2(0.5f, 0.5f);
        titleBtn.onClick.AddListener(OnTitle);

        _reportStage.SetActive(false);
        _thanksStage.SetActive(false);
        _choiceStage.SetActive(false);
    }

    // ── 헬퍼 (BattleResultScreen 스타일) ──
    private static GameObject NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }
    private Image NewFolio(Transform parent, float bottom, float top, float right = .61f)
    {
        var folio = NewImage("Paper", parent);
        FieldGuideArt.Place(folio.rectTransform, .055f, bottom, right, top);
        FieldGuideArt.Frame(folio);
        folio.raycastTarget = false;
        return folio;
    }

    private Image NewImage(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        return go.GetComponent<Image>();
    }
    private TMP_Text NewText(string name, Transform parent, string text, TMP_FontAsset font, float size, Color color, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style;
        t.raycastTarget = false;
        return t;
    }
    private Button NewButton(string name, Transform parent, string label, TMP_FontAsset font, Vector2 anchoredPos)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0.5f, 0f); rt.anchorMax = new Vector2(0.5f, 0f); rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(240, 64); rt.anchoredPosition = anchoredPos;
        var img = go.GetComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        BattleHudTheme.ApplyButton(btn);
        var lt = NewText(name + "Label", go.transform, label, font, 28, Gold, FontStyles.Bold);
        Stretch((RectTransform)lt.transform); lt.alignment = TextAlignmentOptions.Center;
        Loc.Set(lt, label);
        return btn;
    }
    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }
}
