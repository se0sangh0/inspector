using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>경험한 사건 분기마다 표식 하나를 보관한다. 파일 이름에는 카탈로그의 고정 ID만 사용한다.</summary>
public static class EventDiscoveryArchive
{
    private static readonly HashSet<string> Saved = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Pending = new(StringComparer.Ordinal);
    private static string ArchiveDirectory => Path.Combine(Application.persistentDataPath, "event-discoveries-v1");

    public static event Action Changed;
    public static bool HasPending => Pending.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForApplication()
    {
        Saved.Clear();
        Pending.Clear();
        Changed = null;
        Application.quitting -= RetryPending;
        Application.quitting += RetryPending;
    }

    public static bool IsDiscovered(EventDefinition evt, EventChoice choice, EventOutcome outcome)
    {
        string name = RecordName(evt, choice, outcome);
        return name != null && (Pending.Contains(name) || IsSaved(name));
    }

    internal static void Record(EventDefinition evt, EventChoice choice, EventOutcome outcome)
    {
        string name = RecordName(evt, choice, outcome);
        if (name == null || IsSaved(name)) return;

        bool firstDiscovery = Pending.Add(name);
        RetryPending();
        if (firstDiscovery) Changed?.Invoke();
    }

    public static void RetryPending()
    {
        if (Pending.Count == 0) return;
        try
        {
            string directory = ArchiveDirectory;
            Directory.CreateDirectory(directory);
            foreach (string name in new List<string>(Pending))
            {
                // 표식의 존재가 발견 기록이다. 다른 프로세스가 만든 표식도 그대로 사용한다.
                var path = Path.Combine(directory, name);
                if (!File.Exists(path))
                {
                    using var marker = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
                    marker.Flush(true);
                }
                Saved.Add(name);
                Pending.Remove(name);
            }
        }
        catch (IOException e) { Debug.LogWarning("[EventDiscoveryArchive] " + e.Message); }
        catch (UnauthorizedAccessException e) { Debug.LogWarning("[EventDiscoveryArchive] " + e.Message); }
    }

    private static bool IsSaved(string name)
    {
        if (Saved.Contains(name)) return true;
        if (!File.Exists(Path.Combine(ArchiveDirectory, name))) return false;
        Saved.Add(name);
        return true;
    }

    private static string RecordName(EventDefinition evt, EventChoice choice, EventOutcome outcome)
    {
        if (evt == null || choice == null || outcome == null ||
            !ValidId(evt.id) || !ValidId(choice.discoveryId) || !ValidId(outcome.discoveryId) ||
            evt.choices == null || !evt.choices.Contains(choice) ||
            choice.outcomes == null || !choice.outcomes.Contains(outcome))
            return null;

        return evt.id + "." + choice.discoveryId + "." + outcome.discoveryId + ".seen";
    }

    private static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        foreach (char c in id)
            if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_' && c != '-')
                return false;
        return true;
    }
}
