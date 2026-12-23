using System.Collections.Generic;
using SeaPower;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// To-do 17 (user 2026-11-10): the terrain's look - height / depth colours, hill shading, cast shadows and contour lines.
///  - Topographic: the colours of the Workshop mod "Sea Power Topographic Map" (its "Standard" night theme: land keys dimmed to 0.6,
///    13 height steps; sea 5 keys over 12 depth steps) and its hill-shading rule (light from the sun, flat ground = 1, strength
///    TerrainHillshade, half strength under the sea). Colour values and the shading rule are copied from that mod under its MIT licence:
///      Copyright (c) 2026 Lukas Struckl - MIT License (full text in SensorView/THIRD-PARTY-NOTICES.md).
///  - Shaded: dark gray land lit by the sun, like War Thunder's tactical view.
///  - Classic: the older ramp (Terrain.BandColor), no shadows.
/// Shadows: a height grid over the loaded (connected) terrain is filled from the chunk meshes whenever that set changes; each vertex
/// (each face when stepped) walks toward the sun over it and is darkened when a hill stands above the ray. Relief exaggerates the
/// heights for both shading and shadows. Contours: line meshes per chunk (marching triangles), drawn over the terrain with a depth bias.
/// </summary>
internal static partial class Terrain
{
    // (the colours, the shading rule and the shadow walk are in TerrainMath.cs: no game types, so tools/OfflineRender draws
    // the same terrain - scene "terrain")

    private static Color C(int r, int g, int b, float k = 1f) => new Color(r * k / 255f, g * k / 255f, b * k / 255f);

    // ---- settings stamp -----------------------------------------------------------------------------------------------------------

    private static int _stamp;
    private static Vector3 _sun = new Vector3(-0.58f, 0.57f, 0.58f);
    private static float _relief = 3f, _hill = 0.8f;
    private static Plugin.TerrainLookMode _look;
    private static bool _shadowsOn, _contoursOn;
    private static float _contourM = 91.44f;
    private static TopoShade _topo;                       // the topographic look chosen; null: the standard one, TerrainMath's own colours
    private static System.Func<float, bool, Color> _topoLines;
    private static (string look, float strength, float safety) _topoOf;
    private static int _topoStamp;

    /// <summary>Reads the look settings once per frame; the stamp changes when any of them does (every chunk copy is rebuilt then).</summary>
    private static void ReadLook()
    {
        _look = Plugin.TerrainLook.Value;
        _hill = Mathf.Clamp(Plugin.TerrainHillshade.Value, 0f, 1.3f);
        _relief = Mathf.Clamp(Plugin.TerrainRelief.Value, 1f, 10f);
        _shadowsOn = Plugin.TerrainShadows.Value && _look != Plugin.TerrainLookMode.Classic;
        _contoursOn = Plugin.TerrainContours.Value;
        ReadTopo();
        _contourM = Mathf.Clamp(Plugin.TerrainContourFeet.Value, 50f, 2000f) * 0.3048f;
        float az = Plugin.TerrainSunAzimuth.Value * Mathf.Deg2Rad, el = Mathf.Clamp(Plugin.TerrainSunHeight.Value, 5f, 85f) * Mathf.Deg2Rad;
        _sun = new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az));
        unchecked
        {
            int h = (int)_look * 7919;
            h = h * 31 + Mathf.RoundToInt(_hill * 100f);
            h = h * 31 + Mathf.RoundToInt(_relief * 100f);
            h = h * 31 + (_shadowsOn ? 1 : 0);
            h = h * 31 + (_contoursOn ? 1 : 0);
            h = h * 31 + Mathf.RoundToInt(_contourM);
            h = h * 31 + Mathf.RoundToInt(Plugin.TerrainSunAzimuth.Value);
            h = h * 31 + Mathf.RoundToInt(Plugin.TerrainSunHeight.Value);
            h = h * 31 + _topoStamp;
            h = h * 31 + Style.Background.GetHashCode();
            _stamp = h;
        }
    }

    private static void ReadTopo()
    {
        if (_look != Plugin.TerrainLookMode.Topographic || M.TopoColours.Value == SensorViewTopoLook.StandardNight && M.TopoStrength.Value > 0.99f) { _topo = null; _topoLines = null; _topoOf = default; _topoStamp = 0; return; }
        var want = (SensorViewTopo.Of(M.TopoColours.Value), M.TopoStrength.Value, M.TopoSafety.Value * 0.3048f);
        if (_topo != null && want == _topoOf) return;
        _topoOf = want;
        _topo = new TopoShade(SensorViewTopo.ThemeOf(want.Item1), want.Item2, want.Item3);
        _topoLines = _topo.Line;
        _topoStamp = want.GetHashCode() | 1;
    }

    // ---- shading ------------------------------------------------------------------------------------------------------------------

    /// <summary>Colour of terrain at world point w with surface normal n (turned up); stepped = snapped to its band.</summary>
    private static Color TerrainColor(Vector3 w, Vector3 n, bool stepped)
    {
        if (_look == Plugin.TerrainLookMode.Classic) return BandColor(w.y, n, stepped);
        float shadow = _shadowsOn && _grid != null ? TerrainMath.Shadow(_grid, _gw, _gh, _gx0, _gz0, _gcell, w, _sun, _relief, Runner.MetersPerUnit) : 0f;
        if (_topo != null) return _topo.At(w.y * Runner.MetersPerUnit, n, stepped, _hill / 0.8f, _relief, _sun, shadow, Style.Background);
        return TerrainMath.Colour(w, n, stepped, _look == Plugin.TerrainLookMode.Topographic, _hill, _relief, _sun, shadow, Style.Background, Runner.MetersPerUnit);
    }

    // ---- shadows ------------------------------------------------------------------------------------------------------------------

    private const int ShadowCells = 768;
    private static float[] _grid;
    private static int _gw, _gh;
    private static float _gx0, _gz0, _gcell;
    private static int _shadowVersion;
    private static bool _gridBuiltFor;
    private static int _gridKey;
    private static bool _gridMoved;   // the world moved (Relocation): the grid's positions are old, build it again (bug list 2026-11-12 #37)

    /// <summary>The game moved the world: the shadow grid is built again on its next check.</summary>
    internal static void Shift() => _gridMoved = true;
    private static readonly List<Vector3> _gverts = new List<Vector3>();

    /// <summary>The height grid over the connected chunks (max height per cell, holes filled from neighbours). Main thread.</summary>
    private static void BuildShadowGrid()
    {
        // the connected set is worked out again every 120 frames: only a different set (or shadows switched) builds a new grid
        int key = _connected.Count;
        unchecked
        {
            foreach (TerrainChunk ch in _connected)
                if (ch != null) key += System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(ch) * 16777619 + (Usable(ch) ? ch._terrainMesh._mesh.GetInstanceID() : 0);
        }
        if (_gridBuiltFor == _shadowsOn && key == _gridKey && !_gridMoved && (_grid != null || !_shadowsOn)) return;
        _gridKey = key;
        _gridMoved = false;
        _shadowVersion++;
        _grid = null;
        _gridBuiltFor = _shadowsOn;
        if (!_shadowsOn || _connected.Count == 0) return;
        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
        for (int i = 0; i < _usable.Count; i++)
        {
            if (!_connected.Contains(_usable[i])) continue;
            Rect r = _rects[i];
            x0 = Mathf.Min(x0, r.xMin); z0 = Mathf.Min(z0, r.yMin);
            x1 = Mathf.Max(x1, r.xMax); z1 = Mathf.Max(z1, r.yMax);
        }
        float size = Mathf.Max(x1 - x0, z1 - z0);
        if (!(size > 0f) || float.IsInfinity(size)) return;
        _gcell = size / ShadowCells;
        _gw = Mathf.Clamp(Mathf.CeilToInt((x1 - x0) / _gcell) + 1, 1, ShadowCells + 1);
        _gh = Mathf.Clamp(Mathf.CeilToInt((z1 - z0) / _gcell) + 1, 1, ShadowCells + 1);
        _gx0 = x0;
        _gz0 = z0;
        var g = new float[_gw * _gh];
        for (int i = 0; i < g.Length; i++) g[i] = float.NegativeInfinity;
        try
        {
            foreach (TerrainChunk chunk in _connected)
            {
                if (!Usable(chunk)) continue;
                Mesh m = chunk._terrainMesh._mesh;
                if (!m.isReadable) continue;
                _gverts.Clear();
                m.GetVertices(_gverts);
                Matrix4x4 l2w = chunk._meshObject.transform.localToWorldMatrix;
                for (int v = 0; v < _gverts.Count; v++)
                {
                    Vector3 p = l2w.MultiplyPoint3x4(_gverts[v]);
                    int cx = (int)((p.x - _gx0) / _gcell), cz = (int)((p.z - _gz0) / _gcell);
                    if (cx < 0 || cz < 0 || cx >= _gw || cz >= _gh) continue;
                    int at = cz * _gw + cx;
                    if (p.y > g[at]) g[at] = p.y;
                }
            }
        }
        catch (System.Exception e) { Plugin.LogOnce("terrain-shadow-grid", e); return; }
        TerrainMath.FillHoles(g, _gw, _gh);
        _gverts.Clear();
        _grid = g;
    }

    // ---- contours -----------------------------------------------------------------------------------------------------------------

    private static readonly List<Vector3> _cverts = new List<Vector3>();
    private static readonly List<Color32> _ccolors = new List<Color32>();
    private static readonly List<int> _cidx = new List<int>();
    private static Material _contourMat;

    /// <summary>Starts one chunk's contour lines (ContourTri per triangle, then EndContours).</summary>
    private static void BeginContours()
    {
        _cverts.Clear();
        _ccolors.Clear();
        _cidx.Clear();
    }

    private static readonly System.Action<Vector3, Vector3, Color> _addSegment = (p0, p1, col) =>
    {
        int i = _cverts.Count;
        _cverts.Add(p0);
        _cverts.Add(p1);
        _ccolors.Add(col);
        _ccolors.Add(col);
        _cidx.Add(i);
        _cidx.Add(i + 1);
    };

    /// <summary>The contour segments of one triangle (local corners, world heights): TerrainMath.ContourTri, shared with tools/OfflineRender.</summary>
    private static void ContourTri(Vector3 a, Vector3 b, Vector3 c, float ha, float hb, float hc) =>
        TerrainMath.ContourTri(a, b, c, ha, hb, hc, _contourM, _look == Plugin.TerrainLookMode.Topographic, Runner.MetersPerUnit, _addSegment, _topoLines);

    private static void EndContours(ref Mesh mesh, Bounds bounds)
    {
        if (_cidx.Count == 0)
        {
            if (mesh != null) Object.Destroy(mesh);
            mesh = null;
            return;
        }
        if (mesh == null) mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mesh.Clear();
        mesh.indexFormat = _cverts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(_cverts);
        mesh.SetColors(_ccolors);
        mesh.SetIndices(_cidx, MeshTopology.Lines, 0, false);
        mesh.bounds = bounds;
    }

    private static bool EnsureContourMaterial()
    {
        if (_contourMat != null) return true;
        Shader shader = Shader.Find("Hidden/Internal-Colored");
        if (shader == null) return false;
        _contourMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        _contourMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        _contourMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        _contourMat.SetInt("_Cull", (int)CullMode.Off);
        _contourMat.SetInt("_ZWrite", 0);
        _contourMat.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        _contourMat.SetFloat("_ZBias", -2f);
        return true;
    }

    /// <summary>The contour lines of every drawn chunk, over the terrain (depth-tested with a bias, see-through, no depth write).</summary>
    private static void DrawContours(List<TerrainChunk> chunks)
    {
        if (!_contoursOn || !EnsureContourMaterial()) return;
        _contourMat.SetPass(0);
        foreach (TerrainChunk chunk in chunks)
        {
            if (!Usable(chunk) || !Shown(chunk)) continue;
            if (!_copies.TryGetValue(chunk, out Copy copy) || copy.Contours == null) continue;
            Graphics.DrawMeshNow(copy.Contours, chunk._meshObject.transform.localToWorldMatrix);
        }
    }

    // ---- the options menu's "?" picture (2026-11-10) -----------------------------------------------------------------------------

    private static Copy _pvCopy;
    private static Mesh _pvMesh;
    private static int _pvKey;

    /// <summary>
    /// A made-up terrain mesh (world coordinates) coloured, shaded, shadowed and contoured by the live code (BuildCore, TerrainColor,
    /// InShadow, ContourTri) and drawn with the live terrain materials. The shadow grid is filled from this mesh for the build and
    /// the live one put back after. Rebuilt only when the look or the mesh changes.
    /// </summary>
    internal static void DrawPreview(Mesh src, int meshKey)
    {
        if (!EnsureMaterial()) return;
        ReadLook();
        int key = unchecked(_stamp * 31 + meshKey) * 31 + (Plugin.TerrainBands.Value ? 1 : 0);
        if (_pvCopy == null || _pvCopy.Mesh == null || key != _pvKey || _pvMesh != src)
        {
            _pvKey = key;
            _pvMesh = src;
            _pvCopy ??= new Copy();
            float[] g = _grid; int gw = _gw, gh = _gh; float gx0 = _gx0, gz0 = _gz0, gcell = _gcell;
            try
            {
                if (_shadowsOn) PreviewGrid(src); else _grid = null;
                BuildCore(Matrix4x4.identity, src, _pvCopy);
            }
            finally { _grid = g; _gw = gw; _gh = gh; _gx0 = gx0; _gz0 = gz0; _gcell = gcell; }
        }
        if (_pvCopy.Mesh == null) return;
        _material.SetPass(0);
        Graphics.DrawMeshNow(_pvCopy.Mesh, Matrix4x4.identity);
        if (_contoursOn && _pvCopy.Contours != null && EnsureContourMaterial())
        {
            _contourMat.SetPass(0);
            Graphics.DrawMeshNow(_pvCopy.Contours, Matrix4x4.identity);
        }
    }

    /// <summary>The shadow grid over a made-up mesh (the same max-height-per-cell fill as BuildShadowGrid, 128 cells across).</summary>
    private static void PreviewGrid(Mesh src)
    {
        Bounds b = src.bounds;
        float size = Mathf.Max(b.size.x, b.size.z);
        if (!(size > 0f)) { _grid = null; return; }
        _gcell = size / 128f;
        _gw = Mathf.CeilToInt(b.size.x / _gcell) + 1;
        _gh = Mathf.CeilToInt(b.size.z / _gcell) + 1;
        _gx0 = b.min.x;
        _gz0 = b.min.z;
        var g = new float[_gw * _gh];
        for (int i = 0; i < g.Length; i++) g[i] = float.NegativeInfinity;
        _gverts.Clear();
        src.GetVertices(_gverts);
        foreach (Vector3 p in _gverts)
        {
            int cx = (int)((p.x - _gx0) / _gcell), cz = (int)((p.z - _gz0) / _gcell);
            if (cx < 0 || cz < 0 || cx >= _gw || cz >= _gh) continue;
            int at = cz * _gw + cx;
            if (p.y > g[at]) g[at] = p.y;
        }
        TerrainMath.FillHoles(g, _gw, _gh);
        _grid = g;
    }
}
