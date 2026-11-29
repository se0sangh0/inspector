using System;
using UnityEditor;
using UnityEngine;

// Only installed in the isolated checks project; does not alter Unity or game source.
[InitializeOnLoad]
public static class IsolatedSearchStartup
{
    static IsolatedSearchStartup()
    {
        if (Environment.GetEnvironmentVariable("INSPECTOR_CORE_CLUE_RECOVERY") == "1")
        {
            EditorApplication.update += RemoveBrokenSearchStartup;
            RemoveBrokenSearchStartup();
        }
    }

    private static void RemoveBrokenSearchStartup()
    {
        var callbacks = EditorApplication.delayCall;
        if (callbacks == null) return;
        foreach (EditorApplication.CallbackFunction callback in callbacks.GetInvocationList())
        {
            if (callback.Method.DeclaringType?.FullName != "UnityEditor.Search.SearchInit" ||
                callback.Method.Name != "IndexationOnStartup") continue;
            EditorApplication.delayCall -= callback;
            Debug.Log("[IsolatedSearchStartup] Removed only UnityEditor.Search.SearchInit.IndexationOnStartup from delayed startup.");
        }
    }
}
