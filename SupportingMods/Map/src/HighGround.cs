using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SeaPower;
using SensorView;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorViewMap;

/// <summary>
/// The terrain warning (user 2026-12-24, to-do 171): for the selected aircraft or helicopter of yours the land as high as it flies or higher is hatched, for a submarine the water shallower than it
/// is deep. After the terrain warning of the R.A.T.S. Topographic Map by Lukas Struckl (Ratte), with permission; the code is our own. Strips on the ground, worked out on another thread from
/// the heights the map's ground was painted from (Land.Source), anew when the unit has climbed or dived far enough or the ground is another one: the ground itself is not painted again.
/// Drawn right after the ground (SensorViewGround.Over): hills hide what is behind them, signs and labels stay on top.
/// </summary>
internal sealed class HighGround
{
    private const float Foot = Orders.Foot;

    private readonly struct Limit
    {
        internal readonly float Height;     // world units: ground from here up is hatched
        internal readonly bool Sea;         // a submarine's: the sea bed only
        internal Limit(float height, bool sea) { Height = height; Sea = sea; }
    }

    private sealed class Strips { internal Vector3[] V; internal int[] I; internal Bounds Box; }

    private Mesh _mesh;
    private Material _ink;
    private Task<Strips> _work;
    private SensorViewGround.Source _of, _newOf;
    private Limit _limit, _newLimit;
    private float _spacing, _newSpacing, _width, _newWidth, _texel, _askedAt = -10f;
    private bool _there, _wanted;
    private Camera _cam;

    /// <summary>For tests.</summary>
    internal string Last = "none";

    /// <summary>Every frame, before the picture is drawn. texel: world units a pixel of the map takes.</summary>
    internal void Want(Land land, Camera cam, float texel)
    {
        _cam = cam;
        _texel = texel;
        Take();
        _wanted = Rows.TerrainWarning.Value && land.Source != null && Of(Game.Selected, out Limit limit) && Ask(land.Source, land.Area, limit, texel);
        land.Ground.Over = _wanted ? _draw ??= Draw : null;
    }

    /// <summary>What ground is dangerous for a unit: only your own, in the air or under water, and selected on the map.</summary>
    private static bool Of(ObjectBase o, out Limit limit)
    {
        limit = default;
        if (o == null || o.IsDestroyed || o._taskforce != Globals._playerTaskforce || Chart.Of(o)?.Selected != true) return false;
        float y = o.transform.position.y;
        switch (o)
        {
            case Aircraft a when a._isInFlight:
            case Helicopter h when h._isInFlight:
                limit = new Limit(Mathf.Max(y, 0f), false);
                return true;
            case Submarine _ when y < -10f * Foot:   // (on the surface: no depth to speak of)
                limit = new Limit(y, true);
                return true;
        }
        return false;
    }

    private bool Ask(SensorViewGround.Source source, Rect area, Limit limit, float texel)
    {
        // (steps, so that the lines stay where they are while the map is zoomed a little)
        float spacing = Mathf.Pow(2f, Mathf.Ceil(Mathf.Log(Mathf.Max(2f, Mod.WarningSpacing.Value) * Picture.Scale * texel, 2f) * 2f) / 2f);
        float width = Mathf.Pow(2f, Mathf.Round(Mathf.Log(Mod.WarningWidth.Value * Picture.Scale * texel, 2f) * 4f) / 4f);
        float moved = Mathf.Abs(limit.Height - _limit.Height);
        bool right = _there && ReferenceEquals(source, _of) && limit.Sea == _limit.Sea && spacing == _spacing && width == _width && moved < Mathf.Max(10f * Foot, Mathf.Abs(limit.Height) * 0.01f);
        // (another unit, or one that dives where it flew: nothing rather than the hatching of the one before)
        bool usable = _there && limit.Sea == _limit.Sea && ReferenceEquals(_unit, Game.Selected);
        if (right && usable) return true;
        if (_work == null && (!usable || Time.unscaledTime - _askedAt > 0.4f))
        {
            _askedAt = Time.unscaledTime;
            _newOf = source; _newLimit = limit; _newSpacing = spacing; _newWidth = width; _newUnit = Game.Selected;
            float fine = Mathf.Max(source.Step, 3.5f * texel);
            _work = System.Threading.Tasks.Task.Factory.StartNew(() => Build(source, area, limit, spacing, width, fine), System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        return usable;
    }

    private ObjectBase _unit, _newUnit;

    private void Take()
    {
        if (_work == null || !_work.IsCompleted) return;
        Task<Strips> done = _work;
        _work = null;
        if (done.Status != TaskStatus.RanToCompletion) { Mod.LogOnce("terrain-warning", done.Exception); _askedAt = Time.unscaledTime + 5f; return; }
        _of = _newOf; _limit = _newLimit; _spacing = _newSpacing; _width = _newWidth; _unit = _newUnit;
        _there = true;
        Strips s = done.Result;
        if (_mesh == null) _mesh = new Mesh { name = "Sensor View terrain warning", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        _mesh.Clear();
        _mesh.SetVertices(s.V);
        _mesh.SetIndices(s.I, MeshTopology.Triangles, 0, false);
        _mesh.bounds = s.Box;
        Last = $"{(_limit.Sea ? "sea bed" : "land")} above {_limit.Height / Foot:0} ft, {s.V.Length} corners, lines {_spacing * Game.MetresPerUnit:0} m apart";
    }

    /// <summary>
    /// Lines from north-west to south-east at fixed places of the world, each cut where the ground passes the limit (straight between two points of the heights).
    /// </summary>
    private static Strips Build(SensorViewGround.Source s, Rect area, Limit limit, float spacing, float width, float fine)
    {
        float[] h = s.Heights;
        int w = s.Width, n = s.Height;
        float x0 = s.First.x, z0 = s.First.y, x1 = x0 + (w - 1) * s.Step, z1 = z0 + (n - 1) * s.Step;
        // (only where there is ground to stand on: the heights reach further, and close in the hills out there hung in front of everything)
        float left = Mathf.Max(x0, area.xMin), right = Mathf.Min(x1, area.xMax), low = Mathf.Max(z0, area.yMin), high = Mathf.Min(z1, area.yMax);
        var v = new List<Vector3>();
        var tri = new List<int>();
        float At(float x, float z)
        {
            float fx = Mathf.Clamp((x - x0) / s.Step, 0f, w - 1.001f), fz = Mathf.Clamp((z - z0) / s.Step, 0f, n - 1.001f);
            int ix = (int)fx, iz = (int)fz, i = iz * w + ix;
            fx -= ix; fz -= iz;
            float a = h[i], b = h[i + 1], c = h[i + w], d = h[i + w + 1];
            if (float.IsNegativeInfinity(Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d)))) return float.NegativeInfinity;
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        }
        // above 0: dangerous
        float Over(float y) => float.IsNegativeInfinity(y) ? -1f : limit.Sea ? Mathf.Min(y - limit.Height, -y) : Mathf.Min(y - limit.Height, y);
        float half = width * 0.5f / 1.41421356f, apart = spacing * 1.41421356f, step = fine / 1.41421356f;
        var side = new Vector3(half, 0f, half);
        for (float c = Mathf.Ceil((left + low) / apart) * apart; c < right + high; c += apart)
        {
            float from = Mathf.Max(left, c - high), to = Mathf.Min(right, c - low);
            if (to - from < step) continue;
            int count = Mathf.CeilToInt((to - from) / step);
            float dx = (to - from) / count, y = At(from, c - from), over = Over(y);
            bool on = false;
            void Put(float x, float height, bool join)
            {
                var p = new Vector3(x, height, c - x);
                v.Add(p - side); v.Add(p + side);
                if (!join) return;
                int i = v.Count - 4;
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 3); tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
            }
            if (over > 0f) { Put(from, y, false); on = true; }
            for (int k = 1; k <= count; k++)
            {
                float x = from + k * dx, y2 = At(x, c - x), over2 = Over(y2);
                if (over2 > 0f != on)
                {
                    // (one of the two may have no height)
                    float t = Mathf.Clamp01(over / (over - over2)), cut = x - dx + t * dx, edge = float.IsNegativeInfinity(y) ? y2 : float.IsNegativeInfinity(y2) ? y : Mathf.Lerp(y, y2, t);
                    Put(cut, edge, on);
                    on = !on;
                }
                if (on) Put(x, y2, true);
                y = y2; over = over2;
            }
        }
        return new Strips { V = v.ToArray(), I = tri.ToArray(), Box = new Bounds(new Vector3((x0 + x1) * 0.5f, 0f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 40000f / Game.MetresPerUnit, z1 - z0)) };
    }

    private Action _draw;
    internal Vector3 Offset;                 // the ground's (the game shifts its world now and then)

    private void Draw()
    {
        if (!_wanted || _mesh == null || _mesh.vertexCount == 0 || _cam == null) return;
        if (_ink == null)
        {
            Shader plain = Shader.Find("Hidden/Internal-Colored");
            if (plain == null) return;
            _ink = new Material(plain) { hideFlags = HideFlags.HideAndDontSave };
            _ink.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            _ink.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _ink.SetInt("_Cull", (int)CullMode.Off);
            _ink.SetInt("_ZWrite", 0);
            _ink.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        }
        Color c = ColorUtility.TryParseHtmlString(Mod.WarningColour.Value, out Color own) ? own : new Color(1f, 0.25f, 0.19f);
        c.a = Mod.WarningOpacity.Value;
        _ink.color = c;
        _ink.SetPass(0);
        // (the ground's mesh is coarser than these heights: a few pixels towards the camera, which without perspective moves nothing on the picture)
        Graphics.DrawMeshNow(_mesh, Matrix4x4.Translate(Offset - _cam.transform.forward * (6f * _texel)));
    }

    internal void Forget()
    {
        _there = _wanted = false;
        _work = null;                        // (one that still runs ends on its own)
        _of = null; _unit = _newUnit = null; _newOf = null;
        Last = "none";
        if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
        if (_ink != null) UnityEngine.Object.Destroy(_ink);
        _mesh = null; _ink = null;
    }
}
