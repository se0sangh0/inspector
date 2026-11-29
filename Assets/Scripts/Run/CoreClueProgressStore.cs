using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class CoreClueProgressState
{
    public int version = 1;
    public List<string> discoveredIds = new();
    public string runId;
    public int runNumber, currentRunSoulstoneGained;
    public List<string> currentRunClueIds = new();
    public List<CoreClueRecordSnapshot> currentRunRecords = new();
}

[Serializable]
public sealed class CoreClueRecordSnapshot
{
    public int type, floor, node;
    public string clueId;
    public LocalizedMessageSnapshot title;
    public List<LocalizedMessageSnapshot> lines = new();
}

public interface ICoreClueProgressStore
{
    CoreClueProgressState Load();
    bool TrySave(CoreClueProgressState state, out string error);
}

/// <summary>발견 ID와 현재 런 기록을 하나의 파일로 저장한다.</summary>
public sealed class CoreClueProgressStore : ICoreClueProgressStore
{
    private readonly string _path;
    private bool _backUpOnReplace;

    public CoreClueProgressStore(string path) => _path = path;

    public CoreClueProgressState Load()
    {
        _backUpOnReplace = false;
        string json;
        try { json = File.ReadAllText(_path, Encoding.UTF8); }
        catch (FileNotFoundException) { return new CoreClueProgressState(); }
        catch (DirectoryNotFoundException) { return new CoreClueProgressState(); }

        CoreClueProgressState state;
        try { state = JsonUtility.FromJson<CoreClueProgressState>(json); }
        catch (ArgumentException) { return RecoverMalformedSave(); }
        if (state == null) return RecoverMalformedSave();
        if (state.version != 1)
            throw new InvalidDataException("Unsupported core clue save version.");
        if (state.discoveredIds == null) return RecoverMalformedSave();
        state.discoveredIds = state.discoveredIds.Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal).ToList();
        return state;
    }

    private CoreClueProgressState RecoverMalformedSave()
    {
        // 다음 단서를 저장할 때 손상된 원본도 함께 보관한다.
        _backUpOnReplace = true;
        Debug.LogWarning("[CoreClues] 단서 저장 파일이 손상됐습니다. 다음 저장 시 원본을 보관합니다.");
        return new CoreClueProgressState();
    }

    public bool TrySave(CoreClueProgressState state, out string error)
    {
        error = null;
        string temporary = _path + ".pending-" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(state, true));
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (!File.ReadAllBytes(temporary).SequenceEqual(bytes))
                throw new IOException("Core clue temporary save verification failed.");
            if (_backUpOnReplace)
                File.Replace(temporary, _path, _path + ".corrupt-" + Guid.NewGuid().ToString("N"));
            else if (File.Exists(_path))
                File.Replace(temporary, _path, null);
            else
                File.Move(temporary, _path);
            _backUpOnReplace = false;
            // 교체 성공이 저장 완료 시점이다. 이후 읽기 실패를 저장 실패로 돌리지 않는다.
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
        finally
        {
            if (File.Exists(temporary))
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
