using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// API 9 (2026-12-22): ground of your own in Sensor View's terrain look - height and depth colours, hill shading, cast shadows, contours, as
/// the options menu's Terrain settings have them. For a map: the game's 3D terrain reaches only as far as its camera, and it is loaded round
/// every unit, detected or not. Heights in: a square grid; Build may run on another thread; Show and Draw on the main one. Set as
/// SensorViewCameraView.Ground it is drawn where the terrain is, under the sea grid.
/// </summary>
public sealed class SensorViewGround
{
    /// <summary>What is behind everything in the view.</summary>
    public static Color Background => Style.Background;

    /// <summary>The look settings of one moment (main thread). Another Stamp than the one built with: build again.</summary>
    public static Look CurrentLook() => Terrain.Snapshot();

    public sealed class Look
    {
        public int Stamp { get; internal set; }
        internal Plugin.TerrainLookMode Mode;
        internal bool Stepped, Squares, Shadows, Contours;
        internal float Hill, Relief, ContourM;
        internal Vector3 Sun;
        internal Color Back;

        /// <summary>The same colours, stepped or not as the user has them, but worked out at the squares' corners instead of one a square: with a fine
        /// grid the steps have clean edges and no squares show.</summary>
        public Look Fine()
        {
            var l = (Look)MemberwiseClone();
            l.Squares = false;
            return l;
        }
    }

    /// <summary>Finished ground, not on the graphics card yet.</summary>
    public sealed class Built
    {
        internal Vector3[] V, LineV;
        internal Color32[] C, LineC;
        internal int[] I;
        internal Bounds Box;
    }

    private Mesh _mesh, _lines;

    /// <summary>
    /// Works the ground out. heights: (across + 1) x (across + 1) world heights, x first, then z; vertex (x, z) stands at corner +
    /// (x * cell, height, z * cell). NegativeInfinity: not known, left open. Any thread.
    /// </summary>
    public static Built Build(Look look, float[] heights, int across, float cell, Vector3 corner)
    {
        int n = across + 1;
        const float mpu = Runner.MetersPerUnit;
        float x0 = corner.x - cell * 0.5f, z0 = corner.z - cell * 0.5f;   // (the shadow walk has a cell's height at its middle)
        Vector3 P(int x, int z) => new Vector3(corner.x + x * cell, heights[z * n + x], corner.z + z * cell);
        Color Colour(Vector3 at, Vector3 normal)
        {
            if (look.Mode == Plugin.TerrainLookMode.Classic) return Terrain.BandColor(at.y, normal, look.Stepped);
            float shadow = look.Shadows ? TerrainMath.Shadow(heights, n, n, x0, z0, cell, at, look.Sun, look.Relief, mpu) : 0f;
            return TerrainMath.Colour(at, normal, look.Stepped, look.Mode == Plugin.TerrainLookMode.Topographic, look.Hill, look.Relief, look.Sun, shadow, look.Back, mpu);
        }
        // (wide cells climb several contours each: fewer of them, or the hills are all line)
        float nm = cell * mpu / 1852f, every = look.ContourM * (nm < 0.45f ? 1f : nm < 0.9f ? 2f : nm < 2f ? 5f : 10f);
        bool topographic = look.Mode == Plugin.TerrainLookMode.Topographic;
        // the rows in a few strips, each worked out by a thread of its own, then put one after the other
        int strips = Mathf.Clamp(System.Environment.ProcessorCount / 2, 1, 6);
        var part = new (List<Vector3> v, List<Color32> c, List<int> tri, List<Vector3> lv, List<Color32> lc)[strips];
        void Strip(int number)
        {
            int from = across * number / strips, to = across * (number + 1) / strips;
            var v = new List<Vector3>((to - from + 1) * (look.Squares ? across * 4 : n));
            var c = new List<Color32>(v.Capacity);
            var tri = new List<int>((to - from) * across * 6);
            var lv = new List<Vector3>();
            var lc = new List<Color32>();
            void Segment(Vector3 a, Vector3 b, Color col) { lv.Add(a); lv.Add(b); lc.Add(col); lc.Add(col); }
            if (!look.Squares)
                for (int z = from; z <= to; z++)   // (the row two strips share is in both)
                    for (int x = 0; x < n; x++)
                    {
                        Vector3 p = P(x, z);
                        if (float.IsNegativeInfinity(p.y)) { v.Add(new Vector3(p.x, 0f, p.z)); c.Add(default); continue; }
                        float H(int hx, int hz) { float h = heights[Mathf.Clamp(hz, 0, across) * n + Mathf.Clamp(hx, 0, across)]; return float.IsNegativeInfinity(h) ? p.y : h; }
                        var normal = new Vector3(H(x - 1, z) - H(x + 1, z), 2f * cell, H(x, z - 1) - H(x, z + 1)).normalized;
                        v.Add(p);
                        c.Add(Colour(p, normal));
                    }
            for (int z = from; z < to; z++)
                for (int x = 0; x < across; x++)
                {
                    Vector3 a = P(x, z), b = P(x, z + 1), e = P(x + 1, z + 1), d = P(x + 1, z);
                    float low = Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(e.y, d.y));
                    if (float.IsNegativeInfinity(low)) continue;
                    if (look.Squares)
                    {
                        // one colour a square, by its middle and both faces, as the terrain's own (Terrain.BuildCore)
                        Vector3 normal = Vector3.Cross(b - a, e - a) + Vector3.Cross(e - a, d - a);
                        if (normal.y < 0f) normal = -normal;
                        Color32 col = Colour(((a + b + e) / 3f + (a + e + d) / 3f) * 0.5f, normal.normalized);
                        int i = v.Count;
                        v.Add(a); v.Add(b); v.Add(e); v.Add(d);
                        c.Add(col); c.Add(col); c.Add(col); c.Add(col);
                        tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
                    }
                    else
                    {
                        int i = (z - from) * n + x;
                        tri.Add(i); tri.Add(i + n); tri.Add(i + n + 1); tri.Add(i); tri.Add(i + n + 1); tri.Add(i + 1);
                    }
                    if (!look.Contours) continue;
                    TerrainMath.ContourTri(a, b, e, a.y, b.y, e.y, every, topographic, mpu, Segment);
                    TerrainMath.ContourTri(a, e, d, a.y, e.y, d.y, every, topographic, mpu, Segment);
                }
            part[number] = (v, c, tri, lv, lc);
        }
        if (strips == 1) Strip(0); else Parallel.For(0, strips, new ParallelOptions { MaxDegreeOfParallelism = strips }, Strip);
        int nv = 0, nt = 0, nl = 0;
        foreach (var p in part) { nv += p.v.Count; nt += p.tri.Count; nl += p.lv.Count; }
        var allV = new Vector3[nv];
        var allC = new Color32[nv];
        var allI = new int[nt];
        var allLv = new Vector3[nl];
        var allLc = new Color32[nl];
        nv = nt = nl = 0;
        foreach (var p in part)
        {
            p.v.CopyTo(allV, nv);
            p.c.CopyTo(allC, nv);
            for (int i = 0; i < p.tri.Count; i++) allI[nt + i] = p.tri[i] + nv;
            p.lv.CopyTo(allLv, nl);
            p.lc.CopyTo(allLc, nl);
            nv += p.v.Count; nt += p.tri.Count; nl += p.lv.Count;
        }
        float size = across * cell;
        return new Built
        {
            V = allV, C = allC, I = allI, LineV = allLv, LineC = allLc,
            Box = new Bounds(corner + new Vector3(size * 0.5f, 0f, size * 0.5f), new Vector3(size, 40000f / mpu, size)),
        };
    }

    /// <summary>Puts finished ground on the graphics card, in place of what was there.</summary>
    public void Show(Built b)
    {
        if (b == null) return;
        Fill(ref _mesh, b.V, b.C, b.I, MeshTopology.Triangles, b.Box);
        var li = new int[b.LineV.Length];
        for (int i = 0; i < li.Length; i++) li[i] = i;
        Fill(ref _lines, b.LineV, b.LineC, li, MeshTopology.Lines, b.Box);
    }

    private static void Fill(ref Mesh m, Vector3[] v, Color32[] c, int[] i, MeshTopology kind, Bounds box)
    {
        if (m == null) m = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        m.Clear();
        m.SetVertices(v);
        m.SetColors(c);
        m.SetIndices(i, kind, 0, false);
        m.bounds = box;
    }

    /// <summary>Moves it from where it was built (the game shifts its world now and then).</summary>
    public Vector3 Offset;

    /// <summary>Draws it into the camera that is rendering, with depth; true when there was something to draw.</summary>
    public bool Draw()
    {
        bool under = Under != null && Under._mesh != null && Terrain.DrawGround(Under._mesh, Under._lines, Matrix4x4.Translate(Under.Offset));
        if (_mesh == null) return under;
        if (under) GL.Clear(true, false, Color.black);   // (rougher heights must not stick out of the finer ones)
        return Terrain.DrawGround(_mesh, _lines, Matrix4x4.Translate(Offset)) || under;
    }

    /// <summary>Rougher ground of a wider area, seen where this one does not reach (null: none).</summary>
    public SensorViewGround Under;

    public void Clear()
    {
        if (_mesh != null) Object.Destroy(_mesh);
        if (_lines != null) Object.Destroy(_lines);
        _mesh = _lines = null;
    }
}

internal static partial class Terrain
{
    /// <summary>The look settings now, for ground that is worked out on another thread (SensorViewGround).</summary>
    internal static SensorViewGround.Look Snapshot()
    {
        ReadLook();
        return new SensorViewGround.Look
        {
            Stamp = _stamp * 2 + (Plugin.TerrainBands.Value ? 1 : 0), Mode = _look, Stepped = Plugin.TerrainBands.Value, Squares = Plugin.TerrainBands.Value, Shadows = _shadowsOn, Contours = _contoursOn,
            Hill = _hill, Relief = _relief, ContourM = _contourM, Sun = _sun, Back = Style.Background,
        };
    }

    internal static bool DrawGround(Mesh ground, Mesh lines, Matrix4x4 at)
    {
        if (!EnsureMaterial()) return false;
        _material.SetPass(0);
        Graphics.DrawMeshNow(ground, at);
        if (lines != null && lines.vertexCount > 0 && EnsureContourMaterial())
        {
            _contourMat.SetPass(0);
            Graphics.DrawMeshNow(lines, at);
        }
        return true;
    }
}
