using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// Where an aircraft's radar antenna or a missile's seeker sits, worked out from the model's shape (2026-10-30, to-do 13 / 42 / 43 / 45 /
/// 47; no model marks its radar). Once per type, rotor blades and propellers left out (by name, and on helicopters any part shaped like
/// a blade - very long and very flat - since they reach past the nose). The shape comes from:
/// - the vertices, when the game lets us read them (Mesh.isReadable);
/// - else (locked parts: imported without Read/Write; 108 of the 142 base aircraft have some) a silhouette: the parts are drawn once into two
///   small off-screen pictures, from the side and from above, between frames (Runner.LateUpdate -> Service), and read back - the
///   outline per column gives the same slices. That type uses the old rule until its picture has been read (a frame or so).
/// Rules on those slices:
/// - Nose (every aircraft unless told otherwise, and every missile): the front 35 % of the length in thin slices, each slice's size =
///   the smaller of its half-width and half-height (neither the canopy nor the intakes count); from the start of the nose cone (a thin
///   pitot boom is skipped) aft to where the nose stops growing fast and levels off = the radome's base; the point sits just ahead of
///   it, at the radome's own axis height (mean centre of the cone slices - a booster, engine or intake under the body cannot pull it
///   down), 80 % as wide as the base. An odd nose: 8 % of the length behind the cone start.
/// - Chin / Belly / Top (exceptions [Unit:&lt;aircraft ini&gt;] RadarPosition; our own file holds base-game aircraft only): the biggest
///   bulge of the body's outline there against a smoothed outline (readable models: a narrow strip on the centre line; silhouettes:
///   the whole outline, wings and pods included - less reliable).
/// To-do 125 (2026-12-16, rules in ShapeCore.cs, scored offline on all 376 game models in the shape125 repo):
/// - missiles and torpedoes (not wake-homing): the seeker sits where the nose first reaches 90 % of the body radius (ShapeCore.Seeker),
///   before the nose rule below;
/// - aircraft with a weapons radar (target / weapon channels) and no RadarPosition exception: a part named radar / radome / dome, or a
///   big bulge under the front body (bombers, patrol aircraft, helicopters), before the nose rule (ShapeCore.RadarPlace);
/// - built-in laser designators on a Dummy mount: <see cref="DesignatorPoint"/> (ShapeCore.Designator).
/// All of it on the most detailed model, also when the game shows a simpler one far away (Models.DetailedOf).
/// Nothing usable: the family average measured from the game's models (seeker per guidance kind, radar nose / belly); only a type with
/// no family (top radome) or no model keeps the old rule (90 % of the way from tail to nose, 10 % of the height below the centre).
/// LogOutput.log gets one line per type ("Radar point ..." / "Seeker point ...") and the nose profile.
/// </summary>
internal static class Radome
{
    private struct Point
    {
        internal bool Ok;
        internal Vector3 Local;     // in the unit's own axes
        internal float Radius;      // world units
    }

    private static readonly Dictionary<string, Point> _byType = new Dictionary<string, Point>();
    private static int _version = -1;
    private static string _label = "Radar point";
    private static bool _again;
    private static readonly Dictionary<string, int> _emptyTries = new Dictionary<string, int>(), _retryAt = new Dictionary<string, int>();

    // locked models waiting for their silhouette (taken between frames, one per frame)
    private static readonly Queue<(ObjectBase owner, string key, string hint, string label)> _pending =
        new Queue<(ObjectBase, string, string, string)>();
    private static readonly HashSet<string> _queued = new HashSet<string>();

    /// <summary>
    /// Where a missile's or torpedo's seeker cones start (to-do 45, torpedoes since to-do 125): the rules above; measured once per
    /// ammunition type, only after the launch stage (some weapons fly a stand-in model first, ResourcesMeshForLaunch). Wake-homing
    /// torpedoes (their sensor is not in the nose), bombs, [Display] SeekerFromShape off, or no usable shape: the fixed share of the
    /// length ([Display] SeekerFramePosition) on the box's centre line.
    /// </summary>
    internal static Vector3 SeekerStart(WeaponBase wb, float frac, out float radius)
    {
        radius = -1f;   // no shape: the caller keeps its own width
        bool homing = wb is Missile
            || (wb is Torpedo && wb._ap != null && wb._ap._guidanceType != AmmunitionParameters.GuidanceType.None
                && wb._ap._guidanceType != AmmunitionParameters.GuidanceType.WakeHoming);
        if (LookSettings.SeekerFromShape.Of(Cats.Of(wb)) && homing && wb._flightStage != WeaponBase.FlightStage.Launch
            && wb._flightStage != WeaponBase.FlightStage.DropFromAircraft && Get(wb, out Vector3 p, out radius))
            return p;
        radius = -1f;
        return Models.SeekerPointOf(wb, frac);
    }

    /// <summary>The antenna point and beam-start radius for an aircraft's radar (or a missile's seeker); false = use the old rule.</summary>
    internal static bool Get(ObjectBase owner, out Vector3 world, out float radius)
    {
        world = default;
        radius = 0f;
        if (owner == null || !Plugin.ShapeRules.Value) return false;   // to-do 46: shape rules off = the old rule
        Reset();
        // missiles: by ammunition file name, always the nose (their seeker); aircraft: by type, with the RadarPosition hint
        WeaponBase weapon = owner as WeaponBase;
        string ini = weapon == null ? owner._obp?._objectIniName : null;
        string hint = (ini != null ? Exceptions.Get("Unit", ini, "RadarPosition") : null)?.Trim().ToLowerInvariant() ?? "nose";
        string key = (weapon != null ? weapon._ap?._ammunitionFileName ?? owner.name : owner.ClassNameShort ?? owner.name) + "|" + hint;
        if (!_byType.TryGetValue(key, out Point p))
        {
            if (_queued.Contains(key)) return false;   // its silhouette is on the way
            List<MeshFilter> filters = Models.DetailedOf(owner);
            if (filters == null || filters.Count == 0) return false;   // model not seen yet: try again later
            _label = weapon != null ? "Seeker point" : "Radar point";
            bool locked = false, waiting = false;
            try { p = Find(owner, filters, key, hint, out locked, out waiting); }
            catch (Exception e) { Plugin.LogOnce("radome-" + key, e); p = default; }
            if (waiting) return false;
            if (locked)
            {
                if (DrawLog.On) Plugin.Log.LogInfo($"{_label} {key}: locked model - queued for its silhouette");
                _queued.Add(key);
                _pending.Enqueue((owner, key, hint, _label));
                return false;
            }
            if (!p.Ok) p = FamilyFallback(owner, key, hint);
            _byType[key] = Adjust(p, hint);
            p = _byType[key];
        }
        if (!p.Ok) return false;
        world = owner.transform.TransformPoint(p.Local);
        radius = p.Radius;
        return true;
    }

    /// <summary>Between frames (Runner.LateUpdate): takes one waiting silhouette.</summary>
    internal static void Service()
    {
        if (_pending.Count == 0) return;
        var (owner, key, hint, label) = _pending.Dequeue();
        // a retry of an empty picture waits ~2 s (120 frames)
        if (_retryAt.TryGetValue(key, out int due) && Time.frameCount < due) { _pending.Enqueue((owner, key, hint, label)); return; }
        _queued.Remove(key);
        if (_byType.ContainsKey(key)) return;
        Point p = default;
        if (owner == null || owner.IsDestroyed)
        {
            // not cached: the next one of this type seen queues it again (a short-lived missile could otherwise lose its type for good)
            Plugin.Log.LogInfo($"{label} {key}: gone before its silhouette was drawn - asked again next time");
            return;
        }
        if (owner != null && !owner.IsDestroyed)
        {
            _label = label;
            _again = false;
            try { p = Silhouette(owner, key, hint); }
            catch (Exception e) { Plugin.LogOnce("radome-gpu-" + key, e); p = default; }
            if (_again)
            {
                // an empty picture: back in the queue (one silhouette a frame, so it comes round again after the others)
                _queued.Add(key);
                _retryAt[key] = Time.frameCount + 120;
                _pending.Enqueue((owner, key, hint, label));
                return;
            }
        }
        if (!p.Ok) p = FamilyFallback(owner, key, hint);
        _byType[key] = Adjust(p, hint);
    }

    private static void Reset()
    {
        if (_version == Exceptions.Version) return;
        _byType.Clear(); _queued.Clear(); _pending.Clear(); _designators.Clear(); _tails.Clear(); _waiting.Clear();
        _version = Exceptions.Version;
    }

    /// <summary>
    /// RadarPosition = Intake (nose-intake fighters: MiG-21, J-7 - user 2026-10-30, "slightly too big"): the nose rule measures the
    /// intake ring, but the radar sits in the smaller centre cone - the start shrinks to ~45 % of the ring's width (0.8 -> 0.36).
    /// </summary>
    private static Point Adjust(Point p, string hint)
    {
        if (p.Ok && hint == "intake") p.Radius *= 0.45f;
        return p;
    }

    private static bool RotorName(Transform t, Transform stop)
    {
        for (; t != null && t != stop; t = t.parent)
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("rotor") || n.Contains("blade") || n.Contains("prop")) return true;
        }
        return false;
    }

    /// <summary>A part's box in the unit's axes from its mesh's own bounds (readable or not).</summary>
    private static Bounds PartBox(MeshFilter mf, Matrix4x4 toUnit)
    {
        Bounds lb = mf.sharedMesh.bounds;
        Matrix4x4 m = toUnit * mf.transform.localToWorldMatrix;
        Bounds b = default;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            Vector3 v = m.MultiplyPoint3x4(c);
            if (i == 0) b = new Bounds(v, Vector3.zero); else b.Encapsulate(v);
        }
        return b;
    }

    /// <summary>The parts that count for the shape: no rotor / blade / prop parts, no helicopter blades by shape.</summary>
    private static List<MeshFilter> ShapeParts(ObjectBase owner, List<MeshFilter> filters, out int parts, out int rotors)
    {
        Transform t = owner.transform;
        Matrix4x4 toUnit = t.worldToLocalMatrix;
        parts = 0;
        rotors = 0;
        var kept = new List<MeshFilter>();
        var boxes = new List<Bounds>();
        Bounds whole = default;
        bool any = false;
        foreach (MeshFilter mf in filters)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            parts++;
            if (RotorName(mf.transform, t)) { rotors++; continue; }
            Bounds b = PartBox(mf, toUnit);
            kept.Add(mf);
            boxes.Add(b);
            if (!any) { whole = b; any = true; } else whole.Encapsulate(b);
        }
        if (owner is Helicopter && any)
        {
            float span = Mathf.Max(whole.size.x, whole.size.z);
            for (int k = kept.Count - 1; k >= 0; k--)
            {
                Bounds b = boxes[k];
                float flat = Mathf.Max(b.size.x, b.size.z);
                if (flat > 0.7f * span && b.size.y < 0.05f * flat) { kept.RemoveAt(k); rotors++; }
            }
        }
        return kept;
    }

    private static readonly Dictionary<MeshFilter, MeshReader.Data> _read = new Dictionary<MeshFilter, MeshReader.Data>();

    /// <summary>A type whose parts are still being copied back: since which frame, asked for last, and the parts that came already (MeshReader forgets its own
    /// when many types load at once).</summary>
    private sealed class Wait
    {
        internal int Since, Last;
        internal readonly Dictionary<Mesh, MeshReader.Data> Got = new Dictionary<Mesh, MeshReader.Data>();
    }

    private static readonly Dictionary<string, Wait> _waiting = new Dictionary<string, Wait>();

    /// <summary>
    /// The points and triangles of a unit's parts, into _read. False while a locked part is still being copied back from the graphics card (MeshReader, a few frames):
    /// ask again next frame and keep nothing. unread: solid parts that cannot be read at all, or did not come within 300 frames.
    /// </summary>
    private static bool Read(string key, List<MeshFilter> kept, List<MeshFilter> glass, out int unread)
    {
        _read.Clear();
        int coming = 0, never = 0;
        _waiting.TryGetValue(key, out Wait w);
        void Take(MeshFilter mf, bool solid)
        {
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) return;
            if (w != null && w.Got.TryGetValue(mesh, out MeshReader.Data d) || MeshReader.Get(mesh, out d)) _read[mf] = d;
            else if (MeshReader.IsPending(mesh)) coming++;
            else if (solid) never++;
        }
        foreach (MeshFilter mf in kept) Take(mf, true);
        if (glass != null) foreach (MeshFilter mf in glass) Take(mf, false);
        unread = never;
        if (coming == 0) { _waiting.Remove(key); return true; }
        int now = Time.frameCount;
        if (w == null) _waiting[key] = w = new Wait { Since = now };
        else if (now - w.Last > 30) w.Since = now;   // (not drawn in between)
        w.Last = now;
        foreach (var r in _read) w.Got[r.Key.sharedMesh] = r.Value;
        if (now - w.Since < 300) return false;
        unread += coming;
        return true;
    }

    private static Point Find(ObjectBase owner, List<MeshFilter> filters, string key, string hint, out bool locked, out bool waiting)
    {
        locked = false;
        Transform t = owner.transform;
        Matrix4x4 toUnit = t.worldToLocalMatrix;
        List<MeshFilter> kept = ShapeParts(owner, filters, out int parts, out int rotors), glass = Models.DetailedGlassOf(owner);
        waiting = !Read(key, kept, glass, out _);
        if (waiting) return default;
        int readable = 0;
        var all = new List<Vector3>();
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
        foreach (MeshFilter mf in kept)
        {
            if (!_read.TryGetValue(mf, out MeshReader.Data d)) continue;
            readable++;
            Matrix4x4 m = toUnit * mf.transform.localToWorldMatrix;
            for (int i = 0; i < d.Verts.Length; i++)
            {
                Vector3 v = m.MultiplyPoint3x4(d.Verts[i]);
                all.Add(v);
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }
        }
        string rotorNote = rotors > 0 ? $", {rotors} rotor / blade parts left out" : "";
        // a model with parts that cannot be read: take its shape from a silhouette instead (partly readable ones too - those parts are missing)
        if (kept.Count > 0 && readable < kept.Count)
        {
            locked = true;
            return default;
        }
        if (all.Count < 50) { Plugin.Log.LogInfo($"{_label} {key}: old rule (too little shape left)"); return default; }
        float length = max.z - min.z;
        if (length <= 0f) return default;
        float mpu = Runner.MetersPerUnit * t.lossyScale.z;
        string src = $"readable parts {readable}/{parts}{rotorNote}";
        // to-do 125: the new shape rules first (ShapeCore); exceptions (hint) still win for aircraft
        WeaponBase weapon = owner as WeaponBase;
        ShapeModel sm = Model(kept, glass, toUnit);
        if (sm != null && weapon != null)
        {
            ShapePick sp = sm.Seeker();
            if (sp.Ok) return Pick(sp, sm, mpu, t, key, src);
            Plugin.Log.LogInfo($"{_label} {key}: nose cone end not found - nose rule");
        }
        if (sm != null && weapon == null && hint == "nose" && WeaponsRadar(owner))
        {
            ShapePick rp = sm.RadarPlace(owner is Helicopter);
            if (rp.Ok) return Pick(rp, sm, mpu, t, key, src);
            Plugin.Log.LogInfo($"{_label} {key}: {rp.Rule}");
        }
        // the nose and bulge rules go by slices. A model with locked parts keeps its drawn outline for them (Service), as before: it is whole in every slice, while
        // corner points alone leave slices with only the underside in them (F-4D: antenna 0.4 m too low, a third of the size)
        if (kept.Exists(mf => !mf.sharedMesh.isReadable)) { locked = true; return default; }
        if (hint == "chin" || hint == "belly" || hint == "top")
        {
            BulgeOutline(all, min, max, length, hint == "top", true, out float[] ext, out bool[] has, out float step);
            return BulgeCore(ext, has, step, min, max, length, mpu, t, key, hint, src);
        }
        NoseSlices(all, min, max, length, out var lo, out var hi, out var half, out var count, out float stepN);
        Point nose = NoseCore(lo, hi, half, count, stepN, min, max, length, mpu, t, key, src);
        if (nose.Ok && Section(kept, toUnit, nose.Local, out float secR))
        {
            Plugin.Log.LogInfo($"{_label} {key}: start radius from the real section at the antenna: {secR * mpu:F2} m (was {nose.Radius / t.lossyScale.z * mpu:F2} m from the slice)");
            nose.Radius = secR * t.lossyScale.z;
        }
        return nose;
    }

    /// <summary>
    /// The model's section square to its heading at the antenna's position, from the triangles (not the vertex slices, which a low-poly
    /// missile leaves empty): the largest circle around the antenna that fits inside the section's outline - the nearest of the top,
    /// the bottom and the two sides. The section of all the kept parts together, so it is the skin of whatever the antenna sits in.
    /// </summary>
    private static bool Section(List<MeshFilter> kept, Matrix4x4 toUnit, Vector3 ant, out float radius)
    {
        radius = 0f;
        float yLo = float.MaxValue, yHi = float.MinValue, xLo = float.MaxValue, xHi = float.MinValue;
        var pts = new List<Vector3>();
        foreach (MeshFilter mf in kept)
        {
            if (!_read.TryGetValue(mf, out MeshReader.Data d)) continue;
            Matrix4x4 m = toUnit * mf.transform.localToWorldMatrix;
            pts.Clear();
            for (int i = 0; i < d.Verts.Length; i++) pts.Add(m.MultiplyPoint3x4(d.Verts[i]));
            int[] tri = d.Tris;
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                Vector3 a = pts[tri[k]], b = pts[tri[k + 1]], c = pts[tri[k + 2]];
                bool sa = a.z < ant.z, sb = b.z < ant.z, sc = c.z < ant.z;
                if (sa == sb && sb == sc) continue;
                // two of the three edges cross the plane
                Cross(a, b, sa != sb, ant.z, ref yLo, ref yHi, ref xLo, ref xHi);
                Cross(b, c, sb != sc, ant.z, ref yLo, ref yHi, ref xLo, ref xHi);
                Cross(c, a, sc != sa, ant.z, ref yLo, ref yHi, ref xLo, ref xHi);
            }
        }
        if (yHi < yLo) return false;   // nothing crosses there
        radius = Mathf.Min(Mathf.Min(ant.y - yLo, yHi - ant.y), Mathf.Min(ant.x - xLo, xHi - ant.x));
        return radius > 0f;   // the antenna lies outside the section: keep the slice's answer
    }

    private static void Cross(Vector3 p, Vector3 q, bool crosses, float z, ref float yLo, ref float yHi, ref float xLo, ref float xHi)
    {
        if (!crosses) return;
        float f = (z - p.z) / (q.z - p.z);
        float x = p.x + f * (q.x - p.x), y = p.y + f * (q.y - p.y);
        if (y < yLo) yLo = y;
        if (y > yHi) yHi = y;
        if (x < xLo) xLo = x;
        if (x > xHi) xHi = x;
    }

    // ---- slices from vertices ---------------------------------------------------------------------------------------------------------

    private const int NoseN = 70;   // slices over the front 35 %: each 0.5 % of the length (0 = the tip)
    private const int BulgeN = 100; // slices of 1 % of the length over the whole aircraft

    private static void NoseSlices(List<Vector3> all, Vector3 min, Vector3 max, float length,
        out float[] lo, out float[] hi, out float[] half, out int[] count, out float step)
    {
        float cx = (min.x + max.x) * 0.5f;
        float frontZ = max.z - 0.35f * length;
        step = (max.z - frontZ) / NoseN;
        lo = new float[NoseN]; hi = new float[NoseN]; half = new float[NoseN]; count = new int[NoseN];
        for (int i = 0; i < NoseN; i++) { lo[i] = float.MaxValue; hi[i] = float.MinValue; }
        foreach (Vector3 v in all)
        {
            if (v.z < frontZ) continue;
            int i = Mathf.Clamp((int)((max.z - v.z) / step), 0, NoseN - 1);
            count[i]++;
            lo[i] = Mathf.Min(lo[i], v.y);
            hi[i] = Mathf.Max(hi[i], v.y);
            half[i] = Mathf.Max(half[i], Mathf.Abs(v.x - cx));
        }
    }

    private static void BulgeOutline(List<Vector3> all, Vector3 min, Vector3 max, float length, bool top, bool centreStrip,
        out float[] ext, out bool[] has, out float step)
    {
        float cx = (min.x + max.x) * 0.5f;
        float band = 0.05f * length;   // a narrow strip on the centre line: the fuselage, not wings, engines or pylons
        step = length / BulgeN;
        ext = new float[BulgeN]; has = new bool[BulgeN];
        for (int i = 0; i < BulgeN; i++) ext[i] = top ? float.MinValue : float.MaxValue;
        foreach (Vector3 v in all)
        {
            if (centreStrip && Mathf.Abs(v.x - cx) > band) continue;
            int i = Mathf.Clamp((int)((max.z - v.z) / step), 0, BulgeN - 1);
            has[i] = true;
            ext[i] = top ? Mathf.Max(ext[i], v.y) : Mathf.Min(ext[i], v.y);
        }
    }

    // ---- the rules on slices ------------------------------------------------------------------------------------------------------------

    private static Point NoseCore(float[] lo, float[] hi, float[] half, int[] count, float step, Vector3 min, Vector3 max, float length,
        float mpu, Transform t, string key, string src)
    {
        Point fail = default;
        const int N = NoseN;
        var r = new float[N];
        for (int i = 0; i < N; i++) r[i] = count[i] == 0 ? 0f : Mathf.Min(half[i], (hi[i] - lo[i]) * 0.5f);
        // forward fuselage size: the largest slice 10-30 % of the length behind the tip
        float rRef = 0f;
        for (int i = (int)(N * 0.10f / 0.35f); i < N * 0.30f / 0.35f; i++) rRef = Mathf.Max(rRef, r[i]);
        int filled = 0;
        for (int i = 0; i < N; i++) if (count[i] > 0) filled++;
        if (rRef <= 0f)
        {
            Plugin.Log.LogInfo($"{_label} {key}: no forward fuselage in the front slices ({filled}/{N} slices filled; model box {(max - min).x * mpu:F1} x " +
                               $"{(max - min).y * mpu:F1} x {length * mpu:F1} m; {src}) - old rule");
            return fail;
        }
        // the nose cone starts where the body first reaches 15 % of that (a pitot boom ahead of it is thinner)
        int cone = -1;
        for (int i = 0; i < N; i++) if (r[i] >= 0.15f * rRef) { cone = i; break; }
        if (cone < 0) { Plugin.Log.LogInfo($"{_label} {key}: no nose cone found ({filled}/{N} slices filled; {src}) - old rule"); return fail; }
        // the radome base: from the cone start aft, where the nose stops growing fast and levels off - the first slice at least half
        // the forward fuselage's size that grows less than 8 % over the next 4 % of the length (the intakes and the canopy further aft
        // make the forward fuselage bigger, so a fixed share of it put the F-15's base far behind its radome); else 85 % of that size
        int ahead = Mathf.Max(1, Mathf.RoundToInt(0.04f * length / step));
        int baseI = -1;
        for (int i = cone; i + ahead < N; i++)
            if (r[i] >= 0.5f * rRef && r[i + ahead] - r[i] < 0.08f * r[i]) { baseI = i; break; }
        string how = "levels off";
        if (baseI < 0) { for (int i = cone; i < N; i++) if (r[i] >= 0.85f * rRef) { baseI = i; break; } how = "85 % of the fuselage"; }
        float zCone = max.z - (cone + 0.5f) * step;
        float coneLen = baseI < 0 ? -1f : zCone - (max.z - (baseI + 0.5f) * step);
        // a radome 3-20 % of the length long; outside that the shape is not a plain nose cone: the base 8 % of the length behind the
        // cone start, still on the nose's own centre line (not the whole model's, which the tail fins pull up)
        if (coneLen < 0.03f * length || coneLen > 0.20f * length)
        {
            Plugin.Log.LogInfo($"{_label} {key}: nose cone {(coneLen < 0f ? "not found" : $"{coneLen / length * 100f:F0} % of the length")}, " +
                "using 8 % of the length behind the cone start");
            baseI = Mathf.Clamp(cone + Mathf.RoundToInt(0.08f * length / step), 0, N - 1);
            while (baseI > cone && count[baseI] == 0) baseI--;
            coneLen = zCone - (max.z - (baseI + 0.5f) * step);
            how = "fixed 8 %";
        }
        float zBase = max.z - (baseI + 0.5f) * step;
        // the antenna: a little behind the radome's base (user 2026-11-02: "show to back a little bit, too close to nose"; was 10 % of the
        // cone's length ahead of the base)
        float zAnt = zBase - 0.15f * coneLen;
        // the height: the radome's own axis - the mean centre of the nose-cone slices (tip side of the base), where nothing else is
        // attached; a booster, engine or intake under the body (SS-N-12, AS-2) can reach forward into the base slice and pull its middle
        // down (user 2026-10-30: the old point sat below the radar dome because the booster made the model taller)
        float ySum = 0f;
        int yN = 0;
        for (int i = cone; i <= baseI; i++) if (count[i] > 0) { ySum += (lo[i] + hi[i]) * 0.5f; yN++; }
        float yAnt = yN > 0 ? ySum / yN : (lo[baseI] + hi[baseI]) * 0.5f;
        float cx = (min.x + max.x) * 0.5f;
        // the start disc: the largest circle around the antenna that fits inside the model's section there (user 2026-10-30: it was a share
        // of the slice's size, and the Sandbox cone / Lynx beam started wider than the nose). From vertex slices here (silhouettes);
        // readable meshes redo it from the real section (Section). The disc's own width is not scaled by a factor either way.
        float rStart = Mathf.Min(Mathf.Min(yAnt - lo[baseI], hi[baseI] - yAnt), half[baseI]);
        if (rStart <= 0f) rStart = 0.5f * r[baseI];   // the antenna height is outside the slice (a very uneven nose): half its size
        var p = new Point { Ok = true, Local = new Vector3(cx, yAnt, zAnt), Radius = rStart * t.lossyScale.z };
        // the nose profile, so a wrong pick can be checked: size (m) every 1 % of the length from the tip, and the slice centre's height
        var prof = new System.Text.StringBuilder();
        for (int i = 0; i < N; i += 2)
            prof.Append(count[i] == 0 ? "-/- " : $"{r[i] * mpu:F2}/{((lo[i] + hi[i]) * 0.5f - (min.y + max.y) * 0.5f) * mpu:F1} ");
        Plugin.Log.LogInfo($"{_label} {key} profile (size/centre m, every 1 % from the tip; cone start {cone / 2}, base {baseI / 2}): {prof}");
        Plugin.Log.LogInfo($"{_label} {key}: from the shape ({how}) - nose cone {coneLen * mpu:F1} m ({coneLen / length * 100f:F0} % of {length * mpu:F1} m), " +
            $"start radius {rStart * mpu:F2} m (nose size {r[baseI] * mpu:F2} m), antenna {(max.z - zAnt) * mpu:F1} m behind the tip, {(yAnt - (min.y + max.y) * 0.5f) * mpu:F2} m above the centre; {src}");
        return p;
    }

    /// <summary>A chin, belly or top radome: the biggest bulge of the body's outline.</summary>
    private static Point BulgeCore(float[] ext, bool[] has, float step, Vector3 min, Vector3 max, float length, float mpu, Transform t,
        string key, string hint, string src)
    {
        Point fail = default;
        bool top = hint == "top";
        float from = hint == "chin" ? 0f : hint == "belly" ? 0.03f : 0.15f;   // share of the length behind the tip
        float to = hint == "chin" ? 0.40f : hint == "belly" ? 0.70f : 0.85f;
        const int N = BulgeN;
        // the body's smoothed outline: the median over +-10 % of the length; the bulge = how far the outline sticks out beyond it
        int i0 = Mathf.RoundToInt(from * N), i1 = Mathf.RoundToInt(to * N);
        int best = -1;
        float bestD = 0f;
        var window = new List<float>();
        for (int i = i0; i < i1 && i < N; i++)
        {
            if (!has[i]) continue;
            window.Clear();
            for (int j = Mathf.Max(0, i - 10); j <= Mathf.Min(N - 1, i + 10); j++) if (has[j]) window.Add(ext[j]);
            window.Sort();
            float baseline = window[window.Count / 2];
            float d = top ? ext[i] - baseline : baseline - ext[i];
            if (best < 0 || d > bestD) { best = i; bestD = d; }
        }
        if (best < 0) { Plugin.Log.LogInfo($"{_label} {key}: {hint} - no outline found, old rule"); return fail; }
        float depth = Mathf.Max(bestD, 0.01f * length);
        float z = max.z - (best + 0.5f) * step;
        float y = top ? ext[best] - 0.5f * depth : ext[best] + 0.5f * depth;   // inside the bulge, half its depth from the outer face
        float cx = (min.x + max.x) * 0.5f;
        var p = new Point { Ok = true, Local = new Vector3(cx, y, z), Radius = 0.4f * depth * t.lossyScale.z };
        Plugin.Log.LogInfo($"{_label} {key}: {hint} radome from the shape - bulge {bestD * mpu:F2} m deep, {(max.z - z) * mpu:F1} m behind the tip " +
            $"({(max.z - z) / length * 100f:F0} % of {length * mpu:F1} m); {src}");
        return p;
    }

    // ---- to-do 125: ShapeCore glue -------------------------------------------------------------------------------------------------

    private static readonly Dictionary<string, Point> _designators = new Dictionary<string, Point>();

    /// <summary>The readable parts (and readable glass parts) in the unit's axes for ShapeCore; null = no usable main body.</summary>
    private static ShapeModel Model(List<MeshFilter> kept, List<MeshFilter> glass, Matrix4x4 toUnit)
    {
        var sm = new ShapeModel();
        void Add(MeshFilter mf, bool isGlass)
        {
            if (mf == null || !_read.TryGetValue(mf, out MeshReader.Data d)) return;
            // the part's object name and its mesh's name: either can carry the hint (tramwindow, MINIGLASS, _irst ...)
            var p = new ShapePart { Name = mf.name + "|" + mf.sharedMesh.name, Glass = isGlass };
            Matrix4x4 m = toUnit * mf.transform.localToWorldMatrix;
            for (int i = 0; i < d.Verts.Length; i++) { Vector3 v = m.MultiplyPoint3x4(d.Verts[i]); p.X.Add(v.x); p.Y.Add(v.y); p.Z.Add(v.z); }
            p.Tri.AddRange(d.Tris);
            sm.Parts.Add(p);
        }
        foreach (MeshFilter mf in kept) Add(mf, false);
        if (glass != null) foreach (MeshFilter mf in glass) Add(mf, true);
        return sm.Prepare() ? sm : null;
    }

    private static Point Pick(ShapePick sp, ShapeModel sm, float mpu, Transform t, string key, string src)
    {
        Plugin.Log.LogInfo($"{_label} {key}: {sp.Rule} - {sp.Share * 100f:F0} % of {sm.L * mpu:F1} m behind the tip, " +
                           $"{(sp.Y - 0.5f * (sm.Body.MinY + sm.Body.MaxY)) * mpu:F2} m above the body's centre, start radius {sp.Radius * mpu:F2} m; {src}");
        return new Point { Ok = true, Local = new Vector3(sp.X, sp.Y, sp.Z), Radius = sp.Radius * t.lossyScale.z };
    }

    /// <summary>The unit has a radar that tracks or guides for munitions: Scene.RoleOf Track (Type=Targeting) or SearchAndTrack (a weapon
    /// lists it), game data, no list. Only those draw lock / guidance beams, so only they need a placement beyond the nose; search-only
    /// radars (AEW, maritime, weather) keep the nose rule (user 2026-12-16: "only tracking sensor is supposed to have 'em"). Not the
    /// channel counts: =1 sits in nearly every sensors.ini entry.</summary>
    private static bool WeaponsRadar(ObjectBase owner)
    {
        var list = owner?._obp?._sensorSystems;
        if (list == null) return false;
        foreach (SensorSystem s in list)
        {
            var role = Scene.RoleOf(s);
            if (role == Scene.RadarRole.Track || role == Scene.RadarRole.SearchAndTrack) return true;
        }
        return false;
    }

    /// <summary>The family a type falls back to (ShapeCore.FamilyNumbers); null = none (top radomes): the old rule.</summary>
    private static string FamilyFor(ObjectBase owner, string hint)
    {
        if (owner is WeaponBase w)
        {
            string g = null;
            switch (w._ap != null ? w._ap._guidanceType : AmmunitionParameters.GuidanceType.None)
            {
                case AmmunitionParameters.GuidanceType.IRHoming: g = "IR"; break;
                case AmmunitionParameters.GuidanceType.TVHoming: g = "TV"; break;
                case AmmunitionParameters.GuidanceType.ActiveRadarHoming: g = "ARH"; break;
                case AmmunitionParameters.GuidanceType.SemiActiveRadarHoming: g = "SARH"; break;
                case AmmunitionParameters.GuidanceType.AntiRadiationHoming: g = "ARM"; break;
                case AmmunitionParameters.GuidanceType.LaserHoming: g = "LASER"; break;
            }
            return ShapeModel.SeekerFamily(w is Torpedo, g);
        }
        if (hint == "chin" || hint == "belly") return owner is Helicopter ? "radar helicopter belly" : "radar belly";
        if (hint == "nose" || hint == "intake") return "radar nose";
        return null;
    }

    /// <summary>No rule was clear-cut: the family average on the model's box (locked models too). Old rule only without a family or a box.</summary>
    private static Point FamilyFallback(ObjectBase owner, string key, string hint, string family = null, bool quiet = false)
    {
        family ??= FamilyFor(owner, hint);
        if (family == null || owner == null) return default;
        List<MeshFilter> filters = Models.DetailedOf(owner);
        if (filters == null || filters.Count == 0) return default;
        Transform t = owner.transform;
        Matrix4x4 toUnit = t.worldToLocalMatrix;
        List<MeshFilter> kept = ShapeParts(owner, filters, out _, out _);
        if (kept.Count == 0) return default;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
        foreach (MeshFilter mf in kept) { Bounds b = PartBox(mf, toUnit); min = Vector3.Min(min, b.min); max = Vector3.Max(max, b.max); }
        float length = max.z - min.z, h = max.y - min.y;
        if (length <= 0f) return default;
        ShapeModel.FamilyNumbers(ref family, out float share, out float height, out float radius);
        // the box's height includes tail fins: the point is kept inside the box, off its top and bottom faces
        float y = Mathf.Clamp(0.5f * (min.y + max.y) + height * h, min.y + 0.05f * h, max.y - 0.05f * h);
        var p = new Point { Ok = true, Local = new Vector3(0.5f * (min.x + max.x), y, max.z - share * length), Radius = radius * length * t.lossyScale.z };
        float mpu = Runner.MetersPerUnit * t.lossyScale.z;
        if (!quiet) Plugin.Log.LogInfo($"{_label} {key}: family average ({family}) - {share * 100f:F0} % of {length * mpu:F1} m behind the tip, start radius {radius * length * mpu:F2} m");
        return p;
    }

    /// <summary>
    /// To-do 125: where a built-in laser designator sits, for one whose mount is the game's Dummy (at the unit's origin): from the model
    /// (ShapeCore.Designator: named sensor part -> glass window under the nose -> small part under the front body -> angled face of a
    /// radar-less nose -> bump under the belly when the nose holds a radar), else the family average under the chin. Once per type.
    /// </summary>
    internal static bool DesignatorPoint(ObjectBase owner, out Vector3 world, out float radius)
    {
        world = default;
        radius = 0f;
        if (owner == null || !Plugin.ShapeRules.Value) return false;
        Reset();
        string key = (owner.ClassNameShort ?? owner.name) + "|designator";
        if (!_designators.TryGetValue(key, out Point p))
        {
            List<MeshFilter> filters = Models.DetailedOf(owner);
            if (filters == null || filters.Count == 0) return false;   // model not seen yet
            string label = _label;
            _label = "Designator point";
            bool waiting = false;
            try
            {
                p = FindDesignator(owner, filters, key, out waiting);
                if (waiting) p = FamilyFallback(owner, key, "chin", "designator chin", quiet: true);   // (for these few frames, not kept)
            }
            catch (Exception e) { Plugin.LogOnce("radome-des-" + key, e); p = default; }
            _label = label;
            if (!waiting) _designators[key] = p;
        }
        if (!p.Ok) return false;
        world = owner.transform.TransformPoint(p.Local);
        radius = p.Radius;
        return true;
    }

    private static Point FindDesignator(ObjectBase owner, List<MeshFilter> filters, string key, out bool waiting)
    {
        Transform t = owner.transform;
        Matrix4x4 toUnit = t.worldToLocalMatrix;
        List<MeshFilter> kept = ShapeParts(owner, filters, out int parts, out _), glass = Models.DetailedGlassOf(owner);
        waiting = !Read(key, kept, glass, out int unread);
        if (waiting) return default;
        ShapeModel sm = unread > 0 ? null : Model(kept, glass, toUnit);
        if (sm == null)
            return FamilyFallback(owner, key + (unread > 0 ? " (locked model)" : " (no body)"), "chin", "designator chin");
        ShapePick d = sm.Designator(WeaponsRadar(owner));
        if (!d.Ok) d = sm.Family(d.Place == "nose" ? "designator nose" : "designator chin");
        return Pick(d, sm, Runner.MetersPerUnit * t.lossyScale.z, t, key, $"{parts} parts");
    }

    // ---- tail radars ---------------------------------------------------------------------------------------------------------------

    private static readonly Dictionary<string, Point> _tails = new Dictionary<string, Point>();

    /// <summary>
    /// A radar at the tail (tail-gun fire control or tail warning: Fan Tail, MD-9, AN/ALQ-153, Red Steer). Game data says which: the
    /// game turns its mount backwards (MountRotation 0,180,0), or puts it in the rear quarter of the model. Not where: several mods
    /// and base aircraft copy one MountPosition (Victor / Vulcan carry the Tu-16K's, off their own tails).
    /// </summary>
    internal static bool IsTailRadar(SensorSystem s, ObjectBase owner)
    {
        if (!(s is SensorSystemRadar) || owner == null) return false;
        GameObject mount = s._mountObject;
        if (mount != null && mount.transform != owner.transform && Vector3.Dot(mount.transform.forward, owner.transform.forward) < -0.5f) return true;
        Vector3 at = mount != null && mount.transform != owner.transform ? mount.transform.position : s.SensorPosition;
        float z = owner.transform.InverseTransformPoint(at).z;
        // rear quarter, or up to 10 % of the length behind the tail (a copied position off a shorter model)
        float rearQuarter = owner.transform.InverseTransformPoint(Models.SeekerPointOf(owner, 0.25f)).z;
        float tailEnd = owner.transform.InverseTransformPoint(Models.SeekerPointOf(owner, 0f)).z;
        return z < rearQuarter && z > tailEnd - 0.1f * (rearQuarter - tailEnd) / 0.25f;
    }

    /// <summary>
    /// Where a tail radar sits, from the model (ShapeCore.Tail: a part named radar / turret / gun in the rear 15 % - on its top; else the
    /// tail cone at the rear end of the body below the fin). No clear pick (locked model, no body): the game's own position when it is
    /// inside the model, else the rear end of the model's centre line. Once per type.
    /// </summary>
    internal static bool TailPoint(SensorSystem s, ObjectBase owner, out Vector3 world, out float radius)
    {
        world = default;
        radius = 0f;
        if (owner == null || !Plugin.ShapeRules.Value) return false;
        Reset();
        string key = (owner.ClassNameShort ?? owner.name) + "|tail";
        if (!_tails.TryGetValue(key, out Point p))
        {
            List<MeshFilter> filters = Models.DetailedOf(owner);
            if (filters == null || filters.Count == 0) return false;   // model not seen yet
            string label = _label;
            _label = "Tail radar point";
            bool waiting = false;
            try { p = FindTail(owner, filters, key, out waiting); }
            catch (Exception e) { Plugin.LogOnce("radome-tail-" + key, e); p = default; }
            _label = label;
            if (!waiting) _tails[key] = p;
        }
        if (p.Ok)
        {
            world = owner.transform.TransformPoint(p.Local);
            radius = p.Radius;
            return true;
        }
        // no shape pick: the game's position if it is on the model, else the rear end of the centre line (3 % in from the tail)
        float w = 0.5f * 0.05f * Models.WidthOf(owner);
        world = Models.InBox(owner, s.SensorPosition, 0f) ? s.SensorPosition : Models.SeekerPointOf(owner, 0.03f);
        radius = w;
        return true;
    }

    private static Point FindTail(ObjectBase owner, List<MeshFilter> filters, string key, out bool waiting)
    {
        Transform t = owner.transform;
        Matrix4x4 toUnit = t.worldToLocalMatrix;
        List<MeshFilter> kept = ShapeParts(owner, filters, out int parts, out _), glass = Models.DetailedGlassOf(owner);
        waiting = !Read(key, kept, glass, out int unread);
        if (waiting) return default;
        if (unread > 0) { Plugin.Log.LogInfo($"{_label} {key}: locked model - the game's position or the rear end"); return default; }
        ShapeModel sm = Model(kept, glass, toUnit);
        if (sm == null) { Plugin.Log.LogInfo($"{_label} {key}: no body - the game's position or the rear end"); return default; }
        ShapePick tp = sm.Tail();
        if (!tp.Ok) { Plugin.Log.LogInfo($"{_label} {key}: {tp.Rule} - the game's position or the rear end"); return default; }
        return Pick(tp, sm, Runner.MetersPerUnit * t.lossyScale.z, t, key, $"{parts} parts");
    }

    // ---- silhouettes for locked models -----------------------------------------------------------------------------------------------

    private const int SilW = 512, SilH = 128;   // pixels along the length / across
    private const float Margin = 0.04f;         // picture border kept free (the left strip holds the orientation mark)
    private static RenderTexture _rt;
    private static Texture2D _tex;
    private static Material _solid;

    /// <summary>
    /// Draws the unit's parts into a small off-screen picture, viewed along one of its axes, and returns per column (along the length)
    /// the lowest and highest filled row as positions in the unit's axes; NaN where the column is empty. A mark is drawn in the top-left
    /// corner first, so a picture read back upside down (some graphics back-ends) is noticed and turned round.
    /// </summary>
    private static bool Picture(List<MeshFilter> parts, Matrix4x4 toUnit, Vector3 min, Vector3 max, bool fromAbove,
        out float[] colLo, out float[] colHi)
    {
        colLo = colHi = null;
        if (_rt == null)
        {
            _rt = new RenderTexture(SilW, SilH, 0, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
            _rt.Create();
            _tex = new Texture2D(SilW, SilH, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        }
        if (_solid == null)
        {
            Shader sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) return false;
            _solid = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            _solid.SetInt("_SrcBlend", (int)BlendMode.One);
            _solid.SetInt("_DstBlend", (int)BlendMode.Zero);
            _solid.SetInt("_Cull", (int)CullMode.Off);
            _solid.SetInt("_ZWrite", 0);
            _solid.SetInt("_ZTest", (int)CompareFunction.Always);
            _solid.color = Color.white;
        }
        float lenSpan = Mathf.Max(max.z - min.z, 1e-6f);
        float acrossMin = fromAbove ? min.x : min.y, acrossSpan = Mathf.Max(fromAbove ? max.x - min.x : max.y - min.y, 1e-6f);
        float k = 1f - 2f * Margin;
        // unit axes -> picture [0,1]: u = along the length (z), v = across (y from the side, x from above)
        Matrix4x4 proj = Matrix4x4.zero;
        proj.m02 = k / lenSpan; proj.m03 = Margin - k * min.z / lenSpan;
        if (fromAbove) { proj.m10 = k / acrossSpan; } else { proj.m11 = k / acrossSpan; }
        proj.m13 = Margin - k * acrossMin / acrossSpan;
        proj.m33 = 1f;

        RenderTexture prev = RenderTexture.active;
        bool pushed = false;   // popped in finally: a throw must not leave the GL matrix stack pushed (bug list 2026-11-12 #39)
        try
        {
            RenderTexture.active = _rt;
            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
            GL.PushMatrix();
            pushed = true;
            GL.LoadOrtho();
            _solid.SetPass(0);
            // the orientation mark: top-left corner, inside the left border strip
            GL.Begin(GL.QUADS);
            GL.Color(Color.white);
            GL.Vertex3(0f, 0.97f, 0f); GL.Vertex3(0.01f, 0.97f, 0f); GL.Vertex3(0.01f, 1f, 0f); GL.Vertex3(0f, 1f, 0f);
            GL.End();
            foreach (MeshFilter mf in parts)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                Matrix4x4 m = proj * toUnit * mf.transform.localToWorldMatrix;
                Mesh mesh = mf.sharedMesh;
                for (int s = 0; s < Mathf.Max(1, mesh.subMeshCount); s++) Graphics.DrawMeshNow(mesh, m, s);
            }
            GL.PopMatrix();
            pushed = false;
            _tex.ReadPixels(new Rect(0, 0, SilW, SilH), 0, 0, false);
            _tex.Apply(false);
        }
        finally
        {
            if (pushed) GL.PopMatrix();
            RenderTexture.active = prev;
        }
        Color32[] px = _tex.GetPixels32();
        // where did the mark land? top rows (as drawn) or bottom rows (read back upside down)
        int markTop = 0, markBottom = 0;
        for (int x = 0; x < 3; x++)
        {
            for (int y = SilH - 3; y < SilH; y++) if (px[y * SilW + x].a > 128) markTop++;
            for (int y = 0; y < 3; y++) if (px[y * SilW + x].a > 128) markBottom++;
        }
        if (markTop == 0 && markBottom == 0) return false;   // nothing drawn: no usable picture
        bool flipped = markBottom > markTop;
        colLo = new float[SilW];
        colHi = new float[SilW];
        int firstCol = Mathf.CeilToInt(0.02f * SilW);   // left of this is the mark's strip
        for (int x = 0; x < SilW; x++)
        {
            colLo[x] = colHi[x] = float.NaN;
            if (x < firstCol) continue;
            int lowRow = -1, highRow = -1;
            for (int y = 0; y < SilH; y++)
            {
                if (px[y * SilW + x].a <= 128) continue;
                int row = flipped ? SilH - 1 - y : y;
                if (lowRow < 0 || row < lowRow) lowRow = row;
                if (row > highRow) highRow = row;
            }
            if (lowRow < 0) continue;
            colLo[x] = acrossMin + ((lowRow / (float)SilH) - Margin) / k * acrossSpan;
            colHi[x] = acrossMin + (((highRow + 1) / (float)SilH) - Margin) / k * acrossSpan;
        }
        return true;
    }

    /// <summary>The shape of a locked model from its side and top silhouettes, then the same rules.</summary>
    private static Point Silhouette(ObjectBase owner, string key, string hint)
    {
        Point fail = default;
        Transform t = owner.transform;
        Matrix4x4 toUnit = t.worldToLocalMatrix;
        List<MeshFilter> filters = Models.DetailedOf(owner);
        if (filters == null || filters.Count == 0) { Plugin.Log.LogInfo($"{_label} {key}: silhouette - no model parts, old rule"); return fail; }
        List<MeshFilter> kept = ShapeParts(owner, filters, out int parts, out int rotors);
        if (kept.Count == 0) { Plugin.Log.LogInfo($"{_label} {key}: silhouette - no shape parts left ({parts}), old rule"); return fail; }
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
        foreach (MeshFilter mf in kept) { Bounds b = PartBox(mf, toUnit); min = Vector3.Min(min, b.min); max = Vector3.Max(max, b.max); }
        float length = max.z - min.z;
        if (length <= 0f) { Plugin.Log.LogInfo($"{_label} {key}: silhouette - no length, old rule"); return fail; }
        if (!Picture(kept, toUnit, min, max, false, out float[] sideLo, out float[] sideHi)
            || !Picture(kept, toUnit, min, max, true, out float[] topLo, out float[] topHi))
        {
            Plugin.Log.LogInfo($"{_label} {key}: locked model, silhouette failed - old rule");
            return fail;
        }
        // an empty picture (nothing of the model drawn into it - seen 2026-10-31 on the MiG-21bis while the AA-2C right after it drew
        // fine): not trusted; the type is drawn again a little later, up to 3 times (Service), before the old rule
        int drawn = 0;
        for (int c = 0; c < SilW; c++) if (!float.IsNaN(sideLo[c]) && !float.IsNaN(topLo[c])) drawn++;
        if (drawn == 0)
        {
            int tries = _emptyTries.TryGetValue(key, out int n0) ? n0 + 1 : 1;
            _emptyTries[key] = tries;
            Plugin.Log.LogInfo($"{_label} {key}: silhouette came back empty (try {tries} of 3){(tries < 3 ? " - drawn again shortly" : " - old rule")}");
            _again = tries < 3;
            return fail;
        }
        float mpu = Runner.MetersPerUnit * t.lossyScale.z;
        string src = $"silhouette (locked model, {parts} parts{(rotors > 0 ? $", {rotors} rotor / blade parts left out" : "")})";
        float k = 1f - 2f * Margin;
        // the column holding a position along the length
        int Col(float z) => Mathf.Clamp(Mathf.FloorToInt((Margin + k * (z - min.z) / length) * SilW), 0, SilW - 1);
        float cx = (min.x + max.x) * 0.5f;
        if (hint == "chin" || hint == "belly" || hint == "top")
        {
            bool top = hint == "top";
            float stepB = length / BulgeN;
            var ext = new float[BulgeN]; var has = new bool[BulgeN];
            for (int i = 0; i < BulgeN; i++)
            {
                float zHi = max.z - i * stepB, zLo = zHi - stepB;
                ext[i] = top ? float.MinValue : float.MaxValue;
                for (int c = Col(zLo); c <= Col(zHi); c++)
                {
                    float v = top ? sideHi[c] : sideLo[c];
                    if (float.IsNaN(v)) continue;
                    has[i] = true;
                    ext[i] = top ? Mathf.Max(ext[i], v) : Mathf.Min(ext[i], v);
                }
            }
            return BulgeCore(ext, has, stepB, min, max, length, mpu, t, key, hint, src + "; whole outline, wings and pods included");
        }
        float frontZ = max.z - 0.35f * length;
        float step = (max.z - frontZ) / NoseN;
        var lo = new float[NoseN]; var hi = new float[NoseN]; var half = new float[NoseN]; var count = new int[NoseN];
        for (int i = 0; i < NoseN; i++)
        {
            lo[i] = float.MaxValue; hi[i] = float.MinValue;
            float zHi = max.z - i * step, zLo = zHi - step;
            for (int c = Col(zLo); c <= Col(zHi); c++)
            {
                if (float.IsNaN(sideLo[c]) || float.IsNaN(topLo[c])) continue;
                count[i]++;
                lo[i] = Mathf.Min(lo[i], sideLo[c]);
                hi[i] = Mathf.Max(hi[i], sideHi[c]);
                half[i] = Mathf.Max(half[i], Mathf.Max(Mathf.Abs(topLo[c] - cx), Mathf.Abs(topHi[c] - cx)));
            }
        }
        return NoseCore(lo, hi, half, count, step, min, max, length, mpu, t, key, src);
    }
}
