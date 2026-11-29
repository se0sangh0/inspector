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
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class BattleNotebookEntryChecks
{
    private const string Running = "BattleNotebookEntryChecks.Running";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] private sealed class Report
    {
        public int passed, failed;
        public bool scenarioInjected = true;
        public List<string> checks = new(), errors = new();
    }
    private static Report report;
    static BattleNotebookEntryChecks() => EditorApplication.playModeStateChanged += StateChanged;
    public static void RunBatch()
    {
        PlayerSettings.companyName = "CodexValidation";
        PlayerSettings.productName = "InspectorBattleNotebookValidation20261003";
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Running, true);
        SessionState.SetInt(Running + ".Exit", 2);
        EditorApplication.EnterPlaymode();
    }
    private static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            EditorApplication.delayCall += () => new GameObject("Battle Notebook Checks").AddComponent<Runner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(SessionState.GetInt(Running + ".Exit", 2));
        }
    }
    private static void Check(bool ok, string name)
    {
        if (ok) report.passed++; else report.failed++;
        report.checks.Add((ok ? "PASS " : "FAIL ") + name);
    }
    private static object Field(object target, string name) => target.GetType().GetField(name, Private)?.GetValue(target);
    private static void Capture(string text, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) report.errors.Add(text);
    }
    public sealed class Runner : MonoBehaviour
    {
        private IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            report = new Report();
            Application.logMessageReceived += Capture;
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            while (stack.Count > 0)
            {
                object next;
                try
                {
                    var top = stack.Peek();
                    if (!top.MoveNext()) { stack.Pop(); continue; }
                    next = top.Current;
                }
                catch (Exception ex) { report.errors.Add(ex.ToString()); break; }
                if (next is IEnumerator child) stack.Push(child); else yield return next;
            }
            Application.logMessageReceived -= Capture;
            string path = Environment.GetEnvironmentVariable("INSPECTOR_BATTLE_NOTEBOOK_REPORT");
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            SessionState.SetInt(Running + ".Exit", report.failed == 0 && report.errors.Count == 0 ? 0 : 1);
            EditorApplication.ExitPlaymode();
        }
        private IEnumerator Run()
        {
            yield return null;
            TutorialManager.MarkCompleted();
            RunSessionManager.MarkOpeningCompleted();
            RunSessionManager.MarkCombatGuideCompleted();
            Check(RunSessionManager.Instance != null && RunSessionManager.Instance.StartNewRun(), "Isolated run initializes");
            yield return SceneManager.LoadSceneAsync("GamePlayScene");
            for (int i = 0; i < 30; i++) yield return null;
            var node = NodeSystem.Current;
            typeof(NodeSystem).GetProperty("CurrentRoomType").SetValue(node, RoomType.Boss);
            typeof(NodeSystem).GetField("currentRowIndex", Private).SetValue(node, 10);
            typeof(NodeSystem).GetMethod("DispatchByRoomType", Private).Invoke(node, new object[] { RoomType.Boss });
            yield return new WaitForSeconds(1.3f);
            var battle = BattleManager.Instance;
            battle.StopAllCoroutines();
            battle.currentPhase = BattlePhase.PlayerCardPlay;
            LoadingScreen.UncoverInstant();
            var left = FindFirstObjectByType<LeftPanelView>(FindObjectsInactive.Include);
            Check(left != null, "Actual gameplay sidebar exists");
            var button = Field(left, "logButton") as Button;
            Check(button != null && button.targetGraphic != null && button.targetGraphic.raycastTarget, "Existing sidebar click target is retained");
            var label = button.GetComponentInChildren<TMP_Text>(true);
            int imageCount = button.GetComponentsInChildren<Image>(true).Length;
            foreach (Language language in new[] { Language.Korean, Language.English, Language.TraditionalChinese, Language.Korean })
            {
                LocalizationManager.SetLanguage(language);
                yield return null; Canvas.ForceUpdateCanvases(); label.ForceMeshUpdate();
                Check(label.text == Loc.Tr("조사관 수첩"), "Notebook label follows " + language);
                Check(label.preferredWidth <= label.rectTransform.rect.width + 1f, "Notebook label fits its button in " + language);
            }
            Check(button.GetComponentsInChildren<Image>(true).Any(i => i.sprite != null && i.sprite.name == "icon_notebook" && !i.raycastTarget), "Notebook icon preserves pointer access");
            left.enabled = false; left.enabled = true;
            yield return null; Canvas.ForceUpdateCanvases();
            Check(imageCount == button.GetComponentsInChildren<Image>(true).Length, "Re-enabling the sidebar does not duplicate icons");
            int records = RunSessionManager.Instance.Records.Entries.Count;
            string hp = string.Join(",", battle.allies.Select(f => f.CurrentHp)) + "/" + string.Join(",", battle.enemies.Select(e => e.CurrentHp));
            var legacy = FindFirstObjectByType<LogPopup>(FindObjectsInactive.Include);
            button.onClick.Invoke(); yield return null;
            Check(InvestigatorNotebookController.IsOpen, "Existing sidebar button opens the actual investigator notebook");
            Check(GameplayInputGate.IsBlocked, "Notebook blocks gameplay input");
            Check(legacy == null || legacy.GetComponent<CanvasGroup>() == null || legacy.GetComponent<CanvasGroup>().alpha < .01f, "Legacy numeric log remains closed");
            var close = InvestigatorNotebookController.Instance.GetComponentsInChildren<Button>(true).First(b => b.name == "Close");
            close.onClick.Invoke();
            Check(!InvestigatorNotebookController.IsOpen && GameplayInputGate.IsBlocked, "Close hides the notebook and consumes its closing input");
            for (int i = 0; i < 3; i++) yield return null;
            Check(!GameplayInputGate.IsBlocked, "Gameplay input returns after the close guard");
            Check(records == RunSessionManager.Instance.Records.Entries.Count && hp == string.Join(",", battle.allies.Select(f => f.CurrentHp)) + "/" + string.Join(",", battle.enemies.Select(e => e.CurrentHp)), "Reading leaves run records and combat HP unchanged");
            foreach (var phase in new[] { BattlePhase.FirstAction, BattlePhase.SecondAction })
            {
                battle.currentPhase = phase;
                button.onClick.Invoke(); yield return null;
                Check(!InvestigatorNotebookController.IsOpen, "Sidebar notebook entry respects the " + phase + " guard");
            }
            battle.currentPhase = BattlePhase.PlayerCardPlay;
            button.onClick.Invoke(); yield return null;
            Check(InvestigatorNotebookController.IsOpen, "Notebook entry returns during card selection");
            close.onClick.Invoke();
        }
    }
}
