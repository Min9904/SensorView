using System;
using SensorView.Topo;
using UnityEngine;

namespace SensorView;

/// <summary>
/// A topographic look on the terrain in the world (user 2026-12-23): its colours by height and depth, its tinted light and shade and its line colours, a vertex or a face at a time (TopoPaint is the same for a
/// picture). Light, cast shadows, how far heights are exaggerated and where the contours run stay Sensor View's. The rules for tints and lines are the R.A.T.S. Topographic Map's (MIT, see TopoPaint.cs).
/// Any thread, once made. No game types.
/// </summary>
internal sealed class TopoShade
{
    private const int Deepest = 9000;
    private readonly Theme _t;
    private readonly Color[] _land, _sea, _zones;
    private readonly Color _flat, _shadow, _high, _line, _lineHigh, _seaLine, _coast, _under;
    private readonly bool _shadows, _highs, _usual;
    private readonly float _cover, _shallow, _safe, _deep;

    internal TopoShade(Theme t, float strength, float safety)
    {
        _t = t;
        _under = t.Dark ? new Color(34f / 255f, 40f / 255f, 47f / 255f) : new Color(0.78f, 0.82f, 0.85f);
        _cover = Mathf.Clamp01(t.Opacity * strength);
        _land = t.LandFlat != null ? null : Table(new Palette(Palette.DefaultLimits, t));
        _sea = t.IsChart ? null : Table(new Palette(Palette.DefaultDepthLimits, t, sea: true));
        _zones = t.IsChart ? Array.ConvertAll(t.Zones, Of) : null;
        _usual = t.Legacy || t.LandLine == null;
        _flat = Of(t.LandFlat); _shadow = Of(t.ShadowTint); _high = Of(t.HighlightTint); _lineHigh = Of(t.LandLineHigh); _coast = Of(t.Coast);
        _line = _usual ? t.Dark ? Of(new[] { 178, 168, 148 }) : Of(new[] { 72, 46, 26 }) : Of(t.LandLine);
        _seaLine = t.SeaLine != null ? Of(t.SeaLine) : t.Dark ? new Color(0.47f, 0.67f, 0.8f) : new Color(0.11f, 0.19f, 0.32f);
        _shadows = !t.Legacy && t.ShadowTint != null;
        _highs = !t.Legacy && t.HighlightTint != null;
        _safe = Mathf.Max(2f, safety); _shallow = Mathf.Max(2f, _safe / 6f); _deep = _safe * 100f / 30f;
    }

    private static Color Of(int[] c) => c == null ? Color.black : new Color(c[0] / 255f, c[1] / 255f, c[2] / 255f);

    private static Color[] Table(Palette p)
    {
        var t = new Color[Deepest + 1];
        for (int m = 0; m <= Deepest; m++) { p.Colour(m, out float r, out float g, out float b); t[m] = new Color(r / 255f, g / 255f, b / 255f); }
        return t;
    }

    /// <summary>Colour at height (metres, below 0 the sea bed) with the surface normal n (turned up). hill: strength of light and shade, 1 = as the look has it. The rest as TerrainMath.Colour's.</summary>
    internal Color At(float metres, Vector3 n, bool stepped, float hill, float relief, Vector3 sun, float shadow, Color background)
    {
        bool dry = metres > 0f;
        float m = Mathf.Abs(metres);
        Color c;
        if (!dry && _zones != null) c = _zones[m < _shallow ? 0 : m < _safe ? 1 : m < _deep ? 2 : 3];
        else if (dry && _land == null) c = _flat;
        else c = (dry ? _land : _sea)[Mathf.Clamp((int)(stepped ? TerrainMath.BandMiddle(dry ? Palette.DefaultLimits : Palette.DefaultDepthLimits, m) : m), 0, Deepest)];

        float amount = dry ? Mathf.Min(1.3f, (_t.Legacy ? 0.6f : _t.Shade) * hill) : _t.IsChart ? 0f : Mathf.Min(1.2f, (_t.Legacy ? 0.3f : _t.SeaShade) * hill);
        Vector3 ne = new Vector3(n.x * relief, n.y, n.z * relief).normalized;
        float s = 1f + (Mathf.Max(0f, Vector3.Dot(ne, sun)) / Mathf.Max(0.05f, sun.y) - 1f) * amount;
        if (shadow > 0f && (dry || !_t.IsChart)) s *= Mathf.Lerp(1f, dry ? 0.5f : 0.7f, shadow);
        s = Mathf.Clamp(s, 0.12f, 1.7f);
        // (no brighter than the colour can go: this light stands lower than the looks' own, and a bright look turned neon)
        if (s > 1f) s = Mathf.Max(1f, Mathf.Min(s, 1f / Mathf.Max(0.01f, Mathf.Max(c.r, Mathf.Max(c.g, c.b)))));
        c.r *= s; c.g *= s; c.b *= s;
        if (s < 1f && _shadows && amount > 0f) c = Color.Lerp(c, _shadow, (1f - s) * (dry ? _t.ShadowAmt : _t.ShadowAmt * 0.6f));
        else if (s > 1f && _highs && dry) c = Color.Lerp(c, _high, (s - 1f) * _t.HighlightAmt * 3f);
        c = Color.Lerp(_under, c, !dry && _t.IsChart ? 1f : _cover);
        if (!dry && _t.Dark) c = Color.Lerp(c, background, Mathf.Clamp01((m - 2500f) / 3500f));   // (into the background with depth; a bright look has a bright deep sea)
        c.r = Mathf.Clamp01(c.r); c.g = Mathf.Clamp01(c.g); c.b = Mathf.Clamp01(c.b); c.a = 1f;
        return c;
    }

    /// <summary>The colour of the contour line at this height (metres, 0 the coast, below it the sea bed); nothing in its alpha: the look has none there.</summary>
    internal Color Line(float metres, bool bold)
    {
        Color c;
        if (metres < 0f)
        {
            c = _seaLine;
            c.a = _t.Legacy || _t.SeaLine == null ? bold ? 0.45f : 0.25f : Mathf.Clamp01(_t.SeaLineAmt * (bold ? 1.4f : 0.9f));
            return c;
        }
        if (metres < 0.01f && _t.Coast != null) { c = _coast; c.a = _t.CoastAmt; return c; }
        c = _line;
        c.a = _usual ? _t.Dark ? bold ? 0.6f : 0.3f : bold ? 0.8f : 0.45f : bold ? _t.LandMajor : _t.LandMinor;
        if (_t.LandLineHigh != null)
        {
            float up = Mathf.Clamp01(metres / _t.LandLineSpan), a = c.a * (_t.LandLineLowAmt + (1f - _t.LandLineLowAmt) * up);
            c = Color.Lerp(c, _lineHigh, up);
            c.a = a;
        }
        return c;
    }
}
