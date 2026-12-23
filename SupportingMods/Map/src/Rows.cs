using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SensorView;

namespace SensorViewMap;

internal enum ContourMode { Off, Land, LandAndSea }
internal enum GroundLook { SensorView, Game, Topographic }
/// <summary>The looks of the Topographic Map by R.A.T.S., Sensor View's Cold, and a file of the user's own.</summary>
internal enum ContourStep { ByZoom, Ft50, Ft100, Ft250, Ft500, Ft1000, Ft2500 }
internal enum BuoyLook { Off, SymbolOnly, Labels }
internal enum LabelLook { Classic, Labels, Symbols, SymbolsOnly }

/// <summary>
/// The map's settings, declared once (user 2026-12-23: "that setting section also mirrors setting section in SV mod menu"): the same headings and rows make the card in Sensor View's
/// options menu (Mods, Map), the Sensor View entries in the menu of every map window (WindowMenu) and the page behind "Settings" in the game's Mods screen. They belong to all
/// Sensor View maps alike. What a map shows is its own list: the switches for the view in the world (Sensor View's Layers) do not touch it, so either can be a plain 3D map.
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

    internal static SensorViewSetting<bool> Replace, Terrain, Grid, Models, Symbols, Labels, Trails, Beams, Cones, Links, Effects, Decoys, Gear, Merge, Munitions, Webs, WholeLabels, ChartText, Pivot;
    internal static SensorViewSetting<float> Land, SymbolSize, ModelScale, EveryFrames, MunitionsWithin, Detail, Relief, Strength, Safety;
    internal static SensorViewSetting<SensorViewTopoLook> Topo;
    internal static SensorViewSetting<ContourStep> Every;
    internal static SensorViewSetting<BuoyLook> Buoys;
    internal static SensorViewSetting<ContourMode> Contours;
    internal static SensorViewSetting<GroundLook> Ground;
    internal static SensorViewSetting<LabelLook> LabelStyle;

    private static SensorViewSettings _in;

    internal static void Declare(SensorViewSettings s)
    {
        _in = s;
        All.Clear();
        Heading("Map");
        Button("Open", "New Sensor View map", "Open", Windows.Open, "Another tactical display that shows the Sensor View map, with the same tools and menu. Also in the menu of every map window, and Ctrl + ].");
        Replace = Switch("Replace", "Sensor View map in the tactical display", false, "The game's own map window shows the Sensor View map (also the diamond button on its tool bar). Its tools, menus, waypoints and layers stay. Middle drag turns and tilts it.");

        Heading("Layers");
        Terrain = Switch("Terrain", "Land and sea bed", true, "");
        Grid = Switch("Grid", "Sea grid", true, "");
        Models = Switch("Models", "3D models", true, "Ships, aircraft, weapons and land sites at their true size. One too small to make out is its symbol.");
        Symbols = Switch("Symbols", "Symbols", true, "Track symbols and what else marks a contact: height lines, mines, sonobuoys.");
        Buoys = Choice("Sonobuoys", "Sonobuoys", BuoyLook.Labels, new[] { "Off", "Symbol only", "With labels" }, "Symbol only: the selected one and the one under the mouse still have their label.");
        Labels = Switch("Labels", "Labels", true, "");
        Trails = Switch("Trails", "Trails", true, "Where units and weapons came from.");
        Beams = Switch("Beams", "Beams", true, "Radar, illuminator, CIWS and laser beams, and jamming.");
        Cones = Switch("Cones", "Seeker cones", true, "Where weapons look, and what they track.");
        Links = Switch("Links", "Guidance lines", true, "Data links, command lines and wires, and a line from each missile and torpedo to its target, as on the game's map.");
        Effects = Switch("Effects", "Weapon effects", true, "Gun rounds, tracers, motor flames, explosions, splashes, fires and end markers.");
        Decoys = Switch("Decoys", "Decoys", true, "Chaff, flares, noisemakers and the lines to them.");
        Gear = Switch("Gear", "Underwater gear", true, "Towed arrays, variable-depth and dipping sonar, cables, cavitation and wakes.");

        Heading("Look");
        Ground = Choice("Ground", "Terrain colours", GroundLook.SensorView, new[] { "Sensor View", "As in the game", "Topographic" }, "Topographic: the looks of the R.A.T.S. Topographic Map by Lukas Struckl (Ratte), with permission; its settings are under Topographic. As in the game: grass, forest, fields, towns, rock, lakes and snow where the game has them, in its colours for the region and season.");
        Detail = Slider("Detail", "Detail of the game's ground", 6f, 1f, 8f, 1f, "\u00D7", "With the terrain as in the game: the game knows what grows only every half mile, which looks blurred close up. Higher: sharper, broken edges between forest, fields and rock, and a grain of their own (made up, the coast and heights stay the game's). 1: as it is.");
        Land = Slider("Land", "Brightness of the land", 55f, 20f, 100f, 5f, "%", "Darker, grayer land lets symbols and labels stand out. 100: as in the view in the world. The topographic looks are made for 55.");
        Contours = Choice("Contours", "Contour lines", ContourMode.Land, new[] { "Off", "Land", "Land and sea bed" }, "Their spacing is set with Sensor View's terrain (Appearance).");
        SymbolSize = Slider("SymbolSize", "Symbol size", 100f, 50f, 200f, 10f, "%", "100: as large as the signs of the game's map.");
        Merge = Switch("Merge", "Group units", true, "Units of one formation whose symbols overlap share one label with their number. Each keeps its own symbol, and the selected unit its own label.");
        Munitions = Switch("GroupMunitions", "Group munitions", true, "Missiles and torpedoes of one kind close together share a label (4x), also a long line of them. Each keeps its own symbol. Off: every one has its label.");
        MunitionsWithin = Slider("MunitionsWithin", "Group munitions within", 2f, 0.5f, 10f, 0.5f, " nm", "How far the next one may be to count as the same group. Zoomed in they part all the same.");
        Webs = Switch("FormationLines", "Formation lines", true, "A thin line from each unit to the leader of its formation, yours and your allies'.");
        ModelScale = Slider("ModelScale", "Model size (times true size)", 1f, 1f, 30f, 0.5f, "\u00D7", "1: true to scale.");
        Pivot = Switch("Pivot", "Centre dot", true, "While you move, turn or zoom the map: a dot in its middle, the point it turns and tilts about. Hold Ctrl and drag to take it up into the air or down to the sea bed.");
        EveryFrames = Slider("DrawEvery", "Draw every ... frames", 1f, 1f, 10f, 1f, "", "1: every frame. Higher: less work, a choppier map.");

        Heading("Topographic");
        Topo = Choice("TopoLook", "Look", SensorViewTopoLook.Midnight, SensorViewTopo.Names,
            "With Terrain colours on Topographic. The last nine are bright: labels stand out less on them. Own file: the look file changed last in BepInEx/config/SeaPowerTopo/themes, where the Topographic Map itself keeps them.");
        Relief = Slider("TopoRelief", "Hill shading", 100f, 0f, 200f, 10f, "%", "100: as the look has it. 0: flat colours.");
        Strength = Slider("TopoStrength", "Colour strength", 100f, 10f, 120f, 5f, "%", "How much of the plain gray map the look covers. 100: as the look has it.");
        Every = Choice("TopoContours", "Contour lines every", ContourStep.ByZoom, new[] { "By zoom", "50 ft", "100 ft", "250 ft", "500 ft", "1,000 ft", "2,500 ft" }, "On land; every fifth is bolder. Where they would run together they fade out. Contour lines (Look) switches them on and off.");
        Safety = Slider("TopoSafety", "Chart safety depth", 100f, 20f, 1600f, 20f, " ft", "ECDIS day: the depth of the bold contour, where shallow water ends.");
        Button("TopoSave", "Look as a file", "Save", TopoFile.Save, "Writes the look above into a file you can change with a text editor, and turns on Own file. The map takes over what you save there by itself.");

        Heading("Labels");
        LabelStyle = Choice("LabelStyle", "Label style", LabelLook.Symbols, new[] { "Classic", "Labels", "Symbols", "Symbols only" }, "The map's own; rows and speed as set for Sensor View's label styles.");
        WholeLabels = Switch("WholeLabels", "Whole labels where there is room", false, "Off: one line each, the name and its height, depth or time to impact. The selected unit and the one under the mouse always have the whole label.");
        ChartText = Switch("ChartText", "Track number, bearing and range", true, "On whole labels: the track number and type as the game's map has them, true bearing and range from the selected unit, and which sensors hold it.");
    }

    /// <summary>The layers all Sensor View maps have now.</summary>
    internal static SensorViewLayers Layers()
    {
        SensorViewLayers l = SensorViewLayers.None;
        void On(SensorViewSetting<bool> row, SensorViewLayers layer) { if (row.Value) l |= layer; }
        On(Terrain, SensorViewLayers.Terrain); On(Grid, SensorViewLayers.SeaGrid); On(Models, SensorViewLayers.Models); On(Symbols, SensorViewLayers.Symbols);
        On(Labels, SensorViewLayers.Labels); On(Trails, SensorViewLayers.Trails); On(Beams, SensorViewLayers.Beams); On(Cones, SensorViewLayers.SeekerCones);
        On(Links, SensorViewLayers.GuidanceLines); On(Effects, SensorViewLayers.WeaponEffects); On(Decoys, SensorViewLayers.Decoys); On(Gear, SensorViewLayers.Underwater);
        return l;
    }

    // ---- one row, in all three places ----

    private static void Heading(string text)
    {
        _in.Heading(text);
        ModSettings.SettingsPage.Heading(text);
        All.Add(new Section { Title = text });
    }

    private static Row Add(Row r) { All[All.Count - 1].Rows.Add(r); return r; }

    private static void Button(string key, string label, string text, Action press, string help)
    {
        _in.Button(key, label, text, press, help);
        Add(new Row { Label = label, Help = help, Press = press, PressText = text });
    }

    private static SensorViewSetting<bool> Switch(string key, string label, bool standard, string help)
    {
        SensorViewSetting<bool> v = _in.Switch(key, label, standard, help);
        if (v == null) return null;
        ModSettings.SettingsPage.Add(label, help, () => v.Value, on => v.Value = on, v.Default);
        Add(new Row { Label = label, Help = help, Get = () => v.Value, Set = x => v.Value = (bool)x, Default = v.Default });
        return v;
    }

    private static SensorViewSetting<float> Slider(string key, string label, float standard, float min, float max, float step, string unit, string help)
    {
        SensorViewSetting<float> v = _in.Slider(key, label, standard, min, max, step, help);
        if (v == null) return null;
        ModSettings.SettingsPage.Add(label, help, () => v.Value, x => v.Value = x, v.Default, min, max, step);
        Add(new Row { Label = label, Help = help, Get = () => v.Value, Set = x => v.Value = (float)x, Default = v.Default, Min = min, Max = max, Step = step, Unit = unit });
        return v;
    }

    private static SensorViewSetting<T> Choice<T>(string key, string label, T standard, string[] names, string help) where T : struct, Enum
    {
        SensorViewSetting<T> v = _in.Choice(key, label, standard, help);
        if (v == null) return null;
        ModSettings.SettingsPage.Add(label, help, () => (Enum)v.Value, x => v.Value = (T)x, (Enum)v.Default, names);
        Add(new Row { Label = label, Help = help, Get = () => Convert.ToInt32(v.Value), Set = x => v.Value = (T)Enum.ToObject(typeof(T), (int)x), Default = Convert.ToInt32(v.Default), Names = names });
        return v;
    }
}
