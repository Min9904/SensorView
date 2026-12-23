using System;
using System.Collections.Generic;
using SensorView.Topo;
using UnityEngine;

namespace SensorView;

// Colours, shading rules, line rules and contour steps in this file are from "Sea Power Topographic Map" (R.A.T.S. Topographic Map), version 1.6.2 of 2026-11-12:
// https://github.com/struckl/SeaPowerTopo (src/SeaPowerTopo/Render/Raster.cs; its looks, palettes and look files: Topo/). Later versions are under another license and were not used.
//
// MIT License
//
// Copyright (c) 2026 Lukas Struckl
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without
// restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the
// Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
// NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

/// <summary>
/// The other ground picture (user 2026-12-23: "I do want the rats topo look, much close, will credit the creator", "I'm pretty sure that one was customizable"): the looks of the Topographic Map
/// with its settings - relief, how strongly the colours cover, contour steps, a chart's safety depth - and its look files. Same heights and same mesh as TerrainBake.Paint's. No game types.
/// </summary>
internal static class TopoPaint
{
    private static readonly float[] Steps = { 20, 50, 100, 200, 500, 1000 };
    private static readonly float[] ChartDepths = { 2, 5, 10, 20, 30, 50, 100, 200, 500, 1000, 2000 };
    private const float SeaRelief = 2f;

    /// <summary>What the user has set. Relief and Strength: 1 = as the look has them; Every: metres between contour lines, 0 = by the zoom; Safety: a chart look's safety depth in metres.</summary>
    internal sealed class Options
    {
        internal Theme Theme;
        internal float Relief = 1f, Strength = 1f, Every, Safety = 30f;
    }

    private static int[] C(int c) => new[] { c >> 16, c >> 8 & 255, c & 255 };
    private static int[][] K(params int[] keys) => Array.ConvertAll(keys, C);

    /// <summary>Sensor View's own colours (user 2026-12-23: a cold look, "maybe not copy that"): slate plains, mountains going to ice, a sea near black, a cyan coast; depth lines faint, no
    /// contours on land but the bold ones.</summary>
    internal static readonly Theme Cold = new Theme
    {
        Id = "cold", Name = "Cold", Dark = true,
        LandKeys = K(0x222B36, 0x26303C, 0x2B3643, 0x323E4C, 0x394656, 0x445264, 0x526174, 0x627286, 0x7C8C9F, 0x98A7B8, 0xB3C0CE, 0xCCD7E2, 0xE8F0F7),
        SeaKeys = K(0x0F3350, 0x0C2943, 0x0A2138, 0x081A2E, 0x071525, 0x06111E, 0x050D18, 0x040A13, 0x04090F, 0x03070C, 0x03060A, 0x020508),
        Shade = 0.9f, SeaShade = 0.7f, ShadowAmt = 0.35f, LandMinor = 0f, LandMajor = 0.14f, SeaLineAmt = 0.2f, SeaLineHalo = 0.05f, ShelfBoost = 1.8f,
        ShadowTint = C(0x070C14), LandLine = C(0xA9C4DA), SeaLine = C(0x2F7FA8), ShelfLine = C(0x3E9CC4), Coast = C(0x45B8D1), CoastAmt = 0.85f,
    };

    /// <summary>A look by its id ("midnight", "ecdis-day", "cold" ...); an unknown one: Midnight.</summary>
    internal static Theme Find(string id) => id == Cold.Id ? Cold : Themes.Builtin(id) ?? Themes.Builtin("midnight");

    /// <summary>A look from the text of a look file; null: it cannot be read, why goes into notes.</summary>
    internal static Theme Read(string text, string name, List<string> notes)
    {
        if (!ThemeIni.TryRead(text, name, out ThemeFile file, notes)) return null;
        return ThemeIni.TryBuild(file, file.BaseId != null ? Find(file.BaseId) : null, out Theme t, notes) ? t : null;
    }

    private static Color Of(int[] c) => c == null ? Color.black : new Color(c[0] / 255f, c[1] / 255f, c[2] / 255f);

    private static Color[] Table(Palette p)
    {
        var t = new Color[Deepest + 1];
        for (int m = 0; m <= Deepest; m++) { p.Colour(m, out float r, out float g, out float b); t[m] = new Color(r / 255f, g / 255f, b / 255f); }
        return t;
    }

    private const int Deepest = 9000;

    /// <summary>
    /// The picture of w x n heights (world units; x first, then z, which runs north). texel = metres a texel, mpu = metres a world unit; bright: 1 = as the look has it. rough: texels between two points of the
    /// heights, origin: the first texel's place (world units) - between the points the land gets a grain, as in TerrainBake.Paint: smooth as glass it looked blurred (user 2026-12-23).
    /// </summary>
    internal static Color32[] Paint(float[] h, int w, int n, float texel, float mpu, Options set, bool landLines, bool seaLines, float bright, Color back, float rough, Vector2 origin, int threads)
    {
        Theme t = set.Theme;
        // (what the look lets through: the gray of the game's night map, or of its day map)
        Color under = t.Dark ? new Color(34f / 255f, 40f / 255f, 47f / 255f) : new Color(0.78f, 0.82f, 0.85f);
        float cover = Mathf.Clamp01(t.Opacity * set.Strength);
        float[] seaLimits = Palette.DefaultDepthLimits;
        Color[] land = t.LandFlat != null ? null : Table(new Palette(Palette.DefaultLimits, t)), sea = t.IsChart ? null : Table(new Palette(seaLimits, t, sea: true));
        Color flat = Of(t.LandFlat), shadow = Of(t.ShadowTint), high = Of(t.HighlightTint), landLine = t.Legacy || t.LandLine == null ? t.Dark ? Of(new[] { 178, 168, 148 }) : Of(new[] { 72, 46, 26 }) : Of(t.LandLine);
        Color landLineHigh = Of(t.LandLineHigh), seaLine = Of(t.SeaLine), shelfLine = Of(t.ShelfLine ?? t.SeaLine), safetyLine = Of(t.SafetyLine ?? t.SeaLine), coast = Of(t.Coast);
        Color[] zones = t.IsChart ? Array.ConvertAll(t.Zones, Of) : null;
        bool usual = t.Legacy || t.LandLine == null;
        float thin = usual ? t.Dark ? 0.3f : 0.45f : t.LandMinor, thick = usual ? t.Dark ? 0.6f : 0.8f : t.LandMajor, glow = usual ? 0f : t.LandHalo;
        float landShade = Mathf.Min(1.3f, (t.Legacy ? 0.6f : t.Shade) * set.Relief), seaShade = Mathf.Min(1.2f, (t.Legacy ? 0.3f : t.SeaShade) * set.Relief);
        bool shadows = !t.Legacy && t.ShadowTint != null, highs = !t.Legacy && t.HighlightTint != null, shore = t.Coast != null && t.CoastAmt > 0f;

        float step = set.Every;
        if (step <= 0f)
        {
            step = Steps[Steps.Length - 1];
            for (int i = Steps.Length - 1; i >= 0; i--) if (Steps[i] >= texel * 0.5f) step = Steps[i];
            step *= t.LandIntervalScale;
        }
        float boldStep = step * 5f, relief = Mathf.Clamp(1.5f * Mathf.Pow(texel / 100f, 0.35f), 1.5f, 5f) / (2f * texel) * mpu;
        float grain = Mathf.Clamp01((rough - 3f) / 9f), cell = texel / mpu, grainScale = rough > 1f ? 2f / (rough * cell) : 0f, exaggerated = relief * 2f * cell;
        // (a chart: its depths are contours, the safety depth the bold one, the shades change at it, a sixth of it and three and a third times it)
        float safe = Mathf.Max(2f, set.Safety), shallow = Mathf.Max(2f, safe / 6f), deep = safe * 100f / 30f;
        float[] levels = seaLimits;
        if (t.IsChart)
        {
            var all = new List<float>();
            foreach (float v in new SortedSet<float>(ChartDepths) { shallow, safe, deep }) if (all.Count == 0 || v - all[all.Count - 1] > 0.1f) all.Add(v);
            all.Insert(0, 0f);
            levels = all.ToArray();
        }
        var picture = TerrainBake.Take<Color32>(w * n);
        const float root = 1.41421356f;
        Color32 none = back;
        TerrainBake.Each(n, threads, z =>
        {
            int o = z * w, up = Math.Min(n - 1, z + 1) * w, down = Math.Max(0, z - 1) * w;
            for (int x = 0; x < w; x++)
            {
                float y = h[o + x];
                if (float.IsNegativeInfinity(y)) { picture[o + x] = none; continue; }
                bool dry = y > 0f;
                // (across the shore the other side counts as sea level)
                float Side(float v) => float.IsNegativeInfinity(v) ? y : dry == v > 0f ? v : 0f;
                float west = Side(h[o + Math.Max(0, x - 1)]), east = Side(h[o + Math.Min(w - 1, x + 1)]), south = Side(h[down + x]), north = Side(h[up + x]);
                float metres = Mathf.Abs(y) * mpu, over = !dry && t.IsChart ? 1f : cover;
                int at = Math.Min(Deepest, (int)metres);
                Color c = dry ? land == null ? flat : land[at] : zones != null ? zones[metres < shallow ? 0 : metres < safe ? 1 : metres < deep ? 2 : 3] : sea[at];
                bool darkSea = 0.3f * c.r + 0.59f * c.g + 0.11f * c.b < 110f / 255f;

                // light from the north-west, 45 degrees up; flat ground = 1
                float shade = dry ? landShade : t.IsChart ? 0f : seaShade;
                if (shade > 0f)
                {
                    float k = dry ? relief : relief * SeaRelief, dx = (east - west) * k, dy = (north - south) * k;
                    if (grain > 0f)
                    {
                        // (roughness follows the slope: a plain stays a plain)
                        float sx = (east - west) / (2f * cell), sz = (north - south) / (2f * cell), rougher = grain * Mathf.Min(0.35f, Mathf.Sqrt(sx * sx + sz * sz) * 1.6f + 0.014f) * exaggerated * (dry ? 1f : 0.5f);
                        TerrainBake.Grain((origin.x + x * cell) * grainScale, (origin.y + z * cell) * grainScale, out float ax, out float az);
                        dx -= ax * rougher; dy -= az * rougher;
                    }
                    float lit = Mathf.Max(0f, (dx - dy + root) / (root * Mathf.Sqrt(dx * dx + dy * dy + 1f)));
                    float s = 1f + (lit - 1f) * shade;
                    c.r *= s; c.g *= s; c.b *= s;
                    if (s < 1f && shadows) Mix(ref c, shadow, Mathf.Clamp01((1f - s) * (dry ? t.ShadowAmt : t.ShadowAmt * 0.6f)));
                    else if (s > 1f && highs && dry) Mix(ref c, high, Mathf.Clamp01((s - 1f) * t.HighlightAmt * 3f));
                }

                // lines: how many texels away the nearest one is = height to it / height a texel
                float gx = (east - west) * 0.5f * mpu, gz = (north - south) * 0.5f * mpu, slope = Mathf.Sqrt(gx * gx + gz * gz), a = 0f;
                Color line = landLine;
                if (slope <= 1e-3f) { }
                else if (dry && landLines)
                {
                    float level = Mathf.Round(metres / step) * step, bold = Mathf.Round(metres / boldStep) * boldStep, off = Mathf.Abs(metres - level) / slope, apart = Fade(slope / step);
                    if (bold > 0f) a = Mathf.Clamp01(1.6f - Mathf.Abs(metres - bold) / slope) * thick * Fade(slope / boldStep);
                    if (level > 0f) a = Mathf.Max(a, Mathf.Max(Mathf.Clamp01(1.1f - off) * thin, Mathf.Clamp01(1f - off / 3.5f) * glow) * apart);
                    if (a > 0f && t.LandLineHigh != null)
                    {
                        float up01 = Mathf.Clamp01(metres / t.LandLineSpan);
                        a *= t.LandLineLowAmt + (1f - t.LandLineLowAmt) * up01;
                        Mix(ref line, landLineHigh, up01);
                    }
                }
                else if (!dry && seaLines && (t.SeaLine != null || t.Legacy))
                {
                    int band = 0;
                    while (band + 1 < levels.Length && metres >= levels[band + 1]) band++;
                    float above = band > 0 ? metres - levels[band] : float.PositiveInfinity, below = band + 1 < levels.Length ? levels[band + 1] - metres : float.PositiveInfinity;
                    if (above < float.PositiveInfinity || below < float.PositiveInfinity)
                    {
                        int edge = above <= below ? band : band + 1;
                        float gap = levels[edge] - levels[edge - 1], off = Mathf.Min(above, below) / slope;
                        if (edge + 1 < levels.Length) gap = Mathf.Min(gap, levels[edge + 1] - levels[edge]);
                        if (t.IsChart)
                        {
                            bool safety = Mathf.Abs(levels[edge] - safe) < 0.15f;
                            line = safety ? safetyLine : seaLine;
                            a = Mathf.Clamp01((safety ? 1.9f : 1.1f) - off) * Mathf.Min(1f, t.SeaLineAmt) * Fade(slope / gap / (safety ? 3f : 1f));
                        }
                        else if (t.Legacy)
                        {
                            line = darkSea ? new Color(0.69f, 0.77f, 0.85f) : new Color(0.11f, 0.19f, 0.32f);
                            a = Mathf.Clamp01(1.1f - off) * (t.Dark ? 0.35f : 0.45f) * Fade(slope / gap);
                        }
                        else
                        {
                            bool shelf = Mathf.Abs(levels[edge] - 200f) < 1f;
                            line = shelf ? shelfLine : seaLine;
                            float more = shelf ? t.ShelfBoost : 1f;
                            a = Mathf.Max(Mathf.Clamp01(1.1f - off) * Mathf.Min(1f, t.SeaLineAmt * more), Mathf.Clamp01(1f - off / 3.5f) * t.SeaLineHalo * more) * Fade(slope / gap);
                        }
                    }
                }
                if (shore && slope > 1e-3f)
                {
                    float edge = Mathf.Clamp01(1.25f - metres / slope) * t.CoastAmt;
                    if (edge > a) { a = edge; line = coast; }
                }
                if (a > 0f) { Mix(ref c, line, a); over += a * (1f - over); }
                c.r = (under.r + (c.r - under.r) * over) * bright; c.g = (under.g + (c.g - under.g) * over) * bright; c.b = (under.b + (c.b - under.b) * over) * bright;
                picture[o + x] = new Color32(TerrainBake.Byte(c.r), TerrainBake.Byte(c.g), TerrainBake.Byte(c.b), 255);
            }
        });
        return picture;
    }

    private static void Mix(ref Color c, Color to, float a) { c.r += (to.r - c.r) * a; c.g += (to.g - c.g) * a; c.b += (to.b - c.b) * a; }

    /// <summary>How strong lines are by how many of them meet in a texel: full up to 0.4, gone at 1.</summary>
    private static float Fade(float perTexel) => Mathf.Clamp01((1f - perTexel) / 0.6f);
}
