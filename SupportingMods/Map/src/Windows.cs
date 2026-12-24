using System;
using System.Collections.Generic;
using HarmonyLib;
using MapControl;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// Tactical displays of our own (user 2026-12-23: "for the open new SV map window, copy exactly how it looks, the frame I mean, the hamburger button also contains options"): not a copy but
/// the game's own window once more - another SceneMapViewModel among the windows of its interface, which its own page turns into frame, tool bar, menu and map control, the way
/// the game makes the map for a second screen. Always in the Sensor View look. What is selected is the same in all of them. Each has its own place, zoom, turn and tilt; the size
/// and place of the first one are remembered.
/// </summary>
internal static class Windows
{
    private sealed class Own
    {
        internal SceneMapViewModel Map;
        internal Skin Skin;
        internal SeapowerUI.Window Frame;
        internal int Number;
        internal bool Placed;
        internal ISelectableObject Had;          // what was selected in it at the last look
        internal float SavedAt;
    }

    private static readonly List<Own> _all = new List<Own>();
    private static Skin _main;                   // the game's own map, while the setting is on
    private static ISelectableObject _selected;

    internal static bool Any => _all.Count > 0;
    internal static Skin First => _all.Count > 0 ? _all[0].Skin : null;
    internal static Skin Main => _main;
    internal static bool Has(SceneMapViewModel map) => _all.Exists(w => ReferenceEquals(w.Map, map));

    /// <summary>One of our windows hides all of the 3D view.</summary>
    internal static bool CoverAll
    {
        get
        {
            foreach (Own w in _all)
            {
                if (w.Frame == null || !w.Skin.Covered) continue;
                if (w.Frame.Maximized) return true;
                if (w.Frame.X <= 1f && w.Frame.Y <= 1f && w.Frame.X + w.Frame.ActualWidth >= Screen.width / Picture.Scale - 1f && w.Frame.Y + w.Frame.ActualHeight >= Screen.height / Picture.Scale - 1f) return true;
            }
            return false;
        }
    }

    private static WindowHost Host => MainGameView.Instance?.FindName("WindowHost") as WindowHost ?? (Singleton<WindowHostManager>.InstanceExists() ? Singleton<WindowHostManager>.Instance.CurrentHost : null);

    internal static void Toggle() { if (Any) Close(_all[0]); else Open(); }

    // ---- a watch on all of the game's windows ----

    private static float _watchAt;
    private static string _listed = "";
    private static readonly Dictionary<object, float> _missing = new Dictionary<object, float>(), _mended = new Dictionary<object, float>();

    /// <summary>
    /// The user's Flight Deck and Information windows did not appear (2026-12-23): the game had them in its list of open windows, their buttons lit, nothing on the screen; it could not be brought about in tests.
    /// So it is looked for while playing: a window in the list for more than a second with nothing made for it, no size, or outside the screen is written to the log and opened anew, at most once in ten seconds.
    /// The log also has each change of the list.
    /// </summary>
    internal static void Watch()
    {
        float now = Time.unscaledTime;
        if (now < _watchAt) return;
        _watchAt = now + 0.5f;
        if (!Game.Ready) { _missing.Clear(); _mended.Clear(); _told.Clear(); _clicks.Clear(); _lookAt = 0f; _listed = ""; return; }
        WindowHost host = Host;
        Noesis.ItemsControl list = host == null ? null : Skin.Find<Noesis.ItemsControl>(MainGameView.Instance.OverlayCanvasNew);
        if (list == null) return;
        string names = "";
        object broken = null;
        string why = null;
        for (int i = 0; i < host.Windows.Count; i++)
        {
            object of = host.Windows[i];
            names += (i > 0 ? ", " : "") + of.GetType().Name.Replace("ViewModel", "");
            string fault = Fault(list, i);
            if (fault == null || of is SceneMapViewModel) { _missing.Remove(of); continue; }
            if (fault == Hidden) { if (_told.Add(of)) Record($"{of.GetType().Name} is open but hidden"); continue; }   // (may be meant: noted, not touched)
            if (!_missing.TryGetValue(of, out float since)) _missing[of] = now;
            else if (now - since > 1f && (!_mended.TryGetValue(of, out float last) || now - last > 10f)) { broken = of; why = fault; }
        }
        if (names != _listed) { Changed(_listed, names, now); _listed = names; Mod.Log.LogInfo("Windows open: " + names); }
        if (_lookAt > 0f && now > _lookAt) { _lookAt = 0f; Buried(list, host); }
        if (broken == null) return;
        _mended[broken] = now;
        _missing.Remove(broken);
        Record($"{broken.GetType().Name} is open but not on the screen ({why}): opened anew");
        int at = host.Windows.IndexOf(broken);
        host.Windows.RemoveAt(at);
        host.Windows.Add(broken);
    }

    // ---- the record (user 2026-12-23, of the Flight Deck and Information windows that would not appear: "attach debugger"; not reproduced so far) ----

    private const string Hidden = "hidden";
    private static readonly HashSet<object> _told = new HashSet<object>();
    private static readonly Queue<string> _errors = new Queue<string>();
    private static readonly Dictionary<string, List<float>> _clicks = new Dictionary<string, List<float>>();
    private static float _lookAt;
    private static bool _listening;
    private static string RecordPath => System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "SensorViewMap-windows.txt");

    /// <summary>A window came or went: look at it once it is laid out. The same one four times within ten seconds: somebody clicks its button over and over, so it does not do what it should.</summary>
    private static void Changed(string before, string after, float now)
    {
        if (!_listening)
        {
            _listening = true;
            Application.logMessageReceived += (text, stack, kind) =>
            {
                if (kind != LogType.Exception && kind != LogType.Error) return;
                if (_errors.Count >= 8) _errors.Dequeue();
                _errors.Enqueue($"{DateTime.Now:HH:mm:ss} {text} {stack?.Split('\n')[0]}");
            };
        }
        _lookAt = now + 1f;
        var was = new HashSet<string>(before.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries));
        var turned = new HashSet<string>(after.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries));
        turned.SymmetricExceptWith(was);
        foreach (string name in turned)
        {
            if (!_clicks.TryGetValue(name, out List<float> times)) _clicks[name] = times = new List<float>();
            times.RemoveAll(t => now - t > 10f);
            times.Add(now);
            if (times.Count < 4) continue;
            times.Clear();
            Record($"{name} opened and closed again and again");
        }
    }

    /// <summary>The newest window, if another lies all over it.</summary>
    private static void Buried(Noesis.ItemsControl list, WindowHost host)
    {
        Rect? Place(int i)
        {
            if (!(list.ItemContainerGenerator.ContainerFromIndex(i) is Noesis.FrameworkElement box)) return null;
            SeapowerUI.Window w = Skin.Find<SeapowerUI.Window>(box);
            if (w == null || !w.IsVisible) return null;
            return w.Maximized ? new Rect(0f, 0f, box.ActualWidth, box.ActualHeight) : new Rect(w.X, w.Y, w.ActualWidth, w.ActualHeight);
        }
        for (int i = 0; i < host.Windows.Count - 1 && i < list.Items.Count; i++)
        {
            object of = host.Windows[i];
            if (of is SceneMapViewModel || _told.Contains(of) || !(Place(i) is Rect low)) continue;
            for (int k = i + 1; k < host.Windows.Count && k < list.Items.Count; k++)
                if (Place(k) is Rect top && top.xMin <= low.xMin + 1f && top.yMin <= low.yMin + 1f && top.xMax >= low.xMax - 1f && top.yMax >= low.yMax - 1f)
                {
                    _told.Add(of);
                    Record($"{of.GetType().Name} lies wholly under {host.Windows[k].GetType().Name}");
                    break;
                }
        }
    }

    /// <summary>What is known at this moment, into the log and into a file that the next start of the game leaves alone.</summary>
    internal static void Record(string what)
    {
        string text;
        try
        {
            ObjectBase o = Game.Selected;
            text = $"{what}\n  selected {(o == null ? "nothing" : o.ClassNameShort + " (" + o._type + ")")}, screen {Screen.width}x{Screen.height}, interface shown {MainGameViewModel.GetHudVisible()}, "
                 + $"map in the tactical display {Rows.Replace.Value}, own maps {_all.Count}, paused {Time.timeScale == 0f}\n  {Tell()}\n  last errors: {(_errors.Count == 0 ? "none" : "\n    " + string.Join("\n    ", _errors))}";
        }
        catch (Exception e) { text = what + "\n  (could not look further: " + e.Message + ")"; }
        Mod.Log.LogWarning(text);
        try
        {
            var file = new System.IO.FileInfo(RecordPath);
            if (file.Exists && file.Length > 300000) file.Delete();
            System.IO.File.AppendAllText(RecordPath, $"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\n");
        }
        catch (Exception e) { Mod.LogOnce("windows-record", e); }
    }

    private static string Fault(Noesis.ItemsControl list, int i)
    {
        if (i >= list.Items.Count) return "the page's list is shorter";
        if (!(list.ItemContainerGenerator.ContainerFromIndex(i) is Noesis.FrameworkElement box)) return "nothing made for it";
        SeapowerUI.Window w = Skin.Find<SeapowerUI.Window>(box);
        if (w == null) return null;                          // (some windows are no frames)
        if (!w.IsVisible) return list.IsVisible && MainGameViewModel.GetHudVisible() ? Hidden : null;   // (the whole interface may be hidden)
        if (w.Opacity < 0.05f) return "seen through, opacity 0";
        if (w.ActualWidth < 20f || w.ActualHeight < 20f) return $"no size, {w.ActualWidth:0} x {w.ActualHeight:0}";
        if (!w.Maximized && (w.X > box.ActualWidth - 20f || w.Y > box.ActualHeight - 10f || w.X + w.ActualWidth < 20f || w.Y + w.ActualHeight < 10f)) return $"outside the screen, at {w.X:0},{w.Y:0}";
        return null;
    }

    /// <summary>For tests: every window the game believes open, and what of it is really in the interface (user 2026-12-23: the Flight Deck's button lights up, no window on the screen).</summary>
    internal static string Tell()
    {
        WindowHost host = Host;
        if (host == null) return "no host";
        Noesis.ItemsControl list = Skin.Find<Noesis.ItemsControl>(MainGameView.Instance.OverlayCanvasNew);
        string s = $"host is the page's: {ReferenceEquals(host, MainGameView.Instance.FindName("WindowHost"))}, {host.Windows.Count} in the list, the page shows {list?.Items.Count ?? -1}";
        for (int i = 0; i < host.Windows.Count; i++)
        {
            object of = host.Windows[i];
            s += $"\n  {i} {of.GetType().Name}: ";
            if (!(list?.ItemContainerGenerator.ContainerFromIndex(i) is Noesis.FrameworkElement box)) { s += "NOTHING MADE FOR IT"; continue; }
            s += $"box {box.ActualWidth:0}x{box.ActualHeight:0} {box.Visibility}";
            SeapowerUI.Window w = Skin.Find<SeapowerUI.Window>(box);
            s += w == null ? ", NO FRAME IN IT" : $", frame {w.ActualWidth:0}x{w.ActualHeight:0} (set {w.Width:0}x{w.Height:0}) at {w.X:0},{w.Y:0} {w.HorizontalAlignment}/{w.VerticalAlignment} {w.Visibility} opacity {w.Opacity:0.0} maximized {w.Maximized} loaded {w.IsLoaded}";
        }
        return s;
    }

    /// <summary>One more, over the selected unit.</summary>
    internal static void Open()
    {
        if (!Game.Ready) return;
        SceneMapViewModel map = null;
        try
        {
            MainGameViewModel g = Game.Main;
            WindowHost host = Host;
            if (host == null) { Mod.Log.LogWarning("The game's windows are not where they were: no new map."); return; }
            if (_update == null) { Mod.Log.LogWarning("The game's maps are kept up to date in another way than before: no new map."); return; }
            int number = 1;
            while (_all.Exists(w => w.Number == number)) number++;
            Camera ui = g.UiCamera;
            ObjectBase o = SensorViewApi.SafeFocus;
            GeoPosition at = o != null ? Game.ToGeo(o.transform.position) : g.Map.DisplayMap.Center;
            map = new SceneMapViewModel("Sensor View " + number, at, g.StateManager, g.Drawings, g.Maps, g.PlayArea, null, () => ui != null && ui.enabled, null, () => true);
            map.DisplayMap.Zoom = Mod.Zoom.Value;
            var skin = new Skin(map, "Sensor View map " + number) { Wanted = true, Follow = Mod.Follow.Value };
            skin.TiltTo(Mod.Tilt.Value);
            _all.Add(new Own { Map = map, Skin = skin, Number = number });
            // (behind the game's other windows, as its own map is, but over that one)
            int i = host.Windows.IndexOf(g.Map) + 1;
            while (i < host.Windows.Count && host.Windows[i] is SceneMapViewModel m && Has(m)) i++;
            host.Windows.Insert(i, map);
        }
        catch (Exception e)
        {
            Mod.LogOnce("open", e);
            Own w = _all.Find(x => ReferenceEquals(x.Map, map));
            if (w != null) Close(w);
        }
    }

    private static void Close(Own w)
    {
        try { Host?.Windows.Remove(w.Map); }
        catch (Exception e) { Mod.LogOnce("close", e); }
        Drop(w);
    }

    /// <summary>Its window is gone: the map goes too (the game disposes only of its own two).</summary>
    private static void Drop(Own w)
    {
        Remember(w);
        _all.Remove(w);
        w.Skin.Close();
        try { w.Map.Dispose(); }
        catch (Exception e) { Mod.LogOnce("dispose", e); }
    }

    /// <summary>The mission is over, or its interface is made anew: before the drawings all maps share are gone.</summary>
    internal static void CloseAll()
    {
        while (_all.Count > 0) Close(_all[_all.Count - 1]);
        if (_main != null) { _main.Close(); _main = null; }
        _selected = null;
        WindowMenu.Forget();
    }

    internal static void Update()
    {
        // the game's own map
        SceneMapViewModel map = Game.Ready ? Game.Map : null;
        if (_main != null && !ReferenceEquals(_main.Map, map)) { _main.Close(); _main = null; }
        if (map != null && _main == null && Rows.Replace.Value) _main = new Skin(map, "Sensor View tactical map") { Follow = false };
        if (_main != null) { _main.Wanted = Rows.Replace.Value && Game.Main.MapVisible; _main.Update(); }

        if (map == null) return;
        WindowHost host = _all.Count > 0 ? Host : null;
        for (int i = _all.Count - 1; i >= 0; i--)
        {
            Own w = _all[i];
            if (host != null && !host.Windows.Contains(w.Map)) { Drop(w); continue; }   // (closed with its X)
            if (!w.Placed) Place(w); else if (Time.unscaledTime - w.SavedAt > 2f) Remember(w);
            w.Skin.Update();
        }
        SameSelection();
    }

    private static readonly Action<SceneMapViewModel> _update = FindUpdate();

    // (null when the game has none any more: no new windows then. It threw here, and with it everything of this class, inside the game's own code)
    private static Action<SceneMapViewModel> FindUpdate()
    {
        try
        {
            System.Reflection.MethodInfo m = AccessTools.Method(typeof(SceneMapViewModel), "Update");
            return m != null ? AccessTools.MethodDelegate<Action<SceneMapViewModel>>(m) : null;
        }
        catch (Exception e) { Mod.LogOnce("map-update", e); return null; }
    }

    /// <summary>With the game's own two maps.</summary>
    internal static void LateUpdate()
    {
        for (int i = 0; i < _all.Count; i++)
        {
            try { _update(_all[i].Map); }
            catch (Exception e) { Mod.LogOnce("map-update", e); }
        }
    }

    // ---- one selection for all ----

    private static void SameSelection()
    {
        ISelectableObject now = Game.Map.SelectedObject.Value;
        bool changed = !ReferenceEquals(now, _selected);
        foreach (Own w in _all)
        {
            ISelectableObject has = w.Map.SelectedObject.Value;
            if (!changed && !ReferenceEquals(has, w.Had) && has != null && !ReferenceEquals(has, now))
            {
                // clicked in this window: the game's own map passes it on to everything else
                Game.Map.SelectedObject.Value = has;
                now = Game.Map.SelectedObject.Value;
            }
        }
        foreach (Own w in _all)
        {
            if (!ReferenceEquals(w.Map.SelectedObject.Value, now)) w.Map.SelectedObject.Value = now;
            w.Had = w.Map.SelectedObject.Value;
        }
        _selected = now;
    }

    // ---- where its window stands ----

    private static readonly System.Reflection.MethodInfo _placed = AccessTools.Method(typeof(SeapowerUI.Window), "MarkUserPositioned");

    private static void Place(Own w)
    {
        MapBase view = Game.ViewOf(w.Map);
        if (view == null || !view.IsLoaded || !(Skin.Above<SeapowerUI.Window>(view) is SeapowerUI.Window frame)) return;
        w.Frame = frame;
        w.Placed = true;
        w.SavedAt = Time.unscaledTime;
        _placed?.Invoke(frame, null);            // (the page puts it where the game's map stands: not this one)
        frame.Header = w.Number == 1 ? "Sensor View Map" : "Sensor View Map " + w.Number;
        frame.Width = Mathf.Clamp(Mod.Width.Value, frame.MinWidth, 4000f);
        frame.Height = Mathf.Clamp(Mod.Height.Value, frame.MinHeight, 3000f);
        float step = 32f * ((w.Number - 1) % 8),   // (a new row of steps after eight, or they would pile up in the corner)
             wide = Screen.width / Picture.Scale, high = Screen.height / Picture.Scale;
        frame.X = Mathf.Clamp(Mod.X.Value + step, 0f, Mathf.Max(0f, wide - frame.Width));
        frame.Y = Mathf.Clamp(Mod.Y.Value + step, 0f, Mathf.Max(0f, high - frame.Height));
    }

    /// <summary>The first window's place, size, zoom, tilt: where the next one opens.</summary>
    private static void Remember(Own w)
    {
        w.SavedAt = Time.unscaledTime;
        if (w.Number != 1) return;
        try
        {
            MapBase view = w.Skin.Control;
            if (view == null) return;
            Keep(Mod.Zoom, view.TargetZoomLevel, 0.01f);
            Keep(Mod.Tilt, w.Skin.Leaning || w.Skin.Tilt > 88f ? w.Skin.Tilt : 90f, 0.5f);
            if (Mod.Follow.Value != w.Skin.Follow) Mod.Follow.Value = w.Skin.Follow;
            if (w.Frame == null || w.Frame.Maximized) return;
            Keep(Mod.Width, w.Frame.ActualWidth, 0.5f); Keep(Mod.Height, w.Frame.ActualHeight, 0.5f);
            Keep(Mod.X, w.Frame.X, 0.5f); Keep(Mod.Y, w.Frame.Y, 0.5f);
        }
        catch (Exception e) { Mod.LogOnce("remember", e); }
    }

    private static void Keep(BepInEx.Configuration.ConfigEntry<float> e, float v, float by)
    {
        if (!float.IsNaN(v) && Mathf.Abs(e.Value - v) > by) e.Value = Mathf.Round(v * 100f) / 100f;
    }
}
