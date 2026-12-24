using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using SensorView;

namespace SensorViewSatellite;

/// <summary>
/// Reads the parts of the Euromod Anchorchain Expansion Pack that Sensor View cannot see in the game's own objects. By name, each looked up once and on its own: what is not there (the pack, a part switched off
/// in its settings, a later version with other names) is one line in the log and answers "no" from then on.
/// </summary>
internal static class Pack
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly BepInEx.Logging.ManualLogSource _log = BepInEx.Logging.Logger.CreateLogSource("Sensor View Euromod support");
    private static readonly Dictionary<string, object> _found = new Dictionary<string, object>();

    /// <summary>Looks something up once; null (and a line in the log, when the part is there but not as it was) for good if it fails.</summary>
    private static T Once<T>(string part, Func<Assembly, T> find) where T : class
    {
        if (_found.TryGetValue(part, out object had)) return (T)had;
        T got = null;
        Assembly a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == part);
        if (a != null)
        {
            try { got = find(a) ?? throw new MissingMemberException(part + " is not built as it was"); }
            catch (Exception e) { SensorViewApi.LogError(_log, "euromod-" + part, e); }
        }
        _found[part] = got;
        return got;
    }

    /// <summary>A part of the pack that is switched off still has its classes: does it really take part in this method of the game?</summary>
    private static bool Patches(Assembly part, Type type, string method)
    {
        foreach (MethodInfo m in type.GetMethods(Any | BindingFlags.DeclaredOnly))
        {
            if (m.Name != method) continue;
            Patches p = Harmony.GetPatchInfo(m);
            if (p != null && p.Prefixes.Concat(p.Postfixes).Concat(p.Transpilers).Any(x => x.PatchMethod.DeclaringType?.Assembly == part)) return true;
        }
        return false;
    }

    // ---- decoys that fly ----

    internal static bool FliesByItself(WeaponBase w)
    {
        IDictionary active = Once("EnhancedDecoyMod", a => a.GetType("EnhancedDecoyMod.AirDecoyRegistry", true).GetField("Active", Any)?.GetValue(null) as IDictionary);
        return active != null && active.Contains(w);
    }

    // ---- missiles that carry others ----

    private sealed class Carriers { internal MethodInfo Runtime; internal PropertyInfo Carries; internal FieldInfo Left, Releases; internal readonly Dictionary<string, bool> Kinds = new Dictionary<string, bool>(); internal readonly object[] Args = new object[2]; }

    internal static bool LetAllGo(Missile m)
    {
        Carriers c = Once("MultiStageMissiles", a =>
        {
            Type run = a.GetType("MultiStageMissilesAnchorChain.MissileStageRuntime", true);
            var x = new Carriers
            {
                Runtime = a.GetType("MultiStageMissilesAnchorChain.MissileStageRegistry", true).GetMethod("TryGetRuntime", Any), Carries = run.GetProperty("CarriesSubmunitions", Any),
                Left = run.GetField("_pendingLaunchers", Any), Releases = run.GetField("_releases", Any),
            };
            return x.Runtime != null && x.Carries != null && x.Left != null && x.Releases != null ? x : null;
        });
        string kind = m._ap?._ammunitionFileName;
        if (c == null || kind == null || c.Kinds.TryGetValue(kind, out bool carries) && !carries) return false;   // (nearly every missile: known after the first look)
        c.Args[0] = m; c.Args[1] = null;
        if (!(bool)c.Runtime.Invoke(null, c.Args) || c.Args[1] == null) return false;
        if (!c.Kinds.ContainsKey(kind)) c.Kinds[kind] = (bool)c.Carries.GetValue(c.Args[1]);
        return c.Kinds[kind] && c.Releases.GetValue(c.Args[1]) != null && c.Left.GetValue(c.Args[1]) is ICollection left && left.Count == 0;
    }

    // ---- launches that tip over ----

    private sealed class Launches { internal Assembly Part; internal MethodInfo Get; internal FieldInfo Values; internal readonly Dictionary<string, SensorViewLaunch> Kinds = new Dictionary<string, SensorViewLaunch>(); }

    internal static SensorViewLaunch LaunchOf(AmmunitionParameters ap)
    {
        Launches l = Once("MissileControlMod", a =>
        {
            Type c = a.GetType("MissileControlMod.Configuration", true);
            var x = new Launches { Part = a, Get = c.GetMethod("Get", Any), Values = c.GetField("Values", Any) };
            return x.Get != null && x.Values != null ? x : null;
        });
        string kind = ap._ammunitionFileName;
        if (l == null || kind == null) return null;
        if (l.Kinds.TryGetValue(kind, out SensorViewLaunch known)) return known;
        if (!Patches(l.Part, typeof(Missile), "Container_Launch")) return null;   // (switched off; it may still come: asked again)
        SensorViewLaunch launch = null;
        try
        {
            object got = l.Get.Invoke(null, new object[] { ap }), v = got == null ? null : l.Values.GetValue(got);
            if (v != null)
            {
                object Read(string name) => (v.GetType().GetField(name, Any) ?? throw new MissingFieldException("MissileControlMod.Config", name)).GetValue(v);
                float Number(string name) => Convert.ToSingle(Read(name));
                if ((bool)Read("LaunchEnabled"))
                {
                    string profile = Read("Profile").ToString(), aim = Read("Aim").ToString();
                    launch = new SensorViewLaunch
                    {
                        Soft = profile == "SoftLaunchTurnover", KeepsMomentum = profile == "BoostedTurnover", EjectFirst = profile != "SoftLaunchTurnover" && (bool)Read("EjectBeforeTurnover"),
                        Clearance = Number("Clearance"), EjectionSpeed = Number("EjectionSpeed"), TurnRate = Number("TurnoverRate"), Tolerance = Number("Tolerance"),
                        Handoff = Number("Handoff"), MaxSeconds = Number("MaxControl"), StopsClimb = (bool)Read("StopUpwardMotion"), StopSeconds = Number("UpwardBrakeTime"), ReplacesStraight = (bool)Read("ReplaceInitial"),
                    };
                    if (aim == "FixedPitch") launch.FixedPitch = Number("TurnoverPitch"); else if (aim == "RelativePitch") launch.RelativePitch = Number("TurnoverPitch");
                }
            }
        }
        catch (Exception e) { SensorViewApi.LogError(_log, "euromod-launch-" + kind, e); launch = null; }
        return l.Kinds[kind] = launch;
    }
}
