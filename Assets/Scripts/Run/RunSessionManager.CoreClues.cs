using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public partial class RunSessionManager
{
    public const string CoreClueSaveFileName = "core-clue-progress-v1.json";
    private ICoreClueProgressStore _clueStore;
    private CoreClueProgressState _clueState;
    private string _clueLoadError;
    private string _clueRunId;
    private readonly HashSet<string> _runClueIds = new(StringComparer.Ordinal);
    public event Action ClueProgressChanged;

    public bool IsClueCollectionUnlocked() => CompletedRunCount >= 1;
    public int DiscoveredClueCount => DiscoveredClues.Count;
    public IReadOnlyList<FieldObservation> DiscoveredClues
    {
        get
        {
            EnsureClueState();
            var known = new HashSet<string>(_clueState.discoveredIds, StringComparer.Ordinal);
            return FieldObservationCatalog.All.Where(clue => known.Contains(clue.id))
                .OrderBy(clue => clue.floor).ThenBy(clue => clue.routeId, StringComparer.Ordinal).ToArray();
        }
    }

    private void EnsureClueState()
    {
        if (_clueState != null) return;
        _clueStore ??= new CoreClueProgressStore(Path.Combine(Application.persistentDataPath, CoreClueSaveFileName));
        try
        {
            _clueState = _clueStore.Load();
            var known = new HashSet<string>(FieldObservationCatalog.All.Select(clue => clue.id), StringComparer.Ordinal);
            foreach (string id in _clueState.discoveredIds)
                if (!known.Contains(id)) Debug.LogWarning($"[CoreClues] 표시하지 않는 저장 ID '{id}' 보존");
        }
        catch (Exception exception)
        {
            _clueLoadError = exception.Message;
            _clueState = new CoreClueProgressState();
            Debug.LogWarning("[CoreClues] 저장을 읽지 못함: " + _clueLoadError);
        }
    }

    private void StartClueRun()
    {
        EnsureClueState();
        _clueRunId = Guid.NewGuid().ToString("N");
        _runClueIds.Clear();
    }

    public bool TryRecordBattleWithObservation(int floor, LocalizedMessage enemySummary, int soulstoneGained,
        FieldObservation observation, IEnumerable<FellowData> lostFellows, out string error)
    {
        error = null;
        if (!IsRunActive || observation == null) { error = "No active clue discovery."; return false; }
        if (_battleRecordedFloors.Contains(floor)) return _runClueIds.Contains(observation.id);
        var candidate = Records.Clone();
        var entry = CreateBattleRecord(floor, enemySummary, true, soulstoneGained, observation.notebookText, lostFellows);
        entry.clueId = observation.id;
        if (!candidate.Add(entry, $"battle_F{floor}")) { error = "Battle record already exists."; return false; }
        if (!TryCommitObservation(candidate, observation, out error)) return false;
        _battleRecordedFloors.Add(floor);
        return true;
    }

    public bool TryRecordLocationObservation(FieldObservation observation, int floor, int node, out string error)
    {
        error = null;
        if (!IsRunActive || observation == null) { error = "No active clue discovery."; return false; }
        if (_runClueIds.Contains(observation.id)) return true;
        var candidate = Records.Clone();
        if (!candidate.AttachObservation(floor, node, observation))
        { error = "No completed location record for this clue."; return false; }
        return TryCommitObservation(candidate, observation, out error);
    }

    private bool TryCommitObservation(RunRecord candidate, FieldObservation observation, out string error)
    {
        EnsureClueState();
        CoreClueProgressState persisted;
        try
        {
            persisted = _clueStore.Load();
            if (persisted == null) throw new InvalidDataException("Core clue save is unavailable.");
            _clueLoadError = null;
        }
        catch (Exception exception) { error = _clueLoadError = exception.Message; return false; }
        var next = new CoreClueProgressState
        {
            discoveredIds = persisted.discoveredIds.Concat(_clueState.discoveredIds).Append(observation.id)
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToList(),
            runId = _clueRunId,
            runNumber = CurrentRunNumber,
            currentRunSoulstoneGained = candidate.SoulstoneGained,
            currentRunClueIds = _runClueIds.Append(observation.id).Distinct(StringComparer.Ordinal).ToList(),
            currentRunRecords = candidate.CaptureSource()
        };
        if (!_clueStore.TrySave(next, out error))
        {
            Debug.LogWarning("[CoreClues] 저장 실패, 재시도 대기: " + error);
            return false;
        }
        _clueState = next;
        Records = candidate;
        _runClueIds.Add(observation.id);
        RaiseClueProgressChanged();
        return true;
    }

    private void RaiseClueProgressChanged() => ClueProgressChanged?.Invoke();
}
