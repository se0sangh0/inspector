using UnityEngine;
using UnityEngine.UI;

/// <summary>원화 위에서 글자가 놓인 쪽만 어둡게 한다. 이미지 생성이나 텍스처 할당은 필요 없다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class RecordShade : MaskableGraphic
{
    public static RecordShade Add(Transform parent, Color ink)
    {
        var shade = new GameObject("ReadingShade", typeof(RectTransform), typeof(RecordShade))
            .GetComponent<RecordShade>();
        shade.transform.SetParent(parent, false);
        shade.color = ink;
        shade.raycastTarget = false;
        FieldGuideArt.Place(shade.rectTransform, 0, 0, 1, 1);
        return shade;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = rectTransform.rect;
        Color32 solid = color;
        var clear = solid;
        clear.a = 0;
        mesh.AddVert(new Vector3(rect.xMin, rect.yMin), solid, Vector2.zero);
        mesh.AddVert(new Vector3(rect.xMin, rect.yMax), solid, Vector2.zero);
        mesh.AddVert(new Vector3(rect.xMax, rect.yMax), clear, Vector2.zero);
        mesh.AddVert(new Vector3(rect.xMax, rect.yMin), clear, Vector2.zero);
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(2, 3, 0);
    }
}
