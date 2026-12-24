using System;
using System.Collections.Generic;
using SeaPower;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>Sensor View's picture for one map (Skin), from a camera of its own: the ground, the camera and the textures.</summary>
internal sealed class Picture
{
    private const float Far = 1000000f / Game.MetresPerUnit;   // how far off the camera stands (no perspective, so only marks' sizes care)

    internal readonly SensorViewCameraView View;
    private readonly Land _land = new Land(), _wide = new Land();   // (the second: rougher ground 800 nm round, for what the fine one has not got yet)
    private readonly HighGround _warning = new HighGround();
    private const float WideNm = 800f, WideTexels = 1536f;
    private readonly string _name;
    private RenderTexture _rt;                                 // drawn with 4 samples a pixel; Shown is what the interface shows

    internal RenderTexture Shown { get; private set; }

    // what it looks at
    internal GeoPosition Centre;
    internal float Range = 1000f;                              // world units from bottom to top
    internal float Tilt = 90f;                                 // 90 = straight down, 0 = level, below 0 = from under the sea, looking up
    internal float Lift;                                       // the pivot's height over the sea (world units; below 0 = under it)
    /// <summary>Seen from under the sea, or turning about a point under it.</summary>
    internal bool Under => Tilt < -0.2f || Lift < -30f * Orders.Foot;
    /// <summary>The selected unit's course was drawn at its heights: the game's flat one is not wanted.</summary>
    internal bool RouteRaised;
    internal float Yaw;                                        // from true north, clockwise

    internal Picture(string name)
    {
        _name = name;
        _sizeOf = SizeOf;
        // (the game's own map draws the bearing fans, Marks the lines to the sea: not a second one over each)
        View = new SensorViewCameraView { Terrain = false, Ground = _land.Ground, FlatContacts = true, Routes = false, BearingFans = false, DropLines = false, EveryLabel = true };
        View.AfterWorld = cam => Marks.Draw(this, cam);
        View.NameOf = NameOf;
        View.Head = Head;
        View.Hidden = Chart.Hidden;
        SensorViewApi.AddCameraView(View);
    }

    /// <summary>A label that speaks for several of a formation (their symbols lie over each other): the formation's name and how many, on the leader's; else the unit's own and how many more. On a
    /// whole label the formation's stands over the unit's own.</summary>
    private string NameOf(ObjectBase o)
    {
        bool whole = View.WholeLabels || o == Hover || o == Game.Selected;
        int n = View.StandsFor(o);
        string all = n > 1 ? Chart.FormationName(o) : null;
        if (all != null && o.IsFormationLeader && !whole) return $"{all} ({n})";
        return Chart.NameOf(o, whole) + (n > 1 && !(whole && all != null) ? $" +{n - 1}" : "");
    }

    private string Head(ObjectBase o)
    {
        int n = View.StandsFor(o);
        string own = Rows.ChartText.Value ? Chart.Head(o) : null, all = n > 1 ? Chart.FormationName(o) : null;
        if (all != null) all = $"{all} ({n})";
        return all == null ? own : own == null ? all : all + "\n" + own;
    }

    /// <summary>For good: its window is gone.</summary>
    internal void Close()
    {
        View.Active = false;
        SensorViewApi.RemoveCameraView(View);
        Forget();
        Release();
        if (View.Camera != null) UnityEngine.Object.Destroy(View.Camera.gameObject);
        View.Camera = null;
    }

    /// <summary>The unit under the mouse: brackets round it.</summary>
    internal ObjectBase Hover;

    /// <summary>The mouse is turning the map now.</summary>
    internal bool Turning;

    // how strongly the dot in the middle shows: while the map is moved by hand, and for a moment after
    internal float Moved => Mathf.Clamp01(1f - (Time.unscaledTime - _movedAt - 0.4f) / 0.4f);
    private float _movedAt = -10f;
    private (GeoPosition centre, float range, float tilt, float yaw, float lift) _was;

    private void Watch()
    {
        // (a map that follows a unit moves by itself: that does not count, only with a mouse button down)
        bool held = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
        bool moved = Turning || Mathf.Abs(Tilt - _was.tilt) > 0.02f || Mathf.Abs(Mathf.DeltaAngle(Yaw, _was.yaw)) > 0.05f || Mathf.Abs(Range - _was.range) > Range * 0.001f || Mathf.Abs(Lift - _was.lift) > 1e-4f
            || held && (Game.ToWorld(Centre) - Game.ToWorld(_was.centre)).magnitude > Range / Mathf.Max(1, Height) * 0.5f;
        if (moved && _was.range > 0f) _movedAt = Time.unscaledTime;
        _was = (Centre, Range, Tilt, Yaw, Lift);
    }

    internal bool Ready => _rt != null && View.Camera != null;
    internal int Width => _rt != null ? _rt.width : 0;
    internal int Height => _rt != null ? _rt.height : 0;
    internal string LandNote => _land.Last + " | wide: " + _wide.Last + " | warning: " + _warning.Last;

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

    internal void Forget() { _land.Ground.Over = null; _warning.Forget(); _land.Forget(); _wide.Forget(); _length.Clear(); }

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
        View.Layers = Rows.Layers();
        if (!Chart.LayerOn("CONTACT_ALL_INFO")) View.Layers &= ~SensorViewLayers.Labels;
        View.World = Rows.World.Value;
        View.WorldUnits = Rows.Models.Value && Rows.ModelScale.Value <= 1.01f;
        View.WorldBrightness = (int)Rows.WorldLight.Value;
        float size = Rows.SymbolSize.Value / 100f * Scale;
        View.SymbolPixels = 10f * size;                       // (half a symbol of the game's map: its brackets are 22.5 across)
        View.StrokePixels = 1.6f * Mathf.Max(0.8f, size);
        View.ModelMinPixels = Mod.ModelPixels.Value * Scale;
        View.MiniatureOf = Rows.ModelScale.Value > 1.01f ? _sizeOf : null;
        View.Buoys = Rows.Buoys.Value != BuoyLook.Off;
        View.BuoyLabels = Rows.Buoys.Value == BuoyLook.Labels;
        View.WholeLabels = Rows.WholeLabels.Value;
        View.LabelStyle = SensorViewLabelStyle.Labels + (int)Rows.LabelStyle.Value;
        View.LabelRows = 2 + (int)Rows.LabelRows.Value;
        View.LabelSpeed = (int)Rows.LabelSpeed.Value;
        View.SeekerCones = (int)Rows.Cones.Value;
        View.GuidanceLines = (int)Rows.Links.Value;
        View.WakeDotPixels = Rows.WakeDot.Value;
        View.GroupWeaponLabels = Rows.Munitions.Value;
        View.GroupWeaponsWithinNm = Rows.MunitionsWithin.Value;
        View.GroupWeaponsWithinPixels = Rows.MunitionsPixels.Value;
        View.TextSize = Mathf.RoundToInt(Rows.TextSize.Value);
        View.GroupOf = Rows.Merge.Value ? Chart.FormationOf : (Func<ObjectBase, object>)null;
        View.Foot = Rows.ChartText.Value ? _foot ??= o => Chart.Foot(this, o) : null;
        View.Centre = Game.ToWorld(Centre);
        // (level, the sea reaches to the horizon: no further than at 10 degrees)
        float sin = Mathf.Sin(Tilt * Mathf.Deg2Rad), cos = Mathf.Cos(Tilt * Mathf.Deg2Rad);
        View.Span = Range / Mathf.Max(Mathf.Abs(sin), 0.174f);
        if (Rows.Terrain.Value)
        {
            // (the picture turned with the map: how far it reaches along the world's axes)
            float turn = (Game.North(Centre) + Yaw) * Mathf.Deg2Rad, wide = Range * Width / Height * 0.5f, high = View.Span * 0.5f, si = Mathf.Abs(Mathf.Sin(turn)), co = Mathf.Abs(Mathf.Cos(turn));
            // (seen at an angle, the ground under or over the sea lies further off or nearer than the sea's own place in the picture: close in over deep water by several pictures)
            GeoPosition middle = Centre;
            float slack = 0f;
            if (Tilt < 89f && TerrainUtils.TryGetLCCHeightAt(Centre, out float ground) && Mathf.Abs(Lift - ground) > Range * 0.02f)
            {
                float off = (Lift - ground) * cos * sin / (sin * sin + 0.03f);   // (the tangent, but not without end when level)
                middle = Game.ToGeo(Game.ToWorld(Centre) + new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn)) * off);
                slack = Mathf.Abs(off);
            }
            _land.Want(middle, new Vector2(co * wide + si * high + slack, si * wide + co * high + slack), Range / Height);
            float far = WideNm * Game.UnitsPerNm;
            _wide.Want(Centre, new Vector2(far, far), 2f * far / WideTexels, wide: true);
            _land.Ground.Under = _land.Covers ? null : _wide.Ground;
            // (zoomed far out at once, the fine piece is a small square in the picture until the next is painted: rather all of it rough)
            View.Ground = !_land.Covers && View.World && _land.Share(new Vector2(co * wide + si * high, si * wide + co * high)) < 0.6f ? _wide.Ground : _land.Ground;
            try { _warning.Offset = _land.Ground.Offset; _warning.Want(_land, View.Camera, Range / Height); }
            catch (Exception e) { Mod.LogOnce("terrain-warning", e); }
        }
        RenderTexture was = RenderTexture.active;
        View.Render();
        Graphics.Blit(_rt, Shown);
        RenderTexture.active = was;
    }

    // ---- how large each model is ----

    private static readonly Dictionary<ObjectBase, (float length, float until)> _length = new Dictionary<ObjectBase, (float, float)>();
    private readonly Func<ObjectBase, float> _sizeOf;
    private Func<ObjectBase, string> _foot;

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
        float size = l.length * Rows.ModelScale.Value * Height / Range;
        return size < Mod.ModelPixels.Value * Scale ? 0f : size;
    }

    /// <summary>The camera, from what it looks at, the turn and the tilt.</summary>
    internal void Place()
    {
        Camera cam = View.Camera;
        if (cam == null) return;
        Vector3 c = Game.ToWorld(Centre) + Vector3.up * Lift;
        Quaternion r = Quaternion.Euler(Tilt, Game.North(Centre) + Yaw, 0f);
        // (nearly level the picture is far deeper than it is high: the camera stands clear of all of it, or the near half of the sea is behind it)
        float deep = Mathf.Max(400f, Range * 5f), stand = Mathf.Max(Far, deep + 10f);
        cam.transform.SetPositionAndRotation(c - r * Vector3.forward * stand, r);
        View.SetOrthographic(Range, stand);
        cam.nearClipPlane = Mathf.Max(10f, stand - deep);
        cam.farClipPlane = stand + deep;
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
