using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Fixed phased arrays on ships (SPY-1A / SPY-1D, a mod's AEGIS, Poliment ...): their flat faces, so a datalink / command line leaves
/// from the face looking at the missile instead of one point for the whole radar (to-do 40, user 2026-10-30). One rule for every
/// ship, no per-ship list:
///  1. the model's shape (readable meshes, once per ship type): flat patches leaning back 5-35 deg, 2.5-6 m across, near square and
///     not a full rectangle (an octagon fills ~83 % of its box), high on the superstructure; the largest group of three or more of the
///     same size facing different ways are the faces (base game: four 3.3 x 3.6 m octagons on the Ticonderoga, Bunker Hill, Alaska);
///  2. else the radar's own hit boxes, when it has three or more (Euromod's Burke: four spheres, coll_spy1_1..4): each box is a face,
///     facing out from the middle of them all;
///  3. else none - the line keeps today's start (the radar's module point).
/// Log: one "Array faces" line per ship type.
/// </summary>
internal static class Arrays
{
    internal struct Face
    {
        internal Vector3 Local;    // centre, in the unit's own axes (world units)
        internal Vector3 Normal;   // outward, unit's own axes
        internal float Radius;     // world units
    }

    private static readonly Dictionary<string, List<Face>> _faces = new Dictionary<string, List<Face>>();
    private static readonly List<Face> None = new List<Face>();

    /// <summary>
    /// A radar that is a fixed multi-face array, not a dish: the game's DatalinkGuidance radars (SPY-1A, SYR-1 ...), or on a ship a
    /// radar with no separate dish that holds 8+ targets and guides (radio command / directed search: a mod's eu_AEGIS_BL*, Poliment).
    /// </summary>
    internal static bool IsArray(SensorSystem s)
    {
        if (!(s is SensorSystemRadar r) || r._baseObject == null || r._baseObject.IsAirUnit) return false;
        if (r._isDatalinkGuidance) return true;
        if (r._sensorObject != null || r._targetChannels < 8 || r._weaponChannels < 1) return false;
        return r._mode == SensorSystemRadar.Mode.RadioCommand || r._type == SensorSystemRadar.RadarType.DirectedSearch;
    }

    /// <summary>The array's face that looks most toward a world point: its centre (world) and radius. False: no faces known.</summary>
    internal static bool FaceToward(SensorSystem s, Vector3 world, out Vector3 start, out float radius, out Vector3 normal)
    {
        start = default;
        normal = default;
        radius = 0f;
        if (!Plugin.ShapeRules.Value) return false;   // to-do 46: shape rules off = the module point
        radius = 0f;
        ObjectBase owner = s?._baseObject;
        if (owner == null || !IsArray(s)) return false;
        List<Face> faces = FacesOf(owner, s);
        if (faces.Count == 0) return false;
        Transform t = owner.transform;
        Vector3 toLocal = t.InverseTransformPoint(world);
        float best = float.MinValue;
        Face pick = faces[0];
        foreach (Face f in faces)
        {
            Vector3 d = toLocal - f.Local;
            d.y = 0f;
            Vector3 n = f.Normal;
            n.y = 0f;
            float score = Vector3.Dot(d.normalized, n.normalized);
            if (score > best) { best = score; pick = f; }
        }
        start = t.TransformPoint(pick.Local);
        normal = t.TransformDirection(pick.Normal);
        radius = pick.Radius;
        return true;
    }

    private static readonly HashSet<string> _fromShape = new HashSet<string>();
    private static readonly Dictionary<string, (int tries, int frame)> _retry = new Dictionary<string, (int, int)>();

    internal static void Forget()
    {
        _faces.Clear();
        _fromShape.Clear();
        _retry.Clear();
    }

    private static List<Face> FacesOf(ObjectBase owner, SensorSystem s)
    {
        string key = (owner._obp?._objectIniName ?? owner.ClassNameShort ?? "?") + "|" + s._systemName;
        // a type whose shape gave no faces is looked at again a few times (a mod's model may come late)
        if (_faces.TryGetValue(key, out List<Face> cached)
            && (_fromShape.Contains(key) || !_retry.TryGetValue(key, out var rt) || rt.tries >= 4 || Time.frameCount - rt.frame < 900)) return cached;
        List<Face> faces = None;
        string how = "none - the line starts at the radar's module point";
        try
        {
            List<Face> shape = FromShape(owner, out string shapeNote);
            if (shapeNote == Waiting) return None;   // asked again next frame, nothing cached or logged yet
            if (shape.Count >= 3) { faces = shape; how = "from the shape: " + shapeNote; _fromShape.Add(key); }
            else
            {
                List<Face> boxes = FromHitBoxes(owner, s);
                if (boxes.Count >= 3) { faces = boxes; how = $"from its {boxes.Count} hit boxes (shape: {shapeNote})"; }
                else how += $" (shape: {shapeNote}; hit boxes {s._colliders.Count})";
            }
        }
        catch (System.Exception e) { Plugin.LogOnce("array-faces", e); }
        if (_faces.Count > 200) { _faces.Clear(); _fromShape.Clear(); _retry.Clear(); }
        _faces[key] = faces;
        int tries = _retry.TryGetValue(key, out var old) ? old.tries + 1 : 1;
        _retry[key] = (tries, Time.frameCount);
        if (tries > 1 && !_fromShape.Contains(key)) return faces;   // logged once; the later tries log only when the shape works
        const float m = GameNumbers.MetresPerUnit;
        var parts = new List<string>();
        foreach (Face f in faces)
            parts.Add($"facing {Mathf.Atan2(f.Normal.x, f.Normal.z) * Mathf.Rad2Deg:0} deg (0 = ahead) leaning {Mathf.Asin(Mathf.Clamp(f.Normal.y, -1f, 1f)) * Mathf.Rad2Deg:0} deg at " +
                      $"{f.Local.z * m:0.0} m ahead / {f.Local.x * m:0.0} m right / {f.Local.y * m:0.0} m up, radius {f.Radius * m:0.0} m");
        Plugin.Log.LogInfo($"Array faces {owner._obp?._objectIniName} / {s._systemName}: {faces.Count}, {how}" + (parts.Count > 0 ? "; " + string.Join("; ", parts) : ""));
        return faces;
    }

    private const string Waiting = "waiting for locked meshes to be copied back";

    /// <summary>Rule 1: flat, leaning-back, panel-sized patches of the readable meshes (unit's own axes, metres for the limits).</summary>
    private static List<Face> FromShape(ObjectBase owner, out string note)
    {
        const float m = GameNumbers.MetresPerUnit;
        var result = new List<Face>();
        List<MeshFilter> filters = Models.DetailedOf(owner);   // (also when the game shows a simpler model far away)
        if (filters == null || filters.Count == 0) { note = "no model"; return result; }
        Matrix4x4 toUnit = owner.transform.worldToLocalMatrix;
        var pos = new List<Vector3>();      // metres, unit axes
        var tri = new List<int>();
        int readable = 0, waiting = 0;
        foreach (MeshFilter mf in filters)
        {
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) continue;
            // locked meshes too: copied back from the graphics card (MeshReader) - a few frames
            if (!MeshReader.Get(mesh, out MeshReader.Data md)) { if (MeshReader.IsPending(mesh)) waiting++; continue; }
            readable++;
            Matrix4x4 mm = toUnit * mf.transform.localToWorldMatrix;
            int b = pos.Count;
            for (int i = 0; i < md.Verts.Length; i++) pos.Add(mm.MultiplyPoint3x4(md.Verts[i]) * m);
            for (int i = 0; i < md.Tris.Length; i++) tri.Add(b + md.Tris[i]);
        }
        if (waiting > 0) { note = Waiting; return result; }
        if (readable == 0) { note = "no readable parts"; return result; }
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (Vector3 p in pos) { lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y); }
        float deck = lo + 0.35f * (hi - lo);
        int n = tri.Count / 3;
        var nrm = new Vector3[n];
        var cen = new Vector3[n];
        var area = new float[n];
        var keep = new bool[n];
        float minUp = Mathf.Sin(5f * Mathf.Deg2Rad), maxUp = Mathf.Sin(35f * Mathf.Deg2Rad);
        for (int i = 0; i < n; i++)
        {
            Vector3 a = pos[tri[3 * i]], b = pos[tri[3 * i + 1]], c = pos[tri[3 * i + 2]];
            Vector3 cr = Vector3.Cross(b - a, c - a);
            float len = cr.magnitude;
            if (len < 1e-6f) continue;
            nrm[i] = cr / len;
            area[i] = 0.5f * len;
            cen[i] = (a + b + c) / 3f;
            keep[i] = nrm[i].y > minUp && nrm[i].y < maxUp && cen[i].y > deck;
        }
        // join triangles that share a corner (welded to 1 cm) and lie in the same plane (normals within 4 deg, 5 cm apart)
        var parent = new int[n];
        for (int i = 0; i < n; i++) parent[i] = i;
        int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        var firstAt = new Dictionary<Vector3Int, int>();
        float cos4 = Mathf.Cos(4f * Mathf.Deg2Rad);
        for (int i = 0; i < n; i++)
        {
            if (!keep[i]) continue;
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = pos[tri[3 * i + k]];
                var q = new Vector3Int(Mathf.RoundToInt(p.x * 100f), Mathf.RoundToInt(p.y * 100f), Mathf.RoundToInt(p.z * 100f));
                if (!firstAt.TryGetValue(q, out int j)) { firstAt[q] = i; continue; }
                if (Vector3.Dot(nrm[i], nrm[j]) > cos4 && Mathf.Abs(Vector3.Dot(nrm[j], cen[i] - cen[j])) < 0.05f)
                {
                    int ri = Find(i), rj = Find(j);
                    if (ri != rj) parent[ri] = rj;
                }
            }
        }
        var groups = new Dictionary<int, List<int>>();
        for (int i = 0; i < n; i++)
        {
            if (!keep[i]) continue;
            int r = Find(i);
            if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>();
            g.Add(i);
        }
        var cands = new List<(Vector3 c, Vector3 nn, float a)>();
        foreach (List<int> g in groups.Values)
        {
            float A = 0f;
            Vector3 nn = Vector3.zero, cc = Vector3.zero;
            foreach (int i in g) { A += area[i]; nn += nrm[i] * area[i]; cc += cen[i] * area[i]; }
            if (A < 5f || A > 30f) continue;
            nn.Normalize();
            cc /= A;
            Vector3 u = Vector3.Cross(Vector3.up, nn);
            if (u.sqrMagnitude < 1e-6f) continue;
            u.Normalize();
            Vector3 v = Vector3.Cross(nn, u);
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            foreach (int i in g)
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = pos[tri[3 * i + k]];
                    float pu = Vector3.Dot(p, u), pv = Vector3.Dot(p, v);
                    u0 = Mathf.Min(u0, pu); u1 = Mathf.Max(u1, pu); v0 = Mathf.Min(v0, pv); v1 = Mathf.Max(v1, pv);
                }
            float w = u1 - u0, h = v1 - v0;
            if (w < 2.5f || w > 6f || h < 2.5f || h > 6f || Mathf.Max(w, h) / Mathf.Min(w, h) > 1.6f) continue;
            float fill = A / (w * h);
            if (fill < 0.7f || fill > 0.95f) continue;   // an octagon or round face, not a plain rectangle (a door, a wall block)
            cands.Add((cc, nn, A));
        }
        // the faces: the largest group of same-size patches (within 15 %) facing different ways (30 deg or more apart)
        List<int> bestSet = null;
        for (int r = 0; r < cands.Count; r++)
        {
            var set = new List<int>();
            for (int i = 0; i < cands.Count; i++)
            {
                if (Mathf.Abs(cands[i].a - cands[r].a) > 0.15f * cands[r].a) continue;
                bool apart = true;
                foreach (int j in set)
                {
                    Vector3 a = cands[i].nn, b = cands[j].nn;
                    a.y = 0f; b.y = 0f;
                    if (Vector3.Angle(a, b) < 30f) { apart = false; break; }
                }
                if (apart) set.Add(i);
            }
            if (bestSet == null || set.Count > bestSet.Count || (set.Count == bestSet.Count && cands[r].a > cands[bestSet[0]].a)) bestSet = set;
        }
        note = $"{readable} readable parts, {cands.Count} panel-like patches";
        if (bestSet == null || bestSet.Count < 3) return result;
        foreach (int i in bestSet)
            result.Add(new Face { Local = cands[i].c / m, Normal = cands[i].nn, Radius = Mathf.Sqrt(cands[i].a / Mathf.PI) / m });
        note += $", {bestSet.Count} the same size facing apart";
        return result;
    }

    /// <summary>Rule 2: three or more hit boxes - each one a face, facing out (level) from the middle of them all.</summary>
    private static List<Face> FromHitBoxes(ObjectBase owner, SensorSystem s)
    {
        var result = new List<Face>();
        if (s._colliders == null || s._colliders.Count < 3) return result;
        Vector3 mid = Vector3.zero;
        foreach (HitBox hb in s._colliders) mid += hb._position;
        mid /= s._colliders.Count;
        foreach (HitBox hb in s._colliders)
        {
            Vector3 d = hb._position - mid;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-8f) continue;
            float r = 0.5f * Mathf.Max(hb._scale.x, Mathf.Max(hb._scale.y, hb._scale.z));
            // a sphere / box around the face: the face itself is about half as wide
            result.Add(new Face { Local = hb._position, Normal = d.normalized, Radius = Mathf.Clamp(r * 0.5f, 1f / GameNumbers.MetresPerUnit, 3f / GameNumbers.MetresPerUnit) });
        }
        return result;
    }
}
