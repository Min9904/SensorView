using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The small symbols of the label styles (user 2026-12-23). Each is one character (LabelSymbolsData.cs) that can stand anywhere in a text TextGL draws or
/// measures: 16 x 13 pixels plus a gap, in the text's colour, with its shadow. The outlines are filled in once, smoothed, into one texture that is drawn
/// pixel for pixel.
/// </summary>
internal static partial class LabelSymbols
{
    internal const int Width = 16, Height = 13;
    /// <summary>How far a symbol moves the pen.</summary>
    internal const float Advance = Width + 1f;
    /// <summary>As wide as a symbol, nothing drawn: lines a row up with the text after one.</summary>
    internal const char Blank = '\uE1FF';
    private const int Smooth = 6;          // samples a pixel across and down
    private static Texture2D _texture;

    internal static bool Is(char c) => c == Blank || Drawn(c);
    private static bool Drawn(char c) => c >= Speed && c < Speed + Total;

    internal static bool In(string text)
    {
        foreach (char c in text) if (Drawn(c)) return true;
        return false;
    }

    internal static Rect Cell(char c) => new Rect((c - Speed) / (float)Total, 0f, 1f / Total, 1f);

    // ---- symbols of addons (API 11, to-do 146: "symbols come from the addon, not from core") ----

    private static readonly List<float[]> _added = new List<float[]>();
    private static readonly Dictionary<string, char> _byOutline = new Dictionary<string, char>();
    private const int Most = 64;                       // (up to Blank there is room for more)
    private static int Total => Count + _added.Count;

    /// <summary>The character of an addon's symbol, by its outline (written like Data); '\0': the outline cannot be read, or there are too many.</summary>
    internal static char Own(string outline)
    {
        if (string.IsNullOrEmpty(outline)) return '\0';
        if (_byOutline.TryGetValue(outline, out char c)) return c;
        c = '\0';
        if (_added.Count < Most)
            try
            {
                float[] cover = Coverage(outline);
                c = (char)(Speed + Total);
                _added.Add(cover);
                if (_texture != null) UnityEngine.Object.Destroy(_texture);   // (the strip is laid anew, one longer)
                _texture = null;
            }
            catch (Exception e) { Plugin.Log.LogWarning($"A label symbol from an addon cannot be read ({e.Message}): {outline}"); }
        return _byOutline[outline] = c;
    }

    /// <summary>All symbols side by side; only the alpha counts (the font shader takes the colour from the vertices).</summary>
    internal static Texture2D Texture
    {
        get
        {
            if (_texture != null) return _texture;
            int total = Total;
            var px = new Color32[Width * total * Height];
            for (int i = 0; i < total; i++)
            {
                float[] a = i < Count ? Coverage(Data[i]) : _added[i - Count];
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                        px[(Height - 1 - y) * Width * total + i * Width + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a[y * Width + x] * 255f));
            }
            _texture = new Texture2D(Width * total, Height, TextureFormat.RGBA32, false)
                { name = "Sensor View label symbols", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            _texture.SetPixels32(px);
            _texture.Apply(false, false);
            return _texture;
        }
    }

    private sealed class Shape
    {
        internal float Half;                // half the line's width; 0: filled
        internal readonly List<float[]> Parts = new List<float[]>();   // x y x y ...
    }

    /// <summary>How much of each pixel a symbol covers, row by row from the top (0 to 1). No game types: the offline test draws with it too.</summary>
    internal static float[] Coverage(string data)
    {
        var shapes = new List<Shape>();
        foreach (string s in data.Split(';'))
        {
            int colon = s.IndexOf(':');
            var shape = new Shape { Half = s[0] == 'S' ? float.Parse(s.Substring(1, colon - 1), CultureInfo.InvariantCulture) * 0.5f : 0f };
            foreach (string part in s.Substring(colon + 1).Split('/'))
                shape.Parts.Add(Array.ConvertAll(part.Split(' '), v => float.Parse(v, CultureInfo.InvariantCulture)));
            shapes.Add(shape);
        }
        var cover = new float[Width * Height];
        for (int i = 0; i < Width * Smooth * Height * Smooth; i++)
        {
            int sx = i % (Width * Smooth), sy = i / (Width * Smooth);
            float x = (sx + 0.5f) / Smooth, y = (sy + 0.5f) / Smooth;
            foreach (Shape s in shapes)
                if (s.Half > 0f ? Near(s, x, y) : Inside(s, x, y)) { cover[sy / Smooth * Width + sx / Smooth] += 1f / (Smooth * Smooth); break; }
        }
        return cover;
    }

    private static bool Near(Shape s, float x, float y)
    {
        float most = s.Half * s.Half;
        foreach (float[] p in s.Parts)
            for (int i = 0; i + 3 < p.Length; i += 2)
            {
                float dx = p[i + 2] - p[i], dy = p[i + 3] - p[i + 1], l = dx * dx + dy * dy;
                float t = l > 0f ? Math.Max(0f, Math.Min(1f, ((x - p[i]) * dx + (y - p[i + 1]) * dy) / l)) : 0f;
                float ex = x - p[i] - dx * t, ey = y - p[i + 1] - dy * t;
                if (ex * ex + ey * ey <= most) return true;
            }
        return false;
    }

    private static bool Inside(Shape s, float x, float y)
    {
        int turns = 0;
        foreach (float[] p in s.Parts)
        {
            int n = p.Length / 2;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float ay = p[i * 2 + 1], by = p[j * 2 + 1];
                if (ay <= y == by <= y) continue;
                float at = p[i * 2] + (y - ay) / (by - ay) * (p[j * 2] - p[i * 2]);
                if (at > x) turns += by > ay ? 1 : -1;
            }
        }
        return turns != 0;
    }
}
