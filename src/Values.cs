using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The numbers and colours Sensor View uses that are a matter of taste, in a file (user 2026-12-24, to-do 151: "make all values read from a file rather in code"):
/// BepInEx/config/local.sensorview.values.cfg. Each lives in a field beside the code that uses it; what stands there is its standard, here it gets its name, range and explanation. The file is read at the
/// start and again whenever it has changed. A few have a row in the options menu too: that is the same entry. Not in the file: what the game itself uses (GameNumbers), how finely shapes are cut, how a model's
/// shape is read, the options menu's own layout.
/// </summary>
internal static class Values
{
    internal static ConfigEntry<float> TextSize, UnknownAirHeight, TrailStays, TrailCrowd, WakeDot, SmokeStays;
    internal static ConfigEntry<string> SmokeColour;   // (these have a row in the menu)

    private static ConfigFile _file;
    private static readonly List<Action> _read = new List<Action>();
    private static readonly List<ConfigEntryBase> _entries = new List<ConfigEntryBase>();
    private static DateTime _stamp;
    private static float _lookAt;

    internal static string FilePath => _file?.ConfigFilePath;

    internal static void Init()
    {
        string path = Path.Combine(BepInEx.Paths.ConfigPath, Entry.Guid + ".values.cfg");   // (not in the mod's folder, which an update replaces)
        ReadUntouched(path);
        _file = new ConfigFile(path, true) { SaveOnConfigSet = false };
        const float nm = Runner.UnitsPerNm, metre = 1f / GameNumbers.MetresPerUnit;

        // (the first and the third can only be lowered: more would show what your side does not know)
        Num("Contacts", "ExactForSeconds", () => (float)Runner.PreciseHoldSeconds, v => Runner.PreciseHoldSeconds = v, 0f, 10f, "Game seconds a contact stays at its exact place after the last look of a sensor that had a fix on it. Fair modes. It can only be shortened: longer would show more than your side knows.");
        UnknownAirHeight = Num("Contacts", "UnknownAirHeightFeet", () => Runner.MapAirFeet, Runner.SetUnknownHeight, 100f, 60000f, "How high another side's aircraft or missile is drawn while nobody has measured its height (feet). Also in the options menu.");
        Num("Contacts", "ModelOnlyMissilesWithinNm", () => Runner.NearbyModelUnits / nm, v => Runner.NearbyModelUnits = v * nm, 0f, 5f, "Fair modes: missiles your side has no track of are drawn, as their model only, this near to the camera (nautical miles). It can only be lowered: more would show more than the game does.");
        Num("Contacts", "NoLinkAfterSeconds", () => (float)Runner.NoLinkGraceSeconds, v => Runner.NoLinkGraceSeconds = v, 0f, 60f, "Game seconds without a link before a weapon's label says NO LINK. The game drops links for a frame or two: at 0 the text flashes.");
        Num("Contacts", "CarryOnSeconds", () => (float)Runner.GlideMaxSeconds, v => Runner.GlideMaxSeconds = v, 0f, 120f, "Game seconds a contact is carried on along its course while the game's map does not update it.");
        Num("Contacts", "GlideSeconds", () => Runner.GlideSeconds, v => Runner.GlideSeconds = v, 0.05f, 10f, "Real seconds in which it glides over to a new place on the map.");
        Num("Contacts", "EstimatedRingSize", () => Looks.UncertainRingScale, v => Looks.UncertainRingScale = v, 1f, 5f, "Strict: the ring round a contact at an estimated place, in symbol sizes.");
        Tint("Contacts", "EstimatedRingColour", () => Looks.UncertainRingColor, v => Looks.UncertainRingColor = v, "Its colour.");

        TrailStays = Num("Trails", "StaysAfterSeconds", () => Trails.AfterSeconds, v => Trails.AfterSeconds = v, 0f, 60f, "Real seconds a trail stays, fading out, after its unit or weapon is gone. Also in the options menu.");
        TrailCrowd = Num("Trails", "ShortenFrom", () => Trails.Crowd, v => Trails.Crowd = v, 1f, 50f, "So many trails side by side keep their whole length; with more all of them get shorter. Also in the options menu.");
        Num("Trails", "CrowdSquarePixels", () => Trails.CrowdCell, v => Trails.CrowdCell = v, 16f, 400f, "How close together counts as side by side: the size of the squares the screen is counted in.");

        TextSize = Num("Labels", "TextSize", () => TextGL.MainSize, v => TextGL.MainSize = Mathf.RoundToInt(v), 8f, 32f, "Size of the labels' text and symbols in the view in the world (pixels). The map has its own. Also in the options menu.");
        Num("Labels", "JoinWithinPixels", () => Runner.JoinPixels, v => Runner.JoinPixels = v, 0f, 200f, "With [Display] EveryLabel: like missiles this close together on the screen share a label. The map has its own.");
        Num("Labels", "GrowAfterSeconds", () => LabelField.GrowAfter, v => LabelField.GrowAfter = v, 0f, 10f, "Real seconds there has to be room before a label shows more (the map, and EveryLabel).");
        Num("Labels", "GapPixels", () => LabelField.Gap, v => LabelField.Gap = v, 0f, 40f, "Pixels between a symbol and its label (the map, and EveryLabel).");
        Num("Labels", "UnitsJoinAt", () => SymbolStacks.Touch, v => SymbolStacks.Touch = v, 0.5f, 10f, "Group units: symbols closer than this many half symbols share a label.");
        Num("Labels", "UnitsPartAt", () => SymbolStacks.Part, v => SymbolStacks.Part = v, 1f, 5f, "Group units: they part again at this many times that distance.");
        Num("Labels", "SalvoJoinDegrees", () => Degrees(SalvoGroups.JoinCourse), v => SalvoGroups.JoinCourse = Mathf.Cos(v * Mathf.Deg2Rad), 0f, 180f, "Group munitions: missiles whose courses differ less than this join.");
        Num("Labels", "SalvoPartDegrees", () => Degrees(SalvoGroups.SplitCourse), v => SalvoGroups.SplitCourse = Mathf.Cos(v * Mathf.Deg2Rad), 0f, 180f, "Group munitions: they part again when their courses differ more than this.");
        Num("Labels", "SalvoPartAt", () => SalvoGroups.SplitScale, v => SalvoGroups.SplitScale = v, 1f, 5f, "Group munitions: they part again at this many times the distance of Group within (options menu).");
        Num("Labels", "SalvoCloseNm", () => SalvoGroups.CloseUnits / nm, v => SalvoGroups.CloseUnits = v * nm, 0f, 5f, "Group munitions: missiles this close to each other in the world (nautical miles) join a little sooner ...");
        Num("Labels", "SalvoCloseJoinAt", () => SalvoGroups.CloseJoinScale, v => SalvoGroups.CloseJoinScale = v, 1f, 5f, "... at this many times the distance of Group within.");

        Num("Beams", "CiwsBeamStaysSeconds", () => Scene.CiwsBeamHoldReal, v => Scene.CiwsBeamHoldReal = v, 0f, 30f, "Real seconds a CIWS radar beam stays between bursts.");
        Num("Beams", "DishBeamStaysSeconds", () => Scene.BeamHoldSeconds, v => Scene.BeamHoldSeconds = v, 0f, 30f, "Seconds an illuminator's beam stays after the lock is gone.");
        Num("Beams", "DashSpeedPixels", () => Scene.FlowPixelsPerSecond, v => Scene.FlowPixelsPerSecond = v, 0f, 200f, "How fast the dashes of a guidance line move (pixels a second).");

        Num("Effects", "CavitationWithinNm", () => Scene.CavitationRangeUnits / nm, v => Scene.CavitationRangeUnits = v * nm, 0.1f, 500f, "Cavitation on Nearby: only this near to the selected or followed unit (nautical miles).");
        Num("Effects", "PropellerMetres", () => Scene.DefaultPropRadius / metre, v => Scene.DefaultPropRadius = v * metre, 0.2f, 6f, "Half a propeller's width for cavitation, when the game's model has no propeller of its own.");
        WakeDot = Num("Effects", "WakeDotPixels", () => Looks.WakeDotPx, v => Looks.WakeDotPx = v, 0.5f, 20f, "Size of the dots of ship wakes, in the view and on the map. The game's map: 2.9. Also in the options menu.");
        SmokeStays = Num("Effects", "SmokeSeconds", () => Explosions.SmokeSeconds, v => Explosions.SmokeSeconds = v, 0.1f, 60f, "Smoke puff where a gun or CIWS round ends in the air or on land: real seconds it stays. Also in the options menu.");
        Num("Effects", "SmokeMetres", () => Explosions.PuffRadius / metre, v => Explosions.PuffRadius = v * metre, 0.1f, 100f, "Its radius.");
        Num("Effects", "SmokeOpacity", () => Explosions.SmokeOpacity, v => Explosions.SmokeOpacity = v, 0f, 1f, "Its opacity at the start.");
        SmokeColour = Tint("Effects", "SmokeColour", () => Explosions.SmokeColor, v => Explosions.SmokeColor = v, "Its colour. Also in the options menu.");
        Num("Effects", "RoundSplashMetres", () => Explosions.RoundSplash / metre, v => Explosions.RoundSplash = v * metre, 0.1f, 100f, "Radius of the splash where such a round meets the sea.");
        Num("Effects", "HitFlashMetres", () => Explosions.HitFlash / metre, v => Explosions.HitFlash = v * metre, 0.1f, 100f, "Radius of the flash where a round hits an aircraft or missile.");
        Num("Effects", "KillFlashMetres", () => Explosions.KillBurst / metre, v => Explosions.KillBurst = v * metre, 0.1f, 200f, "Radius of the flash when CIWS destroys its target.");
        Tint("Effects", "FlareColour", () => Looks.FlareColor, v => Looks.FlareColor = v, "Flares.");

        Num("Models", "DecoyModelOpacity", () => Models.GlowOpacity, v => Models.GlowOpacity = v, 0f, 1f, "Opacity of the glowing models of decoys and towed gear.");
        Num("Models", "DecoyModelMinPixels", () => Models.GlowMinPixels, v => Models.GlowMinPixels = v, 1f, 100f, "They are not drawn when smaller than this on the screen.");
        Num("Models", "LandSiteTexture", () => Models.SiteTexture, v => Models.SiteTexture = v, 0f, 1f, "Detailed land sites: how much of a building's texture shows over its side's colour.");
        Num("Models", "LandSiteSideColour", () => Models.SiteSide, v => Models.SiteSide = v, 0f, 1f, "Detailed land sites: how far buildings and fences lean to their side's colour.");

        Ramp("Terrain", "ClassicLand", () => Terrain.LandRamp, v => Terrain.LandRamp = v, "Terrain on Classic: height in metres and its colour, from low to high; between two they blend.");
        Ramp("Terrain", "ClassicSea", () => Terrain.SeaRamp, v => Terrain.SeaRamp = v, "The same for the sea bed: depth in metres and its colour.");
        List("Terrain", "SteppedLandMetres", () => TerrainMath.LandBands, v => TerrainMath.LandBands = v, 2, "Stepped height bands: where a new step begins on land (metres). Takes a new mission.");
        List("Terrain", "SteppedSeaMetres", () => TerrainMath.SeaBands, v => TerrainMath.SeaBands = v, 2, "The same under water. Takes a new mission.");
        List("Terrain", "SeaContoursFeet", () => TerrainMath.SeaContoursFt, v => TerrainMath.SeaContoursFt = v, 1, "Depths of the contour lines on the sea bed. Takes a new mission.");
        List("Terrain", "GridStepsNm", () => Scene.GridNm, v => Scene.GridNm = v, 1, "Sea grid: the spacings it chooses from by zoom (nautical miles).");

        Tint("MainButton", "On", () => Runner.ButtonOn, v => Runner.ButtonOn = v, "Background of the main button while Sensor View is on.");
        Tint("MainButton", "Off", () => Runner.ButtonOff, v => Runner.ButtonOff = v, "Background while it is off, and of the gear and the arrow.");
        Tint("MainButton", "TextOn", () => Runner.ButtonTextOn, v => Runner.ButtonTextOn = v, "Its text while on.");
        Tint("MainButton", "TextOff", () => Runner.ButtonTextOff, v => Runner.ButtonTextOff = v, "Its text while off.");
        Tint("MainButton", "Signs", () => Runner.ButtonSigns, v => Runner.ButtonSigns = v, "The gear and the arrow.");
        Tint("MainButton", "Hint", () => Runner.ButtonHint, v => Runner.ButtonHint = v, "The line of text below the button, and the ! for a hint.");
        Tint("MainButton", "Fault", () => Runner.ButtonFault, v => Runner.ButtonFault = v, "The ! when something is broken.");

        _file.SaveOnConfigSet = true;
        try { _file.Save(); } catch (Exception e) { Plugin.LogOnce("values-save", e); }
        _stamp = Stamp();
    }

    /// <summary>While the options menu writes many settings: one write at the end.</summary>
    internal static void SetSaveOnSet(bool on) { if (_file != null) _file.SaveOnConfigSet = on; }

    internal static void Save() => _file?.Save();
    internal static bool Owns(ConfigEntryBase e) => e != null && ReferenceEquals(e.ConfigFile, _file);

    /// <summary>Every value back to its standard, in the file too (user 2026-12-24: "better have a button to reset config file to defaults").</summary>
    internal static void Reset()
    {
        if (_file == null) return;
        bool save = _file.SaveOnConfigSet;
        _file.SaveOnConfigSet = false;
        try { foreach (ConfigEntryBase e in _entries) e.BoxedValue = e.DefaultValue; }
        finally { _file.SaveOnConfigSet = save; }
        _file.Save();
    }

    /// <summary>Every two seconds: has the file changed? Then it counts from now on (each frame, Runner.Update).</summary>
    internal static void Watch()
    {
        if (_file == null || !_file.SaveOnConfigSet || Time.unscaledTime < _lookAt) return;
        _lookAt = Time.unscaledTime + 2f;
        DateTime now = Stamp();
        if (now == _stamp) return;
        _stamp = now;
        try { _file.Reload(); }
        catch (Exception e) { Plugin.LogOnce("values-read", e); return; }   // (being written just now: looked at again when it changes next)
        foreach (Action read in _read) read();
    }

    private static DateTime Stamp()
    {
        try { return File.GetLastWriteTimeUtc(_file.ConfigFilePath); }
        catch (Exception) { return default; }
    }

    private static readonly HashSet<string> _untouched = new HashSet<string>();

    /// <summary>
    /// The file has every value written out, so after an update an old standard would look like the user's choice. BepInEx notes the standard of that time above each value ("# Default value: 10"): what still
    /// equals it was never changed and goes along with the new standard (Bind).
    /// </summary>
    private static void ReadUntouched(string path)
    {
        const string note = "# Default value:";
        _untouched.Clear();
        try
        {
            if (!File.Exists(path)) return;
            string section = "", standard = null;
            foreach (string l in File.ReadAllLines(path))
            {
                string t = l.Trim();
                int eq = t.IndexOf('=');
                if (t.StartsWith("[") && t.EndsWith("]")) section = t.Substring(1, t.Length - 2);
                else if (t.StartsWith(note)) standard = t.Substring(note.Length).Trim();
                else if (!t.StartsWith("#") && eq > 0)
                {
                    if (standard != null && t.Substring(eq + 1).Trim() == standard) _untouched.Add(section + "." + t.Substring(0, eq).Trim());
                    standard = null;
                }
            }
        }
        catch (Exception e) { Plugin.LogOnce("values-standards", e); }
    }

    // ---- one value ----

    /// <summary>Binds an entry to its field. An entry at its standard leaves the field alone at the start, so that the standard is to the bit what stands in the code.</summary>
    private static ConfigEntry<T> Bind<T>(string section, string key, T standard, ConfigDescription text, Action<T> set)
    {
        ConfigEntry<T> e = _file.Bind(section, key, standard, text);
        // (never changed by the user, and this version has another standard: that one)
        if (_untouched.Contains(section + "." + key) && !Equals(e.Value, standard)) e.Value = standard;
        T last = standard;
        void Read()
        {
            if (Equals(e.Value, last)) return;
            last = e.Value;
            try { set(e.Value); } catch (Exception x) { Plugin.LogOnce("value-" + section + "." + key, x); }
        }
        Read();
        e.SettingChanged += (s, a) => Read();
        _read.Add(Read);
        _entries.Add(e);
        return e;
    }

    private static ConfigEntry<float> Num(string section, string key, Func<float> get, Action<float> set, float min, float max, string help)
    {
        float standard = (float)Math.Round(get(), 4);
        return Bind(section, key, standard, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)), v => { if (!float.IsNaN(v)) set(v); });
    }

    private static float Degrees(float cosine) => (float)Math.Round(Mathf.Acos(cosine) * Mathf.Rad2Deg, 1);

    private static ConfigEntry<string> Tint(string section, string key, Func<Color> get, Action<Color> set, string help)
    {
        Color own = get();
        string standard = Hex(own);
        return Bind(section, key, standard, new ConfigDescription(help + " Hex RRGGBB or RRGGBBAA."), v => set(Same(v, standard) ? own : Colour(v) ?? Bad(section, key, v, own)));
    }

    private static void List(string section, string key, Func<float[]> get, Action<float[]> set, int least, string help)
    {
        float[] own = get();
        string standard = string.Join(", ", own.Select(Text));
        Bind(section, key, standard, new ConfigDescription(help + " Rising numbers with commas between."), v => set(Same(v, standard) ? own : Numbers(v, least) ?? Bad(section, key, v, own)));
    }

    private static void Ramp(string section, string key, Func<(float m, Color c)[]> get, Action<(float m, Color c)[]> set, string help)
    {
        (float m, Color c)[] own = get();
        string standard = string.Join(", ", own.Select(s => Text(s.m) + " " + Hex(s.c)));
        Bind(section, key, standard, new ConfigDescription(help), v => set(Same(v, standard) ? own : Steps(v) ?? Bad(section, key, v, own)));
    }

    private static T Bad<T>(string section, string key, string text, T own)
    {
        Plugin.Log.LogWarning($"{Path.GetFileName(FilePath)}: [{section}] {key} = '{text}' cannot be read, the standard is used.");
        return own;
    }

    private static bool Same(string a, string b) => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);
    private static string Text(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    private static string Hex(Color c) => c.a >= 0.999f ? ColorUtility.ToHtmlStringRGB(c) : ColorUtility.ToHtmlStringRGBA(c);
    private static Color? Colour(string t) => ColorUtility.TryParseHtmlString("#" + (t ?? "").Trim().TrimStart('#'), out Color c) ? c : (Color?)null;
    private static bool Number(string t, out float v) => float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

    private static float[] Numbers(string text, int least)
    {
        var all = new List<float>();
        foreach (string t in (text ?? "").Split(','))
        {
            if (!Number(t.Trim(), out float v) || v < 0f || least == 1 && v == 0f || all.Count > 0 && v <= all[all.Count - 1]) return null;
            all.Add(v);
        }
        return all.Count >= least ? all.ToArray() : null;
    }

    private static (float m, Color c)[] Steps(string text)
    {
        var all = new List<(float m, Color c)>();
        foreach (string t in (text ?? "").Split(','))
        {
            string[] two = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (two.Length != 2 || !Number(two[0], out float m) || !(Colour(two[1]) is Color c) || all.Count > 0 && m <= all[all.Count - 1].m) return null;
            all.Add((m, c));
        }
        return all.Count > 0 ? all.ToArray() : null;
    }
}
