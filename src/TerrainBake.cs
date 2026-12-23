using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Ground as a picture (2026-12-23, to-do 152: "SV map have resolution problem for terrain"): colour, relief, cast shadows and contour lines worked out for every
/// texel of a square, instead of one colour a corner of a grid several pixels wide. The colours and the shading rule are TerrainMath's; what differs is
///  - heights between the points of the height map: a curve through the points (Mitchell's), not the B-spline that rounded every hill off;
///  - contours and the coast are as wide as a line on the screen and smooth, and fade out where they would lie on top of each other;
///  - between points that are many texels apart a little roughness, in the shading only: the coast and the heights stay the map's.
/// No game types: tools/MapGround draws the same picture without the game. Any thread.
/// </summary>
internal static class TerrainBake
{
    internal struct Look
    {
        internal bool Topographic, Stepped, Shadows, LandLines, SeaLines;
        internal float Hill, Relief, ContourM;
        internal Vector3 Sun;
        internal Color Back;
        /// <summary>1 = the terrain's own colours; less: darker and grayer land, for signs that lie on it.</summary>
        internal float Land;
        /// <summary>The land's own colours in place of those by height (row after row from the south): point 0 lies GroundX / GroundY points before the first texel, a texel is
        /// GroundStep points. The sea is then water, light where it is shallow.</summary>
        internal Color32[] Ground;
        internal int GroundW, GroundH;
        internal double GroundX, GroundY, GroundStep;
    }

    internal const float NoHeight = float.NegativeInfinity;

    // ---- heights ----

    // ---- buffers: a picture is tens of megabytes, and the game's garbage collector stops the frame ----

    private static readonly List<Array> _spare = new List<Array>();

    /// <summary>An array of exactly n (its old contents still in it).</summary>
    internal static T[] Take<T>(int n)
    {
        lock (_spare)
            for (int i = 0; i < _spare.Count; i++)
                if (_spare[i] is T[] a && a.Length == n) { _spare.RemoveAt(i); return a; }
        return new T[n];
    }

    internal static void Give(Array a)
    {
        if (a == null || a.Length < 1024) return;
        lock (_spare)
        {
            if (_spare.Count >= 24) _spare.RemoveAt(0);
            _spare.Add(a);
        }
    }

    internal static void Forget() { lock (_spare) _spare.Clear(); }

    /// <summary>
    /// A height map (w x h points, row after row) resampled to nx x ny texels. The middle of texel (0, 0) lies at point (px, py) of the map, one texel further is
    /// stepX points to the right and stepY points down the rows (negative: up). Outside of the map, and next to a point that is not known: NoHeight.
    /// </summary>
    internal static float[] Resample(float[] map, int w, int h, double px, double py, double stepX, double stepY, int nx, int ny, int threads)
    {
        // points closer together than texels: their mean first, or the picture would show single ones
        int shrink = Mathf.Max(1, Mathf.FloorToInt((float)Math.Min(Math.Abs(stepX), Math.Abs(stepY)) + 0.25f));
        if (shrink > 1)
        {
            map = Shrink(map, ref w, ref h, shrink);
            px = (px - (shrink - 1) * 0.5) / shrink; py = (py - (shrink - 1) * 0.5) / shrink; stepX /= shrink; stepY /= shrink;
        }
        var to = Take<float>(nx * ny);
        // across first: every row of the map that is needed at the columns of the picture
        var rows = new float[h][];
        var columns = new int[nx];
        var weights = new float[nx * 4];
        for (int x = 0; x < nx; x++)
        {
            double at = px + x * stepX;
            int i = (int)Math.Floor(at);
            columns[x] = i;
            Weights((float)(at - i), weights, x * 4);
        }
        double y0 = Math.Min(py, py + (ny - 1) * stepY), y1 = Math.Max(py, py + (ny - 1) * stepY);
        int r0 = Math.Max(0, (int)Math.Floor(y0) - 1), r1 = Math.Min(h - 1, (int)Math.Floor(y1) + 2);
        Each(r1 - r0 + 1, threads, r =>
        {
            int row = r + r0, at = row * w;
            var line = Take<float>(nx);
            for (int x = 0; x < nx; x++)
            {
                int i = columns[x];
                if (i < 1 || i + 2 >= w) { line[x] = i >= 0 && i + 1 < w ? map[at + i] : NoHeight; continue; }
                int k = x * 4;
                line[x] = map[at + i - 1] * weights[k] + map[at + i] * weights[k + 1] + map[at + i + 1] * weights[k + 2] + map[at + i + 2] * weights[k + 3];
            }
            rows[row] = line;
        });
        Each(ny, threads, y =>
        {
            double at = py + y * stepY;
            int i = (int)Math.Floor(at), o = y * nx;
            if (i < 0 || i + 1 >= h) { for (int x = 0; x < nx; x++) to[o + x] = NoHeight; return; }
            float[] b = rows[i], c = rows[i + 1], a = i > 0 ? rows[i - 1] : b, d = i + 2 < h ? rows[i + 2] : c;
            var v = new float[4];
            Weights((float)(at - i), v, 0);
            float va = v[0], vb = v[1], vc = v[2], vd = v[3];
            for (int x = 0; x < nx; x++)
            {
                float y1f = a[x] * va + b[x] * vb + c[x] * vc + d[x] * vd;
                to[o + x] = y1f > -1e6f && y1f < 1e6f ? y1f : NoHeight;   // (an unknown point makes an infinity, or no number at all)
            }
        });
        foreach (float[] row in rows) Give(row);
        return to;
    }

    /// <summary>Mitchell and Netravali's cubic (a third B-spline): sharp, and next to no ringing at a steep coast.</summary>
    private static void Weights(float t, float[] into, int at)
    {
        into[at] = Mitchell(1f + t);
        into[at + 1] = Mitchell(t);
        into[at + 2] = Mitchell(1f - t);
        into[at + 3] = Mitchell(2f - t);
    }

    private static float Mitchell(float x)
    {
        const float b = 1f / 3f, c = 1f / 3f;
        return x < 1f ? (((12f - 9f * b - 6f * c) * x + (-18f + 12f * b + 6f * c)) * x * x + (6f - 2f * b)) / 6f
                      : (((-b - 6f * c) * x + (6f * b + 30f * c)) * x * x + (-12f * b - 48f * c) * x + (8f * b + 24f * c)) / 6f;
    }

    private static float[] Shrink(float[] map, ref int w, ref int h, int k)
    {
        int nw = w / k, nh = h / k;
        var to = new float[nw * nh];
        for (int y = 0; y < nh; y++)
            for (int x = 0; x < nw; x++)
            {
                float sum = 0f;
                for (int j = 0; j < k; j++) for (int i = 0; i < k; i++) sum += map[(y * k + j) * w + x * k + i];
                to[y * nw + x] = sum / (k * k);
            }
        w = nw; h = nh;
        return to;
    }

    // ---- the picture ----

    private const float LutStep = 1f;                 // metres an entry of the colour tables stands for
    private const int LutLand = 6000, LutSea = 8000;

    /// <summary>
    /// The picture of w x n heights (world units; x first, then z, which runs north): cell = world units a texel. rough: how far apart the height map's own points lie, in
    /// texels (1 or less: nothing is added between them).
    /// </summary>
    internal static Color32[] Paint(float[] h, int w, int n, float cell, float mpu, in Look look, float rough, Vector2 origin, int threads)
    {
        var picture = Take<Color32>(w * n);
        Look l = look;
        Color[] land = l.Ground != null ? null : Table(l, true), sea = l.Ground != null ? Water(l) : Table(l, false);
        int sw = w / 2, sn = n / 2;
        float[] shade = l.Shadows && sw > 1 && sn > 1 ? Shadows(h, w, n, cell, mpu, l.Sun, l.Relief, threads) : null;
        float sunUp = 1f / Mathf.Max(0.05f, l.Sun.y), perCell = 1f / (2f * cell), toM = mpu;
        Vector3 sun = l.Sun;
        float grain = Mathf.Clamp01((rough - 3f) / 9f);
        float grainScale = rough > 1f ? 2f / (rough * cell) : 0f;     // the coarsest grain: half the distance of two points
        var shore = new Color(0.62f, 0.6f, 0.48f, 0.45f);
        Color lineLand = TerrainMath.LandLine(false, l.Topographic), lineBold = TerrainMath.LandLine(true, l.Topographic), lineSea = TerrainMath.SeaLine(false), lineDeep = TerrainMath.SeaLine(true);
        Each(n, threads, z =>
        {
            int up = Math.Min(n - 1, z + 1) * w, down = Math.Max(0, z - 1) * w, o = z * w;
            float wz = (origin.y + z * cell) * grainScale;
            // (shadows: worked out for every other texel, read between their middles)
            float sz = (z - 0.5f) * 0.5f;
            int s0 = Mathf.Clamp((int)Math.Floor(sz), 0, sn - 2) * sw;
            float szf = Mathf.Clamp01(sz - s0 / Math.Max(1, sw));
            float gy = 0f;
            int g0 = 0;
            if (l.Ground != null)
            {
                double at = l.GroundY + z * l.GroundStep;
                int row = Mathf.Clamp((int)Math.Floor(at), 0, l.GroundH - 2);
                g0 = row * l.GroundW;
                gy = Mathf.Clamp01((float)(at - row));
            }
            for (int x = 0; x < w; x++)
            {
                float y = h[o + x];
                if (float.IsNegativeInfinity(y)) { picture[o + x] = l.Back; continue; }
                float left = h[o + Math.Max(0, x - 1)], right = h[o + Math.Min(w - 1, x + 1)], south = h[down + x], north = h[up + x];
                if (float.IsNegativeInfinity(left)) left = y;
                if (float.IsNegativeInfinity(right)) right = y;
                if (float.IsNegativeInfinity(south)) south = y;
                if (float.IsNegativeInfinity(north)) north = y;
                float gx = (right - left) * perCell, gz = (north - south) * perCell, metres = y * toM;
                bool dry = y > 0f;
                Color c = dry ? land == null ? On(l, g0, gy, l.GroundX + x * l.GroundStep) : land[Math.Min(LutLand - 1, (int)(metres / LutStep))] : sea[Math.Min(LutSea - 1, (int)(-metres / LutStep))];

                // shading: TerrainMath.Colour's rule
                float nx = -gx, nz = -gz;
                if (grain > 0f && dry)
                {
                    // roughness follows the slope: a plain stays a plain
                    float steep = Mathf.Sqrt(gx * gx + gz * gz), k = grain * Mathf.Min(0.35f, steep * 1.1f + 0.012f);
                    Grain((origin.x + x * cell) * grainScale, wz, out float ax, out float az);
                    nx += ax * k; nz += az * k;
                }
                float rx = nx * l.Relief, rz = nz * l.Relief, len = 1f / Mathf.Sqrt(rx * rx + 1f + rz * rz);
                float lit = Mathf.Max(0f, (rx * sun.x + sun.y + rz * sun.z) * len) * sunUp;
                float light = 1f + (lit - 1f) * (dry ? l.Hill : l.Hill * 0.5f);
                if (shade != null)
                {
                    float sx = (x - 0.5f) * 0.5f;
                    int sa = sx < 0f ? 0 : sx >= sw - 1 ? sw - 2 : (int)sx, at = s0 + sa;
                    float sxf = sx - sa;
                    sxf = sxf < 0f ? 0f : sxf > 1f ? 1f : sxf;
                    float s1 = shade[at] + (shade[at + 1] - shade[at]) * sxf, s2 = shade[at + sw] + (shade[at + sw + 1] - shade[at + sw]) * sxf, dark = s1 + (s2 - s1) * szf;
                    if (dark > 0f) light *= 1f - (dry ? 0.5f : 0.3f) * dark;
                }
                light = Mathf.Clamp(light, 0.12f, 1.7f);
                c.r *= light; c.g *= light; c.b *= light;
                if (!dry && land != null) { float deep = Mathf.Clamp01((-metres - 2500f) / 3500f); if (deep > 0f) c = Color.Lerp(c, l.Back, deep); }

                // lines: how many texels away the nearest one is
                float slope = Mathf.Sqrt(gx * gx + gz * gz) * cell;   // height a texel
                if (slope > 1e-7f)
                {
                    float coast = Cover(Mathf.Abs(y) / slope, 0.75f);
                    if (coast > 0f && land == null) Blend(ref c, shore, coast);
                    else if (coast > 0f) Blend(ref c, dry || coast > 0f ? lineBold : lineSea, coast);
                    else if (dry ? l.LandLines : l.SeaLines)
                    {
                        if (dry)
                        {
                            float at = metres / l.ContourM, near = Mathf.Round(at), apart = l.ContourM / mpu / slope;
                            if (near >= 1f)
                            {
                                bool bold = ((int)near) % 5 == 0;
                                float a = Cover(Mathf.Abs(at - near) * apart, bold ? 0.6f : 0.45f) * Mathf.Clamp01((apart * (bold ? 5f : 1f) - 4f) / 5f);
                                if (a > 0f) Blend(ref c, bold ? lineBold : lineLand, a);
                            }
                        }
                        else
                        {
                            float[] all = TerrainMath.SeaContoursFt;
                            float feet = -metres * 3.28084f, perTexel = slope * mpu * 3.28084f;
                            for (int i = 0; i < all.Length; i++)
                            {
                                float d = Mathf.Abs(feet - all[i]) / perTexel;
                                if (d > 1.6f) { if (all[i] > feet) break; continue; }
                                float gap = (i + 1 < all.Length ? all[i + 1] - all[i] : all[i]) / perTexel;
                                bool bold = i % 3 == 2;
                                float a = Cover(d, bold ? 0.6f : 0.45f) * Mathf.Clamp01((gap - 4f) / 5f);
                                if (a > 0f) Blend(ref c, bold ? lineDeep : lineSea, a);
                                break;
                            }
                        }
                    }
                }
                picture[o + x] = new Color32(Byte(c.r), Byte(c.g), Byte(c.b), 255);
            }
        });
        Give(shade);
        return picture;
    }

    /// <summary>The land's own colour between four points.</summary>
    private static Color On(in Look l, int row, float fy, double at)
    {
        int x = (int)Math.Floor(at);
        x = x < 0 ? 0 : x > l.GroundW - 2 ? l.GroundW - 2 : x;
        float fx = Mathf.Clamp01((float)(at - x));
        Color32 a = l.Ground[row + x], b = l.Ground[row + x + 1], c = l.Ground[row + l.GroundW + x], d = l.Ground[row + l.GroundW + x + 1];
        float ka = (1f - fx) * (1f - fy) / 255f, kb = fx * (1f - fy) / 255f, kc = (1f - fx) * fy / 255f, kd = fx * fy / 255f;
        return new Color(a.r * ka + b.r * kb + c.r * kc + d.r * kd, a.g * ka + b.g * kb + c.g * kc + d.g * kd, a.b * ka + b.b * kb + c.b * kc + d.b * kd, 1f);
    }

    /// <summary>Water by its depth, for land with its own colours: the bed shines through where it is shallow.</summary>
    private static Color[] Water(in Look l)
    {
        var t = new Color[LutSea];
        Color shallow = new Color(0.20f, 0.33f, 0.37f), open = new Color(0.085f, 0.165f, 0.24f), deep = new Color(0.055f, 0.105f, 0.155f);
        for (int i = 0; i < t.Length; i++)
        {
            float m = (i + 0.5f) * LutStep;
            Color c = m < 60f ? Color.Lerp(shallow, open, Mathf.SmoothStep(0f, 1f, m / 60f)) : Color.Lerp(open, deep, Mathf.SmoothStep(0f, 1f, (m - 60f) / 1500f));
            float bright = Mathf.Lerp(0.6f, 1f, l.Land);
            t[i] = new Color(c.r * bright, c.g * bright, c.b * bright, 1f);
        }
        return t;
    }

    /// <summary>How much of a texel a line covers whose middle is d texels away and which is half texels wide on each side.</summary>
    private static float Cover(float d, float half) => Mathf.Clamp01(half + 0.5f - d);

    private static void Blend(ref Color c, Color line, float a)
    {
        a *= line.a;
        c.r += (line.r - c.r) * a; c.g += (line.g - c.g) * a; c.b += (line.b - c.b) * a;
    }

    internal static byte Byte(float v) => (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));

    /// <summary>The colours of all heights on flat ground, a metre apart (the shading comes on top).</summary>
    private static Color[] Table(in Look l, bool dry)
    {
        var t = new Color[dry ? LutLand : LutSea];
        for (int i = 0; i < t.Length; i++)
        {
            float m = (i + 0.5f) * LutStep;
            // (flat ground, no light to add, no depth fade: TerrainMath's colour itself)
            Color c = TerrainMath.Colour(new Vector3(0f, dry ? m : -m, 0f), Vector3.up, l.Stepped, l.Topographic, 0f, 1f, Vector3.up, 0f, default, 1f, fade: false);
            if (dry && l.Land < 0.999f)
            {
                float gray = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f, colour = Mathf.Lerp(0.35f, 1f, l.Land), bright = Mathf.Lerp(0.3f, 1f, l.Land);
                c.r = (gray + (c.r - gray) * colour) * bright; c.g = (gray + (c.g - gray) * colour) * bright; c.b = (gray + (c.b - gray) * colour) * bright;
            }
            t[i] = c;
        }
        return t;
    }

    // ---- shadows ----

    /// <summary>
    /// How far each pair of texels lies in the shadow of what stands between it and the sun, 0 to 1 (w / 2 x n / 2). One sweep away from the light: each row knows how high the
    /// shadow of all rows before it reaches (TerrainMath.Shadow walks the way to the sun for every point: 64 steps each).
    /// </summary>
    private static float[] Shadows(float[] full, int fullW, int fullN, float fullCell, float mpu, Vector3 sun, float relief, int threads)
    {
        int w = fullW / 2, n = fullN / 2;
        float cell = fullCell * 2f;
        var shade = Take<float>(w * n);
        Vector2 dir = new Vector2(sun.x, sun.z);
        float flat = dir.magnitude;
        if (flat < 1e-4f) { Array.Clear(shade, 0, shade.Length); return shade; }
        dir /= flat;
        float rise = sun.y / flat / relief, bias = 3f / mpu, soft = cell * rise * 3f + bias;
        // walked along the axis the light runs more along; a step there moves this much along the other. The heights lie so that a row of them is worked out at once.
        bool byZ = Mathf.Abs(dir.y) >= Mathf.Abs(dir.x);
        int across = byZ ? w : n, along = byZ ? n : w;
        var h = Take<float>(w * n);
        Each(along, threads, m =>
        {
            for (int k = 0; k < across; k++)
            {
                int x = (byZ ? k : m) * 2, z = (byZ ? m : k) * 2, at = z * fullW + x;
                h[m * across + k] = (full[at] + full[at + 1] + full[at + fullW] + full[at + fullW + 1]) * 0.25f;
            }
        });
        float main = byZ ? dir.y : dir.x, side = (byZ ? dir.x : dir.y) / Mathf.Abs(main), step = cell / Mathf.Abs(main), fall = step * rise;
        int whole = Mathf.FloorToInt(side);
        float part = side - whole;
        var reach = Take<float>(w * n);                          // how high the shadow stands over each point
        for (int k = 0; k < along; k++)
        {
            int m = main > 0f ? along - 1 - k : k;               // from the side of the sun away from it
            int row = m * across, last = (main > 0f ? m + 1 : m - 1) * across;
            for (int s = 0; s < across; s++)
            {
                float top = NoHeight;
                if (k > 0)
                {
                    int a = s + whole;
                    float ta = a >= 0 && a < across ? reach[last + a] : NoHeight, tb = a + 1 >= 0 && a + 1 < across ? reach[last + a + 1] : NoHeight;
                    top = ta > -1e6f ? tb > -1e6f ? ta + (tb - ta) * part : ta : tb;
                    top -= fall;
                }
                float y = h[row + s], dark = 0f;
                if (y > -1e6f)
                {
                    float over = top - y - bias;
                    if (over > 0f) dark = over >= soft ? 1f : over / soft;
                    if (y > top) top = y;
                }
                reach[row + s] = top;
                shade[byZ ? row + s : s * w + m] = dark;
            }
        }
        Give(reach);
        Give(h);
        return shade;
    }

    // ---- roughness ----

    /// <summary>The slope of three layers of smooth noise at a place.</summary>
    internal static void Grain(float x, float z, out float gx, out float gz)
    {
        gx = gz = 0f;
        float size = 1f, strong = 1f;
        for (int i = 0; i < 3; i++)
        {
            Noise(x * size + i * 37.2f, z * size - i * 11.7f, out float a, out float b);
            gx += a * strong; gz += b * strong;
            size *= 2.07f; strong *= 0.72f;
        }
    }

    /// <summary>Slope of value noise (smooth steps between random corners).</summary>
    private static void Noise(float x, float z, out float gx, out float gz)
    {
        int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
        float fx = x - ix, fz = z - iz;
        float ux = fx * fx * (3f - 2f * fx), uz = fz * fz * (3f - 2f * fz), dx = 6f * fx * (1f - fx), dz = 6f * fz * (1f - fz);
        float a = Random(ix, iz), b = Random(ix + 1, iz), c = Random(ix, iz + 1), d = Random(ix + 1, iz + 1);
        gx = dx * (b - a + (a - b - c + d) * uz);
        gz = dz * (c - a + (a - b - c + d) * ux);
    }

    private static float Random(int x, int z)
    {
        unchecked
        {
            uint v = (uint)x * 374761393u + (uint)z * 668265263u;
            v = (v ^ (v >> 13)) * 1274126177u;
            return ((v ^ (v >> 16)) & 0xffff) / 65535f;
        }
    }

    /// <summary>Rows on several threads (one: in place).</summary>
    internal static void Each(int count, int threads, Action<int> row)
    {
        if (threads <= 1) { for (int i = 0; i < count; i++) row(i); return; }
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads }, row);
    }

    /// <summary>The picture at half, a quarter ... of its size, for where it is seen small or at a low angle.</summary>
    internal static Color32[][] Smaller(Color32[] picture, int w, int h, int threads)
    {
        int levels = 1;
        for (int s = Math.Max(w, h); s > 1; s >>= 1) levels++;
        var all = new Color32[levels][];
        all[0] = picture;
        for (int l = 1; l < levels; l++)
        {
            int fw = Mathf.Max(1, w >> (l - 1)), fh = Mathf.Max(1, h >> (l - 1)), tw = Mathf.Max(1, w >> l), th = Mathf.Max(1, h >> l);
            Color32[] a = all[l - 1], b = all[l] = Take<Color32>(tw * th);
            Each(th, tw * th > 40000 ? threads : 1, y =>
            {
                int y0 = Math.Min(fh - 1, y * 2) * fw, y1 = Math.Min(fh - 1, y * 2 + 1) * fw, o = y * tw;
                for (int x = 0; x < tw; x++)
                {
                    int x0 = Math.Min(fw - 1, x * 2), x1 = Math.Min(fw - 1, x * 2 + 1);
                    Color32 p = a[y0 + x0], q = a[y0 + x1], r = a[y1 + x0], s = a[y1 + x1];
                    b[o + x] = new Color32((byte)((p.r + q.r + r.r + s.r + 2) >> 2), (byte)((p.g + q.g + r.g + s.g + 2) >> 2), (byte)((p.b + q.b + r.b + s.b + 2) >> 2), 255);
                }
            });
        }
        return all;
    }
}
