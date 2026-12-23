using System;
using System.Collections.Generic;

namespace SensorView;

/// <summary>
/// To-do 125: shape rules that find where a unit's tracking sensor sits, from its model alone - no per-aircraft or per-weapon lists.
/// Unity-free on purpose (plain floats, the unit's own axes: x right, y up, z forward), so the same file is compiled and checked
/// offline against the harvested game models (shape125 repo, tools/shapecore-test). Radome.cs fills a <see cref="ShapeModel"/> from
/// the unit's readable meshes and calls in.
/// Rules (ported from shape125 tools/score.py + seeker_point.py, scored 2026-12-16):
/// - Seeker (missiles, torpedoes but not wake-homing ones): the main body's radius from edge crossings (median outline distance, so
///   fins barely count); tip = first section over 8 % of the body radius (probes skipped); the seeker sits where the nose first
///   reaches 90 % of the body radius (radome / dome base, or a torpedo's flat face).
/// - Weapons radar (aircraft whose radar has target / weapon channels): 1 a part named radar / radome / dome on the body; 2 a big
///   round bulge under the front 31 % (>= 0.095 fuselage heights deep, >= 0.55 wide); 2b the front 50 %, >= 0.25 deep; 3 helicopters:
///   a bulge under the front 60 % (>= 0.05 deep, >= 0.3 wide); 4 the nose (Radome.NoseCore, unchanged).
/// - Built-in designator / tracker (the ini lists a laser designator or tracking infrared): 1 a named sensor part on the body;
///   2 a glass part under the front body; 3 a small part hanging under the front body; 4 radar-less nose: an angled face looking
///   forward-and-down (Su-25 window); 5 nose holds a radar: a short round bump under the front belly; 6 family average.
/// Nothing clear-cut: the family average (<see cref="Family"/>), never a guess.
/// </summary>
internal sealed class ShapePart
{
    internal string Name = "";
    internal bool Glass;
    internal bool Main;
    internal readonly List<float> X = new List<float>(), Y = new List<float>(), Z = new List<float>();
    internal readonly List<int> Tri = new List<int>();   // into X / Y / Z

    internal int Count => X.Count;
    internal float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

    internal void Box()
    {
        MinX = MinY = MinZ = float.MaxValue;
        MaxX = MaxY = MaxZ = float.MinValue;
        for (int i = 0; i < X.Count; i++)
        {
            if (X[i] < MinX) MinX = X[i]; if (X[i] > MaxX) MaxX = X[i];
            if (Y[i] < MinY) MinY = Y[i]; if (Y[i] > MaxY) MaxY = Y[i];
            if (Z[i] < MinZ) MinZ = Z[i]; if (Z[i] > MaxZ) MaxZ = Z[i];
        }
    }
}

/// <summary>A point the rules found: share of the length behind the tip, position in the unit's axes, start radius, and why.</summary>
internal struct ShapePick
{
    internal bool Ok;
    internal float X, Y, Z, Radius;
    internal float Share;
    internal string Rule;     // the step that decided it, for the log
    internal string Place;    // nose / belly / top / chin / bay / window ...
}

internal sealed class ShapeModel
{
    internal readonly List<ShapePart> Parts = new List<ShapePart>();
    internal ShapePart Body;          // the main body (fuselage / missile body)
    internal float ZMax, ZMin, L, CX;

    // unique edges of the main body, for sections
    private float[] _ax, _ay, _az, _bx, _by, _bz;

    /// <summary>Picks the main body (the longest part along z; most triangles on a tie) and measures it. False = nothing usable.</summary>
    internal bool Prepare(ShapePart mainHint = null)
    {
        Body = mainHint;
        foreach (ShapePart p in Parts)
        {
            p.Box();
            if (mainHint != null || p.Count < 3 || p.Glass || Rotor(p)) continue;
            float len = p.MaxZ - p.MinZ;
            if (Body == null || len > (Body.MaxZ - Body.MinZ) * 1.0001f
                || (len >= (Body.MaxZ - Body.MinZ) * 0.9999f && p.Tri.Count > Body.Tri.Count)) Body = p;
        }
        if (Body == null || Body.Tri.Count < 3) return false;
        Body.Main = true;
        ZMax = Body.MaxZ; ZMin = Body.MinZ; L = ZMax - ZMin;
        CX = 0.5f * (Body.MinX + Body.MaxX);
        if (L <= 0f) return false;
        var seen = new HashSet<long>();
        var ea = new List<int>(); var eb = new List<int>();
        List<int> t = Body.Tri;
        long nv = Body.X.Count;   // (key a * nv + b: with a << 32 | b the hash is a ^ b, nearly the same for all edges of neighbouring corners - 99 ms for a B-52, now 3)
        for (int k = 0; k + 2 < t.Count; k += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = t[k + e], b = t[k + (e + 1) % 3];
                if (a > b) { int s = a; a = b; b = s; }
                if (seen.Add(a * nv + b)) { ea.Add(a); eb.Add(b); }
            }
        int n = ea.Count;
        _ax = new float[n]; _ay = new float[n]; _az = new float[n]; _bx = new float[n]; _by = new float[n]; _bz = new float[n];
        for (int i = 0; i < n; i++)
        {
            _ax[i] = Body.X[ea[i]]; _ay[i] = Body.Y[ea[i]]; _az[i] = Body.Z[ea[i]];
            _bx[i] = Body.X[eb[i]]; _by[i] = Body.Y[eb[i]]; _bz[i] = Body.Z[eb[i]];
        }
        _axisX = Median(Body.X); _axisY = Median(Body.Y);
        return true;
    }

    /// <summary>Rotor blades, discs and propellers never count as the body: by name (as Radome.RotorName), or a very flat wide part.</summary>
    private static bool Rotor(ShapePart p)
    {
        if (Has(p.Name, "rotor", "blade", "prop")) return true;
        float flat = Math.Max(p.MaxX - p.MinX, p.MaxZ - p.MinZ);
        return p.MaxY - p.MinY < 0.05f * flat;
    }

    internal float ZAt(float share) => ZMax - share * L;
    internal float ShareOf(float z) => (ZMax - z) / L;

    private float _axisX, _axisY;
    private readonly List<float> _sx = new List<float>(), _sy = new List<float>();

    /// <summary>The main body's section at a share of the length: where the triangle edges cross that plane (low-detail models leave
    /// thin vertex slices empty).</summary>
    internal int Section(float share, List<float> xs, List<float> ys)
    {
        xs.Clear(); ys.Clear();
        float z = ZAt(share);
        for (int i = 0; i < _az.Length; i++)
        {
            float da = _az[i] - z, db = _bz[i] - z;
            if (da * db > 0f) continue;
            float dz = _bz[i] - _az[i];
            float f = Math.Abs(dz) > 1e-12f ? (z - _az[i]) / dz : 0.5f;
            xs.Add(_ax[i] + (_bx[i] - _ax[i]) * f);
            ys.Add(_ay[i] + (_by[i] - _ay[i]) * f);
        }
        return xs.Count;
    }

    /// <summary>Body radius at a share of the length: median distance of the section outline from the body's axis.</summary>
    internal float Radius(float share)
    {
        if (Section(share, _sx, _sy) < 3) return 0f;
        var d = new List<float>(_sx.Count);
        for (int i = 0; i < _sx.Count; i++) d.Add((float)Math.Sqrt((_sx[i] - _axisX) * (_sx[i] - _axisX) + (_sy[i] - _axisY) * (_sy[i] - _axisY)));
        return Median(d);
    }

    internal static float Median(List<float> v)
    {
        if (v.Count == 0) return float.NaN;
        var c = new List<float>(v);
        c.Sort();
        int n = c.Count;
        return n % 2 == 1 ? c[n / 2] : 0.5f * (c[n / 2 - 1] + c[n / 2]);
    }

    private static float NanMedian(float[] v, int from, int to)
    {
        var c = new List<float>();
        for (int i = Math.Max(0, from); i <= Math.Min(v.Length - 1, to); i++) if (!float.IsNaN(v[i])) c.Add(v[i]);
        return c.Count == 0 ? float.NaN : Median(c);
    }

    // ---- seeker ------------------------------------------------------------------------------------------------------------------

    /// <summary>Seeker point of a missile or (not wake-homing) torpedo: where the nose reaches 90 % of the body radius.</summary>
    internal ShapePick Seeker()
    {
        var p = new ShapePick { Rule = "seeker: nose cone end", Place = "nose" };
        var rs = new List<float>();
        for (int i = 0; i < 45; i++) rs.Add(Radius(0.15f + 0.01f * i));
        float R = Median(rs);
        if (!(R > 0f)) return p;
        float tip = 0f;
        for (int i = 0; i < 120; i++) { float x = 0.0025f * i; if (Radius(x) > 0.08f * R) { tip = Math.Max(0f, x - 0.0025f); break; } }
        float end = -1f;
        // two sections in a row: a cut exactly through a vertex ring can spike one section (AA-8, APR-2)
        for (int i = 0; i < 240; i++)
        {
            float x = tip + 0.0025f * i;
            if (x >= 0.6f) break;
            if (Radius(x) >= 0.9f * R && Radius(x + 0.0025f) >= 0.9f * R) { end = x; break; }
        }
        if (end < 0f) return p;
        // the nose's own axis: mean of the cone sections' outline-box centres (a booster or intake further aft does not count)
        double sx = 0, sy = 0; int n = 0;
        for (float x = tip + 0.0025f; x <= end + 1e-4f; x += 0.0025f)
        {
            if (Section(x, _sx, _sy) < 3) continue;
            sx += 0.5 * (Min(_sx) + Max(_sx)); sy += 0.5 * (Min(_sy) + Max(_sy)); n++;
        }
        float cx = n > 0 ? (float)(sx / n) : _axisX, cy = n > 0 ? (float)(sy / n) : _axisY;
        float r = 0.8f * R;
        if (Section(end, _sx, _sy) >= 3)
        {
            float rr = Math.Min(Math.Min(cy - Min(_sy), Max(_sy) - cy), Math.Min(cx - Min(_sx), Max(_sx) - cx));
            if (rr > 0f) r = rr;
        }
        p.Ok = true; p.X = cx; p.Y = cy; p.Z = ZAt(end); p.Radius = r; p.Share = end;
        return p;
    }

    private static float Min(List<float> v) { float m = float.MaxValue; foreach (float x in v) if (x < m) m = x; return m; }
    private static float Max(List<float> v) { float m = float.MinValue; foreach (float x in v) if (x > m) m = x; return m; }

    // ---- centre-line profile and belly bulges ---------------------------------------------------------------------------------------

    private float[] _pLo, _pHi;
    private float _pH = float.NaN;
    private const float PStep = 0.005f;
    private const int PN = 180;   // 0 .. 0.9 of the length

    /// <summary>Lowest / highest outline point near the centre line (|x| under 4 % of the length) per 0.5 % of the length;
    /// fuselage height = median height 15-60 % behind the tip (slices of an open bay left out).</summary>
    internal float Profile()
    {
        if (_pLo != null) return _pH;
        _pLo = new float[PN]; _pHi = new float[PN];
        var hs = new List<float>();
        for (int k = 0; k < PN; k++)
        {
            float s = k * PStep;
            Section(s + PStep / 2, _sx, _sy);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < _sx.Count; i++)
            {
                if (Math.Abs(_sx[i] - CX) >= 0.04f * L) continue;
                if (_sy[i] < lo) lo = _sy[i];
                if (_sy[i] > hi) hi = _sy[i];
            }
            _pLo[k] = lo == float.MaxValue ? float.NaN : lo;
            _pHi[k] = hi == float.MinValue ? float.NaN : hi;
            if (s > 0.15f && s < 0.6f && !float.IsNaN(_pLo[k])) hs.Add(_pHi[k] - _pLo[k]);
        }
        _pH = Median(hs);
        // a body left open for its weapons bay and cockpit (doors and canopy are parts of their own: the Ko-45) has no floor or no top in most slices, "0.29 m high":
        // a step of 3 cm was a big bulge then. No fuselage is lower than 4 % of its length (base game: 5.5 % and more): only the slices that are whole count.
        if (_pH < 0.04f * L) { hs.RemoveAll(v => v < 0.04f * L); if (hs.Count > 0) _pH = Median(hs); }
        return _pH;
    }

    internal struct Bulge { internal float At, Dip, Wid, Y, X; }

    /// <summary>Every bulge under the smoothed centre-line belly in the front sMax of the length (dip and width in fuselage
    /// heights), front first.</summary>
    internal List<Bulge> BellyBulges(float sMax)
    {
        var outL = new List<Bulge>();
        float h = Profile();
        if (!(h > 0f)) return outL;
        var sm = new float[PN]; var dip = new float[PN];
        for (int k = 0; k < PN; k++)
        {
            sm[k] = NanMedian(_pLo, k - 24, k + 24);
            float d = sm[k] - _pLo[k];
            float s = k * PStep;
            dip[k] = float.IsNaN(d) || !(s > 0.02f && s <= sMax + 1e-6f) ? 0f : d;
        }
        for (int k = 1; k < PN - 1; k++)
        {
            if (dip[k] <= 0f || dip[k] < dip[k - 1] || dip[k] < dip[k + 1] || dip[k] < 0.03f * h) continue;
            var run = new List<int> { k };
            for (int j = k - 1; j >= 0 && dip[j] > 0.25f * dip[k]; j--) run.Add(j);
            for (int j = k + 1; j < PN && dip[j] > 0.25f * dip[k]; j++) run.Add(j);
            float xmin = float.MaxValue, xmax = float.MinValue; double xs = 0; int xn = 0;
            float cut = sm[k] - 0.2f * dip[k];
            foreach (int j in run)
            {
                Section(j * PStep, _sx, _sy);
                for (int i = 0; i < _sx.Count; i++)
                {
                    if (_sy[i] >= cut) continue;
                    if (_sx[i] < xmin) xmin = _sx[i];
                    if (_sx[i] > xmax) xmax = _sx[i];
                    xs += _sx[i]; xn++;
                }
            }
            float w = xn > 2 ? xmax - xmin : 0f;
            var b = new Bulge { At = k * PStep, Dip = dip[k] / h, Wid = w / h, Y = _pLo[k], X = xn > 0 ? (float)(xs / xn) : CX };
            if (outL.Count > 0 && Math.Abs(outL[outL.Count - 1].At - b.At) < 0.02f)
            {
                if (b.Dip <= outL[outL.Count - 1].Dip) continue;
                outL.RemoveAt(outL.Count - 1);
            }
            outL.Add(b);
        }
        return outL;
    }

    private bool FirstBulge(float sMax, float dMin, float wMin, out Bulge found)
    {
        foreach (Bulge b in BellyBulges(sMax)) if (b.Dip >= dMin && b.Wid >= wMin) { found = b; return true; }
        found = default;
        return false;
    }

    // ---- body near a share of the length (vertex slice of the main body) ------------------------------------------------------------

    private bool BodyAt(float s, out float top, out float bot, out float cy, out float hw)
    {
        top = float.MinValue; bot = float.MaxValue; float xmin = float.MaxValue, xmax = float.MinValue; int n = 0;
        float z0 = ZAt(Math.Max(0f, s - 0.03f)), z1 = ZAt(s + 0.03f);
        for (int i = 0; i < Body.Count; i++)
        {
            float z = Body.Z[i];
            if (z > z0 || z <= z1) continue;
            n++;
            if (Body.Y[i] > top) top = Body.Y[i];
            if (Body.Y[i] < bot) bot = Body.Y[i];
            if (Body.X[i] < xmin) xmin = Body.X[i];
            if (Body.X[i] > xmax) xmax = Body.X[i];
        }
        cy = 0.5f * (top + bot); hw = 0.5f * (xmax - xmin);
        return n >= 4;
    }

    private static bool Has(string name, params string[] words)
    {
        foreach (string w in words) if (name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static readonly string[] RadarWords = { "radar", "radome", "dome" };
    private static readonly string[] SensorWords = { "laser", "tram", "pave", "irst", "sensor", "window", "flir", "eots", "kaira", "tv_", "_tv",
        "ball", "turret", "dome", "head", "pod" };
    private static readonly string[] GearWords = { "gear", "wheel", "door", "hatch", "strut", "pylon", "pyl_", "rack", "bru", "tank", "crew",
        "pilot", "seat", "cockpit", "interior", "modex", "light", "name" };
    private static readonly string[] GlassWords = { "glass", "canopy", "windshield", "windscreen" };

    // ---- weapons radar placement ----------------------------------------------------------------------------------------------------

    /// <summary>A weapons radar that is not in the nose: a named radar part, or a big bulge under the front body. Ok = false: the nose
    /// rule (Radome.NoseCore) decides.</summary>
    internal ShapePick RadarPlace(bool helicopter)
    {
        var p = new ShapePick { Place = "nose", Rule = "radar: nose (no named radar part, no big belly bulge)" };
        float h = Profile();
        if (!(h > 0f)) return p;
        foreach (ShapePart q in Parts)
        {
            if (q.Main || q.Count < 3 || q.Glass || Has(q.Name, GlassWords) || !Has(q.Name, RadarWords) || Has(q.Name, "tram")) continue;
            float cx = 0.5f * (q.MinX + q.MaxX), cy = 0.5f * (q.MinY + q.MaxY), cz = 0.5f * (q.MinZ + q.MaxZ), sh = ShareOf(cz);
            if (q.MaxX - q.MinX < 0.25f * h || Math.Abs(cx - CX) > 0.6f * h || sh < -0.05f || sh > 0.9f) continue;
            int k = Math.Min(PN - 1, (int)(Math.Max(sh, 0f) / PStep));
            float mid = float.IsNaN(_pLo[k]) ? 0f : 0.5f * (_pLo[k] + _pHi[k]);
            p.Ok = true; p.X = cx; p.Y = cy; p.Z = cz; p.Share = sh;
            p.Radius = 0.4f * Math.Min(q.MaxX - q.MinX, q.MaxY - q.MinY);
            p.Place = sh < 0.05f ? "nose" : cy > mid ? "top" : "belly";
            p.Rule = $"radar: named part {q.Name}";
            return p;
        }
        bool found = FirstBulge(0.31f, 0.095f, 0.55f, out Bulge b);
        string why = "big bulge under the front 31 %";
        if (!found) { found = FirstBulge(0.5f, 0.25f, 0.55f, out b); why = "very big bulge under the front 50 %"; }
        if (!found && helicopter) { found = FirstBulge(0.6f, 0.05f, 0.3f, out b); why = "helicopter: bulge under the front 60 %"; }
        if (!found) return p;
        float depth = b.Dip * h;
        p.Ok = true; p.Place = "belly"; p.Share = b.At;
        p.X = b.X; p.Y = b.Y + 0.5f * depth; p.Z = ZAt(b.At + PStep / 2); p.Radius = 0.4f * depth;
        p.Rule = $"radar: {why} at {b.At:F2} ({b.Dip:F2} x {b.Wid:F2} fuselage heights)";
        return p;
    }

    // ---- tail radar -------------------------------------------------------------------------------------------------------------------

    private static readonly string[] TailFirstWords = { "radar", "turret" }, TailThenWords = { "gun", "cannon" };

    /// <summary>A tail radar (tail-gun fire control or tail warning; game data turns its mount backwards): 1 a part named radar /
    /// turret, else gun / cannon, in the rear 15 % and centred - on its top (the radar sits over the guns); 2 the rear-most
    /// centre-line slice of the body below the fin - halfway between its bottom and the fuselage's top line (the tail cone).</summary>
    internal ShapePick Tail()
    {
        var p = new ShapePick { Place = "tail", Rule = "tail: no rear end found" };
        float h = Profile();
        if (!(h > 0f)) return p;
        var tops = new List<float>();
        for (int k = 0; k < PN; k++) { float s = k * PStep; if (s > 0.15f && s < 0.6f && !float.IsNaN(_pHi[k])) tops.Add(_pHi[k]); }
        float top = Median(tops);
        if (float.IsNaN(top)) return p;
        foreach (string[] words in new[] { TailFirstWords, TailThenWords })
            foreach (ShapePart q in Parts)
            {
                if (q.Main || q.Count < 3 || q.Glass || Has(q.Name, GlassWords) || !Has(q.Name, words)) continue;
                float cx = 0.5f * (q.MinX + q.MaxX), cz = 0.5f * (q.MinZ + q.MaxZ), sh = ShareOf(cz);
                if (sh < 0.85f || Math.Abs(cx - CX) > 0.5f * h) continue;
                p.Ok = true; p.X = cx; p.Y = q.MaxY; p.Z = cz; p.Share = sh;
                p.Radius = Math.Max(0.5f * Math.Min(q.MaxX - q.MinX, q.MaxY - q.MinY), 0.05f * h);
                p.Rule = $"tail: named part {q.Name}";
                return p;
            }
        // the rear-most slice with body below the fin gives the length; its height is taken over the last 2 % (the very last slice
        // can catch only the bottom corner of the tail cone)
        float end = -1f;
        for (int i = 0; i < 60 && end < 0f; i++)
        {
            float s = 0.999f - 0.0025f * i;
            if (TailSlice(s, top, h, out _, out _)) end = s;
        }
        if (end < 0f) return p;
        float lo2 = float.MaxValue, up2 = float.MinValue;
        for (int i = 0; i <= 8; i++)
            if (TailSlice(end - 0.0025f * i, top, h, out float lo, out float up)) { lo2 = Math.Min(lo2, lo); up2 = Math.Max(up2, up); }
        p.Ok = true; p.X = CX; p.Y = 0.5f * (lo2 + up2); p.Z = ZAt(end); p.Share = end;
        p.Radius = Math.Max(0.25f * (up2 - lo2), 0.05f * h);
        p.Rule = "tail: rear end of the body below the fin";
        return p;
    }

    /// <summary>The centre-line points of one slice below the fin (under the fuselage's top line + a quarter of its height): bottom, and
    /// top capped at the top line. False under 3 points.</summary>
    private bool TailSlice(float s, float top, float h, out float lo, out float up)
    {
        lo = float.MaxValue; float hi = float.MinValue; int n = 0;
        Section(s, _sx, _sy);
        for (int j = 0; j < _sx.Count; j++)
        {
            if (Math.Abs(_sx[j] - CX) >= 0.04f * L || _sy[j] >= top + 0.25f * h) continue;
            n++;
            if (_sy[j] < lo) lo = _sy[j];
            if (_sy[j] > hi) hi = _sy[j];
        }
        up = Math.Max(lo, Math.Min(hi, top));
        return n >= 3;
    }

    // ---- built-in designators / trackers --------------------------------------------------------------------------------------------

    /// <summary>Where a built-in laser designator or tracking infrared sensor sits. hasWeaponsRadar = the nose is taken by a radar.
    /// Ok = false: no clear-cut pick, use <see cref="Family"/> (designator chin by default).</summary>
    internal ShapePick Designator(bool hasWeaponsRadar)
    {
        var none = new ShapePick { Rule = "designator: no clear-cut shape - family average", Place = "chin" };
        // 1 a named sensor part (the name is a hint, backed by position: on the body, front 70 %, centred, below the top)
        ShapePart named = null; bool namedPref = false; float namedVol = float.MaxValue;
        foreach (ShapePart q in Parts)
        {
            if (q.Main || q.Count < 3 || !Has(q.Name, SensorWords) || Has(q.Name, GearWords)) continue;
            float cx = 0.5f * (q.MinX + q.MaxX), cy = 0.5f * (q.MinY + q.MaxY), s = ShareOf(0.5f * (q.MinZ + q.MaxZ));
            if (s < 0f || s > 0.7f || !BodyAt(Math.Min(Math.Max(s, 0f), 1f), out float top, out _, out _, out float hw)) continue;
            if (Math.Abs(cx - CX) >= 0.35f * Math.Max(hw, 1e-6f) || cy >= top) continue;
            bool pref = Has(q.Name, "window", "sensor", "head", "eots", "glass");
            float vol = (q.MaxX - q.MinX + 1e-9f) * (q.MaxY - q.MinY + 1e-9f) * (q.MaxZ - q.MinZ + 1e-9f);
            if (named == null || (pref && !namedPref) || (pref == namedPref && !pref && vol < namedVol)) { named = q; namedPref = pref; namedVol = vol; }
        }
        if (named != null) return PartPick(named, "designator: named part " + named.Name, ShareOf(0.5f * (named.MinZ + named.MaxZ)) > 0.3f ? "bay" : "chin");
        // 2 a glass part under the front body, centred (F-35 EOTS; canopies sit on top)
        foreach (ShapePart q in Parts)
        {
            if (q.Main || q.Count < 3 || !q.Glass) continue;
            float cx = 0.5f * (q.MinX + q.MaxX), cy = 0.5f * (q.MinY + q.MaxY), s = ShareOf(0.5f * (q.MinZ + q.MaxZ));
            if (s < 0f || s > 0.35f || !BodyAt(s, out _, out _, out float bcy, out float hw)) continue;
            if (cy < bcy && Math.Abs(cx - CX) < 0.25f * Math.Max(hw, 1e-6f)) return PartPick(q, "designator: glass window under the nose " + q.Name, "window");
        }
        // 3 a small part hanging under the front body (no names needed): small, centred, top below the body's middle, close to the belly
        foreach (ShapePart q in Parts)
        {
            if (q.Main || q.Count < 3 || q.Glass || Has(q.Name, GearWords)) continue;
            float cx = 0.5f * (q.MinX + q.MaxX), s = ShareOf(0.5f * (q.MinZ + q.MaxZ));
            if (s < 0.02f || s > 0.6f || !BodyAt(s, out _, out float bot, out float bcy, out float hw)) continue;
            float ex = q.MaxX - q.MinX, ey = q.MaxY - q.MinY, ez = q.MaxZ - q.MinZ;
            float emax = Math.Max(ex, Math.Max(ey, ez)), emin = Math.Min(ex, Math.Min(ey, ez));
            if (emax < 0.12f * L && Math.Abs(cx - CX) < 0.25f * Math.Max(hw, 1e-6f) && q.MaxY < bcy && bot - q.MinY < 0.03f * L && emin > 0.2f * emax)
                return PartPick(q, "designator: small part under the body " + q.Name, s > 0.3f && q.MinY > bot ? "bay" : "chin");
        }
        // 4 a radar-less nose: an angled face looking forward and down (Su-25's laser window)
        if (!hasWeaponsRadar)
        {
            ShapePick f = NoseFace();
            return f.Ok ? f : none;
        }
        // 5 the nose holds a radar: a short round bump under the front belly
        ShapePick bump = BellyBump();
        return bump.Ok ? bump : none;
    }

    private ShapePick PartPick(ShapePart q, string rule, string place)
    {
        float cz = 0.5f * (q.MinZ + q.MaxZ);
        return new ShapePick
        {
            Ok = true, X = 0.5f * (q.MinX + q.MaxX), Y = 0.5f * (q.MinY + q.MaxY), Z = cz, Share = ShareOf(cz),
            Radius = 0.5f * Math.Max(1e-4f, Math.Min(q.MaxX - q.MinX, q.MaxY - q.MinY)), Rule = rule, Place = place
        };
    }

    /// <summary>Where the nose's body starts (after probes): the first 0.5 % vertex slice at least 8 % of the forward body's width
    /// in both width and height.</summary>
    private float NoseStart()
    {
        float refHw = BodyAt(0.2f, out _, out _, out _, out float hw20) ? hw20 : 0.5f * (Body.MaxX - Body.MinX);
        for (int k = 0; k < 60; k++)
        {
            float z0 = ZAt(k * 0.005f), z1 = ZAt((k + 1) * 0.005f);
            float xmin = float.MaxValue, xmax = float.MinValue, ymin = float.MaxValue, ymax = float.MinValue; int n = 0;
            for (int i = 0; i < Body.Count; i++)
            {
                float z = Body.Z[i];
                if (z > z0 || z <= z1) continue;
                n++;
                xmin = Math.Min(xmin, Body.X[i]); xmax = Math.Max(xmax, Body.X[i]); ymin = Math.Min(ymin, Body.Y[i]); ymax = Math.Max(ymax, Body.Y[i]);
            }
            if (n < 4) continue;
            if (Math.Min(0.5f * (xmax - xmin), 0.5f * (ymax - ymin)) > 0.08f * refHw) return k * 0.005f;
        }
        return 0f;
    }

    /// <summary>An angled window on a radar-less nose: in a 2 % band of the front, at least 40 % of the forward-facing area faces
    /// 20-70 degrees down and at least twice the matching up-facing area (a cone or a round nose faces all ways).</summary>
    internal ShapePick NoseFace()
    {
        var p = new ShapePick { Rule = "designator: angled nose face", Place = "nose" };
        float s0 = NoseStart();
        List<int> t = Body.Tri;
        int nt = t.Count / 3;
        var sh = new float[nt]; var area = new float[nt]; var nz = new float[nt]; var pitch = new float[nt];
        var cx = new float[nt]; var cy = new float[nt]; var cz = new float[nt];
        for (int k = 0; k < nt; k++)
        {
            int a = t[3 * k], b = t[3 * k + 1], c = t[3 * k + 2];
            float ux = Body.X[b] - Body.X[a], uy = Body.Y[b] - Body.Y[a], uz = Body.Z[b] - Body.Z[a];
            float vx = Body.X[c] - Body.X[a], vy = Body.Y[c] - Body.Y[a], vz = Body.Z[c] - Body.Z[a];
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nzz = ux * vy - uy * vx;
            float len = (float)Math.Sqrt(nx * nx + ny * ny + nzz * nzz);
            area[k] = 0.5f * len;
            if (len < 1e-12f) { nz[k] = 0f; continue; }
            nx /= len; ny /= len; nzz /= len;
            if (nzz < 0f) { nx = -nx; ny = -ny; nzz = -nzz; }
            nz[k] = nzz;
            pitch[k] = (float)(Math.Atan2(-ny, nzz) * 180.0 / Math.PI);   // + = facing down
            cx[k] = (Body.X[a] + Body.X[b] + Body.X[c]) / 3f; cy[k] = (Body.Y[a] + Body.Y[b] + Body.Y[c]) / 3f; cz[k] = (Body.Z[a] + Body.Z[b] + Body.Z[c]) / 3f;
            sh[k] = ShareOf(cz[k]);
        }
        float bestShare = -1f;
        for (float a0 = Math.Max(0f, s0 - 0.02f); a0 < s0 + 0.08f - 1e-6f; a0 += 0.005f)
        {
            double fwdA = 0, downA = 0, upA = 0, wx = 0, wy = 0, wz = 0, wp = 0; int fwdN = 0;
            for (int k = 0; k < nt; k++)
            {
                if (sh[k] < a0 || sh[k] >= a0 + 0.02f || nz[k] <= 0.3f) continue;
                fwdN++; fwdA += area[k];
                if (pitch[k] >= 20f && pitch[k] <= 70f) { downA += area[k]; wx += cx[k] * area[k]; wy += cy[k] * area[k]; wz += cz[k] * area[k]; wp += pitch[k] * area[k]; }
                else if (pitch[k] <= -20f && pitch[k] >= -70f) upA += area[k];
            }
            if (fwdN < 6 || fwdA <= 0) continue;
            double share = downA / fwdA, ratio = downA / Math.Max(upA, 1e-12);
            if (share >= 0.4 && ratio >= 2 && share > bestShare)
            {
                bestShare = (float)share;
                p.Ok = true; p.X = (float)(wx / downA); p.Y = (float)(wy / downA); p.Z = (float)(wz / downA); p.Share = ShareOf(p.Z);
                p.Radius = 0.01f * L;
                p.Rule = $"designator: angled nose face ({wp / downA:F0} deg down, {share:P0} of the front)";
            }
        }
        return p;
    }

    /// <summary>A short round bump under the front 35 % of the belly (centre strip), length : width 0.5-2.5, centred.</summary>
    private ShapePick BellyBump()
    {
        var p = new ShapePick { Rule = "designator: belly bump", Place = "chin" };
        float hw0 = BodyAt(0.3f, out _, out _, out _, out float h30) ? h30 : 0.5f * (Body.MaxX - Body.MinX);
        const float step = 0.005f;
        int n = 190;
        var low = new float[n];
        int finite = 0;
        for (int k = 0; k < n; k++)
        {
            float z0 = ZAt(k * step), z1 = ZAt((k + 1) * step), lo = float.MaxValue;
            for (int i = 0; i < Body.Count; i++)
            {
                float z = Body.Z[i];
                if (z > z0 || z <= z1 || Math.Abs(Body.X[i]) >= 0.15f * hw0) continue;
                if (Body.Y[i] < lo) lo = Body.Y[i];
            }
            low[k] = lo == float.MaxValue ? float.NaN : lo;
            if (!float.IsNaN(low[k])) finite++;
        }
        if (finite <= 20) return p;
        var sm = new float[n]; var dip = new float[n];
        for (int k = 0; k < n; k++) { sm[k] = NanMedian(low, k - 15, k + 15); dip[k] = sm[k] - low[k]; }
        int best = -1; float bestD = -1f;
        for (int k = 0; k < n; k++)
        {
            float s = k * step;
            float d = s >= 0.03f && s <= 0.35f && !float.IsNaN(dip[k]) ? dip[k] : -1f;
            if (d > bestD) { bestD = d; best = k; }
        }
        if (best < 0 || !(bestD > 0.006f * L)) return p;
        int r0 = best, r1 = best;
        for (int k = 0; k < n; k++) if (!float.IsNaN(dip[k]) && dip[k] > 0.5f * bestD && Math.Abs(k - best) < 40) { r0 = Math.Min(r0, k); r1 = Math.Max(r1, k); }
        float ln = (r1 - r0 + 1) * step * L;
        float zA = ZAt(r0 * step), zB = ZAt((r1 + 1) * step), cut = sm[best] - 0.3f * bestD;
        float xmin = float.MaxValue, xmax = float.MinValue; double xs = 0; int xn = 0;
        for (int i = 0; i < Body.Count; i++)
        {
            float z = Body.Z[i];
            if (z > zA || z <= zB || Body.Y[i] >= cut) continue;
            xmin = Math.Min(xmin, Body.X[i]); xmax = Math.Max(xmax, Body.X[i]); xs += Body.X[i]; xn++;
        }
        float wd = xn > 2 ? xmax - xmin : 0f, bx = xn > 0 ? (float)(xs / xn) : 0f;
        if (wd <= 0f || ln / wd < 0.5f || ln / wd > 2.5f || Math.Abs(bx) >= 0.25f * hw0) return p;
        p.Ok = true; p.Share = best * step; p.X = bx; p.Y = low[best] + 0.5f * bestD; p.Z = ZAt(p.Share); p.Radius = 0.4f * bestD;
        p.Rule = $"designator: belly bump (length : width {ln / wd:F1})";
        return p;
    }

    // ---- family averages ------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The fallback when no rule is clear-cut: the family's average point, measured 2026-12-16 from the game's own models (shape125
    /// results/families.md; share behind the tip, height above the body centre as a share of the body height, start radius as a share
    /// of the length; LOO = leave-one-out error of the share). Not a per-model list: a family is chosen from game data only.
    /// </summary>
    internal static void FamilyNumbers(ref string family, out float share, out float height, out float radius)
    {
        switch (family)
        {
            case "seeker torpedo":        share = 0.039f; height = 0f;     radius = 0.065f; break;  // n 48, LOO 0.014
            case "seeker missile IR":     share = 0.055f; height = 0f;     radius = 0.025f; break;  // n 32, LOO 0.011
            case "seeker missile TV":     share = 0.067f; height = 0f;     radius = 0.044f; break;  // n 3
            case "seeker missile ARH":    share = 0.102f; height = 0f;     radius = 0.041f; break;  // n 42, LOO 0.036
            case "seeker missile SARH":   share = 0.102f; height = 0f;     radius = 0.031f; break;  // n 44, LOO 0.031
            case "seeker missile ARM":    share = 0.089f; height = 0f;     radius = 0.030f; break;  // n 7, LOO 0.054
            case "seeker missile laser":  share = 0.134f; height = 0f;     radius = 0.047f; break;  // n 4, LOO 0.062
            case "designator bay":        share = 0.521f; height = -0.27f; radius = 0.010f; break;  // n 1 (F-111C Pave Tack); designator radius not measured: 1 %
            case "designator nose":       share = 0.082f; height = -0.22f; radius = 0.010f; break;  // n 2
            case "designator chin":       share = 0.157f; height = -0.29f; radius = 0.010f; break;  // n 5, LOO 0.096
            case "radar belly":           share = 0.165f; height = -0.45f; radius = 0.020f; break;  // n 8, LOO 0.086 (radius not measured: 2 % of the length)
            case "radar helicopter belly":share = 0.108f; height = -0.41f; radius = 0.020f; break;  // n 5, LOO 0.015 (radius not measured)
            case "radar nose":            share = 0.102f; height = 0.03f;  radius = 0.033f; break;  // n 45, LOO 0.054
            default:                      share = 0.090f; height = 0f;     radius = 0.033f; family = "seeker missile (any)"; break; // n 132, LOO 0.033
        }
    }

    /// <summary>The family average as a point on this model (height measured against the body there).</summary>
    internal ShapePick Family(string family)
    {
        FamilyNumbers(ref family, out float share, out float height, out float radius);
        var p = new ShapePick { Ok = true, Share = share, Z = ZAt(share), X = CX, Radius = radius * L, Rule = "family average: " + family, Place = family };
        if (BodyAt(share, out float top, out float bot, out float cy, out _)) p.Y = cy + height * (top - bot);
        else p.Y = 0.5f * (Body.MinY + Body.MaxY);
        return p;
    }

    /// <summary>The seeker family of a weapon from its game data: torpedo, or missile by guidance kind (Sensor View's own names).</summary>
    internal static string SeekerFamily(bool torpedo, string guidance)
    {
        if (torpedo) return "seeker torpedo";
        switch ((guidance ?? "").ToUpperInvariant())
        {
            case "IR": return "seeker missile IR";
            case "TV": return "seeker missile TV";
            case "ARH": return "seeker missile ARH";
            case "SARH": return "seeker missile SARH";
            case "ARM": return "seeker missile ARM";
            case "LASER": return "seeker missile laser";
            default: return "seeker missile (any)";
        }
    }
}

/// <summary>A twin-dish pick (to-do 125): where a two-dish radar's beam starts, in the frame of the points given (y up).</summary>
internal struct AntennaPick
{
    internal bool Ok;
    internal bool Transmit;   // one dish picked (the plainer one, the transmitter); else the midpoint of identical dishes
    internal bool Single;     // not a twin: the one main dish (MainDish rule) / Front: a dish (not a dome)
    internal bool Front;      // AntennaCore.Front pick
    internal float X, Y, Z, Radius, FaceA, FaceB;
    internal int TrisA, TrisB;
}

/// <summary>
/// Twin-dish radars from the raw mesh of the radar's own part (to-do 125, port of shape125 tools/antenna_shape.py twin()):
/// split into connected pieces (triangles sharing a vertex position), principal axes per piece (depth = thinnest, face = sqrt of the
/// two others). Dish candidates: >= 8 triangles, depth <= 35 % of the widest extent, not facing straight up / down (|normal.y| <= 0.8);
/// front / back copies of one plate count once. A twin = two ROUND dishes (face extents within 3:4) of real detail (>= 40 triangles),
/// the same size (15 %), parallel (|cos| >= 0.97), side by side (centres >= 1.0 faces apart across the face), >= 40 % of the
/// largest candidate and >= 50 % of the largest piece of any shape (SPG-55's solid main dish beats its small side horns).
/// Identical dishes (triangle counts within 25 %) -> the midpoint (Head Light: the big target-tracking pair); one plainer (fewer
/// triangles, the receiver carries an extra centre piece) -> that dish, the transmitter (Hawk HPI). Checked on every harvested ship /
/// land radar with a part of its own (990): only Head Light (Kiev, Moskva, Kara, Kresta II) and Hawk HPI come out twin.
/// </summary>
internal static class AntennaCore
{
    private struct Piece { internal int N; internal double Cx, Cy, Cz, Nx, Ny, Nz, Depth, Face, Wide; }

    internal static AntennaPick Twin(IList<float> X, IList<float> Y, IList<float> Z, IList<int> Tri) => Find(X, Y, Z, Tri, false);

    /// <summary>
    /// Twin first; with mainDish (a tracking radar whose game object is only a mount part: Cross Sword's box, gun directors) also one
    /// main dish: the largest flat candidate, round-ish (face extents within 1:2), >= 40 triangles, >= 50 % of the largest piece of
    /// any shape, and clearly the largest (next candidate <= 70 % of it). Survey 2026-12-16 (shape125 results/main-dish-survey.md):
    /// 40 of 198 such radars, all nine types right by picture (MK37 / MK68 / MK63 directors, SPG-60, Cross Sword front dish, Hawk
    /// Screech, Skyguard tracking dish, Big Bird face, Plinth Net reflector).
    /// </summary>
    internal static AntennaPick Find(IList<float> X, IList<float> Y, IList<float> Z, IList<int> Tri, bool mainDish)
    {
        var res = new AntennaPick();
        int nv = X.Count, nt = Tri.Count / 3;
        if (nv < 3 || nt < 16) return res;
        // vertex -> position id (positions closer than 1e-5 of the model's size are one)
        double lo = double.MaxValue, hi = double.MinValue;
        for (int i = 0; i < nv; i++) { lo = Math.Min(lo, Math.Min(X[i], Math.Min(Y[i], Z[i]))); hi = Math.Max(hi, Math.Max(X[i], Math.Max(Y[i], Z[i]))); }
        double sc = Math.Max(hi - lo, 1e-9) * 1e-5;
        var key = new Dictionary<(long, long, long), int>();
        var pid = new int[nv];
        for (int i = 0; i < nv; i++)
        {
            var k = ((long)Math.Round(X[i] / sc), (long)Math.Round(Y[i] / sc), (long)Math.Round(Z[i] / sc));
            if (!key.TryGetValue(k, out int id)) { id = key.Count; key[k] = id; }
            pid[i] = id;
        }
        var par = new int[key.Count];
        for (int i = 0; i < par.Length; i++) par[i] = i;
        int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
        for (int t = 0; t < nt; t++)
        {
            int a = Find(pid[Tri[3 * t]]);
            for (int j = 1; j < 3; j++) { int b = Find(pid[Tri[3 * t + j]]); if (a != b) par[b] = a; }
        }
        var groups = new Dictionary<int, List<int>>();
        for (int t = 0; t < nt; t++)
        {
            int r = Find(pid[Tri[3 * t]]);
            if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>();
            g.Add(t);
        }
        double biggest = 0;
        var cand = new List<Piece>();
        var seen = new HashSet<int>();
        foreach (var g in groups.Values)
        {
            if (g.Count < 8) continue;
            seen.Clear();
            foreach (int t in g) for (int j = 0; j < 3; j++) seen.Add(Tri[3 * t + j]);
            Piece p = Describe(X, Y, Z, seen);
            p.N = g.Count;
            biggest = Math.Max(biggest, p.Face);
            if (p.Face <= 0 || p.Depth > 0.4 * p.Wide || Math.Abs(p.Ny) > 0.8) continue;   // 0.4: 2026-12-16 (Skyguard's dishes 0.38)
            cand.Add(p);
        }
        cand.Sort((a, b) => b.Face.CompareTo(a.Face));
        var uniq = new List<Piece>();
        foreach (Piece d in cand)
        {
            bool dup = false;
            foreach (Piece u in uniq)
                if (Math.Abs(Dot(d, u)) > 0.9 && Lateral(u, d) < 0.3 * u.Face && Math.Abs(d.Face - u.Face) < 0.25 * u.Face) { dup = true; break; }
            if (!dup) uniq.Add(d);
        }
        if (uniq.Count < 1) return res;
        double big = uniq[0].Face;
        var ok = uniq.FindAll(d => d.N >= 40 && d.Face * d.Face >= 0.75 * d.Wide * d.Wide);
        for (int i = 0; i < ok.Count; i++)
        {
            Piece a = ok[i];
            if (a.Face < 0.4 * big) break;
            for (int j = i + 1; j < ok.Count; j++)
            {
                Piece b = ok[j];
                if (b.Face < 0.85 * a.Face) break;   // 2026-12-16: 15 % (was 10 %) and a gap of 1.0 face (was 1.1): Skyguard, Fan Song LORO pair
                if (Math.Abs(Dot(a, b)) < 0.97 || Lateral(a, b) < 1.0 * a.Face) continue;
                if (a.Face < 0.5 * biggest) { i = ok.Count; break; }   // the pair is small beside the main body: no twin (main dish may still apply)
                res.Ok = true; res.FaceA = (float)a.Face; res.FaceB = (float)b.Face; res.TrisA = a.N; res.TrisB = b.N;
                res.Radius = (float)(a.Face / 2);
                if (Math.Min(a.N, b.N) < 0.75 * Math.Max(a.N, b.N))
                {
                    Piece t = a.N < b.N ? a : b;
                    res.Transmit = true; res.X = (float)t.Cx; res.Y = (float)t.Cy; res.Z = (float)t.Cz; res.Radius = (float)(t.Face / 2);
                }
                else { res.X = (float)((a.Cx + b.Cx) / 2); res.Y = (float)((a.Cy + b.Cy) / 2); res.Z = (float)((a.Cz + b.Cz) / 2); }
                return res;
            }
        }
        if (!mainDish) return res;
        var one = uniq.FindAll(d => d.N >= 40 && d.Face * d.Face >= 0.5 * d.Wide * d.Wide);
        if (one.Count == 0 || one[0].Face < 0.5 * biggest || (one.Count > 1 && one[1].Face > 0.7 * one[0].Face)) return res;
        Piece m = one[0];
        res.Ok = true; res.Single = true; res.X = (float)m.Cx; res.Y = (float)m.Cy; res.Z = (float)m.Cz; res.Radius = (float)(m.Face / 2);
        res.FaceA = (float)m.Face; res.TrisA = m.N;
        return res;
    }

    /// <summary>
    /// Forward antenna (2026-12-16, after the user's and agy's ground review; land units only - on ships it picked worse points than the
    /// mount middle): (a) the largest round flat dish (face extents within 1:2, depth <= 35 % of wide, >= 40 triangles) facing the
    /// mount's forward axis (|normal . fwd| >= 0.8): Rapier's front dish, SA-13 Snap Shot, SA-8 Land Roll, Low Blow; else (b) a deep
    /// round piece (depth > 35 % of wide, >= 40 triangles) whose front edge is the mount's front edge (within 10 % of its length):
    /// SA-11 Fire Dome. near / nearR: only triangles whose middle is within nearR of near (a radar with no part: around the game's
    /// point). Same as shape125 tools/antenna_shape.py front_antenna + all_pieces.
    /// </summary>
    internal static AntennaPick Front(IList<float> X, IList<float> Y, IList<float> Z, IList<int> Tri, float fx, float fy, float fz,
                                      bool useNear = false, float nx0 = 0, float ny0 = 0, float nz0 = 0, float nearR = 0)
    {
        var res = new AntennaPick();
        double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz);
        if (fl <= 0 || X.Count < 3) return res;
        double ux = fx / fl, uy = fy / fl, uz = fz / fl;
        var tri = new List<int>(Tri.Count);
        for (int t = 0; t + 2 < Tri.Count; t += 3)
        {
            if (useNear)
            {
                int a = Tri[t], b = Tri[t + 1], c = Tri[t + 2];
                double mx = (X[a] + X[b] + X[c]) / 3 - nx0, my = (Y[a] + Y[b] + Y[c]) / 3 - ny0, mz = (Z[a] + Z[b] + Z[c]) / 3 - nz0;
                if (mx * mx + my * my + mz * mz > (double)nearR * nearR) continue;
            }
            tri.Add(Tri[t]); tri.Add(Tri[t + 1]); tri.Add(Tri[t + 2]);
        }
        int nt = tri.Count / 3;
        if (nt < 8) return res;
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (int i in tri) { lo = Math.Min(lo, Math.Min(X[i], Math.Min(Y[i], Z[i]))); hi = Math.Max(hi, Math.Max(X[i], Math.Max(Y[i], Z[i]))); }
        double sc = Math.Max(hi - lo, 1e-9) * 1e-5;
        var key = new Dictionary<(long, long, long), int>();
        var pid = new Dictionary<int, int>();
        foreach (int i in tri)
        {
            if (pid.ContainsKey(i)) continue;
            var k = ((long)Math.Round(X[i] / sc), (long)Math.Round(Y[i] / sc), (long)Math.Round(Z[i] / sc));
            if (!key.TryGetValue(k, out int id)) { id = key.Count; key[k] = id; }
            pid[i] = id;
        }
        var par = new int[key.Count];
        for (int i = 0; i < par.Length; i++) par[i] = i;
        int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
        for (int t = 0; t < nt; t++)
        {
            int a = Find(pid[tri[3 * t]]);
            for (int j = 1; j < 3; j++) { int b = Find(pid[tri[3 * t + j]]); if (a != b) par[b] = a; }
        }
        var groups = new Dictionary<int, List<int>>();
        for (int t = 0; t < nt; t++)
        {
            int r = Find(pid[tri[3 * t]]);
            if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>();
            g.Add(t);
        }
        double pLo = double.MaxValue, pHi = double.MinValue;
        foreach (int i in tri) { double d = X[i] * ux + Y[i] * uy + Z[i] * uz; pLo = Math.Min(pLo, d); pHi = Math.Max(pHi, d); }
        double span = pHi - pLo;
        var all = new List<(Piece p, double front)>();
        var seen = new HashSet<int>();
        foreach (var g in groups.Values)
        {
            if (g.Count < 8) continue;
            seen.Clear();
            foreach (int t in g) for (int j = 0; j < 3; j++) seen.Add(tri[3 * t + j]);
            Piece p = Describe(X, Y, Z, seen);
            p.N = g.Count;
            double front = double.MinValue;
            foreach (int i in seen) front = Math.Max(front, X[i] * ux + Y[i] * uy + Z[i] * uz);
            all.Add((p, front));
        }
        all.Sort((a, b) => b.p.Face.CompareTo(a.p.Face));
        var uniq = new List<(Piece p, double front)>();
        foreach (var d in all)
        {
            bool dup = false;
            foreach (var u in uniq)
                if (Math.Abs(Dot(d.p, u.p)) > 0.9 && Lateral(u.p, d.p) < 0.3 * u.p.Face && Math.Abs(d.p.Face - u.p.Face) < 0.25 * u.p.Face) { dup = true; break; }
            if (!dup) uniq.Add(d);
        }
        Piece? pick = null;
        foreach (var d in uniq)   // (a) largest forward-facing round flat dish (uniq is largest first)
        {
            Piece p = d.p;
            if (p.N >= 40 && p.Depth <= 0.35 * p.Wide && p.Face * p.Face >= 0.5 * p.Wide * p.Wide && Math.Abs(p.Nx * ux + p.Ny * uy + p.Nz * uz) >= 0.8)
            { pick = p; res.Single = true; break; }
        }
        if (pick == null)
            foreach (var d in uniq)   // (b) a round dome forming the mount's front edge
            {
                Piece p = d.p;
                if (p.N >= 40 && p.Depth > 0.35 * p.Wide && p.Face * p.Face >= 0.5 * p.Wide * p.Wide && d.front >= pHi - 0.1 * span)
                { pick = p; break; }
            }
        if (pick == null) return res;
        Piece m = pick.Value;
        res.Ok = true; res.Front = true; res.X = (float)m.Cx; res.Y = (float)m.Cy; res.Z = (float)m.Cz; res.Radius = (float)(m.Face / 2);
        res.FaceA = (float)m.Face; res.TrisA = m.N;
        return res;
    }

    private static double Dot(Piece a, Piece b) => a.Nx * b.Nx + a.Ny * b.Ny + a.Nz * b.Nz;

    private static double Lateral(Piece a, Piece b)
    {
        double dx = b.Cx - a.Cx, dy = b.Cy - a.Cy, dz = b.Cz - a.Cz, al = dx * a.Nx + dy * a.Ny + dz * a.Nz;
        dx -= al * a.Nx; dy -= al * a.Ny; dz -= al * a.Nz;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>Principal axes of the piece's vertices (ascending variance, as numpy eigh): depth / normal = axis 0, face = sqrt(ext1 x ext2),
    /// centre = the middle of the extents along the axes.</summary>
    private static Piece Describe(IList<float> X, IList<float> Y, IList<float> Z, HashSet<int> idx)
    {
        double mx = 0, my = 0, mz = 0; int n = idx.Count;
        foreach (int i in idx) { mx += X[i]; my += Y[i]; mz += Z[i]; }
        mx /= n; my /= n; mz /= n;
        var c = new double[3, 3];
        foreach (int i in idx)
        {
            double[] q = { X[i] - mx, Y[i] - my, Z[i] - mz };
            for (int r = 0; r < 3; r++) for (int s = 0; s < 3; s++) c[r, s] += q[r] * q[s];
        }
        double[,] v = Jacobi(c, out double[] w);
        var order = new[] { 0, 1, 2 };
        Array.Sort(order, (a, b) => w[a].CompareTo(w[b]));
        var lo = new double[3]; var hi = new double[3];
        for (int k = 0; k < 3; k++) { lo[k] = double.MaxValue; hi[k] = double.MinValue; }
        foreach (int i in idx)
            for (int k = 0; k < 3; k++)
            {
                int a = order[k];
                double d = (X[i] - mx) * v[0, a] + (Y[i] - my) * v[1, a] + (Z[i] - mz) * v[2, a];
                lo[k] = Math.Min(lo[k], d); hi[k] = Math.Max(hi[k], d);
            }
        var p = new Piece();
        double cx = mx, cy = my, cz = mz;
        for (int k = 0; k < 3; k++)
        {
            int a = order[k]; double m = 0.5 * (lo[k] + hi[k]);
            cx += v[0, a] * m; cy += v[1, a] * m; cz += v[2, a] * m;
        }
        p.Cx = cx; p.Cy = cy; p.Cz = cz;
        p.Nx = v[0, order[0]]; p.Ny = v[1, order[0]]; p.Nz = v[2, order[0]];
        p.Depth = hi[0] - lo[0];
        p.Face = Math.Sqrt(Math.Max(0, (hi[1] - lo[1]) * (hi[2] - lo[2])));
        p.Wide = hi[2] - lo[2];
        return p;
    }

    /// <summary>Eigen-decomposition of a symmetric 3x3 (cyclic Jacobi): columns of the result = eigenvectors, w = eigenvalues.</summary>
    private static double[,] Jacobi(double[,] a0, out double[] w)
    {
        var a = (double[,])a0.Clone();
        var v = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int sweep = 0; sweep < 50; sweep++)
        {
            double off = Math.Abs(a[0, 1]) + Math.Abs(a[0, 2]) + Math.Abs(a[1, 2]);
            if (off < 1e-30) break;
            for (int p = 0; p < 2; p++)
                for (int q = p + 1; q < 3; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-300) continue;
                    double theta = 0.5 * Math.Atan2(2 * a[p, q], a[q, q] - a[p, p]);
                    double cs = Math.Cos(theta), sn = Math.Sin(theta);
                    for (int k = 0; k < 3; k++) { double akp = a[k, p], akq = a[k, q]; a[k, p] = cs * akp - sn * akq; a[k, q] = sn * akp + cs * akq; }
                    for (int k = 0; k < 3; k++) { double apk = a[p, k], aqk = a[q, k]; a[p, k] = cs * apk - sn * aqk; a[q, k] = sn * apk + cs * aqk; }
                    for (int k = 0; k < 3; k++) { double vkp = v[k, p], vkq = v[k, q]; v[k, p] = cs * vkp - sn * vkq; v[k, q] = sn * vkp + cs * vkq; }
                }
        }
        w = new[] { a[0, 0], a[1, 1], a[2, 2] };
        return v;
    }
}
