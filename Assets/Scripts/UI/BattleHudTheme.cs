using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 전투 HUD의 공용 정적 팔레트와 기존 UI 그래픽 보정만 제공한다.
/// 씬 검색·씬 로드·게임 상태·저장·이벤트에는 관여하지 않으며 호출자가 적용 시점을 정한다.
/// </summary>
public static class BattleHudTheme
{
    public static readonly Color Background = Hex("101214");
    public static readonly Color Surface = Hex("1D1B19");
    public static readonly Color Bronze = Hex("B18A55");
    public static readonly Color BronzeBright = Hex("D0A765");
    public static readonly Color Teal = Hex("63B0AA");
    public static readonly Color TealDark = Hex("1E393A");
    public static readonly Color Text = Hex("F2EBDD");
    public static readonly Color SecondaryText = Hex("C0B7A5");

    /// <summary>기존 패널에 공용 프레임과 차콜 계열 chrome을 적용한다.</summary>
    public static void ApplyPanel(Image image, bool withOutline = true)
    {
        if (image == null) return;
        image.sprite = null;
        image.overrideSprite = null;
        image.type = Image.Type.Simple;
        image.color = Color.white;
        FieldGuideArt.Frame(image);
        if (withOutline)
        {
            var outline = image.GetComponent<Outline>() ?? image.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Bronze.r, Bronze.g, Bronze.b, 0.85f);
            outline.effectDistance = Vector2.one;
            outline.useGraphicAlpha = true;
        }
    }

    /// <summary>기존 Button의 클릭·레이아웃·텍스트·아이콘을 보존하고 ColorTint 표면만 정리한다.</summary>
    public static void ApplyButton(Button button)
    {
        if (button == null) return;
        var image = button.targetGraphic as Image ?? button.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = null;
            image.overrideSprite = null;
            image.type = Image.Type.Simple;
            image.color = Color.white;
            FieldGuideArt.Frame(image);
            image.raycastTarget = true;
            var outline = image.GetComponent<Outline>() ?? image.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Bronze.r, Bronze.g, Bronze.b, 0.9f);
            outline.effectDistance = new Vector2(1.5f, 1.5f);
            outline.useGraphicAlpha = true;
            button.targetGraphic = image;
        }
        button.transition = Selectable.Transition.ColorTint;
        var colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.42f, 0.76f, 0.72f, 1f);
        colors.pressedColor = new Color(0.78f, 0.62f, 0.34f, 1f);
        colors.selectedColor = new Color(0.55f, 0.82f, 0.78f, 1f);
        colors.disabledColor = new Color(Surface.r, Surface.g, Surface.b, 0.45f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
    }

    /// <summary>기존 TMP 텍스트의 번역·글꼴·로컬라이징 컴포넌트는 보존하고 색과 자동 크기 상한만 조정한다.</summary>
    public static void SetTextStyle(TMP_Text text, float fontSize, bool muted = false)
    {
        if (text == null) return;
        text.color = muted ? SecondaryText : Text;
        text.enableAutoSizing = true;
        text.fontSizeMax = fontSize;
        text.fontSizeMin = Mathf.Min(fontSize, 12f);
    }

    private static Color Hex(string value)
    {
        ColorUtility.TryParseHtmlString("#" + value, out var color);
        return color;
    }
}
