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

    internal static void Init()
    {
        Cfg = new ConfigFile(Path.Combine(Paths.ConfigPath, "local.sensorview.map.cfg"), true);
        Key = Cfg.Bind("Map", "Key", new KeyboardShortcut(KeyCode.RightBracket, KeyCode.LeftControl), "Opens and closes a Sensor View map window.");
        Tilt = Cfg.Bind("Map", "Tilt", 90f, "How steeply the map window looks down (degrees; 90 = straight down, 0 = level, -90 = straight up from below).");
        Follow = Cfg.Bind("Map", "Follow", true, "The map window stays on the selected unit.");
        Zoom = Cfg.Bind("Window", "Zoom", 10f, "How far the map window is zoomed in (the game's zoom levels: one more is twice as near).");
        Width = Cfg.Bind("Window", "Width", 760f, "");
        Height = Cfg.Bind("Window", "Height", 560f, "");
        X = Cfg.Bind("Window", "X", 120f, "");
        Y = Cfg.Bind("Window", "Y", 90f, "");
        OverlayKey = Cfg.Bind("Game map", "Key", new KeyboardShortcut(KeyCode.None), "Swaps the game's own map for the Sensor View map and back.");
        SensorViewApi.RegisterModule("addon.map", new MapModule());
        if (Rows.EveryFrames == null) { Log.LogError("Sensor View did not take the map's settings: no map."); return; }
        ModSettings.SettingsPage.Heading("Keys");
        ModSettings.SettingsPage.Add("Sensor View map window", Key);
        ModSettings.SettingsPage.Add("Game's map / Sensor View map", OverlayKey);
        ModSettings.SettingsPage.Create("Sensor View - Map", LogOnce);
        var harmony = new Harmony("local.sensorview.map");
        foreach (Type t in new[] { typeof(ToolbarPatch), typeof(MapDrawPatch), typeof(UnitIconPatch), typeof(TiltPatch), typeof(TiltViewportPatch), typeof(TiltAnglePatch), typeof(ZoomPatch), typeof(DragPatch),
            typeof(MapsUpdatePatch), typeof(MapsStartPatch), typeof(MapsEndPatch), typeof(MaximizePatch), typeof(RestorePatch) })
        {
            try { harmony.CreateClassProcessor(t).Patch(); }
            catch (Exception e) { Log.LogError($"{t.Name}: {e.Message}"); }
        }
        Host.Create();
        Log.LogInfo("Ready.");
    }

    private static readonly HashSet<string> _told = new HashSet<string>();

    internal static void LogOnce(string key, Exception e)
    {
        if (_told.Add(key)) Log.LogError($"{key}: {e}");
    }
}

/// <summary>The map as Sensor View's options menu shows it (Mods tab): its name and its rows.</summary>
internal sealed class MapModule : SensorViewModule
{
    public override int MinApi => 11;
    public override string Name => "Map";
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
