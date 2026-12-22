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
/// The Sensor View map in place of the game's own, in the game's own window (user 2026-12-22: "replace the tacmap with that sv map on click").
/// The game's map control stays where it is and stays in charge: dragging, zooming, orders, waypoint handles, rulers and drawings, formations,
/// the layers and features of its menu, its keys. Only what it looks like is swapped:
///  - its picture (RenderedLayer: the globe) gives way to ours, an Image under the control;
///  - its unit symbols and labels are made invisible, not taken away: a click still lands on them. Sensor View draws both;
///  - its lines (waypoints, ellipses, ranges, drawings) get the game's night colours, made for a dark map;
///  - middle drag turns the control (its own Heading, which the game never uses) and tilts it: the tilt goes into the two places the control has its
///    positions from (TiltPatch, TiltViewportPatch), so its lines and handles lie on our tilted sea while texts and marks stay upright;
///  - what the game hangs on a unit's symbol (the square for the mouse, the note under it, damage, warning arcs) stands where our picture has the unit,
///    at its height; the handles of waypoints stand at the height the waypoint sends the unit to, and are dragged there. Courses and the attack being
///    aimed are drawn a second time at their height (Marks, Orders), over the game's own on the sea.
/// Zooming out ends where the Earth is no longer flat enough (MaxHalfNm).
/// </summary>
internal static class TacMap
{
    private const float MaxHalfNm = 1200f;

    private static Picture _pic;
    private static MapBase _map;
    private static Grid _root;
    private static Canvas _back;             // holds the picture: a canvas asks for no room, a picture would keep the window from shrinking again
    private static Image _image;
    private static FrameworkElement _globe, _labels, _needle, _needleTurn;
    private static GizmoLayer _gizmos;
    private static float _sweptAt;
    private static int _sweptCount, _sweep;
    private static readonly List<FrameworkElement> _gone = new List<FrameworkElement>();
    private static MapScale _scale;
    private static MapGraticule _graticule;
    private static Brush _scaleText, _scaleLine;
    private static float _minZoom;
    private static bool _covered;
    private static MapBase _lifted;
    private static float _tilt = 90f;

    // what the last picture was drawn for
    private static int _drawnAt = -100;
    private static (double lat, double lon, float range, float yaw, float tilt) _drawn;

    internal static bool Covered => _covered;
    internal static bool Is(MapBase map) => _covered && _map != null && ReferenceEquals(map, _map);
    internal static Picture Pic => _pic;

    internal static void Init()
    {
        _pic = new Picture("Sensor View tactical map") { Ellipses = false };
        _pic.View.Detailed = o => o == MapWindow.Selected || o == _hover;
    }

    internal static void Update()
    {
        MapBase now = Mod.Replace.Value && Game.Ready && Game.Main.MapVisible ? Game.View : null;
        if (now != null && !now.IsLoaded) now = null;
        // (our two buttons reach over the scale bar in a small window: it stands above the tool bar, swapped or not)
        MapBase shown = Game.Ready ? Game.View : null;
        if (!ReferenceEquals(shown, _lifted) && (shown == null || shown.IsLoaded))
        {
            _lifted = shown;
            if (shown != null && Find<MapScale>(shown) is MapScale bar) bar.Margin = new Thickness(bar.Margin.Left, bar.Margin.Top, bar.Margin.Right, bar.Margin.Bottom + 28f);
        }
        if (!ReferenceEquals(now, _map))
        {
            Leave();
            if (now != null) Enter(now);
        }
        if (!Game.Ready) { _pic.Forget(); UnitIconPatch.Forget(); }
        if (_map == null) _pic.View.Active = false;
        ToolbarPatch.Sync();
    }

    // ---- in and out ----

    private static void Enter(MapBase map)
    {
        try
        {
            _root = VisualTreeHelper.GetParent(map) as Grid;
            if (_root == null) { _map = map; Mod.Log.LogWarning("The game's map is not where it was: no swap."); return; }
            _map = map;
            _transform = map.ViewTransform;
            _globe = Find<RenderedLayer>(map);
            _labels = Find<MapLabelLayer>(map);
            _gizmos = Find<GizmoLayer>(map);
            _scale = Find<MapScale>(map);
            _graticule = Find<MapGraticule>(map);
            _image = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
            _back = new Canvas { IsHitTestVisible = false };
            _back.Children.Add(_image);
            _root.Children.Insert(0, _back);
            _needle = (FrameworkElement)Noesis.GUI.ParseXaml(Needle);
            _needleTurn = (FrameworkElement)_needle.FindName("Turn");
            ((Button)_needle.FindName("Reset")).Click += (s, e) => { SetTilt(90f); if (_map != null) _map.Heading = 0f; };
            _root.Children.Add(_needle);
            _root.ClipToBounds = true;
            _root.PreviewMouseDown += Down;
            _root.PreviewMouseMove += Move;
            _root.PreviewMouseUp += Up;
            _root.LostMouseCapture += Lost;
            if (_scale != null) { _scaleText = _scale.Foreground; _scaleLine = _scale.Stroke; }
            _minZoom = map.MinZoomLevel;
            _drawnAt = -100;
            _pic.View.Active = true;
            Cover(true);
        }
        catch (Exception e) { Mod.LogOnce("map-swap", e); Leave(); }
    }

    private static void Leave()
    {
        if (_map == null) return;
        try
        {
            foreach (Raised r in _lift.Values)
            {
                r.Up.X = r.X; r.Up.Y = r.Y;
                if (r.Turn != null) { r.Turn.Angle = 0f; r.Flat.ScaleY = 1f; }
            }
            Cover(false);
            _map.MinZoomLevel = _minZoom;
            _map.Heading = 0f;
            Relay();
            if (_root != null)
            {
                _root.PreviewMouseDown -= Down;
                _root.PreviewMouseMove -= Move;
                _root.PreviewMouseUp -= Up;
                _root.LostMouseCapture -= Lost;
                if (_back != null) _root.Children.Remove(_back);
                if (_needle != null) _root.Children.Remove(_needle);
            }
        }
        catch (Exception e) { Mod.LogOnce("map-back", e); }
        foreach (Canvas c in _areas) c.Opacity = 1f;
        foreach (MapPolyline w in _ways) w.Opacity = 1f;
        _areas.Clear();
        _ways.Clear();
        _hover = null;
        _lift.Clear();
        _map = null; _transform = null; _root = null; _back = null; _image = null; _globe = null; _labels = null; _gizmos = null; _needle = null; _needleTurn = null; _scale = null; _graticule = null;
        _hold = Hold.None;
        _pic.View.Active = false;
        _pic.Release();
    }

    private static readonly PropertyInfo _sources = AccessTools.Property(typeof(MapViewModel), "Sources");

    /// <summary>Our look on or off the control.</summary>
    private static void Cover(bool on)
    {
        _covered = on;
        if (_globe != null) _globe.Opacity = on ? 0f : 1f;
        if (_labels != null) _labels.Opacity = on ? 0f : 1f;
        if (_graticule != null)
        {
            _graticule.Opacity = on ? 0f : 1f;   // (Sensor View's sea grid instead, by the same menu entry)
            try { _redrawGraticule?.Invoke(_graticule, new object[] { new ViewportChangedEventArgs() }); }   // (its lines take the opacity when they are laid anew)
            catch (Exception e) { Mod.LogOnce("graticule", e); }
        }
        if (_scale != null)
        {
            _scale.Foreground = on ? Brushes.White : _scaleText;
            _scale.Stroke = on ? Brushes.White : _scaleLine;
        }
        if (_image != null) _image.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        UnitIconPatch.Hide(on);
        Sweep();
        NightColours(on);
        // (their lines are laid again only when something changes: now)
        try { if (Game.Map?.DisplayMap != null) (_sources?.GetValue(Game.Map.DisplayMap) as MapSourceSet)?.InvalidateAll(); }
        catch (Exception e) { Mod.LogOnce("map-lines", e); }
        MapCamera globe = Game.Map?.Background?.Camera;
        if (globe != null && !on) globe.Rendering = true;
    }

    /// <summary>Every unit symbol the control holds now (the game makes them anew when a contact changes its formation or the window is opened).</summary>
    private static void Sweep()
    {
        _sweptAt = Time.unscaledTime;
        if (_gizmos == null) return;
        _sweptCount = _gizmos.Children.Count;
        _sweep++;
        for (int i = 0; i < _gizmos.Children.Count; i++)
        {
            UIElement e = _gizmos.Children[i];
            if (e is MapPolyline flat && Aiming(flat)) { if (!_ways.Contains(flat)) _ways.Add(flat); }
            else if (UnitIconPatch.IconIn(e) is Canvas c)
            {
                UnitIconPatch.Set(c, _covered);
                if (c.DataContext is MapUnitViewModel m) Lifted(c, m, false);
            }
            else if (e is ContentControl handle && handle.Content is GeoHandleViewModel g) { if (g.ContextMenuOwner is WaypointViewModel w) Lifted(handle, null, false, w); }
            else if (e is MapControl.MapPanel dip && dip.DataContext is WaypointViewModel at) Lifted(dip, null, false, at);
            else if (e is MapControl.MapPanel aim && Aiming(aim)) { if (aim.Children.Count > 0 && !(aim.Children[0] is TextBlock)) Lifted(aim, null, false, null, true); }
            else if (e is Canvas area && Aiming(area)) { if (!_areas.Contains(area)) _areas.Add(area); }
            else if (e is Canvas arcs)
            {
                if (arcs.DataContext is RadarIlluminationWarning r) Lifted(arcs, r.Unit, true);
                else if (arcs.DataContext is JammingWarning j) Lifted(arcs, j.Unit, true);
            }
        }
        // (what the game has thrown away since)
        _gone.Clear();
        foreach (var kv in _lift) if (kv.Value.Seen != _sweep) _gone.Add(kv.Key);
        foreach (FrameworkElement e in _gone) _lift.Remove(e);
        _ways.RemoveAll(c => !ReferenceEquals(VisualTreeHelper.GetParent(c), _gizmos));
        _areas.RemoveAll(c => !ReferenceEquals(VisualTreeHelper.GetParent(c), _gizmos));
    }

    /// <summary>Part of the attack being aimed (the game's order state and its further torpedoes).</summary>
    private static bool Aiming(FrameworkElement e) => e.DataContext?.GetType().Name is "AttackingState" or "TorpedoSpreadPreview";

    /// <summary>The game's seeker areas on the sea: out of sight while ours is drawn at its height.</summary>
    private static readonly List<Canvas> _areas = new List<Canvas>();
    /// <summary>And its flat line to the target, while ours is drawn along the weapon's way.</summary>
    private static readonly List<MapPolyline> _ways = new List<MapPolyline>();

    // ---- heights ----

    /// <summary>Something the game has at a unit's or a waypoint's place on the sea, moved to where our picture has it: up to its height on the tilted map, and
    /// on from the spot of the map's last tick. The warning arcs also turn with the map (the game gives them a true bearing and never turns its
    /// map).</summary>
    private sealed class Raised
    {
        internal MapUnitViewModel Unit;
        internal WaypointViewModel Way;
        internal bool Aim;                       // the attack's distance and time, and the ring at its end
        internal TranslateTransform Up;
        internal RotateTransform Turn;
        internal ScaleTransform Flat;
        internal float X, Y;
        internal int Seen;
    }

    private static readonly Dictionary<FrameworkElement, Raised> _lift = new Dictionary<FrameworkElement, Raised>();
    private static readonly Dictionary<ObjectBase, Vector3> _places = new Dictionary<ObjectBase, Vector3>();

    private static void Lifted(FrameworkElement e, MapUnitViewModel m, bool arcs, WaypointViewModel way = null, bool aim = false)
    {
        if (_lift.TryGetValue(e, out Raised had)) { had.Unit = m; had.Way = way; had.Seen = _sweep; return; }
        float shift = arcs || way != null || aim ? 0f : -11.25f;
        var r = new Raised { Unit = m, Way = way, Aim = aim, Seen = _sweep, X = shift, Y = shift, Up = new TranslateTransform() };
        r.Up.X = r.X; r.Up.Y = r.Y;
        if (arcs)
        {
            r.Turn = new RotateTransform();
            r.Flat = new ScaleTransform(1f, 1f);
            var g = new TransformGroup();
            g.Children.Add(r.Turn); g.Children.Add(r.Flat); g.Children.Add(r.Up);
            e.RenderTransform = g;
        }
        else e.RenderTransform = r.Up;   // (in place of the template's own shift by half a symbol, which is in X and Y)
        _lift[e] = r;
    }

    /// <summary>With every picture: each unit's things where the picture has the unit, each waypoint's as high as it is.</summary>
    private static void Raise(float height)
    {
        _places.Clear();
        float px = _tilt > 89.5f ? 0f : Mathf.Cos(_tilt * Mathf.Deg2Rad) / _pic.Range * height, flat = Mathf.Sin(_tilt * Mathf.Deg2Rad), turn = _map.Heading, scale = _pic.Height / height;
        for (int i = 0; i < _pic.View.Count; i++) _places[_pic.View.ObjectAt(i)] = _pic.View.PlaceAt(i);
        Camera cam = _pic.View.Camera;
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
                float dx = p.x / scale - was.X, dy = (_pic.Height - p.y) / scale - was.Y;
                if (Mathf.Abs(dx) < 4000f && Mathf.Abs(dy) < 4000f) { x += dx; y += dy; }
            }
            if (Mathf.Abs(r.Up.X - x) > 0.2f) r.Up.X = x;
            if (Mathf.Abs(r.Up.Y - y) > 0.2f) r.Up.Y = y;
            if (r.Turn == null) continue;
            if (Mathf.Abs(r.Turn.Angle - turn) > 0.2f) r.Turn.Angle = turn;
            if (Mathf.Abs(r.Flat.ScaleY - flat) > 0.005f) r.Flat.ScaleY = flat;
        }
    }

    // ---- the tilt in the control's positions ----

    /// <summary>What a length up and down the map shrinks to (1 = straight down), for this control only.</summary>
    internal static float SquashOf(MapBase map) => _covered && _tilt < 89.9f && ReferenceEquals(map, _map) ? Mathf.Sin(_tilt * Mathf.Deg2Rad) : 1f;
    internal static float SquashOf(ViewTransform t) => _covered && _tilt < 89.9f && _map != null && ReferenceEquals(t, _transform) ? Mathf.Sin(_tilt * Mathf.Deg2Rad) : 1f;

    private static ViewTransform _transform;
    private static readonly MethodInfo _updateTransform = AccessTools.Method(typeof(MapBase), "UpdateTransform");

    /// <summary>Lays the control out again after the tilt changed.</summary>
    private static void Relay()
    {
        try { _updateTransform?.Invoke(_map, new object[] { false, false }); }
        catch (Exception e) { Mod.LogOnce("relay", e); }
    }

    private static void SetTilt(float tilt)
    {
        tilt = Mathf.Clamp(tilt, Picture.FlattestTilt, 90f);
        if (Mathf.Abs(tilt - _tilt) < 0.01f) return;
        _tilt = tilt;
        Relay();
    }

    private static readonly MethodInfo _redrawGraticule = AccessTools.Method(typeof(MapGraticule), "OnViewportChanged", new[] { typeof(ViewportChangedEventArgs) });

    // the map's colours follow its theme setting, which the menu saves: ours is put in its place, not written into it
    private static readonly FieldInfo _paletteOf = AccessTools.Field(typeof(SceneMapViewModel), "_palette"), _settingOf = AccessTools.Field(typeof(MapPalette), "<Setting>k__BackingField");
    private static readonly MapThemeSetting _night = new MapThemeSetting { Theme = ThemeMode.Dark };

    private static void NightColours(bool on)
    {
        SceneMapViewModel m = Game.Map;
        if (m == null || _paletteOf?.GetValue(m) is not MapPalette palette || _settingOf == null) return;
        _settingOf.SetValue(palette, on ? _night : m.ThemeSetting);
    }

    // ---- the picture ----

    /// <summary>With the map's own camera (MapCamera.LateUpdate): after Sensor View has its contacts, when the control is where it will be shown.</summary>
    internal static void Draw(MapCamera camera)
    {
        if (_map == null || _root == null || camera != Game.Map?.Background?.Camera) return;
        float width = _root.ActualWidth, height = _root.ActualHeight;
        double scale = _map.ViewTransform.Scale;
        if (width < 32f || height < 32f || !(scale > 0.0)) return;
        double halfMetres = height * 0.5 / scale;
        // no further out than the flat picture is good for (then there would be the game's globe to show: SV off)
        float least = ViewTransform.ScaleToZoomLevel(Math.Max(width, height) * 0.5 / (MaxHalfNm * 1852.0));
        if (Mathf.Abs(_map.MinZoomLevel - least) > 0.01f) _map.MinZoomLevel = least;
        float tilt = _tilt;
        if (_needle != null)
        {
            bool turned = tilt < 89.5f || Mathf.Abs(Mathf.DeltaAngle(0f, _map.Heading)) > 0.5f;
            _needle.Visibility = turned ? Visibility.Visible : Visibility.Hidden;
            if (turned && _needleTurn != null) _needleTurn.RenderTransform = new RotateTransform(_map.Heading);
        }
        if (Time.unscaledTime - _sweptAt > 0.5f || _gizmos != null && _gizmos.Children.Count != _sweptCount) Sweep();
        if (camera.Rendering) camera.Rendering = false;   // (nobody sees the globe)
        GeoPosition centre = _map.ViewToGeoPosition(new Point(_map.ActualWidth * 0.5f, _map.ActualHeight * 0.5f));
        Game.Lie(centre, out float unitsPerMetre, out float north);
        bool fresh = _pic.Fit(Mathf.Clamp(Mathf.RoundToInt(width * Picture.Scale), 32, 3840), Mathf.Clamp(Mathf.RoundToInt(height * Picture.Scale), 32, 2160));
        if (fresh) _image.Source = new TextureSource(_pic.Shown);
        if (_image.Width != width || _image.Height != height) { _image.Width = width; _image.Height = height; }
        _pic.Centre = centre;
        _pic.Range = (float)(2.0 * halfMetres) * unitsPerMetre;
        _pic.Tilt = tilt;
        _pic.Yaw = Mathf.DeltaAngle(Game.North(centre), north) - _map.Heading;
        // moved: at once, the game's lines have moved too; else every few frames
        var now = (centre._latitude, centre._longitude, _pic.Range, _pic.Yaw, tilt);
        if (!fresh && now == _drawn && Time.frameCount - _drawnAt < Mathf.Clamp(Mathf.RoundToInt(Mod.EveryFrames.Value), 1, 10)) return;
        _drawn = now;
        _drawnAt = Time.frameCount;
        _pic.View.Grid = Game.Map.Features.Graticule.Enabled;
        _pic.Turning = _hold == Hold.Turn;
        _pic.Draw();
        Raise(height);
        _image.InvalidateVisual();
    }

    // ---- the mouse: only what the game's control does not do ----

    private enum Hold { None, Turn, Pan }
    private static Hold _hold;
    private static MouseButton _with;
    private static Point _from;

    private static void Down(object sender, MouseButtonEventArgs e)
    {
        try
        {
            if (!_covered || _map == null || _hold != Hold.None) return;
            if (e.ChangedButton != MouseButton.Middle && _pic.Ready && OnMap(e.Source))
            {
                Vector2 px = Pixel(e.GetPosition(_root));
                if (e.ChangedButton == MouseButton.Right && !Game.Drawing && Picker.Target(_pic, px) is MapUnitViewModel m)
                {
                    // an order for or at the nearest unit, not the one whose symbol lies on top
                    Game.Mouse(e, m, _map.ViewToGeoPosition(e.GetPosition(_map)));
                    e.Handled = true;
                    return;
                }
                _click = e.ChangedButton == MouseButton.Left && !Game.Aiming;
                _clickAt = px;
            }
            if (Game.Aiming) return;
            // middle, or Alt + left: turn and tilt; Shift + middle: move the map, also where a unit or a text is in the way of the game's own drag
            bool alt = TestKey == "alt" || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt), shift = TestKey == "shift" || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (e.ChangedButton == MouseButton.Middle) _hold = shift ? Hold.Pan : Hold.Turn;
            else if (e.ChangedButton == MouseButton.Left && alt) _hold = Hold.Turn;
            else return;
            if (_hold == Hold.Turn) _map.ResetTransformCenter();   // (a zoom still running holds the map by the mouse: it is turned about the dot in the middle)
            _with = e.ChangedButton;
            _from = e.GetPosition(_root);
            _root.CaptureMouse();
            e.Handled = true;
        }
        catch (Exception x) { Mod.LogOnce("map-down", x); }
    }

    private static ObjectBase _hover;        // under the mouse: it gets its whole label

    private static void Move(object sender, MouseEventArgs e)
    {
        try
        {
            if (_map == null) return;
            Point p = e.GetPosition(_root);
            _hover = _covered && _pic.Ready ? Picker.Under(_pic, Pixel(p)) : null;
            if (_hold == Hold.None && _covered && _pic.Ready && Game.Aiming && !Game.Drawing && OnMap(e.Source) && Picker.Target(_pic, Pixel(p)) is MapUnitViewModel m)
            {
                // (the preview for the unit a click would take)
                Game.Mouse(e, m, _map.ViewToGeoPosition(e.GetPosition(_map)));
                e.Handled = true;
                return;
            }
            if (_hold == Hold.None) return;
            float dx = p.X - _from.X, dy = p.Y - _from.Y;
            _from = p;
            e.Handled = true;
            if (_hold == Hold.Pan)
            {
                Point c = _map.LocationToView(_map.Center);
                _map.Center = _map.ViewToLocation(new Point(c.X - dx, c.Y - dy));
                return;
            }
            _map.Heading = Mathf.Repeat(_map.Heading - dx * Picture.TurnPerPixel, 360f);
            SetTilt(_tilt + dy * Picture.TiltPerPixel);
        }
        catch (Exception x) { Mod.LogOnce("map-move", x); }
    }

    private static bool _click;
    private static Vector2 _clickAt;

    /// <summary>A point of the map in picture pixels from the bottom left.</summary>
    private static Vector2 Pixel(Point p) => new Vector2(p.X * Picture.Scale, _pic.Height - p.Y * Picture.Scale);

    /// <summary>On the map itself: not its tool bar, a button, or the handle of a waypoint.</summary>
    private static bool OnMap(object source)
    {
        for (DependencyObject d = source as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (ReferenceEquals(d, _map)) return true;
            if (d is ContentControl c && c.Content is GeoHandleViewModel || d is Button || d is Noesis.ToggleButton || d is MapDrawToolbarView) return false;
        }
        return false;
    }

    private static void Up(object sender, MouseButtonEventArgs e)
    {
        if (_click && e.ChangedButton == MouseButton.Left)
        {
            _click = false;
            try
            {
                Vector2 px = Pixel(e.GetPosition(_root));
                if (_covered && _pic.Ready && !Game.Aiming && (px - _clickAt).sqrMagnitude < 25f * Picture.Scale * Picture.Scale) Picker.Click(_pic, px);
            }
            catch (Exception x) { Mod.LogOnce("map-click", x); }
        }
        if (_hold == Hold.None || e.ChangedButton != _with) return;
        _hold = Hold.None;
        _root?.ReleaseMouseCapture();
        e.Handled = true;
    }

    private static void Lost(object sender, MouseEventArgs e) => _hold = Hold.None;

    internal static T Find<T>(DependencyObject from) where T : class
    {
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

    // ---- for tests ----

    /// <summary>A key held down for the next mouse commands.</summary>
    internal static string TestKey;

    internal static void Centre(ObjectBase o) { if (_map != null && o != null) { GeoPosition g = Game.ToGeo(o.transform.position); _map.Center = new Location(g); } }

    internal static string Icons() => UnitIconPatch.Tell(_gizmos);

    internal static string Wheel(float x, float y, int delta)
    {
        if (_map == null) return "no swap";
        Point p = _root.PointToScreen(new Point(x * _root.ActualWidth, y * _root.ActualHeight));
        float was = _map.ZoomLevel;
        _root.View.MouseMove((int)p.X, (int)p.Y);
        _root.View.MouseWheel((int)p.X, (int)p.Y, delta);
        return $"zoom {was} -> {_map.TargetZoomLevel}";
    }

    internal static void Set(float heading, float tilt) { if (_map != null) _map.Heading = heading; SetTilt(tilt); }

    /// <summary>Where the game's control and our picture put the same units (pixels of the map from the top left).</summary>
    internal static string Compare()
    {
        MapBase v = _map;
        if (v == null || !_pic.Ready) return $"no swap: setting {Mod.Replace.Value}, view {Game.View != null}, loaded {Game.View?.IsLoaded}, covered {_covered}";
        string s = $"covered {_covered} heading {v.Heading} tilt {_tilt} zoom {v.ZoomLevel} control {v.ActualWidth:0}x{v.ActualHeight:0} in {_root.ActualWidth:0}x{_root.ActualHeight:0} picture {_pic.Width}x{_pic.Height} icons {UnitIconPatch.Count} globe {_globe != null} labels {_labels != null} globe drawn {Game.Map.Background.Camera.Rendering}; {_pic.LandNote}";
        float scale = Picture.Scale, worst = 0f;
        int n = 0;
        foreach (MapUnitViewModel m in Game.Map.MapKnownUnits.AllUnits)
        {
            ObjectBase o = m?.Unit?.BaseObject;
            if (o == null || o is WeaponBase) continue;
            Point p = v.LocationToView(new GeoPosition(m.Latitude, m.Longitude));
            float gx = p.X, gy = p.Y;
            if (gx < 0f || gy < 0f || gx > _root.ActualWidth || gy > _root.ActualHeight) continue;
            Vector3 at = Game.ToWorld(new GeoPosition(m.Latitude, m.Longitude));
            Vector3 q = _pic.View.Camera.WorldToScreenPoint(at);
            float ox = q.x / scale, oy = (_pic.Height - q.y) / scale, off = Mathf.Sqrt((gx - ox) * (gx - ox) + (gy - oy) * (gy - oy));
            worst = Mathf.Max(worst, off);
            if (n++ < 5) s += $"\n  {o.ClassNameShort}: game {gx:0.0},{gy:0.0}  ours {ox:0.0},{oy:0.0}";
        }
        return s + $"\n  {n} units, furthest apart {worst:0.00} px";
    }

    /// <summary>Real mouse input to the interface at a part of the map (0..1 from the top left), or on a unit's symbol as we draw it.</summary>
    internal static string TestMouse(float x, float y, MouseButton button, float toX = -1f, float toY = -1f)
    {
        if (_map == null || _root == null) return "no swap";
        Noesis.View v = _root.View;
        Point At(float fx, float fy) => _root.PointToScreen(new Point(fx * _root.ActualWidth, fy * _root.ActualHeight));
        Point p = At(x, y);
        string before = Game.State?.GetType().Name;
        GeoPosition c0 = _map.ViewToGeoPosition(new Point(_map.ActualWidth * 0.5f, _map.ActualHeight * 0.5f));
        v.MouseMove((int)p.X, (int)p.Y);
        v.MouseButtonDown((int)p.X, (int)p.Y, button);
        if (toX >= 0f) for (int k = 1; k <= 6; k++) { p = At(Mathf.Lerp(x, toX, k / 6f), Mathf.Lerp(y, toY, k / 6f)); v.MouseMove((int)p.X, (int)p.Y); }
        v.MouseButtonUp((int)p.X, (int)p.Y, button);
        GeoPosition c1 = _map.ViewToGeoPosition(new Point(_map.ActualWidth * 0.5f, _map.ActualHeight * 0.5f));
        ObjectBase sel = MapWindow.Selected;
        return $"{button} at {p.X:0},{p.Y:0}: {before} -> {Game.State?.GetType().Name}, selected {sel?.ClassNameShort}, order {sel?.CurrentOrder.Value?.OrderType}, menu {MainGameView.Instance.ContextMenuCanvas.ContextMenu.IsOpen}, waypoints {sel?.ExportWaypoints().Count}, heading {_map.Heading:0} tilt {_tilt:0}, map moved {(Game.ToWorld(c1) - Game.ToWorld(c0)).magnitude / Game.UnitsPerNm:0.0} nm";
    }

    /// <summary>The waypoint handles the sweep has, with how far each is moved up (pixels).</summary>
    internal static string Handles()
    {
        string s = "";
        foreach (Raised r in _lift.Values) if (r.Way != null) s += $" {-r.Up.Y:0.0}";
        return s;
    }

    internal static string TestHover(float x, float y)
    {
        if (_map == null || _root == null) return "no swap";
        Point p = _root.PointToScreen(new Point(x * _root.ActualWidth, y * _root.ActualHeight));
        _root.View.MouseMove((int)p.X, (int)p.Y);
        return $"mouse at {p.X:0},{p.Y:0}, state {Game.State?.GetType().Name}";
    }

    internal static string TestHover(string name)
    {
        if (_map == null) return "no swap";
        for (int i = 0; i < _pic.View.Count; i++)
            if (_pic.View.ObjectAt(i).ClassNameShort.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Vector3 p = _pic.View.Camera.WorldToScreenPoint(_pic.View.PlaceAt(i));
                if (p.x < 0f || p.y < 0f || p.x > _pic.Width || p.y > _pic.Height) continue;
                return $"{_pic.View.ObjectAt(i).ClassNameShort} at {p.x / _pic.Width:0.000},{1f - p.y / _pic.Height:0.000}: " + TestHover(p.x / _pic.Width, 1f - p.y / _pic.Height);
            }
        return "not in the picture";
    }

    internal static string TestOn(string name, MouseButton button)
    {
        if (_map == null) return "no swap";
        for (int i = 0; i < _pic.View.Count; i++)
            if (_pic.View.ObjectAt(i).ClassNameShort.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Vector3 p = _pic.View.Camera.WorldToScreenPoint(_pic.View.PlaceAt(i));
                if (p.x < 0f || p.y < 0f || p.x > _pic.Width || p.y > _pic.Height) continue;
                return _pic.View.ObjectAt(i).ClassNameShort + ": " + TestMouse(p.x / _pic.Width, 1f - p.y / _pic.Height, button);
            }
        return "not in the picture";
    }
}

/// <summary>The control's positions to pixels and back (elements, mouse, dragging): pressed together up and down about the point the map is held by.</summary>
[HarmonyPatch(typeof(ViewTransform), nameof(ViewTransform.SetTransform))]
internal static class TiltPatch
{
    private static readonly MethodInfo _toView = AccessTools.PropertySetter(typeof(ViewTransform), "MapToViewMatrix"), _toMap = AccessTools.PropertySetter(typeof(ViewTransform), "ViewToMapMatrix");

    private static void Postfix(ViewTransform __instance, Point viewCenter)
    {
        float s = TacMap.SquashOf(__instance);
        if (s > 0.9999f) return;
        try
        {
            Matrix m = __instance.MapToViewMatrix;
            m = new Matrix(m.M11, m.M12 * s, m.M21, m.M22 * s, m.OffsetX, viewCenter.Y + (m.OffsetY - viewCenter.Y) * s);
            _toView.Invoke(__instance, new object[] { m });
            m.Invert();
            _toMap.Invoke(__instance, new object[] { m });
        }
        catch (Exception e) { Mod.LogOnce("tilt", e); }
    }
}

/// <summary>The same for the lines and areas, which the game works out on its own (MapViewport).</summary>
[HarmonyPatch(typeof(MapViewport), nameof(MapViewport.From))]
internal static class TiltViewportPatch
{
    private static void Postfix(MapBase map, ref MapViewport __result)
    {
        double s = TacMap.SquashOf(map);
        if (s > 0.9999) return;
        __result.MapToView.c0.y *= s;
        __result.MapToView.c1.y *= s;
        __result.ViewToMap.c1 /= s;
    }
}

/// <summary>A bearing's angle on the tilted map (arrow heads, course lines the game turns).</summary>
[HarmonyPatch(typeof(MapControl.MapPanel), nameof(MapControl.MapPanel.ScreenAngle))]
internal static class TiltAnglePatch
{
    private static void Postfix(MapBase map, ref double __result)
    {
        double s = TacMap.SquashOf(map);
        if (s > 0.9999) return;
        double a = __result * Math.PI / 180.0;
        __result = Math.Atan2(Math.Sin(a), Math.Cos(a) * s) * 180.0 / Math.PI;
    }
}

/// <summary>The wheel zooms about the middle of the Sensor View map, where its dot is, not about the mouse (user 2026-12-22). The game's own chart: as before.</summary>
[HarmonyPatch(typeof(MapBase), nameof(MapBase.ZoomMap))]
internal static class ZoomPatch
{
    private static void Prefix(MapBase __instance, ref Point center)
    {
        if (TacMap.Is(__instance)) center = new Point(__instance.ActualWidth * 0.5f, __instance.ActualHeight * 0.5f);
    }
}

/// <summary>
/// The game's flat lines of weapons in flight - the seeker's sector and the line to the target, both on the sea and moving with its ticks - are not drawn on the
/// Sensor View map (user 2026-12-22: "drop the sensor range thing too, SV already draws them", "the line is also intermittent"): Sensor View has its own at
/// the weapon's height.
/// </summary>
[HarmonyPatch(typeof(SeekerViewModel), "Render")]
internal static class FlatSeekerPatch
{
    private static bool Prefix(MapRenderContext ctx)
    {
        if (!TacMap.Covered) return true;
        ctx.Pie(128).Visible(false);
        return false;
    }
}

[HarmonyPatch(typeof(WeaponContactViewModel), "Render")]
internal static class FlatWeaponLinePatch
{
    private static bool Prefix(MapRenderContext ctx)
    {
        if (!TacMap.Covered) return true;
        ctx.Polyline(128).Visible(false);
        ctx.Polyline(128).Visible(false);
        return false;
    }
}

[HarmonyPatch(typeof(MapCamera), "LateUpdate")]
internal static class MapDrawPatch
{
    private static void Postfix(MapCamera __instance)
    {
        try { TacMap.Draw(__instance); }
        catch (Exception e) { Mod.LogOnce("map-draw", e); }
    }
}

/// <summary>
/// The game's unit symbols, as its map makes them (each has a MapSelectionBehaviour on its canvas "UnitIcon"): symbol, side mark, brackets and
/// speed line can be made invisible. The canvas itself stays, with its transparent square for the mouse, the damage dot, the note under the
/// mouse, the waypoints and everything else that hangs on it.
/// </summary>
[HarmonyPatch(typeof(MapSelectionBehaviour), "OnLoaded")]
internal static class UnitIconPatch
{
    private static readonly List<WeakReference<Canvas>> _all = new List<WeakReference<Canvas>>();
    private static bool _hidden;

    internal static int Count => _all.Count;

    private static void Postfix(MapSelectionBehaviour __instance)
    {
        try
        {
            if (!(__instance.AssociatedObject is Canvas c) || c.Name != "UnitIcon" || !(c.DataContext is MapUnitViewModel)) return;
            _all.RemoveAll(w => !w.TryGetTarget(out Canvas t) || ReferenceEquals(t, c));
            _all.Add(new WeakReference<Canvas>(c));
            if (_hidden) Set(c, true);
        }
        catch (Exception e) { Mod.LogOnce("unit-icon", e); }
    }

    internal static void Hide(bool on)
    {
        _hidden = on;
        for (int i = _all.Count - 1; i >= 0; i--)
        {
            if (!_all[i].TryGetTarget(out Canvas c)) { _all.RemoveAt(i); continue; }
            try { Set(c, on); }
            catch (Exception e) { Mod.LogOnce("unit-icon-hide", e); }
        }
    }

    internal static void Forget() { if (_all.Count > 0 && !_hidden) _all.Clear(); }

    /// <summary>The symbol's canvas in a unit's panel: the panel has two, the speed line's and the symbol's.</summary>
    internal static Canvas IconIn(UIElement e)
    {
        if (!(e is Panel p)) return null;
        for (int i = 0; i < p.Children.Count && i < 4; i++) if (p.Children[i] is Canvas c && c.Name == "UnitIcon") return c;
        return null;
    }

    internal static string Tell(GizmoLayer layer)
    {
        int found = 0, seen = 0;
        string first = "";
        for (int i = 0; layer != null && i < layer.Children.Count; i++)
        {
            Canvas c = IconIn(layer.Children[i]);
            if (c == null) { if (seen < 6) first += $" [{layer.Children[i].GetType().Name} {(layer.Children[i] as Panel)?.Children.Count} {(layer.Children[i] as FrameworkElement)?.DataContext?.GetType().Name}]"; seen++; continue; }
            if (found++ > 0) continue;
            for (int k = 0; k < c.Children.Count && k < 7; k++) first += $" {k}:{c.Children[k].GetType().Name}={c.Children[k].Opacity}";
        }
        int under = 0, loaded = 0;
        foreach (var w in _all)
            if (w.TryGetTarget(out Canvas t))
            {
                if (t.IsLoaded) loaded++;
                for (DependencyObject p = t; p != null; p = VisualTreeHelper.GetParent(p)) if (ReferenceEquals(p, layer)) { under++; break; }
            }
        return $"layer children {layer?.Children.Count}, icons in it {found}, others {seen};{first}; known {_all.Count}, loaded {loaded}, of this map {under}, hidden {_hidden}";
    }

    internal static void Set(Canvas c, bool hide)
    {
        float o = hide ? 0f : 1f;
        int contents = 0;
        for (int i = 0; i < c.Children.Count && i < 5; i++)
        {
            UIElement child = c.Children[i];
            if (child is ContentControl && contents < 2) { contents++; child.Opacity = o; }   // the symbol, the friendly-side mark
            else if (child is Path) child.Opacity = o;                                        // the selection brackets
        }
        // the speed line is the canvas before it
        if (VisualTreeHelper.GetParent(c) is Panel panel && panel.Children.Count > 0 && panel.Children[0] is Canvas speed && !ReferenceEquals(speed, c)) speed.Opacity = o;
    }
}

/// <summary>Two buttons at the end of the map's own tool bar: SV (this map in place of the game's) and 3D (the map in a window of its own).</summary>
[HarmonyPatch(typeof(MapDrawToolbarView), MethodType.Constructor)]
internal static class ToolbarPatch
{
    private static readonly List<Noesis.ToggleButton> _sv = new List<Noesis.ToggleButton>();
    private static bool? _shown;

    private static void Postfix(MapDrawToolbarView __instance)
    {
        try
        {
            if (!(__instance.Content is ToolBar bar)) return;
            var sv = new Noesis.ToggleButton
            {
                Content = "SV", Width = 34f, Height = 30f, Focusable = false, IsChecked = Mod.Replace.Value, ToolTip = "Sensor View map here in place of the chart (middle drag: turn and tilt)",
            };
            sv.Checked += (s, e) => Mod.Replace.Value = true;
            sv.Unchecked += (s, e) => Mod.Replace.Value = false;
            var map = new Button { Content = "3D", Width = 34f, Height = 30f, Focusable = false, ToolTip = "Sensor View map in a window of its own" };
            map.Click += (s, e) => MapWindow.Toggle();
            bar.Items.Add(sv);
            bar.Items.Add(map);
            // (the game draws this bar at three quarters of the room it takes: with two buttons more it would push the map wider than its window)
            bar.SizeChanged += (s, e) =>
            {
                float spare = -Mathf.Floor(bar.ActualWidth * 0.25f);
                if (Mathf.Abs(bar.Margin.Right - spare) > 1f) bar.Margin = new Thickness(bar.Margin.Left, bar.Margin.Top, spare, bar.Margin.Bottom);
            };
            _sv.Add(sv);
            if (_sv.Count > 8) _sv.RemoveAt(0);
        }
        catch (Exception e) { Mod.LogOnce("toolbar", e); }
    }

    /// <summary>The buttons follow the setting, whoever changed it.</summary>
    internal static void Sync()
    {
        if (_shown == Mod.Replace.Value) return;
        _shown = Mod.Replace.Value;
        foreach (Noesis.ToggleButton b in _sv)
        {
            try { b.IsChecked = Mod.Replace.Value; }
            catch { }
        }
    }
}
