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

// The tactical map in Sensor View's look, as a Sensor View addon (user 2026-12-22) on its camera views.
//  - MapWindow: a 3D map in one of the game's own windows. Pan, turn, tilt, zoom; clicks and right clicks go to the game's order code.
//  - TacMap: the same map in place of the game's own, inside its window: the game's control stays, its picture, symbols and labels are swapped.
[ACPlugin("local.sensorview.map", "Sensor View - Map", "0.2", after: new[] { "local.sensorview" })]
public class Entry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        Mod.Log = BepInEx.Logging.Logger.CreateLogSource("Sensor View Map");
        try
        {
            if (!SensorViewApi.Has("cameraviews")) { Mod.Log.LogError("Needs a Sensor View with camera views (API 9): the map is off."); return; }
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
    // what the map remembers (its own file); the choices are rows in Sensor View's options menu (MapModule)
    internal static ConfigEntry<bool> Follow;
    internal static ConfigEntry<float> RangeNm, Tilt, Width, Height, X, Y;
    internal static SensorViewSetting<bool> Beams, Models, WholeLabels, Pivot, Replace;
    internal static SensorViewSetting<float> ModelScale, EveryFrames;

    internal static void Init()
    {
        Cfg = new ConfigFile(Path.Combine(Paths.ConfigPath, "local.sensorview.map.cfg"), true);
        Key = Cfg.Bind("Map", "Key", new KeyboardShortcut(KeyCode.RightBracket, KeyCode.LeftControl), "Opens and closes the 3D map window.");
        RangeNm = Cfg.Bind("Map", "RangeNm", 60f, "How far the 3D map shows from bottom to top (nm).");
        Tilt = Cfg.Bind("Map", "Tilt", 90f, "How steeply the 3D map looks down (degrees; 90 = straight down).");
        Follow = Cfg.Bind("Map", "Follow", true, "The 3D map stays on the selected unit.");
        Width = Cfg.Bind("Window", "Width", 760f, "");
        Height = Cfg.Bind("Window", "Height", 560f, "");
        X = Cfg.Bind("Window", "X", 120f, "");
        Y = Cfg.Bind("Window", "Y", 90f, "");
        OverlayKey = Cfg.Bind("Game map", "Key", new KeyboardShortcut(KeyCode.None), "Swaps the game's own map for the Sensor View map and back.");
        SensorViewApi.RegisterModule("addon.map", new MapModule());
        if (Beams == null) { Log.LogError("Sensor View did not take the map's settings: no map."); return; }
        Host.Create();
        ModSettings.SettingsPage.Heading("Keys");
        ModSettings.SettingsPage.Add("3D map window", Key);
        ModSettings.SettingsPage.Add("Game's map / Sensor View map", OverlayKey);
        ModSettings.SettingsPage.Create("Sensor View - Map", LogOnce);
        var harmony = new Harmony("local.sensorview.map");
        foreach (Type t in new[] { typeof(ToolbarPatch), typeof(MapDrawPatch), typeof(UnitIconPatch), typeof(TiltPatch), typeof(TiltViewportPatch), typeof(TiltAnglePatch), typeof(ZoomPatch), typeof(FlatSeekerPatch), typeof(FlatWeaponLinePatch) })
        {
            try { harmony.CreateClassProcessor(t).Patch(); }
            catch (Exception e) { Log.LogError($"{t.Name}: {e.Message}"); }
        }
        MapWindow.Init();
        TacMap.Init();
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
    public override int MinApi => 9;
    public override string Name => "Map";
    public override string Description => "A tactical map in Sensor View's look that can be turned and tilted (Ctrl + ]), and the same map in place of the game's own (SV button on the tactical display's tool bar).";

    public override void Settings(SensorViewSettings s)
    {
        _in = s;
        Heading("Map window");
        Mod.Beams = Switch("Beams", "Beams", true, "Radar beams, seeker cones and guidance lines.");
        Mod.WholeLabels = Switch("WholeLabels", "Whole labels where there is room", false, "Every contact always has a label: one line with its name and height, depth or time to impact, the name alone where it is crowded. The selected unit and the one under the mouse have the whole label. On: so has everyone with room for it.");
        Mod.Models = Switch("Models", "3D models", true, "Models of ships, aircraft and weapons. Off: symbols only.");
        Mod.ModelScale = Slider("ModelScale", "Model size (times true size)", 1f, 1f, 30f, 0.5f, "1: true to scale. A model too small to make out is its symbol.");
        Mod.Pivot = Switch("Pivot", "Centre dot", true, "While you move, turn or zoom the map: a dot on the sea in its middle, the point it turns and tilts about, and while you turn it a ring round the dot.");
        Mod.EveryFrames = Slider("DrawEvery", "Draw every ... frames", 1f, 1f, 10f, 1f, "1: every frame. Higher: less work, a choppier map.");
        Heading("The game's tactical display");
        Mod.Replace = Switch("Replace", "Sensor View map in the tactical display", false, "The game's own map window shows the Sensor View map (the SV button on its tool bar). Its tools, menus, waypoints and layers stay. Middle drag turns and tilts it.");
    }

    // (each row twice: in Sensor View's options menu and in the map's own window in the game's Mods screen, ModSettings.cs)
    private SensorViewSettings _in;
    private void Heading(string text) { _in.Heading(text); ModSettings.SettingsPage.Heading(text); }

    private SensorViewSetting<bool> Switch(string key, string label, bool standard, string help)
    {
        SensorViewSetting<bool> v = _in.Switch(key, label, standard, help);
        if (v != null) ModSettings.SettingsPage.Add(label, help, () => v.Value, on => v.Value = on, v.Default);
        return v;
    }

    private SensorViewSetting<float> Slider(string key, string label, float standard, float min, float max, float step, string help)
    {
        SensorViewSetting<float> v = _in.Slider(key, label, standard, min, max, step, help);
        if (v != null) ModSettings.SettingsPage.Add(label, help, () => v.Value, x => v.Value = x, v.Default, min, max, step);
        return v;
    }
}

/// <summary>Keys, and closing the window when the mission goes.</summary>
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
            if (Pressed(Mod.Key.Value)) MapWindow.Toggle();
            if (Pressed(Mod.OverlayKey.Value)) Mod.Replace.Value = !Mod.Replace.Value;
            MapWindow.Update();
            TacMap.Update();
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
