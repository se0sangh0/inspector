using UnityEngine;
using System.Collections.Generic;

public class AudioManager : Singleton<AudioManager>
{
    private const string KEY_BGM = "audio_bgm_volume";
    private const string KEY_SFX = "audio_sfx_volume";
    private const string RES_PATH = "Audio/SoundDatabase";

    [Header("AudioSource (씬 인스펙터에서 자식 AudioSource 연결)")]
    [SerializeField] private AudioSource bgmSource;
    [SerializeField] private AudioSource sfxSource;

    [Header("사운드 데이터 (비워두면 Resources/Audio/SoundDatabase 자동 로드)")]
    [SerializeField] private SoundDatabase database;

    public float BgmVolume { get; private set; } = 1f;
    public float SfxVolume { get; private set; } = 1f;

    private AudioClip _pendingBgm;
    private bool _pendingLoop;
    private float _musicLevel;
    private float _targetMusicLevel;
    private float _speechDuck;
    private AudioSource _ambience;
    private AudioClip _wantedAmbience;
    private float _ambienceFade;
    private AudioSource _clippedSfx;
    private double _clipEnd;
    private float _clipEnvelope;
    private float _clipTrim;
    private readonly Dictionary<SfxId, double> _lastImpact = new();

    protected override void Awake()
    {
        base.Awake();
        if (Instance != this) return;
        BgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_BGM, 1f));
        SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_SFX, 1f));
        if (database == null) database = Resources.Load<SoundDatabase>(RES_PATH);
        ApplyVolumes();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool speech = NarrationPlayer.IsAudible;
        // Fade down in 0.12 seconds and recover gradually across pauses in narration.
        _speechDuck = Mathf.MoveTowards(_speechDuck, speech ? 1f : 0f, dt / (speech ? 0.12f : 0.55f));
        if (_pendingBgm != null)
        {
            _musicLevel = Mathf.MoveTowards(_musicLevel, 0f, dt / 0.20f);
            if (_musicLevel <= 0f || !bgmSource.isPlaying) StartPendingMusic();
        }
        else
            _musicLevel = Mathf.MoveTowards(_musicLevel, _targetMusicLevel, dt / 0.55f);

        UpdateAmbience(dt);

        if (_clipEnd > 0)
        {
            float remaining = (float)(_clipEnd - Time.unscaledTimeAsDouble);
            _clipEnvelope = Mathf.Clamp01(remaining / 0.15f);
            if (remaining <= 0f || !_clippedSfx.isPlaying)
            {
                _clippedSfx.Stop();
                _clipEnd = 0;
            }
        }
        ApplyVolumes();
    }

    // Room tone is independent of the score; the boss entrance sting still plays only once.
    private void UpdateAmbience(float dt)
    {
        if (_ambience == null)
        {
            if (_wantedAmbience == null || bgmSource == null) return;
            _ambience = gameObject.AddComponent<AudioSource>();
            _ambience.playOnAwake = false;
            _ambience.loop = true;
            _ambience.volume = 0f;
            _ambience.outputAudioMixerGroup = bgmSource.outputAudioMixerGroup;
        }
        if (_ambience.clip != _wantedAmbience)
        {
            _ambienceFade = Mathf.MoveTowards(_ambienceFade, 0f, dt / 0.45f);
            if (_ambienceFade > 0f) return;
            _ambience.Stop();
            _ambience.clip = _wantedAmbience;
            if (_wantedAmbience != null) _ambience.Play();
        }
        else if (_wantedAmbience != null)
            _ambienceFade = Mathf.MoveTowards(_ambienceFade, 1f, dt / 1.2f);
    }

    private void ApplyVolumes()
    {
        if (bgmSource != null)
            bgmSource.volume = BgmVolume * _musicLevel * Mathf.Lerp(1f, 0.29f, _speechDuck);
        if (_ambience != null)
        {
            _ambience.mute = bgmSource.mute;
            _ambience.volume = BgmVolume * 0.47f * _ambienceFade * Mathf.Lerp(1f, 0.22f, _speechDuck);
        }
        float effects = SfxVolume * Mathf.Lerp(1f, 0.66f, _speechDuck);
        if (sfxSource != null) sfxSource.volume = effects;
        if (_clippedSfx != null) _clippedSfx.volume = effects * _clipTrim * _clipEnvelope;
    }

    public void SetBgmVolume(float v)
    {
        BgmVolume = Mathf.Clamp01(v);
        ApplyVolumes();
        PlayerPrefs.SetFloat(KEY_BGM, BgmVolume);
    }

    public void SetSfxVolume(float v)
    {
        SfxVolume = Mathf.Clamp01(v);
        ApplyVolumes();
        PlayerPrefs.SetFloat(KEY_SFX, SfxVolume);
    }

    private void QueueMusic(AudioClip clip, bool loop, float level)
    {
        if (bgmSource == null || clip == null) return;
        _targetMusicLevel = level;
        // Several rooms share one soundtrack. Keep its playhead when changing rooms.
        if (bgmSource.clip == clip && bgmSource.isPlaying)
        {
            bgmSource.loop = loop;
            _pendingBgm = null;
            return;
        }
        _pendingBgm = clip;
        _pendingLoop = loop;
        if (!bgmSource.isPlaying) StartPendingMusic();
    }

    private void StartPendingMusic()
    {
        _musicLevel = 0f;
        bgmSource.volume = 0f;
        bgmSource.clip = _pendingBgm;
        bgmSource.loop = _pendingLoop;
        _pendingBgm = null;
        bgmSource.Play();
    }

    public void PlayBgm(AudioClip clip, bool loop = true)
    {
        if (clip == null) return;
        _wantedAmbience = null;
        QueueMusic(clip, loop, 0.42f);
    }

    public void PlayBgmById(BgmId id, bool loop = true)
    {
        if (id == BgmId.None) { StopBgm(); return; }
        if (database == null) return;
        float level = id switch
        {
            BgmId.Boss => 0.78f, // The existing boss cue is a short, quieter sting.
            BgmId.Battle => 0.50f,
            BgmId.NodeMap or BgmId.Rest or BgmId.Mercenary => 0.34f,
            _ => 0.42f
        };
        _wantedAmbience = database.GetAmbience(id);
        QueueMusic(database.GetBgm(id), loop, level);
    }

    public void StopBgm()
    {
        _pendingBgm = null;
        _musicLevel = _targetMusicLevel = 0f;
        _wantedAmbience = null;
        _ambienceFade = 0f;
        if (_ambience != null) { _ambience.Stop(); _ambience.clip = null; }
        if (bgmSource != null) bgmSource.Stop();
    }

    public void PlaySfx(AudioClip clip)
    {
        if (sfxSource != null && clip != null && SfxVolume > 0f) sfxSource.PlayOneShot(clip);
    }

    // Relative to the effects slider. Full-scale impact samples need room for the hit reaction.
    private static float Trim(SfxId id) => id switch
    {
        SfxId.HurtEnemy or SfxId.HurtAlly => 0.28f,
        SfxId.SkillFireball or SfxId.SkillAxeThrow or SfxId.SkillStrike => 0.54f,
        SfxId.AttackSword or SfxId.AttackMelee or SfxId.EnemySkill => 0.48f,
        SfxId.ButtonClick or SfxId.CardSelect or SfxId.Cancel => 0.62f,
        SfxId.CardDraw or SfxId.CardPlay => 0.57f,
        SfxId.Heal or SfxId.NodeEnter => 1f,
        _ => 0.78f
    };

    public void PlaySfxById(SfxId id)
    {
        if (sfxSource == null || database == null || SfxVolume <= 0f) return;
        var clip = database.GetSfx(id);
        if (clip == null) return;
        // AOE damage and simultaneous card commit dispatch once per target/card.
        // Collapse those bursts while preserving successive player clicks.
        if (id is SfxId.HurtAlly or SfxId.HurtEnemy or SfxId.AttackSword or SfxId.CardPlay)
        {
            double now = Time.unscaledTimeAsDouble;
            if (_lastImpact.TryGetValue(id, out double last) && now - last < 0.06) return;
            _lastImpact[id] = now;
        }
        sfxSource.PlayOneShot(clip, Trim(id));
    }

    public void PlaySfxByIdClipped(SfxId id, float maxSeconds)
    {
        if (sfxSource == null || database == null || SfxVolume <= 0f || maxSeconds <= 0f) return;
        var clip = database.GetSfx(id);
        if (clip == null) return;
        if (_clippedSfx == null)
        {
            _clippedSfx = gameObject.AddComponent<AudioSource>();
            _clippedSfx.playOnAwake = false;
            _clippedSfx.loop = false;
            _clippedSfx.outputAudioMixerGroup = sfxSource.outputAudioMixerGroup;
        }
        _clippedSfx.Stop();
        _clippedSfx.mute = sfxSource.mute;
        _clippedSfx.clip = clip;
        _clipTrim = Trim(id);
        _clipEnvelope = 1f;
        _clipEnd = Time.unscaledTimeAsDouble + Mathf.Min(maxSeconds, clip.length);
        ApplyVolumes();
        _clippedSfx.Play();
    }
}
