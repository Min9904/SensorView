using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using SensorView.Topo;
using UnityEngine;

namespace SensorView;

/// <summary>The topographic looks to choose from: those of the R.A.T.S. Topographic Map 1.6.2 (Topo/Theme.cs), Sensor View's own "Cold", and the user's look file. In this order the menus have them.</summary>
public enum SensorViewTopoLook { Midnight, Cold, StandardNight, Black, ReconPhoto, SurveySonar, CombatDisplay, PhosphorGreen, WhitePhosphor, AmberDisplay, RedLight, StandardDay, ArmyMap, SovietGeneralStaff,
    BathymetricChart, EcdisDay, DesertStorm, Satellite, Chart1940s, Glacier, OwnFile }

/// <summary>API 13: the looks by name, and the user's own look file - one list for the view in the world and for a map.</summary>
public static class SensorViewTopo
{
    private static readonly string[] _ids = { "midnight", "cold", "standard-night", "black", "recon-photo", "survey-sonar", "combat-display", "phosphor", "white-phosphor", "amber", "red-light", "standard-day",
        "army-map", "genshtab", "bathy-chart", "ecdis-day", "desert-storm", "satellite", "chart-1940s", "glacier" };

    /// <summary>What the menus call them, in the order of SensorViewTopoLook.</summary>
    public static string[] Names => new[] { "Midnight", "Cold", "Standard, night", "Black", "Recon photo", "Survey sonar", "Combat display", "Phosphor green", "White phosphor", "Amber display", "Red light", "Standard, day",
        "Army tactical map", "Soviet General Staff", "Bathymetric chart", "ECDIS day", "Desert storm", "Satellite", "1940s chart", "Glacier", "Own file" };

    /// <summary>The folder and format of the R.A.T.S. Topographic Map: its look files work here and ours there.</summary>
    private static string Folder => Path.Combine(Paths.ConfigPath, "SeaPowerTopo", "themes");

    private static string _text;
    private static float _lookAt;
    private static DateTime _read;

    /// <summary>For SensorViewGround.Look.Topographic: the id of a look, or the text of the user's file (Midnight when there is none).</summary>
    public static string Of(SensorViewTopoLook look) { int i = (int)look; return i >= 0 && i < _ids.Length ? _ids[i] : Own() ?? _ids[0]; }

    /// <summary>The text of the file changed last (not those that begin with _, the Topographic Map's example); looked at again every second.</summary>
    private static string Own()
    {
        if (Time.unscaledTime < _lookAt) return _text;
        _lookAt = Time.unscaledTime + 1f;
        try
        {
            FileInfo last = null;
            if (Directory.Exists(Folder))
                foreach (FileInfo f in new DirectoryInfo(Folder).GetFiles("*.ini"))
                    if (!f.Name.StartsWith("_") && (last == null || f.LastWriteTimeUtc > last.LastWriteTimeUtc)) last = f;
            if (last == null) _text = null;
            else if (_text == null || last.LastWriteTimeUtc != _read) { _text = File.ReadAllText(last.FullName) + "\n"; _read = last.LastWriteTimeUtc; }
        }
        catch (Exception e) { Plugin.LogOnce("topo-file", e); }   // (being written just now: the next look)
        return _text;
    }

    /// <summary>Writes a look into a new file of that folder, to be changed by hand. False: it could not (it is in the log).</summary>
    public static bool Save(SensorViewTopoLook look)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, "my-look.ini");
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(Folder, "my-look-" + n + ".ini");
            string of = Of(look);
            File.WriteAllText(path, of.IndexOf('\n') >= 0 ? of : SensorViewGround.Look.TopographicFile(of));
            _lookAt = 0f;
            Plugin.Log.LogInfo("Look written to " + path);
            return true;
        }
        catch (Exception e) { Plugin.LogOnce("topo-save", e); return false; }
    }

    private static string _themeOf;
    private static Theme _theme;

    /// <summary>The look itself; a file's is read once for every change of it.</summary>
    internal static Theme ThemeOf(string look)
    {
        if (look == _themeOf) return _theme;
        _themeOf = look;
        _theme = null;
        if (look.IndexOf('\n') >= 0)
        {
            var notes = new List<string>();
            _theme = TopoPaint.Read(look, "own", notes);
            foreach (string n in notes) Plugin.Log.LogWarning("Topographic look file: " + n);
        }
        return _theme ??= TopoPaint.Find(look);
    }
}
