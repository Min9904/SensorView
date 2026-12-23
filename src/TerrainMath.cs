using UnityEngine;

namespace SensorView;

/// <summary>
/// The terrain look's arithmetic with no game types (2026-11-11, split from TerrainLook.cs so tools/OfflineRender draws terrain
/// with the very same code - scene "terrain"): the height / depth colours, hill shading, the shadow walk over the height grid.
/// Topographic colours and the hill-shading rule are those of the Workshop mod "Sea Power Topographic Map" (its "Standard" night
/// theme: land keys dimmed to 0.6, 13 height steps; sea 5 keys over 12 depth steps), copied under its MIT licence:
///   Copyright (c) 2026 Lukas Struckl - MIT License (full text in SensorView/THIRD-PARTY-NOTICES.md).
/// </summary>
internal static class TerrainMath
{
    private static Color C(int r, int g, int b, float k = 1f) => new Color(r * k / 255f, g * k / 255f, b * k / 255f);

    /// <summary>Topographic Map: land step limits (m) and its "Standard" land keys at the night brightness 0.6.</summary>
    private static readonly float[] TopoLandLimits = { 0f, 50f, 100f, 200f, 300f, 500f, 750f, 1000f, 1500f, 2000f, 2500f, 3000f, 4000f };
    private static readonly Color[] TopoLand =
    {
        C(78, 146, 76, 0.6f), C(118, 170, 84, 0.6f), C(162, 194, 100, 0.6f), C(204, 214, 118, 0.6f), C(240, 226, 138, 0.6f),
        C(244, 196, 112, 0.6f), C(230, 156, 84, 0.6f), C(206, 120, 64, 0.6f), C(174, 92, 54, 0.6f), C(140, 72, 58, 0.6f),
        C(120, 84, 104, 0.6f), C(168, 160, 174, 0.6f), C(250, 250, 250, 0.6f),
    };
    /// <summary>Topographic Map: depth step limits (m); its 5 night sea keys spread over them.</summary>
    private static readonly float[] TopoSeaLimits = { 0f, 50f, 100f, 200f, 300f, 500f, 1000f, 1500f, 2000f, 3000f, 4000f, 6000f };
    private static readonly Color[] TopoSeaKeys = { C(86, 104, 122), C(58, 72, 88), C(36, 45, 57), C(18, 25, 35), C(4, 7, 13) };
    private static Color[] _topoSea;

    private static Color[] TopoSea()
    {
        if (_topoSea != null) return _topoSea;
        var a = new Color[TopoSeaLimits.Length];
        for (int i = 0; i < a.Length; i++)
        {
            float f = (float)i / (a.Length - 1) * (TopoSeaKeys.Length - 1);
            int k = Mathf.Min(Mathf.FloorToInt(f), TopoSeaKeys.Length - 2);
            a[i] = Color.Lerp(TopoSeaKeys[k], TopoSeaKeys[k + 1], f - k);
        }
        return _topoSea = a;
    }

    /// <summary>A stepped (each step its lower limit's colour) or smooth colour along limits / keys.</summary>
    private static Color Steps(float[] limits, Color[] keys, float m, bool stepped)
    {
        if (m <= limits[0]) return keys[0];
        for (int i = 1; i < limits.Length; i++)
            if (m < limits[i]) return stepped ? keys[i - 1] : Color.Lerp(keys[i - 1], keys[i], (m - limits[i - 1]) / (limits[i] - limits[i - 1]));
        return keys[keys.Length - 1];
    }

    /// <summary>Band edges in metres: height bands on land, depth bands under the sea (each band takes the ramp's colour at its middle).</summary>
    internal static readonly float[] LandBands = { 0f, 50f, 100f, 200f, 300f, 400f, 600f, 800f, 1000f, 1250f, 1500f, 2000f, 2500f, 3500f };
    internal static readonly float[] SeaBands = { 0f, 10f, 25f, 50f, 100f, 200f, 500f, 1000f, 2000f, 3000f, 4000f, 6000f };

    internal static float BandMiddle(float[] bands, float m)
    {
        if (m <= bands[0]) return bands[0];
        for (int i = 1; i < bands.Length; i++)
            if (m < bands[i]) return 0.5f * (bands[i - 1] + bands[i]);
        return bands[bands.Length - 1];
    }

    /// <summary>
    /// Colour of terrain at world point w (game units, y up) with surface normal n (turned up), for the Topographic look (else
    /// Shaded); stepped = snapped to its band. shadow: 0 lit .. 1 in full shadow (Shadow).
    /// </summary>
    internal static Color Colour(Vector3 w, Vector3 n, bool stepped, bool topographic, float hill, float relief, Vector3 sun, float shadow,
                                 Color background, float metersPerUnit, bool fade = true)
    {
        float hM = w.y * metersPerUnit;
        bool land = w.y > 0f;
        Color c;
        if (topographic)
            c = land ? Steps(TopoLandLimits, TopoLand, hM, stepped) : Steps(TopoSeaLimits, TopoSea(), -hM, stepped);
        else
        {
            float m = stepped ? (land ? BandMiddle(LandBands, hM) : BandMiddle(SeaBands, -hM)) : Mathf.Abs(hM);
            c = land ? Color.Lerp(new Color(0.30f, 0.31f, 0.36f), new Color(0.58f, 0.59f, 0.65f), Mathf.Clamp01(m / 2500f))
                     : Color.Lerp(new Color(0.15f, 0.19f, 0.26f), new Color(0.05f, 0.07f, 0.11f), Mathf.Clamp01(m / 2000f));
        }
        // hill shading (Topographic Map's rule: flat ground 1, toward the sun brighter, away darker; half strength on the sea bed)
        Vector3 ne = new Vector3(n.x * relief, n.y, n.z * relief).normalized;
        float shade = Mathf.Max(0f, Vector3.Dot(ne, sun)) / Mathf.Max(0.05f, sun.y);
        float k = 1f + (shade - 1f) * (land ? hill : hill * 0.5f);
        if (shadow > 0f) k *= Mathf.Lerp(1f, land ? 0.5f : 0.7f, shadow);
        c *= Mathf.Clamp(k, 0.12f, 1.7f);
        if (!land && fade) c = Color.Lerp(c, background, Mathf.Clamp01((-hM - 2500f) / 3500f));   // (into the background with depth)
        c.a = 1f;
        return c;
    }

    // ---- contours (moved from TerrainLook 2026-11-13 so tools/OfflineRender draws the very same lines) ------------------------------

    internal static readonly float[] SeaContoursFt = { 50f, 100f, 200f, 500f, 1000f, 2000f, 5000f, 10000f, 15000f, 20000f };

    internal static Color LandLine(bool major, bool topographic)
    {
        Color c = topographic ? new Color(178f / 255f, 168f / 255f, 148f / 255f) : new Color(0.92f, 0.93f, 0.96f);
        c.a = major ? 0.6f : 0.3f;
        return c;
    }

    internal static Color SeaLine(bool major)
    {
        Color c = new Color(120f / 255f, 170f / 255f, 205f / 255f);
        c.a = major ? 0.45f : 0.25f;
        return c;
    }

    /// <summary>
    /// The contour segments of one triangle (corners a / b / c in any space, world heights ha / hb / hc in game units). Land: every
    /// contourM metres, every fifth bold, 0 m (the coast) bold; sea bed: SeaContoursFt. Each segment is lifted 1.5 m and handed to add.
    /// </summary>
    internal static void ContourTri(Vector3 a, Vector3 b, Vector3 c, float ha, float hb, float hc, float contourM, bool topographic,
                                    float metersPerUnit, System.Action<Vector3, Vector3, Color> add, System.Func<float, bool, Color> lines = null)
    {
        float lo = Mathf.Min(ha, Mathf.Min(hb, hc)) * metersPerUnit, hi = Mathf.Max(ha, Mathf.Max(hb, hc)) * metersPerUnit;
        if (hi - lo < 1e-3f) return;
        if (hi >= 0f)
        {
            int k0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Max(lo, 0f) / contourM)), k1 = Mathf.FloorToInt(hi / contourM);
            for (int k = k0; k <= k1 && k - k0 < 48; k++)
            {
                Color col = lines != null ? lines(k * contourM, k % 5 == 0) : LandLine(k % 5 == 0, topographic);
                if (col.a > 0.01f) Level(a, b, c, ha, hb, hc, k * contourM / metersPerUnit, col, metersPerUnit, add);
            }
        }
        if (lo < 0f)
            for (int i = 0; i < SeaContoursFt.Length; i++)
            {
                float d = -SeaContoursFt[i] * 0.3048f;
                if (d < lo) break;
                if (d > hi) continue;
                Color col = lines != null ? lines(d, i % 3 == 2) : SeaLine(i % 3 == 2);
                if (col.a > 0.01f) Level(a, b, c, ha, hb, hc, d / metersPerUnit, col, metersPerUnit, add);
            }
    }

    private static void Level(Vector3 a, Vector3 b, Vector3 c, float ha, float hb, float hc, float y, Color col, float metersPerUnit,
                              System.Action<Vector3, Vector3, Color> add)
    {
        int n = 0;
        Vector3 p0 = default, p1 = default;
        void Edge(Vector3 u, Vector3 v, float hu, float hv)
        {
            if ((hu < y) == (hv < y) || n >= 2) return;
            Vector3 p = Vector3.Lerp(u, v, (y - hu) / (hv - hu));
            if (n == 0) p0 = p; else p1 = p;
            n++;
        }
        Edge(a, b, ha, hb);
        Edge(b, c, hb, hc);
        Edge(c, a, hc, ha);
        if (n < 2) return;
        Vector3 lift = new Vector3(0f, 1.5f / metersPerUnit, 0f);
        add(p0 + lift, p1 + lift, col);
    }

    // ---- the height grid (the highest vertex per cell; row-major, gw x gh cells of 'cell' from x0 / z0) ---------------------------

    /// <summary>
    /// Cells no vertex fell in take the mean of their known neighbours, pass after pass until none are left. Each pass reads the
    /// grid as it was before the pass. (Until 2026-11-11 it was two passes in place taking the highest neighbour: a filled cell
    /// fed the next one in the same sweep, so one high vertex was dragged along a whole row of holes - found in the offline
    /// render as a lattice of dark squares - and a mesh coarser than three cells kept holes.)
    /// </summary>
    internal static void FillHoles(float[] g, int gw, int gh)
    {
        float[] before = null;
        for (int pass = 0; pass < 64; pass++)
        {
            bool any = false;
            for (int i = 0; i < g.Length && !any; i++) any = float.IsNegativeInfinity(g[i]);
            if (!any) return;
            before ??= new float[g.Length];
            System.Array.Copy(g, before, g.Length);
            for (int z = 0; z < gh; z++)
                for (int x = 0; x < gw; x++)
                {
                    int at = z * gw + x;
                    if (!float.IsNegativeInfinity(before[at])) continue;
                    float sum = 0f;
                    int count = 0;
                    if (x > 0 && !float.IsNegativeInfinity(before[at - 1])) { sum += before[at - 1]; count++; }
                    if (x + 1 < gw && !float.IsNegativeInfinity(before[at + 1])) { sum += before[at + 1]; count++; }
                    if (z > 0 && !float.IsNegativeInfinity(before[at - gw])) { sum += before[at - gw]; count++; }
                    if (z + 1 < gh && !float.IsNegativeInfinity(before[at + gw])) { sum += before[at + gw]; count++; }
                    if (count > 0) g[at] = sum / count;
                }
        }
    }

    /// <summary>The height grid at a point, blended between the four nearest cells (cell values stand at the cell centres).</summary>
    internal static float GridAt(float[] g, int gw, int gh, float x0, float z0, float cell, float x, float z)
    {
        float fx = (x - x0) / cell - 0.5f, fz = (z - z0) / cell - 0.5f;
        int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, gw - 1), iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, gh - 1);
        int jx = Mathf.Min(ix + 1, gw - 1), jz = Mathf.Min(iz + 1, gh - 1);
        float tx = Mathf.Clamp01(fx - ix), tz = Mathf.Clamp01(fz - iz);
        float a = g[iz * gw + ix], b = g[iz * gw + jx], c = g[jz * gw + ix], d = g[jz * gw + jx];
        // a hole (no height known): no blending with it
        if (float.IsNegativeInfinity(a) || float.IsNegativeInfinity(b) || float.IsNegativeInfinity(c) || float.IsNegativeInfinity(d))
            return Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d));
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz);
    }

    /// <summary>
    /// How much a hill between w and the sun shades it, 0 (lit) to 1 (full shadow), on the height grid (relief exaggerated).
    /// Redone 2026-11-11 (to-do 115, "terrain don't look nice"): it was a yes / no test of the point's true height against the
    /// highest vertex of the nearest cell, 3 m of bias. A cell is hundreds of feet wide, so on gentle ground single triangles
    /// went dark at random (saw-teeth, blocks) and shadow edges were staircases. Now the ray starts from the grid's own height
    /// at the point and reads the grid blended between cells, so the grid cannot shade itself, and the edge is a soft ramp.
    /// </summary>
    internal static float Shadow(float[] g, int gw, int gh, float x0, float z0, float cell, Vector3 w, Vector3 sun, float relief, float metersPerUnit)
    {
        if (g == null || cell <= 0f) return 0f;
        Vector2 dir = new Vector2(sun.x, sun.z);
        float flat = dir.magnitude;
        if (flat < 1e-4f) return 0f;
        dir /= flat;
        float rise = sun.y / flat / relief;   // ray rise per unit run (exaggerated hills = a flatter ray)
        float h0 = GridAt(g, gw, gh, x0, z0, cell, w.x, w.z);
        float from = float.IsNegativeInfinity(h0) ? w.y : Mathf.Max(h0, w.y);
        float bias = 3f / metersPerUnit;
        float soft = cell * rise * 2f + bias;   // the ramp from lit to full shadow: two cells of ray rise
        float x1 = x0 + gw * cell, z1 = z0 + gh * cell;
        float shade = 0f;
        for (int k = 1; k <= 64; k++)
        {
            float run = cell * k;
            float x = w.x + dir.x * run, z = w.z + dir.y * run;
            if (x < x0 || z < z0 || x >= x1 || z >= z1) break;
            float over = GridAt(g, gw, gh, x0, z0, cell, x, z) - (from + run * rise + bias);
            if (over > 0f)
            {
                shade = Mathf.Max(shade, over / soft);
                if (shade >= 1f) return 1f;
            }
        }
        return shade;
    }

    /// <summary>The shadow test as it was until 2026-11-10 (yes / no, nearest cell, true height). Only for the offline renderer's
    /// "before" frame - nothing in the mod calls it.</summary>
    internal static bool OldInShadow(float[] g, int gw, int gh, float x0, float z0, float cell, Vector3 w, Vector3 sun, float relief, float metersPerUnit)
    {
        if (g == null) return false;
        Vector2 dir = new Vector2(sun.x, sun.z);
        float flat = dir.magnitude;
        if (flat < 1e-4f) return false;
        dir /= flat;
        float rise = sun.y / flat / relief, bias = 3f / metersPerUnit;
        for (int k = 1; k <= 64; k++)
        {
            float run = cell * (k + 0.5f);
            int cx = (int)((w.x + dir.x * run - x0) / cell), cz = (int)((w.z + dir.y * run - z0) / cell);
            if (cx < 0 || cz < 0 || cx >= gw || cz >= gh) return false;
            if (g[cz * gw + cx] > w.y + run * rise + bias) return true;
        }
        return false;
    }
}
