using System;
using MapControl;
using Noesis;
using SeaPower;
using SeaPower.LiveMap;
using SeapowerUI;
using SeapowerUI.ViewModels;
using SensorView;
using UnityEngine;
using Color = UnityEngine.Color;

namespace SensorViewMap;

/// <summary>
/// The 3D map in one of the game's own windows (WindowHost + FreeContent, so its frame, dragging, closing and place in the interface are
/// the game's). The picture is Sensor View's, from a camera of ours; the mouse:
///  left click select, left drag move, middle drag turn and tilt, wheel zoom at the mouse; right click = the game's order for what is there
///  (Game.Mouse), as on its own map.
/// </summary>
internal static class MapWindow
{

    private const float Nearest = 0.15f;   // nm from bottom to top: a fighter is some 50 pixels long

    private static Picture _pic;
    private static FreeContent _content;
    private static FrameworkElement _root;
    private static Border _surface;
    private static Image _picture;
    private static TextBlock _readout, _range;
    private static FrameworkElement _needle;
    private static SeapowerUI.Window _frame;
    private static bool _loaded, _framed;
    private static int _drawnAt = -100;
    private static bool _dirty;
    private static float _savedAt;

    // what the camera looks at
    private static GeoPosition _centre;
    private static bool _placed;
    private static float _yaw;               // from true north, degrees

    // the mouse
    private enum Hold { None, Left, Turn }
    private static Hold _hold;
    private static bool _moved;
    private static Point _from;
    private static Vector3 _grab;
    private static ObjectBase _hover;
    private static string _cursor;

    internal static bool IsOpen => _root != null;
    internal static SensorViewCameraView View => _pic.View;
    internal static float RangeUnits => Mathf.Clamp(Mod.RangeNm.Value, Nearest, 2400f) * Game.UnitsPerNm;
    internal static float Tilt => Mathf.Clamp(Mod.Tilt.Value, Picture.FlattestTilt, 90f);
    internal static ObjectBase Hover => _hover;

    internal static void Init()
    {
        _pic = new Picture("Sensor View map");
        _pic.View.Detailed = o => o == _hover || o == Selected;
        _pic.View.OnCollected = Draw;
    }

    internal static ObjectBase Selected => SensorViewApi.Info?.Selected;

    internal static void Toggle() { if (IsOpen) Close(); else Open(); }

    internal static void Open()
    {
        if (IsOpen || !Game.Ready) return;
        try
        {
            _root = (FrameworkElement)Noesis.GUI.ParseXaml(Layout);
            _surface = (Border)_root.FindName("Surface");
            _picture = (Image)_root.FindName("Picture");
            _readout = (TextBlock)_root.FindName("Readout");
            _range = (TextBlock)_root.FindName("Range");
            _needle = (FrameworkElement)_root.FindName("Needle");
            Switch("Follow", Mod.Follow.Value, on => Mod.Follow.Value = on);
            Switch("Beams", Mod.Beams.Value, on => Mod.Beams.Value = on);
            Switch("Models", Mod.Models.Value, on => Mod.Models.Value = on);
            Switch("Labels", Mod.WholeLabels.Value, on => Mod.WholeLabels.Value = on);
            Press("North", () => { _yaw = 0f; _dirty = true; });
            Press("Flat", () => { Mod.Tilt.Value = Tilt > 88f ? 55f : 90f; _dirty = true; });
            _surface.MouseDown += Down;
            _surface.MouseMove += Move;
            _surface.MouseUp += Up;
            _surface.MouseWheel += Wheel;
            _surface.MouseLeave += (s, e) => { if (_hold == Hold.None) { _hover = null; _readout.Text = ""; } };
            _surface.LostMouseCapture += (s, e) => _hold = Hold.None;
            _content = new FreeContent("", null, "Sensor View map") { Content = _root };
            _loaded = _framed = false;
            _hold = Hold.None;
            _hover = null;
            _cursor = null;
            WindowHostCommands.OpenWindowCommand.Execute(_content, MainGameView.Instance);
        }
        catch (Exception e) { Mod.LogOnce("open", e); Drop(); }
    }

    internal static void Close()
    {
        if (_content != null && MainGameView.Instance != null)
        {
            try { WindowHostCommands.CloseWindowCommand.Execute(_content, MainGameView.Instance); }
            catch (Exception e) { Mod.LogOnce("close", e); }
        }
        Drop();
    }

    private static void Drop()
    {
        if (_pic != null) _pic.View.Active = false;
        _root = null; _surface = null; _picture = null; _readout = null; _range = null; _needle = null; _content = null; _frame = null;
        _hover = null;
        _hold = Hold.None;
        _pic?.Release();
    }

    private static void Switch(string name, bool now, Action<bool> set)
    {
        var b = (Noesis.ToggleButton)_root.FindName(name);
        b.IsChecked = now;
        b.Checked += (s, e) => { set(true); _dirty = true; };
        b.Unchecked += (s, e) => { set(false); _dirty = true; };
    }

    private static void Press(string name, Action act) => ((Button)_root.FindName(name)).Click += (s, e) => act();

    internal static void Update()
    {
        if (!Game.Ready)
        {
            if (IsOpen) Drop();
            _pic.Forget();
            _placed = false;
            return;
        }
        if (!IsOpen) return;
        if (_root.IsLoaded) _loaded = true;
        else if (_loaded) { Drop(); return; }   // closed with its X
        if (!_framed) Frame();
        else Remember();
        _pic.View.Active = _loaded;
    }

    /// <summary>The game's window round our content: its size and place are its content's business, so set once.</summary>
    private static void Frame()
    {
        for (DependencyObject p = VisualTreeHelper.GetParent(_root); p != null; p = VisualTreeHelper.GetParent(p))
        {
            if (!(p is SeapowerUI.Window w)) continue;
            _frame = w;
            w.MinWidth = 360f; w.MinHeight = 260f;
            w.MaxWidth = 4000f; w.MaxHeight = 3000f;
            w.Width = Mathf.Clamp(Mod.Width.Value, 360f, 4000f);
            w.Height = Mathf.Clamp(Mod.Height.Value, 260f, 3000f);
            w.CanResize = true;
            w.X = Mathf.Max(0f, Mod.X.Value);
            w.Y = Mathf.Max(0f, Mod.Y.Value);
            _framed = true;
            return;
        }
    }

    private static void Remember()
    {
        if (_frame == null || Time.unscaledTime - _savedAt < 2f) return;
        _savedAt = Time.unscaledTime;
        Keep(Mod.Width, _frame.ActualWidth); Keep(Mod.Height, _frame.ActualHeight);
        Keep(Mod.X, _frame.X); Keep(Mod.Y, _frame.Y);
    }

    private static void Keep(BepInEx.Configuration.ConfigEntry<float> e, float v)
    {
        if (!float.IsNaN(v) && Mathf.Abs(e.Value - v) > 0.5f) e.Value = Mathf.Round(v);
    }

    // ---- the picture ----

    private static float Scale => Picture.Scale;

    private static void Draw()
    {
        if (!IsOpen || _surface == null || !_surface.IsVisible) return;
        int w = Mathf.Clamp(Mathf.RoundToInt(_surface.ActualWidth * Scale), 0, 3840), h = Mathf.Clamp(Mathf.RoundToInt(_surface.ActualHeight * Scale), 0, 2160);
        if (w < 32 || h < 32) return;
        if (_pic.Fit(w, h))
        {
            _picture.Source = new TextureSource(_pic.Shown);
            _dirty = true;
        }
        if (!_placed || Mod.Follow.Value && _hold != Hold.Left)
        {
            ObjectBase o = SensorViewApi.SafeFocus;
            if (o != null) { _centre = Game.ToGeo(o.transform.position); _placed = true; }
            else if (!_placed) return;
        }
        if (!_dirty && Time.frameCount - _drawnAt < Mathf.Clamp(Mathf.RoundToInt(Mod.EveryFrames.Value), 1, 10)) return;
        _dirty = false;
        _drawnAt = Time.frameCount;
        Aim();
        _pic.Turning = _hold == Hold.Turn;
        _pic.Draw();
        _picture.InvalidateVisual();
        string hint = Game.Drawing ? "Left click: place" : Game.Aiming ? "Right click: target   Middle click: cancel" : "";
        _range.Text = hint.Length > 0 ? hint : $"{Mod.RangeNm.Value * w / h:0.#} nm across";
        _needle.RenderTransform = new RotateTransform(-_yaw);
    }

    private static void Aim()
    {
        _pic.Centre = _centre;
        _pic.Range = RangeUnits;
        _pic.Tilt = Tilt;
        _pic.Yaw = _yaw;
    }

    private static void Place() { Aim(); _pic.Place(); }

    // ---- the mouse ----

    /// <summary>A point of the surface in picture pixels from the bottom left.</summary>
    private static Vector2 Pixel(Point p) => new Vector2(p.X / Mathf.Max(1f, _surface.ActualWidth) * _pic.Width, (1f - p.Y / Mathf.Max(1f, _surface.ActualHeight)) * _pic.Height);

    /// <summary>The place on the sea under a point.</summary>
    private static Vector3 Sea(Point p) => _pic.Sea(Pixel(p));

    private static bool CanPoint => _pic.Ready && _placed;

    private static void Down(object sender, MouseButtonEventArgs e)
    {
        try
        {
            e.Handled = true;
            if (!CanPoint) return;
            Point p = e.GetPosition(_surface);
            _surface.Focus();
            GeoPosition at = Game.ToGeo(Sea(p));
            if (e.ChangedButton == MouseButton.Right || e.ChangedButton == MouseButton.Middle && Game.Aiming || e.ChangedButton == MouseButton.Left && Game.Drawing)
            {
                Game.Mouse(e, Picker.Target(_pic, Pixel(p)), at);
                _dirty = true;
                return;
            }
            if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Middle) return;
            _hold = e.ChangedButton == MouseButton.Left && !Input.GetKey(KeyCode.LeftAlt) ? Hold.Left : Hold.Turn;
            _moved = false;
            _from = p;
            _grab = Sea(p);
            _surface.CaptureMouse();
        }
        catch (Exception x) { Mod.LogOnce("mouse-down", x); }
    }

    private static void Move(object sender, MouseEventArgs e)
    {
        try
        {
            if (!CanPoint) return;
            Point p = e.GetPosition(_surface);
            if (_hold != Hold.None)
            {
                e.Handled = true;
                float dx = p.X - _from.X, dy = p.Y - _from.Y;
                if (!_moved && dx * dx + dy * dy < 16f) return;
                _moved = true;
                if (_hold == Hold.Left) DragTo(p);
                else
                {
                    _yaw = Mathf.Repeat(_yaw + dx * Picture.TurnPerPixel, 360f);
                    Mod.Tilt.Value = Mathf.Clamp(Tilt + dy * Picture.TiltPerPixel, Picture.FlattestTilt, 90f);
                    _from = p;
                }
                _dirty = true;
                return;
            }
            _hover = Picker.Under(_pic, Pixel(p));
            GeoPosition at = Game.ToGeo(Sea(p));
            Readout(at);
            // the game's order state follows the mouse as on its own map: the pointer's look, an attack's preview
            Game.Mouse(e, Picker.Target(_pic, Pixel(p)), at);
            if (Game.State is InteractionState s && s.CursorName != _cursor)
            {
                _cursor = s.CursorName;
                _surface.Cursor = s.Cursor;
            }
        }
        catch (Exception x) { Mod.LogOnce("mouse-move", x); }
    }

    private static void DragTo(Point p)
    {
        if (Mod.Follow.Value)
        {
            Mod.Follow.Value = false;
            ((Noesis.ToggleButton)_root.FindName("Follow")).IsChecked = false;
        }
        // the place that was grabbed stays under the mouse
        _centre = Game.ToGeo(Game.ToWorld(_centre) + _grab - Sea(p));
        Place();
    }

    private static void Up(object sender, MouseButtonEventArgs e)
    {
        try
        {
            if (_hold == Hold.None) return;
            e.Handled = true;
            Hold was = _hold;
            _hold = Hold.None;
            _surface.ReleaseMouseCapture();
            if (_moved || was != Hold.Left || !CanPoint) return;
            Picker.Click(_pic, Pixel(e.GetPosition(_surface)));
            _dirty = true;
        }
        catch (Exception x) { Mod.LogOnce("mouse-up", x); }
    }

    private static void Wheel(object sender, MouseWheelEventArgs e)
    {
        try
        {
            e.Handled = true;
            if (!CanPoint) return;
            Zoom(e.Delta > 0 ? 1f / 1.2f : 1.2f);
        }
        catch (Exception x) { Mod.LogOnce("mouse-wheel", x); }
    }

    /// <summary>About the middle, wherever the mouse is, as turning and tilting (user 2026-12-22: "make everything center dependant").</summary>
    internal static void Zoom(float k)
    {
        Mod.RangeNm.Value = Mathf.Clamp(Mod.RangeNm.Value * k, Nearest, 2400f);
        Place();
        _dirty = true;
    }

    /// <summary>Where the mouse is from the selected unit: true bearing and distance.</summary>
    private static void Readout(GeoPosition at)
    {
        ObjectBase from = SensorViewApi.SafeFocus;
        if (from == null) { _readout.Text = ""; return; }
        Vector3 d = Game.ToWorld(at) - from.transform.position;
        d.y = 0f;
        float bearing = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - Game.North(_centre), 360f);
        _readout.Text = $"{bearing:000}\u00B0   {d.magnitude / Game.UnitsPerNm:0.0} nm";
    }

    internal static void Set(float? yaw = null, float? tilt = null, float? range = null)
    {
        if (yaw.HasValue) _yaw = yaw.Value;
        if (tilt.HasValue) Mod.Tilt.Value = tilt.Value;
        if (range.HasValue) Mod.RangeNm.Value = range.Value;
        _dirty = true;
    }

    /// <summary>For tests: real mouse input to the game's interface at parts of the picture (0..1 from the top left).</summary>
    internal static string TestMouse(float x, float y, MouseButton button, float toX = -1f, float toY = -1f)
    {
        if (!CanPoint) return "no picture";
        Noesis.View v = _surface.View;
        Point At(float fx, float fy) => _surface.PointToScreen(new Point(fx * _surface.ActualWidth, fy * _surface.ActualHeight));
        Point p = At(x, y);
        string before = Game.State?.GetType().Name;
        v.MouseMove((int)p.X, (int)p.Y);
        string over = _hover != null ? _hover.ClassNameShort : "sea";
        v.MouseButtonDown((int)p.X, (int)p.Y, button);
        if (toX >= 0f)
            for (int k = 1; k <= 5; k++) { Point q = At(Mathf.Lerp(x, toX, k / 5f), Mathf.Lerp(y, toY, k / 5f)); v.MouseMove((int)q.X, (int)q.Y); p = q; }
        v.MouseButtonUp((int)p.X, (int)p.Y, button);
        return $"{button} on {over} at screen {p.X:0},{p.Y:0}: {before} -> {Game.State?.GetType().Name}, cursor {_cursor}, selected {Selected?.ClassNameShort}, menu {MainGameView.Instance.ContextMenuCanvas.ContextMenu.IsOpen}, waypoints {Selected?.ExportWaypoints().Count}, yaw {_yaw:0} tilt {Tilt:0} follow {Mod.Follow.Value}";
    }

    internal static string TestOn(string name, MouseButton button)
    {
        for (int i = 0; i < _pic.View.Count; i++)
            if (_pic.View.ObjectAt(i).ClassNameShort.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Vector3 p = _pic.View.Camera.WorldToScreenPoint(_pic.View.PlaceAt(i));
                return TestMouse(p.x / _pic.Width, 1f - p.y / _pic.Height, button);
            }
        return "not in the picture";
    }

    internal static Picture Pic => _pic;
    internal static GeoPosition Centre => _centre;

    // the content of the window: our own arrangement; its brushes are the running theme's, looked up live
    private const string Layout = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Grid.RowDefinitions><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
  <Border x:Name='Surface' Background='#FF040A0C' ClipToBounds='True' Focusable='True'>
    <Image x:Name='Picture' Stretch='Fill' IsHitTestVisible='False'/>
  </Border>
  <TextBlock x:Name='Readout' Margin='10,8' HorizontalAlignment='Left' VerticalAlignment='Top' IsHitTestVisible='False'
             FontSize='13' Foreground='{DynamicResource Brush.Foreground.Highlight}'/>
  <Grid x:Name='Needle' Width='26' Height='26' Margin='10' HorizontalAlignment='Right' VerticalAlignment='Top' IsHitTestVisible='False'
        RenderTransformOrigin='0.5,0.5'>
    <Path Data='M13,1 L18,14 L13,11 L8,14 Z' Fill='{DynamicResource Brush.Foreground.Highlight}'/>
    <TextBlock Text='N' FontSize='11' HorizontalAlignment='Center' VerticalAlignment='Bottom' Foreground='{DynamicResource Brush.Foreground.Highlight}'/>
  </Grid>
  <Grid Grid.Row='1' Background='{DynamicResource Brush.Window.Background}'>
    <StackPanel Orientation='Horizontal' Margin='4'>
      <ToggleButton x:Name='Follow' Content='Follow' Focusable='False' Padding='8,2' Margin='0,0,3,0' ToolTip='Stay on the selected unit'/>
      <Button x:Name='North' Content='North' Focusable='False' Padding='8,2' Margin='0,0,3,0' ToolTip='North up again'/>
      <Button x:Name='Flat' Content='2D / 3D' Focusable='False' Padding='8,2' Margin='0,0,12,0' ToolTip='Straight down, or tilted (middle drag turns and tilts)'/>
      <ToggleButton x:Name='Beams' Content='Beams' Focusable='False' Padding='8,2' Margin='0,0,3,0' ToolTip='Radar beams, seeker cones, guidance lines'/>
      <ToggleButton x:Name='Models' Content='Models' Focusable='False' Padding='8,2' Margin='0,0,3,0' ToolTip='3D models; off: symbols'/>
      <ToggleButton x:Name='Labels' Content='Whole labels' Focusable='False' Padding='8,2' ToolTip='The whole label wherever there is room; off: one line each'/>
    </StackPanel>
    <TextBlock x:Name='Range' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,24,0' FontSize='13'
               Foreground='{DynamicResource Brush.Foreground.Normal}'/>
  </Grid>
</Grid>";
}
