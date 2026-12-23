using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Noesis;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace ModSettings;

/// <summary>
/// A "Settings" button in this mod's row of the game's own Mods screen (main menu, Mods) and the window it opens (user 2026-12-22: "in mod section,
/// your mod, add menu, it is indep from sensor view"). Needs nothing but the game: the same file is in Faster Loading (this one also has rows with a choice), and
/// each only touches the row with its own name. Changes count at once and are saved by whoever owns the setting.
/// </summary>
internal sealed class SettingsPage : MonoBehaviour
{
    private sealed class Row
    {
        internal string Label, Help, Heading;
        internal Func<object> Get;
        internal Action<object> Set;
        internal object Default;
        internal float Min, Max, Step;
        internal string[] Names;                 // the texts of a choice, by value
    }

    private static readonly List<Row> _rows = new List<Row>();
    private static string _mod, _heading;
    private static Action<string, Exception> _failed;
    private static readonly object Mark = "local settings button";

    /// <summary>Rows declared from here on stand under this.</summary>
    internal static void Heading(string text) => _heading = text;

    internal static void Add<T>(string label, string help, Func<T> get, Action<T> set, T standard, float min = 0f, float max = 1f, float step = 0f)
    {
        _rows.Add(new Row { Label = label, Help = help, Heading = _heading, Get = () => get(), Set = v => set((T)v), Default = standard, Min = min, Max = max, Step = step });
        _heading = null;
    }

    /// <summary>One of an enum's values.</summary>
    internal static void Add(string label, string help, Func<Enum> get, Action<Enum> set, Enum standard, string[] names)
    {
        _rows.Add(new Row { Label = label, Help = help, Heading = _heading, Get = () => get(), Set = v => set((Enum)v), Default = standard, Names = names });
        _heading = null;
    }

    internal static void Add<T>(string label, ConfigEntry<T> e) => Add(label, e.Description.Description, () => e.Value, v => e.Value = v, (T)e.DefaultValue);

    /// <summary>modName: as in the mod's _info.ini, the name the Mods screen shows.</summary>
    internal static void Create(string modName, Action<string, Exception> failed)
    {
        _mod = modName;
        _failed = failed;
        var go = new GameObject(modName + " settings") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _page = go.AddComponent<SettingsPage>();
    }

    private static SettingsPage _page;
    private float _next;
    private FrameworkElement _window;
    private ModMenuView _in;
    private Row _key;                    // waits for a key for this one
    private Button _keyButton;

    private void Update()
    {
        try
        {
            if (_key != null) { Key(); return; }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.25f;
            // (asked of the menu each time: a screen kept in a field may be one the game has thrown away)
            ModMenuView v = Singleton<MenuSystemViewModel>.InstanceExists() ? Singleton<MenuSystemViewModel>.Instance.CurrentWindow as ModMenuView : null;
            if (v == null || !v.IsLoaded) { _window = null; _in = null; return; }
            _in = v;
            ItemsControl list = List(v);
            if (list == null) return;
            // the list makes its rows anew when it is sorted or a profile is loaded
            for (int i = 0; i < list.Items.Count; i++)
                if (list.Items[i] is SearchDirectory d && d.Name == _mod && list.ItemContainerGenerator.ContainerFromIndex(i) is DependencyObject row) Button(row);
        }
        catch (Exception e) { _failed("mods-screen", e); _next = Time.unscaledTime + 30f; }
    }

    private static ItemsControl List(DependencyObject from)
    {
        int n = VisualTreeHelper.GetChildrenCount(from);
        for (int i = 0; i < n; i++)
        {
            DependencyObject c = VisualTreeHelper.GetChild(from, i);
            if (c is ItemsControl list && list.Items.Count > 0 && list.Items[0] is SearchDirectory) return list;
            ItemsControl deeper = List(c);
            if (deeper != null) return deeper;
        }
        return null;
    }

    private static Grid RowGrid(DependencyObject from)
    {
        if (from is Grid g && g.ColumnDefinitions.Count >= 5) return g;
        int n = VisualTreeHelper.GetChildrenCount(from);
        for (int i = 0; i < n; i++)
        {
            Grid deeper = RowGrid(VisualTreeHelper.GetChild(from, i));
            if (deeper != null) return deeper;
        }
        return null;
    }

    private void Button(DependencyObject row)
    {
        Grid g = RowGrid(row);
        if (g == null) return;
        for (int i = 0; i < g.Children.Count; i++) if (g.Children[i] is Button had && Equals(had.Tag, Mark)) return;
        var b = new Button
        {
            Content = "Settings", Tag = Mark, Focusable = false, Padding = new Thickness(10f, 1f, 10f, 1f), Margin = new Thickness(0f),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Settings of " + _mod,
        };
        b.Click += (s, e) => { e.Handled = true; Open(); };
        Grid.SetColumn(b, 2);   // (at the right end of the name's column)
        g.Children.Add(b);
    }

    // ---- the window ----

    private void Open()
    {
        try
        {
            if (_in == null || _window != null) return;
            _window = (FrameworkElement)Noesis.GUI.ParseXaml(Layout);
            ((TextBlock)_window.FindName("Title")).Text = _mod.ToUpperInvariant();
            ((Button)_window.FindName("Close")).Click += (s, e) => Close();
            ((Button)_window.FindName("Defaults")).Click += (s, e) => { foreach (Row r in _rows) Put(r, r.Default); Fill(); };
            Fill();
            WindowHostCommands.OpenWindowCommand.Execute(_window, _in);
        }
        catch (Exception e) { _failed("settings-open", e); _window = null; }
    }

    private void Close()
    {
        try { if (_window != null && _in != null) WindowHostCommands.CloseWindowCommand.Execute(_window, _in); }
        catch (Exception e) { _failed("settings-close", e); }
        _window = null;
        _key = null;
    }

    private static void Put(Row r, object v)
    {
        try { if (!Equals(r.Get(), v)) r.Set(v); }
        catch (Exception e) { _failed("settings-set", e); }
    }

    private void Fill()
    {
        var into = (StackPanel)_window.FindName("Rows");
        into.Children.Clear();
        foreach (Row r in _rows)
        {
            if (r.Heading != null) into.Children.Add(Text(r.Heading, 15f, "Brush.Foreground.Highlight", new Thickness(0f, 14f, 0f, 4f)));
            object now = r.Get();
            if (now is bool on)
            {
                var c = new CheckBox { Content = r.Label, IsChecked = on, Focusable = false, Margin = new Thickness(0f, 6f, 0f, 0f) };
                c.Checked += (s, e) => Put(r, true);
                c.Unchecked += (s, e) => Put(r, false);
                into.Children.Add(c);
            }
            else if (now is float f)
            {
                var g = new Grid { Margin = new Thickness(0f, 6f, 0f, 0f) };
                TextBlock name = Text(r.Label, 13f, "Brush.Foreground.Normal", new Thickness(0f)), value = Text(f.ToString("0.##"), 13f, "Brush.Foreground.Highlight", new Thickness(0f));
                value.HorizontalAlignment = HorizontalAlignment.Right;
                g.Children.Add(name);
                g.Children.Add(value);
                into.Children.Add(g);
                var bar = new Slider { Minimum = r.Min, Maximum = r.Max, Value = f, Focusable = false, Margin = new Thickness(0f, 2f, 0f, 0f) };
                if (r.Step > 0f) { bar.TickFrequency = r.Step; bar.IsSnapToTickEnabled = true; }
                bar.ValueChanged += (s, e) =>
                {
                    float v = r.Step > 0f ? Mathf.Clamp(r.Min + Mathf.Round((bar.Value - r.Min) / r.Step) * r.Step, r.Min, r.Max) : bar.Value;
                    value.Text = v.ToString("0.##");
                    Put(r, v);
                };
                into.Children.Add(bar);
            }
            else if (now is Enum)
            {
                var g = new Grid { Margin = new Thickness(0f, 6f, 0f, 0f) };
                TextBlock name = Text(r.Label, 13f, "Brush.Foreground.Normal", new Thickness(0f));
                name.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(name);
                var all = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                Array of = Enum.GetValues(now.GetType());
                if (of.Length > 8)       // (more than fit side by side: one at a time, with a button to either side)
                {
                    int at = Mathf.Max(0, Array.IndexOf(of, now));
                    foreach (int by in new[] { -1, 0, 1 })
                    {
                        var b = new Button { Content = by < 0 ? "<" : by > 0 ? ">" : at < r.Names.Length ? r.Names[at] : now.ToString(), Focusable = false, MinWidth = by == 0 ? 180f : 0f, Padding = new Thickness(8f, 2f, 8f, 2f), Margin = new Thickness(3f, 0f, 0f, 0f) };
                        int to = (at + (by == 0 ? 1 : by) + of.Length) % of.Length;
                        b.Click += (s, e) => { Put(r, of.GetValue(to)); Fill(); };
                        all.Children.Add(b);
                    }
                }
                else foreach (Enum v in of)
                {
                    int i = Convert.ToInt32(v);
                    var b = new Noesis.ToggleButton { Content = i < r.Names.Length ? r.Names[i] : v.ToString(), IsChecked = v.Equals(now), Focusable = false, Padding = new Thickness(8f, 2f, 8f, 2f), Margin = new Thickness(3f, 0f, 0f, 0f) };
                    b.Click += (s, e) => { Put(r, v); Fill(); };
                    all.Children.Add(b);
                }
                g.Children.Add(all);
                into.Children.Add(g);
            }
            else if (now is KeyboardShortcut)
            {
                var g = new Grid { Margin = new Thickness(0f, 6f, 0f, 0f) };
                TextBlock name = Text(r.Label, 13f, "Brush.Foreground.Normal", new Thickness(0f));
                name.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(name);
                var b = new Button { Content = Name(r), Focusable = false, MinWidth = 150f, Padding = new Thickness(10f, 2f, 10f, 2f), HorizontalAlignment = HorizontalAlignment.Right };
                b.Click += (s, e) =>
                {
                    if (_key != null) return;
                    _key = r; _keyButton = b;
                    b.Content = "press a key ...";
                };
                g.Children.Add(b);
                into.Children.Add(g);
            }
            if (!string.IsNullOrEmpty(r.Help)) into.Children.Add(Text(r.Help, 11f, "Brush.Foreground.Normal", new Thickness(0f, 1f, 0f, 4f), 0.7f));
        }
    }

    private static TextBlock Text(string text, float size, string brush, Thickness margin, float opacity = 1f)
    {
        var t = new TextBlock { Text = text, FontSize = size, Margin = margin, TextWrapping = TextWrapping.Wrap, Opacity = opacity };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    // ---- keys ----

    private static string Name(Row r)
    {
        var k = (KeyboardShortcut)r.Get();
        return k.MainKey == KeyCode.None ? "none" : k.Serialize();
    }

    private static readonly KeyCode[] _held = { KeyCode.LeftControl, KeyCode.LeftShift, KeyCode.LeftAlt, KeyCode.RightControl, KeyCode.RightShift, KeyCode.RightAlt };

    /// <summary>The next key pressed, with the Ctrl, Shift and Alt held; Esc leaves it as it was, Delete takes it away.</summary>
    private void Key()
    {
        if (_window == null || !_window.IsLoaded) { _key = null; return; }
        foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
        {
            if (k == KeyCode.None || k >= KeyCode.Mouse0 || Array.IndexOf(_held, k) >= 0 || !Input.GetKeyDown(k)) continue;
            if (k == KeyCode.Delete) Put(_key, KeyboardShortcut.Empty);
            else if (k != KeyCode.Escape)
            {
                var with = new List<KeyCode>();
                for (int i = 0; i < 3; i++) if (Input.GetKey(_held[i]) || Input.GetKey(_held[i + 3])) with.Add(_held[i]);
                Put(_key, new KeyboardShortcut(k, with.ToArray()));
            }
            _keyButton.Content = Name(_key);
            _key = null;
            return;
        }
    }

    private const string Layout = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='#99000000'
      Width='{Binding ActualWidth, RelativeSource={RelativeSource AncestorType={x:Type Canvas}}}' Height='{Binding ActualHeight, RelativeSource={RelativeSource AncestorType={x:Type Canvas}}}'>
  <Border Width='520' HorizontalAlignment='Center' VerticalAlignment='Center' Background='{DynamicResource Brush.Window.BackgroundDark}' BorderBrush='{DynamicResource Brush.Glyph.Normal}'
          BorderThickness='1' Padding='24,18'>
    <StackPanel>
      <TextBlock x:Name='Title' FontSize='20' Foreground='{DynamicResource Brush.Foreground.Highlight}'/>
      <ScrollViewer MaxHeight='620' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' Margin='0,6,0,14'>
        <StackPanel x:Name='Rows' Margin='0,0,16,0'/>
      </ScrollViewer>
      <Grid>
        <Button x:Name='Defaults' Content='Defaults' HorizontalAlignment='Left' Focusable='False' Padding='16,5'/>
        <Button x:Name='Close' Content='Close' HorizontalAlignment='Right' Focusable='False' Padding='16,5' MinWidth='120'/>
      </Grid>
    </StackPanel>
  </Border>
</Grid>";

    // ---- for tests ----

    internal static string TestOpen()
    {
        SettingsPage p = _page;
        if (p == null) return "no page";
        p._next = 0f;
        p.Update();
        p.Open();
        return $"screen {p._in != null}, window {p._window != null}, rows {_rows.Count}";
    }
}
