using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The small symbols of the label styles (user 2026-12-23). Each is one character (LabelSymbolsData.cs) that can stand anywhere in a text TextGL draws or
/// measures: 16 x 13 pixels plus a gap at the standard text size, in the text's colour, with its shadow. The outlines are filled in once for each text size used, smoothed,
/// into one texture that is drawn pixel for pixel.
/// </summary>
internal static partial class LabelSymbols
{
    internal const int Width = 16, Height = 13;
    /// <summary>How far a symbol moves the pen.</summary>
    internal static float Advance(int size) => WidthAt(size) + 1f;
    /// <summary>A symbol is as high as the text size, and so wide.</summary>
    internal static int WidthAt(int size) => Mathf.RoundToInt(Width * size / (float)Height);
    /// <summary>As wide as a symbol, nothing drawn: lines a row up with the text after one.</summary>
    internal const char Blank = '\uE1FF';
    private const int Smooth = 6;          // samples a pixel across and down
    private static readonly Dictionary<int, Texture2D> _textures = new Dictionary<int, Texture2D>();   // by text size

    internal static bool Is(char c) => c == Blank || Drawn(c);
    private static bool Drawn(char c) => c >= Speed && c < Speed + Total;

    internal static bool In(string text)
    {
        foreach (char c in text) if (Drawn(c)) return true;
        return false;
    }

    internal static Rect Cell(char c) => new Rect((c - Speed) / (float)Total, 0f, 1f / Total, 1f);

    // ---- symbols of addons (API 11, to-do 146: "symbols come from the addon, not from core") ----

    private static readonly List<string> _added = new List<string>();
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
                Coverage(outline);   // (throws when it cannot be read)
                c = (char)(Speed + Total);
                _added.Add(outline);
                foreach (Texture2D t in _textures.Values) if (t != null) UnityEngine.Object.Destroy(t);   // (the strips are laid anew, one longer)
                _textures.Clear();
            }
            catch (Exception e) { Plugin.Log.LogWarning($"A label symbol from an addon cannot be read ({e.Message}): {outline}"); }
        return _byOutline[outline] = c;
    }

    /// <summary>All symbols side by side; only the alpha counts (the font shader takes the colour from the vertices).</summary>
    internal static Texture2D Texture(int size)
    {
        if (_textures.TryGetValue(size, out Texture2D tex) && tex != null) return tex;
        int total = Total, w = WidthAt(size), h = size;
        var px = new Color32[w * total * h];
        for (int i = 0; i < total; i++)
        {
            float[] a = Coverage(i < Count ? Data[i] : _added[i - Count], w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[(h - 1 - y) * w * total + i * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a[y * w + x] * 255f));
        }
        tex = new Texture2D(w * total, h, TextureFormat.RGBA32, false)
            { name = "Sensor View label symbols " + size, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        tex.SetPixels32(px);
        tex.Apply(false, false);
        return _textures[size] = tex;
    }

    private sealed class Shape
    {
        internal float Half;                // half the line's width; 0: filled
        internal readonly List<float[]> Parts = new List<float[]>();   // x y x y ...
    }

    /// <summary>How much of each pixel a symbol covers, row by row from the top (0 to 1). No game types: the offline test draws with it too.</summary>
    internal static float[] Coverage(string data, int w = Width, int h = Height)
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
        var cover = new float[w * h];
        for (int i = 0; i < w * Smooth * h * Smooth; i++)
        {
            int sx = i % (w * Smooth), sy = i / (w * Smooth);
            float x = (sx + 0.5f) / Smooth * (Width / (float)w), y = (sy + 0.5f) / Smooth * (Height / (float)h);
            foreach (Shape s in shapes)
                if (s.Half > 0f ? Near(s, x, y) : Inside(s, x, y)) { cover[sy / Smooth * w + sx / Smooth] += 1f / (Smooth * Smooth); break; }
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
