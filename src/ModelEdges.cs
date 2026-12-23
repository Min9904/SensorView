using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// Thin lines along a model's hard edges and open edges, worked out once per mesh from the welded vertices: a line mesh drawn with
/// Graphics.DrawMeshNow. The cache also remembers "no edges", and builds at most one new mesh per frame so a busy picture does not stall.
/// Built 2026-11-02, taken out the same day ("cactus" on faceted domes); back 2026-11-09 as an option ([Models] EdgeLines: Off / FlatOnly
/// / Always, default FlatOnly - the user: "add option to draw mesh outline for the default option").
/// </summary>
internal static class ModelEdges
{
    private struct EdgeInfo
    {
        public int Count;
        public Vector3 N;
        public bool Sharp;
        public long Orig;   // the first face's own (unwelded) vertex pair: a second face using the same pair is smooth-shaded with it
    }

    private static readonly Dictionary<int, Mesh> _edges = new Dictionary<int, Mesh>();
    private static int _builtFrame = -1;

    /// <summary>The cached line mesh, or null (not worked out yet, being read back, or none).</summary>
    internal static Mesh Get(Mesh src)
    {
        if (src == null) return null;
        int id = src.GetInstanceID();
        if (_edges.TryGetValue(id, out Mesh m)) return m;
        if (_builtFrame == Time.frameCount) return null;
        // a locked mesh is still being copied back: try again in a later frame
        if (!MeshReader.Get(src, out MeshReader.Data d))
        {
            if (!MeshReader.IsPending(src)) _edges[id] = null;
            return null;
        }
        _builtFrame = Time.frameCount;
        if (d.Tris == null || d.Tris.Length / 3 > 300000) { _edges[id] = null; return null; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try { m = Build(d, Plugin.EdgeAngle.Value, src.name); }
        catch (System.Exception e) { Plugin.LogOnce("edges", e); m = null; }
        _edges[id] = m;
        if (DrawLog.On) Plugin.Log.LogInfo($"Edges {src.name}: {d.Tris.Length / 3} triangles -> {(m == null ? 0 : m.GetIndexCount(0) / 2)} lines, {sw.ElapsedMilliseconds} ms");
        return m;
    }

    private static Mesh Build(MeshReader.Data d, float angleDeg, string name)
    {
        Vector3[] verts = d.Verts;
        int[] tris = d.Tris;
        if (verts == null || tris == null || verts.Length == 0) return null;

        // weld the points that UV or normal seams split: one point per spot on the surface
        Vector3 min = verts[0], max = verts[0];
        for (int i = 1; i < verts.Length; i++) { min = Vector3.Min(min, verts[i]); max = Vector3.Max(max, verts[i]); }
        float cell = Mathf.Max(1e-4f, 0.0005f * (max - min).magnitude);
        var map = new Dictionary<Vector3Int, int>(verts.Length);
        var pos = new List<Vector3>(verts.Length);
        var remap = new int[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            var key = new Vector3Int(Mathf.RoundToInt(v.x / cell), Mathf.RoundToInt(v.y / cell), Mathf.RoundToInt(v.z / cell));
            if (!map.TryGetValue(key, out int w))
            {
                w = pos.Count;
                map[key] = w;
                pos.Add(v);
            }
            remap[i] = w;
        }

        bool shading = Plugin.EdgeUseShading.Value;
        float cosAngle = Mathf.Cos(Mathf.Clamp(angleDeg, 1f, 89f) * Mathf.Deg2Rad);
        // the key of an edge: i * np + j. With i << 32 | j the hash is i ^ j, nearly the same for all edges of neighbouring points: the first look at a big ship froze the
        // game for up to half a second (Slava's hull 528 ms, now 13; the lines are the same)
        long np = pos.Count;
        var edges = new Dictionary<long, EdgeInfo>();
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
            if (ia < 0 || ib < 0 || ic < 0 || ia >= remap.Length || ib >= remap.Length || ic >= remap.Length) continue;
            int a = remap[ia], b = remap[ib], c = remap[ic];
            if (a == b || b == c || a == c) continue;
            Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
            if (n.sqrMagnitude < 1e-12f) continue;
            n.Normalize();
            AddEdge(edges, a, b, ia, ib, n, cosAngle, shading, np);
            AddEdge(edges, b, c, ib, ic, n, cosAngle, shading, np);
            AddEdge(edges, a, c, ia, ic, n, cosAngle, shading, np);
        }

        // keep the outline: open edges, non-manifold ones and hard creases
        var pairs = new List<int>();
        foreach (var kv in edges)
        {
            EdgeInfo e = kv.Value;
            if (e.Count == 1 || e.Count > 2 || e.Sharp)
            {
                pairs.Add((int)(kv.Key / np));
                pairs.Add((int)(kv.Key % np));
            }
        }
        if (pairs.Count == 0) return null;
        DropSmallPieces(pairs, pos, (max - min).magnitude * Mathf.Clamp(Plugin.EdgeMinFeature.Value, 0f, 0.5f));
        if (pairs.Count == 0) return null;

        var mesh = new Mesh { name = name + " (SV edges)", hideFlags = HideFlags.HideAndDontSave };
        // the format must be set before the vertices go in
        mesh.indexFormat = pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(pos);
        mesh.SetIndices(pairs.ToArray(), MeshTopology.Lines, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Edge lines that join into a piece smaller than minSize across (portholes, vents, small fittings baked into a detailed hull mesh)
    /// are dropped (user 2026-11-02: "the lines render are still clutter-y, perhaps due to high detail part on hull"); long hull and
    /// superstructure lines join into big pieces and stay. Pieces = lines connected through shared points (union-find).
    /// </summary>
    private static void DropSmallPieces(List<int> pairs, List<Vector3> pos, float minSize)
    {
        if (minSize <= 0f) return;
        var parent = new Dictionary<int, int>();
        int Find(int x)
        {
            if (!parent.TryGetValue(x, out int p)) { parent[x] = x; return x; }
            while (p != x) { int gp = parent[p]; parent[x] = gp; x = p; p = gp; }
            return x;
        }
        for (int i = 0; i < pairs.Count; i += 2)
        {
            int a = Find(pairs[i]), b = Find(pairs[i + 1]);
            if (a != b) parent[a] = b;
        }
        var lo = new Dictionary<int, Vector3>();
        var hi = new Dictionary<int, Vector3>();
        foreach (int v in parent.Keys.ToList())
        {
            int r = Find(v);
            Vector3 p = pos[v];
            if (lo.TryGetValue(r, out Vector3 l)) { lo[r] = Vector3.Min(l, p); hi[r] = Vector3.Max(hi[r], p); }
            else { lo[r] = p; hi[r] = p; }
        }
        float min2 = minSize * minSize;
        int w = 0;
        for (int i = 0; i < pairs.Count; i += 2)
        {
            int r = Find(pairs[i]);
            if ((hi[r] - lo[r]).sqrMagnitude < min2) continue;
            pairs[w++] = pairs[i];
            pairs[w++] = pairs[i + 1];
        }
        pairs.RemoveRange(w, pairs.Count - w);
    }

    private static long PairKey(int i, int j) => i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;

    /// <summary>
    /// One triangle edge (welded points i, j; the mesh's own vertices oi, oj). With shading on, an edge the two faces share through the
    /// SAME mesh vertices is smooth-shaded by the modeller and never sharp, whatever the angle - round domes, dishes and cylinders are
    /// many flat facets 20-40 deg apart and drew a spiky "cactus" (user 2026-11-02); hard edges have their vertices split.
    /// </summary>
    private static void AddEdge(Dictionary<long, EdgeInfo> edges, int i, int j, int oi, int oj, Vector3 n, float cosAngle, bool shading, long np)
    {
        if (i == j) return;
        if (i > j) { int tmp = i; i = j; j = tmp; }
        long key = i * np + j;
        if (edges.TryGetValue(key, out EdgeInfo info))
        {
            info.Count++;
            // abs: game meshes wind inconsistently and are drawn double-sided, so a flipped coplanar face is no edge
            bool smooth = shading && PairKey(oi, oj) == info.Orig;
            if (!smooth && Mathf.Abs(Vector3.Dot(info.N, n)) < cosAngle) info.Sharp = true;
            edges[key] = info;
        }
        else edges[key] = new EdgeInfo { Count = 1, N = n, Orig = PairKey(oi, oj) };
    }

    internal static void Forget()
    {
        foreach (var kv in _edges)
            if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
        _edges.Clear();
        _builtFrame = -1;
    }
}
