using System.Collections.Generic;
using SeaPower;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// The game's terrain in the sensor view, height-tinted: each visible terrain chunk's own mesh (TerrainManager.GetVisibleTerrainChunks,
/// TerrainChunk._meshObject) drawn again from a copy with vertex colours instead of its textures - land in light gray shaded by
/// its slope, the sea bed dark and fading into the background with depth (shallows a little lighter, so coasts read). It is drawn
/// first with depth testing (near hills hide far ones), then the depth is cleared so everything else still draws over it. The sea
/// grid is laid over the land too (Scene.DrawTerrainGrid). Drawn are the chunks the game loads round
/// the camera; those it loads elsewhere for a unit only while that unit is yours or a detected contact (user 2026-12-22; until then only
/// chunks touching the main area were drawn, which let an undetected unit's through); worked out again when the chunk list changes or
/// after 120 frames.
/// </summary>
internal static partial class Terrain
{
    private sealed class Copy
    {
        internal Mesh Source, Mesh;
        internal int VertexCount, Frame;
        internal bool HasLand, Banded;
        internal int Stamp, ShadowVersion;
        internal Mesh Contours;   // contour lines (TerrainLook.cs), local coordinates
    }

    private static readonly Dictionary<TerrainChunk, Copy> _copies = new Dictionary<TerrainChunk, Copy>();
    private static readonly List<Vector3> _verts = new List<Vector3>();
    private static readonly List<Vector3> _normals = new List<Vector3>();
    private static readonly List<int> _tris = new List<int>();
    private static readonly List<Color32> _colors = new List<Color32>();
    private static readonly List<TerrainChunk> _stale = new List<TerrainChunk>();
    private static Material _material;
    private static bool _materialTried;
    private static readonly Vector3 Light = new Vector3(-0.45f, 0.8f, 0.4f).normalized;

    /// <summary>Terrain chunks drawn last frame (the grid on the land is sampled again when this changes).</summary>
    internal static int ChunkCount;

    /// <summary>The player's terrain: what the game loads round the camera. The shadow grid covers it.</summary>
    private static readonly HashSet<TerrainChunk> _connected = new HashSet<TerrainChunk>();
    /// <summary>Terrain outside it that a unit of yours or a detected contact stands on (user 2026-12-22: "undetected unit should not trigger
    /// those renders"). Not in the shadow grid: a far island would stretch it and coarsen every shadow.</summary>
    private static readonly HashSet<TerrainChunk> _islands = new HashSet<TerrainChunk>();

    private static bool Shown(TerrainChunk chunk) => _connected.Contains(chunk) || _islands.Contains(chunk);
    private static readonly List<TerrainChunk> _visibleKey = new List<TerrainChunk>();
    private static readonly List<TerrainChunk> _usable = new List<TerrainChunk>();
    private static readonly List<Rect> _rects = new List<Rect>();
    private static bool _connectedValid;
    private static int _connectedFrame;
    private static bool _hiddenLogged;

    // 2026-11-04, to-do 60: the fill triangles that chamfer the staircase edge of the loaded area. One mesh for
    // every notch, rebuilt only with the connected set (or when TerrainBands changes), destroyed in Forget.
    private static Mesh _fillMesh;
    private static bool _fillDirty = true;
    private static bool _fillBanded;
    private static bool _fillHasLand;
    private static int _fillStamp;
    private static readonly List<int> _fillIndices = new List<int>();
    private static readonly List<Vector3> _fillVerts = new List<Vector3>();
    private static readonly List<Color32> _fillColors = new List<Color32>();
    private static readonly List<int> _fillTris = new List<int>();
    private const int FillSamples = 8;

    /// <summary>
    /// Height tint, metres -> colour: on land green lowlands, olive hills, brown uplands, gray mountains, snow on the peaks;
    /// under the sea teal shallows darkening to deep blue (the deepest fade into the background).
    /// </summary>
    private static readonly (float m, Color c)[] LandRamp =
    {
        (0f, new Color(0.30f, 0.45f, 0.26f)), (150f, new Color(0.40f, 0.52f, 0.28f)), (400f, new Color(0.55f, 0.55f, 0.32f)),
        (800f, new Color(0.55f, 0.43f, 0.28f)), (1500f, new Color(0.52f, 0.48f, 0.45f)), (2500f, new Color(0.85f, 0.85f, 0.88f)),
    };
    private static readonly (float m, Color c)[] SeaRamp =
    {
        (0f, new Color(0.22f, 0.45f, 0.48f)), (50f, new Color(0.14f, 0.32f, 0.40f)), (200f, new Color(0.08f, 0.20f, 0.32f)),
        (1000f, new Color(0.04f, 0.10f, 0.20f)), (3000f, new Color(0.02f, 0.05f, 0.09f)),
    };

    private static Color Ramp((float m, Color c)[] ramp, float m)
    {
        if (m <= ramp[0].m) return ramp[0].c;
        for (int i = 1; i < ramp.Length; i++)
            if (m <= ramp[i].m) return Color.Lerp(ramp[i - 1].c, ramp[i].c, (m - ramp[i - 1].m) / (ramp[i].m - ramp[i - 1].m));
        return ramp[ramp.Length - 1].c;
    }

    /// <summary>True while any terrain chunk is above the sea somewhere in view (the grid is only laid on land then).</summary>
    internal static bool AnyLand;

    /// <summary>Draws the terrain with depth; true when something was drawn (the caller clears the depth after the sea grid).</summary>
    private static bool EnsureMaterial()
    {
        if (_material != null) return true;
        if (_materialTried) return false;
        _materialTried = true;
        Shader shader = Shader.Find("Hidden/Internal-Colored");
        if (shader == null) { Plugin.Log.LogWarning("Hidden/Internal-Colored not found: no terrain in the sensor view."); return false; }
        _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        _material.SetInt("_SrcBlend", (int)BlendMode.One);
        _material.SetInt("_DstBlend", (int)BlendMode.Zero);
        _material.SetInt("_Cull", (int)CullMode.Off);
        _material.SetInt("_ZWrite", 1);
        _material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        return true;
    }

    internal static bool Draw(Camera cam)
    {
        AnyLand = false;
        if (!Plugin.ShowTerrain.Value || !Features.Ours(Feature.Terrain) || !Singleton<TerrainManager>.InstanceExists()) return false;
        if (!EnsureMaterial()) return false;
        List<TerrainChunk> chunks = Singleton<TerrainManager>.Instance.GetVisibleTerrainChunks();
        if (chunks == null || chunks.Count == 0) return false;
        ReadLook();
        UpdateConnected(chunks, cam);
        if (_gridBuiltFor != _shadowsOn || _gridMoved) BuildShadowGrid();   // shadows switched on / off, or the world moved
        EnsureFill();
        AnyLand |= _fillHasLand;
        _material.SetPass(0);
        bool drew = false;
        ChunkCount = 0;
        foreach (TerrainChunk chunk in chunks)
        {
            if (!Usable(chunk) || !Shown(chunk)) continue;
            Copy copy = CopyOf(chunk);
            if (copy?.Mesh == null) continue;
            Graphics.DrawMeshNow(copy.Mesh, chunk._meshObject.transform.localToWorldMatrix);
            drew = true;
            ChunkCount++;
        }
        // the notch fills are already in world coordinates, drawn after the chunks with the same material pass
        if (_fillMesh != null)
        {
            Graphics.DrawMeshNow(_fillMesh, Matrix4x4.identity);
            drew = true;
        }
        if (drew) DrawContours(chunks);
        if (Time.frameCount % 600 == 0) Prune(chunks);
        return drew;
    }

    private static bool Usable(TerrainChunk chunk)
    {
        return chunk?._meshObject != null && chunk._meshObject.activeInHierarchy && chunk._terrainMesh?._mesh != null;
    }

    private static void UpdateConnected(List<TerrainChunk> chunks, Camera cam)
    {
        if (CacheValid(chunks)) return;
        _fillDirty = true;
        _connectedValid = true;
        _connectedFrame = Time.frameCount;
        _visibleKey.Clear();
        for (int i = 0; i < chunks.Count; i++) _visibleKey.Add(chunks[i]);
        _connected.Clear();
        _islands.Clear();
        _usable.Clear();
        _rects.Clear();
        for (int i = 0; i < chunks.Count; i++)
        {
            TerrainChunk chunk = chunks[i];
            if (!Usable(chunk)) continue;
            _usable.Add(chunk);
            _rects.Add(RectOf(chunk));
        }
        if (_usable.Count == 0) return;
        // whose terrain it is, by the game's own test (TerrainManager.updateExistingOrCreateNewChunk): tiles within the view distance of the
        // camera's tile are loaded for the player; any other only because a unit is there, or a fixed site - detected or not
        int hidden = 0;
        int view = Globals._terrainChunksViewDistance;
        Vector2Int here = Utils.longLatToTile(Singleton<RenderPosition>.Instance.CurrentGeoPosition);
        for (int i = 0; i < _usable.Count; i++)
        {
            if ((_usable[i]._coord - here).magnitude <= view) _connected.Add(_usable[i]);
            else if (Runner.ContactNear(_rects[i])) _islands.Add(_usable[i]);   // yours or detected: its island may show
            else hidden++;
        }
        if (hidden > 0 && !_hiddenLogged)
        {
            _hiddenLogged = true;
            Plugin.Log.LogInfo($"Terrain: {hidden} chunk(s) loaded for units your side does not see are hidden");
        }
        if (_islands.Count != _islandsLogged && _islandLogs < 30)
        {
            _islandsLogged = _islands.Count;
            _islandLogs++;
            Plugin.Log.LogInfo($"Terrain: {_islands.Count} chunk(s) away from the camera shown, with a unit of yours or a detected contact on them");
        }
        BuildShadowGrid();
    }

    private static int _islandsLogged, _islandLogs;

    private static bool CacheValid(List<TerrainChunk> chunks)
    {
        if (!_connectedValid || Time.frameCount - _connectedFrame >= 120) return false;
        if (_visibleKey.Count != chunks.Count) return false;
        for (int i = 0; i < chunks.Count; i++) if (!ReferenceEquals(_visibleKey[i], chunks[i])) return false;
        return true;
    }

    /// <summary>World-space x/z rectangle of a chunk's source mesh (the 8 mesh bounds corners through the chunk transform).</summary>
    private static Rect RectOf(TerrainChunk chunk)
    {
        Bounds b = chunk._terrainMesh._mesh.bounds;
        Matrix4x4 m = chunk._meshObject.transform.localToWorldMatrix;
        float xMin = float.MaxValue, xMax = float.MinValue, zMin = float.MaxValue, zMax = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            Vector3 w = m.MultiplyPoint3x4(c);
            if (w.x < xMin) xMin = w.x;
            if (w.x > xMax) xMax = w.x;
            if (w.z < zMin) zMin = w.z;
            if (w.z > zMax) zMax = w.z;
        }
        return new Rect(xMin, zMin, xMax - xMin, zMax - zMin);
    }

    /// <summary>
    /// 2026-11-04, to-do 60: fill the inside corners (notches) of the staircase edge of the connected chunks with
    /// triangle strips, so the edge reads as a diagonal chamfer instead of a row of square steps. Rebuilt only when
    /// the connected set is recomputed (the existing cache key) or TerrainBands changes; one mesh for all notches.
    /// </summary>
    private static void EnsureFill()
    {
        bool bands = Plugin.TerrainBands.Value;
        if (!_fillDirty && _fillBanded == bands && _fillStamp == _stamp) return;
        _fillStamp = _stamp;
        BuildFill(bands);
    }

    private static void BuildFill(bool bands)
    {
        _fillDirty = false;
        _fillBanded = bands;
        _fillHasLand = false;
        if (_fillMesh != null) { Object.Destroy(_fillMesh); _fillMesh = null; }
        _fillVerts.Clear();
        _fillColors.Clear();
        _fillTris.Clear();
        _fillIndices.Clear();
        if (_connected.Count + _islands.Count < 2) return;
        for (int i = 0; i < _usable.Count; i++) if (Shown(_usable[i])) _fillIndices.Add(i);
        for (int ii = 0; ii < _fillIndices.Count; ii++)
        {
            int i = _fillIndices[ii];
            Rect a = _rects[i];
            for (int jj = ii + 1; jj < _fillIndices.Count; jj++)
            {
                int j = _fillIndices[jj];
                Rect b = _rects[j];
                if (!SameSize(a, b) || !Diagonal(a, b, out Vector2 shared, out Vector2 cell1, out Vector2 cell2)) continue;
                bool empty1 = !Covered(cell1);
                bool empty2 = !Covered(cell2);
                if (empty1 == empty2) continue; // need exactly one empty cell: that is an inside corner
                AddNotch(a, b, shared, empty1 ? cell1 : cell2, bands);
            }
        }
        if (_fillVerts.Count == 0) return;
        _fillMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        _fillMesh.indexFormat = _fillVerts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        _fillMesh.SetVertices(_fillVerts);
        _fillMesh.SetColors(_fillColors);
        _fillMesh.SetTriangles(_fillTris, 0, false);
        Bounds bounds = new Bounds(_fillVerts[0], Vector3.zero);
        for (int i = 1; i < _fillVerts.Count; i++) bounds.Encapsulate(_fillVerts[i]);
        _fillMesh.bounds = bounds;
    }

    /// <summary>Only chunks of about the same size take part (x/z widths within 10%).</summary>
    private static bool SameSize(Rect a, Rect b)
    {
        return Mathf.Abs(a.width - b.width) <= 0.1f * Mathf.Max(a.width, b.width)
            && Mathf.Abs(a.height - b.height) <= 0.1f * Mathf.Max(a.height, b.height);
    }

    /// <summary>
    /// True when a and b only touch at one corner (their x/z projections touch but do not overlap). shared is that
    /// corner; cell1 and cell2 are the centres of the two cells that would complete the 2x2 square.
    /// </summary>
    private static bool Diagonal(Rect a, Rect b, out Vector2 shared, out Vector2 cell1, out Vector2 cell2)
    {
        shared = cell1 = cell2 = Vector2.zero;
        float tol = 0.02f * Mathf.Max(a.width, b.width);
        float sepX = Mathf.Max(a.xMin, b.xMin) - Mathf.Min(a.xMax, b.xMax);
        float sepZ = Mathf.Max(a.yMin, b.yMin) - Mathf.Min(a.yMax, b.yMax);
        if (Mathf.Abs(sepX) > tol || Mathf.Abs(sepZ) > tol) return false;
        shared = new Vector2(
            0.5f * (Mathf.Min(a.xMax, b.xMax) + Mathf.Max(a.xMin, b.xMin)),
            0.5f * (Mathf.Min(a.yMax, b.yMax) + Mathf.Max(a.yMin, b.yMin)));
        float ax = shared.x > a.center.x ? -1f : 1f;
        float az = shared.y > a.center.y ? -1f : 1f;
        float bx = shared.x > b.center.x ? -1f : 1f;
        float bz = shared.y > b.center.y ? -1f : 1f;
        if (ax * bx > 0f || az * bz > 0f) return false;
        cell1 = CellCentre(shared, a, b, bx, az, bx, bz);
        cell2 = CellCentre(shared, a, b, ax, bz, bx, bz);
        return true;
    }

    /// <summary>Centre of the completing cell in the quadrant (qx, qz) from the shared corner; its x size comes from the chunk on that x side, its z size from the chunk on that z side.</summary>
    private static Vector2 CellCentre(Vector2 shared, Rect a, Rect b, float qx, float qz, float bx, float bz)
    {
        float w = qx * bx > 0f ? b.width : a.width;
        float h = qz * bz > 0f ? b.height : a.height;
        return new Vector2(shared.x + qx * 0.5f * w, shared.y + qz * 0.5f * h);
    }

    /// <summary>True when a drawn chunk covers a point (used to tell an empty completing cell from a filled one).</summary>
    internal static bool Covered(Vector2 p)
    {
        for (int i = 0; i < _usable.Count; i++)
            if (Shown(_usable[i]) && _rects[i].Contains(p)) return true;
        return false;
    }

    /// <summary>The far end of the chunk edge that faces the empty cell: one end is the shared corner, the other this point.</summary>
    private static Vector2 FarEnd(Rect r, Vector2 shared, Vector2 empty)
    {
        float dx = empty.x - r.center.x;
        float dz = empty.y - r.center.y;
        Vector2 e0, e1;
        if (Mathf.Abs(dx) >= Mathf.Abs(dz))
        {
            float x = dx > 0f ? r.xMax : r.xMin;
            e0 = new Vector2(x, r.yMin);
            e1 = new Vector2(x, r.yMax);
        }
        else
        {
            float z = dz > 0f ? r.yMax : r.yMin;
            e0 = new Vector2(r.xMin, z);
            e1 = new Vector2(r.xMax, z);
        }
        return (e0 - shared).sqrMagnitude >= (e1 - shared).sqrMagnitude ? e0 : e1;
    }

    /// <summary>
    /// Fills one notch: samples the two edges that face the empty cell (from the shared corner outwards) with
    /// Terrain.HeightAt, then joins the two point rows with a triangle strip so the fill follows the land.
    /// </summary>
    private static void AddNotch(Rect a, Rect b, Vector2 shared, Vector2 empty, bool bands)
    {
        Vector2 farA = FarEnd(a, shared, empty);
        Vector2 farB = FarEnd(b, shared, empty);
        Vector3[] rowA = new Vector3[FillSamples];
        Vector3[] rowB = new Vector3[FillSamples];
        for (int i = 0; i < FillSamples; i++)
        {
            float t = i / (float)(FillSamples - 1);
            if (!TryHeight(Vector2.Lerp(shared, farA, t), out rowA[i])) return;
            if (!TryHeight(Vector2.Lerp(shared, farB, t), out rowB[i])) return;
        }
        for (int i = 0; i + 1 < FillSamples; i++)
        {
            AddFillTri(rowA[i], rowA[i + 1], rowB[i], bands);
            AddFillTri(rowA[i + 1], rowB[i + 1], rowB[i], bands);
        }
    }

    private static bool TryHeight(Vector2 xz, out Vector3 point)
    {
        point = Vector3.zero;
        try
        {
            float h = HeightAt(new Vector3(xz.x, 0f, xz.y));
            if (NoHeight(h)) return false;
            point = new Vector3(xz.x, h, xz.y);
            return true;
        }
        catch (System.Exception)
        {
            return false; // no height for this notch: leave the staircase as it was
        }
    }

    /// <summary>Adds one fill triangle flat-shaded like a terrain band: its own face normal (turned up) and mean height.</summary>
    private static void AddFillTri(Vector3 a, Vector3 b, Vector3 c, bool bands)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.sqrMagnitude < 1e-12f) return;
        n.Normalize();
        if (n.y < 0f) n = -n;
        float y = (a.y + b.y + c.y) / 3f;
        Color col = TerrainColor((a + b + c) / 3f, n, bands);
        int i = _fillVerts.Count;
        _fillVerts.Add(a); _fillVerts.Add(b); _fillVerts.Add(c);
        _fillColors.Add(col); _fillColors.Add(col); _fillColors.Add(col);
        _fillTris.Add(i); _fillTris.Add(i + 1); _fillTris.Add(i + 2);
        if (a.y > 0f || b.y > 0f || c.y > 0f) _fillHasLand = true;
    }

    private static int _refreshFrame = -1;

    private static Copy CopyOf(TerrainChunk chunk)
    {
        Mesh src = chunk._terrainMesh._mesh;
        // (2026-11-10: the 1200-frame refresh came due for every chunk in the same frame - a hitch every 20 s or so; now at most one
        // chunk is refreshed per frame, the others keep their copy until their turn)
        bool same = _copies.TryGetValue(chunk, out Copy copy) && copy.Source == src && copy.VertexCount == src.vertexCount
            && copy.Banded == Plugin.TerrainBands.Value && copy.Stamp == _stamp;
        // a refresh (every 1200 frames) or new shadows (the loaded area changed): one chunk per frame, the others keep their copy
        bool due = Time.frameCount - copy?.Frame >= 1200 || (_shadowsOn && copy != null && copy.ShadowVersion != _shadowVersion);
        if (same && due && _refreshFrame != Time.frameCount) { _refreshFrame = Time.frameCount; same = false; }
        if (same)
        {
            if (copy.Mesh != null) AnyLand |= copy.HasLand;
            return copy;
        }
        if (copy == null)
        {
            copy = new Copy();
            _copies[chunk] = copy;
        }
        copy.Frame = Time.frameCount;
        copy.Source = src;
        copy.VertexCount = src.vertexCount;
        copy.Banded = Plugin.TerrainBands.Value;
        copy.Stamp = _stamp;
        copy.ShadowVersion = _shadowVersion;
        try { Build(chunk, src, copy); }
        catch (System.Exception e) { Plugin.LogOnce("terrain-copy", e); copy.Mesh = null; }
        if (copy.Mesh != null) AnyLand |= copy.HasLand;
        return copy;
    }

    private static void Build(TerrainChunk chunk, Mesh src, Copy copy) => BuildCore(chunk._meshObject.transform.localToWorldMatrix, src, copy);

    /// <summary>The coloured copy (and contours) of a terrain mesh placed by l2w. Split from Build 2026-11-10 so the menu's "?"
    /// picture colours a made-up island with this same code.</summary>
    private static void BuildCore(Matrix4x4 l2w, Mesh src, Copy copy)
    {
        if (!src.isReadable) { copy.Mesh = null; return; }
        _verts.Clear();
        _normals.Clear();
        _tris.Clear();
        _colors.Clear();
        src.GetVertices(_verts);
        src.GetNormals(_normals);
        src.GetTriangles(_tris, 0);
        if (_verts.Count == 0 || _tris.Count == 0) { copy.Mesh = null; return; }
        bool hasLand = false;
        if (Plugin.TerrainBands.Value)
        {
            // stepped: every triangle gets its own three vertices and one colour (its height band, lit by its own face), so the
            // bands and facets show as hard edges instead of blending across the triangle
            int triCount = _tris.Count;
            BeginContours();
            _fverts.Clear();
            _fcolors.Clear();
            // (2026-11-11, to-do 115) the two triangles of a grid square are coloured as one: each on its own flipped between
            // light and dark along every slope (two face normals, two centroids, two band picks per square: saw-teeth)
            for (int k = 0; k + 2 < triCount; k += 3)
            {
                bool pair = k + 5 < triCount && SharesEdge(k, k + 3);
                Vector3 centre = Vector3.zero, normal = Vector3.zero;
                int last = pair ? k + 3 : k;
                for (int q = k; q <= last; q += 3)
                {
                    Vector3 wa = l2w.MultiplyPoint3x4(_verts[_tris[q]]), wb = l2w.MultiplyPoint3x4(_verts[_tris[q + 1]]), wc = l2w.MultiplyPoint3x4(_verts[_tris[q + 2]]);
                    Vector3 n = Vector3.Cross(wb - wa, wc - wa);     // (length = twice the triangle's area: the bigger one counts more)
                    if (n.y < 0f) n = -n;
                    normal += n;
                    centre += (wa + wb + wc) / 3f;
                }
                centre /= pair ? 2f : 1f;
                normal = normal.sqrMagnitude > 1e-12f ? normal.normalized : Vector3.up;
                if (centre.y > 0f) hasLand = true;
                Color col = TerrainColor(centre, normal, true);
                for (int q = k; q <= last; q += 3)
                {
                    Vector3 a = _verts[_tris[q]], b = _verts[_tris[q + 1]], c = _verts[_tris[q + 2]];
                    if (_contoursOn) ContourTri(a, b, c, l2w.MultiplyPoint3x4(a).y, l2w.MultiplyPoint3x4(b).y, l2w.MultiplyPoint3x4(c).y);
                    _fverts.Add(a); _fverts.Add(b); _fverts.Add(c);
                    _fcolors.Add(col); _fcolors.Add(col); _fcolors.Add(col);
                }
                if (pair) k += 3;
            }
            _ftris.Clear();
            for (int k = 0; k < _fverts.Count; k++) _ftris.Add(k);
            if (copy.Mesh == null) copy.Mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            Mesh fm = copy.Mesh;
            fm.Clear();
            fm.indexFormat = _fverts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            fm.SetVertices(_fverts);
            fm.SetColors(_fcolors);
            fm.SetTriangles(_ftris, 0, false);
            fm.bounds = src.bounds;
            copy.HasLand = hasLand;
            EndContours(ref copy.Contours, src.bounds);
            return;
        }
        _wys.Clear();
        for (int i = 0; i < _verts.Count; i++)
        {
            Vector3 w = l2w.MultiplyPoint3x4(_verts[i]);
            Vector3 n = i < _normals.Count ? l2w.MultiplyVector(_normals[i]).normalized : Vector3.up;
            if (w.y > 0f) hasLand = true;
            _wys.Add(w.y);
            _colors.Add(TerrainColor(w, n, false));
        }
        BeginContours();
        if (_contoursOn)
            for (int k = 0; k + 2 < _tris.Count; k += 3)
            {
                int i0 = _tris[k], i1 = _tris[k + 1], i2 = _tris[k + 2];
                ContourTri(_verts[i0], _verts[i1], _verts[i2], _wys[i0], _wys[i1], _wys[i2]);
            }
        EndContours(ref copy.Contours, src.bounds);
        if (copy.Mesh == null) copy.Mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        Mesh m = copy.Mesh;
        m.Clear();
        m.indexFormat = src.indexFormat;
        m.SetVertices(_verts);
        m.SetColors(_colors);
        m.SetTriangles(_tris, 0, false);
        m.bounds = src.bounds;
        copy.HasLand = hasLand;
    }

    /// <summary>True when the triangles starting at _tris[i] and _tris[j] share two corners (the two halves of a grid square).</summary>
    private static bool SharesEdge(int i, int j)
    {
        int shared = 0;
        for (int a = 0; a < 3; a++)
            for (int b = 0; b < 3; b++)
                if (_tris[i + a] == _tris[j + b]) shared++;
        return shared == 2;
    }

    private static readonly List<float> _wys = new List<float>();
    private static readonly List<Vector3> _fverts = new List<Vector3>();
    private static readonly List<Color32> _fcolors = new List<Color32>();
    private static readonly List<int> _ftris = new List<int>();

    // (the band edges are in TerrainMath.cs)
    private static float[] LandBands => TerrainMath.LandBands;
    private static float[] SeaBands => TerrainMath.SeaBands;
    private static float BandMiddle(float[] bands, float m) => TerrainMath.BandMiddle(bands, m);

    /// <summary>Colour of terrain at Unity height y with surface normal n; stepped = snapped to its band.</summary>
    internal static Color BandColor(float y, Vector3 n, bool stepped)
    {
        float lit = 0.55f + 0.45f * Mathf.Clamp01(Vector3.Dot(n, Light));
        float heightM = y * Runner.MetersPerUnit;
        Color c;
        if (y > 0f)
        {
            c = Ramp(LandRamp, stepped ? BandMiddle(LandBands, heightM) : heightM) * lit;
        }
        else
        {
            // sea bed: by depth, the deepest blending into the background
            float depthM = stepped ? BandMiddle(SeaBands, -heightM) : -heightM;
            c = Color.Lerp(Ramp(SeaRamp, depthM), Style.Background, Mathf.Clamp01((depthM - 1500f) / 3000f)) * Mathf.Lerp(0.8f, 1f, lit);
        }
        c.a = 1f;
        return c;
    }

    private static void Prune(List<TerrainChunk> visible)
    {
        _stale.Clear();
        var keep = new HashSet<TerrainChunk>(visible);
        foreach (var kv in _copies) if (kv.Key == null || !keep.Contains(kv.Key)) _stale.Add(kv.Key);
        foreach (TerrainChunk c in _stale)
        {
            if (_copies.TryGetValue(c, out Copy copy) && copy.Mesh != null) Object.Destroy(copy.Mesh);
            if (copy?.Contours != null) Object.Destroy(copy.Contours);
            _copies.Remove(c);
        }
    }

    internal static void Forget()
    {
        foreach (var kv in _copies)
        {
            if (kv.Value.Mesh != null) Object.Destroy(kv.Value.Mesh);
            if (kv.Value.Contours != null) Object.Destroy(kv.Value.Contours);
        }
        _grid = null;
        _copies.Clear();
        _connected.Clear();
        _islands.Clear();
        _visibleKey.Clear();
        _usable.Clear();
        _rects.Clear();
        _connectedValid = false;
        _connectedFrame = 0;
        _hiddenLogged = false;
        if (_fillMesh != null) Object.Destroy(_fillMesh);
        _fillMesh = null;
        _fillDirty = true;
        _fillBanded = false;
        _fillHasLand = false;
        _fillIndices.Clear();
        _fillVerts.Clear();
        _fillColors.Clear();
        _fillTris.Clear();
    }

    /// <summary>The terrain height at a world point (Unity y; below 0 is sea bed), from the game's own height lookup.</summary>
    internal static float HeightAt(Vector3 p)
    {
        return TerrainUtils.GetHeightAt(Utils.worldPositionFromUnityToLongLat(p, Globals._currentCenterTile));
    }

    /// <summary>
    /// The game's "no height here" answer: TerrainUtils.GetHeightAt returns -10000 with terrain off, outside the map, or where no
    /// chunk is loaded. Not a depth - callers must skip it (to-do 32, 2026-11-11).
    /// </summary>
    internal static bool NoHeight(float h) => h <= -9000f;
}
