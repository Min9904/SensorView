using System;
using System.Collections.Generic;
using System.IO;
using AnchorChain;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

// The tactical map in Sensor View's look, as a Sensor View addon (user 2026-12-22) on its camera views: the game's own map window dressed in it (Skin), and as many more windows of the
// same kind as wanted (Windows). The game's control stays - its tools, menus, orders - its picture, symbols and labels are swapped; and it can be turned and tilted.
[ACPlugin("local.sensorview.map", "Sensor View - Map", "0.3", after: new[] { "local.sensorview" })]
public class Entry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        Mod.Log = BepInEx.Logging.Logger.CreateLogSource("Sensor View Map");
        try
        {
            if (!SensorViewApi.Has("layers")) { Mod.Log.LogError("Needs a newer Sensor View (API 10): the map is off."); return; }
            Mod.Init();
        }
        catch (Exception e) { Mod.Log.LogError(e); }
    }
}

internal static class Mod
{
    internal static ManualLogSource Log;
    internal static ConfigFile Cfg;
    internal static ConfigEntry<KeyboardShortcut> Key, OverlayKey;
    // what a new map window begins with (its own file); the choices are in Rows
    internal static ConfigEntry<bool> Follow;
    internal static ConfigEntry<float> Zoom, Tilt, Width, Height, X, Y;
    // numbers that have no row in the menu (user 2026-12-24: "make all values read from a file rather in code")
    internal static ConfigEntry<float> TurnPerPixel, TiltPerPixel, PastLevel, PivotHighest, PivotDeepest, ClickPixels, ModelPixels, WarningSpacing, WarningWidth, WarningOpacity;
    internal static ConfigEntry<string> WarningColour;

    private static readonly List<ConfigEntry<float>> _values = new List<ConfigEntry<float>>();

    /// <summary>[Values] of the map's settings file back to the standards.</summary>
    internal static void ResetValues() { foreach (ConfigEntry<float> e in _values) e.Value = (float)e.DefaultValue; WarningColour.Value = (string)WarningColour.DefaultValue; }

    internal static void Init()
    {
        Cfg = new ConfigFile(Path.Combine(Paths.ConfigPath, "local.sensorview.map.cfg"), true);
        Key = Cfg.Bind("Map", "Key", new KeyboardShortcut(KeyCode.RightBracket, KeyCode.LeftControl), "Opens and closes a Sensor View map window.");
        Tilt = Cfg.Bind("Map", "Tilt", 90f, "How steeply the map window looks down (degrees; 90 = straight down, 0 = level, -5 = as far as it leans).");
        Follow = Cfg.Bind("Map", "Follow", true, "The map window stays on the selected unit.");
        Zoom = Cfg.Bind("Window", "Zoom", 10f, "How far the map window is zoomed in (the game's zoom levels: one more is twice as near).");
        Width = Cfg.Bind("Window", "Width", 760f, "");
        Height = Cfg.Bind("Window", "Height", 560f, "");
        X = Cfg.Bind("Window", "X", 120f, "");
        Y = Cfg.Bind("Window", "Y", 90f, "");
        OverlayKey = Cfg.Bind("Game map", "Key", new KeyboardShortcut(KeyCode.None), "Swaps the game's own map for the Sensor View map and back.");
        ConfigEntry<float> Value(string key, float standard, float min, float max, string help)
        {
            ConfigEntry<float> e = Cfg.Bind("Values", key, standard, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
            _values.Add(e);
            return e;
        }
        TurnPerPixel = Value("TurnDegreesPerPixel", 0.5f, 0.01f, 5f, "Middle drag: how far the map turns for each pixel, at a mouse speed of 100 % (options menu).");
        TiltPerPixel = Value("TiltDegreesPerPixel", 0.35f, 0.01f, 5f, "Middle drag: how far it tilts for each pixel.");
        PastLevel = Value("TiltPastLevel", 5f, 0f, 90f, "How many degrees past level the map can be tilted, to look up from under the sea.");
        PivotHighest = Value("PivotHighestFeet", 100000f, 0f, 300000f, "How high the centre dot can be taken (Ctrl + middle drag).");
        PivotDeepest = Value("PivotDeepestFeet", 36000f, 0f, 36000f, "How far under the sea it can be taken.");
        ClickPixels = Value("ClickWithinPixels", 16f, 2f, 100f, "How near to a symbol a click still counts for it.");
        ModelPixels = Value("ModelFromPixels", 12f, 1f, 200f, "A model shorter than this on the map is its symbol.");
        WarningSpacing = Value("TerrainWarningSpacingPixels", 9f, 2f, 60f, "Terrain warning: how far its lines are apart at least (up to 1.4 times that, by zoom).");
        WarningWidth = Value("TerrainWarningLinePixels", 1.6f, 0.5f, 10f, "Terrain warning: how thick a line is.");
        WarningOpacity = Value("TerrainWarningOpacity", 0.8f, 0.05f, 1f, "Terrain warning: how strongly the lines cover the ground.");
        WarningColour = Cfg.Bind("Values", "TerrainWarningColour", "#FF4030", "Terrain warning: the lines' colour (#RRGGBB).");
        SensorViewApi.RegisterModule("addon.map", new MapModule());
        if (Rows.EveryFrames == null) { Log.LogError("Sensor View did not take the map's settings: no map."); return; }
        ModSettings.SettingsPage.Heading("Keys");
        ModSettings.SettingsPage.Add("Sensor View map window", Key);
        ModSettings.SettingsPage.Add("Game's map / Sensor View map", OverlayKey);
        ModSettings.SettingsPage.Create("Sensor View - Map", LogOnce);
        var harmony = new Harmony("local.sensorview.map");
        foreach (Type t in new[] { typeof(ToolbarPatch), typeof(MapDrawPatch), typeof(UnitIconPatch), typeof(TiltPatch), typeof(TiltViewportPatch), typeof(TiltAnglePatch), typeof(ZoomPatch), typeof(DragPatch),
            typeof(MapsUpdatePatch), typeof(MapsStartPatch), typeof(MapsEndPatch), typeof(MaximizePatch), typeof(RestorePatch), typeof(CoveredPatch),
            typeof(UnseenOrderPatch), typeof(UnseenCrewPatch), typeof(FarSeenPatch), typeof(FarRangePatch), typeof(FarFcrPatch), typeof(FarIlluminatorPatch), typeof(FarSearchPatch), typeof(FarHorizonPatch), typeof(FarLinkPatch) })
        {
            try { Parts.Fits(t); harmony.CreateClassProcessor(t).Patch(); }
            catch (Exception e)
            {
                SensorViewApi.LogError(Log, t.Name, e);
                if (t == typeof(TiltPatch) || t == typeof(TiltViewportPatch) || t == typeof(TiltAnglePatch)) Skin.CanTilt = false;
                Parts.Report("The game's map code has changed: " + t.Name, e.GetBaseException().Message);
            }
        }
        Parts.Check();
        Host.Create();
        Log.LogInfo("Ready.");
    }

    /// <summary>In full once for each kind of error, then counted (Sensor View's ErrorLog).</summary>
    internal static void LogOnce(string key, Exception e) => SensorViewApi.LogError(Log, key, e);
}

/// <summary>The map as Sensor View's options menu shows it (Mods tab): its name and its rows.</summary>
internal sealed class MapModule : SensorViewModule
{
    public override int MinApi => 18;
    public override string Name => "Sensor View Map";
    public override string Description => "A tactical map in Sensor View's look that can be turned and tilted: in windows of its own (Ctrl + ]) and in place of the game's (the diamond on the tactical display's tool bar). These settings are also in the menu of every map window.";
    public override void Settings(SensorViewSettings s) => Rows.Declare(s);
}

/// <summary>Keys, and what has to be looked after in every frame.</summary>
internal sealed class Host : MonoBehaviour
{
    internal static void Create()
    {
        var go = new GameObject("Sensor View Map") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<Host>();
    }

    private void Update()
    {
        try
        {
            if (Pressed(Mod.Key.Value)) Windows.Toggle();
            if (Pressed(Mod.OverlayKey.Value)) Rows.Replace.Value = !Rows.Replace.Value;
            if (Game.Loading) Unseen.Forget();
            Windows.Update();
            WindowMenu.Tend();
            TestCommands.Poll();
        }
        catch (Exception e) { Mod.LogOnce("update", e); }
    }

    // (KeyboardShortcut.IsDown wants no other key held at all: a map key must work while a camera key is down; either Ctrl counts)
    private static bool Pressed(KeyboardShortcut s)
    {
        if (s.MainKey == KeyCode.None || !Input.GetKeyDown(s.MainKey)) return false;
        foreach (KeyCode m in s.Modifiers)
        {
            KeyCode other = m == KeyCode.LeftControl ? KeyCode.RightControl : m == KeyCode.LeftShift ? KeyCode.RightShift : m == KeyCode.LeftAlt ? KeyCode.RightAlt : m;
            if (!Input.GetKey(m) && !Input.GetKey(other)) return false;
        }
        return true;
    }
}
