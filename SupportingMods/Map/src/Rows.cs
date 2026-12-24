using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SensorView;

namespace SensorViewMap;

internal enum ContourArea { Land, LandAndSea }
internal enum ConeLook { Off, Search, Tracking, Both }
internal enum LineLook { Off, Selected, All }
internal enum RowLook { Two, Three, Four }
internal enum SpeedLook { Speed, Relative, Both }
internal enum GroundLook { SensorView, Game, Topographic }
/// <summary>The looks of the Topographic Map by R.A.T.S., Sensor View's Cold, and a file of the user's own.</summary>
internal enum ContourStep { ByZoom, Ft50, Ft100, Ft250, Ft500, Ft1000, Ft2500 }
internal enum WorldLook { Darker, Normal, Brighter, Brightest }
internal enum BuoyLook { Off, SymbolOnly, Labels }
internal enum LabelLook { Labels, Symbols, SymbolsOnly }

/// <summary>
/// The map's settings, declared once (user 2026-12-23: "that setting section also mirrors setting section in SV mod menu"): the same headings and rows make the card in Sensor View's
/// options menu (Mods, Map), the Sensor View entries in the menu of every map window (WindowMenu) and the page behind "Settings" in the game's Mods screen. They belong to all
/// Sensor View maps alike. Since 2026-12-24 (design: backups/2026-12-24-map-settings-before-astra/design.md) every row that Sensor View has too can take Sensor View's value (Follow: read, never
/// written) or one of its own, each by itself or all at once; what only the map has never follows. The difficulty is always Sensor View's.
/// </summary>
internal static class Rows
{
    internal sealed class Row
    {
        internal string Label, Help;
        internal Func<object> Get;               // null: a button
        internal Action<object> Set;
        internal object Default;
        internal float Min, Max, Step;
        internal string Unit = "";
        internal string[] Names;                 // the texts of a choice, by value
        internal Action Press;
        internal string PressText;
    }

    internal sealed class Section { internal string Title; internal readonly List<Row> Rows = new List<Row>(); }

    internal static readonly List<Section> All = new List<Section>();

    internal static SensorViewSetting<bool> Replace, Terrain, Grid, Models, Symbols, Labels, Trails, Beams, Effects, Decoys, Gear, Merge, Munitions, Webs, World, WholeLabels, ChartText, Pivot, InvertTilt, ShowContours, TerrainWarning, UnseenTargets, PastSensors;
    internal static SensorViewSetting<float> Land, SymbolSize, ModelScale, EveryFrames, MunitionsWithin, MunitionsPixels, TextSize, MouseSpeed, Detail, Relief, Strength, Safety, WakeDot, Spacing;
    internal static SensorViewSetting<WorldLook> WorldLight;
    internal static SensorViewSetting<SensorViewTopoLook> Topo;
    internal static SensorViewSetting<ContourStep> Every;
    internal static SensorViewSetting<BuoyLook> Buoys;
    internal static SensorViewSetting<ContourArea> Area;
    internal static SensorViewSetting<GroundLook> Ground;
    internal static SensorViewSetting<LabelLook> LabelStyle;
    internal static SensorViewSetting<ConeLook> Cones;
    internal static SensorViewSetting<LineLook> Links;
    internal static SensorViewSetting<RowLook> LabelRows;
    internal static SensorViewSetting<SpeedLook> LabelSpeed;

    /// <summary>The colours the painted ground has now: with the normal world view it is only the land the game has not loaded.</summary>
    internal static GroundLook GroundNow => World.Value ? GroundLook.Game : Ground.Value;
    /// <summary>Below 0: Cover's own way for the normal world view, as bright as the game's ground is in it.</summary>
    internal static float LandNow => World.Value ? -100f * Cover.World : Land.Value;
    internal static bool ContoursNow => ShowContours.Value && !World.Value;

    private static SensorViewSettings _in;
    /// <summary>The rows that can follow Sensor View: is it following, and let it.</summary>
    private static readonly List<(Func<bool> now, Action<bool> set, bool standard)> _shared = new List<(Func<bool>, Action<bool>, bool)>();

    internal static void Declare(SensorViewSettings s)
    {
        _in = s;
        All.Clear();
        _shared.Clear();
        All.Add(new Section { Title = Top });
        s.Buttons("Shared", "Shared settings", new[] { "Use map values", "Follow SV" }, Source, Share, "Where the settings below that Sensor View has too take their value. Each one can be changed on its own row.");
        s.Text("Difficulty", "Difficulty", () => (SensorViewApi.ShowsEverything ? "Cheat" : "Fair") + ", always the same as Sensor View. Cheat, or Custom with Undetected units and weapons on: Cheat. Everything else: Fair.");
        Button("Open", "Open new map", "Open", Windows.Open, "Another map window with the same tools. Also in the menu of every map window, and Ctrl + ].");
        Replace = Switch("Replace", "Use in tactical display", false, "The game's own map window shows the Sensor View map; its tools, menus, waypoints and layers stay. The diamond button on its tool bar does the same.");

        Card("Normal world view", 2);   // (a section of its own, user 2026-12-24: it was the third row of the terrain and not found)
        World = Switch("World", "Normal world view", false, "The game's own sea, land and units, without clouds, haze and sky. In Fair the game's models are your own units; contacts keep Sensor View's. Seen from below: units only.");
        WorldLight = Choice("WorldLevel", "World brightness", WorldLook.Normal, new[] { "Darker", "Normal", "Brighter", "Brightest" }, "Normal goes with the light of the hour by itself: night and noon look alike.", (SensorViewSetting<bool>)null, () => World.Value);

        Card("Contacts", 0);
        Symbols = Same(Switch("Symbols", "Symbols", true, "Track symbols, height lines, mines and sonobuoys."), "Menu|Symbols");
        SymbolSize = Slider("SymbolSize", "Symbol size", 100f, 50f, 200f, 10f, "%", "100: as large as the signs of the game's map.", Symbols, () => Symbols.Value);
        Buoys = Same(Choice("Sonobuoys", "Sonobuoys", BuoyLook.Labels, new[] { "Off", "Symbol only", "With labels" }, "Symbol only: the selected one and the one under the mouse still have their label.", Symbols, () => Symbols.Value), "Menu|Sonobuoys", v => (BuoyLook)v);
        Webs = Switch("FormationLines", "Formation lines", true, "A thin line from each of your and your allies' units to the leader of its formation.", Symbols);
        Models = Same(Switch("Models", "3D models", true, "Ships, aircraft, weapons and land sites. One too small to make out is its symbol."), "Menu|Models");
        ModelScale = Slider("ModelScale", "Model size", 1f, 1f, 30f, 0.5f, "\u00D7", "1: true to scale.", Models, () => Models.Value);
        Trails = Same(Switch("Trails", "Trails", true, "Where units and weapons came from."), "Menu|Trails");
        Gear = Same(Switch("Gear", "Underwater gear", true, "Towed arrays, variable-depth and dipping sonar, cables, cavitation and wakes."), "Menu|UnderwaterGear");
        WakeDot = Same(Slider("WakeDotPixels", "Wake dot size", 2.9f, 0.5f, 10f, 0.1f, " px", "Size of the dots along ship wakes.", Gear, () => Gear.Value), "values|Effects|WakeDotPixels");

        Card("Labels", 1);
        Func<bool> labels = () => Labels.Value;
        Labels = Switch("Labels", "Labels", true, "Names and numbers of contacts and weapons.");
        LabelStyle = Same(Choice("LabelStyle", "Label style", LabelLook.Symbols, new[] { "Labels", "Symbols", "Symbols only" }, "Words, symbols with units, or symbols alone without units.", (SensorViewSetting<bool>)null, labels), "Menu|LabelStyle", v => (LabelLook)v);
        TextSize = Same(Slider("TextSize", "Text size", 13f, 8f, 32f, 1f, " px", "Size of the text and symbols in labels.", (SensorViewSetting<bool>)null, labels), "values|Labels|TextSize");
        WholeLabels = Switch("WholeLabels", "Full labels where they fit", false, "Off: one line each. The selected unit and the one under the mouse always have the whole label.", Labels, labels);
        ChartText = Switch("ChartText", "Track details", true, "On full labels: track number, type, true bearing and range from the selected unit, and which sensors hold it.", Labels, labels);
        LabelRows = Same(Choice("LabelRows", "Label rows", RowLook.Three, new[] { "2", "3", "4" }, "Fewer rows make full labels wider.", LabelStyle, labels), "Menu|LabelRows", v => (RowLook)v);
        LabelSpeed = Same(Choice("LabelSpeed", "Speed shown", SpeedLook.Speed, new[] { "Speed", "Relative", "Both" }, "Relative is to the selected unit; a minus means it is moving away.", LabelStyle, labels), "Menu|LabelSpeed", v => (SpeedLook)v);
        Merge = Same(Switch("Merge", "Group units", true, "Units of one formation whose symbols overlap share one label with their number. The selected unit keeps its own.", (SensorViewSetting<bool>)null, labels), "Display|GroupUnits", follows: false);
        Munitions = Same(Switch("GroupMunitions", "Group munitions", true, "Missiles and torpedoes of one kind close together share a label (4x). Each keeps its symbol.", (SensorViewSetting<bool>)null, labels), "Display|GroupSalvos", follows: false);
        MunitionsWithin = Slider("MunitionsWithin", "Distance at sea", 2f, 0.5f, 10f, 0.5f, " nm", "How far the next one may be to count as the same group. Zoomed in they part all the same.", Munitions, () => Labels.Value && Munitions.Value);
        MunitionsPixels = Slider("MunitionsPixels", "Screen distance", 60f, 0f, 200f, 5f, " px", "This close together on the screen they always share a label. They part again a third further.", Munitions, () => Labels.Value && Munitions.Value);

        Card("Terrain and grid", 0);
        Func<bool> land = () => Terrain.Value, chart = () => Terrain.Value && Ground.Value == GroundLook.Topographic;
        Terrain = Same(Switch("Terrain", "Land and sea bed", true, "The ground above and below the water."), "Menu|Terrain", v => v != 0);
        TerrainWarning = Switch("TerrainWarning", "Terrain warning", true, "Red hatching for the selected unit of yours: land as high as your aircraft flies or higher, water shallower than your submarine is deep. Needs Land and sea bed.", (SensorViewSetting<bool>)null, land);
        Grid = Same(Switch("Grid", "Sea grid", true, "A reference grid on the sea."), "Display|Grid");
        // (Sensor View's Terrain: 0 off, 1 classic, 2 shaded, 3 topographic, 4 as in the game)
        Ground = Same(Choice("Ground", "Terrain colours", GroundLook.SensorView, new[] { "Sensor View", "Game", "Topographic" }, "Sensor View's colours, the ground as in the game, or a topographic chart (the looks of the R.A.T.S. Topographic Map by Lukas Struckl (Ratte), with permission).", (SensorViewSetting<bool>)null, land),
            "Menu|Terrain", v => v == 3 ? GroundLook.Topographic : v == 4 ? GroundLook.Game : GroundLook.SensorView);
        Detail = Slider("Detail", "Ground detail", 6f, 1f, 8f, 1f, "\u00D7", "Higher: sharper, broken edges between forest, fields and rock (made up; coast and heights stay the game's).", Ground, () => Terrain.Value && Ground.Value == GroundLook.Game);
        Land = Slider("Land", "Land brightness", 55f, 20f, 100f, 5f, "%", "Darker land lets symbols and labels stand out. 100: as in the view in the world.", Ground, land);
        ShowContours = Same(Switch("ShowContours", "Show contours", true, "Lines of equal height.", Ground, land), "Display|TerrainContours");
        Area = Choice("ContourArea", "Contour area", ContourArea.Land, new[] { "Land", "Land and sea" }, "On land alone, or depth lines at sea too.", Ground, () => Terrain.Value && ShowContours.Value);
        Spacing = Same(Slider("ContourFeet", "Contour spacing", 300f, 50f, 2000f, 50f, " ft", "Height between two lines. Land in a chart theme has its own (Land contours every).", Ground, () => Terrain.Value && ShowContours.Value && Ground.Value != GroundLook.Topographic), "Display|TerrainContourFeet");
        Topo = Same(Choice("TopoLook", "Chart theme", SensorViewTopoLook.Midnight, SensorViewTopo.Names, "The last nine are bright: labels stand out less on them. Own file: the look file changed last in BepInEx/config/SeaPowerTopo/themes.", (SensorViewSetting<bool>)null, chart), "Menu|TerrainTopoLook", v => (SensorViewTopoLook)v);
        Relief = Slider("TopoRelief", "Hill shading", 100f, 0f, 200f, 10f, "%", "100: as the theme has it. 0: flat colours.", Topo, chart);
        Strength = Same(Slider("TopoStrength", "Colour strength", 100f, 10f, 120f, 5f, "%", "Lower: more of the plain gray map shows through.", Topo, chart), "Menu|TerrainTopoStrength", 100f);
        Every = Choice("TopoContours", "Land contours every", ContourStep.ByZoom, new[] { "By zoom", "50 ft", "100 ft", "250 ft", "500 ft", "1,000 ft", "2,500 ft" }, "Every fifth line is bolder.", Topo, () => chart() && ShowContours.Value);
        Safety = Same(Slider("TopoSafety", "Safety depth", 100f, 20f, 1600f, 20f, " ft", "The depth of the bold line where shallow water ends.", Topo, () => chart() && Topo.Value == SensorViewTopoLook.EcdisDay), "Menu|TerrainTopoSafetyFeet");
        Button("TopoSave", "Save editable theme", "Save", TopoFile.Save, "Writes the theme above into a file you can change with a text editor, and turns on Own file. What you save there is taken over by itself.", Topo, () => chart() && Topo.Value != SensorViewTopoLook.OwnFile);

        Card("Weapons", 1);
        Beams = Same(Switch("Beams", "Beams and jamming", true, "Radar, illuminator, CIWS and laser beams, and jamming."), "Menu|Beams");
        Cones = Same(Choice("ConeMode", "Seeker cones", ConeLook.Both, new[] { "Off", "Search", "Tracking", "Both" }, "Search: where weapons look. Tracking: what they follow."), "Menu|SeekerCones", v => (ConeLook)v);
        Links = Same(Choice("LineMode", "Guidance lines", LineLook.All, new[] { "Off", "Selected", "All" }, "Data links, command lines, wires and target lines: of the selected launcher, or of all."), "Menu|GuidanceLines", v => (LineLook)v);
        Effects = Same(Switch("Effects", "Weapon effects", true, "Gun rounds, tracers, motor flames, explosions, splashes, fires and end markers."), "Menu|WeaponEffects");
        Decoys = Same(Switch("Decoys", "Decoys", true, "Chaff, flares, noisemakers and the lines to them."), "Menu|Countermeasures");

        Card("Cheat orders", 1);
        UnseenTargets = Switch("UnseenTargets", "Attack undetected units", true, "Cheat only: an attack order takes any unit on the map, also one your side has not found. It stays unknown to your side.", (SensorViewSetting<bool>)null, () => SensorViewApi.ShowsEverything);
        PastSensors = Switch("PastSensors", "Ignore sensor range", false, "Cheat only: units fire on your order without a sensor that reaches the target, and guide the missile to it all the same.", (SensorViewSetting<bool>)null, () => SensorViewApi.ShowsEverything);

        Card("Map controls", 2);
        MouseSpeed = Slider("MouseSpeed", "Turn and tilt speed", 100f, 20f, 400f, 10f, "%", "How quickly the map turns and tilts with the middle drag.");
        InvertTilt = Switch("InvertTilt", "Invert tilt", false, "The middle drag tilts the map the other way.", MouseSpeed);
        Pivot = Switch("Pivot", "Centre dot", true, "While you move, turn or zoom the map: a dot at the point it turns about. Ctrl and drag raises or lowers it.", MouseSpeed);
        Button("ResetValues", "Reset advanced controls", "Reset", Mod.ResetValues, "Puts [Values] in BepInEx/config/local.sensorview.map.cfg back to the defaults: degrees per pixel, how far it tilts, the dot's highest and lowest place, how near a click counts.", MouseSpeed);
        EveryFrames = Slider("DrawEvery", "Draw every N frames", 1f, 1f, 10f, 1f, "", "1: every frame. Higher: less work, a choppier map.");
        TakeOver();
    }

    internal const string Top = "Map";

    /// <summary>Settings of before 2026-12-24 whose kind changed: read once, they become the map's own values.</summary>
    private static void TakeOver()
    {
        bool Off(string key) => string.Equals(_in.Old(key), "false", StringComparison.OrdinalIgnoreCase);
        if (Off("Cones")) Cones.Own = ConeLook.Off;
        if (Off("Links")) Links.Own = LineLook.Off;
        string lines = _in.Old("Contours");
        if (string.Equals(lines, "Off", StringComparison.OrdinalIgnoreCase)) ShowContours.Own = false;
        else if (string.Equals(lines, "LandAndSea", StringComparison.OrdinalIgnoreCase)) Area.Own = ContourArea.LandAndSea;
    }

    /// <summary>All shared rows on the map's own values: 0, all on Sensor View's: 1, mixed: -1.</summary>
    private static int Source()
    {
        int sv = 0;
        foreach (var (now, _, _) in _shared) if (now()) sv++;
        return sv == 0 ? 0 : sv == _shared.Count ? 1 : -1;
    }

    private static void Share(int which) { foreach (var (_, set, _) in _shared) set(which == 1); }
    internal static void StandardSources() { foreach (var (_, set, standard) in _shared) set(standard); }
    internal static bool Following { get => Source() == 1; set => Share(value ? 1 : 0); }

    // ---- a row that can take Sensor View's value: which of its settings, and how that reads here ----

    private static SensorViewSetting<T> Following_<T>(SensorViewSetting<T> v, Func<T> live, Func<T, string> text, bool follows)
    {
        if (v == null) return null;
        _in.Follow(v, live, text, follows);
        _shared.Add((() => v.Following, on => v.Following = on, follows));
        return v;
    }

    private static object Theirs(string setting) => SensorViewApi.ValueOf(setting) ?? throw new InvalidOperationException("Sensor View has no setting " + setting);
    private static SensorViewSetting<bool> Same(SensorViewSetting<bool> v, string setting, Func<int, bool> read = null, bool follows = true) => Following_(v, () => read != null ? read((int)Theirs(setting)) : (bool)Theirs(setting), null, follows);
    private static SensorViewSetting<T> Same<T>(SensorViewSetting<T> v, string setting, Func<int, T> read) where T : struct, Enum => Following_(v, () => read((int)Theirs(setting)), null, true);
    private static SensorViewSetting<float> Same(SensorViewSetting<float> v, string setting, float times = 1f)
    {
        string unit = All[All.Count - 1].Rows is var rows && rows.Count > 0 ? rows[rows.Count - 1].Unit : "";
        return Following_(v, () => (float)Theirs(setting) * times, x => x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + unit, true);
    }

    /// <summary>The layers all Sensor View maps have now.</summary>
    internal static SensorViewLayers Layers()
    {
        SensorViewLayers l = SensorViewLayers.None;
        void On(SensorViewSetting<bool> row, SensorViewLayers layer) { if (row.Value) l |= layer; }
        On(Terrain, SensorViewLayers.Terrain); On(Grid, SensorViewLayers.SeaGrid); On(Models, SensorViewLayers.Models); On(Symbols, SensorViewLayers.Symbols);
        On(Labels, SensorViewLayers.Labels); On(Trails, SensorViewLayers.Trails); On(Beams, SensorViewLayers.Beams); if (Cones.Value != ConeLook.Off) l |= SensorViewLayers.SeekerCones;
        if (Links.Value != LineLook.Off) l |= SensorViewLayers.GuidanceLines;
        On(Effects, SensorViewLayers.WeaponEffects); On(Decoys, SensorViewLayers.Decoys); On(Gear, SensorViewLayers.Underwater);
        return l;
    }

    // ---- one row, in all three places ----

    private static void Card(string text, int side)
    {
        _in.Card(text, side);
        ModSettings.SettingsPage.Heading(text);
        All.Add(new Section { Title = text });
    }

    /// <summary>The row declared last: behind that one's gear, and there only while ... (both may be missing).</summary>
    private static void Place<T>(SensorViewSetting<T> gear, Func<bool> when)
    {
        if (when != null) _in.When(when);
        if (gear != null) _in.Behind(gear);
    }

    private static Row Add(Row r) { All[All.Count - 1].Rows.Add(r); return r; }

    private static void Button(string key, string label, string text, Action press, string help) => Button<bool>(key, label, text, press, help, null, null);

    private static void Button<G>(string key, string label, string text, Action press, string help, SensorViewSetting<G> gear, Func<bool> when = null)
    {
        _in.Button(key, label, text, press, help);
        Place(gear, when);
        Add(new Row { Label = label, Help = help, Press = press, PressText = text });
    }

    private static SensorViewSetting<bool> Switch(string key, string label, bool standard, string help) => Switch<bool>(key, label, standard, help, null, null);

    private static SensorViewSetting<bool> Switch<G>(string key, string label, bool standard, string help, SensorViewSetting<G> gear, Func<bool> when = null)
    {
        SensorViewSetting<bool> v = _in.Switch(key, label, standard, help);
        if (v == null) return null;
        Place(gear, when);
        ModSettings.SettingsPage.Add(label, help, () => v.Value, on => v.Value = on, v.Default);
        Add(new Row { Label = label, Help = help, Get = () => v.Value, Set = x => v.Value = (bool)x, Default = v.Default });
        return v;
    }

    private static SensorViewSetting<float> Slider(string key, string label, float standard, float min, float max, float step, string unit, string help) => Slider<bool>(key, label, standard, min, max, step, unit, help, null, null);

    private static SensorViewSetting<float> Slider<G>(string key, string label, float standard, float min, float max, float step, string unit, string help, SensorViewSetting<G> gear, Func<bool> when = null)
    {
        SensorViewSetting<float> v = _in.Slider(key, label, standard, min, max, step, help);
        if (v == null) return null;
        if (unit.Length > 0) _in.Unit(unit);
        Place(gear, when);
        ModSettings.SettingsPage.Add(label, help, () => v.Value, x => v.Value = x, v.Default, min, max, step);
        Add(new Row { Label = label, Help = help, Get = () => v.Value, Set = x => v.Value = (float)x, Default = v.Default, Min = min, Max = max, Step = step, Unit = unit });
        return v;
    }

    private static SensorViewSetting<T> Choice<T>(string key, string label, T standard, string[] names, string help) where T : struct, Enum => Choice<T, bool>(key, label, standard, names, help, null, null);

    private static SensorViewSetting<T> Choice<T, G>(string key, string label, T standard, string[] names, string help, SensorViewSetting<G> gear, Func<bool> when = null) where T : struct, Enum
    {
        SensorViewSetting<T> v = _in.Choice(key, label, standard, help);
        if (v == null) return null;
        _in.Texts<T>(names);
        Place(gear, when);
        ModSettings.SettingsPage.Add(label, help, () => (Enum)v.Value, x => v.Value = (T)x, (Enum)v.Default, names);
        Add(new Row { Label = label, Help = help, Get = () => Convert.ToInt32(v.Value), Set = x => v.Value = (T)Enum.ToObject(typeof(T), (int)x), Default = Convert.ToInt32(v.Default), Names = names });
        return v;
    }
}
