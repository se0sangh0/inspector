using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>기존 전투 UI의 참조와 이벤트를 유지하면서 화면 배치를 적용한다.</summary>
public static class BattleHudLayout
{
    public const float SidebarWidth = 360f;

    public static void Apply(LeftPanelView view)
    {
        var panel = view.transform as RectTransform;
        var canvas = view.GetComponentInParent<Canvas>();
        if (panel == null || canvas == null || !canvas.isRootCanvas) return;
        ResponsiveUi.Configure(canvas);
        DisableLayout(panel);
        panel.sizeDelta = new Vector2(SidebarWidth, panel.sizeDelta.y);
        BattleHudTheme.ApplyPanel(panel.GetComponent<Image>());

        foreach (string path in new[] { "NodeDisplay", "GamePlayScene_RightMainArea", "MercenaryRoot", "RestPanel" })
        {
            var right = canvas.transform.Find(path) as RectTransform;
            if (right == null) continue;
            right.offsetMin = new Vector2(SidebarWidth, right.offsetMin.y);
        }

        var title = panel.Find("Text (TMP)") as RectTransform;
        Place(title, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(-36, 56));
        if (title != null) BattleHudTheme.SetTextStyle(title.GetComponent<TMP_Text>(), 30f);
        BuildPartySummary(panel);

        var scroll = panel.Find("Scroll View") as RectTransform;
        Place(scroll, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0, -35), new Vector2(-36, -570));
        if (scroll != null)
        {
            var image = scroll.GetComponent<Image>();
            if (image != null) image.color = Color.clear;
            var viewport = scroll.Find("Viewport") as RectTransform;
            if (viewport != null) { viewport.offsetMin = Vector2.zero; viewport.offsetMax = new Vector2(-12, 0); }
        }

        var footer = panel.Find("Image") as RectTransform;
        Place(footer, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 20), new Vector2(-36, 166));
        if (footer != null)
        {
            var image = footer.GetComponent<Image>();
            FieldGuideArt.Frame(image);
            var layout = footer.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset();
            layout.spacing = 8;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            foreach (var button in footer.GetComponentsInChildren<Button>(true))
            {
                var element = button.GetComponent<LayoutElement>() ?? button.gameObject.AddComponent<LayoutElement>();
                element.minHeight = element.preferredHeight = 50;
                element.flexibleHeight = 0;
            }
        }
        foreach (var button in panel.GetComponentsInChildren<Button>(true)) BattleHudTheme.ApplyButton(button);
        foreach (var text in panel.GetComponentsInChildren<TMP_Text>(true))
            if (text.transform != title && !text.transform.IsChildOf(panel.Find("PartySummary"))) BattleHudTheme.SetTextStyle(text, 20f);
        StyleDetails(panel);

        var tab = panel.Find("CollapseTab") as RectTransform;
        if (tab != null)
        {
            tab.sizeDelta = new Vector2(36, 72);
            tab.GetComponent<LeftPanelToggle>()?.KeepTabVisible();
        }
        var main = canvas.transform.Find("GamePlayScene_RightMainArea") as RectTransform;
        if (main != null) ApplyBattle(main);
    }

    private static void ApplyBattle(RectTransform main)
    {
        var status = main.Find("StatusArea") as RectTransform;
        var my = status != null ? status.Find("MyStatus") as RectTransform : null;
        if (my == null) return;
        DisableLayout(status);
        DisableLayout(my);
        Place(status, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(-36, 78));
        Stretch(my);
        BattleHudTheme.ApplyPanel(my.GetComponent<Image>());
        var header = my.Find("HeaderRow") as RectTransform;
        DisableLayout(header);
        Place(header, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-214, 0), new Vector2(150, 58));
        if (header != null)
        {
            var label = header.Find("Text (TMP)");
            if (label != null) label.gameObject.SetActive(false);
            var turn = header.Find("show_turn") as RectTransform;
            Stretch(turn);
            if (turn != null) BattleHudTheme.SetTextStyle(turn.GetComponent<TMP_Text>(), 23f, true);
        }
        var bar = my.Find("StackBar") as RectTransform;
        DisableLayout(bar);
        Stretch(bar);
        if (bar != null && bar.GetComponent<Image>() != null) bar.GetComponent<Image>().color = Color.clear;
        var row = bar != null ? bar.Find("Row_3_Boxes") as RectTransform : null;
        DisableLayout(row);
        Stretch(row);
        if (row != null)
        {
            string[] boxes = { "Box_Attack", "Box_Tank", "Box_Support" };
            for (int i = 0; i < boxes.Length; i++)
            {
                var box = row.Find(boxes[i]) as RectTransform;
                DisableLayout(box);
                Place(box, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14 + i * 212, 0), new Vector2(200, 58));
                if (box == null) continue;
                BattleHudTheme.ApplyPanel(box.GetComponent<Image>(), false);
                var outline = box.GetComponent<Outline>();
                if (outline != null) outline.enabled = false;
                var job = box.Find("job") as RectTransform;
                Place(job, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(42, 42));
                var score = box.Find("job_score") as RectTransform;
                Place(score, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(72, 0), new Vector2(112, 48));
                if (score != null) BattleHudTheme.SetTextStyle(score.GetComponent<TMP_Text>(), 38f);
            }
            var end = row.Find("Turn_Button") as RectTransform;
            Place(end, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(180, 54));
            if (end != null)
            {
                var button = end.GetComponent<Button>();
                BattleHudTheme.ApplyButton(button);
                var colors = button.colors;
                colors.normalColor = new Color(.82f, 1f, .92f);
                colors.highlightedColor = Color.white;
                colors.pressedColor = new Color(.85f, .72f, .48f);
                colors.selectedColor = colors.highlightedColor;
                button.colors = colors;
                foreach (var text in end.GetComponentsInChildren<TMP_Text>()) BattleHudTheme.SetTextStyle(text, 23f);
            }
        }
        var hand = main.Find("CardArea") as RectTransform;
        Place(hand, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0.5f), new Vector2(-90, 114), new Vector2(-240, 156));
        if (hand != null)
        {
            var layout = hand.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset();
            layout.spacing = 18;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            foreach (var card in hand.GetComponentsInChildren<StackCardController>(true))
                ((RectTransform)card.transform).sizeDelta = new Vector2(246, 156);
        }
        var deck = main.Find("Deck") as RectTransform;
        Place(deck, new Vector2(1, 0), new Vector2(1, 0), new Vector2(0.5f, 0.5f), new Vector2(-100, 114), new Vector2(144, 156));
        if (deck != null)
            foreach (var text in deck.GetComponentsInChildren<TMP_Text>(true)) BattleHudTheme.SetTextStyle(text, text.name == "CountText" ? 40 : 20);
    }

    private static void StyleDetails(RectTransform panel)
    {
        foreach (var accordion in panel.GetComponentsInChildren<AccordionController>(true))
        {
            var header = accordion.transform.Find("Button_Header") as RectTransform;
            if (header != null) header.sizeDelta = new Vector2(header.sizeDelta.x, 48);
            if (accordion.contentPanel != null) BattleHudTheme.ApplyPanel(accordion.contentPanel.GetComponent<Image>(), false);
        }
        foreach (string path in new[] { "Scroll View/Viewport/Content/Money_Accordion/Image_Content/Item_SoulStone", "Scroll View/Viewport/Content/Money_Accordion/Image_Content/Magic_SoulStone", "Scroll View/Viewport/Content/Deck_Accordion/Image_Content/Row_1_Deck" })
        {
            var row = panel.Find(path);
            if (row != null) BattleHudTheme.ApplyPanel(row.GetComponent<Image>(), false);
        }
        foreach (var slot in panel.GetComponentsInChildren<CardSlotView>(true))
        {
            BattleHudTheme.ApplyPanel(slot.GetComponent<Image>());
            var left = slot.transform.Find("Left_Area");
            if (left != null)
            {
                var element = left.GetComponent<LayoutElement>();
                if (element != null) { element.minWidth = 48; element.preferredWidth = 48; element.flexibleWidth = 0; }
            }
            foreach (string skill in new[] { "Skill1", "Skill2" })
            {
                var box = slot.transform.Find("Right_Area/Skill_Line/" + skill);
                var name = box != null ? box.Find(skill.ToLowerInvariant() + "NameText") as RectTransform : null;
                if (name != null) { name.anchorMin = Vector2.zero; name.anchorMax = Vector2.one; name.offsetMin = new Vector2(36, 0); name.offsetMax = new Vector2(-4, 0); }
            }
            foreach (var element in slot.GetComponentsInChildren<LayoutElement>(true))
                if (element.name == "HP_score" || element.name == "Stress_score") { element.minWidth = 72; element.preferredWidth = 72; element.flexibleWidth = 0; }
        }
    }

    private static void BuildPartySummary(RectTransform panel)
    {
        if (panel.Find("PartySummary") != null) return;
        var root = new GameObject("PartySummary", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(panel, false);
        Place(root, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -88), new Vector2(-44, 200));
        TMP_Text template = panel.GetComponentInChildren<TMP_Text>(true);
        var names = new TMP_Text[4];
        var health = new TMP_Text[4];
        for (int i = 0; i < 4; i++)
        {
            names[i] = CreateText(root, "Name" + i, template);
            health[i] = CreateText(root, "Health" + i, template);
            Place(names[i].rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -16 - i * 42), new Vector2(164, 34));
            Place(health[i].rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -16 - i * 42), new Vector2(142, 34));
            names[i].alignment = TextAlignmentOptions.Left;
            health[i].alignment = TextAlignmentOptions.Right;
            BattleHudTheme.SetTextStyle(names[i], 24);
            BattleHudTheme.SetTextStyle(health[i], 21, true);
        }
        root.gameObject.AddComponent<BattleHudPartySummary>().Initialize(names, health);
    }

    private static TMP_Text CreateText(Transform parent, string name, TMP_Text template)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<TextMeshProUGUI>();
        text.font = template != null ? template.font : TMP_Settings.defaultFontAsset;
        text.raycastTarget = false;
        text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        text.text = "";
        return text;
    }

    private static void DisableLayout(RectTransform rect)
    {
        if (rect == null) return;
        var layout = rect.GetComponent<LayoutGroup>();
        if (layout != null) layout.enabled = false;
        var fitter = rect.GetComponent<ContentSizeFitter>();
        if (fitter != null) fitter.enabled = false;
    }

    private static void Stretch(RectTransform rect) => Place(rect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

    private static void Place(RectTransform rect, Vector2 min, Vector2 max, Vector2 pivot, Vector2 position, Vector2 size)
    {
        if (rect == null) return;
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
