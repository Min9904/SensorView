using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MapControl;
using Noesis;
using SeaPower;
using SeaPower.LiveMap;
using SeapowerUI;
using SeapowerUI.ViewModels;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// The Sensor View map in one of the game's tactical displays (user 2026-12-22: "replace the tacmap with that sv map on click"; since 2026-12-23 in any number of them, Windows.cs).
/// The game's map control stays where it is and stays in charge: dragging, zooming, orders, waypoint handles, rulers and drawings, formations, the layers and features of its
/// menu, its keys. Only what it looks like is swapped:
///  - its picture (RenderedLayer: the globe) gives way to ours, an Image under the control;
///  - its unit symbols are made invisible, not taken away: a click still lands on them. Its texts on units and waypoints are left out (MapLabelRegistry.ContentFilter), others - the
///    names of zones - stay. Sensor View draws both;
///  - its lines (waypoints, ellipses, ranges, drawings) get the game's night colours, made for a dark map; those Sensor View has in 3D - a weapon's seeker and its line to the target,
///    jamming - are left out of this map only (MapSourceSet.Filter);
///  - middle drag turns the control (its own Heading, which the game never uses) and tilts it: the tilt goes into the two places the control has its positions from (TiltPatch,
///    TiltViewportPatch), so its lines and handles lie on our tilted sea while texts and marks stay upright. All the way: level, and on to straight up from below; with Ctrl it takes
///    the pivot up into the air or down to the sea bed;
///  - what the game hangs on a unit's symbol (the square for the mouse, the note under it, damage) stands where our picture has the unit, at its height; the handles of
///    waypoints stand at the height the waypoint sends the unit to, and are dragged there. Courses and the attack being aimed are drawn a second time at their height (Marks,
///    Orders), over the game's own on the sea.
/// Zooming out ends where the Earth is no longer flat enough (MaxHalfNm).
/// </summary>
internal sealed partial class Skin
{
    private const float MaxHalfNm = 1200f, Closest = 20.5f;      // (the second: the control's own zoom levels; the game stops at 18, a fighter some 30 pixels long)

    internal static readonly List<Skin> All = new List<Skin>();

    internal static Skin Of(MapBase map) { foreach (Skin s in All) if (s._covered && ReferenceEquals(s._map, map)) return s; return null; }
    internal static Skin Of(ViewTransform t) { foreach (Skin s in All) if (s._covered && ReferenceEquals(s._transform, t)) return s; return null; }
    internal static Skin Of(MapCamera c) { foreach (Skin s in All) if (s._map != null && s.Map?.Background?.Camera == c) return s; return null; }
    internal static Skin Of(SceneMapViewModel m) { foreach (Skin s in All) if (ReferenceEquals(s.Map, m)) return s; return null; }

    /// <summary>The map it dresses (the game makes a new one for every mission).</summary>
    internal SceneMapViewModel Map;
    internal readonly Picture Pic;
    /// <summary>It is wanted (the game's own map: while the setting is on; a window of ours: always).</summary>
    internal bool Wanted;
    /// <summary>The map stays on the selected unit, until it is dragged away.</summary>
    internal bool Follow { get => _follow; set { _follow = value; _followed = _instead = null; } }
    private bool _follow;
    private ObjectBase _followed, _instead;      // the unit it is on; the one the game took by itself when that was gone

    /// <summary>The unit followed is gone (a missile that hit): the map stays where that was, until another one is selected; not on to whatever the game selects by itself, often far off.</summary>
    private bool Stays(ObjectBase now)
    {
        if (!(_followed is null) && !ReferenceEquals(now, _followed) && (_followed == null || _followed.IsDestroyed)) { _instead = now; _followed = null; }
        if (!(_instead is null) && ReferenceEquals(now, _instead)) return true;
        _instead = null;
        _followed = now;
        return false;
    }


    private MapBase _map;
    private Grid _root;
    private Canvas _back;                    // holds the picture: a canvas asks for no room, a picture would keep the window from shrinking again
    private Image _image;
    private FrameworkElement _globe, _needle, _needleTurn;
    private GizmoLayer _gizmos;
    private float _sweptAt;
    private int _sweptCount, _sweep;
    private readonly List<FrameworkElement> _gone = new List<FrameworkElement>();
    private MapScale _scale;
    private MapGraticule _graticule;
    private Brush _scaleText, _scaleLine;
    private float _minZoom, _maxZoom;
    private bool _covered;
    private float _tilt = 90f, _goal = 90f, _leant = 50f;      // now; where it is going; the last one that was not straight down

    // what the last picture was drawn for
    private int _drawnAt = -100;
    private readonly System.Diagnostics.Stopwatch _clock = new System.Diagnostics.Stopwatch();
    private float _took;                     // milliseconds a picture takes, for tests
    private (double lat, double lon, float range, float yaw, float tilt, float lift) _drawn;

    internal bool Covered => _covered;
    internal MapBase Control => _map;
    internal float Tilt => _tilt;

    internal Skin(SceneMapViewModel map, string name)
    {
        Map = map;
        Pic = new Picture(name);
        Pic.View.Detailed = o => o == Game.Selected || o == Pic.Hover;
        All.Add(this);
    }

    internal void Close()
    {
        Leave();
        Pic.Close();
        All.Remove(this);
    }

    internal void Update()
    {
        MapBase now = Wanted && Game.Ready && !Game.Main.RollingReplayActive ? Game.ViewOf(Map) : null;   // (a replay has marks of its own on the game's map)
        if (now != null && !now.IsLoaded) now = null;
        if (!ReferenceEquals(now, _map))
        {
            Leave();
            if (now != null) Enter(now);
        }
        if (!Game.Ready) Pic.Forget();
        if (_map == null) { Pic.View.Active = false; return; }
        if (_tilt != _goal && _hold == Hold.None) SetTilt(Mathf.MoveTowards(_tilt, _goal, Time.unscaledDeltaTime * 240f));
        Zoom();
        // (also while it is turned, or a fast one is out of the picture before the button is let go, user 2026-12-24)
        if (Follow && _hold != Hold.Pan && SensorViewApi.SafeFocus is ObjectBase o && !Stays(o))
        {
            GeoPosition g = Game.ToGeo(o.transform.position);
            Point p = _map.LocationToView(g);
            float dx = p.X - _map.ActualWidth * 0.5f, dy = p.Y - _map.ActualHeight * 0.5f - _shift;
            if (dx * dx + dy * dy > 0.0025f) { _map.ResetTransformCenter(); _map.Center = new Location(g); }
        }
    }

    // ---- the zoom ----

    private float _zoomGoal = float.NaN;   // where the wheel is taking it

    internal void ZoomBy(float levels)
    {
        if (_map == null) return;
        if (float.IsNaN(_zoomGoal)) _map.ResetTransformCenter();
        _zoomGoal = Mathf.Clamp((float.IsNaN(_zoomGoal) ? _map.ZoomLevel : _zoomGoal) + levels, _map.MinZoomLevel, _map.MaxZoomLevel);
    }

    /// <summary>Glides to where the wheel is taking it: quickly at first, then gently (the game's own way there is a tenth of a second for every notch, which looks like steps).</summary>
    private void Zoom()
    {
        if (float.IsNaN(_zoomGoal)) return;
        float was = _map.ZoomLevel, to = Mathf.Lerp(was, _zoomGoal, 1f - Mathf.Exp(-12f * Mathf.Min(Time.unscaledDeltaTime, 0.1f)));
        bool there = Mathf.Abs(_zoomGoal - to) < 0.003f;
        _map.ZoomLevel = there ? _zoomGoal : to;
        if (there || _map.ZoomLevel == was) _zoomGoal = float.NaN;   // (or it may go no further)
    }

    // ---- in and out ----

    private void Enter(MapBase map)
    {
        try
        {
            _root = VisualTreeHelper.GetParent(map) as Grid;
            if (_root == null) { _map = map; Mod.Log.LogWarning("The game's map is not where it was: no swap."); return; }
            _map = map;
            _transform = map.ViewTransform;
            _globe = Find<RenderedLayer>(map);
            _gizmos = Find<GizmoLayer>(map);
            _scale = Find<MapScale>(map);
            _graticule = Find<MapGraticule>(map);
            _image = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
            _back = new Canvas { IsHitTestVisible = false };
            _back.Children.Add(_image);
            _root.Children.Insert(0, _back);
            _needle = (FrameworkElement)Noesis.GUI.ParseXaml(Needle);
            _needleTurn = (FrameworkElement)_needle.FindName("Turn");
            ((Button)_needle.FindName("Reset")).Click += (s, e) => { _goal = 90f; LiftTo(0f); if (_map != null) _map.Heading = 0f; };
            _root.Children.Add(_needle);
            _root.ClipToBounds = true;
            _root.PreviewMouseDown += Down;
            _root.PreviewMouseMove += Move;
            _root.PreviewMouseUp += Up;
            _root.LostMouseCapture += Lost;
            _root.MouseLeave += Left;
            if (_scale != null) { _scaleText = _scale.Foreground; _scaleLine = _scale.Stroke; }
            _minZoom = map.MinZoomLevel;
            _maxZoom = map.MaxZoomLevel;
            map.MaxZoomLevel = Mathf.Max(_maxZoom, Closest);
            _drawnAt = -100;
            Pic.View.Active = true;
            Cover(true);
            // (the tilt is kept while the window is closed or the game's map shown: without this the waypoint handles stood where the flat map has them
            // until it was moved)
            Relay();
        }
        catch (Exception e) { Mod.LogOnce("map-swap", e); Leave(); }
    }

    private void Leave()
    {
        _zoomGoal = float.NaN;
        if (_map == null) return;
        try
        {
            foreach (Raised r in _lift.Values)
            {
                r.Up.X = r.X; r.Up.Y = r.Y;
            }
            Cover(false);
            _map.MinZoomLevel = _minZoom;
            _map.MaxZoomLevel = _maxZoom;
            _map.Heading = 0f;
            Relay();
            if (_root != null)
            {
                _root.PreviewMouseDown -= Down;
                _root.PreviewMouseMove -= Move;
                _root.PreviewMouseUp -= Up;
                _root.LostMouseCapture -= Lost;
                _root.MouseLeave -= Left;
                if (_back != null) _root.Children.Remove(_back);
                if (_needle != null) _root.Children.Remove(_needle);
            }
        }
        catch (Exception e) { Mod.LogOnce("map-back", e); }
        foreach (Canvas c in _areas) c.Opacity = 1f;
        foreach (MapPolyline w in _ways) w.Opacity = 1f;
        foreach (FrameworkElement c in _warnings) c.Opacity = 1f;
        foreach (var kv in _dark) kv.Key.Foreground = kv.Value;
        _dark.Clear();
        _warnings.Clear();
        _areas.Clear();
        _ways.Clear();
        Pic.Hover = null;
        _lift.Clear();
        _map = null; _transform = null; _root = null; _back = null; _image = null; _globe = null; _gizmos = null; _needle = null; _needleTurn = null; _scale = null; _graticule = null;
        _hold = Hold.None;
        _covered = false;
        Pic.View.Active = false;
        Pic.Release();
    }

    /// <summary>Our look on or off the control.</summary>
    private void Cover(bool on)
    {
        _covered = on;
        if (_globe != null) _globe.Opacity = on ? 0f : 1f;
        if (_graticule != null)
        {
            _graticule.Opacity = on ? 0f : 1f;   // (Sensor View's sea grid instead)
            try { _redrawGraticule?.Invoke(_graticule, new object[] { new ViewportChangedEventArgs() }); }   // (its lines take the opacity when they are laid anew)
            catch (Exception e) { Mod.LogOnce("graticule", e); }
        }
        if (_scale != null)
        {
            _scale.Foreground = on ? Brushes.White : _scaleText;
            _scale.Stroke = on ? Brushes.White : _scaleLine;
        }
        if (_image != null) _image.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        Sweep();
        NightColours(on);
        Sift(on);
        // (their lines are laid again only when something changes: now)
        try { Map?.Sources?.InvalidateAll(); }
        catch (Exception e) { Mod.LogOnce("map-lines", e); }
        MapCamera globe = Map?.Background?.Camera;
        if (globe != null && !on) globe.Rendering = true;
    }

    // ---- what the game's own lines and texts leave to Sensor View ----

    // (weapon lines, courses at a height and jamming are drawn by Marks and Sensor View. With everything shown there is nothing to be unsure of: no error ellipses, user 2026-12-23)
    private Func<MapRenderable, bool> _lines;
    private bool _sure, _noRoute;
    private bool Kept(MapRenderable s) => !(s is SeekerViewModel || s is WeaponContactViewModel || s is JamConeViewModel && Rows.Beams.Value || _sure && s is ErrorEllipseViewModel || _noRoute && s.GetType().Name == "PathSource");

    /// <summary>The game lays its lines anew only when something changes: when what is left out changes, now.</summary>
    private void SiftAgain()
    {
        bool sure = SensorViewApi.Info.ShowAllUnits, route = Pic.RouteRaised;
        if (sure == _sure && route == _noRoute) return;
        _sure = sure; _noRoute = route;
        try { Map?.Sources?.InvalidateAll(); }
        catch (Exception e) { Mod.LogOnce("map-lines", e); }
    }
    private static readonly Func<object, bool> _texts = c => !(c is MapUnitViewModel || c is MapFormationViewModel || c is MapSalvoLabelViewModel || c is WaypointViewModel);

    private void Sift(bool on)
    {
        MapSourceSet lines = Map?.Sources;
        _lines ??= Kept;
        MapLabelRegistry texts = Map?.LabelRegistry;
        // (a replay puts filters of its own there and takes them away afterwards)
        if (lines != null && (on ? lines.Filter == null : ReferenceEquals(lines.Filter, _lines))) lines.Filter = on ? _lines : null;
        if (texts != null && (on ? texts.ContentFilter == null : ReferenceEquals(texts.ContentFilter, _texts))) texts.ContentFilter = on ? _texts : null;
    }

    /// <summary>Every unit symbol the control holds now (the game makes them anew when a contact changes its formation or the window is opened).</summary>
    private void Sweep()
    {
        _sweptAt = Time.unscaledTime;
        if (_gizmos == null) return;
        _sweptCount = _gizmos.Children.Count;
        _sweep++;
        for (int i = 0; i < _gizmos.Children.Count; i++)
        {
            UIElement e = _gizmos.Children[i];
            // (where the free camera is: a black mark that shows on our dark ground only over a beam, user 2026-12-23: "it shouldn't show")
            if (e is FrameworkElement eye && eye.DataContext is FreeCameraViewModel)
            {
                if (!_warnings.Contains(eye)) _warnings.Add(eye);
                eye.Opacity = _covered ? 0f : 1f;
            }
            else if (e is MapPolyline flat && Aiming(flat)) { if (!_ways.Contains(flat)) _ways.Add(flat); }
            else if (UnitIconPatch.IconIn(e) is Canvas c)
            {
                UnitIconPatch.Set(c, _covered);
                if (c.DataContext is MapUnitViewModel m) Lifted(c, m);
            }
            else if (e is ContentControl handle && handle.Content is GeoHandleViewModel g) { if (g.ContextMenuOwner is WaypointViewModel w) { Lifted(handle, null, w); if (_covered) Legible(handle); } }
            else if (e is MapControl.MapPanel dip && dip.DataContext is WaypointViewModel at) Lifted(dip, null, at);
            else if (e is MapControl.MapPanel aim && Aiming(aim)) { if (aim.Children.Count > 0 && !(aim.Children[0] is TextBlock)) Lifted(aim, null, null, true); }
            else if (e is Canvas area && Aiming(area)) { if (!_areas.Contains(area)) _areas.Add(area); }
            else if (e is Canvas arcs && arcs.DataContext is RadarIlluminationWarning or JammingWarning)
            {
                // (radar warning and jamming: Marks draws them, as solids that show from every side)
                if (!_warnings.Contains(arcs)) _warnings.Add(arcs);
                arcs.Opacity = _covered ? 0f : 1f;
            }
        }
        // (what the game has thrown away since)
        _gone.Clear();
        foreach (var kv in _lift) if (kv.Value.Seen != _sweep) _gone.Add(kv.Key);
        foreach (FrameworkElement e in _gone) _lift.Remove(e);
        _ways.RemoveAll(c => !ReferenceEquals(VisualTreeHelper.GetParent(c), _gizmos));
        _warnings.RemoveAll(c => !ReferenceEquals(VisualTreeHelper.GetParent(c), _gizmos));
        _areas.RemoveAll(c => !ReferenceEquals(VisualTreeHelper.GetParent(c), _gizmos));
        if (_covered) Sift(true);
    }

    private readonly Dictionary<TextBlock, Brush> _dark = new Dictionary<TextBlock, Brush>();

    /// <summary>The game's black letters - P and A where a sonobuoy is to be dropped - in white on our dark sea (user 2026-12-23: "invert color of buoy points").</summary>
    private void Legible(DependencyObject e, int deep = 0)
    {
        if (e is TextBlock t && !_dark.ContainsKey(t) && t.Foreground is SolidColorBrush b && b.Color.R + b.Color.G + b.Color.B < 200)
        {
            if (_dark.Count > 200) _dark.Clear();
            _dark[t] = t.Foreground;
            t.Foreground = Brushes.White;
        }
        if (deep > 15) return;
        for (int i = 0, n = VisualTreeHelper.GetChildrenCount(e); i < n; i++) Legible(VisualTreeHelper.GetChild(e, i), deep + 1);
    }

    /// <summary>Part of the attack being aimed (the game's order state and its further torpedoes).</summary>
    private static bool Aiming(FrameworkElement e) => e.DataContext?.GetType().Name is "AttackingState" or "TorpedoSpreadPreview";

    /// <summary>The game's seeker areas on the sea: out of sight while ours is drawn at its height.</summary>
    private readonly List<Canvas> _areas = new List<Canvas>();
    /// <summary>And its flat line to the target, while ours is drawn along the weapon's way.</summary>
    private readonly List<MapPolyline> _ways = new List<MapPolyline>();

    /// <summary>The game's flat radar warning and jamming signs, and its mark for the free camera.</summary>
    private readonly List<FrameworkElement> _warnings = new List<FrameworkElement>();

    // ---- heights ----

    /// <summary>Something the game has at a unit's or a waypoint's place on the sea, moved to where our picture has it: up to its height on the tilted map, and
    /// on from the spot of the map's last tick.</summary>
    private sealed class Raised
    {
        internal MapUnitViewModel Unit;
        internal WaypointViewModel Way;
        internal bool Aim;                       // the attack's distance and time, and the ring at its end
        internal TranslateTransform Up;
        internal float X, Y;
        internal int Seen;
    }

    private readonly Dictionary<FrameworkElement, Raised> _lift = new Dictionary<FrameworkElement, Raised>();
    private readonly Dictionary<ObjectBase, Vector3> _places = new Dictionary<ObjectBase, Vector3>();

    private void Lifted(FrameworkElement e, MapUnitViewModel m, WaypointViewModel way = null, bool aim = false)
    {
        if (_lift.TryGetValue(e, out Raised had)) { had.Unit = m; had.Way = way; had.Seen = _sweep; return; }
        float shift = way != null || aim ? 0f : -11.25f;
        var r = new Raised { Unit = m, Way = way, Aim = aim, Seen = _sweep, X = shift, Y = shift, Up = new TranslateTransform() };
        r.Up.X = r.X; r.Up.Y = r.Y;
        e.RenderTransform = r.Up;   // (in place of the template's own shift by half a symbol, which is in X and Y)
        _lift[e] = r;
    }

    /// <summary>With every picture: each unit's things where the picture has the unit, each waypoint's as high as it is.</summary>
    private void Raise(float height)
    {
        _places.Clear();
        float px = _tilt > 89.5f ? 0f : Mathf.Cos(_tilt * Mathf.Deg2Rad) / Pic.Range * height, scale = Pic.Height / height;
        for (int i = 0; i < Pic.View.Count; i++) _places[Pic.View.ObjectAt(i)] = Pic.View.PlaceAt(i);
        Camera cam = Pic.View.Camera;
        float seen = Orders.AreaDrawn ? 0f : 1f;
        foreach (Canvas c in _areas) if (c.Opacity != seen) c.Opacity = seen;
        float line = Orders.WayDrawn ? 0f : 1f;
        foreach (MapPolyline w in _ways) if (w.Opacity != line) w.Opacity = line;
        foreach (Raised r in _lift.Values)
        {
            float x = r.X, y = r.Y;
            ObjectBase o = r.Unit?.Unit?.BaseObject;
            if (r.Way != null) { if (px > 0f) y -= Orders.HeightOf(r.Way) * px; }
            else if (r.Aim) y -= Orders.NoteHeight * px;
            else if (o != null && _places.TryGetValue(o, out Vector3 at))
            {
                Vector3 p = cam.WorldToScreenPoint(at);
                Point was = _map.LocationToView(new GeoPosition(r.Unit.Latitude, r.Unit.Longitude));
                float dx = p.x / scale - was.X, dy = (Pic.Height - p.y) / scale - was.Y;
                if (Mathf.Abs(dx) < 4000f && Mathf.Abs(dy) < 4000f) { x += dx; y += dy; }
            }
            if (Mathf.Abs(r.Up.X - x) > 0.2f) r.Up.X = x;
            if (Mathf.Abs(r.Up.Y - y) > 0.2f) r.Up.Y = y;
        }
    }

    // ---- the tilt in the control's positions ----

    /// <summary>What a length up and down the map shrinks to (1 = straight down; below 0 = from under the sea, where far is down). Never quite nothing: the control has to
    /// find its way back from a pixel to a place.</summary>
    internal float Squash
    {
        get
        {
            if (_tilt >= 89.9f) return 1f;
            float s = Mathf.Sin(_tilt * Mathf.Deg2Rad);
            return Mathf.Abs(s) < Thinnest ? s < 0f ? -Thinnest : Thinnest : s;
        }
    }
    private const float Thinnest = 0.02f;

    // ---- the pivot's height ----

    // What the map turns about need not lie on the sea (user 2026-12-23: "give me more pivot freedom, going down terrain even"). For the control, which knows only the sea, that is its
    // whole layout moved down the window by the height as it is seen (ShiftFor, from TiltPatch).
    private float _pivot, _shift, _unitsPerMetre;
    internal float Pivot => _pivot;

    /// <summary>How far down the window the sea under the pivot lies from the middle; kept as it was laid out.</summary>
    internal float ShiftFor(double scale) => _shift = _pivot == 0f || !(_unitsPerMetre > 0f) || _tilt >= 89.9f ? 0f : (float)(_pivot * Mathf.Cos(_tilt * Mathf.Deg2Rad) * scale / _unitsPerMetre);

    internal void LiftTo(float height)
    {
        height = Mathf.Clamp(height, -Mod.PivotDeepest.Value * Orders.Foot, Mod.PivotHighest.Value * Orders.Foot);
        if (height == _pivot) return;
        _pivot = height;
        if (_map != null) Relay();
    }

    /// <summary>The pivot up or down so far that the picture goes along with the mouse (seen from above, where height does not show: as if at 60 degrees).</summary>
    private void LiftBy(float pixels)
    {
        double scale = _map.ViewTransform.Scale;
        if (pixels == 0f || !(scale > 0.0)) return;
        LiftTo(_pivot + (float)(pixels * _unitsPerMetre / (scale * Mathf.Max(0.5f, Mathf.Cos(_tilt * Mathf.Deg2Rad)))));
    }

    internal static bool Ctrl => TestKey == "ctrl" || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

    /// <summary>The map dragged: over the sea only, never up or down (user 2026-12-23: "altitude moving should be ctrl mouse"). Near level, where a pixel up the window is miles of sea, at most
    /// four times as far as seen from above. With Ctrl: the height alone, the pivot going with the mouse.</summary>
    internal void Drag(float dx, float dy, bool height = false)
    {
        if (height) { LiftBy(-dy); return; }
        float flat = _tilt >= 89.9f ? 1f : Mathf.Clamp01(Mathf.Abs(Squash) / 0.25f);
        Point c = _map.LocationToView(_map.Center);
        Location to = _map.ViewToLocation(new Point(c.X - dx, c.Y - dy * flat));
        if (to != null) _map.Center = to;
    }

    private ViewTransform _transform;
    private static readonly MethodInfo _updateTransform = AccessTools.Method(typeof(MapBase), "UpdateTransform");

    /// <summary>Lays the control out again after the tilt changed.</summary>
    private void Relay()
    {
        try { _updateTransform?.Invoke(_map, new object[] { false, false }); }
        catch (Exception e) { Mod.LogOnce("relay", e); }
    }

    /// <summary>As far as it leans: a little past level, 95 degrees from straight down to either side (user 2026-12-23: "190 degree max, both sides like a book"; before, on to straight up from below).</summary>
    private static float Lowest => -Mod.PastLevel.Value;

    /// <summary>False when the game's map code no longer takes the tilt (a patch did not fit): straight down only.</summary>
    internal static bool CanTilt = true;

    private void SetTilt(float tilt)
    {
        if (!CanTilt) tilt = 90f;
        tilt = Mathf.Clamp(tilt, Lowest, 90f);
        if (Mathf.Abs(tilt - _tilt) < 0.01f) { _tilt = tilt; return; }
        _tilt = tilt;
        if (_map != null) Relay();
    }

    /// <summary>At once (a new window, the mouse).</summary>
    internal void TiltTo(float tilt)
    {
        SetTilt(tilt);
        _goal = _tilt;
        if (_tilt < 88f) _leant = _tilt;
    }

    /// <summary>Straight down, or leaning as it was last.</summary>
    internal void Lean(bool on) => _goal = on ? _leant : 90f;
    internal bool Leaning => _goal < 88f;

    private static readonly MethodInfo _redrawGraticule = AccessTools.Method(typeof(MapGraticule), "OnViewportChanged", new[] { typeof(ViewportChangedEventArgs) });

    // the map's colours follow its theme setting, which the menu saves: ours is put in its place, not written into it
    private static readonly FieldInfo _paletteOf = AccessTools.Field(typeof(SceneMapViewModel), "_palette"), _settingOf = AccessTools.Field(typeof(MapPalette), "<Setting>k__BackingField");
    private static readonly MapThemeSetting _night = new MapThemeSetting { Theme = ThemeMode.Dark };

    private void NightColours(bool on)
    {
        if (Map == null || _paletteOf?.GetValue(Map) is not MapPalette palette || _settingOf == null) return;
        _settingOf.SetValue(palette, on ? _night : Map.ThemeSetting);
    }

    // ---- the picture ----

    /// <summary>With the map's own camera (MapCamera.LateUpdate): after Sensor View has its contacts, when the control is where it will be shown.</summary>
    internal void Draw(MapCamera camera)
    {
        if (_map == null || _root == null) return;
        float width = _root.ActualWidth, height = _root.ActualHeight;
        double scale = _map.ViewTransform.Scale;
        if (width < 32f || height < 32f || !(scale > 0.0)) return;
        double halfMetres = height * 0.5 / scale;
        // no further out than the flat picture is good for (then there would be the game's globe to show: SV off)
        float least = ViewTransform.ScaleToZoomLevel(Math.Max(width, height) * 0.5 / (MaxHalfNm * 1852.0));
        if (Mathf.Abs(_map.MinZoomLevel - least) > 0.01f) _map.MinZoomLevel = least;
        if (_needle != null)
        {
            bool turned = _tilt < 89.5f || _pivot != 0f || Mathf.Abs(Mathf.DeltaAngle(0f, _map.Heading)) > 0.5f;
            _needle.Visibility = turned ? Visibility.Visible : Visibility.Hidden;
            if (turned && _needleTurn != null) _needleTurn.RenderTransform = new RotateTransform(_map.Heading);
        }
        if (Time.unscaledTime - _sweptAt > 0.5f || _gizmos != null && _gizmos.Children.Count != _sweptCount) Sweep();
        if (camera.Rendering) camera.Rendering = false;   // (nobody sees the globe)
        GeoPosition centre = _map.ViewToGeoPosition(new Point(_map.ActualWidth * 0.5f, _map.ActualHeight * 0.5f + _shift));
        Game.Lie(centre, out float unitsPerMetre, out float north);
        _unitsPerMetre = unitsPerMetre;
        bool fresh = Pic.Fit(Mathf.Clamp(Mathf.RoundToInt(width * Picture.Scale), 32, 3840), Mathf.Clamp(Mathf.RoundToInt(height * Picture.Scale), 32, 2160));
        if (fresh) _image.Source = new TextureSource(Pic.Shown);
        if (_image.Width != width || _image.Height != height) { _image.Width = width; _image.Height = height; }
        Pic.Centre = centre;
        Pic.Range = (float)(2.0 * halfMetres) * unitsPerMetre;
        Pic.Tilt = _tilt;
        Pic.Lift = _pivot;
        Pic.Yaw = Mathf.DeltaAngle(Game.North(centre), north) - _map.Heading;
        // moved: at once, the game's lines have moved too; else every few frames
        var now = (centre._latitude, centre._longitude, Pic.Range, Pic.Yaw, _tilt, _pivot);
        if (!fresh && now == _drawn && Time.frameCount - _drawnAt < Mathf.Clamp(Mathf.RoundToInt(Rows.EveryFrames.Value), 1, 10)) return;
        _drawn = now;
        _drawnAt = Time.frameCount;
        Pic.Turning = _hold == Hold.Turn || _hold == Hold.Lift;
        _clock.Restart();
        Pic.Draw();
        Raise(height);
        SiftAgain();
        _took = _took * 0.95f + (float)_clock.Elapsed.TotalMilliseconds * 0.05f;
        _image.InvalidateVisual();
    }

    // ---- the mouse: only what the game's control does not do ----

    private enum Hold { None, Turn, Pan, Lift }
    private Hold _hold;
    private MouseButton _with;
    private Point _from;

    private void Down(object sender, MouseButtonEventArgs e)
    {
        try
        {
            if (!_covered || _map == null || _hold != Hold.None) return;
            if (e.ChangedButton != MouseButton.Middle && Pic.Ready && OnMap(e.Source))
            {
                Vector2 px = Pixel(e.GetPosition(_root));
                if (e.ChangedButton == MouseButton.Right && !Game.Drawing && Picker.Target(Pic, px) is MapUnitViewModel m)
                {
                    // an order for or at the nearest unit, not the one whose symbol lies on top
                    Game.Mouse(Map, _map, e, m, _map.ViewToGeoPosition(e.GetPosition(_map)));
                    e.Handled = true;
                    return;
                }
                _click = e.ChangedButton == MouseButton.Left && !Game.Aiming;
                _clickAt = px;
            }
            if (Game.Aiming) return;
            // middle, or Alt + left: turn and tilt, with Ctrl the pivot up and down (Ctrl + left: DragPatch, so a click with Ctrl stays the game's); Shift + middle: move the map, also where a unit or a text is in the way of the game's own drag
            bool alt = TestKey == "alt" || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt), shift = TestKey == "shift" || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift),
                ctrl = Ctrl;
            if (e.ChangedButton == MouseButton.Middle) _hold = shift ? Hold.Pan : ctrl ? Hold.Lift : Hold.Turn;
            else if (e.ChangedButton == MouseButton.Left && alt) _hold = ctrl ? Hold.Lift : Hold.Turn;
            else return;
            _click = false;   // (Alt + left turns the map: no click, and no drag that ends the following)
            if (_hold != Hold.Pan) _map.ResetTransformCenter();   // (a zoom still running holds the map by the mouse: it is turned about the dot in the middle)
            _with = e.ChangedButton;
            _from = e.GetPosition(_root);
            _root.CaptureMouse();
            e.Handled = true;
        }
        catch (Exception x) { Mod.LogOnce("map-down", x); }
    }

    private void Move(object sender, MouseEventArgs e)
    {
        try
        {
            if (_map == null) return;
            Point p = e.GetPosition(_root);
            Vector2 px = Pixel(p);
            Pic.Hover = _covered && Pic.Ready ? Picker.Under(Pic, px) : null;
            if (_click && e.LeftButton != MouseButtonState.Pressed) _click = false;   // (let go where this map did not hear of it: the next move is no drag)
            // (dragged with the left button, which the game's control does itself: the map no longer follows)
            if (_click && Follow && !Ctrl && (px - _clickAt).sqrMagnitude > 36f * Picture.Scale * Picture.Scale) Follow = false;
            if (_hold == Hold.None && _covered && Pic.Ready && Game.Aiming && !Game.Drawing && OnMap(e.Source) && Picker.Target(Pic, px) is MapUnitViewModel m)
            {
                // (the preview for the unit a click would take)
                Game.Mouse(Map, _map, e, m, _map.ViewToGeoPosition(e.GetPosition(_map)));
                e.Handled = true;
                return;
            }
            if (_hold == Hold.None) return;
            float dx = p.X - _from.X, dy = p.Y - _from.Y;
            _from = p;
            e.Handled = true;
            if (_hold == Hold.Pan)
            {
                Follow = false;
                Drag(dx, dy);
                return;
            }
            if (_hold == Hold.Lift) { Drag(dx, dy, true); return; }   // (up is up: the pivot goes with the mouse)
            _map.Heading = Mathf.Repeat(_map.Heading - dx * Mod.TurnPerPixel.Value * Rows.MouseSpeed.Value / 100f, 360f);
            TiltTo(_tilt + (Rows.InvertTilt.Value ? -dy : dy) * Mod.TiltPerPixel.Value * Rows.MouseSpeed.Value / 100f);
        }
        catch (Exception x) { Mod.LogOnce("map-move", x); }
    }

    private void Left(object sender, MouseEventArgs e) => Pic.Hover = null;

    private bool _click;
    private Vector2 _clickAt;

    /// <summary>A point of the map in picture pixels from the bottom left.</summary>
    private Vector2 Pixel(Point p) => new Vector2(p.X * Picture.Scale, Pic.Height - p.Y * Picture.Scale);

    /// <summary>On the map itself: not its tool bar, a button, or the handle of a waypoint.</summary>
    private bool OnMap(object source)
    {
        for (DependencyObject d = source as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (ReferenceEquals(d, _map)) return true;
            if (d is ContentControl c && c.Content is GeoHandleViewModel || d is Button || d is Noesis.ToggleButton || d is MapDrawToolbarView) return false;
        }
        return false;
    }

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (_click && e.ChangedButton == MouseButton.Left)
        {
            _click = false;
            try
            {
                Vector2 px = Pixel(e.GetPosition(_root));
                if (_covered && Pic.Ready && !Game.Aiming && (px - _clickAt).sqrMagnitude < 25f * Picture.Scale * Picture.Scale) Picker.Click(Pic, px);
            }
            catch (Exception x) { Mod.LogOnce("map-click", x); }
        }
        if (_hold == Hold.None || e.ChangedButton != _with) return;
        _hold = Hold.None;
        _root?.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void Lost(object sender, MouseEventArgs e) { _hold = Hold.None; }

    internal static T Find<T>(DependencyObject from) where T : class
    {
        if (from == null) return null;
        int n = VisualTreeHelper.GetChildrenCount(from);
        for (int i = 0; i < n; i++)
        {
            DependencyObject c = VisualTreeHelper.GetChild(from, i);
            if (c is T hit) return hit;
            if (c is GizmoLayer) continue;   // (every unit and drawing: long, and nothing of it is looked for)
            T deeper = Find<T>(c);
            if (deeper != null) return deeper;
        }
        return null;
    }

    internal static T Above<T>(DependencyObject from) where T : class
    {
        for (DependencyObject p = from; p != null; p = VisualTreeHelper.GetParent(p)) if (p is T hit) return hit;
        return null;
    }

    private const string Needle = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
      HorizontalAlignment='Left' VerticalAlignment='Bottom' Margin='6,0,0,40' Visibility='Hidden'>
  <Button x:Name='Reset' Focusable='False' Width='30' Height='30' Padding='0' ToolTip='North up, straight down'>
    <Grid x:Name='Turn' Width='22' Height='22' RenderTransformOrigin='0.5,0.5'>
      <Path Data='M11,0 L16,12 L11,9 L6,12 Z' Fill='{DynamicResource Brush.Foreground.Highlight}'/>
      <TextBlock Text='N' FontSize='9' HorizontalAlignment='Center' VerticalAlignment='Bottom' Foreground='{DynamicResource Brush.Foreground.Highlight}'/>
    </Grid>
  </Button>
</Grid>";
}
