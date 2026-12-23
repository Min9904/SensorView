using System;
using System.Collections.Generic;
using System.Diagnostics;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// A Sensor View extension: new logic from another mod (or from the [Rule:...] sections of SensorViewExceptions.ini, which run as
/// one built-in extension). Register it with <see cref="SensorViewApi.RegisterExtension"/>. Both calls run every frame while the
/// sensor view is on and the "Mod extensions" switch (Draw tab) is on. An extension that throws is switched off for the rest of the
/// session and the error goes to LogOutput.log; the view itself carries on.
/// </summary>
public interface ISensorViewExtension
{
    /// <summary>Called for each label the view draws (units and weapons): add lines to it.</summary>
    void Label(SensorViewLabel label);

    /// <summary>Called once a frame after the view's own drawing: draw extra shapes with the canvas.</summary>
    void Draw(SensorViewCanvas canvas);
}

/// <summary>
/// The label lines of every contact this frame, each with its kind ("name", "speed", "altitude" ...) so extensions can find a line
/// by what it is rather than by its place. A line added without a kind is "mod".
/// </summary>
internal sealed class LabelLines : List<(string text, Color col)>
{
    internal readonly List<string> Kinds = new List<string>();

    internal void Add(string kind, (string text, Color col) line) { base.Add(line); Kinds.Add(kind); }
    internal new void Add((string text, Color col) line) { base.Add(line); Kinds.Add("mod"); }
    internal void Insert(int i, string kind, (string text, Color col) line) { base.Insert(i, line); Kinds.Insert(i, kind); }
    internal new void RemoveAt(int i) { base.RemoveAt(i); Kinds.RemoveAt(i); }
    internal new void RemoveRange(int i, int n) { base.RemoveRange(i, n); Kinds.RemoveRange(i, n); }
    internal new void Clear() { base.Clear(); Kinds.Clear(); }
}

/// <summary>
/// The label being built for one unit or weapon (user 2026-11-03: "I want mods to be able to change up labels"). An extension can
/// read every line, change its text or colour, remove it, insert new lines anywhere, or work by kind: Rename, Replace, Hide,
/// SetColor(kind), ColorAll. Indexes count from 0 = the label's first line (its name). Some lines are drawn on the same row as the
/// line before them (IsInline: emission and "Visible" after the noise, the relative speed after the speed).
/// A line's kind is the name of the first layout field in it (Layout.cs): name, lost, detected, destroyed, speed, relspeed, noise,
/// emission, visible, depth, altitude, damage, activesonar, cavitating, impact, phase, seekeron, guidance, spoofed, failure, wire,
/// fuel, count / reason (end markers) ...; "text" for a layout segment with no field; "mod" for lines extensions add without a
/// kind. Colour default (all zero) = the label's own. The layout runs first, then extensions, so these see the laid-out label.
/// </summary>
public sealed class SensorViewLabel
{
    internal LabelLines Lines;
    internal int Start;

    /// <summary>The unit or weapon.</summary>
    public ObjectBase Object { get; internal set; }

    public bool IsWeapon { get; internal set; }

    /// <summary>
    /// True for your own side, or with Show all units on: inside knowledge may be shown. In fair mode an enemy's internal state
    /// should stay hidden (your side cannot know it).
    /// </summary>
    public bool Insider { get; internal set; }

    /// <summary>An end marker (the X where a weapon ended): Object is null; kinds count, name, reason.</summary>
    public bool IsMarker { get; internal set; }

    /// <summary>A weapon whose seeker or launch failed: the view draws its whole label red with an X before the first line.</summary>
    public bool Failed { get; internal set; }

    /// <summary>The kinds of the view's own lines, for reference.</summary>
    public static readonly string[] BuiltInKinds =
    {
        "name", "lost", "detected", "destroyed", "speed", "speed_kmh", "relspeed", "relspeed_kmh", "noise", "emission", "visible",
        "depth", "depth_m", "surfaced", "altitude", "altitude_m", "damage", "activesonar", "cavitating", "impact", "phase", "seekeron",
        "guidance", "unknownguidance", "spoofed", "nolink", "failure", "jammed", "wrecked", "targetlost", "wire", "fuel", "fuel_km", "flighttime",
        "flightdist", "runleft", "setdepth", "onwire", "falling", "layer", "passive", "active", "life", "count", "reason", "text",
    };

    private const string Gap = "   ";

    // ---- reading ----

    /// <summary>How many lines the label has now.</summary>
    public int Count => Lines.Count - Start;

    /// <summary>A line's text (without the same-row marker).</summary>
    public string Text(int i) { string t = Lines[Start + i].text; return IsInlineText(t) ? t.Substring(1).TrimStart() : t; }

    public string Kind(int i) => Lines.Kinds[Start + i];

    public Color ColorOf(int i) => Lines[Start + i].col;

    /// <summary>The line is drawn on the same row as the one before it.</summary>
    public bool IsInline(int i) => IsInlineText(Lines[Start + i].text);

    /// <summary>The first line of this kind, or -1.</summary>
    public int Find(string kind)
    {
        for (int i = 0; i < Count; i++) if (string.Equals(Kind(i), kind, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    // ---- changing one line ----

    public void Set(int i, string text) => Set(i, text, ColorOf(i));

    public void Set(int i, string text, Color color)
    {
        if (text == null) text = "";
        bool inline = i > 0 && IsInline(i);
        Lines[Start + i] = (inline ? Runner.Inline + Gap + text : text, color);
    }

    public void SetColor(int i, Color color) => Lines[Start + i] = (Lines[Start + i].text, color);

    /// <summary>Removes a line; a same-row line after it moves to the start of its own row.</summary>
    public void Remove(int i)
    {
        bool wasRow = !IsInline(i);
        Lines.RemoveAt(Start + i);
        if (wasRow && i < Count && IsInline(i)) Lines[Start + i] = (Text(i), ColorOf(i));
    }

    /// <summary>
    /// A new line before line i (i = Count: at the end). A new row never splits a row: put before a same-row line it goes after that
    /// row instead. inline = on the same row as the line before it.
    /// </summary>
    public void Insert(int i, string text, Color color = default, bool inline = false, string kind = "mod")
    {
        if (string.IsNullOrEmpty(text)) return;
        i = Mathf.Clamp(i, 0, Count);
        if (!inline) while (i < Count && i > 0 && IsInline(i)) i++;
        if (i == 0) inline = false;
        Lines.Insert(Start + i, kind ?? "mod", (inline ? Runner.Inline + Gap + text : text, color));
    }

    /// <summary>Adds a line under the view's own lines (default colour = the label's).</summary>
    public void Add(string text) => Add(text, default);

    public void Add(string text, Color color) => Insert(Count, text, color);

    /// <summary>Adds text on the same row as the last line.</summary>
    public void AddInline(string text, Color color = default) => Insert(Count, text, color, inline: true);

    // ---- by kind ----

    /// <summary>The name line's text (the unit or weapon name, with "(lost)" or what detects it).</summary>
    public bool Rename(string name) => Replace("name", name);

    /// <summary>The first line of a kind gets new text (its colour stays); false when the label has no such line.</summary>
    public bool Replace(string kind, string text)
    {
        int i = Find(kind);
        if (i < 0) return false;
        Set(i, text);
        return true;
    }

    /// <summary>Removes every line of a kind; how many were removed.</summary>
    public int Hide(string kind)
    {
        int n = 0;
        for (int i = Count - 1; i >= 0; i--)
            if (string.Equals(Kind(i), kind, StringComparison.OrdinalIgnoreCase)) { Remove(i); n++; }
        return n;
    }

    /// <summary>Every line of a kind in this colour.</summary>
    public void SetColor(string kind, Color color)
    {
        for (int i = 0; i < Count; i++) if (string.Equals(Kind(i), kind, StringComparison.OrdinalIgnoreCase)) SetColor(i, color);
    }

    /// <summary>The whole label in one colour.</summary>
    public void ColorAll(Color color)
    {
        for (int i = 0; i < Count; i++) SetColor(i, color);
    }

    private static bool IsInlineText(string t) => !string.IsNullOrEmpty(t) && t[0] == Runner.Inline;
}

/// <summary>Drawing for extensions: world positions in Unity units (as the game's transforms), lengths in nautical miles.</summary>
public sealed class SensorViewCanvas
{
    internal List<Contact> Contacts;

    public Camera Camera { get; internal set; }

    /// <summary>The Mode tab's "Show all units" (off = fair mode).</summary>
    public bool ShowAllUnits => Plugin.AllUnits;

    public bool FullMode => Plugin.Full;

    /// <summary>Unity units in one nautical mile.</summary>
    public float UnitsPerNm => Runner.UnitsPerNm;

    /// <summary>The things the view draws this frame (after its filters and fair-mode rules).</summary>
    public int Count => Contacts.Count;

    public ObjectBase ObjectAt(int i) => Contacts[i].Obj;

    /// <summary>Where the view draws it (in fair mode a track's estimate, not always the true position).</summary>
    public Vector3 PositionAt(int i) => Contacts[i].Pos;

    /// <summary>Own side, or Show all units on: its inside state may be shown.</summary>
    public bool InsiderAt(int i) => Contacts[i].Own || Plugin.AllUnits;

    /// <summary>A destroyed unit the view still shows.</summary>
    public bool DeadAt(int i) => Contacts[i].Dead;

    public void Line(Vector3 a, Vector3 b, Color color, float alpha = 1f) => Scene.ExtLine(a, b, color, alpha);

    public void Dashed(Vector3 a, Vector3 b, Color color, float alpha = 1f) => Scene.ExtDashed(a, b, color, alpha);

    /// <summary>A flat ring at the height of its centre.</summary>
    public void Ring(Vector3 centre, float radiusNm, Color color, float alpha = 0.6f) => Scene.ExtRing(centre, radiusNm * Runner.UnitsPerNm, color, alpha);

    /// <summary>A filled cone (frustum) between two points, radii in nm.</summary>
    public void Cone(Vector3 from, float fromRadiusNm, Vector3 to, float toRadiusNm, Color color, float opacity = 0.2f) =>
        Scene.ExtCone(from, fromRadiusNm * Runner.UnitsPerNm, to, toRadiusNm * Runner.UnitsPerNm, color, opacity);

    /// <summary>A short text at a point (drawn with the other notes, like "splash").</summary>
    public void Note(Vector3 at, string text, Color color) => Scene.ExtNote(at, text, color);

    // ---- API 5 (stage 5: what Sensor View's own pings and fires needed to move onto this canvas) ----

    /// <summary>A line whose colour (and opacity) runs from colorA at a to colorB at b.</summary>
    public void Line(Vector3 a, Vector3 b, Color colorA, Color colorB) => Scene.ExtLine2(a, b, colorA, colorB);

    /// <summary>A filled triangle (drawn with the other fills after the lines; colour alpha = its opacity).</summary>
    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color) => Scene.ExtTri(a, color, b, color, c, color);

    /// <summary>A filled triangle with a colour per corner.</summary>
    public void Triangle(Vector3 a, Color colorA, Vector3 b, Color colorB, Vector3 c, Color colorC) => Scene.ExtTri(a, colorA, b, colorB, c, colorC);

    /// <summary>1 near the camera, fading to 0 at its horizon (Show all units with the horizon limit; else always 1) - multiply alphas by it.</summary>
    public float HorizonFade(Vector3 p) => Scene.ExtHorizon(p);

    /// <summary>World units one screen pixel covers at that point (0 behind the camera): for shapes of a fixed pixel size.</summary>
    public float PixelSize(Vector3 at) => Scene.ExtPixel(at);

    /// <summary>The symbol size the user set (Etc / Symbol size), in pixels (half width).</summary>
    public float SymbolPixels => Plugin.IconPixels.Value;
}

internal static class Extensions
{
    internal sealed class Entry
    {
        internal string Id, Name, Description;
        internal ISensorViewExtension Ext;
        internal SensorViewModule Module;
        internal bool Off;                 // switched off by an error (until the game restarts)
        internal string Error;             // that error's message, for the Mods tab
        internal string Refused;           // not loaded (needs a newer API), for the Mods tab
        internal SensorViewSettings Settings;
        internal bool WantsFrame, WantsLabel, WantsDraw, WantsScreen, WantsEvents;
        internal bool WantsLighting, WantsIlluminator, WantsTracking, WantsGuidance, WantsSymbol, WantsDatalink, WantsFilter;   // API 4 (Truth)
        internal bool WantsColour, WantsNotch, WantsLook, WantsCause, WantsChaff;                                  // API 8 (Truth)
        internal bool WantsSection;        // API 5 (cross-sections)
        internal bool Core;                // one of Sensor View's own features built as a module: runs without the "Mod extensions" switch
        internal bool Answers => WantsLighting || WantsIlluminator || WantsTracking || WantsGuidance || WantsDatalink || WantsColour || WantsNotch || WantsLook || WantsCause || WantsChaff;
        internal int[] Replaces;           // features it claims (Features indexes), null = none
        internal long Ticks;               // time spent in its calls this frame
        internal double AvgMs, WorstMs;    // smoothed per-frame time, worst frame since the last Perf line
        internal Color Tint;               // its colour in the extension debug view (ExtDebug)
        internal bool HasMark;             // debug view: the first world point it drew this frame ...
        internal Vector3 Mark;
        internal int Shapes, Labels, LastLabels;   // ... how many shapes it drew, label lines it changed (this / last frame)
        internal bool Runs => !Off && Refused == null && UserOn(Id) && (Core || Plugin.ShowExtensions == null || Plugin.ShowExtensions.Value);
    }

    private static readonly List<Entry> _list = new List<Entry>();
    private static readonly SensorViewLabel _label = new SensorViewLabel();
    private static readonly SensorViewCanvas _canvas = new SensorViewCanvas();
    private static readonly SensorViewScreen _screen = new SensorViewScreen();
    private static readonly SensorViewEvent _event = new SensorViewEvent();
    internal static readonly SensorViewInfo Info = new SensorViewInfo();

    /// <summary>Anything registered (each extension's Runs decides; Sensor View's own core modules run without the master switch).</summary>
    internal static bool Active => _list.Count > 0;

    /// <summary>One of Sensor View's own features as a module (stage 5): listed and timed like any, not behind "Mod extensions".</summary>
    internal static void RegisterCore(string id, SensorViewModule m)
    {
        Register(id, m);
        Entry e = _list.Find(x => x.Id == id);
        if (e != null) e.Core = true;
    }

    /// <summary>A module wants events this session (only then are contacts compared frame to frame).</summary>
    private static bool _anyEvents;

    internal static IReadOnlyList<Entry> All => _list;

    private static Entry[] _snap = new Entry[0];
    private static int _snapVersion = -1;

    /// <summary>
    /// The list as it was when it last changed: the calls into modules loop over this copy, so a module that registers or unregisters
    /// one during a call (an OnEvent at mission start ...) changes the list for the next frame instead of breaking this frame's loop
    /// ("Collection was modified" stopped every module's labels / drawing that frame - code read 2026-12-15 D5).
    /// </summary>
    private static Entry[] Snap()
    {
        if (_snapVersion != Version) { _snap = _list.ToArray(); _snapVersion = Version; }
        return _snap;
    }

    /// <summary>Bumped whenever which extensions run may have changed (register, switch, error): Features re-picks its owners.</summary>
    internal static int Version { get; private set; }

    // ---- presets offered by modules (API 3) ----

    internal static readonly List<(string module, string name, string text)> Offers = new List<(string, string, string)>();

    /// <summary>API 7: colour palettes offered by modules (shown with Load in the General tab's Colour presets).</summary>
    internal static readonly List<(string module, string name, IDictionary<string, string> colours)> ColourOffers =
        new List<(string, string, IDictionary<string, string>)>();

    internal static void OfferColours(string module, string name, IDictionary<string, string> colours)
    {
        if (string.IsNullOrEmpty(module) || string.IsNullOrEmpty(name)) return;
        ColourOffers.RemoveAll(o => o.module == module && o.name == name);
        if (colours != null) ColourOffers.Add((module, name, new Dictionary<string, string>(colours)));
    }

    internal static void Offer(string module, string name, string text)
    {
        if (string.IsNullOrEmpty(module) || string.IsNullOrEmpty(name)) return;
        Offers.RemoveAll(o => o.module == module && o.name == name);
        if (text != null) Offers.Add((module, name, text));
    }

    internal static void Register(string id, ISensorViewExtension ext)
    {
        if (string.IsNullOrEmpty(id) || ext == null) return;
        _list.RemoveAll(e => e.Id == id);
        var entry = new Entry { Id = id, Ext = ext, Name = id, WantsLabel = true, WantsDraw = true };
        if (ext is SensorViewModule m)
        {
            entry.Module = m;
            try
            {
                entry.Name = string.IsNullOrEmpty(m.Name) ? id : m.Name;
                entry.Description = m.Description;
                int need = m.MinApi;
                if (need > SensorViewApi.ApiVersion) entry.Refused = S.MenuExtensionApi.F(need, SensorViewApi.ApiVersion);
                Type t = m.GetType();
                entry.WantsFrame = Overrides(t, nameof(SensorViewModule.Frame), typeof(SensorViewInfo));
                entry.WantsLabel = Overrides(t, nameof(SensorViewModule.Label), typeof(SensorViewLabel));
                entry.WantsDraw = Overrides(t, nameof(SensorViewModule.Draw), typeof(SensorViewCanvas));
                entry.WantsScreen = Overrides(t, nameof(SensorViewModule.DrawScreen), typeof(SensorViewScreen));
                entry.WantsEvents = Overrides(t, nameof(SensorViewModule.OnEvent), typeof(SensorViewEvent));
                entry.WantsLighting = Overrides(t, nameof(SensorViewModule.IsLighting), typeof(SensorSystemRadar), typeof(ObjectBase));
                entry.WantsIlluminator = Overrides(t, nameof(SensorViewModule.Illuminator), typeof(WeaponBase),
                    typeof(SensorSystemRadar).MakeByRefType(), typeof(ObjectBase).MakeByRefType());
                entry.WantsTracking = Overrides(t, nameof(SensorViewModule.SeekerTracking), typeof(WeaponBase));
                entry.WantsGuidance = Overrides(t, nameof(SensorViewModule.GuidanceState), typeof(WeaponBase));
                entry.WantsSymbol = Overrides(t, nameof(SensorViewModule.GuidanceSymbol), typeof(WeaponBase), typeof(string));
                entry.WantsDatalink = Overrides(t, nameof(SensorViewModule.DatalinkOnly), typeof(SensorSystemRadar));
                entry.WantsFilter = Overrides(t, nameof(SensorViewModule.FilterShape), typeof(SensorViewShape));
                entry.WantsColour = Overrides(t, nameof(SensorViewModule.GuidanceColour), typeof(WeaponBase), typeof(string));
                entry.WantsNotch = Overrides(t, nameof(SensorViewModule.Notching), typeof(WeaponBase), typeof(ObjectBase).MakeByRefType());
                entry.WantsLook = Overrides(t, nameof(SensorViewModule.SeekerLook), typeof(WeaponBase), typeof(Vector3).MakeByRefType(), typeof(float).MakeByRefType());
                entry.WantsCause = Overrides(t, nameof(SensorViewModule.LossCause), typeof(WeaponBase));
                entry.WantsChaff = Overrides(t, nameof(SensorViewModule.ChaffState), typeof(WeaponBase), typeof(float), typeof(float).MakeByRefType(), typeof(float).MakeByRefType());
                entry.WantsSection = Overrides(t, nameof(SensorViewModule.CrossSection), typeof(SensorViewShape));
                m.Id = id;
                string[] rep = m.Replaces;
                if (rep != null && rep.Length > 0)
                {
                    var idx = new List<int>();
                    foreach (string f in rep)
                    {
                        int fi = Features.IndexOf(f);
                        if (fi >= 0) { foreach (int x in Features.Expand(f)) if (!idx.Contains(x)) idx.Add(x); }
                        else Plugin.Log.LogWarning($"Extension {id}: Replaces names no Sensor View feature '{f}' (ids: {string.Join(", ", SensorViewApi.FeatureIds)})");
                    }
                    if (idx.Count > 0) entry.Replaces = idx.ToArray();
                }
                if (entry.Refused == null)
                {
                    var settings = new SensorViewSettings(id);
                    m.Settings(settings);
                    if (settings.Rows.Count > 0) entry.Settings = settings;
                }
            }
            catch (Exception ex) { Fail(entry, ex); }
        }
        entry.Tint = ExtDebug.TintFor(_list.Count);
        _list.Add(entry);
        _anyEvents = _list.Exists(e => e.WantsEvents);
        Version++;
        Plugin.Log.LogInfo(entry.Refused != null ? $"Extension not loaded: {id} - {entry.Refused}" :
            $"Extension registered: {id}{(entry.Module != null ? $" (module, API {entry.Module.MinApi}+, {Calls(entry)})" : "")}");
    }

    private static bool Overrides(Type t, string name, params Type[] args)
    {
        var mi = t.GetMethod(name, args);
        return mi != null && mi.DeclaringType != typeof(SensorViewModule);
    }

    private static string Calls(Entry e)
    {
        var l = new List<string>();
        if (e.Settings != null) l.Add($"{e.Settings.Rows.Count} settings");
        if (e.Replaces != null) l.Add("replaces " + string.Join("/", Array.ConvertAll(e.Replaces, Features.IdOf)));
        if (e.WantsFrame) l.Add("frame");
        if (e.WantsLabel) l.Add("labels");
        if (e.WantsDraw) l.Add("world");
        if (e.WantsScreen) l.Add("screen");
        if (e.WantsEvents) l.Add("events");
        if (e.Answers) l.Add("answers guidance questions");
        if (e.WantsFilter) l.Add("filters shapes");
        if (e.WantsSection) l.Add("cross-sections");
        return l.Count == 0 ? "no calls" : string.Join(", ", l);
    }

    internal static void Unregister(string id)
    {
        _list.RemoveAll(e => e.Id == id);
        _anyEvents = _list.Exists(e => e.WantsEvents);
        Version++;
    }

    /// <summary>The user's per-extension switch ([Display] ModExtensionsOff, a comma list of ids).</summary>
    internal static bool UserOn(string id) => !OffIds().Contains(id);

    internal static void SetUserOn(string id, bool on)
    {
        var ids = new HashSet<string>(OffIds(), StringComparer.OrdinalIgnoreCase);
        if (on) ids.Remove(id); else ids.Add(id);
        Plugin.ExtensionsOff.Value = string.Join(",", ids);
        Version++;
    }

    private static string _offRaw;
    private static HashSet<string> _off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The ids switched off, re-parsed only when the cfg value changes (asked per label).</summary>
    private static HashSet<string> OffIds()
    {
        string raw = Plugin.ExtensionsOff?.Value ?? "";
        if (raw == _offRaw) return _off;
        _offRaw = raw;
        Version++;
        _off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string s in raw.Split(','))
            if (s.Trim().Length > 0) _off.Add(s.Trim());
        return _off;
    }

    // ---- calls ----

    internal static void Label(ObjectBase obj, bool isWeapon, bool insider, bool failed, LabelLines lines, int start, bool marker = false)
    {
        if (!Active || (obj == null && !marker)) return;
        _label.IsMarker = marker;
        _label.Lines = lines;
        _label.Start = start;
        _label.Object = obj;
        _label.IsWeapon = isWeapon;
        _label.Insider = insider;
        _label.Failed = failed;
        bool dbg = ExtDebug.On;
        foreach (Entry e in Snap())
        {
            if (!e.WantsLabel || !e.Runs) continue;
            if (dbg) ExtDebug.BeforeLabel(lines, start);
            long t0 = Stopwatch.GetTimestamp();
            try { e.Ext.Label(_label); }
            catch (Exception ex) { Fail(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (dbg) ExtDebug.AfterLabel(e, lines, start);
        }
    }

    private static readonly List<Contact> _drawable = new List<Contact>();

    internal static void Draw(Camera cam, List<Contact> contacts)
    {
        if (!Active) return;
        _canvas.Camera = cam;
        _canvas.Contacts = contacts;
        if (Plugin.Strict)
        {
            // strict fair: modules draw nothing for a label-only contact (Contact.LabelOnly)
            _drawable.Clear();
            foreach (Contact c in contacts) if (!c.LabelOnly) _drawable.Add(c);
            _canvas.Contacts = _drawable;
        }
        bool dbg = ExtDebug.On;
        foreach (Entry e in Snap())
        {
            if (dbg) { e.HasMark = false; e.Shapes = 0; }
            if (!e.WantsDraw || !e.Runs) continue;
            if (dbg) ExtDebug.Drawing = e;
            long t0 = Stopwatch.GetTimestamp();
            try { e.Ext.Draw(_canvas); }
            catch (Exception ex) { Fail(e, ex); }
            finally { ExtDebug.Drawing = null; }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
        }
        if (dbg) ExtDebug.Marks(_list);
    }

    /// <summary>Runner.OnPostRender, after the labels and the button: the modules' screen drawing.</summary>
    internal static void DrawScreen()
    {
        if (!Active) return;
        _screen.Begin();
        bool dbg = ExtDebug.On;
        foreach (Entry e in Snap())
        {
            if (!e.WantsScreen || !e.Runs) continue;
            if (dbg) ExtDebug.Drawing = e;
            long t0 = Stopwatch.GetTimestamp();
            try { e.Module.DrawScreen(_screen); }
            catch (Exception ex) { Fail(e, ex); }
            finally { ExtDebug.Drawing = null; }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
        }
        if (dbg) ExtDebug.Panel(_screen, _list);
    }

    // ---- once a frame, after Runner.Collect: last frame's times, contacts in / out, Frame ----

    private static readonly HashSet<ObjectBase> _shown = new HashSet<ObjectBase>(), _shownNow = new HashSet<ObjectBase>();
    private static readonly List<(ObjectBase obj, Vector3 pos)> _gone = new List<(ObjectBase, Vector3)>();
    private static readonly Dictionary<ObjectBase, Vector3> _lastPos = new Dictionary<ObjectBase, Vector3>();
    private static int _lastCollect = -100;
    private static double _tickMs = 1000.0 / Stopwatch.Frequency;

    internal static void AfterCollect(List<Contact> contacts)
    {
        foreach (Entry e in _list)
        {
            double ms = e.Ticks * _tickMs;
            e.AvgMs = e.AvgMs * 0.95 + ms * 0.05;
            if (ms > e.WorstMs) e.WorstMs = ms;
            e.Ticks = 0;
            e.LastLabels = e.Labels;
            e.Labels = 0;
        }
        if (!Active) { _lastCollect = -100; return; }
        int frame = Time.frameCount;
        bool fresh = frame - _lastCollect > 5;   // the view was off: what it shows now has not "appeared"
        _lastCollect = frame;
        if (_anyEvents) Compare(contacts, fresh);
        foreach (Entry e in Snap())
        {
            if (!e.WantsFrame || !e.Runs) continue;
            long t0 = Stopwatch.GetTimestamp();
            try { e.Module.Frame(Info); }
            catch (Exception ex) { Fail(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
        }
    }

    private static void Compare(List<Contact> contacts, bool fresh)
    {
        _shownNow.Clear();
        foreach (Contact c in contacts)
        {
            if (ReferenceEquals(c.Obj, null) || !_shownNow.Add(c.Obj)) continue;
            _lastPos[c.Obj] = c.Pos;
            if (!fresh && !_shown.Contains(c.Obj)) Fire(SensorViewEventKind.ContactAppeared, c.Obj, c.Pos, null, null, c.Own || Plugin.AllUnits);
        }
        _gone.Clear();
        foreach (ObjectBase o in _shown)
            if (!_shownNow.Contains(o)) _gone.Add((o, _lastPos.TryGetValue(o, out Vector3 p) ? p : default));
        _shown.Clear();
        _shown.UnionWith(_shownNow);
        foreach (var (o, p) in _gone)
        {
            _lastPos.Remove(o);
            if (!fresh) Fire(SensorViewEventKind.ContactLost, o, p, null, null, Info.Insider(o));
        }
    }

    internal static void MissionStart() => Fire(SensorViewEventKind.MissionStart, null, default, null, null, true);

    internal static void MissionEnd()
    {
        Fire(SensorViewEventKind.MissionEnd, null, default, null, null, true);
        Forget();
    }

    /// <summary>Runner.AddMarker: a weapon the view showed has ended, with its end marker's text.</summary>
    internal static void WeaponEnded(ObjectBase weapon, Vector3 at, string name, string reason, bool insider) =>
        Fire(SensorViewEventKind.WeaponEnded, weapon, at, name, reason, insider);

    internal static bool WantsEvents => _anyEvents && Active;

    private static int _wantsVersion = -1;
    private static readonly Dictionary<Func<Entry, bool>, bool> _wants = new Dictionary<Func<Entry, bool>, bool>();

    /// <summary>Some registered extension asks for this call (cached until the list changes; Truth's fast path).</summary>
    internal static bool AnyWants(Func<Entry, bool> wants)
    {
        if (_wantsVersion != Version) { _wants.Clear(); _wantsVersion = Version; }
        if (_wants.TryGetValue(wants, out bool any)) return any;
        any = _list.Exists(e => wants(e));
        _wants[wants] = any;
        return any;
    }

    internal static void FailEntry(Entry e, Exception ex) => Fail(e, ex);

    private static void Fire(SensorViewEventKind kind, ObjectBase obj, Vector3 pos, string name, string reason, bool insider)
    {
        if (!_anyEvents) return;
        foreach (Entry e in Snap())
        {
            if (!e.WantsEvents || !e.Runs) continue;
            _event.Kind = kind;
            _event.Object = obj;
            _event.Position = pos;
            _event.Name = name;
            _event.Reason = reason;
            _event.Insider = insider;
            long t0 = Stopwatch.GetTimestamp();
            try { e.Module.OnEvent(_event); }
            catch (Exception ex) { Fail(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
        }
    }

    /// <summary>Mission end: the per-unit state kept here.</summary>
    internal static void Forget()
    {
        _shown.Clear();
        _shownNow.Clear();
        _lastPos.Clear();
        _gone.Clear();
        _lastCollect = -100;
        Info.Forget();
        Truth.Forget();
    }

    // ---- for Perf and the Mods tab ----

    /// <summary>All modules' smoothed time per frame (ms) and the slowest one.</summary>
    internal static double TotalMs(out string slowest, out double slowestMs)
    {
        double sum = 0;
        slowest = null;
        slowestMs = 0;
        foreach (Entry e in _list)
        {
            sum += e.AvgMs;
            if (e.AvgMs > slowestMs) { slowestMs = e.AvgMs; slowest = e.Id; }
        }
        return sum;
    }

    internal static void ResetWorst() { foreach (Entry e in _list) e.WorstMs = 0; }

    private static void Fail(Entry e, Exception ex)
    {
        e.Off = true;
        e.Error = ex.GetType().Name + ": " + ex.Message;
        Version++;
        Plugin.Log.LogError($"Sensor View extension '{e.Id}' switched off after an error (until the game restarts): {ex}");
    }
}

internal static partial class Scene
{
    private static readonly List<Contact> _noContacts = new List<Contact>();
    private static readonly SensorViewCanvas _previewCanvas = new SensorViewCanvas();

    /// <summary>A module's "?" preview (ModulePreviews): a sea grid sizeNm across around the origin, the module's own drawing on it.</summary>
    private static void ModuleScene(PreviewSetup p, Material mat)
    {
        ModulePreviews.P mp = ModulePreviews.Get(p.Topic);
        if (mp == null) return;
        p.StripShown = false;
        p.ShownK = 1f;
        float half = mp.SizeNm * 0.5f * Runner.UnitsPerNm;
        float camDist = half * 1.5f / Mathf.Tan(20f * Mathf.Deg2Rad) * 0.85f * Mathf.Max(0.05f, p.Distance);
        PreviewCamera(p, Vector3.zero, camDist, 1f, mat);
        Camera keepCam = _extCam;
        _extCam = null;   // (no dashed lines: they are laid out on a real camera's screen)
        GL.Begin(GL.LINES);
        try
        {
            float step = half / 5f;
            for (int i = -5; i <= 5; i++)
            {
                Line(new Vector3(i * step, 0f, -half), new Vector3(i * step, 0f, half), Style.Grid, 0.55f, 0.55f);
                Line(new Vector3(-half, 0f, i * step), new Vector3(half, 0f, i * step), Style.Grid, 0.55f, 0.55f);
            }
            _previewCanvas.Camera = null;
            _previewCanvas.Contacts = _noContacts;
            Extensions.Entry e = null;
            foreach (Extensions.Entry x in Extensions.All) if (x.Id == mp.Id) e = x;
            if (e != null && e.Runs)
            {
                try { mp.Draw(_previewCanvas); }
                catch (System.Exception ex) { Extensions.FailEntry(e, ex); }
            }
        }
        finally
        {
            GL.End();
            _extCam = keepCam;
        }
        FlushTriangles();
        Notes.Clear();   // (the canvas's notes belong to the view)
    }

    private static Camera _extCam;
    private static float _extWpp;

    internal static void ExtLine(Vector3 a, Vector3 b, Color col, float alpha) => Line(a, b, ExtDebug.Col(col, a), alpha, alpha);

    internal static void ExtDashed(Vector3 a, Vector3 b, Color col, float alpha)
    {
        if (_extCam != null) Dashed(a, b, ExtDebug.Col(col, a), alpha, _extCam, _extWpp);
    }

    internal static void ExtRing(Vector3 centre, float radiusUnits, Color col, float alpha) => Ring(centre, radiusUnits, ExtDebug.Col(col, centre), alpha);

    internal static void ExtCone(Vector3 from, float rFrom, Vector3 to, float rTo, Color col, float opacity) =>
        Link(from, rFrom, false, to, rTo, false, ExtDebug.Col(col, from), opacity);

    internal static void ExtLine2(Vector3 a, Vector3 b, Color ca, Color cb)
    {
        GL.Color(ExtDebug.Col(ca, a)); GL.Vertex(a);
        GL.Color(ExtDebug.Col(cb, b, false)); GL.Vertex(b);
    }

    internal static void ExtTri(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc) => Tri(a, ExtDebug.Col(ca, a), b, ExtDebug.Col(cb, b, false), c, ExtDebug.Col(cc, c, false));

    internal static float ExtHorizon(Vector3 p) => HorizonFactor(p);

    internal static float ExtPixel(Vector3 at)
    {
        if (_extCam == null) return _pvActive ? PvWpp(at) : 0f;
        float depth = Vector3.Dot(at - _extCam.transform.position, _extCam.transform.forward);
        return depth <= 0f ? 0f : _extWpp * depth;
    }

    internal static void ExtNote(Vector3 at, string text, Color col)
    {
        if (!string.IsNullOrEmpty(text)) Notes.Add((at, text, ExtDebug.Col(col, at)));
    }

    /// <summary>The extensions' drawing pass, at the end of Draw: lines in one GL pass, cones queued and flushed after it.</summary>
    private static void DrawExtensions(Camera cam, List<Contact> contacts, float wppScale)
    {
        if (!Extensions.Active) return;
        _extCam = cam;
        _extWpp = wppScale;
        GL.Begin(GL.LINES);
        try { Extensions.Draw(cam, contacts); }
        finally { GL.End(); }
        FlushTriangles();
    }
}
