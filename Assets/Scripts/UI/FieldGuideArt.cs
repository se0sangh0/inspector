using UnityEngine;
using UnityEngine.UI;

public static class FieldGuideArt
{
    private const string Root = "RemakeV1/FieldGuide/";
    private static Sprite binding;

    public static Sprite Desk => Resources.Load<Sprite>(Root + "FieldDesk");

    public static Sprite Event(string eventId)
    {
        return string.IsNullOrEmpty(eventId) ? null : Resources.Load<Sprite>(Root + "Events/" + eventId);
    }

    public static void Place(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    public static void Frame(Image surface)
    {
        if (surface == null) return;
        if (binding == null) binding = Resources.Load<Sprite>(Root + "Binding");
        if (binding == null) return;
        surface.overrideSprite = null;
        surface.sprite = binding;
        surface.type = Image.Type.Sliced;
        surface.color = Color.white;
    }
}
