using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// Model shading (to-do 58, option 2; user 2026-11-09, look picked in SensorView/demos/model-shading.html). Each model part is drawn
/// from a copy of its mesh with a colour per vertex. Since 2026-12-23 the look is War Thunder's sensor view (user, five pictures: "right now it is just slightly better plastic look"): matte, a light
/// that stands still in the world ([Models] ShadeLightFixed, ShadeLightAngle from north, ShadeLightHeight), the side colour near full toward it, running a little toward white (ShadeGlowWhite), and about a
/// third as bright away from it (ShadeDark), where a faint light from below keeps the shape; then contrast and saturation. Glow, sheen and rim are still there, 0 by default. Models.DrawOne adds the
/// silhouette line (ShadeOutline); the style has its own opacity (ShadeOpacity). The surface is plain: panel lines and markings from the paint were tried and taken out again (user, 2026-12-23).
/// The colours are worked out on the CPU in the part's own axes, again only when the part, the camera or a setting has changed by a
/// noticeable amount, within a vertex budget per frame; a part whose mesh is still being copied back from the graphics card (locked
/// base-game meshes, MeshReader) is drawn flat until it is ready. Normals are the model's own, else from the triangles (the game's
/// meshes split vertices at hard edges, so those stay hard).
/// </summary>
internal static class ModelShade
{
    private sealed class Src
    {
        internal Mesh Copy;
        internal Vector3[] V, N;
        internal object Uploaded;   // the instance whose colours the copy holds now
    }

    private sealed class Inst
    {
        internal Color32[] Cols;
        internal Matrix4x4 M;
        internal Vector3 CamPos, CamFwd;
        internal Color Base;
        internal int Version = -1;
        // worker thread (2026-11-10): the colours are worked out off the game's thread into Next, then swapped in on the game's thread
        internal volatile int State;   // 0 idle, 1 being worked out, 2 Next is ready
        internal Color32[] Next;
        internal Matrix4x4 NM;
        internal Vector3 NCamPos, NCamFwd;
        internal Color NBase;
        internal int NVersion;
    }

    private static int _inFlight;
    private const int MaxInFlight = 48;   // parts being shaded at once on the thread pool; the rest wait a frame

    private static readonly Dictionary<int, Src> _src = new Dictionary<int, Src>();
    private static readonly Dictionary<MeshFilter, Inst> _inst = new Dictionary<MeshFilter, Inst>();
    private static readonly HashSet<int> _bad = new HashSet<int>();
    private const int BudgetPerFrame = 100000;   // vertices reshaded per frame at most (one model may run over it)
    private static int _budgetFrame = -1, _budget;
    private static int _version;
    private static float[] _last = new float[14];

    internal static bool On => Plugin.ModelShading != null && Plugin.ModelShading.Value;

    /// <summary>Settings changed since the last frame: every part is reshaded (cheap check, once a frame).</summary>
    private static void CheckSettings()
    {
        if (_budgetFrame == Time.frameCount) return;
        _budgetFrame = Time.frameCount;
        _budget = BudgetPerFrame;
        float[] now = { Plugin.ShadeLightAngle.Value, Plugin.ShadeLightHeight.Value, Plugin.ShadeSoftness.Value, Plugin.ShadeDark.Value,
            Plugin.ShadeGlow.Value, Plugin.ShadeGlowWhite.Value, Plugin.ShadeSheen.Value, Plugin.ShadeSheenSize.Value, Plugin.ShadeRim.Value,
            Plugin.ShadeRimWidth.Value, Plugin.ShadeContrast.Value, Plugin.ShadeSaturation.Value, Plugin.ShadeLightFixed.Value ? 1f : 0f, Plugin.ShadeBounce.Value };
        for (int i = 0; i < now.Length; i++)
            if (now[i] != _last[i]) { _last = now; _version++; break; }
    }

    /// <summary>
    /// Draws the part shaded with the current material (its colour must be white x opacity: the vertex colours carry the shading);
    /// false when its shaded copy is not ready yet (draw it flat).
    /// </summary>
    internal static bool Draw(MeshFilter mf, Matrix4x4 m, Color baseCol, Camera cam)
    {
        Mesh mesh = mf.sharedMesh;
        if (mesh == null || cam == null) return false;
        CheckSettings();
        Src s = GetSrc(mesh);
        if (s == null) return false;
        if (!_inst.TryGetValue(mf, out Inst i)) _inst[mf] = i = new Inst();
        int n = s.V.Length;
        // a finished job: take its colours (dropped when the part's mesh changed meanwhile)
        if (i.State == 2)
        {
            if (i.Next != null && i.Next.Length == n)
            {
                Color32[] old = i.Cols;
                i.Cols = i.Next;
                i.Next = old;
                i.M = i.NM; i.CamPos = i.NCamPos; i.CamFwd = i.NCamFwd; i.Base = i.NBase; i.Version = i.NVersion;
                if (ReferenceEquals(s.Uploaded, i)) s.Uploaded = null;
            }
            i.State = 0;
        }
        bool have = i.Cols != null && i.Cols.Length == n;
        if (i.State == 0 && _inFlight < MaxInFlight)
        {
            Vector3 camPos = cam.transform.position, camFwd = cam.transform.forward;
            // (with a light that stands still and neither sheen nor rim, what a surface looks like does not depend on the camera - only which side of a thin sheet one sees)
            bool still = Plugin.ShadeLightFixed.Value && Plugin.ShadeSheen.Value <= 0f && Plugin.ShadeRim.Value <= 0f;
            bool due = !have || i.Version != _version || i.Base != baseCol || Turned(i.M, m) || !still && Vector3.Angle(i.CamFwd, camFwd) > 1f
                       || (i.CamPos - camPos).sqrMagnitude > (still ? 0.03f : 0.0009f) * Mathf.Max(1e-6f, (camPos - m.GetColumn(3).ToV3()).sqrMagnitude);
            if (due) Queue(s, i, m, baseCol, cam, camPos, camFwd);
        }
        if (!have) return false;   // not shaded yet: flat this frame
        if (!ReferenceEquals(s.Uploaded, i))
        {
            s.Copy.SetColors(i.Cols);
            s.Uploaded = i;
        }
        Graphics.DrawMeshNow(s.Copy, m);
        return true;
    }

    /// <summary>Draws the part's shaded copy with the current material (the depth pass), when that part is drawn shaded; false otherwise.</summary>
    internal static bool DrawCopy(MeshFilter mf, Matrix4x4 m)
    {
        Mesh mesh = mf.sharedMesh;
        if (mesh == null || !_src.TryGetValue(mesh.GetInstanceID(), out Src s)) return false;
        if (!_inst.TryGetValue(mf, out Inst i) || i.Cols == null) return false;
        Graphics.DrawMeshNow(s.Copy, m);
        return true;
    }

    private static Vector3 ToV3(this Vector4 v) => new Vector3(v.x, v.y, v.z);

    /// <summary>The part has turned more than ~1 degree or moved since it was shaded.</summary>
    private static bool Turned(Matrix4x4 a, Matrix4x4 b)
    {
        Vector3 fa = a.GetColumn(2).ToV3(), fb = b.GetColumn(2).ToV3(), ua = a.GetColumn(1).ToV3(), ub = b.GetColumn(1).ToV3();
        if (fa.sqrMagnitude < 1e-12f || fb.sqrMagnitude < 1e-12f) return true;
        return Vector3.Angle(fa, fb) > 1f || Vector3.Angle(ua, ub) > 1f;
    }

    /// <summary>The shared copy of a mesh: positions + triangles (all sub-meshes in one), normals from the triangles; null while pending.</summary>
    private static Src GetSrc(Mesh mesh)
    {
        int id = mesh.GetInstanceID();
        if (_src.TryGetValue(id, out Src s)) return s;
        if (_bad.Contains(id) || !MeshReader.Get(mesh, out MeshReader.Data d)) return null;
        try
        {
            Vector3[] v = d.Verts;
            int[] t = d.Tris;
            if (v == null || v.Length == 0 || t == null || t.Length < 3) { _bad.Add(id); return null; }
            var n = new Vector3[v.Length];
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                int a = t[k], b = t[k + 1], c = t[k + 2];
                if (a >= v.Length || b >= v.Length || c >= v.Length) continue;
                Vector3 f = Vector3.Cross(v[b] - v[a], v[c] - v[a]);   // area-weighted
                n[a] += f; n[b] += f; n[c] += f;
            }
            for (int k = 0; k < n.Length; k++) n[k] = n[k].sqrMagnitude > 1e-20f ? n[k].normalized : Vector3.up;
            // the model's own where it has them: triangles that lie inside a nose or a corner pull the ones worked out here off, dark smudges on a smooth surface (2026-12-23)
            Vector3[] own = d.Normals;
            if (own != null && own.Length == n.Length)
                for (int k = 0; k < n.Length; k++) if (own[k].sqrMagnitude > 0.25f && !float.IsNaN(own[k].x)) n[k] = own[k].normalized;
            var copy = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = mesh.name + " (Sensor View shaded)" };
            if (v.Length > 65535) copy.indexFormat = IndexFormat.UInt32;
            copy.MarkDynamic();
            copy.vertices = v;
            copy.triangles = t;
            copy.colors32 = new Color32[v.Length];
            copy.bounds = mesh.bounds;
            s = new Src { Copy = copy, V = v, N = n };
            if (_src.Count > 2000) Forget();
            _src[id] = s;
            return s;
        }
        catch (System.Exception e)
        {
            Plugin.LogOnce("model-shade-copy", e);
            _bad.Add(id);
            return null;
        }
    }

    /// <summary>
    /// Hands one part to the thread pool: everything that needs Unity (camera, matrix inverse, settings) is read here on the game's
    /// thread; the worker only does the arithmetic on the mesh copy's own arrays and writes into the part's spare colour array.
    /// </summary>
    private static void Queue(Src s, Inst i, Matrix4x4 m, Color baseCol, Camera cam, Vector3 camPos, Vector3 camFwd)
    {
        float az = Plugin.ShadeLightAngle.Value * Mathf.Deg2Rad, el = Plugin.ShadeLightHeight.Value * Mathf.Deg2Rad;
        Transform ct = cam.transform;
        Vector3 lw = Plugin.ShadeLightFixed.Value ? new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az))
            : -ct.forward * (Mathf.Cos(el) * Mathf.Cos(az)) + ct.right * (Mathf.Cos(el) * Mathf.Sin(az)) + ct.up * Mathf.Sin(el);
        Matrix4x4 inv = m.inverse;
        var p = new Params
        {
            // (what the sea and the sky throw back, from below on the side away from the light: the shaded side keeps its shape)
            F = inv.MultiplyVector(new Vector3(-lw.x, -0.55f, -lw.z)).normalized,
            L = inv.MultiplyVector(lw).normalized, C = inv.MultiplyPoint3x4(camPos),
            Bounce = Plugin.ShadeBounce.Value, Wrap = Plugin.ShadeSoftness.Value, Dark = Plugin.ShadeDark.Value, Glow = Plugin.ShadeGlow.Value, White = Plugin.ShadeGlowWhite.Value,
            Spec = Plugin.ShadeSheen.Value, Sp = Mathf.Lerp(64f, 2f, Plugin.ShadeSheenSize.Value),
            Rim = Plugin.ShadeRim.Value, Rp = Mathf.Lerp(8f, 1f, Plugin.ShadeRimWidth.Value),
            Con = Plugin.ShadeContrast.Value, Sat = Plugin.ShadeSaturation.Value, Base = baseCol,
        };
        Vector3[] V = s.V, N = s.N;
        Color32[] into = i.Next != null && i.Next.Length == V.Length ? i.Next : new Color32[V.Length];
        i.NM = m; i.NCamPos = camPos; i.NCamFwd = camFwd; i.NBase = baseCol; i.NVersion = _version;
        i.State = 1;
        System.Threading.Interlocked.Increment(ref _inFlight);
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            bool ok = false;
            try { Shade(V, N, into, p); ok = true; }
            catch (System.Exception) { }
            finally
            {
                i.Next = ok ? into : null;
                System.Threading.Interlocked.Decrement(ref _inFlight);
                i.State = 2;
            }
        });
    }

    private struct Params
    {
        internal Vector3 L, C, F;
        internal float Bounce, Wrap, Dark, Glow, White, Spec, Sp, Rim, Rp, Con, Sat;
        internal Color Base;
    }

    /// <summary>The demo's formula per vertex, in the part's own axes (light and camera taken into them). Runs on a worker thread: no Unity calls.</summary>
    private static void Shade(Vector3[] V, Vector3[] N, Color32[] cols, Params q)
    {
        Vector3 L = q.L, C = q.C, F = q.F;
        float bounce = q.Bounce, wrap = q.Wrap, dark = q.Dark, glow = q.Glow, white = q.White, spec = q.Spec, sp = q.Sp, rim = q.Rim, rp = q.Rp, con = q.Con, sat = q.Sat;
        float br = q.Base.r, bg = q.Base.g, bb = q.Base.b;
        for (int i = 0; i < V.Length; i++)
        {
            Vector3 n = N[i], v = C - V[i];
            float vl = (float)System.Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
            if (vl > 1e-9f) { v.x /= vl; v.y /= vl; v.z /= vl; }
            float ndv = n.x * v.x + n.y * v.y + n.z * v.z;
            // two-sided: a thin sheet seen from behind; not a corner that only just turns away, or the edge of every round shape would be lit from the wrong side
            if (ndv < -0.25f) { n.x = -n.x; n.y = -n.y; n.z = -n.z; }
            ndv = System.Math.Abs(ndv);
            float ndl = n.x * L.x + n.y * L.y + n.z * L.z;
            float d = Clamp01((ndl + wrap) / (1f + wrap)), lit = d * (1.45f - 0.45f * d);   // (matte: every facet has its own tone, those toward the light near full)
            // (max: ndv can round to just over 1 -> Pow of a negative = NaN, a black vertex)
            float back = n.x * F.x + n.y * F.y + n.z * F.z;
            float k = dark * (1f + bounce * System.Math.Max(0f, back)) + (1f - dark) * lit + glow * (0.3f + 0.7f * lit) + rim * (float)System.Math.Pow(System.Math.Max(0f, 1f - ndv), rp);
            float add = 0f, pale = white * lit * 0.4f;
            if (spec > 0f)
            {
                float hx = L.x + v.x, hy = L.y + v.y, hz = L.z + v.z;
                float hl = (float)System.Math.Sqrt(hx * hx + hy * hy + hz * hz);
                float ndh = hl > 1e-9f ? (n.x * hx + n.y * hy + n.z * hz) / hl : 0f;
                add += spec * 0.6f * (float)System.Math.Pow(System.Math.Max(0f, ndh), sp);
            }
            float r = br * k, g = bg * k, b = bb * k;
            r += (1f - r) * pale + add; g += (1f - g) * pale + add; b += (1f - b) * pale + add;   // (lit parts run toward white, as sunlit paint does)
            float lum = 0.299f * r + 0.587f * g + 0.114f * b;
            r = lum + (r - lum) * sat; g = lum + (g - lum) * sat; b = lum + (b - lum) * sat;
            cols[i] = new Color32(Byte((r - 0.5f) * con + 0.5f), Byte((g - 0.5f) * con + 0.5f), Byte((b - 0.5f) * con + 0.5f), 255);
        }
    }

    private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

    private static byte Byte(float x) => (byte)(Clamp01(x) * 255f + 0.5f);

    /// <summary>Drop parts whose game object is gone (with Models.Prune).</summary>
    internal static void Prune()
    {
        var gone = new List<MeshFilter>();
        foreach (var kv in _inst) if (kv.Key == null) gone.Add(kv.Key);
        foreach (MeshFilter mf in gone) _inst.Remove(mf);
    }

    internal static void Forget()
    {
        foreach (Src s in _src.Values) if (s.Copy != null) Object.Destroy(s.Copy);
        _src.Clear();
        _inst.Clear();
        _bad.Clear();
    }
}
