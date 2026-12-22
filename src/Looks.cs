using System.Collections.Generic;
using UnityEngine;

namespace SensorView;

/// <summary>Where a look's lines and triangles go: the game's GL in the mod, a picture in tools/OfflineRender.</summary>
internal interface ILookSink
{
    void Line(Vector3 a, Vector3 b, Color ca, Color cb);
    void Tri(Vector3 a, Vector3 b, Vector3 c, Color col);
}

/// <summary>A sink that can fill a triangle with a colour per corner (the mod's deferred triangle batch, the offline raster).</summary>
internal interface ILookFill : ILookSink
{
    void TriV(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc);
}

/// <summary>
/// The pure geometry of Sensor View's looks: only UnityEngine math (Vector3, Color, Mathf), no game objects, no GL, no clock (time
/// is passed in). The mod draws them through a GL sink; tools/OfflineRender compiles this same file and draws them into PNG files,
/// so a look can be checked without the game. Keep it engine-free: anything that reads the game stays in the Scene* files.
/// </summary>
internal static class Looks
{
    // ---- helpers ------------------------------------------------------------------------------------------------------

    internal static float Hash(int n)
    {
        unchecked { uint x = (uint)n * 2654435761u; x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; return (x & 0xFFFFFF) / 16777216f; }
    }

    internal static Vector3 HashDir(int n)
    {
        float z = Hash(n) * 2f - 1f, t = Hash(n + 7) * Mathf.PI * 2f, r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
        return new Vector3(r * Mathf.Cos(t), z, r * Mathf.Sin(t));
    }

    internal static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);

    internal static void Seg(ILookSink s, Vector3 a, Vector3 b, Color col) => s.Line(a, b, col, col);

    /// <summary>A circle facing the camera (right / up).</summary>
    internal static void Circle(ILookSink s, Vector3 at, Vector3 right, Vector3 up, float r, Color col, int steps)
    {
        Vector3 prev = at + right * r;
        for (int k = 1; k <= steps; k++)
        {
            float t = k * Mathf.PI * 2f / steps;
            Vector3 next = at + (right * Mathf.Cos(t) + up * Mathf.Sin(t)) * r;
            s.Line(prev, next, col, col);
            prev = next;
        }
    }

    internal static void Diamond(ILookSink s, Vector3 at, Vector3 right, Vector3 up, float r, Color col)
    {
        Seg(s, at + up * r, at + right * r, col);
        Seg(s, at + right * r, at - up * r, col);
        Seg(s, at - up * r, at - right * r, col);
        Seg(s, at - right * r, at + up * r, col);
    }

    // ---- dashed outlines (torpedo search areas, wake homer ring; to-do 108) ----------------------------------------------

    /// <summary>Dash length for a shape of this radius / half width: the wake homer ring's (72 steps round, every other one drawn).</summary>
    internal static float DashFor(float radius) => Mathf.Max(radius, 1e-4f) * 2f * Mathf.PI / 72f;

    /// <summary>A closed path drawn as dashes of 'dash' world units with equal gaps, carried round corners.</summary>
    internal static void DashedLoop(ILookSink s, List<Vector3> pts, float dash, Color col, float alpha)
    {
        if (pts.Count < 2 || !(dash > 0f)) return;
        float perimeter = 0f;
        for (int i = 0; i < pts.Count; i++) perimeter += Vector3.Distance(pts[i], pts[(i + 1) % pts.Count]);
        if (!(perimeter > 0f) || float.IsInfinity(perimeter)) return;
        dash = Mathf.Max(dash, perimeter / 4000f);   // at most ~2000 dashes
        Color c = A(col, alpha);
        bool on = true;
        float left = dash;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 p = pts[i], q = pts[(i + 1) % pts.Count];
            float len = Vector3.Distance(p, q), t = 0f;
            for (int guard = 0; guard < 4096 && len - t > 1e-6f; guard++)
            {
                float step = Mathf.Min(len - t, left);
                if (on) s.Line(Vector3.Lerp(p, q, t / len), Vector3.Lerp(p, q, (t + step) / len), c, c);
                t += step;
                left -= step;
                if (left <= 1e-6f) { on = !on; left = dash; }
            }
        }
    }

    private static readonly List<Vector3> _border = new List<Vector3>();

    /// <summary>A flat rectangle from a to b, halfWidth either side along n: dashed border only.</summary>
    internal static void Band(ILookSink s, Vector3 a, Vector3 b, Vector3 n, float halfWidth, Color col)
    {
        _border.Clear();
        _border.Add(a + n * halfWidth);
        _border.Add(b + n * halfWidth);
        _border.Add(b - n * halfWidth);
        _border.Add(a - n * halfWidth);
        DashedLoop(s, _border, DashFor(halfWidth), col, 0.45f);
    }

    /// <summary>A flat capsule (a circle when a == b) of radius r: dashed outline only.</summary>
    internal static void Capsule(ILookSink s, Vector3 a, Vector3 b, float r, Color col)
    {
        Vector3 d = b - a;
        d.y = 0f;
        Vector3 dir = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.forward;
        Vector3 n = new Vector3(dir.z, 0f, -dir.x);
        const int steps = 36;
        _border.Clear();
        for (int i = 0; i <= steps; i++) { float ang = Mathf.PI * i / steps; _border.Add(b + (n * Mathf.Cos(ang) + dir * Mathf.Sin(ang)) * r); }
        for (int i = 0; i <= steps; i++) { float ang = Mathf.PI + Mathf.PI * i / steps; _border.Add(a + (n * Mathf.Cos(ang) + dir * Mathf.Sin(ang)) * r); }
        DashedLoop(s, _border, DashFor(r), col, 0.45f);
    }

    /// <summary>A flat ring of 72 steps, every other one drawn (the wake homer's reach ring).</summary>
    internal static void DashedRing(ILookSink s, Vector3 centre, float radius, Color col, float alpha)
    {
        const int steps = 72;
        Color c = A(col, alpha);
        Vector3 prev = centre + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float ang = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            if (i % 2 == 0) s.Line(prev, next, c, c);
            prev = next;
        }
    }

    // ---- ship chaff: the cumulus (to-do 109) ----------------------------------------------------------------------------

    private static readonly List<Vector3> _lumpC = new List<Vector3>();
    private static readonly List<float> _lumpR = new List<float>();

    /// <summary>
    /// A 3D cloud: 4 lumps per puff piled upwards (puffs null or empty: 6 round 'centre' at S), plus a crown lump, cut flat at the
    /// lowest puff, drawn as one outline - each lump's camera-facing circle where no other lump covers it, closed by one straight
    /// base line across the lumps' widest reach at the base plane. S = 1-sigma spread in world units.
    /// </summary>
    internal static void Cumulus(ILookSink s, List<Vector3> puffs, Vector3 centre, float S, int seed, Vector3 right, Vector3 up, Vector3 camPos, Color oc)
    {
        // ---- the lumps (one cloud: they ring the puffs' middle and always merge) ----
        _lumpC.Clear();
        _lumpR.Clear();
        bool havePuffs = puffs != null && puffs.Count > 0;
        int bases = havePuffs ? puffs.Count : 1;
        Vector3 mid = Vector3.zero;
        float baseY = float.MaxValue;
        for (int i = 0; i < bases; i++) { Vector3 p = havePuffs ? puffs[i] : centre; mid += p; baseY = Mathf.Min(baseY, p.y); }
        mid /= bases;
        float extent = 0f;
        if (havePuffs) for (int i = 0; i < bases; i++) { Vector3 d = puffs[i] - mid; d.y = 0f; extent = Mathf.Max(extent, d.magnitude); }
        float R = Mathf.Max(S * 1.2f, extent);
        Vector3 foot = new Vector3(mid.x, baseY, mid.z);
        for (int i = 0; i < 7; i++)
        {
            float t = i * Mathf.PI * 2f / 7f + Hash(seed + i) * 0.6f;
            Vector3 d = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
            if (havePuffs)
            {
                float best = 0f;
                for (int k = 0; k < bases; k++) { Vector3 e = puffs[k] - mid; e.y = 0f; best = Mathf.Max(best, Vector3.Dot(e, d)); }
                d *= Mathf.Clamp(best / Mathf.Max(R, 1e-6f), 0.5f, 1f);
            }
            float r = R * (0.45f + 0.15f * Hash(seed * 3 + i));
            _lumpC.Add(foot + d * (R * 0.55f) + Vector3.up * (r * (0.35f + 0.4f * Hash(seed * 5 + i))));
            _lumpR.Add(r);
        }
        for (int i = 0; i < 4; i++)
        {
            Vector3 d = HashDir(seed * 7 + i);
            d.y = 0f;
            float r = R * (0.5f + 0.15f * Hash(seed * 11 + i));
            _lumpC.Add(foot + d * (R * 0.25f) + Vector3.up * (R * (0.55f + 0.2f * Hash(seed * 13 + i))));
            _lumpR.Add(r);
        }
        // ---- one closed surface (no jumps, user: "make it a 3d cloud and just outline it"): a sphere mesh shaped by a smooth
        // radius - a squat rounded body plus a soft bulge toward each lump - then the bottom pressed flat ----
        Sphere();
        Vector3 o = foot + Vector3.up * (R * 0.3f);
        int nv = _uv.Count, nl = _lumpC.Count;
        _bumpDir.Clear();
        _bumpAmp.Clear();
        for (int j = 0; j < nl; j++)
        {
            Vector3 d = _lumpC[j] - o;
            float len = d.magnitude;
            if (len < 1e-6f) continue;
            _bumpDir.Add(d / len);
            _bumpAmp.Add((len + _lumpR[j]) - R * 0.75f);   // how far past the body this lump reaches
        }
        _cv.Clear();
        for (int v = 0; v < nv; v++)
        {
            Vector3 d = _uv[v];
            float body = R * 0.75f;
            float bump = 0f;
            for (int j = 0; j < _bumpDir.Count; j++)
            {
                float c = Mathf.Max(0f, Vector3.Dot(d, _bumpDir[j]));
                float w = c * c * c * c * c * c * c * c;   // a soft bulge, about 35 degrees wide
                bump = Mathf.Max(bump, _bumpAmp[j] * w);
            }
            Vector3 dir = new Vector3(d.x * 1.15f, d.y, d.z * 1.15f);   // a little wider than tall
            Vector3 p = o + dir * (body + bump);
            if (p.y < baseY) p.y = baseY;                                // the flat base
            _cv.Add(p);
        }
        // ---- the outline, traced in the view (user: "just outline it"): the mesh is filled into a small grid in screen terms, the grid
        // softened a little, and its 0.5 contour traced (marching squares) - only the outer edge can come out. The contour is placed
        // back in the world on a plane through the cloud facing the camera ----
        Vector3 fwd = Vector3.Cross(right, up);
        float z0 = Vector3.Dot(o - camPos, fwd);
        if (z0 <= 1e-4f) return;
        if (_sx.Length < nv) { _sx = new float[nv]; _sy = new float[nv]; }
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int v = 0; v < nv; v++)
        {
            Vector3 d = _cv[v] - camPos;
            float z = Vector3.Dot(d, fwd);
            if (z <= 1e-4f) return;   // the camera is in or behind the cloud
            _sx[v] = Vector3.Dot(d, right) / z;
            _sy[v] = Vector3.Dot(d, up) / z;
            x0 = Mathf.Min(x0, _sx[v]); x1 = Mathf.Max(x1, _sx[v]); y0 = Mathf.Min(y0, _sy[v]); y1 = Mathf.Max(y1, _sy[v]);
        }
        const int G = 120;
        float span = Mathf.Max(x1 - x0, y1 - y0) * 1.1f;
        if (!(span > 0f)) return;
        float gx0 = (x0 + x1) * 0.5f - span * 0.5f, gy0 = (y0 + y1) * 0.5f - span * 0.5f, cell = span / (G - 1);
        System.Array.Clear(_grid, 0, _grid.Length);
        int nf = _ut.Count / 3;
        for (int f = 0; f < nf; f++)
        {
            int ia = _ut[f * 3], ib = _ut[f * 3 + 1], ic = _ut[f * 3 + 2];
            float ax = (_sx[ia] - gx0) / cell, ay = (_sy[ia] - gy0) / cell, bx = (_sx[ib] - gx0) / cell, by = (_sy[ib] - gy0) / cell;
            float cx = (_sx[ic] - gx0) / cell, cy = (_sy[ic] - gy0) / cell;
            float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (Mathf.Abs(area) < 1e-9f) continue;
            int ix0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx)))), ix1 = Mathf.Min(G - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx))));
            int iy0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy)))), iy1 = Mathf.Min(G - 1, Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy))));
            for (int gy = iy0; gy <= iy1; gy++)
                for (int gx = ix0; gx <= ix1; gx++)
                {
                    float w0 = ((bx - gx) * (cy - gy) - (by - gy) * (cx - gx)) / area, w1 = ((cx - gx) * (ay - gy) - (cy - gy) * (ax - gx)) / area;
                    if (w0 >= -1e-4f && w1 >= -1e-4f && w0 + w1 <= 1.0001f) _grid[gy * G + gx] = 1f;
                }
        }
        for (int pass = 0; pass < 2; pass++)   // soften: 3x3 average, twice
        {
            for (int gy = 0; gy < G; gy++)
                for (int gx = 0; gx < G; gx++)
                {
                    float sum = 0f; int cnt = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = gx + dx, yy = gy + dy;
                            if (xx < 0 || yy < 0 || xx >= G || yy >= G) { cnt++; continue; }
                            sum += _grid[yy * G + xx]; cnt++;
                        }
                    _tmp[gy * G + gx] = sum / cnt;
                }
            System.Array.Copy(_tmp, _grid, G * G);
        }
        Vector3 W(float gx, float gy)
        {
            float x = gx0 + gx * cell, y = gy0 + gy * cell;
            return camPos + (fwd + right * x + up * y) * z0;
        }
        for (int gy = 0; gy < G - 1; gy++)
            for (int gx = 0; gx < G - 1; gx++)
            {
                float a00 = _grid[gy * G + gx], a10 = _grid[gy * G + gx + 1], a01 = _grid[(gy + 1) * G + gx], a11 = _grid[(gy + 1) * G + gx + 1];
                int code = (a00 > 0.5f ? 1 : 0) | (a10 > 0.5f ? 2 : 0) | (a11 > 0.5f ? 4 : 0) | (a01 > 0.5f ? 8 : 0);
                if (code == 0 || code == 15) continue;
                float T(float p, float q) => Mathf.Abs(q - p) < 1e-6f ? 0.5f : (0.5f - p) / (q - p);
                Vector3 eB = W(gx + T(a00, a10), gy), eR = W(gx + 1, gy + T(a10, a11)), eT = W(gx + T(a01, a11), gy + 1), eL = W(gx, gy + T(a00, a01));
                switch (code)
                {
                    case 1: case 14: s.Line(eL, eB, oc, oc); break;
                    case 2: case 13: s.Line(eB, eR, oc, oc); break;
                    case 3: case 12: s.Line(eL, eR, oc, oc); break;
                    case 4: case 11: s.Line(eR, eT, oc, oc); break;
                    case 6: case 9: s.Line(eB, eT, oc, oc); break;
                    case 7: case 8: s.Line(eL, eT, oc, oc); break;
                    case 5: s.Line(eL, eT, oc, oc); s.Line(eB, eR, oc, oc); break;
                    case 10: s.Line(eL, eB, oc, oc); s.Line(eR, eT, oc, oc); break;
                }
            }
    }

    private static float[] _sx = new float[0], _sy = new float[0];
    private static readonly float[] _grid = new float[120 * 120], _tmp = new float[120 * 120];

    private static readonly List<Vector3> _cv = new List<Vector3>();
    private static readonly List<Vector3> _bumpDir = new List<Vector3>();
    private static readonly List<float> _bumpAmp = new List<float>();
    // a unit icosphere (3 subdivisions: 642 points, 1280 faces) and its edges with their two faces, built once
    private static readonly List<Vector3> _uv = new List<Vector3>();
    private static readonly List<int> _ut = new List<int>();
    private static readonly List<(int v0, int v1, int f0, int f1)> _ue = new List<(int, int, int, int)>();

    private static void Sphere()
    {
        if (_uv.Count > 0) return;
        float g = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] iv =
        {
            new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
            new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
            new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
        };
        int[] it = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                     3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
        foreach (Vector3 v in iv) _uv.Add(v.normalized);
        var tris = new List<int>(it);
        for (int level = 0; level < 3; level++)
        {
            var mids = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mids.TryGetValue(key, out int i)) return i;
                _uv.Add(((_uv[a] + _uv[b]) * 0.5f).normalized);
                mids[key] = _uv.Count - 1;
                return _uv.Count - 1;
            }
            var next = new List<int>(tris.Count * 4);
            for (int t = 0; t < tris.Count; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            tris = next;
        }
        // outward winding: flip any face whose normal points inward
        for (int t = 0; t < tris.Count; t += 3)
        {
            Vector3 a = _uv[tris[t]], b = _uv[tris[t + 1]], c = _uv[tris[t + 2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) { int k = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = k; }
        }
        _ut.AddRange(tris);
        var owner = new Dictionary<long, (int v0, int v1, int f)>();
        for (int f = 0; f < tris.Count / 3; f++)
            for (int k = 0; k < 3; k++)
            {
                int a = tris[f * 3 + k], b = tris[f * 3 + (k + 1) % 3];
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (owner.TryGetValue(key, out var first)) _ue.Add((first.v0, first.v1, first.f, f));
                else owner[key] = (a, b, f);
            }
    }

    /// <summary>The towed decoy's mark at the cable end: an open pyramid, four edges from the tip spreading back along the cable
    /// ('trail' points back up the cable), no base. h = symbol size.</summary>
    internal static void TowedDecoyMark(ILookSink s, Vector3 end, Vector3 trail, float h, Color col)
    {
        Vector3 a = Vector3.Cross(trail, Vector3.up);
        if (a.sqrMagnitude < 1e-8f) a = Vector3.right;
        a.Normalize();
        Vector3 b = Vector3.Cross(trail, a).normalized;
        Vector3 back = end + trail * (h * 0.55f);
        float w = h * 0.25f;
        Seg(s, end, back + (a + b) * w, col);
        Seg(s, end, back + (a - b) * w, col);
        Seg(s, end, back + (-a + b) * w, col);
        Seg(s, end, back + (-a - b) * w, col);
    }

    // ---- aircraft chaff / flare bundle ------------------------------------------------------------------------------------

    internal static readonly Color FlareColor = new Color(1f, 0.59f, 0.24f, 1f);

    /// <summary>A smear of 28 twinkling dipole dots along 'vel' (L = smear half length), a dashed track through 'track' (where the
    /// flare has been) and the flare diamond while strength > 0.05. h = the symbol size here (world units).</summary>
    internal static void AirBundle(ILookSink s, Vector3 pos, Vector3 vel, List<Vector3> track, Vector3 right, Vector3 up, float h,
        float a, Color col, float strength, float L, int seed, float time)
    {
        Vector3 dir = vel.sqrMagnitude > 1e-10f ? vel.normalized : right;
        Vector3 fwd = Vector3.Cross(right, up);
        Vector3 side = Vector3.Cross(dir, fwd);
        side = side.sqrMagnitude > 1e-8f ? side.normalized : up;
        float W = L * 0.18f, dotLen = h * 0.035f;
        for (int k = 0; k < 28; k++)
        {
            float u = Hash(seed + k * 3) * 2f - 1f, v = Hash(seed + k * 3 + 1) * 2f - 1f;
            float tw = 0.5f + 0.5f * Mathf.Sin(time * 7f + k * 2.3f);
            Color dc = A(col, a * strength * tw);
            if (dc.a < 0.02f) continue;
            Vector3 p = pos + dir * (u * L) + side * (v * W);
            s.Line(p - right * dotLen, p + right * dotLen, dc, dc);
        }
        if (track != null)
        {
            Color fc = A(FlareColor, a * 0.45f * Mathf.Max(0.3f, strength));
            for (int i = 1; i < track.Count; i += 2) s.Line(track[i - 1], track[i], fc, fc);
        }
        if (strength > 0.05f) Diamond(s, pos, right, up, h * 0.3f, A(FlareColor, a * strength));
    }

    // ---- noisemakers and towed decoys -------------------------------------------------------------------------------------

    /// <summary>A noisemaker's bubbles: small circle outlines streaming out in every direction, rising a little, fading.</summary>
    internal static void Bubbles(ILookSink s, Vector3 at, int seed, Vector3 right, Vector3 up, float h, Color col, float time)
    {
        for (int k = 0; k < 22; k++)
        {
            float ph = Mathf.Repeat(time / (2.2f + Hash(seed + k) * 1.2f) + Hash(seed + k * 5 + 1), 1f);
            Vector3 p = at + HashDir(seed * 7 + k * 11) * (h * 2.4f * Mathf.Sqrt(ph)) + Vector3.up * (h * 0.3f * ph);
            Color bc = A(col, col.a * 0.8f * (1f - ph));
            if (bc.a < 0.02f) continue;
            Circle(s, p, right, up, h * (0.05f + 0.05f * ph), bc, 8);
        }
    }

    /// <summary>A towed decoy's wash: bubbles streaming out behind it (along 'away') in a ~24 degree cone, like a propeller's.</summary>
    internal static void WashCone(ILookSink s, Vector3 at, Vector3 away, int seed, Vector3 right, Vector3 up, float h, Color col, float time)
    {
        if (away.sqrMagnitude < 1e-10f) return;
        Vector3 dir = away.normalized;
        Vector3 a1 = Vector3.Cross(dir, Vector3.up);
        if (a1.sqrMagnitude < 1e-8f) a1 = Vector3.right;
        a1.Normalize();
        Vector3 b1 = Vector3.Cross(dir, a1).normalized;
        const float tanHalf = 0.45f;
        for (int k = 0; k < 20; k++)
        {
            float ph = Mathf.Repeat(time / (1.6f + Hash(seed + k) * 0.8f) + Hash(seed + k * 5 + 2), 1f);
            float L = h * 2.2f * ph, ang = Hash(seed + k * 9) * Mathf.PI * 2f, rad = Mathf.Sqrt(Hash(seed + k * 9 + 4));
            Vector3 p = at + dir * L + (a1 * Mathf.Cos(ang) + b1 * Mathf.Sin(ang)) * (tanHalf * L * rad) + Vector3.up * (h * 0.15f * ph);
            Color bc = A(col, col.a * 0.8f * (1f - ph));
            if (bc.a < 0.02f) continue;
            Circle(s, p, right, up, h * (0.04f + 0.04f * ph), bc, 8);
        }
    }

    // ---- soft beams: the glow shells' numbers (drawn by Scene.GlowHalo; here so tools/OfflineRender shows the same glow) ----------

    internal const int GlowShells = 10;
    internal const float ShellFloor = 0.4f;

    /// <summary>Shell k (1..GlowShells) is this many times the beam's radius: packed close to the beam, thinning outward.</summary>
    internal static float GlowScale(int k, float glowWidth) => GlowScale(k, glowWidth, GlowShells);

    /// <summary>As above with fewer shells (a beam small on screen, Scene.GlowHalo): the same reach, the same total glow.</summary>
    internal static float GlowScale(int k, float glowWidth, int shells)
    {
        float t = (float)k / shells;
        return 1f + (glowWidth - 1f) * t * t;
    }

    /// <summary>Each shell's alpha, from the beam's own alpha and the strength setting.</summary>
    internal static float GlowAlpha(float beamAlpha, float strength) => GlowAlpha(beamAlpha, strength, GlowShells);

    internal static float GlowAlpha(float beamAlpha, float strength, int shells) => beamAlpha * strength * 1.6f / shells;

    // Two discs along the projected cone describe its overlap with other halos. Sample away from the apex so that
    // a small shift of a missile nose doesn't disqualify two cones whose visible halos mostly coincide.
    internal readonly struct GlowFootprint
    {
        internal readonly Vector2 A, B;
        internal readonly float Ra, Rb;
        internal GlowFootprint(Vector2 a, float ra, Vector2 b, float rb) { A = a; Ra = ra; B = b; Rb = rb; }
    }

    internal static bool SameGlowFootprint(GlowFootprint a, GlowFootprint b)
    {
        return DiscOverlap(a.A, a.Ra, b.A, b.Ra) * DiscOverlap(a.B, a.Rb, b.B, b.Rb) >= 0.8f;
    }

    private static float DiscOverlap(Vector2 a, float ra, Vector2 b, float rb)
    {
        float wide = Mathf.Max(ra, rb);
        if (wide <= 0f) return 0f;
        // Fade the weight as the centres or sizes diverge. Crossing cones shouldn't dim each other end to end.
        float match = Mathf.Clamp01(1f - (a - b).sqrMagnitude / (wide * wide));
        return match * Mathf.Min(ra, rb) / wide;
    }

    /// <summary>A glow shell's vertex alpha at p: ShellFloor where the surface is edge-on to the camera (its outline, softened), 1
    /// where it faces the camera. The surface normal points away from the beam's axis (from a, length len), or from the end point.</summary>
    internal static float ShellFade(Vector3 p, Vector3 a, Vector3 axis, float len, Vector3 cam)
    {
        float h = Vector3.Dot(p - a, axis);
        Vector3 n = p - (a + axis * Mathf.Clamp(h, 0f, len));
        Vector3 v = cam - p;
        if (n.sqrMagnitude < 1e-12f || v.sqrMagnitude < 1e-12f) return 1f;
        float f = Mathf.Abs(Vector3.Dot(n.normalized, v.normalized));
        return ShellFloor + (1f - ShellFloor) * f * f * (3f - 2f * f);
    }

    // ---- fire: heat cells -------------------------------------------------------------------------------------------------

    /// <summary>
    /// One fire as heat cells, flame-shaped (redone 2026-11-11, user: "make a better fire look"; it was a flat block of squares):
    /// tongues of small cells, tallest in the middle, each licking up and down and swaying at its tip; white-yellow at the base,
    /// through the fire colour, to dark red at the tips, the cells shrinking as they cool. Sparks break off the top, and turn to
    /// smoke: growing, gray, fading as they drift up and downwind. boxes 3 / 5 / 8 = fire level (wider and taller).
    /// </summary>
    internal static void FireCells(ILookSink s, Vector3 at, int boxes, float seed, Vector3 right, Vector3 up, float cell, float rise, Color baseCol, float time)
    {
        Color core = new Color(1f, 0.96f, 0.72f, 1f), hot = new Color(1f, 0.8f, 0.3f, 1f), ember = new Color(0.85f, 0.16f, 0.04f, 1f), ash = new Color(0.47f, 0.49f, 0.51f, 1f);
        seed = Mathf.Repeat(seed, 64f);
        float c = cell * 0.6f;                                       // finer cells than the size the callers think in
        int half = Mathf.RoundToInt((1 + boxes / 3) / 0.6f), rows = 5 + boxes / 2;
        float gap = c * 0.1f, top = 0f;
        for (int gx = -half; gx <= half; gx++)
        {
            float shape = 1f - Mathf.Abs(gx) / (half + 1f);          // 1 in the middle, less to the sides
            float lick = 0.72f + 0.2f * Mathf.Sin(time * 5.3f + gx * 2.1f + seed) + 0.16f * Mathf.Sin(time * 9.1f - gx * 1.3f + seed * 3f);
            float h = rows * (0.25f * shape + 0.75f * shape * shape) * Mathf.Clamp(lick, 0.35f, 1.1f);   // this tongue's height now, in cells
            if (gx == 0) top = h * c;
            for (int gy = 0; gy < h; gy++)
            {
                float u = Mathf.Clamp01((gy + 0.5f) / Mathf.Max(h, 1f));               // 0 at the base, 1 at the tongue's tip
                float heat = u + (1f - shape) * 0.35f;                                  // the sides are cooler than the middle
                Color col = heat < 0.3f ? Color.Lerp(core, hot, heat / 0.3f) : heat < 0.7f ? Color.Lerp(hot, baseCol, (heat - 0.3f) / 0.4f)
                    : Color.Lerp(baseCol, ember, Mathf.Clamp01((heat - 0.7f) / 0.4f));
                float sway = Mathf.Sin(time * 3.1f + gy * 0.9f + gx * 0.6f + seed) * c * 0.12f * gy * u;
                Square(s, at + right * (gx * c + sway) + up * (gy * c + c * 0.5f), (c * 0.5f - gap) * (1f - 0.4f * u), right, up, A(col, 0.92f - 0.4f * u));
            }
        }
        int rising = boxes * 2;
        for (int k = 0; k < rising; k++)
        {
            float ph = Mathf.Repeat(time / (2.4f + Mathf.Repeat(k * 0.37f, 1f)) + k / (float)rising + seed, 1f);
            float x = (Mathf.Repeat(k * 0.618f + seed, 1f) * 2f - 1f) * half * c * 0.6f + Mathf.Sin(time * 1.3f + k) * c * 0.5f * ph;
            Vector3 q = at + up * (top * 0.8f + rise * ph) + right * (x + rise * 0.25f * ph);
            // a spark first (small, bright), then smoke (bigger, gray, faint)
            if (ph < 0.25f) Square(s, q, c * 0.2f, right, up, A(Color.Lerp(hot, baseCol, ph / 0.25f), 0.9f));
            else Square(s, q, c * (0.25f + 0.5f * ph), right, up, A(Color.Lerp(ember, ash, Mathf.Clamp01((ph - 0.25f) / 0.3f)), 0.5f * (1f - ph)));
        }
    }

    internal static void Square(ILookSink s, Vector3 c, float half, Vector3 right, Vector3 up, Color fill)
    {
        if (fill.a < 0.02f || half <= 0f) return;
        Vector3 r = right * half, u = up * half;
        Vector3 p1 = c - r - u, p2 = c + r - u, p3 = c + r + u, p4 = c - r + u;
        s.Tri(p1, p2, p3, fill);
        s.Tri(p1, p3, p4, fill);
    }

    // ---- the main view's marks (moved here 2026-11-12 so tools/OfflineRender draws them; Scene* call these) ----------------

    /// <summary>A triangle with a colour per corner, or one averaged colour where the sink cannot blend corners.</summary>
    internal static void TriV(ILookSink s, Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc)
    {
        if (s is ILookFill f) f.TriV(a, ca, b, cb, c, cc);
        else s.Tri(a, b, c, (ca + cb + cc) / 3f);
    }

    /// <summary>A line whose colour keeps col's rgb and fades from alpha aa to ab.</summary>
    internal static void Fade(ILookSink s, Vector3 a, Vector3 b, Color col, float aa, float ab) => s.Line(a, b, A(col, aa), A(col, ab));

    /// <summary>1 near the camera, 0 at its horizon (horizonUnits float.MaxValue: no horizon).</summary>
    internal static float Horizon(Vector3 p, Vector3 camPos, float horizonUnits)
    {
        if (horizonUnits >= float.MaxValue) return 1f;
        float dx = p.x - camPos.x, dz = p.z - camPos.z;
        float d = Mathf.Sqrt(dx * dx + dz * dz);
        return Mathf.Clamp01((horizonUnits - d) / (horizonUnits * 0.25f));
    }

    /// <summary>An arc facing the camera (right / up), 14 steps from angle from to to.</summary>
    internal static void Arc(ILookSink s, Vector3 center, Vector3 right, Vector3 up, float r, float from, float to, Color col)
    {
        const int steps = 14;
        Vector3 prev = center + right * (Mathf.Cos(from) * r) + up * (Mathf.Sin(from) * r);
        for (int i = 1; i <= steps; i++)
        {
            float t = Mathf.Lerp(from, to, i / (float)steps);
            Vector3 next = center + right * (Mathf.Cos(t) * r) + up * (Mathf.Sin(t) * r);
            Seg(s, prev, next, col);
            prev = next;
        }
    }

    internal static void Corner(ILookSink s, Vector3 c, Vector3 n1, Vector3 n2, float k, Color col)
    {
        Seg(s, c, Vector3.Lerp(c, n1, k), col);
        Seg(s, c, Vector3.Lerp(c, n2, k), col);
    }

    /// <summary>A contact mine: a ring with six horns (h = symbol size).</summary>
    internal static void Mine(ILookSink s, Vector3 p, Vector3 right, Vector3 up, float h, Color col)
    {
        Arc(s, p, right, up, h * 0.42f, 0f, Mathf.PI * 2f, col);
        for (int k = 0; k < 6; k++)
        {
            float ang = k * Mathf.PI / 3f;
            Vector3 dir = right * Mathf.Cos(ang) + up * Mathf.Sin(ang);
            Seg(s, p + dir * (h * 0.42f), p + dir * (h * 0.72f), col);
        }
    }

    /// <summary>A sonobuoy: a small diamond, and (hasAux) the line down to its hydrophone with a tick there.</summary>
    internal static void Buoy(ILookSink s, Vector3 p, Vector3 right, Vector3 up, float h, Color col, float a, bool hasAux, Vector3 aux)
    {
        Seg(s, p + up * (h * 0.5f), p + right * (h * 0.5f), col);
        Seg(s, p + right * (h * 0.5f), p - up * (h * 0.5f), col);
        Seg(s, p - up * (h * 0.5f), p - right * (h * 0.5f), col);
        Seg(s, p - right * (h * 0.5f), p + up * (h * 0.5f), col);
        if (!hasAux) return;
        Fade(s, p, aux, col, a * 0.6f, a * 0.6f);
        Seg(s, aux - right * (h * 0.25f), aux + right * (h * 0.25f), col);
    }

    /// <summary>Where a weapon ended: an X h each way.</summary>
    internal static void EndX(ILookSink s, Vector3 p, Vector3 right, Vector3 up, float h, Color col)
    {
        Seg(s, p - right * h - up * h, p + right * h + up * h, col);
        Seg(s, p - right * h + up * h, p + right * h - up * h, col);
    }

    /// <summary>The drop line from a contact to the sea surface (or the sea bed), with a tick at the foot.</summary>
    internal static void DropLine(ILookSink s, Vector3 p, Vector3 foot, Vector3 right, float h, Color col, float aTop, float aFoot, float aTick)
    {
        Fade(s, p, foot, col, aTop, aFoot);
        Vector3 fx = right * (h * 0.35f);
        Fade(s, foot - fx, foot + fx, col, aTick, aTick);
    }

    /// <summary>
    /// A symbol outline drawn dashed (military symbology: a dashed frame = an assumed / suspected position): along the path, 2.2
    /// canvas units drawn, 1.8 left out (the symbol is 22.5 canvas units across). The dash state is carried explicitly (no modulo on
    /// a running total): a step rounded to almost nothing could leave t unchanged and loop forever, which froze the game. Steps are
    /// floored and the loop is capped as well.
    /// </summary>
    internal static void DashedOutline(ILookSink s, List<Vector2> line, System.Func<float, float, Vector3> at, Color col)
    {
        const float on = 2.2f, off = 1.8f, minStep = 1e-3f;
        bool drawing = true;
        float left = on;
        for (int k = 1; k < line.Count; k++)
        {
            Vector2 p = line[k - 1], q = line[k];
            float len = Vector2.Distance(p, q);
            if (!(len > 1e-5f) || float.IsInfinity(len)) continue;
            float t = 0f;
            for (int guard = 0; guard < 256 && len - t > minStep; guard++)
            {
                float step = Mathf.Max(minStep, Mathf.Min(len - t, left));
                if (drawing)
                {
                    Vector2 a = Vector2.Lerp(p, q, t / len), b = Vector2.Lerp(p, q, Mathf.Min(1f, (t + step) / len));
                    Seg(s, at(a.x, a.y), at(b.x, b.y), col);
                }
                t += step;
                left -= step;
                if (left <= minStep) { drawing = !drawing; left = drawing ? on : off; }
            }
        }
    }

    /// <summary>
    /// The game's map symbol (Ntds polylines in canvas units) facing the camera: outline (dashed = assumed position), the letter
    /// ('T' torpedo, 'M' missile, 'o' the units' centre circle, ' ' none), the heading needle (needle = direction, zero = none) and
    /// the selection brackets in full. r = h * 0.8, the allied circle is 8 canvas units in radius.
    /// </summary>
    internal static void NtdsSymbol(ILookSink s, Vector3 p, Vector3 right, Vector3 up, float h, Color col, Color full,
                                    List<List<Vector2>> lines, char letter, bool dashed, Vector3 needle, bool selected)
    {
        float r = h * 0.8f;
        float k8 = r / 8f;
        Vector3 At(float x, float y) => p + right * ((x - Ntds.Centre) * k8) + up * ((Ntds.Centre - y) * k8);
        if (lines != null)
            foreach (var line in lines)
            {
                if (dashed) { DashedOutline(s, line, At, col); continue; }
                for (int k = 1; k < line.Count; k++) Seg(s, At(line[k - 1].x, line[k - 1].y), At(line[k].x, line[k].y), col);
            }
        if (letter == 'T')
        {
            Seg(s, At(8.25f, 7.75f), At(14.25f, 7.75f), col);
            Seg(s, At(11.25f, 7.75f), At(11.25f, 14.75f), col);
        }
        else if (letter == 'M')
        {
            Seg(s, At(7.75f, 14.75f), At(7.75f, 7.75f), col);
            Seg(s, At(7.75f, 7.75f), At(11.25f, 12f), col);
            Seg(s, At(11.25f, 12f), At(14.75f, 7.75f), col);
            Seg(s, At(14.75f, 7.75f), At(14.75f, 14.75f), col);
        }
        else if (letter == 'o')
        {
            // the game's centre dot is a filled 3 x 3 circle; one ring only, a second inner ring merged into a blob at symbol size
            Arc(s, At(11.5f, 11.5f), right, up, 1.5f * k8, 0f, Mathf.PI * 2f, col);
        }
        if (needle.sqrMagnitude > 1e-12f) Seg(s, p, p + needle.normalized * (r * 1.5f), col);
        if (selected) Brackets(s, p, right, up, h * BracketScale, full);
    }

    /// <summary>Half the selection box as a multiple of the symbol size h: 22.5 of the symbol's canvas units across, as on the game's map.</summary>
    internal const float BracketScale = 11.25f * 0.1f;

    /// <summary>The selected unit's marker, as the game's map has it (its unit icon's Path, sharedassets1: "M 0 0 L 7.5 0 M 15 0 L 22.5 0 ..."):
    /// four corners whose arms are a third of the box's side. In the unit's colour: the game's own is black, which the dark view swallows.</summary>
    internal static void Brackets(ILookSink s, Vector3 p, Vector3 right, Vector3 up, float half, Color col)
    {
        Vector3 a1 = p + (-right + up) * half, a2 = p + (right + up) * half, a3 = p + (right - up) * half, a4 = p + (-right - up) * half;
        const float k = 1f / 3f;
        Corner(s, a1, a2, a4, k, col); Corner(s, a2, a1, a3, k, col); Corner(s, a3, a2, a4, k, col); Corner(s, a4, a1, a3, k, col);
    }

    /// <summary>Strict fair: the uncertainty ring's radius as a multiple of the symbol size h (just clear of the symbol's outline).</summary>
    internal const float UncertainRingScale = 1.45f;

    /// <summary>Strict fair: the uncertainty ring's colour - a thin pale yellow, apart from the Unknown side's stronger yellow.</summary>
    internal static readonly Color UncertainRingColor = new Color(1f, 0.93f, 0.45f, 0.55f);

    /// <summary>
    /// Strict fair (user 2026-12-17): a thin circle round the symbol of a track whose position is only estimated (bearing / ESM only, or
    /// with the game's contact ellipse) - the look of the map's contact ellipse, but a fixed screen size so it never clutters.
    /// </summary>
    internal static void UncertainRing(ILookSink s, Vector3 p, Vector3 right, Vector3 up, float h, Color col)
    {
        const int steps = 40;
        float r = h * UncertainRingScale;
        Vector3 prev = p + right * r;
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 cur = p + right * (Mathf.Cos(a) * r) + up * (Mathf.Sin(a) * r);
            Seg(s, prev, cur, col);
            prev = cur;
        }
    }

    /// <summary>A fair-mode error ellipse, flat at the contact's height: major axis along compass heading (radians), semi axes ea / eb.</summary>
    internal static void Ellipse(ILookSink s, Vector3 p, float headingRad, float ea, float eb, Color col)
    {
        const int steps = 64;
        Vector3 major = new Vector3(Mathf.Sin(headingRad), 0f, Mathf.Cos(headingRad));
        Vector3 minor = new Vector3(major.z, 0f, -major.x);
        Vector3 prev = p + major * ea;
        for (int i = 1; i <= steps; i++)
        {
            float t = i * (2f * Mathf.PI / steps);
            Vector3 next = p + major * (Mathf.Cos(t) * ea) + minor * (Mathf.Sin(t) * eb);
            Seg(s, prev, next, col);
            prev = next;
        }
    }

    /// <summary>Range rings on the sea round rc (every fifth brighter) and bearing ticks every 30 degrees, fading at the horizon.</summary>
    internal static void RangeRings(ILookSink s, Vector3 rc, float spacing, int half, Color col, Vector3 camPos, float horizonUnits)
    {
        for (int ring = 1; ring <= half; ring++)
        {
            float radius = ring * spacing;
            const int steps = 96;
            Vector3 prev = rc + new Vector3(radius, 0f, 0f);
            for (int k = 1; k <= steps; k++)
            {
                float ang = k * Mathf.PI * 2f / steps;
                Vector3 next = rc + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                float a = (ring % 5 == 0 ? 0.55f : 0.30f) * Horizon(next, camPos, horizonUnits);
                Fade(s, prev, next, col, a, a);
                prev = next;
            }
        }
        for (int deg = 0; deg < 360; deg += 30)
        {
            float ang = deg * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
            Fade(s, rc + dir * (spacing * 0.5f), rc + dir * (half * spacing), col, 0.18f, 0.05f);
        }
    }

    /// <summary>A radar's range ring (dashed: every other pair of its 120 steps), fading at the horizon.</summary>
    internal static void SensorRing(ILookSink s, Vector3 centre, float radius, bool dashed, Color col, Vector3 camPos, float horizonUnits)
    {
        const int steps = 120;
        Vector3 prev = centre + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float ang = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            if (!dashed || (i / 2) % 2 == 0)
            {
                float a = 0.45f * Horizon(next, camPos, horizonUnits);
                Fade(s, prev, next, col, a, a);
            }
            prev = next;
        }
    }

    /// <summary>The thermocline grid at height y round centre: 8 cells across, snapped to spacing, faint fill. Returns its label corner.</summary>
    internal static Vector3 LayerGrid(ILookSink s, Vector3 centre, float y, float spacing, Color col)
    {
        float half = spacing * 4f;
        float cx = Mathf.Round(centre.x / spacing) * spacing, cz = Mathf.Round(centre.z / spacing) * spacing;
        for (int i = -4; i <= 4; i++)
        {
            float a = (i == -4 || i == 4) ? 0.45f : 0.18f;
            Fade(s, new Vector3(cx + i * spacing, y, cz - half), new Vector3(cx + i * spacing, y, cz + half), col, a, a);
            Fade(s, new Vector3(cx - half, y, cz + i * spacing), new Vector3(cx + half, y, cz + i * spacing), col, a, a);
        }
        Vector3 c00 = new Vector3(cx - half, y, cz - half), c10 = new Vector3(cx + half, y, cz - half);
        Vector3 c11 = new Vector3(cx + half, y, cz + half), c01 = new Vector3(cx - half, y, cz + half);
        Color f = A(col, 0.05f);
        TriV(s, c00, f, c10, f, c11, f);
        TriV(s, c00, f, c11, f, c01, f);
        return c01;
    }

    /// <summary>A bearing-only track's fan on the sea: edges, centre line, far arc and a fill fading outwards.</summary>
    internal static void BearingFan(ILookSink s, Vector3 origin, float headingDeg, float widthDeg, float range, Color col)
    {
        float half = widthDeg * 0.5f * Mathf.Deg2Rad, mid = headingDeg * Mathf.Deg2Rad;
        Vector3 Dir(float a) => new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
        Vector3 left = origin + Dir(mid - half) * range, right = origin + Dir(mid + half) * range;
        Fade(s, origin, left, col, 0.6f, 0.15f);
        Fade(s, origin, right, col, 0.6f, 0.15f);
        Fade(s, origin, origin + Dir(mid) * range, col, 0.35f, 0.05f);
        const int steps = 12;
        Vector3 prev = left;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 next = origin + Dir(mid - half + 2f * half * i / steps) * range;
            Fade(s, prev, next, col, 0.15f, 0.15f);
            TriV(s, origin, A(col, 0.10f), prev, A(col, 0.02f), next, A(col, 0.02f));
            prev = next;
        }
    }

    /// <summary>
    /// One ship's wake band through its bubbles (pos / life from the stern back, newest first; life 1 = new, 0 = gone): a border each
    /// side, a faint fill, a tick per bubble, an end line; it starts one beam wide and spreads to three as the bubbles age. pingPong:
    /// the swing lines of a wake-homing torpedo on it (swing either side, in pingCol).
    /// </summary>
    internal static void Wake(ILookSink s, List<Vector3> pos, List<float> lifeOf, Vector3 forward, float beam, bool pingPong, float swing,
                              Color col, Color pingCol, Vector3 camPos, float horizonUnits)
    {
        Vector3 prevL = default, prevR = default, prevPL = default, prevPR = default;
        float prevA = 0f;
        int n = pos.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = pos[i];
            Vector3 dir = i + 1 < n ? pos[i + 1] - p : p - pos[i - 1 < 0 ? 0 : i - 1];
            if (i > 0 && i + 1 < n) dir = pos[i + 1] - pos[i - 1];
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) dir = forward;
            dir.Normalize();
            Vector3 nrm = new Vector3(dir.z, 0f, -dir.x);
            float life = lifeOf[i];
            float half = beam * 0.5f * (1f + 2f * (1f - life));
            Vector3 l = p + nrm * half, r = p - nrm * half;
            float a = col.a * (0.15f + 0.75f * life) * Horizon(p, camPos, horizonUnits);
            if (i > 0)
            {
                Fade(s, prevL, l, col, prevA, a);
                Fade(s, prevR, r, col, prevA, a);
                TriV(s, prevL, A(col, prevA * 0.12f), l, A(col, a * 0.12f), r, A(col, a * 0.12f));
                TriV(s, prevL, A(col, prevA * 0.12f), r, A(col, a * 0.12f), prevR, A(col, prevA * 0.12f));
            }
            if (i == n - 1) Fade(s, l, r, col, a, a);
            if (i > 0) Fade(s, p - nrm * (half * 0.35f), p + nrm * (half * 0.35f), col, a, a);   // the bubble itself: what the torpedo homes on
            if (pingPong && i > 0)
            {
                Vector3 pl = p + nrm * swing, pr = p - nrm * swing;
                Fade(s, prevPL, pl, pingCol, 0.45f, 0.45f);
                Fade(s, prevPR, pr, pingCol, 0.45f, 0.45f);
                prevPL = pl;
                prevPR = pr;
            }
            else if (pingPong)
            {
                prevPL = p + nrm * swing;
                prevPR = p - nrm * swing;
            }
            prevL = l;
            prevR = r;
            prevA = a;
        }
    }

    /// <summary>
    /// A dashed line whose dashes keep the same size on screen (4 px dash, 4 px gap; density 2 = twice as many), cut along its
    /// projection and mapped back onto the 3D line (perspective-correct), only over the part on screen; the pattern is fixed to a's
    /// point on screen. flow +1 / -1: dashes move from a to b / b to a at flowPx pixels a second (time = the clock in seconds).
    /// wppScale = world units per pixel at depth 1.
    /// </summary>
    internal static void ScreenDashed(ILookSink s, Vector3 a, Vector3 b, Color col, float alpha, Vector3 camPos, Vector3 fwd, Vector3 right, Vector3 up,
                                      float near, float pixelWidth, float pixelHeight, float wppScale, float density, int flow, float time, float flowPx)
    {
        density = Mathf.Clamp(density, 0.25f, 4f);
        float period = 8f / density;
        float za = Vector3.Dot(a - camPos, fwd), zb = Vector3.Dot(b - camPos, fwd);
        if (!(za >= near || zb >= near)) return;
        Vector3 a0 = a, b0 = b;
        if (za < near) a0 = Vector3.LerpUnclamped(a, b, (near - za) / (zb - za));
        else if (zb < near) b0 = Vector3.LerpUnclamped(a, b, (near - za) / (zb - za));
        float za0 = Mathf.Max(near, Vector3.Dot(a0 - camPos, fwd)), zb0 = Mathf.Max(near, Vector3.Dot(b0 - camPos, fwd));
        Vector2 Screen(Vector3 p, float z) { Vector3 r = p - camPos; return new Vector2(Vector3.Dot(r, right), Vector3.Dot(r, up)) / (z * wppScale); }
        Vector2 sa = Screen(a0, za0), sb = Screen(b0, zb0);
        float L = (sb - sa).magnitude;
        if (!(L > 0.5f) || float.IsInfinity(L)) return;
        Vector2 dir = (sb - sa) / L;
        float u0 = 0f, u1 = L;
        float hw = pixelWidth * 0.5f + 2f * period + 8f, hh = pixelHeight * 0.5f + 2f * period + 8f;
        bool Clip(float p, float q)
        {
            if (Mathf.Abs(p) < 1e-9f) return q >= 0f;
            float r = q / p;
            if (p < 0f) { if (r > u1) return false; if (r > u0) u0 = r; }
            else { if (r < u0) return false; if (r < u1) u1 = r; }
            return true;
        }
        if (!(Clip(-dir.x, sa.x + hw) && Clip(dir.x, hw - sa.x) && Clip(-dir.y, sa.y + hh) && Clip(dir.y, hh - sa.y)) || u1 <= u0) return;
        Vector3 At(float u) { float t = u / L; return Vector3.LerpUnclamped(a0, b0, t * za0 / ((1f - t) * zb0 + t * za0)); }
        float offset = flow == 0 ? 0f : Mathf.Repeat(flow * time * flowPx, period);
        float first = offset + Mathf.Floor((u0 - offset) / period) * period;
        Color c = A(col, alpha);
        for (int k = 0; k < 4000; k++)
        {
            float d0 = first + k * period;
            if (d0 >= u1) break;
            float d1 = Mathf.Min(d0 + period * 0.5f, u1);
            d0 = Mathf.Max(d0, u0);
            if (d1 > d0) s.Line(At(d0), At(d1), c, c);
        }
    }

    /// <summary>A disk of radius at distance along axis from apex (20 steps), with a spoke back to the apex every spokeEvery steps.</summary>
    internal static void Disk(ILookSink s, Vector3 apex, Vector3 axis, float distance, float radius, Color col, float alpha, int spokeEvery)
    {
        Vector3 u = Vector3.Cross(axis, Vector3.up);
        if (u.sqrMagnitude < 1e-4f) u = Vector3.right;
        u.Normalize();
        Vector3 v = Vector3.Cross(axis, u);
        Vector3 centre = apex + axis * distance;
        const int steps = 20;
        Vector3 prev = centre + u * radius;
        for (int i = 1; i <= steps; i++)
        {
            float t = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + (u * Mathf.Cos(t) + v * Mathf.Sin(t)) * radius;
            Fade(s, prev, next, col, alpha, alpha);
            if (i % spokeEvery == 0) Fade(s, apex, next, col, alpha, alpha * 0.3f);
            prev = next;
        }
    }

    /// <summary>A flat ring on the sea (96 steps).</summary>
    internal static void FlatRing(ILookSink s, Vector3 centre, float radius, Color col, float alpha)
    {
        const int steps = 96;
        Vector3 prev = centre + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float ang = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            Fade(s, prev, next, col, alpha, alpha);
            prev = next;
        }
    }

    /// <summary>
    /// A track's trail: a line through its stored points (pos / time, oldest first) and on to where it is drawn now (current), each
    /// end's alpha = strength x (1 - age / keep), so it fades out over keep seconds.
    /// </summary>
    internal static void Trail(ILookSink s, List<Vector3> pos, List<double> time, Vector3 current, double now, float keep, Color col, float strength)
    {
        int count = pos.Count;
        if (count == 0) return;
        Vector3 prev = pos[0];
        for (int k = 1; k <= count; k++)
        {
            Vector3 next = k < count ? pos[k] : current;
            double tk = k < count ? time[k] : now;
            float a0 = strength * Mathf.Clamp01(1f - (float)((now - time[k - 1]) / keep));
            float a1 = strength * Mathf.Clamp01(1f - (float)((now - tk) / keep));
            if (a0 > 0.005f || a1 > 0.005f) s.Line(prev, next, A(col, a0), A(col, a1));
            prev = next;
        }
    }

    // ---- explosions (Explosions.cs) ------------------------------------------------------------------------------------------

    /// <summary>A blast's growth: fast at first, easing to full (t 0..1 of its life).</summary>
    internal static float BlastEase(float t) { float u = 1f - t; return 1f - u * u * u; }

    /// <summary>A blast sphere's opacity at t of its life (opacity = [Display] ExplosionOpacity, 0.35 for smoke).</summary>
    internal static float BlastAlpha(float t, float opacity) => opacity * Mathf.Pow(1f - t, 1.5f);

    /// <summary>The unit sphere the blasts are drawn with (segments round, rings top to bottom).</summary>
    internal static void SphereMesh(int segments, int rings, List<Vector3> vertices, List<int> triangles)
    {
        for (int y = 0; y <= rings; y++)
        {
            float phi = Mathf.PI * y / rings;
            for (int x = 0; x <= segments; x++)
            {
                float theta = 2f * Mathf.PI * x / segments;
                vertices.Add(new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta)));
            }
        }
        int stride = segments + 1;
        for (int y = 0; y < rings; y++)
            for (int x = 0; x < segments; x++)
            {
                int a = y * stride + x, b = a + stride;
                triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
            }
    }

    /// <summary>
    /// A splash at t of its life: a ring of radius r spreading on the sea and the water column (full = the blast's full radius)
    /// rising and falling back, fading out.
    /// </summary>
    internal static void Splash(ILookSink s, Vector3 centre, float r, float full, float t, Color col)
    {
        Color c = A(col, 0.9f * (1f - t));
        const int steps = 32;
        Vector3 prev = centre + new Vector3(r, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            s.Line(prev, next, c, c);
            prev = next;
        }
        float column = full * 2.5f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.6f));
        s.Line(centre, centre + Vector3.up * column, c, c);
    }

    // ---- units (SceneUnits.cs) ---------------------------------------------------------------------------------------------

    /// <summary>Two rings spreading out from a decoy and fading, 1.4 s a cycle (seed 0..1 sets the phase).</summary>
    internal static void Pulse(ILookSink s, Vector3 pos, Vector3 right, Vector3 up, float h, Color col, float seed, float time)
    {
        for (int k = 0; k < 2; k++)
        {
            float ph = Mathf.Repeat(time / 1.4f + seed + k * 0.5f, 1f);
            Arc(s, pos, right, up, h * (0.68f + 1.7f * ph), 0f, Mathf.PI * 2f, A(col, 0.85f * (1f - ph) * (1f - ph)));
        }
    }

    /// <summary>
    /// The stand-in cavitation behind a propeller (units with no game effect): 12 bubbles, each born on a fresh spot of the disc
    /// (radius propRadius, across side / lift), carried about four diameters aft and rising a little, growing and fading, ~1.8 s a life.
    /// </summary>
    internal static void CavitationPlume(ILookSink s, Vector3 at, float propRadius, Vector3 aft, Vector3 side, Vector3 lift, int seed,
                                         Vector3 right, Vector3 up, Color baseCol, float now)
    {
        float length = propRadius * 2f * 4f;
        const int count = 12;
        const float period = 1.8f;
        for (int i = 0; i < count; i++)
        {
            float h1 = Hash(seed + i * 3), h2 = Hash(seed + i * 3 + 1), h3 = Hash(seed + i * 3 + 2);
            float cyc = now / (period * (0.8f + 0.4f * h1)) + h2;
            float age = cyc - Mathf.Floor(cyc);
            int gen = Mathf.FloorToInt(cyc);
            float ang = Hash(seed + i * 13 + gen * 101) * Mathf.PI * 2f;
            float rad = Mathf.Sqrt(Hash(seed + i * 17 + gen * 59));
            Vector3 across = side * Mathf.Cos(ang) + lift * Mathf.Sin(ang);
            Vector3 p = at + across * (propRadius * 0.8f * rad) + aft * (length * Mathf.Pow(age, 0.8f)) + Vector3.up * (propRadius * 0.6f * age * (0.5f + h3));
            float fadeIn = Mathf.Clamp01(age / 0.08f);
            Color bc = A(baseCol, 0.4f * fadeIn * (1f - age) * (1f - age));
            if (bc.a < 0.02f) continue;
            float r = propRadius * (0.18f + 0.22f * age) * (0.75f + 0.5f * h3);
            Circle(s, p, right, up, r, bc, 10);
        }
    }

    // ---- rounds (Rounds.cs) ---------------------------------------------------------------------------------------------------

    private static void Quad(ILookSink s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
    {
        TriV(s, a, ca, b, cb, c, cc);
        TriV(s, a, ca, c, cc, d, cd);
    }

    /// <summary>
    /// A tracer / shell glow: a soft ellipse streak whose leading end is at pos, trailing len back along dir, half wide across side.
    /// A bright core band (split along its centre so the centre is brightest), mid lines, and soft outer bands fading to nothing,
    /// brightness falling to both ends (the glow texture's falloff). steps = segments along it.
    /// </summary>
    internal static void Tracer(ILookSink s, Vector3 pos, Vector3 dir, Vector3 side, float len, float half, Color col, int steps)
    {
        Color core = Color.Lerp(col, Color.white, 0.6f);
        Color edge = A(col, 0f);
        Vector3 pc = default, pm1 = default, pm2 = default, pe1 = default, pe2 = default;
        float pa = 0f;
        for (int i = 0; i <= steps; i++)
        {
            float u = -1f + 2f * i / steps;
            float shape = Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));
            float a = Mathf.Pow(1f - u * u, 1.5f);
            Vector3 c = pos + dir * (0.5f * len * (u - 1f));
            Vector3 m1 = c + side * (0.45f * half * shape), m2 = c - side * (0.45f * half * shape);
            Vector3 e1 = c + side * (half * shape), e2 = c - side * (half * shape);
            if (i > 0)
            {
                Color c0 = A(core, col.a * pa), c1 = A(core, col.a * a), m0 = A(col, col.a * pa * 0.55f), mm = A(col, col.a * a * 0.55f);
                Quad(s, pm1, pc, c, m1, m0, c0, c1, mm);
                Quad(s, pc, pm2, m2, c, c0, m0, mm, c1);
                Quad(s, pe1, pm1, m1, e1, edge, m0, mm, edge);
                Quad(s, pm2, pe2, e2, m2, m0, edge, edge, mm);
            }
            pc = c; pm1 = m1; pm2 = m2; pe1 = e1; pe2 = e2; pa = a;
        }
    }

    // ---- tow ends (SceneCables.cs) ---------------------------------------------------------------------------------------------
    // t = the way the cable trails at its end as seen on the screen, nrm = across it on the screen, h = mark size.

    /// <summary>Towed array: a circle the cable runs into, its near edge on the cable end.</summary>
    internal static void ArrayMark(ILookSink s, Vector3 end, Vector3 t, Vector3 nrm, float h, Color col)
    {
        float r = h * 0.4f;
        Arc(s, end + t * r, t, nrm, r, 0f, Mathf.PI * 2f, col);
    }

    /// <summary>MAD bird: a stadium (long body, round ends) lying along t from the cable end.</summary>
    internal static void MadMark(ILookSink s, Vector3 end, Vector3 t, Vector3 nrm, float h, Color col)
    {
        float r = h * 0.16f, straight = h * 0.45f;
        Vector3 a = end + t * r, b = a + t * straight;
        Color c = A(col, 1f);
        Seg(s, a + nrm * r, b + nrm * r, c);
        Seg(s, a - nrm * r, b - nrm * r, c);
        const int steps = 10;
        for (int k = 0; k < steps; k++)
        {
            float u0 = Mathf.PI * k / steps, u1 = Mathf.PI * (k + 1) / steps;
            Seg(s, b + nrm * (r * Mathf.Cos(u0)) + t * (r * Mathf.Sin(u0)), b + nrm * (r * Mathf.Cos(u1)) + t * (r * Mathf.Sin(u1)), c);
            Seg(s, a + nrm * (r * Mathf.Cos(u0)) - t * (r * Mathf.Sin(u0)), a + nrm * (r * Mathf.Cos(u1)) - t * (r * Mathf.Sin(u1)), c);
        }
    }

    /// <summary>VDS body: a flat triangle parallel to the sea, tip on the cable end, base h * 0.9 back along back (flat, unit).</summary>
    internal static void VdsMark(ILookSink s, Vector3 end, Vector3 back, float h, Color col)
    {
        Vector3 side = Vector3.Cross(Vector3.up, back);
        Vector3 baseMid = end + back * (h * 0.9f);
        Vector3 c1 = baseMid + side * (h * 0.45f), c2 = baseMid - side * (h * 0.45f);
        Color c = A(col, 1f);
        Seg(s, end, c1, c);
        Seg(s, end, c2, c);
        Seg(s, c1, c2, c);
    }

    /// <summary>Dipping sonar: a stadium hanging on the cable, the cable at its top.</summary>
    internal static void DippingMark(ILookSink s, Vector3 end, Vector3 t, Vector3 nrm, float h, Color col)
    {
        float r = h * 0.28f, len = h * 1.1f;
        Vector3 top = end + t * r, bottom = end + t * (len - r);
        Color c = A(col, 1f);
        Arc(s, top, t, nrm, r, Mathf.PI * 0.5f, Mathf.PI * 1.5f, col);
        Arc(s, bottom, t, nrm, r, -Mathf.PI * 0.5f, Mathf.PI * 0.5f, col);
        Seg(s, top + nrm * r, bottom + nrm * r, c);
        Seg(s, top - nrm * r, bottom - nrm * r, c);
    }
}
