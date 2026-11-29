using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// RunBatch uses a separate product name. Run it in the validation project.
[InitializeOnLoad]
public static class LocalizationChecks
{
    private const string Running = "LocalizationChecks.Running";
    [Serializable] private sealed class Report
    {
        public int passed, failed, englishKeys, chineseKeys;
        public List<string> failures = new List<string>();
        public List<string> errors = new List<string>();
        public List<string> layoutWarnings = new List<string>();
    }
    private static Report _report;

    static LocalizationChecks() => EditorApplication.playModeStateChanged += OnPlayState;

    public static void RunBatch()
    {
        TraditionalChineseFontBuilder.Build();
        PlayerSettings.companyName = "CodexIsolatedValidation";
        PlayerSettings.productName = "InspectorLocalizationChecks";
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Running, true);
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayState(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            EditorApplication.delayCall += StartRunner;
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(SessionState.GetInt("LocalizationChecks.Exit", 1));
        }
    }

    private static void StartRunner()
    {
        var runner = new GameObject("LocalizationChecks").AddComponent<Runner>();
        UnityEngine.Object.DontDestroyOnLoad(runner.gameObject);
        runner.StartCoroutine(Run());
    }

    private sealed class Runner : MonoBehaviour { }
    private static void Check(bool condition, string name)
    {
        if (condition) _report.passed++;
        else { _report.failed++; _report.failures.Add(name); }
    }

    private static string Variables(string value) => string.Join(",", Regex.Matches(value, @"(?<!\{)\{(\d+)(?:[^{}]*)\}(?!\})")
        .Cast<Match>().Select(m => m.Groups[1].Value).OrderBy(v => v));

    private static IEnumerator Run()
    {
        _report = new Report();
        Application.logMessageReceived += Capture;
        var run = Execute();
        while (true)
        {
            bool next;
            try { next = run.MoveNext(); }
            catch (Exception exception) { _report.errors.Add(exception.ToString()); break; }
            if (!next) break;
            yield return run.Current;
        }
        Application.logMessageReceived -= Capture;
        string path = Environment.GetEnvironmentVariable("INSPECTOR_LOCALIZATION_REPORT");
        File.WriteAllText(path ?? "localization-checks.json", JsonUtility.ToJson(_report, true));
        SessionState.SetInt("LocalizationChecks.Exit", _report.failed == 0 && _report.errors.Count == 0 ? 0 : 1);
        EditorApplication.ExitPlaymode();
    }

    private static void Capture(string message, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            _report.errors.Add(message);
        if (type == LogType.Warning && message.Contains("Unicode value")) _report.errors.Add(message);
    }

    private static IEnumerator Execute()
    {
        _report.englishKeys = LocalizationTable.Ko2En.Count;
        _report.chineseKeys = LocalizationTable.Ko2Zh.Count;
        CheckInitialLanguageSelection();
        Check(_report.englishKeys >= 625, "Existing catalog and seven tutorial paragraphs are present");
        Check(LocalizationTable.Ko2En.Keys.ToHashSet().SetEquals(LocalizationTable.Ko2Zh.Keys), "EN/ZH key coverage matches");
        var tutorial = (string[])typeof(TutorialManager).GetField("DialogueMessages", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        Check(tutorial.Length == 7, "Tutorial source has seven paragraphs");
        foreach (var paragraph in tutorial)
            Check(LocalizationTable.Ko2En.ContainsKey(paragraph) && LocalizationTable.Ko2Zh.ContainsKey(paragraph),
                "Exact runtime tutorial paragraph is translated: " + paragraph);
        foreach (var key in LocalizationTable.Ko2En.Keys)
        {
            Check(!string.IsNullOrWhiteSpace(LocalizationTable.Ko2En[key]), "Empty EN: " + key);
            Check(Variables(key) == Variables(LocalizationTable.Ko2En[key]), "EN variables: " + key);
            Check(!Regex.IsMatch(LocalizationTable.Ko2En[key], "[가-힣]"), "Korean in EN: " + key);
            if (!LocalizationTable.Ko2Zh.TryGetValue(key, out var zh)) { Check(false, "Missing ZH: " + key); continue; }
            Check(!string.IsNullOrWhiteSpace(zh), "Empty ZH: " + key);
            Check(Variables(key) == Variables(zh), "ZH variables: " + key);
            Check(!Regex.IsMatch(zh, "[가-힣]"), "Korean in ZH: " + key);
        }
        foreach (var entry in LocalizationTable.En2Ko)
            Check(LocalizationTable.Ko2En[entry.Value] == entry.Key, "Stale English reverse key: " + entry.Key);
        foreach (var entry in LocalizationTable.Zh2Ko)
            Check(LocalizationTable.Ko2Zh[entry.Value] == entry.Key, "Stale Chinese reverse key: " + entry.Key);

        var active = new GameObject("Bound label").AddComponent<TextMeshProUGUI>();
        var inactive = new GameObject("Inactive label").AddComponent<TextMeshProUGUI>();
        var staticLabel = new GameObject("Static label").AddComponent<TextMeshProUGUI>();
        staticLabel.text = "설정";
        Loc.Set(active, "획득 영혼석: {0}개", 15);
        Loc.Set(inactive, "확인");
        inactive.gameObject.SetActive(false);
        foreach (var language in new[] { Language.TraditionalChinese, Language.English, Language.Korean, Language.TraditionalChinese })
        {
            LocalizationManager.SetLanguage(language);
            Check(PlayerPrefs.GetInt(LocalizationManager.PrefsKey) == (int)language, "Language persisted: " + language);
            Check(LocalizationManager.ValidateLanguage(PlayerPrefs.GetInt(LocalizationManager.PrefsKey)) == language, "Language restored: " + language);
            Check(active.text == Loc.Tr("획득 영혼석: {0}개", 15), "Dynamic label switched: " + language);
            Check(inactive.text == Loc.Tr("확인"), "Inactive label switched: " + language);
            Check(staticLabel.text == Loc.Tr("설정"), "Static label switched: " + language);
        }
        active.text = "External replacement";
        LocalizationManager.SetLanguage(Language.English);
        Check(active.text == "External replacement", "Binding does not overwrite externally replaced text");
        Loc.Set(active, "척살자");
        Loc.Set(inactive, "처형인");
        Check(active.text == inactive.text, "Collision fixture shares one English label");
        LocalizationManager.SetLanguage(Language.TraditionalChinese);
        Check(active.text == Loc.Tr("척살자") && inactive.text == Loc.Tr("처형인") && active.text != inactive.text,
            "Identical English labels keep their separate source keys in Chinese");
        var nested = Loc.Message("{0} 사살", Loc.Message("거두는 자"));
        Check(nested.Render() == Loc.Tr("{0} 사살", Loc.Tr("거두는 자")), "Nested message is translated");
        Check(Loc.Tr("unregistered source") == "unregistered source", "Missing key retains source");
        Check(Loc.Tr("등록하지 않은 한국어 문구") == "등록하지 않은 한국어 문구", "Missing Chinese translation retains Korean source");
        Check(Loc.Tr(null) == null, "Null source is safe");
        var font = Resources.Load<TMP_FontAsset>("Fonts/TraditionalChineseFallback");
        Check(font != null && TMP_Settings.fallbackFontAssets.Contains(font), "Offline Chinese font is registered");
        foreach (char character in (string.Concat(LocalizationTable.Ko2Zh.Values) + string.Concat(LocalizationTable.Ko2En.Values))
            .Distinct().Where(c => !char.IsControl(c)))
            Check(font != null && font.HasCharacter(character), "Missing localization glyph U+" + ((int)character).ToString("X4"));
        Check(NarrationCatalog.GetClip("opening_01", Language.Korean) != null, "Known narration exists for the fallback test");
        Check(NarrationCatalog.GetClip("opening_01", Language.TraditionalChinese) == null, "Chinese never falls back to another language's narration");
        LocalizationManager.SetLanguage((Language)99);
        Check(LocalizationManager.Current == Language.Korean && PlayerPrefs.GetInt(LocalizationManager.PrefsKey) == 0,
            "Invalid language falls back to Korean and persists safely");
        UnityEngine.Object.Destroy(active.gameObject);
        UnityEngine.Object.Destroy(inactive.gameObject);
        UnityEngine.Object.Destroy(staticLabel.gameObject);
        yield return null;

        LocalizationManager.SetLanguage(Language.TraditionalChinese);
        yield return SceneManager.LoadSceneAsync("GameStartScene");
        yield return null;
        yield return null;
        var title = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == "TitleText");
        Check(title != null && title.text == Loc.Tr("괴이탐사국"), "Title scene starts in saved Chinese");
        var settingsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/UI/SettingPopup.prefab");
        var canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
        var settings = UnityEngine.Object.Instantiate(settingsPrefab, canvas.transform);
        settings.SetActive(true);
        settings.GetComponent<SettingPopup>().Open();
        yield return null;
        var dropdown = settings.GetComponentsInChildren<TMP_Dropdown>(true)
            .FirstOrDefault(d => d.options.Any(o => o.text == "繁體中文"));
        Check(dropdown != null && dropdown.options.Count == 3, "Settings has all three languages");
        Check(dropdown != null && dropdown.value == 2, "Settings restores Chinese selection");
        if (dropdown != null)
        {
            dropdown.value = 1;
            Check(LocalizationManager.Current == Language.English, "Settings selects English");
            dropdown.value = 2;
            Check(LocalizationManager.Current == Language.TraditionalChinese, "Settings selects Chinese");
            foreach (var text in settings.GetComponentsInChildren<TMP_Text>(true))
                if (!string.IsNullOrEmpty(text.text)) text.ForceMeshUpdate(true);
        }
        settings.GetComponent<SettingPopup>().Close();
        yield return new WaitForSeconds(0.25f);
        UnityEngine.Object.Destroy(settings);
        yield return SceneManager.LoadSceneAsync("GamePlayScene");
        yield return new WaitForSeconds(1f);
        CheckRuntimeFellowLabels();
        foreach (var language in new[] { Language.TraditionalChinese, Language.English, Language.Korean })
        {
            LocalizationManager.SetLanguage(language);
            yield return null;
            var visibleTexts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None)
                .Where(t => t.isActiveAndEnabled && t.GetComponentsInParent<CanvasGroup>(true).All(g => g.alpha > 0.01f))
                .Where(t => t.GetComponentInParent<TMP_InputField>() == null).ToArray();
            Check(visibleTexts.Length > 0, "Gameplay scene has visible labels: " + language);
            foreach (var text in visibleTexts)
            {
                text.ForceMeshUpdate();
                if (text.isTextOverflowing)
                    _report.layoutWarnings.Add(language + ": " + text.name + " = " + text.text);
                if (language != Language.Korean && text.text != "한국어")
                    Check(!Regex.IsMatch(text.text, "[가-힣]"), "Korean remained in " + language + ": " + text.name + " = " + text.text);
            }
        }
        yield return null;
    }

    private static void CheckRuntimeFellowLabels()
    {
        var definitions = JsonUtility.FromJson<FellowDefCollection>(Resources.Load<TextAsset>("Data/fellow").text).fellows;
        var template = UnityEngine.Object.FindObjectsByType<CardSlotView>(FindObjectsInactive.Include, FindObjectsSortMode.None).First();
        var canvas = template.GetComponentInParent<Canvas>();
        var slot = UnityEngine.Object.Instantiate(template, canvas.transform);
        var name = (TMP_Text)typeof(CardSlotView).GetField("nameText", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(slot);
        var skill1 = (TMP_Text)typeof(CardSlotView).GetField("skill1NameText", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(slot);
        var skill2 = (TMP_Text)typeof(CardSlotView).GetField("skill2NameText", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(slot);
        foreach (var definition in definitions)
        {
            var fellow = FellowDatabase.CreateRuntimeFellow(definition, CardAffinity.Safety, 1);
            Check(fellow.displayName == definition.displayName, "Runtime display name preserves definition: " + definition.id);
            Check(fellow.jobClass == definition.jobClass && fellow.id == definition.id, "Runtime class and ID are unchanged: " + definition.id);
            slot.Bind(fellow);
            foreach (var language in new[] { Language.Korean, Language.English, Language.TraditionalChinese })
            {
                LocalizationManager.SetLanguage(language);
                Check(name.text == Loc.Tr(definition.displayName), "Party card uses display name in " + language + ": " + definition.id);
            }
            slot.Unbind();
            UnityEngine.Object.Destroy(fellow);
        }
        var caster = FellowDatabase.CreateRuntimeFellow(definitions.First(d => d.id == "ally_caster_01"), CardAffinity.Safety, 1);
        caster.ClearSkills();
        slot.Bind(caster);
        Check(skill1.text == "-" && skill2.text == "-", "Unassigned skills show empty slots");
        caster.AssignSkills(caster.skillIds.Take(2).ToArray());
        var skills = caster.GetSkills();
        Check(skills.Count == 2, "Delayed assignment stores two valid skills");
        Check(skill1.text == Loc.Tr(skills[0].displayName), "First assigned skill refreshes without party change");
        Check(skill2.text == Loc.Tr(skills[1].displayName), "Second assigned skill refreshes without party change");
        caster.ClearSkills();
        Check(skill1.text == "-" && skill2.text == "-", "Cleared skills refresh both slots");
        slot.Unbind();
        caster.AssignSkills(caster.skillIds.Take(2).ToArray());
        Check(skill1.text == "-" && skill2.text == "-", "Unbound slot no longer receives skill changes");
        UnityEngine.Object.Destroy(slot.gameObject);
        UnityEngine.Object.Destroy(caster);
    }

    private static void CheckInitialLanguageSelection()
    {
        bool hadSaved = PlayerPrefs.HasKey(LocalizationManager.PrefsKey);
        int saved = PlayerPrefs.GetInt(LocalizationManager.PrefsKey);
        PlayerPrefs.DeleteKey(LocalizationManager.PrefsKey);
        Check(LocalizationManager.GetInitialLanguage(SystemLanguage.Korean) == Language.Korean, "First launch follows Korean device language");
        Check(LocalizationManager.GetInitialLanguage(SystemLanguage.English) == Language.English, "First launch follows English device language");
        Check(LocalizationManager.GetInitialLanguage(SystemLanguage.ChineseTraditional) == Language.TraditionalChinese, "First launch follows Traditional Chinese device language");
        Check(LocalizationManager.GetInitialLanguage(SystemLanguage.Japanese) == Language.English, "Unsupported device language defaults to English");
        Check(LocalizationManager.GetInitialLanguage(SystemLanguage.ChineseSimplified) == Language.English, "Unsupported Chinese locale defaults to English");
        foreach (var language in new[] { Language.Korean, Language.English, Language.TraditionalChinese })
        {
            PlayerPrefs.SetInt(LocalizationManager.PrefsKey, (int)language);
            Check(LocalizationManager.GetInitialLanguage(SystemLanguage.Unknown) == language, "Saved language overrides device language: " + language);
        }
        if (hadSaved) PlayerPrefs.SetInt(LocalizationManager.PrefsKey, saved);
        else PlayerPrefs.DeleteKey(LocalizationManager.PrefsKey);
    }
}
