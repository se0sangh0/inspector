// SettingPopup.cs
// 설정 팝업 컨트롤러. PanelBase 의 DOTween 페이드 패턴을 따름.
//
// ── 항목 ────────────────────────────────────────────────────────
//   - BGM 음량 슬라이더 (0~1)
//   - SFX 음량 슬라이더 (0~1)
//   - 화면 모드 드롭다운 (전체화면 / 전체화면 창모드 / 창모드) — 해상도 1920x1080 고정
//   - "메인화면으로" 버튼 → GameStartScene 로드
//   - 게임 종료 버튼 (재화 초기화는 2026-06-11 제거 — 디버그 툴 F1 에서 가능)
//   - 닫기 버튼 → Close() 호출
//
// ── 인스펙터 ───────────────────────────────────────────────────
//   SettingPopup.prefab 루트에 부착하고 슬라이더/드롭다운/버튼 연결.
//   CanvasGroup alpha=0 으로 두면 PanelBase 가 페이드 인 처리.

using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using System.Collections.Generic;

public class SettingPopup : PanelBase
{
    private const string KEY_SCREEN_MODE = "settings_screen_mode";
    private const string KEY_RESOLUTION  = "settings_resolution_idx";
    private const string MAIN_SCENE      = "GameStartScene";

    // 드롭다운 인덱스 → FullScreenMode 매핑 (UI 표시 순서와 일치)
    private static readonly FullScreenMode[] ScreenModes =
    {
        FullScreenMode.ExclusiveFullScreen, // 0 — 전체화면
        FullScreenMode.FullScreenWindow,    // 1 — 전체화면 (창모드)
        FullScreenMode.Windowed,            // 2 — 창모드
    };

    private static readonly string[] ScreenModeLabels =
    {
        "전체화면",
        "전체화면 (창모드)",
        "창모드",
    };

    // 해상도 옵션 — 추가하려면 여기 배열만 늘리면 됨. (16:9 기준 + 일반 PC 해상도)
    private static readonly Vector2Int[] Resolutions =
    {
        new Vector2Int(3840, 2160), // 4K
        new Vector2Int(2560, 1440), // QHD
        new Vector2Int(1920, 1080), // Full HD
        new Vector2Int(1600,  900),
        new Vector2Int(1366,  768),
        new Vector2Int(1280,  720), // HD
        new Vector2Int(2732, 2048), // iPad Pro 12.9 (2018); preserve saved indices
    };

    [Header("음량")]
    [SerializeField] private Slider bgmSlider;
    [SerializeField] private Slider sfxSlider;
    private Slider _narrationSlider;
    private TMP_Text _narrationLabel;

    [Header("화면 모드")]
    [Tooltip("TMP_Dropdown — 옵션은 OnOpened 에서 자동으로 채움 (한국어 라벨 3개).")]
    [SerializeField] private TMP_Dropdown screenModeDropdown;

    [Header("해상도")]
    [Tooltip("TMP_Dropdown — Resolutions 배열에서 자동으로 채움 (\"1920x1080\" 등).")]
    [SerializeField] private TMP_Dropdown resolutionDropdown;

    [Header("언어 (Language)")]
    [Tooltip("TMP_Dropdown — 비워 두면 화면모드 드롭다운을 복제해 런타임에 자동 생성합니다.")]
    [SerializeField] private TMP_Dropdown languageDropdown;
    private TMP_Dropdown _langDrop; // 실제 사용 핸들 (인스펙터 값 또는 런타임 복제)
    private TMP_Text _webDisplayNote;

    [Header("버튼")]
    [SerializeField] private Button toMainButton;
    [SerializeField] private Button closeButton;

    // ── 열릴 때마다 현재 값 동기화 + 리스너 등록 ────────────────────
    protected override void OnOpened()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySfxById(SfxId.ButtonClick);
            if (bgmSlider != null) bgmSlider.SetValueWithoutNotify(AudioManager.Instance.BgmVolume);
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(AudioManager.Instance.SfxVolume);
        }

        EnsureLanguageDropdown(); // 언어 드롭다운 준비 (BindListeners 전에)
        EnsureNarrationSlider();
        ConfigureLayout();
        SystemIconArt.EnsureGlyphOnlyIcon(closeButton, "icon_close", 40f);

        if (!IsWebGLPlayer && screenModeDropdown != null)
        {
            // 옵션을 매번 다시 채워서 prefab 에 옵션이 비어 있어도 안전. 라벨은 현재 언어로.
            screenModeDropdown.ClearOptions();
            var opts = new List<TMP_Dropdown.OptionData>(ScreenModeLabels.Length);
            foreach (var label in ScreenModeLabels) opts.Add(new TMP_Dropdown.OptionData(Loc.Tr(label)));
            screenModeDropdown.AddOptions(opts);

            int savedIdx = PlayerPrefs.GetInt(KEY_SCREEN_MODE, ResolveCurrentScreenModeIndex());
            savedIdx = Mathf.Clamp(savedIdx, 0, ScreenModes.Length - 1);
            screenModeDropdown.SetValueWithoutNotify(savedIdx);
        }

        if (!IsWebGLPlayer && resolutionDropdown != null)
        {
            resolutionDropdown.ClearOptions();
            var opts = new List<TMP_Dropdown.OptionData>(Resolutions.Length);
            foreach (var r in Resolutions) opts.Add(new TMP_Dropdown.OptionData($"{r.x}x{r.y}"));
            resolutionDropdown.AddOptions(opts);

            int savedIdx = PlayerPrefs.GetInt(KEY_RESOLUTION, ResolveCurrentResolutionIndex());
            savedIdx = Mathf.Clamp(savedIdx, 0, Resolutions.Length - 1);
            resolutionDropdown.SetValueWithoutNotify(savedIdx);
        }

        ApplyDisplaySettingsVisibility(IsWebGLPlayer);

        // 씬 컨텍스트별 ToMainButton 처리.
        // GameStartScene 에서는 GameStartScene 의 Exit 버튼과 중복이라 숨김.
        // 다른 씬(게임 진행 중)에서는 표시 + 라벨 "메인화면으로" 로 강제.
        if (toMainButton != null)
        {
            bool isMainScene = SceneManager.GetActiveScene().name == MAIN_SCENE;
            toMainButton.gameObject.SetActive(!isMainScene);
            if (!isMainScene)
            {
                var label = toMainButton.GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = Loc.Tr("메인화면으로");
            }
        }

        BindListeners(true);

        // 프리팹 정적 라벨(음량·화면 모드 등)을 현재 언어로 교체
        Loc.Localize(gameObject);
    }

    // ── 언어 드롭다운 준비 (인스펙터 미배선 시 화면모드 드롭다운 복제) ──
    private void EnsureLanguageDropdown()
    {
        if (_langDrop == null)
        {
            if (languageDropdown != null)
            {
                _langDrop = languageDropdown;
            }
            else if (screenModeDropdown != null)
            {
                var clone = Instantiate(screenModeDropdown.gameObject, screenModeDropdown.transform.parent);
                clone.name = "LanguageDropdown";
                clone.transform.SetSiblingIndex(screenModeDropdown.transform.GetSiblingIndex()); // 화면모드 위
                _langDrop = clone.GetComponent<TMP_Dropdown>();
                _langDrop.onValueChanged.RemoveAllListeners(); // 복제된 화면모드 리스너 제거

                // 레이아웃 그룹이 없으면 겹치지 않게 위로 살짝 올림
                if (screenModeDropdown.transform.parent.GetComponent<LayoutGroup>() == null)
                {
                    var rt  = (RectTransform)_langDrop.transform;
                    var src = (RectTransform)screenModeDropdown.transform;
                    rt.anchoredPosition = src.anchoredPosition + new Vector2(0f, src.rect.height + 16f);
                }
            }
        }
        if (_langDrop == null) return;

        _langDrop.ClearOptions();
        _langDrop.AddOptions(new List<TMP_Dropdown.OptionData>
        {
            new TMP_Dropdown.OptionData("한국어"),
            new TMP_Dropdown.OptionData("English"),
            new TMP_Dropdown.OptionData("繁體中文"),
        });
        _langDrop.SetValueWithoutNotify((int)LocalizationManager.Current);
        _langDrop.RefreshShownValue();
    }

    private void EnsureNarrationSlider()
    {
        if (_narrationSlider == null && sfxSlider != null)
        {
            _narrationSlider = Instantiate(sfxSlider, sfxSlider.transform.parent);
            _narrationSlider.name = "NarrationSlider";
            _narrationSlider.onValueChanged = new Slider.SliderEvent();
            _narrationSlider.minValue = 0f;
            _narrationSlider.maxValue = 1f;
            _narrationSlider.wholeNumbers = false;
        }
        if (_narrationSlider != null) _narrationSlider.SetValueWithoutNotify(NarrationPlayer.Volume);
    }

    // Six rows reserve independent narration volume without covering the bottom buttons.
    private void ConfigureLayout()
    {
        var panel = transform.Find("Panel") as RectTransform;
        if (panel == null) return;
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;
        panel.sizeDelta = new Vector2(1240, 920);
        LayoutSettingRow(panel, bgmSlider, -275);
        LayoutSettingRow(panel, sfxSlider, -380);
        LayoutSettingRow(panel, screenModeDropdown, -590);
        LayoutSettingRow(panel, resolutionDropdown, -695);
        if (_narrationSlider != null)
        {
            PlaceSettingControl(panel, (RectTransform)_narrationSlider.transform, new Vector2(160, -485), new Vector2(650, 60));
            if (_narrationLabel == null)
            {
                var go = new GameObject("NarrationLabel", typeof(RectTransform));
                _narrationLabel = go.AddComponent<TextMeshProUGUI>();
                var audioLabel = panel.Find(sfxSlider.name + "Heading")?.GetComponent<TMP_Text>();
                _narrationLabel.font = audioLabel != null ? audioLabel.font : TMP_Settings.defaultFontAsset;
                _narrationLabel.fontSize = audioLabel != null ? audioLabel.fontSize : 30;
                _narrationLabel.fontStyle = audioLabel != null ? audioLabel.fontStyle : FontStyles.Normal;
                _narrationLabel.color = Color.white;
                _narrationLabel.raycastTarget = false;
                _narrationLabel.alignment = TextAlignmentOptions.MidlineLeft;
            }
            PlaceSettingControl(panel, _narrationLabel.rectTransform, new Vector2(-370, -485), new Vector2(300, 60));
            Loc.Set(_narrationLabel, "음성");
        }
        if (_langDrop != null)
        {
            PlaceSettingControl(panel, (RectTransform)_langDrop.transform, new Vector2(160, -170), new Vector2(650, 60));
            var label = panel.Find("LanguageLabel")?.GetComponent<TMP_Text>();
            if (label == null)
            {
                var go = new GameObject("LanguageLabel", typeof(RectTransform));
                label = go.AddComponent<TextMeshProUGUI>();
                label.font = _langDrop.captionText != null ? _langDrop.captionText.font : TMP_Settings.defaultFontAsset;
                label.fontSize = 30;
                label.color = Color.white;
                label.raycastTarget = false;
            }
            PlaceSettingControl(panel, label.rectTransform, new Vector2(-370, -170), new Vector2(300, 60));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Loc.Set(label, "언어");
        }
    }

    private static bool IsWebGLPlayer => Application.platform == RuntimePlatform.WebGLPlayer;

    private void ApplyDisplaySettingsVisibility(bool browserSized)
    {
        bool showDesktopSettings = !browserSized;
        SetDisplaySettingVisible(screenModeDropdown, showDesktopSettings);
        SetDisplaySettingVisible(resolutionDropdown, showDesktopSettings);

        var panel = transform.Find("Panel") as RectTransform;
        if (!showDesktopSettings && panel != null)
        {
            if (_webDisplayNote == null)
            {
                var go = new GameObject("WebDisplayNote", typeof(RectTransform));
                go.transform.SetParent(panel, false);
                _webDisplayNote = go.AddComponent<TextMeshProUGUI>();
                _webDisplayNote.font = TMP_Settings.defaultFontAsset;
                _webDisplayNote.fontSize = 30;
                _webDisplayNote.color = Color.white;
                _webDisplayNote.raycastTarget = false;
                _webDisplayNote.alignment = TextAlignmentOptions.MidlineLeft;
            }
            PlaceSettingControl(panel, _webDisplayNote.rectTransform, new Vector2(0, -590), new Vector2(1040, 60));
            Loc.Set(_webDisplayNote, "브라우저 창 크기에 맞춤");
            _webDisplayNote.gameObject.SetActive(true);
        }
        else if (_webDisplayNote != null)
        {
            _webDisplayNote.gameObject.SetActive(false);
        }
    }

    private static void SetDisplaySettingVisible(TMP_Dropdown dropdown, bool visible)
    {
        if (dropdown == null) return;
        dropdown.gameObject.SetActive(visible);
        var label = dropdown.transform.parent != null
            ? dropdown.transform.parent.Find(dropdown.name + "Heading")
            : null;
        if (label != null) label.gameObject.SetActive(visible);
    }

    private static void LayoutSettingRow(RectTransform panel, Component control, float y)
    {
        if (control == null) return;
        // Preserve each authored label when moving controls out of their placeholder row.
        string labelName = control.name + "Heading";
        var label = panel.Find(labelName) as RectTransform;
        if (label == null && control.transform.parent != panel)
            label = control.transform.parent.Find("Label") as RectTransform;
        if (label != null)
        {
            label.name = labelName;
            PlaceSettingControl(panel, label, new Vector2(-370, y), new Vector2(300, 60));
            var text = label.GetComponent<TMP_Text>();
            if (text != null) text.alignment = TextAlignmentOptions.MidlineLeft;
        }
        PlaceSettingControl(panel, (RectTransform)control.transform, new Vector2(160, y), new Vector2(650, 60));
    }

    private static void PlaceSettingControl(RectTransform panel, RectTransform control, Vector2 position, Vector2 size)
    {
        control.SetParent(panel, false);
        control.anchorMin = control.anchorMax = new Vector2(0.5f, 1);
        control.pivot = new Vector2(0.5f, 0.5f);
        control.anchoredPosition = position;
        control.sizeDelta = size;
    }

    // ── 닫히기 직전 리스너 해제 ────────────────────────────────────
    protected override void OnClosed() => BindListeners(false);

    private void CloseFromButton()
    {
        AudioManager.Instance?.PlaySfxById(SfxId.Cancel);
        Close();
    }

    private void BindListeners(bool subscribe)
    {
        if (bgmSlider != null)
        {
            bgmSlider.onValueChanged.RemoveListener(OnBgmChanged);
            if (subscribe) bgmSlider.onValueChanged.AddListener(OnBgmChanged);
        }
        if (sfxSlider != null)
        {
            sfxSlider.onValueChanged.RemoveListener(OnSfxChanged);
            if (subscribe) sfxSlider.onValueChanged.AddListener(OnSfxChanged);
        }
        if (_narrationSlider != null)
        {
            _narrationSlider.onValueChanged.RemoveListener(NarrationPlayer.SetVolume);
            if (subscribe) _narrationSlider.onValueChanged.AddListener(NarrationPlayer.SetVolume);
        }
        if (screenModeDropdown != null)
        {
            screenModeDropdown.onValueChanged.RemoveListener(OnScreenModeChanged);
            if (subscribe) screenModeDropdown.onValueChanged.AddListener(OnScreenModeChanged);
        }
        if (resolutionDropdown != null)
        {
            resolutionDropdown.onValueChanged.RemoveListener(OnResolutionChanged);
            if (subscribe) resolutionDropdown.onValueChanged.AddListener(OnResolutionChanged);
        }
        if (_langDrop != null)
        {
            _langDrop.onValueChanged.RemoveListener(OnLanguageChanged);
            if (subscribe) _langDrop.onValueChanged.AddListener(OnLanguageChanged);
        }
        if (toMainButton != null)
        {
            toMainButton.onClick.RemoveListener(OnToMain);
            if (subscribe) toMainButton.onClick.AddListener(OnToMain);
        }
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseFromButton);
            if (subscribe) closeButton.onClick.AddListener(CloseFromButton);
        }
    }

    private void OnBgmChanged(float v)
    {
        if (AudioManager.Instance != null) AudioManager.Instance.SetBgmVolume(v);
    }

    private void OnSfxChanged(float v)
    {
        if (AudioManager.Instance != null) AudioManager.Instance.SetSfxVolume(v);
    }

    private void OnScreenModeChanged(int idx)
    {
        if (IsWebGLPlayer) return;
        idx = Mathf.Clamp(idx, 0, ScreenModes.Length - 1);
        var res = GetCurrentResolution();
        Screen.SetResolution(res.x, res.y, ScreenModes[idx]);
        PlayerPrefs.SetInt(KEY_SCREEN_MODE, idx);
    }

    private void OnResolutionChanged(int idx)
    {
        if (IsWebGLPlayer) return;
        idx = Mathf.Clamp(idx, 0, Resolutions.Length - 1);
        var res = Resolutions[idx];
        Screen.SetResolution(res.x, res.y, Screen.fullScreenMode);
        PlayerPrefs.SetInt(KEY_RESOLUTION, idx);
    }

    // 저장된 언어 번호는 유지하고 화면의 표시만 갱신한다.
    private void OnLanguageChanged(int idx)
    {
        LocalizationManager.SetLanguage(LocalizationManager.ValidateLanguage(idx));
        if (_webDisplayNote != null) Loc.Set(_webDisplayNote, "브라우저 창 크기에 맞춤");
        if (screenModeDropdown != null)
        {
            for (int i = 0; i < screenModeDropdown.options.Count && i < ScreenModeLabels.Length; i++)
                screenModeDropdown.options[i].text = Loc.Tr(ScreenModeLabels[i]);
            screenModeDropdown.RefreshShownValue();
        }
    }

    private Vector2Int GetCurrentResolution()
    {
        int idx = resolutionDropdown != null
            ? resolutionDropdown.value
            : PlayerPrefs.GetInt(KEY_RESOLUTION, 0);
        idx = Mathf.Clamp(idx, 0, Resolutions.Length - 1);
        return Resolutions[idx];
    }

    private static int ResolveCurrentScreenModeIndex()
    {
        var current = Screen.fullScreenMode;
        for (int i = 0; i < ScreenModes.Length; i++)
            if (ScreenModes[i] == current) return i;
        return 1; // 폴백: FullScreenWindow
    }

    private static int ResolveCurrentResolutionIndex()
    {
        int w = Screen.width, h = Screen.height;
        for (int i = 0; i < Resolutions.Length; i++)
            if (Resolutions[i].x == w && Resolutions[i].y == h) return i;
        return 0; // 폴백: 첫 번째
    }

    private void OnToMain() => SceneTransition.Go(MAIN_SCENE);
}
