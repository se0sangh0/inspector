using UnityEngine;

internal enum SkillGlyph
{
    None, ArcaneWard, IceStorm, RisingCut, Crescent, ShieldWave, ShieldImpact,
    WarCry, CounterFlow, Consecration, Judgment, PoisonDart, ThrownAxe
}

// Point-filtered world sprites, drawn once per skill. Casts share the atlas and use the
// same scaled-time SpriteRenderer player as the imported effects.
internal static class ProceduralSkillFrames
{
    private const int Size = 48;
    private const int Frames = 12;

    internal static Sprite[] Create(SkillGlyph glyph)
    {
        var atlas = new Texture2D(Size * Frames, Size, TextureFormat.RGBA32, false)
        {
            name = "SkillFX_" + glyph,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };
        var frame = new Frame();
        for (int i = 0; i < Frames; i++)
        {
            frame.Draw(glyph, i / (Frames - 1f));
            atlas.SetPixels32(i * Size, 0, Size, Size, frame.Pixels);
        }
        atlas.Apply(false, true);

        var sprites = new Sprite[Frames];
        for (int i = 0; i < Frames; i++)
        {
            sprites[i] = Sprite.Create(atlas, new Rect(i * Size, 0, Size, Size),
                new Vector2(0.5f, 0.5f), Size, 0, SpriteMeshType.FullRect);
            sprites[i].hideFlags = HideFlags.DontSave;
        }
        return sprites;
    }

    private sealed class Frame
    {
        internal readonly Color32[] Pixels = new Color32[Size * Size];
        private Color32 _ink;
        private Color32 _light;

        internal void Draw(SkillGlyph glyph, float t)
        {
            System.Array.Clear(Pixels, 0, Pixels.Length);
            bool weapon = glyph == SkillGlyph.PoisonDart || glyph == SkillGlyph.ThrownAxe;
            float fade = weapon ? 1f : 1f - Mathf.SmoothStep(0f, 0.9f, Mathf.InverseLerp(0.70f, 1f, t));
            byte alpha = (byte)Mathf.RoundToInt(255 * fade);
            _light = new Color32(253, 251, 229, alpha);
            switch (glyph)
            {
                case SkillGlyph.ArcaneWard:
                    _ink = new Color32(125, 130, 250, alpha);
                    float ward = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(t * 2.4f));
                    Shield(24, 24, 14 * ward, 18 * ward);
                    Arc(24, 22, 18 * ward, 6, 15 + t * 160, 145 + t * 160);
                    Diamond(24, 24, 2 + 2 * t);
                    break;
                case SkillGlyph.IceStorm:
                    _ink = new Color32(82, 201, 240, alpha);
                    for (int k = 0; k < 7; k++)
                    {
                        float fall = Mathf.Repeat(t * 1.3f + k * 0.19f, 1);
                        float x = 8 + k * 5 - fall * 4;
                        float y = 42 - fall * 34;
                        Line(x + 2, y + 6, x, y);
                        Line(x, y, x - 1, y + 3, true);
                    }
                    if (t > 0.6f) Arc(24, 8, 16 * t, 3, 0, 180);
                    break;
                case SkillGlyph.RisingCut:
                    _ink = new Color32(94, 208, 195, alpha);
                    float rising = Mathf.Clamp01(t * 1.5f);
                    Line(7 + t * 5, 5 + t * 8, 12 + 28 * rising, 10 + 32 * rising);
                    Line(8 + t * 8, 7 + t * 10, 12 + 25 * rising, 10 + 29 * rising, true);
                    if (t > 0.34f) Line(24, 22 + 5 * t, 22, 25 + 10 * t);
                    break;
                case SkillGlyph.Crescent:
                    _ink = new Color32(178, 151, 238, alpha);
                    float moon = 75 + 215 * Mathf.Clamp01(t * 1.5f);
                    Arc(22, 22, 16, 17, 30 + t * 70, moon);
                    Arc(24, 24, 12, 13, 55 + t * 65, moon - 8, true);
                    break;
                case SkillGlyph.ShieldWave:
                    _ink = new Color32(96, 183, 210, alpha);
                    Shield(22, 24, 9 + 4 * t, 13 + 3 * t);
                    for (int n = 0; n < 2; n++)
                    {
                        float edge = 24 + t * 9 + n * 4;
                        Line(edge, 15, edge + 4, 24);
                        Line(edge + 4, 24, edge, 33);
                    }
                    break;
                case SkillGlyph.ShieldImpact:
                    _ink = new Color32(238, 167, 68, alpha);
                    float bash = 13 + 12 * Mathf.Sin(Mathf.PI * t);
                    Shield(bash, 24, 7, 11);
                    Line(bash + 10, 26, bash + 12 + 5 * t, 30 + 5 * t);
                    Line(bash + 11, 24, bash + 16 + 5 * t, 24, true);
                    Line(bash + 10, 22, bash + 12 + 5 * t, 18 - 4 * t);
                    break;
                case SkillGlyph.WarCry:
                    _ink = new Color32(236, 101, 80, alpha);
                    for (int n = 0; n < 3; n++)
                    {
                        float radius = 5 + 13 * Mathf.Repeat(t + n / 3f, 1);
                        Arc(24, 24, radius, radius * 0.8f, -55, 55);
                        Arc(24, 24, radius, radius * 0.8f, 125, 235);
                    }
                    break;
                case SkillGlyph.CounterFlow:
                    _ink = new Color32(80, 169, 216, alpha);
                    float turn = 215 * t;
                    for (int n = 0; n < 2; n++)
                    {
                        float end = turn + n * 180;
                        Arc(24, 24, 16, 11, end - 105, end);
                        Vector2 tip = Ellipse(24, 24, 16, 11, end);
                        Vector2 barb = Ellipse(24, 24, 10, 7, end - 24);
                        Line(tip.x, tip.y, barb.x, barb.y, true);
                    }
                    break;
                case SkillGlyph.Consecration:
                    _ink = new Color32(195, 208, 117, alpha);
                    Arc(24, 10 + 2 * t, 9 + 8 * t, 3.5f, 0, 360);
                    for (int n = 0; n < 3; n++)
                    {
                        float y = 16 + 21 * Mathf.Repeat(t + n * 0.25f, 1);
                        float x = 14 + n * 10;
                        Line(x, y - 3, x, y + 3, true);
                        Line(x - 2, y, x + 2, y, true);
                    }
                    break;
                case SkillGlyph.PoisonDart:
                    _ink = new Color32(135, 207, 78, alpha);
                    Line(9, 24, 37, 24, true);
                    Line(35, 24, 30, 28);
                    Line(35, 24, 30, 20);
                    Line(11, 24, 7, 27);
                    Line(11, 24, 7, 21);
                    Diamond(8 - 4 * t, 24, 2);
                    Line(12 + t * 17, 25, 14 + t * 17, 25, true);
                    break;
                case SkillGlyph.ThrownAxe:
                    _ink = new Color32(185, 157, 122, alpha);
                    float rotation = 60 + 480 * t;
                    Vector2 heel = Ellipse(24, 24, 15, 15, rotation + 180);
                    Vector2 neck = Ellipse(24, 24, 9, 9, rotation);
                    Line(heel.x, heel.y, neck.x, neck.y, true);
                    Vector2 upper = Ellipse(24, 24, 17, 17, rotation + 24);
                    Vector2 lower = Ellipse(24, 24, 17, 17, rotation - 24);
                    Line(neck.x, neck.y, upper.x, upper.y);
                    Line(neck.x, neck.y, lower.x, lower.y);
                    Arc(24, 24, 17, 17, rotation - 24, rotation + 24, true);
                    break;
                case SkillGlyph.Judgment:
                    _ink = new Color32(254, 205, 95, alpha);
                    float reach = Mathf.Lerp(38, 10, Mathf.Clamp01(t * 1.6f));
                    Line(24, 43, 24, reach, true);
                    Line(21, 41, 21, reach + 4);
                    Line(27, 41, 27, reach + 4);
                    Diamond(24, reach, 2 + 3 * t);
                    if (t > 0.55f) Arc(24, 10, 4 + 13 * t, 3, 0, 360);
                    break;
            }
        }

        private void Shield(float x, float y, float w, float h)
        {
            Line(x - w, y + h * 0.65f, x, y + h);
            Line(x, y + h, x + w, y + h * 0.65f);
            Line(x + w, y + h * 0.65f, x + w * 0.7f, y - h * 0.45f);
            Line(x + w * 0.7f, y - h * 0.45f, x, y - h, true);
            Line(x, y - h, x - w * 0.7f, y - h * 0.45f);
            Line(x - w * 0.7f, y - h * 0.45f, x - w, y + h * 0.65f, true);
        }

        private void Diamond(float x, float y, float r)
        {
            Line(x, y + r, x + r, y);
            Line(x + r, y, x, y - r);
            Line(x, y - r, x - r, y, true);
            Line(x - r, y, x, y + r, true);
        }

        private static Vector2 Ellipse(float x, float y, float w, float h, float angle)
        {
            float radians = angle * Mathf.Deg2Rad;
            return new Vector2(x + Mathf.Cos(radians) * w, y + Mathf.Sin(radians) * h);
        }

        private void Arc(float x, float y, float w, float h, float start, float end, bool light = false)
        {
            Vector2 last = Ellipse(x, y, w, h, start);
            int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(end - start) / 12));
            for (int i = 1; i <= steps; i++)
            {
                Vector2 next = Ellipse(x, y, w, h, Mathf.Lerp(start, end, (float)i / steps));
                Line(last.x, last.y, next.x, next.y, light);
                last = next;
            }
        }

        private void Line(float x0, float y0, float x1, float y1, bool light = false)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0))));
            for (int i = 0; i <= steps; i++)
            {
                float p = (float)i / steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, p));
                int y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, p));
                if (x < 1 || x >= Size - 1 || y < 1 || y >= Size - 1) continue;
                int offset = y * Size + x;
                Pixels[offset - Size] = _ink;
                Pixels[offset + 1] = _ink;
                Pixels[offset] = light ? _light : _ink;
            }
        }
    }
}
