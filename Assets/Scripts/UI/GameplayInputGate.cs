using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>열람 중에는 뒤쪽 게임 입력을 막고 닫기 입력도 한 프레임 더 차단한다.</summary>
public static class GameplayInputGate
{
    private static readonly Dictionary<Canvas, GameObject> ReadingOverlays = new();
    private static readonly HashSet<Canvas> ReadingEntries = new();
    private static int _blockedThroughFrame = -1;
    public static bool IsBlocked => ReadingOverlays.Keys.Any(canvas => canvas != null)
        || Time.frameCount <= _blockedThroughFrame;

    internal static bool CanUseFieldControls => !IsBlocked &&
        (NodeSystem.Current == null || !NodeSystem.Current.IsAnyBlockingPanelOpen());

    internal static bool SelectionNeedsFocus(EventSystem events)
    {
        var selected = events.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy) return true;
        var control = selected.GetComponent<Selectable>();
        return control != null && !control.IsInteractable();
    }

    // 열린 화면 안의 유효한 선택은 유지한다. Submit은 각 컨트롤의 기본 경로를 사용한다.
    internal sealed class InitialFocusEvent : BaseEventData
    {
        internal InitialFocusEvent(EventSystem events) : base(events) { }
    }

    internal static bool FocusFirst(Transform scope)
    {
        var events = EventSystem.current;
        if (scope == null || events == null || events.alreadySelecting || !scope.gameObject.activeInHierarchy) return false;
        var selected = events.currentSelectedGameObject;
        if (selected != null && selected.transform.IsChildOf(scope) && !SelectionNeedsFocus(events)) return true;
        foreach (var control in scope.GetComponentsInChildren<Selectable>())
        {
            if (!control.isActiveAndEnabled || !control.IsInteractable() || control.navigation.mode == Navigation.Mode.None) continue;
            events.SetSelectedGameObject(control.gameObject, new InitialFocusEvent(events));
            return true;
        }
        return false;
    }

    public static bool CanOpenReading()
    {
        var battle = BattleManager.Instance;
        return battle == null || !battle.isActiveAndEnabled ||
            (battle.currentPhase != BattlePhase.FirstAction && battle.currentPhase != BattlePhase.SecondAction);
    }

    /// <summary>보고서가 열렸을 때만 열람 버튼을 그 위에 표시한다.</summary>
    public static void EnsureReadingEntry(Button button, bool overReport = false)
    {
        if (button == null) return;
        var canvas = button.GetComponent<Canvas>();
        if (canvas == null) canvas = button.gameObject.AddComponent<Canvas>();
        ReadingEntries.Add(canvas);
        canvas.overrideSorting = overReport;
        canvas.sortingOrder = overReport ? 31000 : 0;
        if (button.GetComponent<GraphicRaycaster>() == null)
            button.gameObject.AddComponent<GraphicRaycaster>();
    }

    public static void RefreshReadingEntryLayers(bool overReport)
    {
        ReadingEntries.RemoveWhere(canvas => canvas == null);
        foreach (var canvas in ReadingEntries)
        {
            canvas.overrideSorting = overReport;
            canvas.sortingOrder = overReport ? 31000 : 0;
        }
    }

    public static void RegisterReadingOverlay(Canvas canvas)
    {
        if (canvas == null) return;
        int highest = 10040;
        foreach (var other in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var group = other.GetComponent<CanvasGroup>();
            if (other != canvas && other.enabled && (group == null || group.alpha > 0f))
                highest = Mathf.Max(highest, other.sortingOrder);
        }
        canvas.sortingOrder = Mathf.Min(highest + 1, short.MaxValue);
        if (!ReadingOverlays.ContainsKey(canvas))
            ReadingOverlays.Add(canvas, EventSystem.current?.currentSelectedGameObject);
        FocusFirst(canvas.transform);
    }

    public static void UnregisterReadingOverlay(Canvas canvas)
    {
        if (canvas == null || !ReadingOverlays.TryGetValue(canvas, out var previous)) return;
        bool wasTop = IsTopReadingOverlay(canvas);
        ReadingOverlays.Remove(canvas);
        _blockedThroughFrame = Time.frameCount + 1;

        // 하위 창이 먼저 닫히면 그 창으로 돌아오던 경로를 원래 버튼에 연결한다.
        var dependents = ReadingOverlays.Where(pair => pair.Value != null &&
            pair.Value.transform.IsChildOf(canvas.transform)).Select(pair => pair.Key).ToArray();
        foreach (var dependent in dependents) ReadingOverlays[dependent] = previous;
        if (!wasTop) return;

        var top = ReadingOverlays.Keys.Where(layer => layer != null && layer.isActiveAndEnabled)
            .OrderByDescending(layer => layer.sortingOrder).FirstOrDefault();
        var button = previous != null ? previous.GetComponent<Selectable>() : null;
        if (CanRestoreFocus(button, canvas, top))
            EventSystem.current?.SetSelectedGameObject(previous);
        else if (top != null) FocusFirst(top.transform);
        else if (RunReportPanel.IsOpen) RunReportPanel.Instance.FocusCurrentStage();
        else EventSystem.current?.SetSelectedGameObject(null);
    }

    private static bool CanRestoreFocus(Selectable control, Canvas closed, Canvas top)
    {
        if (control == null || !control.isActiveAndEnabled || !control.IsInteractable() ||
            control.transform.IsChildOf(closed.transform)) return false;
        if (top != null) return control.transform.IsChildOf(top.transform);
        return !RunReportPanel.IsOpen || control.transform.IsChildOf(RunReportPanel.Instance.transform) ||
               ReadingEntries.Contains(control.GetComponentInParent<Canvas>());
    }

    public static bool IsTopReadingOverlay(Canvas canvas)
        => canvas != null && ReadingOverlays.ContainsKey(canvas)
        && !ReadingOverlays.Keys.Any(other => other != null && other != canvas && other.isActiveAndEnabled &&
            other.sortingOrder > canvas.sortingOrder);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        ReadingOverlays.Clear();
        ReadingEntries.Clear();
        _blockedThroughFrame = -1;
    }
}
