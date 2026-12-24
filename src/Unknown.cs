using System;
using System.Collections.Generic;
using SeaPower;

namespace SensorView;

/// <summary>
/// To-do 76 (user 2026-11-09): guidance types Sensor View does not know (a seeker type or mid-course correction another mod adds)
/// get no drawing of their own - what it does know (a datalink line, the weapon itself) still draws - and the label says
/// "Sensor View does not recognise this guidance type". Each one is logged once and listed in the Problems box as a hint.
/// </summary>
internal static class Unknown
{
    private static readonly HashSet<int> _seekers = new HashSet<int>();
    private static readonly HashSet<Type> _midCourse = new HashSet<Type>();
    private static readonly List<string> _list = new List<string>();

    internal static IReadOnlyList<string> List => _list;

    /// <summary>A seeker type the game itself defines (mods can only add values by casting a number).</summary>
    internal static bool Known(AmmunitionParameters.GuidanceType g) => Enum.IsDefined(typeof(AmmunitionParameters.GuidanceType), g);

    /// <summary>
    /// The weapon's active seeker or its mid-course correction is a type Sensor View does not know (recorded once per type).
    /// Known mid-course: none, radio command, wire, datalink, and any an addon names (its GuidanceState, e.g. the Satellite addon's SATCOM).
    /// </summary>
    internal static bool Of(WeaponBase m)
    {
        AmmunitionParameters ap = m?._ap;
        if (ap == null) return false;
        bool unknown = false;
        if (m._seeker != null && m._seeker.isActive() && !Known(m._seeker._guidanceType)) { Seeker(m._seeker._guidanceType, m); unknown = true; }
        var mcc = ap._midCourseCorrection;
        if (mcc != null && !mcc.IsNone && !mcc.IsWireGuided && !mcc.IsDatalink && !mcc.IsRadioCommand && Truth.GuidanceState(m) == null)
        {
            MidCourse(mcc, m);
            unknown = true;
        }
        return unknown;
    }

    internal static void Seeker(AmmunitionParameters.GuidanceType g, WeaponBase w)
    {
        if (!_seekers.Add((int)g)) return;
        Remember(S.UnknownSeeker.F((int)g, Name(w)));
    }

    internal static void MidCourse(AmmunitionParameters.MidCourseCorrection mcc, WeaponBase w)
    {
        if (mcc == null || !_midCourse.Add(mcc.GetType())) return;
        string name;
        try { name = mcc.ToString(); } catch (System.Exception e) { Plugin.NoteOnce("guidance-name", e); name = null; }
        if (string.IsNullOrEmpty(name) || name == mcc.GetType().FullName) name = mcc.GetType().Name;
        Remember(S.UnknownMidCourse.F(name, mcc.Index, Name(w)));
    }

    private static string Name(WeaponBase w)
    {
        try { return w != null ? w.ClassNameShort : "?"; } catch (System.Exception e) { Plugin.NoteOnce("weapon-name", e); return "?"; }
    }

    private static void Remember(string what)
    {
        _list.Add(what);
        Plugin.Log.LogInfo("Sensor View does not recognise this guidance type: " + what + " - nothing drawn for it");
    }
}

internal static partial class S
{
    internal static readonly TextKey GuideUnknown = new TextKey("guide.unknown", "Sensor View does not recognise this guidance type", "weapon label");
    internal static readonly TextKey UnknownGuidance = new TextKey("problems.unknown", "Guidance type not recognised: {0}", "{0} = what it is");
    internal static readonly TextKey UnknownGuidanceDetail = new TextKey("problems.unknown.detail",
        "Another mod added it. Sensor View draws nothing for it (datalink lines and the weapon itself still show) and its label says so.");
    internal static readonly TextKey UnknownSeeker = new TextKey("problems.unknown.seeker", "seeker type {0} ({1})", "{0} = number, {1} = weapon");
    internal static readonly TextKey UnknownMidCourse = new TextKey("problems.unknown.mcc", "mid-course {0} (number {1}, {2})", "{0} = its name, {1} = number, {2} = weapon");
}
