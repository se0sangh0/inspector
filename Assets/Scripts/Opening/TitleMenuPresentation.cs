using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class TitleMenuPresentation
{
    public static void Apply(GameObject replayButton)
    {
        if (replayButton == null) return;
        var panel = replayButton.transform.parent as RectTransform;
        if (panel == null || panel.parent == null) return;
        var canvas = panel.parent;
        var overlay = canvas.Find("StartBgOverlay");
        if (overlay != null && overlay.GetComponentInChildren<RecordShade>(true) == null)
        {
            var shade = RecordShade.Add(overlay, new Color(.015f, .048f, .049f, .76f));
            FieldGuideArt.Place(shade.rectTransform, 0f, 0f, .59f, 1f);
        }

        var title = canvas.Find("TitleText")?.GetComponent<TMP_Text>();
        if (title != null)
        {
            title.color = BattleHudTheme.Text;
            title.raycastTarget = false;
        }
        var subtitle = canvas.Find("SubtitleText")?.GetComponent<TMP_Text>();
        if (subtitle != null)
        {
            subtitle.color = BattleHudTheme.BronzeBright;
            subtitle.raycastTarget = false;
        }

        foreach (Button button in panel.GetComponentsInChildren<Button>(true))
        {
            if (button.transform.parent != panel || button.transform.Find("MenuFill") != null) continue;
            bool primary = false;
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                primary |= button.onClick.GetPersistentMethodName(i) == nameof(MoveScene.InGameSceneLoaded);
            StyleButton(button, primary);
        }
    }

    private static void StyleButton(Button button, bool primary)
    {
        // Leave the original sliced frame as the outside border. The new inset
        // takes focus/press tints independently of the artwork and the label.
        var inset = new GameObject("MenuFill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        inset.transform.SetParent(button.transform, false);
        inset.transform.SetAsFirstSibling();
        var rect = inset.rectTransform;
        FieldGuideArt.Place(rect, 0, 0, 1, 1);
        rect.offsetMin = new Vector2(7, 6);
        rect.offsetMax = new Vector2(-7, -6);
        inset.raycastTarget = false;
        button.targetGraphic = inset;
        button.transition = Selectable.Transition.ColorTint;
        var colors = button.colors;
        colors.normalColor = primary ? new Color32(30, 66, 64, 255) : new Color32(21, 32, 32, 255);
        colors.highlightedColor = new Color32(41, 85, 81, 255);
        colors.selectedColor = new Color32(45, 77, 71, 255);
        colors.pressedColor = new Color32(85, 65, 41, 255);
        colors.disabledColor = new Color32(28, 30, 29, 180);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = .08f;
        button.colors = colors;

        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null) return;
        label.color = primary ? new Color32(252, 238, 205, 255) : BattleHudTheme.Text;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.margin = new Vector4(34f, 3f, 22f, 3f);
        label.fontSize = primary ? 33f : 29f;
        label.enableAutoSizing = true;
        label.fontSizeMax = label.fontSize;
        label.fontSizeMin = 16;
        label.raycastTarget = false;
    }
}
