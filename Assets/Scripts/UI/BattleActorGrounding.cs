using UnityEngine;

/// <summary>중립 포즈에서 한 번 잰 발 위치를 유지해 공격과 날갯짓의 상하 운동을 보존한다.</summary>
public sealed class BattleActorGrounding : MonoBehaviour
{
    private SpriteRenderer _actor;
    private SpriteRenderer _shadow;
    private float _shadowAlpha;
    private static Sprite _ellipse;
    private static Texture2D _texture;

    public float OriginHeight { get; private set; }
    public float SilhouetteCenter { get; private set; }
    public float SilhouetteWidth { get; private set; }

    public void Bind(SpriteRenderer actor, string actorId)
    {
        _actor = actor;
        Sprite frame = actor.sprite;
        float size = Mathf.Abs(transform.localScale.y);
        // 일반 시트는 알파 경계에서 잘라낸 스프라이트다. 보스와 까마귀는 투명 패딩을 포함한다.
        float bottom = frame != null ? -frame.pivot.y / frame.pixelsPerUnit : -0.95f;
        float width = frame != null ? frame.rect.width / frame.pixelsPerUnit : 1.5f;
        float center = frame != null ? (frame.rect.width * 0.5f - frame.pivot.x) / frame.pixelsPerUnit : 0f;
        float hover = 0f;
        bool reaper = actorId == "enemy_reaper_boss";
        bool crow = actorId == "enemy_crow_01";
        if (actorId == "ally_caster_01" && frame != null && Mathf.Approximately(frame.rect.height, 414))
            bottom += 2f / frame.pixelsPerUnit;
        if (reaper || crow)
        {
            // 첫 대기 셀에서 실제 불투명 행/열까지의 픽셀 여백.
            if (frame != null && Mathf.Approximately(frame.rect.width, 384) &&
                Mathf.Approximately(frame.rect.height, reaper ? 512 : 384))
            {
                bottom += (reaper ? 53f : 86f) / frame.pixelsPerUnit;
                width -= (reaper ? 92f : 108f) / frame.pixelsPerUnit;
            }
            hover = reaper ? 0.13f : 0.52f;
        }
        OriginHeight = hover - bottom * size;
        SilhouetteCenter = center * transform.localScale.x;
        SilhouetteWidth = width * Mathf.Abs(transform.localScale.x);

        // 중립 실루엣의 하단 15%에서 측정한 받침 중심/폭. 무기 끝은 제외한다.
        Vector2 footprint = actorId switch
        {
            "ally_caster_01"   => new Vector2(-0.08f, 0.76f),
            "ally_offender_01" => new Vector2(-0.11f, 0.90f),
            "ally_priest_01"   => new Vector2(-0.04f, 0.57f),
            "ally_defender_01" => new Vector2( 0.12f, 1.15f),
            "ally_attacker_01" => new Vector2(-0.16f, 1.22f),
            "enemy_goblin_01"  => new Vector2( 0.13f, 0.87f),
            "enemy_raider_01"  => new Vector2( 0.21f, 1.17f),
            "enemy_reaper_boss"=> new Vector2( 0.01f, 0.84f),
            "enemy_crow_01"    => new Vector2( 0.24f, 0.80f),
            _ => new Vector2(center, width * 0.65f)
        };

        var shadow = new GameObject("ContactShadow");
        shadow.layer = gameObject.layer;
        shadow.transform.SetParent(transform, false);
        shadow.transform.localPosition = new Vector3(footprint.x, bottom - hover / Mathf.Max(size, 0.001f), 0);
        shadow.transform.localScale = new Vector3(footprint.y + 0.38f, crow ? 0.25f : 0.30f, 1);
        _shadow = shadow.AddComponent<SpriteRenderer>();
        _shadow.sprite = ShadowSprite();
        _shadow.sharedMaterial = actor.sharedMaterial;
        _shadow.sortingLayerID = actor.sortingLayerID;
        _shadow.sortingOrder = -20;
        _shadowAlpha = crow ? 0.46f : reaper ? 0.63f : 0.80f;
        LateUpdate();
    }

    public float ClampGhostX(float requestedX)
    {
        if (!BattleBackground.TryGetStage(Camera.main, out var center, out float width)) return requestedX;
        float parentScale = transform.parent != null ? Mathf.Abs(transform.parent.lossyScale.x) : 1f;
        float centerOffset = SilhouetteCenter * parentScale;
        float travel = Mathf.Max(0f, (width - SilhouetteWidth * parentScale) * 0.5f - 0.08f);
        return Mathf.Clamp(requestedX + centerOffset, center.x - travel, center.x + travel) - centerOffset;
    }

    private void LateUpdate()
    {
        if (_shadow == null || _actor == null) return;
        _shadow.enabled = _actor.enabled;
        _shadow.color = new Color(0.055f, 0.047f, 0.062f, _shadowAlpha * _actor.color.a);
    }

    private static Sprite ShadowSprite()
    {
        if (_ellipse != null) return _ellipse;
        const int n = 48;
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = 2f * (x + 0.5f) / n - 1f;
            float dy = 2f * (y + 0.5f) / n - 1f;
            float alpha = Mathf.Pow(Mathf.Max(0f, 1f - dx * dx - dy * dy), 1.4f);
            pixels[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * alpha));
        }
        _texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            name = "Battle contact shadow", wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave
        };
        _texture.SetPixels32(pixels);
        _texture.Apply(false, true);
        _ellipse = Sprite.Create(_texture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n, 0, SpriteMeshType.FullRect);
        _ellipse.hideFlags = HideFlags.DontSave;
        return _ellipse;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetShadow()
    {
        ReleaseShadow();
        Application.quitting -= ReleaseShadow;
        Application.quitting += ReleaseShadow;
    }

    private static void ReleaseShadow()
    {
        if (_ellipse != null) Object.Destroy(_ellipse);
        if (_texture != null) Object.Destroy(_texture);
        _ellipse = null;
        _texture = null;
    }
}
