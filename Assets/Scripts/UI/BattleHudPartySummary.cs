using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>전투 HUD에 살아 있는 파티 이름과 HP·실드를 읽기 전용으로 표시한다.</summary>
public sealed class BattleHudPartySummary : MonoBehaviour
{
    private const int SlotCount = 4;
    private TMP_Text[] _nameTexts = new TMP_Text[SlotCount];
    private TMP_Text[] _healthTexts = new TMP_Text[SlotCount];
    private readonly List<FellowData> _bound = new();
    private bool _initialized;
    private Image[] _portraits, _badges, _bars;

    /// <summary>부모가 생성한 네 이름·네 HP 텍스트를 연결한다. 이미 활성화된 뒤 호출해도 즉시 갱신한다.</summary>
    public void Initialize(TMP_Text[] names, TMP_Text[] health, Image[] portraits, Image[] badges, Image[] bars)
    {
        _nameTexts = CopySlots(names);
        _healthTexts = CopySlots(health);
        _portraits = portraits;
        _badges = badges;
        _bars = bars;
        _initialized = true;
        Subscribe();
    }

    private void OnEnable()
    {
        if (_initialized) Subscribe();
    }

    private void Start()
    {
        if (_initialized) Subscribe();
    }

    private void OnDisable() => Unsubscribe();

    private void OnDestroy() => Unsubscribe();

    private void Subscribe()
    {
        Unsubscribe();
        LocalizationManager.OnLanguageChanged -= Refresh;
        LocalizationManager.OnLanguageChanged += Refresh;

        if (PartyManager.Instance == null)
        {
            Refresh();
            return;
        }

        PartyManager.Instance.OnPartyChanged -= OnPartyChanged;
        PartyManager.Instance.OnPartyChanged += OnPartyChanged;
        BindFellows(PartyManager.Instance.GetActiveFellows());
        Refresh();
    }

    private void Unsubscribe()
    {
        if (PartyManager.Instance != null)
            PartyManager.Instance.OnPartyChanged -= OnPartyChanged;
        LocalizationManager.OnLanguageChanged -= Refresh;
        foreach (var fellow in _bound)
        {
            if (fellow == null) continue;
            fellow.OnHpChanged -= OnFellowChanged;
            fellow.OnShieldChanged -= OnFellowChanged;
            fellow.OnDied -= OnFellowDied;
        }
        _bound.Clear();
    }

    private void BindFellows(IEnumerable<FellowData> fellows)
    {
        foreach (var fellow in fellows ?? Enumerable.Empty<FellowData>())
        {
            if (fellow == null || fellow.isDead) continue;
            fellow.OnHpChanged -= OnFellowChanged;
            fellow.OnShieldChanged -= OnFellowChanged;
            fellow.OnDied -= OnFellowDied;
            fellow.OnHpChanged += OnFellowChanged;
            fellow.OnShieldChanged += OnFellowChanged;
            fellow.OnDied += OnFellowDied;
            _bound.Add(fellow);
        }
    }

    private void OnPartyChanged() => Subscribe();

    private void OnFellowChanged(int _) => Refresh();

    private void OnFellowChanged() => Refresh();

    private void OnFellowDied() => Subscribe();

    private void Refresh()
    {
        var fellows = PartyManager.Instance == null
            ? new List<FellowData>()
            : PartyManager.Instance.GetActiveFellows().Where(fellow => fellow != null && !fellow.isDead).ToList();
        for (int index = 0; index < SlotCount; index++)
        {
            var fellow = index < fellows.Count ? fellows[index] : null;
            _nameTexts[index].transform.parent.gameObject.SetActive(fellow != null);
            if (fellow == null) continue;
            var face = _portraits[index];
            face.sprite = fellow.portrait != null ? fellow.portrait : fellow.fellowSprite;
            face.enabled = face.sprite != null;
            var role = (StackType)fellow.role;
            _badges[index].sprite = StackCardArt.Badge(role);
            float life = Mathf.Clamp01(fellow.CurrentHp / (float)(fellow.maxHp > 0 ? fellow.maxHp : 100));
            _bars[index].rectTransform.anchorMax = new Vector2(life, 1);
            _bars[index].color = life < .3f ? new Color(1, .31f, .19f) : BattleHudTheme.Teal;
            _healthTexts[index].color = fellow.shield > 0 ? BattleHudLayout.RoleColor(StackType.Tank) : BattleHudTheme.Text;
            string key = !string.IsNullOrEmpty(fellow.displayName) ? fellow.displayName : fellow.id;
            if (string.IsNullOrEmpty(key)) _nameTexts[index].text = string.Empty;
            else Loc.Set(_nameTexts[index], key);
            _healthTexts[index].text = $"{fellow.CurrentHp}/{(fellow.maxHp > 0 ? fellow.maxHp : 100)}" +
                                       (fellow.shield > 0 ? $" (+{fellow.shield})" : string.Empty);
        }
    }

    private static TMP_Text[] CopySlots(TMP_Text[] source)
    {
        var result = new TMP_Text[SlotCount];
        if (source != null) System.Array.Copy(source, result, Mathf.Min(source.Length, SlotCount));
        return result;
    }
}
