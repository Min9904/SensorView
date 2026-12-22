using System;
using System.Collections.Generic;
using SeaPower;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>Sensor View's map picture from a camera of its own: the ground, the camera and the textures. MapWindow and TacMap each have one.</summary>
internal sealed class Picture
{
    private const float Far = 1000000f / Game.MetresPerUnit;   // how far off the camera stands (no perspective, so only marks' sizes care)

    internal readonly SensorViewCameraView View;
    private readonly Land _land = new Land();
    private static readonly Land _wide = new Land(384);       // shared: rough ground 800 nm round, for what the fine one has not got yet
    private const float WideNm = 800f;
    internal const float FlattestTilt = 10f, TurnPerPixel = 0.5f, TiltPerPixel = 0.35f;
    private readonly string _name;
    private RenderTexture _rt;                                 // drawn with 4 samples a pixel; Shown is what the interface shows

    internal RenderTexture Shown { get; private set; }

    // what it looks at
    internal GeoPosition Centre;
    internal float Range = 1000f;                              // world units from bottom to top
    internal float Tilt = 90f;                                 // 90 = straight down
    internal float Yaw;                                        // from true north, clockwise

    internal Picture(string name)
    {
        _name = name;
        _sizeOf = SizeOf;
        View = new SensorViewCameraView { Terrain = false, Ground = _land.Ground, FlatContacts = true, Routes = false };
        View.AfterWorld = cam => Marks.Draw(this, cam);
        SensorViewApi.AddCameraView(View);
    }

    /// <summary>What Marks adds: the contacts' ellipses and the selected unit's course (not where the game's own map draws them).</summary>
    internal bool Ellipses = true, Courses = true;

    /// <summary>The mouse is turning the map now.</summary>
    internal bool Turning;

    // how strongly the dot in the middle shows: while the map is moved by hand, and for a moment after
    internal float Moved => Mathf.Clamp01(1f - (Time.unscaledTime - _movedAt - 0.4f) / 0.4f);
    private float _movedAt = -10f;
    private (GeoPosition centre, float range, float tilt, float yaw) _was;

    private void Watch()
    {
        // (a map that follows a unit moves by itself: that does not count, only with a mouse button down)
        bool held = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
        bool moved = Turning || Mathf.Abs(Tilt - _was.tilt) > 0.02f || Mathf.Abs(Mathf.DeltaAngle(Yaw, _was.yaw)) > 0.05f || Mathf.Abs(Range - _was.range) > Range * 0.001f
            || held && (Game.ToWorld(Centre) - Game.ToWorld(_was.centre)).magnitude > Range / Mathf.Max(1, Height) * 0.5f;
        if (moved && _was.range > 0f) _movedAt = Time.unscaledTime;
        _was = (Centre, Range, Tilt, Yaw);
    }

    internal bool Ready => _rt != null && View.Camera != null;
    internal int Width => _rt != null ? _rt.width : 0;
    internal int Height => _rt != null ? _rt.height : 0;
    internal string LandNote => _land.Last;

    /// <summary>Makes the textures fit; true when they are new (Shown is another one).</summary>
    internal bool Fit(int w, int h)
    {
        if (_rt != null && _rt.width == w && _rt.height == h && _rt.IsCreated()) return false;
        Release();
        _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = _name, antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
        _rt.Create();
        Shown = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = _name + " (shown)", hideFlags = HideFlags.HideAndDontSave };
        Shown.Create();
        return true;
    }

    internal void Release()
    {
        if (View.Camera != null) View.Camera.targetTexture = null;
        if (_rt != null) { _rt.Release(); UnityEngine.Object.Destroy(_rt); _rt = null; }
        if (Shown != null) { Shown.Release(); UnityEngine.Object.Destroy(Shown); Shown = null; }
    }

    internal void Forget() { _land.Forget(); _wide.Forget(); _length.Clear(); }

    internal void Draw()
    {
        if (_rt == null) return;
        if (View.Camera == null)
        {
            var go = new GameObject(_name + " camera") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            Camera c = go.AddComponent<Camera>();
            c.enabled = false;
            c.cullingMask = 0;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.allowHDR = false;
            c.allowMSAA = true;
            View.Camera = c;
        }
        View.Camera.targetTexture = _rt;
        View.Camera.backgroundColor = SensorViewGround.Background;
        Place();
        Watch();
        View.Beams = Mod.Beams.Value;
        View.Models = Mod.Models.Value;
        View.ModelMinPixels = Least * Scale;
        View.MiniatureOf = Mod.ModelScale.Value > 1.01f ? _sizeOf : null;
        View.EveryLabel = true;
        View.WholeLabels = Mod.WholeLabels.Value;
        View.Centre = Game.ToWorld(Centre);
        View.Span = Range / Mathf.Sin(Tilt * Mathf.Deg2Rad);
        // (the picture turned with the map: how far it reaches along the world's axes)
        float turn = (Game.North(Centre) + Yaw) * Mathf.Deg2Rad, wide = Range * Width / Height * 0.5f, high = View.Span * 0.5f, si = Mathf.Abs(Mathf.Sin(turn)), co = Mathf.Abs(Mathf.Cos(turn));
        _land.Want(Centre, Mathf.Max(co * wide + si * high, si * wide + co * high));
        _wide.Want(Centre, WideNm * Game.UnitsPerNm);
        _land.Ground.Under = _land.Covers ? null : _wide.Ground;
        RenderTexture was = RenderTexture.active;
        View.Render();
        Graphics.Blit(_rt, Shown);
        RenderTexture.active = was;
    }

    // ---- how large each model is ----

    private const float Least = 12f;     // pixels: a shorter model is nothing to see, its symbol stands there
    private static readonly Dictionary<ObjectBase, (float length, float until)> _length = new Dictionary<ObjectBase, (float, float)>();
    private readonly Func<ObjectBase, float> _sizeOf;

    /// <summary>With models larger than true size (user 2026-12-22: "make models 3x true scale instead", then "no make it true scale": 1 is the default): so
    /// many times their size at every zoom; pixels, 0 = the symbol.</summary>
    private float SizeOf(ObjectBase o)
    {
        float now = Time.unscaledTime;
        if (!_length.TryGetValue(o, out var l) || now > l.until)
        {
            if (_length.Count > 2000) _length.Clear();
            _length[o] = l = (SensorViewCameraView.LengthOf(o), now + 2f);
        }
        float size = l.length * Mod.ModelScale.Value * Height / Range;
        return size < Least * Scale ? 0f : size;
    }

    /// <summary>The camera, from what it looks at, the turn and the tilt.</summary>
    internal void Place()
    {
        Camera cam = View.Camera;
        if (cam == null) return;
        Vector3 c = Game.ToWorld(Centre);
        Quaternion r = Quaternion.Euler(Tilt, Game.North(Centre) + Yaw, 0f);
        cam.transform.SetPositionAndRotation(c - r * Vector3.forward * Far, r);
        View.SetOrthographic(Range, Far);
        float deep = Mathf.Max(400f, Range * 5f);
        cam.nearClipPlane = Mathf.Max(10f, Far - deep);
        cam.farClipPlane = Far + deep;
    }

    /// <summary>The place on the sea under a pixel (from the bottom left).</summary>
    internal Vector3 Sea(Vector2 px)
    {
        float wpp = Range / Mathf.Max(1, Height);
        Transform t = View.Camera.transform;
        Vector3 o = t.position + t.right * ((px.x - Width * 0.5f) * wpp) + t.up * ((px.y - Height * 0.5f) * wpp);
        return o + t.forward * (-o.y / t.forward.y);
    }

    /// <summary>Screen pixels in one unit of the interface.</summary>
    internal static float Scale => (Singleton<OptionsManager>.InstanceExists() ? Singleton<OptionsManager>.Instance.UIScale : 1f) * Screen.height / 1080f;
}
