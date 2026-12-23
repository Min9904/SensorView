using System.Collections.Generic;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Text and flat boxes drawn with GL into the main camera's own image (from Camera.onPostRender), instead of with OnGUI. The game
/// draws its whole interface (Noesis) with a separate UI camera after the main camera, so everything drawn here ends up under the
/// game's windows and panels instead of on top of them.
/// Coordinates given to Add/Box are pixels of the main camera with the origin at the top left (as OnGUI used), converted here.
/// </summary>
internal static class TextGL
{
    internal const int Size = 13;

    private struct Item
    {
        internal float X, Top;   // GL pixels, origin bottom left; Top = top edge of the text
        internal string Text;
        internal Color Col;
        internal bool Shadow;
    }

    private static readonly List<Item> _items = new List<Item>();
    private static readonly List<(Rect rect, Color col)> _boxes = new List<(Rect, Color)>();
    private static readonly List<(Vector2 a, Vector2 b, Color col)> _lines = new List<(Vector2, Vector2, Color)>();
    private static readonly int GuiZTestMode = Shader.PropertyToID("unity_GUIZTestMode");
    private static Font _font;
    private static bool _fontTried;

    /// <summary>Size of the main camera's image in pixels (what WorldToScreenPoint uses).</summary>
    internal static float Width = 1920f, Height = 1080f;

    /// <summary>For the QA log: text items drawn last frame and the font in use.</summary>
    internal static int LastItems;
    internal static string FontName => _font != null ? _font.name : (_fontTried ? "none" : "not loaded yet");

    internal static void Begin(Camera cam)
    {
        _items.Clear();
        _boxes.Clear();
        _lines.Clear();
        Width = Mathf.Max(1, cam.pixelWidth);
        Height = Mathf.Max(1, cam.pixelHeight);
    }

    /// <summary>Text with its top-left corner at (x, yFromTop), with a dark drop shadow.</summary>
    internal static void Add(float x, float yFromTop, string text, Color col, bool shadow = true)
    {
        if (string.IsNullOrEmpty(text) || col.a <= 0.01f) return;
        text = Units.Convert(text);   // nm / ft / kts -> the shown units (to-do 69; unchanged while imperial)
        _items.Add(new Item { X = Mathf.Round(x), Top = Mathf.Round(Height - yFromTop), Text = text, Col = col, Shadow = shadow });
    }

    /// <summary>A filled box, rect in top-left-origin pixels.</summary>
    internal static void Box(Rect r, Color col)
    {
        _boxes.Add((new Rect(r.x, Height - r.y - r.height, r.width, r.height), col));
    }

    /// <summary>A one-pixel line between two points in top-left-origin pixels (panel icons).</summary>
    internal static void Line(float x1, float y1FromTop, float x2, float y2FromTop, Color col)
    {
        _lines.Add((new Vector2(x1, Height - y1FromTop), new Vector2(x2, Height - y2FromTop), col));
    }

    /// <summary>A heading needle from a point (top-left-origin pixels) out at angle (radians, screen y up), two pixels thick, shadowed.</summary>
    internal static void Needle(float cx, float cyFromTop, float length, float angle, Color col)
    {
        float cy = Height - cyFromTop;
        Vector2 d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 n = new Vector2(-d.y, d.x) * 0.5f;
        for (int pass = 0; pass < 2; pass++)
        {
            Color c = pass == 0 ? new Color(0f, 0f, 0f, col.a * 0.85f) : col;
            Vector2 o = pass == 0 ? new Vector2(1f, -1f) : Vector2.zero;
            Vector2 a = new Vector2(cx, cy) + o, b = a + d * length;
            _lines.Add((a, b, c));
            _lines.Add((a + n, b + n, c));
        }
    }

    /// <summary>
    /// A small ring (centre in top-left-origin pixels) with a pointer sticking out of it at angle (radians, screen y up; NaN = none),
    /// like a magnifier's handle, with a dark shadow.
    /// </summary>
    internal static void Pointer(float cx, float cyFromTop, float radius, float angle, Color col)
    {
        float cy = Height - cyFromTop;
        for (int pass = 0; pass < 2; pass++)
        {
            Color c = pass == 0 ? new Color(0f, 0f, 0f, col.a * 0.85f) : col;
            float ox = pass == 0 ? 1f : 0f, oy = pass == 0 ? -1f : 0f;
            const int steps = 14;
            Vector2 prev = new Vector2(cx + radius + ox, cy + oy);
            for (int i = 1; i <= steps; i++)
            {
                float t = i * Mathf.PI * 2f / steps;
                Vector2 next = new Vector2(cx + Mathf.Cos(t) * radius + ox, cy + Mathf.Sin(t) * radius + oy);
                _lines.Add((prev, next, c));
                prev = next;
            }
            if (!float.IsNaN(angle))
            {
                Vector2 d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 n = new Vector2(-d.y, d.x) * 0.5f;
                Vector2 a = new Vector2(cx + ox, cy + oy) + d * radius, b = new Vector2(cx + ox, cy + oy) + d * (radius + 4.5f);
                _lines.Add((a, b, c));
                _lines.Add((a + n, b + n, c));   // two pixels thick
            }
        }
    }

    /// <summary>Width of a text in pixels (0 when no font is available).</summary>
    internal static float Measure(string text)
    {
        Font f = GetFont();
        if (f == null || string.IsNullOrEmpty(text)) return 0f;
        text = Units.Convert(text);   // measured as it will be drawn
        f.RequestCharactersInTexture(text, Size, FontStyle.Normal);
        float w = 0f;
        foreach (char ch in text)
            if (LabelSymbols.Is(ch)) w += LabelSymbols.Advance;
            else if (f.GetCharacterInfo(ch, out CharacterInfo ci, Size, FontStyle.Normal)) w += ci.advance;
        return w;
    }

    /// <summary>Draws everything queued since Begin. boxMaterial is the plain vertex-colour material used for the lines.</summary>
    internal static void Flush(Material boxMaterial)
    {
        LastItems = _items.Count;
        if (_items.Count == 0 && _boxes.Count == 0 && _lines.Count == 0) return;
        GL.PushMatrix();
        int zTest = -1;
        // finally: a throw must not leave the matrix pushed, the global depth test changed or the lists growing (bug list 2026-11-12 #39)
        try
        {
            GL.LoadPixelMatrix(0f, Width, 0f, Height);
            if (_boxes.Count > 0 && boxMaterial != null)
            {
                boxMaterial.SetPass(0);
                GL.Begin(GL.QUADS);
                foreach (var (rect, col) in _boxes)
                {
                    GL.Color(col);
                    GL.Vertex3(rect.xMin, rect.yMin, 0f);
                    GL.Vertex3(rect.xMin, rect.yMax, 0f);
                    GL.Vertex3(rect.xMax, rect.yMax, 0f);
                    GL.Vertex3(rect.xMax, rect.yMin, 0f);
                }
                GL.End();
            }
            if (_lines.Count > 0 && boxMaterial != null)
            {
                boxMaterial.SetPass(0);
                GL.Begin(GL.LINES);
                foreach (var (a, b, col) in _lines)
                {
                    GL.Color(col);
                    GL.Vertex3(a.x, a.y, 0f);
                    GL.Vertex3(b.x, b.y, 0f);
                }
                GL.End();
            }
            Font f = GetFont();
            if (f != null && _items.Count > 0)
            {
                // ask for every glyph first: a dynamic font may rebuild its texture while doing so, which moves earlier glyphs
                foreach (Item it in _items) f.RequestCharactersInTexture(it.Text, Size, FontStyle.Normal);
                // the font shader takes its depth test from a global that IMGUI sets; force 'always' so text is never hidden by the scene
                zTest = Shader.GetGlobalInt(GuiZTestMode);
                Shader.SetGlobalInt(GuiZTestMode, (int)UnityEngine.Rendering.CompareFunction.Always);
                f.material.SetPass(0);
                GL.Begin(GL.QUADS);
                foreach (Item it in _items)
                {
                    if (it.Shadow) Glyphs(f, it.X + 1f, it.Top - 1f, it.Text, new Color(0f, 0f, 0f, it.Col.a * 0.85f));
                    Glyphs(f, it.X, it.Top, it.Text, it.Col);
                }
                GL.End();
                Symbols(f);
            }
        }
        finally
        {
            if (zTest >= 0) Shader.SetGlobalInt(GuiZTestMode, zTest);
            GL.PopMatrix();
            _items.Clear();
            _boxes.Clear();
            _lines.Clear();
        }
    }

    private static Material _symbolMaterial;

    /// <summary>The label symbols in the texts (LabelSymbols), after the letters: they have a texture of their own.</summary>
    private static void Symbols(Font f)
    {
        bool any = false;
        foreach (Item it in _items) if (LabelSymbols.In(it.Text)) { any = true; break; }
        if (!any) return;
        if (_symbolMaterial == null) _symbolMaterial = new Material(f.material) { hideFlags = HideFlags.HideAndDontSave };
        _symbolMaterial.mainTexture = LabelSymbols.Texture;
        _symbolMaterial.SetPass(0);
        GL.Begin(GL.QUADS);
        foreach (Item it in _items)
        {
            if (!LabelSymbols.In(it.Text)) continue;
            if (it.Shadow) SymbolQuads(f, it, 1f, -1f, new Color(0f, 0f, 0f, it.Col.a * 0.85f));
            SymbolQuads(f, it, 0f, 0f, it.Col);
        }
        GL.End();
    }

    private static void SymbolQuads(Font f, Item it, float ox, float oy, Color col)
    {
        float x = it.X;
        GL.Color(col);
        foreach (char ch in it.Text)
        {
            if (!LabelSymbols.Is(ch))
            {
                if (f.GetCharacterInfo(ch, out CharacterInfo ci, Size, FontStyle.Normal)) x += ci.advance;
                continue;
            }
            if (ch != LabelSymbols.Blank)
            {
                Rect uv = LabelSymbols.Cell(ch);
                float x0 = Mathf.Round(x) + ox, x1 = x0 + LabelSymbols.Width, y1 = it.Top + oy, y0 = y1 - LabelSymbols.Height;
                GL.TexCoord2(uv.xMin, 0f); GL.Vertex3(x0, y0, 0f);
                GL.TexCoord2(uv.xMin, 1f); GL.Vertex3(x0, y1, 0f);
                GL.TexCoord2(uv.xMax, 1f); GL.Vertex3(x1, y1, 0f);
                GL.TexCoord2(uv.xMax, 0f); GL.Vertex3(x1, y0, 0f);
            }
            x += LabelSymbols.Advance;
        }
    }

    private static void Glyphs(Font f, float x, float top, string text, Color col)
    {
        float baseline = top - Mathf.Round(Size * 0.82f);
        GL.Color(col);
        foreach (char ch in text)
        {
            if (LabelSymbols.Is(ch)) { x += LabelSymbols.Advance; continue; }
            if (!f.GetCharacterInfo(ch, out CharacterInfo ci, Size, FontStyle.Normal)) continue;
            float x0 = x + ci.minX, x1 = x + ci.maxX, y0 = baseline + ci.minY, y1 = baseline + ci.maxY;
            GL.TexCoord2(ci.uvBottomLeft.x, ci.uvBottomLeft.y);
            GL.Vertex3(x0, y0, 0f);
            GL.TexCoord2(ci.uvTopLeft.x, ci.uvTopLeft.y);
            GL.Vertex3(x0, y1, 0f);
            GL.TexCoord2(ci.uvTopRight.x, ci.uvTopRight.y);
            GL.Vertex3(x1, y1, 0f);
            GL.TexCoord2(ci.uvBottomRight.x, ci.uvBottomRight.y);
            GL.Vertex3(x1, y0, 0f);
            x += ci.advance;
        }
    }

    /// <summary>Unity's built-in font (LegacyRuntime.ttf in Unity 6, Arial.ttf before), else a system font through Wine.</summary>
    private static Font GetFont()
    {
        if (_font != null || _fontTried) return _font;
        _fontTried = true;
        foreach (string name in new[] { "LegacyRuntime.ttf", "Arial.ttf" })
        {
            try
            {
                _font = Resources.GetBuiltinResource<Font>(name);
                if (_font != null) break;
            }
            catch { }
        }
        if (_font == null)
        {
            try { _font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Tahoma", "Segoe UI", "DejaVu Sans", "Liberation Sans" }, Size); }
            catch { }
        }
        if (_font == null) Plugin.Log.LogError("No font found: the sensor view's labels and buttons cannot be drawn.");
        else Plugin.Log.LogInfo("Labels drawn with font " + _font.name);
        return _font;
    }
}
