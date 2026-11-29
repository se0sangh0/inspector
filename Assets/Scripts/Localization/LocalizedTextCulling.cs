using TMPro;
using UnityEngine;

/// <summary>새 대체 글꼴 메시에도 본문과 같은 가림 상태를 적용한다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TextMeshProUGUI))]
public sealed class LocalizedTextCulling : MonoBehaviour
{
    private TextMeshProUGUI _text;

    private void OnEnable()
    {
        _text = GetComponent<TextMeshProUGUI>();
        _text.OnPreRenderText += SynchronizeSubMeshes;
    }

    private void OnDisable() => Unsubscribe();
    private void OnDestroy() => Unsubscribe();

    private void Unsubscribe()
    {
        if (_text != null) _text.OnPreRenderText -= SynchronizeSubMeshes;
    }

    private void SynchronizeSubMeshes(TMP_TextInfo textInfo)
    {
        // TMP는 부모 가림 상태가 바뀔 때만 자식에 전달하므로, 새로 생성된 메시도 맞춘다.
        bool culled = _text.canvasRenderer.cull;
        foreach (Transform child in transform)
            if (child.TryGetComponent<TMP_SubMeshUI>(out var subMesh))
                subMesh.canvasRenderer.cull = culled;
    }
}
