using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class BattleHudLayoutChecks
{
    private const string Running = "BattleHudLayoutChecks.Running";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] private sealed class Report { public int passed, failed; public List<string> checks = new(), errors = new(); public List<string> unverified = new(); }
    private static Report report;
    static BattleHudLayoutChecks() => EditorApplication.playModeStateChanged += StateChanged;
    public static void RunBatch()
    {
        PlayerSettings.companyName = "CodexValidation";
        PlayerSettings.productName = "InspectorBattleHudValidation20261003";
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Running, true); SessionState.SetInt(Running + ".Exit", 2); EditorApplication.EnterPlaymode();
    }
    private static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += () => new GameObject("Battle HUD Checks").AddComponent<Runner>();
        else if (state == PlayModeStateChange.EnteredEditMode) { SessionState.SetBool(Running, false); EditorApplication.Exit(SessionState.GetInt(Running + ".Exit", 2)); }
    }
    private static void Check(bool ok, string name) { if (ok) report.passed++; else report.failed++; report.checks.Add((ok ? "PASS " : "FAIL ") + name); }
    private static object Field(object target, string name) => target?.GetType().GetField(name, Private)?.GetValue(target);
    private static void Capture(string text, string trace, LogType type) { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) report.errors.Add(text); }

    public sealed class Runner : MonoBehaviour
    {
        private IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject); report = new Report(); Application.logMessageReceived += Capture;
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            while (stack.Count > 0) { object next; try { var top = stack.Peek(); if (!top.MoveNext()) { stack.Pop(); continue; } next = top.Current; } catch (Exception ex) { report.errors.Add(ex.ToString()); break; } if (next is IEnumerator child) stack.Push(child); else yield return next; }
            Application.logMessageReceived -= Capture;
            var path = Environment.GetEnvironmentVariable("INSPECTOR_BATTLE_HUD_CHECK_REPORT"); if (!string.IsNullOrEmpty(path)) File.WriteAllText(path, JsonUtility.ToJson(report, true));
            SessionState.SetInt(Running + ".Exit", report.failed == 0 && report.errors.Count == 0 ? 0 : 1); EditorApplication.ExitPlaymode();
        }
        private IEnumerator Run()
        {
            yield return null; TutorialManager.MarkCompleted(); RunSessionManager.MarkOpeningCompleted(); RunSessionManager.MarkCombatGuideCompleted();
            Check(RunSessionManager.Instance != null && RunSessionManager.Instance.StartNewRun(), "isolated run initializes");
            yield return SceneManager.LoadSceneAsync("GamePlayScene"); for (int i = 0; i < 30; i++) yield return null;
            var node = NodeSystem.Current; if (node == null) { report.unverified.Add("boss-room injection: NodeSystem missing"); yield break; }
            typeof(NodeSystem).GetProperty("CurrentRoomType").SetValue(node, RoomType.Boss); typeof(NodeSystem).GetField("currentRowIndex", Private).SetValue(node, 10); typeof(NodeSystem).GetMethod("DispatchByRoomType", Private).Invoke(node, new object[] { RoomType.Boss });
            yield return new WaitForSeconds(1.3f); var battle = BattleManager.Instance; if (battle == null) { report.unverified.Add("HUD runtime: BattleManager missing"); yield break; }
            battle.StopAllCoroutines(); battle.currentPhase = BattlePhase.PlayerCardPlay; LoadingScreen.UncoverInstant(); yield return null; Canvas.ForceUpdateCanvases();
            var left = FindFirstObjectByType<LeftPanelView>(FindObjectsInactive.Include); var main = GameObject.Find("GamePlayScene_RightMainArea")?.transform as RectTransform;
            Check(left != null, "actual sidebar exists"); Check(main != null, "actual right battle area exists");
            var log = left == null ? null : Field(left, "logButton") as Button; Check(log != null && log.targetGraphic != null && log.targetGraphic.raycastTarget, "existing sidebar button remains clickable");
            var cardArea = main == null ? null : main.Find("CardArea") as RectTransform; var cards = cardArea == null ? Array.Empty<StackCardController>() : cardArea.GetComponentsInChildren<StackCardController>(true); Check(cards.Length == 4, "draw leaves four hand card slots");
            Check(cards.All(c => c != null && c.GetComponentInChildren<Graphic>(true) != null), "hand cards retain graphic bindings");
            var turn = main == null ? null : main.Find("StatusArea/MyStatus/StackBar/Row_3_Boxes/Turn_Button")?.GetComponent<Button>(); Check(turn != null && turn.interactable, "turn-end button remains interactable in PlayerCardPlay");
            var raycaster = main == null ? null : main.GetComponentInParent<GraphicRaycaster>(); Check(raycaster != null, "battle canvas has GraphicRaycaster");
            var costTexts = Field(PlayerRoleCost.Instance, "_costTexts") as TMP_Text[];
            Check(costTexts != null && costTexts.Length == 3 && costTexts.All(t => t != null), "all three live stack text bindings survive");
            Check(cards.All(c => c.owner != null && c.numberText.text == (c.currentNumber > 0 ? "+" : "") + c.currentNumber), "drawn values and owners match the real hand data");
            foreach (var card in cards)
            {
                Check(FitsScreen((RectTransform)card.transform), "card remains inside screen: " + card.name);
                var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, card.transform.position) };
                var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
                Check(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<StackCardController>() == card, "pointer reaches the actual card button: " + card.name);
            }
            if (cards.Length > 0)
            {
                var first = cards[0]; var cardButton = first.GetComponent<Button>(); var before = first.transform.localScale;
                int[] stacks = Enumerable.Range(0, 3).Select(i => PlayerRoleCost.Instance.GetAmount((StackType)i)).ToArray();
                cardButton.onClick.Invoke(); yield return new WaitForSeconds(.2f);
                Check(first.isSelected && GameManager.Instance.SelectedOrder.Contains(first), "actual click adds the card to selection order");
                cardButton.onClick.Invoke(); yield return new WaitForSeconds(.2f);
                Check(!first.isSelected && !GameManager.Instance.SelectedOrder.Contains(first), "second click removes the card from selection order");
                Check((first.transform.localScale - before).sqrMagnitude < .01f, "selection restores the original scale");
                Check(stacks.SequenceEqual(Enumerable.Range(0, 3).Select(i => PlayerRoleCost.Instance.GetAmount((StackType)i))), "deselect restores the live role stacks");
            }
            var toggle = left.GetComponentInChildren<LeftPanelToggle>(true);
            Check(!(bool)typeof(LeftPanelToggle).GetMethod("IsAnyBlockingPanelOpen", Private).Invoke(toggle, null), "closed inactive popups do not block the sidebar toggle");
            foreach (var cg in (List<CanvasGroup>)Field(toggle, "_blockCgs"))
                if (cg != null && cg.alpha > .5f) report.checks.Add("OBS toggle blocker: " + cg.name + " active=" + cg.gameObject.activeInHierarchy);
            var tabGroup = (CanvasGroup)Field(toggle, "_tabGroup");
            Check(tabGroup.blocksRaycasts && tabGroup.interactable && tabGroup.alpha > .99f, "sidebar tab stays visible and accepts pointer input");
            var leftBefore = left.transform.position; var mainBefore = main.rect.width;
            toggle.Toggle(); yield return new WaitForSeconds(.35f); Canvas.ForceUpdateCanvases();
            Check(main.rect.width > mainBefore && cards.All(c => FitsScreen((RectTransform)c.transform)), "collapsing expands the stage and keeps the hand onscreen");
            toggle.Toggle(); yield return new WaitForSeconds(.35f); Canvas.ForceUpdateCanvases();
            Check((left.transform.position - leftBefore).sqrMagnitude < .01f && Mathf.Abs(main.rect.width - mainBefore) < .1f, "sidebar round trip restores both layouts");
            foreach (var accordion in left.GetComponentsInChildren<AccordionController>(true))
            {
                if (!accordion.gameObject.activeInHierarchy) continue;
                accordion.SetOpen(true, true); yield return null; Canvas.ForceUpdateCanvases();
                if (accordion.contentPanel.childCount > 0)
                    Check(accordion.IsOpened && accordion.contentPanel.rect.height > 0, "retained detail section expands: " + accordion.name);
                else Check(accordion.IsOpened, "empty legacy section still toggles: " + accordion.name);
                accordion.SetOpen(false, true);
            }
            foreach (var actor in FindObjectsByType<BattleCardView>(FindObjectsSortMode.None))
            {
                var hp = Field(actor, "hpScoreText") as TMP_Text; var bar = Field(actor, "hpSlider") as Slider;
                hp.ForceMeshUpdate(); var glyphs = hp.textBounds;
                float top = hp.rectTransform.TransformPoint(new Vector3(0, glyphs.max.y, 0)).y;
                var br = (RectTransform)bar.transform; float bottom = br.TransformPoint(new Vector3(0, br.rect.yMin, 0)).y;
                Check(top < bottom, "HP number is below its bar: " + actor.name);
                if (actor.Enemy != null && actor.Enemy.tier == EnemyTier.Boss)
                {
                    var name = Field(actor, "nameText") as TMP_Text; name.ForceMeshUpdate();
                    float textBottom = name.rectTransform.TransformPoint(new Vector3(0, name.textBounds.min.y, 0)).y;
                    Check(name.gameObject.activeSelf && textBottom > actor.GetComponent<SpriteRenderer>().bounds.max.y, "boss name is visible above the idle sprite");
                }
            }
            foreach (var lang in new[] { Language.Korean, Language.English, Language.TraditionalChinese })
            {
                LocalizationManager.SetLanguage(lang); yield return null; Canvas.ForceUpdateCanvases();
                var label = log.GetComponentInChildren<TMP_Text>(true); label.ForceMeshUpdate();
                Check(label.text == Loc.Tr("조사관 수첩") && !label.isTextOverflowing, "notebook label translates and fits in " + lang);
                log.onClick.Invoke(); yield return null;
                Check(InvestigatorNotebookController.IsOpen && GameplayInputGate.IsBlocked, "notebook opens and blocks card input in " + lang);
                var first = cards[0]; first.GetComponent<Button>().onClick.Invoke();
                Check(!first.isSelected, "reading blocks hand selection in " + lang);
                var close = InvestigatorNotebookController.Instance.GetComponentsInChildren<Button>(true).First(b => b.name == "Close");
                close.onClick.Invoke(); for (int i = 0; i < 3; i++) yield return null;
                Check(!InvestigatorNotebookController.IsOpen && !GameplayInputGate.IsBlocked, "closing restores battle input in " + lang);
            }
            LocalizationManager.SetLanguage(Language.Korean);
        }
        private static bool FitsScreen(RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var canvas = rect.GetComponentInParent<Canvas>(); var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return corners.All(c => { var p = RectTransformUtility.WorldToScreenPoint(camera, c); return p.x >= -1 && p.y >= -1 && p.x <= Screen.width + 1 && p.y <= Screen.height + 1; });
        }
    }
}
