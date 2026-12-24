using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// A mesh's vertex positions and triangles, also for meshes the game keeps locked (not readable on the CPU: in game every base-game
/// ship mesh is, 2026-10-31 - the Bunker Hill's hull and SPG-62 dishes). Readable meshes are read at once; a locked one is copied back
/// from the graphics card (Mesh.GetVertexBuffer / GetIndexBuffer + AsyncGPUReadback), which takes a few frames: Get returns false until
/// then (and for good if the copy fails - logged once). Cached per mesh.
/// </summary>
internal static class MeshReader
{
    internal sealed class Data
    {
        internal Vector3[] Verts;
        internal int[] Tris;
        internal Vector3[] Normals;   // the model's own, null when it has none or keeps them in a way not read here
    }

    private sealed class Pending
    {
        internal byte[] Vb, Ib;
        internal bool VbDone, IbDone, Failed;
        internal int Stride, Offset, Count;
        internal int NormalAt = -1;   // in the same buffer; -1: none
        internal VertexAttributeFormat NormalFormat;
        internal IndexFormat Format;
        internal Mesh Mesh;
    }

    private static readonly Dictionary<int, Data> _done = new Dictionary<int, Data>();
    private static readonly Dictionary<int, Pending> _pending = new Dictionary<int, Pending>();
    private static readonly HashSet<int> _failed = new HashSet<int>();
    private static readonly List<Vector3> _v = new List<Vector3>();
    private static readonly List<int> _t = new List<int>();

    /// <summary>True with the mesh's data (mesh-local positions, triangle indices of every triangle sub-mesh).</summary>
    internal static bool Get(Mesh mesh, out Data data)
    {
        data = null;
        if (mesh == null) return false;
        int id = mesh.GetInstanceID();
        if (_done.TryGetValue(id, out data)) return true;
        if (_failed.Contains(id)) return false;
        if (mesh.isReadable)
        {
            _v.Clear();
            mesh.GetVertices(_v);
            _t.Clear();
            var all = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(_t, s);
                all.AddRange(_t);
            }
            data = new Data { Verts = _v.ToArray(), Tris = all.ToArray() };
            if (mesh.HasVertexAttribute(VertexAttribute.Normal)) data.Normals = mesh.normals;
            _v.Clear();
            _t.Clear();
            Keep(id, data);
            return true;
        }
        if (_pending.TryGetValue(id, out Pending p))
        {
            if (p.Failed) { _pending.Remove(id); _failed.Add(id); return false; }
            if (!p.VbDone || !p.IbDone) return false;
            _pending.Remove(id);
            data = Decode(p);
            if (data == null) { _failed.Add(id); return false; }
            Keep(id, data);
            return true;
        }
        Request(mesh, id);
        return false;
    }

    /// <summary>This mesh is still being copied back (ask again in a few frames).</summary>
    internal static bool IsPending(Mesh mesh) => mesh != null && _pending.ContainsKey(mesh.GetInstanceID());

    private static void Keep(int id, Data d)
    {
        if (_done.Count > 400) _done.Clear();
        _done[id] = d;
    }

    private static void Request(Mesh mesh, int id)
    {
        try
        {
            if (!mesh.HasVertexAttribute(VertexAttribute.Position) || mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32
                || mesh.GetVertexAttributeDimension(VertexAttribute.Position) < 3)
            {
                Fail(id, mesh, "positions not 3 x float32");
                return;
            }
            int stream = mesh.GetVertexAttributeStream(VertexAttribute.Position);
            var p = new Pending
            {
                Stride = mesh.GetVertexBufferStride(stream),
                Offset = mesh.GetVertexAttributeOffset(VertexAttribute.Position),
                Count = mesh.vertexCount,
                Format = mesh.indexFormat,
                Mesh = mesh,
            };
            if (mesh.HasVertexAttribute(VertexAttribute.Normal) && mesh.GetVertexAttributeStream(VertexAttribute.Normal) == stream && mesh.GetVertexAttributeDimension(VertexAttribute.Normal) >= 3)
            {
                p.NormalAt = mesh.GetVertexAttributeOffset(VertexAttribute.Normal);
                p.NormalFormat = mesh.GetVertexAttributeFormat(VertexAttribute.Normal);
            }
            _pending[id] = p;
            GraphicsBuffer vb = mesh.GetVertexBuffer(stream);
            GraphicsBuffer ib = mesh.GetIndexBuffer();
            if (vb == null || ib == null) { vb?.Dispose(); ib?.Dispose(); p.Failed = true; Fail(id, mesh, "no GPU buffer"); return; }
            AsyncGPUReadback.Request(vb, r =>
            {
                if (r.hasError) { p.Failed = true; Fail(id, mesh, "vertex copy failed"); }
                else { p.Vb = r.GetData<byte>().ToArray(); p.VbDone = true; }
                vb.Dispose();
            });
            AsyncGPUReadback.Request(ib, r =>
            {
                if (r.hasError) { p.Failed = true; Fail(id, mesh, "index copy failed"); }
                else { p.Ib = r.GetData<byte>().ToArray(); p.IbDone = true; }
                ib.Dispose();
            });
        }
        catch (System.Exception e)
        {
            if (_pending.TryGetValue(id, out Pending p)) p.Failed = true;
            Fail(id, mesh, e.GetType().Name + ": " + e.Message);
        }
    }

    private static int _failLogged;

    private static void Fail(int id, Mesh mesh, string why)
    {
        _failed.Add(id);
        if (_failLogged++ < 20) Plugin.Log.LogInfo($"Mesh read {mesh?.name}: locked and could not be copied back ({why}) - its shape rule falls back");
    }

    private static Data Decode(Pending p)
    {
        try
        {
            var verts = new Vector3[p.Count];
            for (int i = 0; i < p.Count; i++)
            {
                int o = i * p.Stride + p.Offset;
                if (o + 12 > p.Vb.Length) return null;
                verts[i] = new Vector3(System.BitConverter.ToSingle(p.Vb, o), System.BitConverter.ToSingle(p.Vb, o + 4), System.BitConverter.ToSingle(p.Vb, o + 8));
            }
            var tris = new List<int>();
            bool wide = p.Format == IndexFormat.UInt32;
            for (int s = 0; s < p.Mesh.subMeshCount; s++)
            {
                SubMeshDescriptor sd = p.Mesh.GetSubMesh(s);
                if (sd.topology != MeshTopology.Triangles) continue;
                for (int k = 0; k < sd.indexCount; k++)
                {
                    int at = (sd.indexStart + k) * (wide ? 4 : 2);
                    if (at + (wide ? 4 : 2) > p.Ib.Length) return null;
                    int idx = (wide ? (int)System.BitConverter.ToUInt32(p.Ib, at) : System.BitConverter.ToUInt16(p.Ib, at)) + sd.baseVertex;
                    if (idx < 0 || idx >= p.Count) return null;
                    tris.Add(idx);
                }
            }
            return new Data { Verts = verts, Tris = tris.ToArray(), Normals = NormalsOf(p) };
        }
        catch (System.Exception e) { Plugin.NoteOnce("mesh-read", e); return null; }
    }

    private static Vector3[] NormalsOf(Pending p)
    {
        int size = p.NormalFormat == VertexAttributeFormat.Float32 ? 4 : p.NormalFormat == VertexAttributeFormat.Float16 || p.NormalFormat == VertexAttributeFormat.SNorm16 ? 2 : p.NormalFormat == VertexAttributeFormat.SNorm8 ? 1 : 0;
        if (p.NormalAt < 0 || size == 0) return null;
        var n = new Vector3[p.Count];
        for (int i = 0; i < p.Count; i++)
        {
            int o = i * p.Stride + p.NormalAt;
            if (o + size * 3 > p.Vb.Length) return null;
            float At(int k) => size == 4 ? System.BitConverter.ToSingle(p.Vb, o + k * 4) : size == 1 ? Mathf.Max(-1f, (sbyte)p.Vb[o + k] / 127f)
                : p.NormalFormat == VertexAttributeFormat.Float16 ? Mathf.HalfToFloat(System.BitConverter.ToUInt16(p.Vb, o + k * 2)) : Mathf.Max(-1f, System.BitConverter.ToInt16(p.Vb, o + k * 2) / 32767f);
            n[i] = new Vector3(At(0), At(1), At(2));
        }
        return n;
    }

    internal static void Forget()
    {
        _done.Clear();
        _pending.Clear();
        _failed.Clear();
    }
}
