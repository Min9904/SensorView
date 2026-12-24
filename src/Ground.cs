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
        internal bool Stepped, Squares, Shadows, Contours, LandLines, SeaLines;
        internal TopoPaint.Options TopoLook;
        internal TopoShade Shade;        // (for Build: the topographic look of the view in the world, null = the standard one)
        internal float Hill, Relief, ContourM, Land = 1f;
        internal Vector3 Sun;
        internal Color Back;

        /// <summary>API 10, for Paint: how bright and colourful the land is (1 = as in the view in the world; less, and labels stand out on it) and which contour lines are
        /// drawn, whatever the user has set there.</summary>
        public Look For(float land, bool landLines, bool seaLines)
        {
            var l = (Look)MemberwiseClone();
            l.Land = Mathf.Clamp01(land);
            l.LandLines = landLines;
            l.SeaLines = seaLines;
            return l;
        }

        /// <summary>API 15: contour lines this many metres apart (not the topographic looks', which have their own).</summary>
        public Look ContoursEvery(float metres) { var l = (Look)MemberwiseClone(); if (metres > 0f) l.ContourM = metres; return l; }

        /// <summary>
        /// API 13, for Paint: a topographic look (TopoPaint, Topo/Theme.cs) instead of Sensor View's terrain colours. look: its id - "midnight", "army-map", "ecdis-day", "cold" ... - or the text
        /// of a look file (it has line breaks). relief and strength: 1 = as the look has them; contourMetres: 0 = by the zoom; safetyMetres: a chart look's safety depth; bright: 1 = as it is.
        /// </summary>
        public Look Topographic(string look, float relief, float strength, float contourMetres, float safetyMetres, float bright)
        {
            var l = (Look)MemberwiseClone();
            l.TopoLook = new TopoPaint.Options { Theme = SensorViewTopo.ThemeOf(look ?? ""), Relief = Mathf.Max(0f, relief), Strength = strength, Every = contourMetres, Safety = safetyMetres };
            l.Land = Mathf.Max(0f, bright);
            return l;
        }

        /// <summary>API 13: a look written out as a look file, to be changed by hand.</summary>
        public static string TopographicFile(string look) { Topo.Theme t = TopoPaint.Find(look).Clone(); string from = t.Name; t.Id = "my-look"; t.Name = "My look"; return Topo.ThemeIni.Write(t, from); }

        /// <summary>API 18, for Paint: slopes shaded this much (1 = as the user has them), with or without the shadows of mountains.</summary>
        public Look Softer(float relief, bool shadows) { var l = (Look)MemberwiseClone(); l.Relief *= Mathf.Max(0f, relief); l.Shadows &= shadows; return l; }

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
        // painted (Paint): a picture in all its sizes over the mesh, in place of colours and lines
        internal Color32[][] Picture;
        internal int Wide, High;
        internal Vector2[] Uv;
    }

    /// <summary>API 10: a height map to paint: Width x Height points, row after row, the rows from south to north. Point (x, z) stands at First + (x, z) * Step (world x and z).
    /// Heights in world units; NegativeInfinity: not known.</summary>
    public sealed class Source
    {
        public float[] Heights;
        public int Width, Height;
        public Vector2 First;
        public float Step;
        /// <summary>The land's own colour at each point (as bright as it is to be shown); null: colours by height, as Look has them. With it the sea is water, light where shallow.</summary>
        public Color32[] Colours;
        /// <summary>API 13: colours a step of the heights has each way (1: one a point): ((Width - 1) x Finer + 1) x ((Height - 1) x Finer + 1) of them, from the same first point.</summary>
        public int Finer = 1;
    }

    private Mesh _mesh, _lines;
    private Texture2D _picture;
    private bool _painted;

    /// <summary>
    /// API 10: ground as a picture (TerrainBake): colours, shading, shadows, coasts and contour lines worked out for every texel, over a mesh of the heights. For a map: as
    /// many texels as the area takes pixels on the screen. corner and size: the area (world x and z); cells: squares of the mesh along its longer side. Any thread; show
    /// what comes out once.
    /// </summary>
    public static Built Paint(Look look, Source from, Vector2 corner, Vector2 size, int texelsWide, int texelsHigh, int cells)
    {
        const float mpu = Runner.MetersPerUnit;
        int threads = Mathf.Clamp(System.Environment.ProcessorCount / 2, 1, 6);
        float texel = size.x / texelsWide;
        double At(float world, float first) => (world - (double)first) / from.Step;
        float[] h = TerrainBake.Resample(from.Heights, from.Width, from.Height, At(corner.x + texel * 0.5f, from.First.x), At(corner.y + texel * 0.5f, from.First.y), texel / from.Step, texel / from.Step, texelsWide, texelsHigh, threads);
        var how = new TerrainBake.Look
        {
            Topographic = look.Mode != Plugin.TerrainLookMode.Shaded, Stepped = look.Stepped, Shadows = look.Shadows, LandLines = look.LandLines, SeaLines = look.SeaLines,
            Hill = look.Hill, Relief = look.Relief, ContourM = look.ContourM, Sun = look.Sun, Back = look.Back, Land = look.Land,
        };
        int finer = Mathf.Max(1, from.Finer), gw = (from.Width - 1) * finer + 1, gh = (from.Height - 1) * finer + 1;
        if (from.Colours != null && from.Colours.Length == gw * gh)
        {
            how.Ground = from.Colours; how.GroundW = gw; how.GroundH = gh; how.GroundStep = texel / from.Step * finer;
            how.GroundX = At(corner.x + texel * 0.5f, from.First.x) * finer; how.GroundY = At(corner.y + texel * 0.5f, from.First.y) * finer;
        }
        Color32[] picture = look.TopoLook != null ? TopoPaint.Paint(h, texelsWide, texelsHigh, texel * mpu, mpu, look.TopoLook, look.LandLines, look.SeaLines, look.Land, look.Back, from.Step / texel, corner, threads)
            : TerrainBake.Paint(h, texelsWide, texelsHigh, texel, mpu, how, from.Step / texel, corner, threads);
        TerrainBake.Give(h);

        float cell = Mathf.Max(size.x, size.y) / Mathf.Max(8, cells);
        int nx = Mathf.Max(2, Mathf.CeilToInt(size.x / cell - 0.01f)) + 1, nz = Mathf.Max(2, Mathf.CeilToInt(size.y / cell - 0.01f)) + 1;
        float cx = size.x / (nx - 1), cz = size.y / (nz - 1);
        float[] at = TerrainBake.Resample(from.Heights, from.Width, from.Height, At(corner.x, from.First.x), At(corner.y, from.First.y), cx / from.Step, cz / from.Step, nx, nz, threads);
        var v = new Vector3[nx * nz];
        var uv = new Vector2[nx * nz];
        var tri = new List<int>((nx - 1) * (nz - 1) * 6);
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int i = z * nx + x;
                bool known = !float.IsNegativeInfinity(at[i]);
                v[i] = new Vector3(corner.x + x * cx, known ? at[i] : 0f, corner.y + z * cz);
                uv[i] = new Vector2(x / (nx - 1f), z / (nz - 1f));
                if (x == 0 || z == 0 || !known || float.IsNegativeInfinity(at[i - 1]) || float.IsNegativeInfinity(at[i - nx]) || float.IsNegativeInfinity(at[i - nx - 1])) continue;
                tri.Add(i - nx - 1); tri.Add(i - 1); tri.Add(i);
                tri.Add(i - nx - 1); tri.Add(i); tri.Add(i - nx);
            }
        TerrainBake.Give(at);
        return new Built
        {
            V = v, Uv = uv, I = tri.ToArray(), Picture = TerrainBake.Smaller(picture, texelsWide, texelsHigh, threads), Wide = texelsWide, High = texelsHigh,
            Box = new Bounds(new Vector3(corner.x + size.x * 0.5f, 0f, corner.y + size.y * 0.5f), new Vector3(size.x, 40000f / mpu, size.y)),
        };
    }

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
            if (look.Shade != null) return look.Shade.At(at.y * mpu, normal, look.Stepped, look.Hill / 0.8f, look.Relief, look.Sun, shadow, look.Back);
            return TerrainMath.Colour(at, normal, look.Stepped, look.Mode == Plugin.TerrainLookMode.Topographic, look.Hill, look.Relief, look.Sun, shadow, look.Back, mpu);
        }
        // (wide cells climb several contours each: fewer of them, or the hills are all line)
        float nm = cell * mpu / 1852f, every = look.ContourM * (nm < 0.45f ? 1f : nm < 0.9f ? 2f : nm < 2f ? 5f : 10f);
        bool topographic = look.Mode == Plugin.TerrainLookMode.Topographic;
        System.Func<float, bool, Color> lines = look.Shade != null ? look.Shade.Line : (System.Func<float, bool, Color>)null;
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
                    TerrainMath.ContourTri(a, b, e, a.y, b.y, e.y, every, topographic, mpu, Segment, lines);
                    TerrainMath.ContourTri(a, e, d, a.y, e.y, d.y, every, topographic, mpu, Segment, lines);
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
        _painted = b.Uv != null;
        if (_painted)
        {
            if (b.Picture == null) return;   // (shown before: its picture is on the graphics card, the arrays went to the next one)
            _mesh.SetUVs(0, b.Uv);
            if (_lines != null) _lines.Clear();
            if (_picture != null && (_picture.width != b.Wide || _picture.height != b.High)) { Object.Destroy(_picture); _picture = null; }
            // (linear: the numbers as they are, like the colours of the other terrain's corners)
            if (_picture == null)
                _picture = new Texture2D(b.Wide, b.High, TextureFormat.RGBA32, b.Picture.Length, true)
                    { name = "Sensor View ground", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp };
            for (int l = 0; l < b.Picture.Length; l++)
            {
                _picture.SetPixelData(b.Picture[l], l);
                TerrainBake.Give(b.Picture[l]);
            }
            _picture.Apply(false, false);
            b.Picture = null;
            return;
        }
        var li = new int[b.LineV.Length];
        for (int i = 0; i < li.Length; i++) li[i] = i;
        Fill(ref _lines, b.LineV, b.LineC, li, MeshTopology.Lines, b.Box);
    }

    private static void Fill(ref Mesh m, Vector3[] v, Color32[] c, int[] i, MeshTopology kind, Bounds box)
    {
        if (m == null) m = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        m.Clear();
        m.SetVertices(v);
        if (c != null) m.SetColors(c);
        m.SetIndices(i, kind, 0, false);
        m.bounds = box;
    }

    /// <summary>Moves it from where it was built (the game shifts its world now and then).</summary>
    public Vector3 Offset;

    /// <summary>Draws it into the camera that is rendering, with depth; true when there was something to draw.</summary>
    public bool Draw()
    {
        bool under = Under != null && Under._mesh != null && Under.DrawIt();
        if (_mesh == null) return under;
        if (under) GL.Clear(true, false, Color.black);   // (rougher heights must not stick out of the finer ones)
        bool drawn = DrawIt();
        if (drawn && Over != null)
            try { Over(); }
            catch (System.Exception e) { Plugin.LogOnce("ground-over", e); }
        return drawn || under;
    }

    /// <summary>Into the game's own picture (ViewWorld): cover lays down the depth of what must stay of it. Afterwards the depth is this ground's.</summary>
    internal void DrawRound(System.Action cover)
    {
        cover();
        if (Under != null && Under._mesh != null && Under.DrawIt()) { GL.Clear(true, false, Color.black); cover(); }
        if (_mesh == null || !DrawIt()) return;
        if (Over == null) return;
        GL.Clear(true, false, Color.black);
        Terrain.DrawDepth(_mesh, Matrix4x4.Translate(Offset));
        try { Over(); }
        catch (System.Exception e) { Plugin.LogOnce("ground-over", e); }
    }

    /// <summary>API 16: drawn on this ground right after it, while its depth still stands (with depth test: hidden where the ground hides it), under the grid, symbols and models.</summary>
    public System.Action Over;

    private bool DrawIt() => _painted ? _picture != null && Terrain.DrawPainted(_mesh, _picture, Matrix4x4.Translate(Offset)) : Terrain.DrawGround(_mesh, _lines, Matrix4x4.Translate(Offset));

    /// <summary>Rougher ground of a wider area, seen where this one does not reach (null: none).</summary>
    public SensorViewGround Under;

    public void Clear()
    {
        if (_mesh != null) Object.Destroy(_mesh);
        if (_lines != null) Object.Destroy(_lines);
        if (_picture != null) Object.Destroy(_picture);
        _mesh = _lines = null;
        _picture = null;
        TerrainBake.Forget();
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
            Shade = _topo, Hill = _hill, Relief = _relief, ContourM = _contourM, Sun = _sun, Back = Style.Background, LandLines = _contoursOn, SeaLines = _contoursOn,
        };
    }

    private static Material _behind, _paint;
    private static bool _paintTried;

    /// <summary>Ground that is a picture (SensorViewGround.Paint): its depth first, then the picture where it is nearest. No shader the game ships does both.</summary>
    internal static void DrawDepth(Mesh ground, Matrix4x4 at)
    {
        if (_behind != null && _behind.SetPass(0)) Graphics.DrawMeshNow(ground, at);
    }

    internal static bool DrawPainted(Mesh ground, Texture2D picture, Matrix4x4 at)
    {
        if (!_paintTried)
        {
            _paintTried = true;
            Shader plain = Shader.Find("Hidden/Internal-Colored"), ui = Shader.Find("UI/Default");
            if (plain == null || ui == null) { Plugin.Log.LogWarning("Shaders for painted ground not found: a map has no terrain."); return false; }
            _behind = new Material(plain) { hideFlags = HideFlags.HideAndDontSave };
            _behind.SetInt("_SrcBlend", (int)BlendMode.Zero);
            _behind.SetInt("_DstBlend", (int)BlendMode.One);
            _behind.SetInt("_Cull", (int)CullMode.Off);
            _behind.SetInt("_ZWrite", 1);
            _behind.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            if (_behind.HasProperty("_ZBias")) _behind.SetFloat("_ZBias", 1f);   // (a hair further away, so the picture is never cut by it)
            _paint = new Material(ui) { hideFlags = HideFlags.HideAndDontSave };
            _paint.SetVector("_TextureSampleAdd", Vector4.zero);
            _paint.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
            _paint.color = Color.white;
        }
        if (_paint == null) return false;
        _behind.SetPass(0);
        Graphics.DrawMeshNow(ground, at);
        _paint.mainTexture = picture;
        _paint.SetPass(0);
        Graphics.DrawMeshNow(ground, at);
        return true;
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
