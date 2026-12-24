using System;
using System.Collections.Generic;
using HarmonyLib;
using MapControl;
using Noesis;
using SeapowerUI;
using SeapowerUI.ViewModels;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// The Sensor View entries in the menu (the three lines) of every tactical display (user 2026-12-23: "the hamburger button also contains options, use that for SV map option / open new SV
/// map, and that setting section also mirrors setting section in SV mod menu"): the map on or off, a new one, follow, and all of the map's settings under the headings they have
/// in Sensor View's options menu (Rows). And the buttons at the end of a map's tool bar. The game's page is not changed: the entries are added to a window once it is there.
/// </summary>
internal static class WindowMenu
{
    private sealed class Added
    {
        internal SeapowerUI.Window Window;
        internal SceneMapViewModel Map;
        internal readonly List<Action> Read = new List<Action>();     // each entry shows its setting's value again
    }

    private static readonly List<Added> _all = new List<Added>();
    private static float _next;
    private static bool _reading;

    internal static void Forget() => _all.Clear();

    internal static void Tend()
    {
        try { Windows.Watch(); }
        catch (Exception e) { Mod.LogOnce("window-watch", e); }
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.25f;
        try
        {
            for (int i = _all.Count - 1; i >= 0; i--) if (!_all[i].Window.IsLoaded) _all.RemoveAt(i);
            if (Game.Ready)
            {
                Look(Game.Map);
                foreach (Skin s in Skin.All) if (!ReferenceEquals(s.Map, Game.Map)) Look(s.Map);
            }
            Bars();
        }
        catch (Exception e) { Mod.LogOnce("window-menu", e); _next = Time.unscaledTime + 5f; }
    }

    private static void Look(SceneMapViewModel map)
    {
        MapBase view = Game.ViewOf(map);
        if (view == null || !view.IsLoaded || !(Skin.Above<SeapowerUI.Window>(view) is SeapowerUI.Window window)) return;
        foreach (Added had in _all) if (ReferenceEquals(had.Window, window)) return;
        if (!(Skin.Find<Menu>(window) is Menu menu) || menu.Items.Count == 0 || !(menu.Items[0] is MenuItem root)) return;
        var a = new Added { Window = window, Map = map };
        _all.Add(a);
        Fill(a, root);
        root.SubmenuOpened += (s, e) => Read(a);
        // (our buttons reach over the scale bar in a small window: it stands above the tool bar)
        if (Skin.Find<MapScale>(view) is MapScale bar) bar.Margin = new Thickness(bar.Margin.Left, bar.Margin.Top, bar.Margin.Right, bar.Margin.Bottom + 28f);
    }

    private static void Read(Added a)
    {
        _reading = true;
        try { foreach (Action r in a.Read) r(); }
        finally { _reading = false; }
    }

    private static void ReadAll() { foreach (Added a in _all) Read(a); }

    private static void Fill(Added a, MenuItem root)
    {
        root.Items.Add(new Separator());
        bool own = Windows.Has(a.Map);
        if (!own) root.Items.Add(Check(a, "Sensor View map", "This map in Sensor View's look. Middle drag turns and tilts it, also from below; with Ctrl it raises or lowers the point it turns about.", () => Rows.Replace.Value, on => Rows.Replace.Value = on));
        root.Items.Add(Do("Open new Sensor View map", null, Windows.Open));
        root.Items.Add(Check(a, "Follow the selected unit", "Until the map is dragged away. Sensor View maps only.", () => Skin.Of(a.Map)?.Follow == true, on => { if (Skin.Of(a.Map) is Skin s) s.Follow = on; }));
        var settings = new MenuItem { Header = "Sensor View map settings", StaysOpenOnClick = true };
        root.Items.Add(settings);
        settings.Items.Add(Check(a, "Follow Sensor View", "All settings here that Sensor View has too take its value. Off: the map's own. Changing one makes it the map's own.", () => Rows.Following, on => { Rows.Following = on; ReadAll(); }));
        foreach (Rows.Section section in Rows.All)
        {
            if (section.Title == Rows.Top) continue;       // (its two rows are the entries above)
            var head = new MenuItem { Header = section.Title, StaysOpenOnClick = true };
            settings.Items.Add(head);
            foreach (Rows.Row r in section.Rows) head.Items.Add(Entry(a, r));
        }
        settings.Items.Add(new Separator());
        settings.Items.Add(Do("Back to the defaults", "All of the map's settings.", () =>
        {
            foreach (Rows.Section section in Rows.All) if (section.Title != Rows.Top) foreach (Rows.Row r in section.Rows) r.Set?.Invoke(r.Default);
            Rows.StandardSources();
            ReadAll();
        }, stays: true));
        settings.Items.Add(Do("Sensor View options ...", "The options menu, where these settings are too (Mods, Map).", () => SensorViewApi.OpenMenu("Mods")));
    }

    private static MenuItem Do(string text, string tip, Action act, bool stays = false)
    {
        var m = new MenuItem { Header = text, StaysOpenOnClick = stays };
        if (tip != null) m.ToolTip = tip;
        m.Click += (s, e) => { e.Handled = true; Try(act); };
        return m;
    }

    private static void Try(Action act)
    {
        try { act(); }
        catch (Exception e) { Mod.LogOnce("window-menu-act", e); }
    }

    private static MenuItem Check(Added a, string text, string tip, Func<bool> get, Action<bool> set)
    {
        var m = new MenuItem { Header = text, IsCheckable = true, StaysOpenOnClick = true, IsChecked = get() };
        if (!string.IsNullOrEmpty(tip)) m.ToolTip = tip;
        m.Checked += (s, e) => { if (!_reading && !get()) Try(() => set(true)); };   // (the interface also raises this while it builds the menu: nothing changed then)
        m.Unchecked += (s, e) => { if (!_reading && get()) Try(() => set(false)); };
        a.Read.Add(() => m.IsChecked = get());
        return m;
    }

    private static MenuItem Entry(Added a, Rows.Row r)
    {
        if (r.Get == null) return Do(r.Label, r.Help, r.Press);
        if (r.Names != null)
        {
            var head = new MenuItem { Header = r.Label, StaysOpenOnClick = true };
            if (!string.IsNullOrEmpty(r.Help)) head.ToolTip = r.Help;
            for (int i = 0; i < r.Names.Length; i++)
            {
                int value = i;
                // (one of them is always on: a click on that one leaves it on)
                head.Items.Add(Check(a, r.Names[i], null, () => (int)r.Get() == value, on => { if (on) r.Set(value); ReadAll(); }));
            }
            return head;
        }
        if (r.Get() is bool) return Check(a, r.Label, r.Help, () => (bool)r.Get(), on => r.Set(on));
        return Slide(a, r);
    }

    private static MenuItem Slide(Added a, Rows.Row r)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = r.Label, Width = 190f, VerticalAlignment = VerticalAlignment.Center });
        var bar = new Slider { Minimum = r.Min, Maximum = r.Max, Width = 130f, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Value = (float)r.Get() };
        if (r.Step > 0f) { bar.TickFrequency = r.Step; bar.IsSnapToTickEnabled = true; bar.SmallChange = r.Step; bar.LargeChange = r.Step; }
        var text = new TextBlock { Width = 46f, Margin = new Thickness(8f, 0f, 0f, 0f), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(bar);
        row.Children.Add(text);
        string Show(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + r.Unit;
        text.Text = Show((float)r.Get());
        bar.ValueChanged += (s, e) =>
        {
            float v = r.Step > 0f ? Mathf.Clamp(r.Min + Mathf.Round((bar.Value - r.Min) / r.Step) * r.Step, r.Min, r.Max) : bar.Value;
            text.Text = Show(v);
            if (!_reading) Try(() => { if (!Equals(r.Get(), v)) r.Set(v); });
        };
        a.Read.Add(() => { bar.Value = (float)r.Get(); text.Text = Show((float)r.Get()); });
        var m = new MenuItem { Header = row, StaysOpenOnClick = true };
        if (!string.IsNullOrEmpty(r.Help)) m.ToolTip = r.Help;
        return m;
    }

    // ---- the buttons on the tool bar ----

    internal sealed class Bar
    {
        internal MapDrawToolbarView View;
        internal Noesis.ToggleButton Sv, Lean, Follow;
    }

    private static readonly List<Bar> _bars = new List<Bar>();

    /// <summary>At the end of the map's own tool bar: the diamond, Sensor View's sign (this map in place of the game's), 3D (straight down or leaning) and the ring that keeps it on the selected unit.</summary>
    internal static void AddButtons(MapDrawToolbarView view)
    {
        if (!(view.Content is ToolBar bar)) return;
        var b = new Bar { View = view, Sv = Button(null, "Sensor View map here in place of the chart"), Lean = Button("3D", "Straight down, or tilted. Middle drag turns and tilts the map, with Ctrl it raises or lowers the point it turns about"), Follow = Button(null, "The map follows the selected unit, until it is dragged away") };
        b.Sv.Content = Noesis.GUI.ParseXaml(Diamond);
        b.Follow.Content = Noesis.GUI.ParseXaml(Ring);
        b.Sv.Click += (s, e) => Try(() => Rows.Replace.Value = b.Sv.IsChecked == true);
        b.Lean.Click += (s, e) => Try(() => SkinOf(b)?.Lean(b.Lean.IsChecked == true));
        b.Follow.Click += (s, e) => Try(() => { if (SkinOf(b) is Skin k) k.Follow = b.Follow.IsChecked == true; });
        bar.Items.Add(b.Sv); bar.Items.Add(b.Lean); bar.Items.Add(b.Follow);
        // (the game draws this bar at three quarters of the room it takes: with more buttons it would push the map wider than its window)
        bar.SizeChanged += (s, e) =>
        {
            float spare = -Mathf.Floor(bar.ActualWidth * 0.25f);
            if (Mathf.Abs(bar.Margin.Right - spare) > 1f) bar.Margin = new Thickness(bar.Margin.Left, bar.Margin.Top, spare, bar.Margin.Bottom);
        };
        Set(b, null, false);
        // (looked after while it is in the interface: the one over the picture in the picture is made once a mission, a window's each time it opens)
        view.Loaded += (s, e) => { if (!_bars.Contains(b)) _bars.Add(b); _next = 0f; };
        view.Unloaded += (s, e) => _bars.Remove(b);
    }

    private static Noesis.ToggleButton Button(string text, string tip) => new Noesis.ToggleButton { Content = text, Width = 28f, Height = 30f, Padding = new Thickness(0f), Focusable = false, ToolTip = tip };

    /// <summary>Sensor View's sign (user 2026-12-23: a hollow diamond, in the colour the other signs of the bar have).</summary>
    private const string Diamond = @"
<Path xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Width='20' Height='20' Stretch='None' StrokeThickness='2.2' StrokeLineJoin='Miter' Stroke='{Binding Path=Foreground, RelativeSource={RelativeSource Mode=FindAncestor, AncestorType={x:Type ToggleButton}}}'
      Data='M 10,3 L 17,10 L 10,17 L 3,10 Z'/>";

    private const string Ring = @"
<Path xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='20' Height='20' Stretch='None' StrokeThickness='1.6' Stroke='{DynamicResource Brush.Foreground.Highlight}'
      Data='M 10,4 A 6,6 0 1 1 9.99,4 Z M 10,0 L 10,7 M 10,13 L 10,20 M 0,10 L 7,10 M 13,10 L 20,10'/>";

    /// <summary>The map a tool bar belongs to; the one over the picture in the picture: the game's own.</summary>
    private static SceneMapViewModel MapOf(Bar b) => b.View.DataContext as SceneMapViewModel ?? Game.Map;
    private static Skin SkinOf(Bar b) => Skin.Of(MapOf(b));

    private static void Bars()
    {
        for (int i = _bars.Count - 1; i >= 0; i--)
        {
            Bar b = _bars[i];
            if (!b.View.IsLoaded) continue;
            SceneMapViewModel map = Game.Ready ? MapOf(b) : null;
            Set(b, map, map != null && Skin.Of(map)?.Covered == true);
        }
    }

    private static void Set(Bar b, SceneMapViewModel map, bool dressed)
    {
        Show(b.Sv, map != null && ReferenceEquals(map, Game.Map));
        Show(b.Lean, dressed);
        Show(b.Follow, dressed);
        if (map == null) return;
        Skin s = Skin.Of(map);
        Tick(b.Sv, Rows.Replace.Value);
        Tick(b.Lean, s?.Leaning == true);
        Tick(b.Follow, s?.Follow == true);
    }

    private static void Show(UIElement e, bool on)
    {
        Visibility v = on ? Visibility.Visible : Visibility.Collapsed;
        if (e.Visibility != v) e.Visibility = v;
    }

    private static void Tick(Noesis.ToggleButton b, bool on) { if (b.IsChecked != on) b.IsChecked = on; }

    // ---- for tests ----

    internal static string Tell()
    {
        string s = $"{_all.Count} menus, {_bars.Count} bars";
        foreach (Added a in _all) s += $" | {(Windows.Has(a.Map) ? "own" : "game's")} '{a.Window.Header}' {a.Window.ActualWidth:0}x{a.Window.ActualHeight:0} at {a.Window.X:0},{a.Window.Y:0}, {a.Read.Count} entries";
        return s;
    }

    /// <summary>Opens a window's menu, and the settings with one heading, as a click would.</summary>
    internal static string Open(int window, string heading)
    {
        if (window >= _all.Count) return "no such window";
        Menu menu = Skin.Find<Menu>(_all[window].Window);
        var root = (MenuItem)menu.Items[0];
        root.IsSubmenuOpen = true;
        foreach (object o in root.Items)
            if (o is MenuItem m && m.Header as string == "Sensor View map settings" && heading != null)
            {
                m.IsSubmenuOpen = true;
                foreach (object q in m.Items) if (q is MenuItem h && (h.Header as string)?.StartsWith(heading, StringComparison.OrdinalIgnoreCase) == true) h.IsSubmenuOpen = true;
            }
        return $"{root.Items.Count} entries, open {root.IsSubmenuOpen}";
    }

    internal static void Shut() { foreach (Added a in _all) if (Skin.Find<Menu>(a.Window) is Menu m && m.Items[0] is MenuItem root) root.IsSubmenuOpen = false; }
}

[HarmonyPatch(typeof(MapDrawToolbarView), MethodType.Constructor)]
internal static class ToolbarPatch
{
    private static void Postfix(MapDrawToolbarView __instance)
    {
        try { WindowMenu.AddButtons(__instance); }
        catch (Exception e) { Mod.LogOnce("toolbar", e); }
    }
}
