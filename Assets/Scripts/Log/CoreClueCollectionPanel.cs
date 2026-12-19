using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class CoreClueCollectionPanel : MonoBehaviour
{
    private const int TotalClues = 9;
    private const string ButtonName = "CoreClueCollectionButton";
    private const string ArchiveButtonName = "EventDiscoveryArchiveButton";

    private static CoreClueCollectionPanel _instance;
    private static Button _sidebarButton;
    private static Button _archiveButton;
    private static RectTransform _sidebarFooter, _sidebarScroll;
    private static float _footerHeight, _scrollBottom;
    private Canvas _canvas;
    private CanvasGroup _group;
    private GameObject _window;
    private GameObject _listRoot;
    private ScrollRect _listScroll;
    private GameObject _detailRoot;
    private TMP_Text _countText;
    private TMP_Text _titleText;
    private TMP_Text _emptyText;
    private TMP_Text _detailTitle;
    private TMP_Text _detailScreen;
    private TMP_Text _detailNotebook;
    private Image _detailImage;
    private Button _archiveBack;
    private Button _closeButton;
    private Button _detailBack;
    private bool _isOpen;
    private bool _showArchive;
    private EventDefinition _archiveDetailEvent;
    private string _returnFocusId;
    private float _returnScrollPosition = 1f;
    private GameObject _lastListSelection;

    public static bool IsOpen => _instance != null && _instance._isOpen;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        Build();
    }

    private void OnEnable()
    {
        SubscribeProgress(true);
        EventDiscoveryArchive.Changed -= OnArchiveChanged;
        EventDiscoveryArchive.Changed += OnArchiveChanged;
        LocalizationManager.OnLanguageChanged += RefreshTexts;
        RefreshTexts();
    }

    private void OnDisable()
    {
        SubscribeProgress(false);
        EventDiscoveryArchive.Changed -= OnArchiveChanged;
        LocalizationManager.OnLanguageChanged -= RefreshTexts;
        Hide();
    }

    private void OnDestroy()
    {
        SubscribeProgress(false);
        if (_instance == this) _instance = null;
        if (_canvas != null) GameplayInputGate.UnregisterReadingOverlay(_canvas);
    }

    public static void EnsureSidebarButton(Transform host)
    {
        if (host == null) return;
        var existing = host.GetComponentsInChildren<Transform>(true).FirstOrDefault(child => child.name == ButtonName);
        if (existing != null)
        {
            _sidebarButton = existing.GetComponent<Button>();
            BindButton(_sidebarButton);
            SetSidebarVisibility(RunSessionManager.Instance != null && RunSessionManager.Instance.IsClueCollectionUnlocked());
            RefreshButtonLabels();
            EnsureArchiveButton(host, existing.parent);
            return;
        }

        var footerButton = host.GetComponentsInChildren<Button>(true)
            .FirstOrDefault(button => button.name == "Setting" || button.name == "Log" || button.name == "PartyEdit");
        var parent = footerButton != null ? footerButton.transform.parent : host;
        _sidebarButton = CreateSidebarButton(parent, ButtonName, ButtonText, "icon_core_clue");
        BindButton(_sidebarButton);
        SetSidebarVisibility(RunSessionManager.Instance != null && RunSessionManager.Instance.IsClueCollectionUnlocked());
        EnsureArchiveButton(host, parent);
    }

    private static void EnsureArchiveButton(Transform host, Transform preferredParent)
    {
        if (host == null) return;
        var existing = host.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(child => child.name == ArchiveButtonName);
        if (existing != null)
        {
            _archiveButton = existing.GetComponent<Button>();
            BindArchiveButton(_archiveButton);
            SetSidebarVisibility(RunSessionManager.Instance != null && RunSessionManager.Instance.IsClueCollectionUnlocked());
            return;
        }

        var parent = preferredParent != null ? preferredParent : host;
        _archiveButton = CreateSidebarButton(parent, ArchiveButtonName, ArchiveButtonText, "icon_notebook");
        BindArchiveButton(_archiveButton);
        SetSidebarVisibility(RunSessionManager.Instance != null && RunSessionManager.Instance.IsClueCollectionUnlocked());
    }

    private static Button CreateSidebarButton(Transform parent, string objectName, Func<string> textProvider, string iconName)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(0f, 50f);
        var layoutElement = go.AddComponent<LayoutElement>();
        layoutElement.minHeight = 50f;
        layoutElement.preferredHeight = 50f;
        var image = go.GetComponent<Image>();
        image.color = new Color(0.18f, 0.16f, 0.12f, 0.98f);
        image.raycastTarget = true;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0.54f, 0.47f, 0.31f, 1f);
        outline.effectDistance = new Vector2(1f, -1f);
        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(go.transform, false);
        var labelRt = (RectTransform)labelGo.transform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = Vector2.zero;
        labelRt.offsetMax = Vector2.zero;
        var label = labelGo.AddComponent<TextMeshProUGUI>();
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 20f;
        label.color = new Color(0.88f, 0.85f, 0.78f, 1f);
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        Loc.Bind(label, textProvider);
        var button = go.GetComponent<Button>();
        SystemIconArt.EnsureLeftIcon(button, iconName, 28f, 10f);
        return button;
    }

    private static void SetSidebarVisibility(bool visible)
    {
        if (_sidebarButton != null) _sidebarButton.gameObject.SetActive(visible);
        if (_archiveButton != null) _archiveButton.gameObject.SetActive(visible);
        if (_sidebarButton == null && _archiveButton == null) return;
        var footer = (_sidebarButton != null ? _sidebarButton.transform.parent : _archiveButton.transform.parent) as RectTransform;
        var layout = footer != null ? footer.GetComponent<VerticalLayoutGroup>() : null;
        if (layout == null) return;
        if (_sidebarFooter != footer)
        {
            _sidebarFooter = footer;
            _footerHeight = footer.rect.height;
            _sidebarScroll = footer.parent.GetComponentsInChildren<ScrollRect>(true)
                .FirstOrDefault(scroll => scroll.transform.parent == footer.parent)?.transform as RectTransform;
            _scrollBottom = _sidebarScroll != null ? _sidebarScroll.offsetMin.y : 0f;
        }
        int buttonCount = (_sidebarButton != null ? 1 : 0) + (_archiveButton != null ? 1 : 0);
        float extra = visible ? buttonCount * (50f + layout.spacing) : 0f;
        footer.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _footerHeight + extra);
        if (_sidebarScroll != null)
            // CanvasScaler may not yet have its final size in Awake. Preserve the
            // anchored top edge across resolution changes and only move the bottom.
            _sidebarScroll.offsetMin = new Vector2(_sidebarScroll.offsetMin.x, _scrollBottom + extra);
    }

    private static void BindButton(Button button)
    {
        if (button == null) return;
        GameplayInputGate.EnsureReadingEntry(button, RunReportPanel.IsOpen);
        button.onClick.RemoveListener(Open);
        button.onClick.AddListener(Open);
    }

    private static void BindArchiveButton(Button button)
    {
        if (button == null) return;
        GameplayInputGate.EnsureReadingEntry(button, RunReportPanel.IsOpen);
        button.onClick.RemoveListener(OpenArchive);
        button.onClick.AddListener(OpenArchive);
    }

    public static void RefreshReadingEntryLayer()
    {
        GameplayInputGate.RefreshReadingEntryLayers(RunReportPanel.IsOpen);
    }

    private static string ButtonText()
    {
        var session = RunSessionManager.Instance;
        if (session == null || !session.IsClueCollectionUnlocked())
            return Loc.Tr("핵심 단서");
        int count = session.DiscoveredClueCount;
        return Loc.Tr("핵심 단서 {0}/9 · {1}%", count, count * 100 / TotalClues);
    }

    public static void Open() => OpenCollection(false);

    public static void OpenArchive() => OpenCollection(true);

    private static void OpenCollection(bool archive)
    {
        var session = RunSessionManager.Instance;
        if (session == null || !session.IsClueCollectionUnlocked() || !GameplayInputGate.CanOpenReading()) return;

        if (_instance == null)
            _instance = new GameObject("CoreClueCollectionPanel").AddComponent<CoreClueCollectionPanel>();
        _instance.Show(archive);
    }

    public static void Close()
    {
        if (_instance != null) _instance.Hide();
    }

    private void Build()
    {
        var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        _canvas = canvasGo.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.overrideSorting = true;
        _canvas.sortingOrder = 32000;
        ResponsiveUi.Configure(_canvas);
        _group = canvasGo.GetComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.interactable = false;
        _group.blocksRaycasts = false;

        var backdrop = NewImage("Backdrop", canvasGo.transform, new Color(0f, 0f, 0f, 0.68f));
        Stretch(backdrop.rectTransform);
        var backdropButton = backdrop.gameObject.AddComponent<Button>();
        backdropButton.navigation = new Navigation { mode = Navigation.Mode.None };
        backdropButton.transition = Selectable.Transition.None;
        backdropButton.onClick.AddListener(Close);

        _window = NewImage("Window", canvasGo.transform, new Color(0.10f, 0.135f, 0.12f, 0.99f)).gameObject;
        var windowRt = (RectTransform)_window.transform;
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        var logicalSize = ResponsiveUi.LogicalSize(new Vector2(Screen.width, Screen.height));
        float windowWidth = Mathf.Min(960f, Mathf.Max(640f, logicalSize.x - 64f));
        float windowHeight = Mathf.Min(780f, Mathf.Max(560f, logicalSize.y - 64f));
        windowRt.sizeDelta = new Vector2(windowWidth, windowHeight);
        windowRt.anchoredPosition = Vector2.zero;
        FieldGuideArt.Frame(_window.GetComponent<Image>());

        _titleText = NewText("Title", _window.transform, "핵심 단서", 32f, FontStyles.Bold);
        Loc.Bind(_titleText, () => Loc.Tr("핵심 단서"));
        Anchor(_titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -74f), new Vector2(-110f, -24f));
        _countText = NewText("Count", _window.transform, "", 22f, FontStyles.Normal);
        Anchor(_countText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -112f), new Vector2(-36f, -76f));
        _archiveBack = NewButton("ArchiveBack", _window.transform, "뒤로", Vector2.zero, 120f, 48f);
        Anchor((RectTransform)_archiveBack.transform, Vector2.zero, Vector2.zero, new Vector2(10f, 6f), new Vector2(130f, 54f));
        SystemIconArt.EnsureLeftIcon(_archiveBack, "icon_back", 28f, 10f);
        _archiveBack.onClick.AddListener(ShowSelectedList);
        _archiveBack.gameObject.SetActive(false);

        _closeButton = NewButton("Close", _window.transform, "닫기",
            new Vector2(windowWidth * 0.5f - 70f, -windowHeight * 0.5f + 30f), 120f, 48f);
        SystemIconArt.EnsureRightIcon(_closeButton, "icon_close", 28f, 10f);
        _closeButton.onClick.AddListener(Close);

        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        scrollGo.transform.SetParent(_window.transform, false);
        var scrollRt = (RectTransform)scrollGo.transform;
        // Keep the scroll viewport above the footer close button.  The close
        // button is centered 30 logical pixels from the bottom and is 48
        // pixels high, so a 70 pixel bottom inset leaves a small hit-test gap
        // instead of letting the viewport cover the button's lower half.
        Anchor(scrollRt, Vector2.zero, Vector2.one, new Vector2(30f, 70f), new Vector2(-30f, -132f));
        scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.12f);
        var scroll = scrollGo.GetComponent<ScrollRect>();
        _listScroll = scroll;
        scroll.horizontal = false;
        scroll.vertical = true;

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewport.transform.SetParent(scrollGo.transform, false);
        var viewportRt = (RectTransform)viewport.transform;
        Stretch(viewportRt);
        scroll.viewport = viewportRt;

        _listRoot = new GameObject("List", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        _listRoot.transform.SetParent(viewport.transform, false);
        var listRt = (RectTransform)_listRoot.transform;
        listRt.pivot = new Vector2(0.5f, 1f);
        Anchor(listRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -12f), new Vector2(-12f, -12f));
        var layout = _listRoot.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 10f;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.childControlHeight = true;
        var fitter = _listRoot.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = listRt;

        _emptyText = NewText("Empty", _listRoot.transform, "등록된 탐사 기록이 없습니다.", 24f, FontStyles.Normal);
        Loc.Bind(_emptyText, () => Loc.Tr("등록된 탐사 기록이 없습니다."));
        _emptyText.alignment = TextAlignmentOptions.Center;
        var emptyLayout = _emptyText.gameObject.AddComponent<LayoutElement>();
        emptyLayout.minHeight = 90f;

        _detailRoot = NewImage("Detail", _window.transform, new Color(0.10f, 0.135f, 0.12f, 1f)).gameObject;
        Stretch((RectTransform)_detailRoot.transform);
        _detailBack = NewButton("Back", _detailRoot.transform, "뒤로",
            new Vector2(-windowWidth * 0.5f + 70f, -windowHeight * 0.5f + 30f), 120f, 48f);
        SystemIconArt.EnsureLeftIcon(_detailBack, "icon_back", 28f, 10f);
        _detailBack.onClick.AddListener(ShowSelectedList);
        var detailClose = NewButton("Close", _detailRoot.transform, "닫기",
            new Vector2(windowWidth * 0.5f - 70f, -windowHeight * 0.5f + 30f), 120f, 48f);
        SystemIconArt.EnsureRightIcon(detailClose, "icon_close", 28f, 10f);
        detailClose.onClick.AddListener(Close);

        _detailTitle = NewText("DetailTitle", _detailRoot.transform, "", 32f, FontStyles.Bold);
        Anchor(_detailTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -74f), new Vector2(-36f, -24f));

        var imageFrame = new GameObject("ImageFrame", typeof(RectTransform));
        imageFrame.transform.SetParent(_detailRoot.transform, false);
        Anchor((RectTransform)imageFrame.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -440f), new Vector2(330f, -140f));
        var imageGo = new GameObject("Image", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
        imageGo.transform.SetParent(imageFrame.transform, false);
        var imageRt = (RectTransform)imageGo.transform;
        Stretch(imageRt);
        imageRt.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        imageRt.GetComponent<AspectRatioFitter>().aspectRatio = 2f / 3f;
        _detailImage = imageGo.GetComponent<Image>();
        _detailImage.preserveAspect = true;

        _detailScreen = NewText("ScreenText", _detailRoot.transform, "", 22f, FontStyles.Normal);
        Anchor(_detailScreen.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(370f, -310f), new Vector2(-36f, -140f));
        _detailScreen.textWrappingMode = TextWrappingModes.Normal;

        _detailNotebook = NewText("NotebookText", _detailRoot.transform, "", 20f, FontStyles.Italic);
        Anchor(_detailNotebook.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(36f, 76f), new Vector2(-36f, 130f));
        _detailNotebook.textWrappingMode = TextWrappingModes.Normal;

        _detailRoot.SetActive(false);
        _canvas.gameObject.SetActive(false);
    }

    private void SubscribeProgress(bool subscribe)
    {
        var session = RunSessionManager.Instance;
        if (session == null) return;
        session.ClueProgressChanged -= RefreshTexts;
        if (subscribe) session.ClueProgressChanged += RefreshTexts;
    }

    private void RefreshTexts()
    {
        var session = RunSessionManager.Instance;
        bool unlocked = session != null && session.IsClueCollectionUnlocked();
        SetSidebarVisibility(unlocked);
        if (session == null) return;
        if (_countText != null && !_showArchive)
        {
            int count = session.DiscoveredClueCount;
            Loc.Bind(_countText, () => Loc.Tr("핵심 단서 {0}/9 · {1}%", count, count * 100 / TotalClues));
        }
        RefreshButtonLabels();
        RefreshArchiveButtonLabels();
        if (_isOpen && _showArchive && _archiveDetailEvent != null)
            ShowEventDetail(_archiveDetailEvent);
        else if (_isOpen && !_showArchive && _detailRoot != null && !_detailRoot.activeSelf)
            RefreshVisibleList();
    }

    private void OnArchiveChanged()
    {
        RefreshArchiveButtonLabels();
        if (!_isOpen || !_showArchive) return;
        if (_archiveDetailEvent != null) ShowEventDetail(_archiveDetailEvent);
        else RefreshVisibleList();
    }

    private static void RefreshButtonLabels()
    {
        if (_sidebarButton == null) return;
        var text = _sidebarButton.GetComponentInChildren<TMP_Text>(true);
        if (text != null) Loc.Bind(text, ButtonText);
    }

    private static void RefreshArchiveButtonLabels()
    {
        if (_archiveButton == null) return;
        var text = _archiveButton.GetComponentInChildren<TMP_Text>(true);
        if (text != null) Loc.Bind(text, ArchiveButtonText);
    }

    private static string ArchiveButtonText() => Loc.Tr("사건 도감");

    private void ShowSelectedList()
    {
        if (!GameplayInputGate.IsTopReadingOverlay(_canvas)) return;
        string focusId = _returnFocusId;
        float scrollPosition = _returnScrollPosition;
        _archiveDetailEvent = null;
        Loc.Set(_titleText, _showArchive ? "사건 도감" : "핵심 단서");
        _countText.gameObject.SetActive(true);
        _archiveBack.gameObject.SetActive(false);
        _detailRoot.SetActive(false);
        _listRoot.SetActive(true);
        RebuildShownList(focusId, scrollPosition, true);
        _returnFocusId = null;
        _returnScrollPosition = 1f;
    }

    private void RefreshVisibleList()
    {
        string id = CurrentListFocusId();
        RebuildShownList(id, CurrentScrollPosition(), id != null);
    }

    private void RebuildShownList(string focusId, float scrollPosition, bool selectRow)
    {
        ClearListRows();
        if (_showArchive) PopulateArchiveList();
        else PopulateClueList();
        ResetListScroll(scrollPosition);
        if (!selectRow || !GameplayInputGate.IsTopReadingOverlay(_canvas)) return;

        var rows = _listRoot.GetComponentsInChildren<Button>();
        var target = rows.FirstOrDefault(button => button.name == focusId) ?? rows.FirstOrDefault();
        FocusButton(target);
    }

    private void PopulateClueList()
    {
        var session = RunSessionManager.Instance;
        var clues = session == null ? Array.Empty<FieldObservation>() :
            session.DiscoveredClues.OrderBy(c => c.floor).ThenBy(c => c.routeId ?? "").ToArray();
        Loc.Bind(_emptyText, () => Loc.Tr("등록된 탐사 기록이 없습니다."));
        _emptyText.gameObject.SetActive(clues.Length == 0);
        foreach (var clue in clues) AddListRow(clue);
        Loc.Bind(_countText, () =>
        {
            int count = session == null ? 0 : session.DiscoveredClueCount;
            return Loc.Tr("핵심 단서 {0}/9 · {1}%", count, count * 100 / TotalClues);
        });
    }

    private void PopulateArchiveList()
    {
        var discovered = EventCatalog.All
            .Where(HasDiscoveredOutcome)
            .ToArray();
        _emptyText.gameObject.SetActive(discovered.Length == 0);
        Loc.Bind(_emptyText, () => Loc.Tr("발견된 사건이 없습니다."));
        foreach (var evt in discovered) AddArchiveRow(evt);
        int activeTotal = EventCatalog.All.Count(evt => EventCatalog.HasImplementedChoices(evt) || discovered.Contains(evt));
        Loc.Bind(_countText, () => Loc.Tr("사건 도감 {0}/{1}", discovered.Length, activeTotal));
    }

    private void ClearListRows()
    {
        foreach (Transform child in _listRoot.transform)
            if (child.gameObject != _emptyText.gameObject)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
    }

    private void ResetListScroll(float normalizedPosition = 1f)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_listRoot.transform);
        Canvas.ForceUpdateCanvases();
        _listScroll.StopMovement();
        _listScroll.verticalNormalizedPosition = Mathf.Clamp01(normalizedPosition);
    }

    private float CurrentScrollPosition() => _listScroll == null ? 1f : _listScroll.verticalNormalizedPosition;

    private string CurrentListFocusId()
    {
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected == null || !selected.activeInHierarchy || !selected.transform.IsChildOf(_listRoot.transform)) return null;
        return selected.name.StartsWith("EventArchive_", StringComparison.Ordinal) ||
               selected.name.StartsWith("Clue_", StringComparison.Ordinal) ? selected.name : null;
    }

    private void FocusButton(Button preferred)
    {
        if (!GameplayInputGate.IsTopReadingOverlay(_canvas)) return;
        var button = preferred != null && preferred.isActiveAndEnabled && preferred.IsInteractable()
            ? preferred : _closeButton;
        if (button != null && button.isActiveAndEnabled && button.IsInteractable())
            EventSystem.current?.SetSelectedGameObject(button.gameObject);
    }

    private void LateUpdate()
    {
        if (!_isOpen || !_listRoot.activeInHierarchy || _archiveDetailEvent != null ||
            EventSystem.current == null || !GameplayInputGate.IsTopReadingOverlay(_canvas)) return;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == _lastListSelection) return;
        _lastListSelection = selected;
        if (selected == null || selected.transform.parent != _listRoot.transform) return;

        var viewport = _listScroll.viewport;
        float travel = _listScroll.content.rect.height - viewport.rect.height;
        if (travel <= 0f) return;
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, selected.transform);
        float offset = bounds.min.y < viewport.rect.yMin ? viewport.rect.yMin - bounds.min.y :
            bounds.max.y > viewport.rect.yMax ? viewport.rect.yMax - bounds.max.y : 0f;
        if (Mathf.Abs(offset) < 0.5f) return;
        _listScroll.StopMovement();
        _listScroll.verticalNormalizedPosition = Mathf.Clamp01(CurrentScrollPosition() - offset / travel);
    }

    private static bool HasDiscoveredOutcome(EventDefinition evt)
    {
        if (evt == null || evt.choices == null) return false;
        foreach (var choice in evt.choices)
        {
            if (choice == null || choice.outcomes == null) continue;
            foreach (var outcome in choice.outcomes)
                if (outcome != null && EventDiscoveryArchive.IsDiscovered(evt, choice, outcome)) return true;
        }
        return false;
    }

    private void AddArchiveRow(EventDefinition evt)
    {
        var row = NewButton("EventArchive_" + evt.id, _listRoot.transform, "", Vector2.zero, 0f, 72f);
        row.gameObject.name = "EventArchive_" + evt.id;
        var layout = row.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = 72f;
        var label = row.GetComponentInChildren<TMP_Text>();
        Loc.Bind(label, () => Loc.Tr(evt.title));
        row.onClick.AddListener(() => ShowEventDetail(evt));
    }

    private void AddListRow(FieldObservation clue)
    {
        var row = NewButton("Clue_" + clue.id, _listRoot.transform, "", Vector2.zero, 0f, 72f);
        row.gameObject.name = "Clue_" + clue.id;
        var layout = row.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = 72f;
        var label = row.GetComponentInChildren<TMP_Text>();
        Loc.Bind(label, () => Loc.Tr(clue.title) + " · " + Loc.Tr("{0}층", clue.floor));
        row.onClick.AddListener(() => ShowDetail(clue));
    }

    private void ShowDetail(FieldObservation clue)
    {
        if (clue == null) return;
        _returnFocusId = "Clue_" + clue.id;
        _returnScrollPosition = CurrentScrollPosition();
        _listRoot.SetActive(false);
        _detailRoot.SetActive(true);
        Loc.Bind(_detailTitle, () => Loc.Tr(clue.title));
        Loc.Bind(_detailScreen, () => Loc.Tr(clue.screenText));
        Loc.Bind(_detailNotebook, () => Loc.Tr(clue.notebookText));
        var sprite = string.IsNullOrEmpty(clue.imageName) ? null : Resources.Load<Sprite>(clue.imageName);
        _detailImage.sprite = sprite;
        _detailImage.gameObject.SetActive(sprite != null);
        if (sprite == null)
            Loc.Bind(_detailScreen, () => Loc.Tr("이미지를 불러오지 못했습니다.") + "\n\n" + Loc.Tr(clue.screenText));
        FocusButton(_detailBack);
    }

    private void ShowEventDetail(EventDefinition evt)
    {
        if (evt == null) return;
        bool rebuildingDetail = _archiveDetailEvent == evt;
        float detailPosition = rebuildingDetail ? CurrentScrollPosition() : 1f;
        if (!rebuildingDetail)
        {
            _returnFocusId = "EventArchive_" + evt.id;
            _returnScrollPosition = CurrentScrollPosition();
        }
        _archiveDetailEvent = evt;
        _detailRoot.SetActive(false);
        _countText.gameObject.SetActive(false);
        _archiveBack.gameObject.SetActive(true);
        _listRoot.SetActive(true);
        ClearListRows();
        var scene = NewImage("EventScene", _listRoot.transform, new Color(1f, 1f, 1f, 1f));
        scene.sprite = FieldGuideArt.Event(evt.id);
        scene.preserveAspect = true;
        scene.raycastTarget = false;
        var sceneLayout = scene.gameObject.AddComponent<LayoutElement>();
        sceneLayout.minHeight = sceneLayout.preferredHeight = 220f;
        scene.gameObject.SetActive(scene.sprite != null);

        if (!string.IsNullOrEmpty(evt.bodyText))
            AddArchiveDetailText(() => Loc.Tr(evt.bodyText), FontStyles.Normal, 24f);
        foreach (var choice in evt.choices ?? new List<EventChoice>())
        {
            if (choice == null) continue;
            foreach (var outcome in choice.outcomes ?? new List<EventOutcome>())
            {
                if (outcome == null || !EventDiscoveryArchive.IsDiscovered(evt, choice, outcome)) continue;
                AddArchiveDetailText(() => Loc.Tr("선택: {0}", Loc.Tr(choice.label)), FontStyles.Bold, 22f);
                AddArchiveDetailText(() => Loc.Tr("결과: {0}", Loc.Tr(outcome.resultText)), FontStyles.Normal, 21f);
            }
        }
        Loc.Bind(_titleText, () => Loc.Tr(evt.title));
        ResetListScroll(detailPosition);
        if (!rebuildingDetail) FocusButton(_archiveBack);
    }

    private void AddArchiveDetailText(Func<string> textProvider, FontStyles style, float fontSize)
    {
        var label = NewText("EventDetailText", _listRoot.transform, "", fontSize, style);
        Loc.Bind(label, textProvider);
        label.textWrappingMode = TextWrappingModes.Normal;
        label.alignment = TextAlignmentOptions.Left;
    }

    private void Hide()
    {
        if (!_isOpen) return;
        _isOpen = false;
        GameplayInputGate.UnregisterReadingOverlay(_canvas);
        _group.alpha = 0f;
        _group.interactable = false;
        _group.blocksRaycasts = false;
        _canvas.gameObject.SetActive(false);
        _detailRoot.SetActive(false);
    }

    private void Show(bool archive)
    {
        _isOpen = true;
        _canvas.gameObject.SetActive(true);
        _canvas.transform.SetAsLastSibling();
        _group.alpha = 1f;
        _group.interactable = true;
        _group.blocksRaycasts = true;
        _showArchive = archive;
        _archiveDetailEvent = null;
        _returnFocusId = null;
        _returnScrollPosition = 1f;
        _lastListSelection = null;
        GameplayInputGate.RegisterReadingOverlay(_canvas);
        ShowSelectedList();
    }

    private void Update()
    {
        if (!_isOpen || !GameplayInputGate.IsTopReadingOverlay(_canvas)) return;
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
    }

    private static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static TMP_Text NewText(string name, Transform parent, string text, float size, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var label = go.AddComponent<TextMeshProUGUI>();
        label.font = TMP_Settings.defaultFontAsset;
        label.text = text;
        label.fontSize = size;
        label.color = new Color(0.88f, 0.85f, 0.78f, 1f);
        label.fontStyle = style;
        label.raycastTarget = false;
        return label;
    }

    private static Button NewButton(string name, Transform parent, string text, Vector2 pos, float width, float height)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        if (width > 0f) rt.sizeDelta = new Vector2(width, height);
        var image = go.GetComponent<Image>();
        image.color = new Color(0.18f, 0.16f, 0.12f, 1f);
        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(go.transform, false);
        var labelRt = (RectTransform)labelGo.transform;
        labelRt.anchorMin = Vector2.zero; labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = Vector2.zero; labelRt.offsetMax = Vector2.zero;
        var label = labelGo.AddComponent<TextMeshProUGUI>();
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 20f;
        label.color = new Color(0.88f, 0.85f, 0.78f, 1f);
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        Loc.Bind(label, () => Loc.Tr(text));
        return go.GetComponent<Button>();
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
    }

    private static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 low, Vector2 high)
    {
        rt.anchorMin = min; rt.anchorMax = max;
        rt.offsetMin = low; rt.offsetMax = high;
    }
}
