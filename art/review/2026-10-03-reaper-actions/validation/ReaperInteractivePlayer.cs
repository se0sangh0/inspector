using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Standalone player-only harness for direct Reaper skill review.</summary>
public sealed class ReaperInteractivePlayer : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string BundleId = "com.codexvalidation.inspector.reaper20261003";
    private static bool created;

#if !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (created || Application.identifier != BundleId) return;
        created = true;
        Application.runInBackground = true;
        DontDestroyOnLoad(new GameObject("Reaper QA Runner").AddComponent<ReaperInteractivePlayer>().gameObject);
    }
#endif

    private BattleManager battle;
    private EnemyData boss;
    private BattleCardView bossView;
    private bool ready;
    private bool busy;
    private string status = "Preparing";
    private Coroutine castRoutine;
    private Text statusText;
    private Button[] skillButtons;
    private string renderedStatus;
    private bool renderedReady, renderedBusy;

    private void Awake()
    {
        CreateUi();
    }

    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        yield return SetupProductionBossRoom();
        ready = battle != null && boss != null && bossView != null;
        status = ready ? "Ready · GamePlayScene connected" : "Setup failed · check Console";
    }

    private IEnumerator SetupProductionBossRoom()
    {
        status = "Waiting for first player update";
        yield return null;
        status = "Creating isolated QA party";
        TutorialManager.MarkCompleted();
        RunSessionManager.MarkOpeningCompleted();
        RunSessionManager.MarkCombatGuideCompleted();
        if (RunSessionManager.Instance == null || !RunSessionManager.Instance.StartNewRun())
        {
            status = "StartNewRun failed";
            yield break;
        }

        status = "Loading GamePlayScene";
        yield return SceneManager.LoadSceneAsync("GamePlayScene");
        status = "Preparing boss room";
        for (int frame = 0; frame < 30; frame++) yield return null;
        var node = NodeSystem.Current;
        if (node == null) { status = "NodeSystem missing"; yield break; }
        var roomProperty = typeof(NodeSystem).GetProperty("CurrentRoomType", Private | BindingFlags.Public);
        roomProperty?.GetSetMethod(true)?.Invoke(node, new object[] { RoomType.Boss });
        typeof(NodeSystem).GetField("currentRowIndex", Private)?.SetValue(node, 10);
        InvokePrivate(node, "DispatchByRoomType", RoomType.Boss);
        status = "Waiting for boss spawn";
        yield return new WaitForSeconds(1.3f);

        battle = BattleManager.Instance;
        if (battle == null) { status = "BattleManager missing"; yield break; }
        battle.StopAllCoroutines();
        LoadingScreen.UncoverInstant();
        boss = battle.enemies?.FirstOrDefault(enemy => enemy != null && enemy.id == "enemy_reaper_boss");
        if (boss == null) { status = "Reaper EnemyData missing"; yield break; }
        bossView = FindObjectsByType<BattleCardView>(FindObjectsSortMode.None).FirstOrDefault(view => view.Enemy == boss);
        if (bossView == null) { status = "Reaper EnemyObject View missing"; yield break; }

        foreach (var ally in battle.allies ?? Enumerable.Empty<FellowData>())
        {
            ally.maxHp = 500;
            ally.CurrentHp = 500;
            ally.shield = 0;
        }
    }

    private void Update()
    {
        if (statusText == null || skillButtons == null) return;
        bool changed = status != renderedStatus || ready != renderedReady || busy != renderedBusy;
        if (!changed) return;
        renderedStatus = status;
        renderedReady = ready;
        renderedBusy = busy;
        statusText.text = status;
        foreach (var button in skillButtons) button.interactable = ready && !busy;
    }

    private void CreateUi()
    {
        var canvasObject = new GameObject("Reaper QA Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = .5f;

        var panel = new GameObject("Reaper QA Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvasObject.transform, false);
        var panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f); panelRect.anchorMax = new Vector2(0f, 1f); panelRect.pivot = new Vector2(0f, 1f); panelRect.anchoredPosition = new Vector2(12f, -12f); panelRect.sizeDelta = new Vector2(650f, 112f);
        var panelImage = panel.GetComponent<Image>(); panelImage.color = new Color(0.04f, 0.05f, 0.07f, .94f); panelImage.raycastTarget = true;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        CreateText(panel.transform, "REAPER QA - separate test profile", font, new Vector2(12f, -8f), new Vector2(626f, 24f), 18);
        statusText = CreateText(panel.transform, status, font, new Vector2(12f, -36f), new Vector2(626f, 22f), 14);
        string[] labels = { "Swing", "Summon", "Harvest", "Teleport" };
        skillButtons = new Button[labels.Length];
        for (int index = 0; index < labels.Length; index++)
        {
            var buttonObject = new GameObject(labels[index], typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(panel.transform, false);
            var rect = buttonObject.GetComponent<RectTransform>(); rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = new Vector2(0f, 1f); rect.pivot = new Vector2(0f, 1f); rect.anchoredPosition = new Vector2(12f + index * 157f, -68f); rect.sizeDelta = new Vector2(145f, 34f);
            var image = buttonObject.GetComponent<Image>(); image.color = new Color(.16f, .19f, .24f, 1f); image.raycastTarget = true;
            var button = buttonObject.GetComponent<Button>(); int capturedIndex = index; button.onClick.AddListener(() => DrawSkillButton(capturedIndex)); button.targetGraphic = image; skillButtons[index] = button;
            CreateText(button.transform, labels[index], font, Vector2.zero, Vector2.zero, 14, true);
        }
        Update();
    }

    private static Text CreateText(Transform parent, string value, Font font, Vector2 position, Vector2 size, int fontSize, bool centered = false)
    {
        var textObject = new GameObject("Text", typeof(RectTransform), typeof(Text)); textObject.transform.SetParent(parent, false);
        var rect = textObject.GetComponent<RectTransform>(); rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = new Vector2(0f, 1f); rect.pivot = new Vector2(0f, 1f); rect.anchoredPosition = position; rect.sizeDelta = size == Vector2.zero ? new Vector2(145f, 34f) : size;
        var text = textObject.GetComponent<Text>(); text.font = font; text.text = value; text.fontSize = fontSize; text.color = Color.white; text.alignment = centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft; text.raycastTarget = false; return text;
    }

    private void DrawSkillButton(int index)
    {
        if (!ready || busy) return;
        castRoutine = StartCoroutine(CastSkill(index));
    }

    private IEnumerator CastSkill(int index)
    {
        busy = true;
        foreach (var ally in battle.allies ?? Enumerable.Empty<FellowData>())
        {
            ally.isDead = false;
            ally.maxHp = 500;
            ally.CurrentHp = 500;
            ally.shield = 0;
        }
        if (index == 2) boss.CurrentHp = 350;
        if (boss.skillIds == null || boss.skillIds.Length <= index)
        {
            status = "Skill ID missing";
            busy = false;
            yield break;
        }

        var database = EnemySkillDatabase.Instance;
        var skill = database == null ? null : database.GetSkill(boss.skillIds[index]);
        var method = typeof(BattleManager).GetMethod("ExecuteEnemySkillCast", Private);
        if (skill == null || method == null)
        {
            status = "Skill or ExecuteEnemySkillCast missing";
            busy = false;
            yield break;
        }
        status = "Casting · " + boss.skillIds[index];
        var routine = (IEnumerator)method.Invoke(battle, new object[] { boss, skill });
        yield return battle.StartCoroutine(routine);
        yield return new WaitForSeconds(1f);
        status = "Done · Idle return check window";
        busy = false;
        castRoutine = null;
    }

    private static object InvokePrivate(object target, string methodName, params object[] arguments)
    {
        var method = target.GetType().GetMethod(methodName, Private);
        if (method == null) throw new MissingMethodException(target.GetType().Name, methodName);
        return method.Invoke(target, arguments);
    }
}
