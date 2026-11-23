using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Display units (to-do 69, user 2026-11-05: "have etc tab to change the units"). Everything inside Sensor View stays in the game's
/// units (nm / ft / kts) - this only changes what is shown. [Display] Units: Auto (metric while the Metric Units mod 3806714186 runs,
/// with its speed unit; else the game's imperial), Imperial, Metric; [Display] MetricSpeed: km/h or m/s.
/// Text drawn in the view (labels, notes, ring labels, end markers, extension panels) goes through <see cref="Convert"/> in TextGL:
/// "12kts", "3.5 nm", "100-300ft", "1.2/3.0 nm" become metric with the same number of decimals. Menu sliders use <see cref="Factor"/>
/// and <see cref="Relabel"/>.
/// </summary>
internal static class Units
{
    internal enum Mode { Auto, Imperial, Metric }
    internal enum SpeedUnit { KilometresPerHour, MetresPerSecond }
    internal enum Q { None, Distance, Height, Speed }

    private static int _frame = -1;
    private static bool _metric, _ms;
    private static int _state = -1;
    /// <summary>Goes up when the shown units change (caches keyed on it).</summary>
    internal static int Version;

    private static bool _modLooked;
    private static FieldInfo _modSpeed;
    private static Type _modUnits;

    /// <summary>Metric now (worked out once a frame).</summary>
    internal static bool Metric { get { Refresh(); return _metric; } }

    private static bool SpeedMs { get { Refresh(); return _ms; } }

    private static void Refresh()
    {
        if (_frame == Time.frameCount) return;
        _frame = Time.frameCount;
        Mode m = Plugin.UnitsMode != null ? Plugin.UnitsMode.Value : Mode.Auto;
        bool metric, ms = Plugin.MetricSpeed != null && Plugin.MetricSpeed.Value == SpeedUnit.MetresPerSecond;
        if (m == Mode.Auto)
        {
            bool modMs = false;
            metric = Plugin.CompatMetricUnits.Value && MetricUnitsMod(out modMs);
            if (metric) ms = modMs;
        }
        else metric = m == Mode.Metric;
        int state = (metric ? 1 : 0) | (ms ? 2 : 0);
        if (state != _state) { _state = state; _metric = metric; _ms = ms; Version++; _cache.Clear(); }
    }

    /// <summary>The Metric Units mod is loaded (its public static MetricUnits.Units.Speed says m/s or km/h).</summary>
    private static bool MetricUnitsMod(out bool ms)
    {
        ms = false;
        try
        {
            if (!_modLooked)
            {
                _modLooked = true;
                _modUnits = AccessTools.TypeByName("MetricUnits.Units");
                _modSpeed = _modUnits?.GetField("Speed", BindingFlags.Public | BindingFlags.Static);
            }
            if (_modUnits == null) return false;
            object v = _modSpeed?.GetValue(null);
            ms = v != null && v.ToString() == "MetresPerSecond";
            return true;
        }
        catch (Exception e) { Plugin.LogOnce("metric-units-mod", e); return false; }
    }

    // ---- numbers ----

    /// <summary>Shown per game unit: 1 imperial; metric nm -> km 1.852, ft -> m 0.3048, kts -> km/h 1.852 or m/s 0.5144.</summary>
    internal static float Factor(Q q)
    {
        if (!Metric) return 1f;
        switch (q)
        {
            case Q.Distance: return 1.852f;
            case Q.Height: return 0.3048f;
            case Q.Speed: return SpeedMs ? 0.514444f : 1.852f;
            default: return 1f;
        }
    }

    internal static string Unit(Q q)
    {
        bool m = Metric;
        switch (q)
        {
            case Q.Distance: return m ? "km" : "nm";
            case Q.Height: return m ? "m" : "ft";
            case Q.Speed: return m ? (SpeedMs ? "m/s" : "km/h") : "kts";
            default: return "";
        }
    }

    /// <summary>A menu row's text with its unit word swapped: "(nm" -> "(km", "(ft)" -> "(m)", "(kts)" -> "(km/h)".</summary>
    internal static string Relabel(string s)
    {
        if (string.IsNullOrEmpty(s) || !Metric) return s;
        return _relabel.Replace(s, mm => mm.Groups[1].Value + UnitOf(mm.Groups[2].Value) + mm.Groups[3].Value);
    }

    private static readonly Regex _relabel = new Regex(@"(\()(nm|ft|kts|kt)(\b)", RegexOptions.CultureInvariant);

    // ---- text ----

    private static readonly Dictionary<string, string> _cache = new Dictionary<string, string>();
    // a number (sign allowed), optionally a range / pair "-n" or "/n", then the unit word: 12kts, +3 kts, 3.5 nm, 100-300ft, 1.2/3.0 nm
    private static readonly Regex _num = new Regex(@"(?<![\d.])([+\-]?\d+(?:\.\d+)?)(?:([\-/])(\d+(?:\.\d+)?))?(\s?)(knots|kts|kt|nm|ft)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Text with every "number unit" in game units turned into the shown units (unchanged while imperial).</summary>
    internal static string Convert(string text)
    {
        if (string.IsNullOrEmpty(text) || !Metric) return text;
        if (_cache.TryGetValue(text, out string done)) return done;
        string r = text.IndexOfAny(_unitStart) < 0 ? text : _num.Replace(text, One);
        if (_cache.Count > 4000) _cache.Clear();
        _cache[text] = r;
        return r;
    }

    private static readonly char[] _unitStart = { 'n', 'f', 'k' };

    private static string One(Match m)
    {
        string unit = m.Groups[5].Value;
        float f = FactorOf(unit);
        string a = Scale(m.Groups[1].Value, f);
        string b = m.Groups[3].Success && m.Groups[3].Length > 0 ? m.Groups[2].Value + Scale(m.Groups[3].Value, f) : "";
        string sep = m.Groups[4].Value;
        string u = UnitOf(unit);
        return a + b + sep + u;
    }

    private static float FactorOf(string unit) => unit == "nm" ? Factor(Q.Distance) : unit == "ft" ? Factor(Q.Height) : Factor(Q.Speed);

    private static string UnitOf(string unit) => unit == "nm" ? Unit(Q.Distance) : unit == "ft" ? Unit(Q.Height) : Unit(Q.Speed);

    /// <summary>The number times f, with as many decimals as it had (a sign kept: "+12" stays signed).</summary>
    private static string Scale(string s, float f)
    {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return s;
        int dot = s.IndexOf('.');
        int dec = dot < 0 ? 0 : s.Length - dot - 1;
        string o = (v * f).ToString("F" + dec, CultureInfo.InvariantCulture);
        if (s.StartsWith("+") && !o.StartsWith("-")) o = "+" + o;
        if (o == "-0" || o.StartsWith("-0") && float.TryParse(o, NumberStyles.Float, CultureInfo.InvariantCulture, out float z) && z == 0f) o = o.Substring(1);
        return o;
    }
}
