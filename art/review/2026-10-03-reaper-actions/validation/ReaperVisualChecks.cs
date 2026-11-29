using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class ReaperVisualChecks
{
    const string Running = "ReaperVisualChecks.Running";
    const string Interactive = "ReaperVisualChecks.Interactive";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] class Result { public bool scenarioInjected = true, normalTenFloorCompletion = false; public int passed, failed; public List<string> checks = new(), errors = new(), observations = new(); }
    static Result report;
    static ReaperVisualChecks() { EditorApplication.playModeStateChanged += StateChanged; }

    public static void RunBatch() { Begin(false); }
    public static void OpenInteractive() { Begin(true); }
    static void Begin(bool interactive)
    {
        PlayerSettings.companyName = "CodexValidation";
        PlayerSettings.productName = "InspectorReaperValidation20261003";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.codexvalidation.inspector.reaper20261003");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Running, true);
        SessionState.SetBool(Interactive, interactive);
        SessionState.SetInt(Running + ".Exit", 2);
        EditorApplication.EnterPlaymode();
    }
    static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            EditorApplication.delayCall += () => new GameObject("Reaper Visual QA").AddComponent<Runner>();
        else if (state == PlayModeStateChange.EnteredEditMode && !SessionState.GetBool(Interactive, false))
        { SessionState.SetBool(Running, false); EditorApplication.Exit(SessionState.GetInt(Running + ".Exit", 2)); }
    }
    static void Check(bool value, string name)
    {
        if (value) report.passed++; else report.failed++;
        report.checks.Add((value ? "PASS " : "FAIL ") + name);
    }
    static object CallPrivate(object target, string name, params object[] args)
    { return target.GetType().GetMethod(name, Private).Invoke(target, args); }
    static void RecordLog(string text, string trace, LogType type)
    { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) report.errors.Add(text); }
    static string ReportPath => Environment.GetEnvironmentVariable("INSPECTOR_REAPER_RUNTIME_REPORT") ??
        Path.GetFullPath("_ReaperRuntimeReport.json");

    public sealed class Runner : MonoBehaviour
    {
        BattleManager battle;
        EnemyData boss;
        BattleCardView view;
        BattleCardSprites visuals;
        SpriteRenderer bossRenderer;
        Animator animator;
        bool ready, busy;
        string currentSkill;
        float castStarted;
        readonly List<string> damageSprites = new();
        readonly List<float> damageTimes = new();

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            report = new Result();
            Application.logMessageReceived += RecordLog;
            yield return Guard(Setup());
            if (SessionState.GetBool(Interactive, false))
            { ready = report.failed == 0 && report.errors.Count == 0; Save(); yield break; }
            if (report.failed == 0 && report.errors.Count == 0) yield return Guard(CheckActions());
            Save();
            Application.logMessageReceived -= RecordLog;
            EditorApplication.ExitPlaymode();
        }
        IEnumerator Guard(IEnumerator root)
        {
            var stack = new Stack<IEnumerator>(); stack.Push(root);
            float started = Time.realtimeSinceStartup;
            while (stack.Count > 0)
            {
                object next = null; bool move = false;
                try
                {
                    if (Time.realtimeSinceStartup - started > 90) throw new TimeoutException("Reaper QA exceeded 90 seconds.");
                    move = stack.Peek().MoveNext();
                    if (move) next = stack.Peek().Current;
                }
                catch (Exception exception) { report.errors.Add(exception.ToString()); yield break; }
                if (!move) { stack.Pop(); continue; }
                if (next is IEnumerator child) stack.Push(child);
                else yield return next;
            }
        }
        IEnumerator Setup()
        {
            yield return null;
            TutorialManager.MarkCompleted();
            RunSessionManager.MarkOpeningCompleted();
            RunSessionManager.MarkCombatGuideCompleted();
            Check(RunSessionManager.Instance != null, "RunSession bootstrap");
            if (RunSessionManager.Instance == null) yield break;
            Check(RunSessionManager.Instance.StartNewRun(), "Isolated QA party initialization");
            yield return SceneManager.LoadSceneAsync("GamePlayScene");
            for (int i = 0; i < 30; i++) yield return null;
            var node = NodeSystem.Current;
            Check(node != null, "Production node controller");
            if (node == null) yield break;
            typeof(NodeSystem).GetProperty("CurrentRoomType").SetValue(node, RoomType.Boss);
            typeof(NodeSystem).GetField("currentRowIndex", Private).SetValue(node, 10);
            CallPrivate(node, "DispatchByRoomType", RoomType.Boss);
            yield return new WaitForSeconds(1.3f);
            battle = BattleManager.Instance;
            Check(battle != null, "Production battle manager");
            if (battle == null) yield break;
            battle.StopAllCoroutines();
            if (Camera.main != null) Camera.main.aspect = PlayerSettings.defaultScreenWidth / (float)PlayerSettings.defaultScreenHeight;
            report.observations.Add("Headless camera uses the project 1920x1080 aspect; GUI verification is separate.");
            boss = battle.enemies.FirstOrDefault(enemy => enemy != null && enemy.id == "enemy_reaper_boss");
            Check(boss != null && battle.enemies.Count == 1, "Boss-room production spawner creates one Reaper");
            if (boss == null) yield break;
            view = UnityEngine.Object.FindObjectsByType<BattleCardView>(FindObjectsSortMode.None).FirstOrDefault(card => card.Enemy == boss);
            Check(view != null, "Production EnemyObject bound to boss data");
            if (view == null) yield break;
            visuals = view.GetComponent<BattleCardSprites>();
            bossRenderer = view.GetComponent<SpriteRenderer>();
            animator = view.GetComponent<Animator>();
            Check(bossRenderer != null && bossRenderer.sprite != null && bossRenderer.sprite.name.StartsWith("Reaper_Idle"), "New idle sprite is visible on the real bossRenderer");
            Check(animator != null && animator.runtimeAnimatorController.name == "Reaper", "New Reaper Animator loaded by DefaultSetting");
            Check(Mathf.Abs(view.transform.localScale.x - 1.5f) < .001f && Mathf.Abs(view.transform.localScale.y - 1.5f) < .001f, "Boss scale 1.5 and left-facing unmirrored art");
            Check(boss.flipSprite == true && boss.spritePath == "RemakeV1/Enemies/Reaper/Portrait", "Facing and fallback portrait loaded from enemy data");
            Check(boss.maxHp == 700 && boss.attackPower == 30 && boss.soulstoneDrop == 20, "Gameplay stats unchanged");
            CheckFormationInset();
            CheckAllFrameBounds();
            foreach (var fellow in battle.allies)
            {
                fellow.maxHp = 500; fellow.CurrentHp = 500; fellow.shield = 0;
                int before = fellow.CurrentHp;
                fellow.OnHpChanged += hp =>
                {
                    if (currentSkill != null && hp < before)
                    {
                        damageTimes.Add(Time.time - castStarted);
                        damageSprites.Add(bossRenderer != null && bossRenderer.sprite != null ? bossRenderer.sprite.name : "missing");
                    }
                    before = hp;
                };
            }
            report.observations.Add("QA fixture: direct Boss room entry and ally HP 500. This does not validate a normal ten-floor run.");
            ObserveBounds("idle");
        }
        void CheckFormationInset()
        {
            var layout = view.GetComponentInParent<DefaultSetting>();
            float defaultX = layout.transform.position.x + layout.startX + layout.spacingX * (layout.ObjectCount - 1);
            Check(Mathf.Abs(view.transform.position.x - (defaultX - .75f)) < .001f, "Boss formation keeps 0.75 world units of right-side space");
            var originalTier = boss.tier;
            boss.tier = EnemyTier.Normal;
            layout.RelayoutNow(true);
            Check(Mathf.Abs(view.transform.position.x - defaultX) < .001f, "Ordinary enemy formation retains its original position");
            boss.tier = originalTier;
            layout.RelayoutNow(true);
            var allyViews = UnityEngine.Object.FindObjectsByType<BattleCardView>(FindObjectsSortMode.None).Where(card => card.Fellow != null).ToArray();
            var allyPositions = allyViews.Select(card => card.transform.position).ToArray();
            DefaultSetting.AllyLayout.RelayoutNow(true);
            Check(allyViews.Select((card, index) => Vector3.Distance(card.transform.position, allyPositions[index]) < .001f).All(value => value), "Ally formation is unchanged by the boss inset");
        }
        void CheckAllFrameBounds()
        {
            var camera = Camera.main;
            float maxRight = 0f;
            foreach (string sheet in new[] { "Idle", "Swing", "Summon", "Harvest", "Teleport" })
            {
                var sprites = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/RemakeV1/Enemies/Reaper/" + sheet + ".png").OfType<Sprite>();
                foreach (var sprite in sprites)
                {
                    Vector3 corner = view.transform.TransformPoint(sprite.bounds.max);
                    float right = camera.WorldToViewportPoint(corner).x;
                    maxRight = Mathf.Max(maxRight, right);
                    Check(right < 1f, sheet + "/" + sprite.name + " full sprite rectangle fits the right viewport at rest");
                }
            }
            report.observations.Add("All-frame rightmost full-rectangle viewport edge=" + maxRight.ToString("F5"));
        }
        void ObserveBounds(string label)
        {
            var b = bossRenderer.bounds;
            report.observations.Add(label + " sprite=" + bossRenderer.sprite.name + " size=" + b.size + " position=" + view.transform.position);
            var camera = Camera.main;
            if (camera != null)
                report.observations.Add(label + " camera bounds=" + camera.WorldToViewportPoint(b.min) + " to " + camera.WorldToViewportPoint(b.max));
        }
        Coroutine Cast(int index)
        {
            currentSkill = boss.skillIds[index]; castStarted = Time.time;
            damageSprites.Clear(); damageTimes.Clear();
            var skill = EnemySkillDatabase.Instance.GetSkill(currentSkill);
            return battle.StartCoroutine((IEnumerator)CallPrivate(battle, "ExecuteEnemySkillCast", boss, skill));
        }
        IEnumerator CheckActions()
        {
            var origin = view.transform.localPosition;
            var action = Cast(0);
            yield return new WaitForSeconds(.61f);
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Attack1"), "Swing uses Attack1 through production skill dispatch");
            Check(bossRenderer.sprite.name == "Reaper_Swing_05", "Swing peak is active around damage time");
            Check(Vector3.Distance(origin, view.transform.localPosition) > .05f, "Melee advances toward the party");
            yield return action; yield return new WaitForSeconds(1.05f);
            Check(Vector3.Distance(origin, view.transform.localPosition) < .03f, "Melee returns to its original position");
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Swing returns to Idle");
            Check(damageTimes.Count > 0 && damageTimes.All(t => t >= .53f && t < .72f), "Swing damage follows existing 0.55 second delay");
            Check(damageSprites.Count > 0 && damageSprites.All(n => n == "Reaper_Swing_05"), "Swing impact pose is active at the actual HP-change callback");
            report.observations.Add("Swing damage sprite(s): " + string.Join(",", damageSprites) + "; times=" + string.Join(",", damageTimes));
            currentSkill = null;

            boss.CurrentHp = 350;
            action = Cast(2);
            yield return new WaitForSeconds(.61f);
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Attack4"), "Harvest retains Attack4 mapping");
            Check(bossRenderer.sprite.name == "Reaper_Harvest_05", "Harvest peak is active around damage time");
            yield return action; yield return new WaitForSeconds(.55f);
            Check(damageTimes.Count > 0 && damageTimes.All(t => t >= .53f && t < .72f), "Harvest damage follows existing 0.55 second delay");
            Check(boss.CurrentHp > 350, "Production Harvest drain heals the boss");
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Harvest returns to Idle");
            Check(damageSprites.Count > 0 && damageSprites.All(n => n == "Reaper_Harvest_05"), "Harvest impact pose is active at the actual HP-change callback");
            report.observations.Add("Harvest damage sprite(s): " + string.Join(",", damageSprites) + "; times=" + string.Join(",", damageTimes));
            currentSkill = null;

            action = Cast(1);
            yield return new WaitForSeconds(.92f);
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Attack2"), "Summon uses Attack2");
            Check(bossRenderer.sprite.name == "Reaper_Summon_05", "Summon points before crow appearance");
            Check(battle.enemies.Count == 1, "Crows do not spawn before the one-second delay");
            yield return action; yield return new WaitForSeconds(.55f);
            Check(battle.enemies.Count(enemy => enemy.id == "enemy_crow_01") == 2, "Production Summon creates two crow entities");
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Summon returns to Idle");
            var enemyLayout = view.GetComponentInParent<DefaultSetting>();
            var enemyViews = enemyLayout.GetComponentsInChildren<BattleCardView>().Where(card => card.Enemy != null && !card.Enemy.isDead).OrderBy(card => card.transform.position.x).ToArray();
            Check(enemyViews.Length == 3 && enemyViews.Last() == view, "Boss remains behind its two crows after the inset");
            Check(enemyViews.Zip(enemyViews.Skip(1), (left, right) => Mathf.Abs(right.transform.position.x - left.transform.position.x - enemyLayout.spacingX) < .01f).All(value => value), "Crow and boss spacing survives the formation inset");
            ObserveBounds("with-crows");
            currentSkill = null;

            var originalOrder = battle.allies.ToArray();
            origin = view.transform.localPosition;
            action = Cast(3);
            yield return new WaitForSeconds(.32f);
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Attack3"), "Teleport retains Attack3 mapping");
            Check(bossRenderer.sprite.name.StartsWith("Reaper_Teleport"), "Teleport preparation sprite plays before fading");
            yield return action; yield return new WaitForSeconds(.2f);
            Check(battle.allies.SequenceEqual(originalOrder.Reverse()), "Production teleport reverses party order after its visual");
            Check(bossRenderer.color.a > .98f, "Teleport restores visible alpha");
            Check(Vector3.Distance(origin, view.transform.localPosition) < .05f, "Teleport restores boss position");
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Teleport returns to Idle");
            ObserveBounds("after-teleport");
            currentSkill = null;
        }
        IEnumerator InteractiveAction(int index)
        {
            busy = true;
            foreach (var fellow in battle.allies) { fellow.isDead = false; fellow.CurrentHp = fellow.maxHp; fellow.shield = 0; }
            if (index == 2) boss.CurrentHp = 350;
            yield return Cast(index);
            yield return new WaitForSeconds(index == 0 ? 1.05f : .55f);
            currentSkill = null; busy = false;
            ObserveBounds("interactive-" + index); Save();
        }
        void OnGUI()
        {
            if (!SessionState.GetBool(Interactive, false)) return;
            GUILayout.BeginArea(new Rect(12, 12, 690, 82), GUI.skin.box);
            GUILayout.Label("REAPER VISUAL QA | Separate test profile | Not a normal-run completion");
            GUI.enabled = ready && !busy;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Swing")) StartCoroutine(Guard(InteractiveAction(0)));
            if (GUILayout.Button("Summon crows")) StartCoroutine(Guard(InteractiveAction(1)));
            if (GUILayout.Button("Harvest")) StartCoroutine(Guard(InteractiveAction(2)));
            if (GUILayout.Button("Teleport")) StartCoroutine(Guard(InteractiveAction(3)));
            GUILayout.EndHorizontal(); GUI.enabled = true;
            GUILayout.EndArea();
        }
        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
            SessionState.SetInt(Running + ".Exit", report.failed == 0 && report.errors.Count == 0 ? 0 : 1);
        }
    }
}
