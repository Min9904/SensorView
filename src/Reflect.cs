using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using SeaPower;
using SeaPower.Torpedo_States;
using SeapowerUI;

namespace SensorView;

/// <summary>
/// Game and mod members read by name, safely, and one check of all of them (code review 2026-11-03: "a null field just means draw
/// nothing - turn silent breakage into a visible signal"). Members the code names directly are bound at build time (a rename throws,
/// and the error is logged); the ones read by name here only turn into null, so the feature quietly draws nothing.
/// </summary>
internal static class Reflect
{
    /// <summary>
    /// A field reader, or null (logged) when this game version has no such field. Used for static fields instead of a bare
    /// AccessTools.FieldRefAccess, which throws in the class's static initialiser and so would stop the whole class (all drawing),
    /// not just the feature that reads the field.
    /// </summary>
    internal static AccessTools.FieldRef<T, F> Field<T, F>(string name)
    {
        try { return AccessTools.FieldRefAccess<T, F>(name); }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Field {typeof(T).Name}.{name} not found ({e.Message}) - the feature that reads it is off. {ErrorLog.Alike(typeof(T), name)}");
            return null;
        }
    }

    // ---- the check -------------------------------------------------------------------------------------------------------------

    private static readonly List<string> _failedPatches = new List<string>();
    private static bool _checked;

    /// <summary>
    /// Compiles the methods of a patch that Harmony calls now (not its helpers: those may have a guard and a stand-in); throws when one names a member this game no longer has. Without it such a patch goes in, and the error comes inside the game's own method each time it runs
    /// (a weapon destroyed, the map made): the game's code after it is then skipped (2026-12-24).
    /// </summary>
    internal static void Fits(Type patch)
    {
        foreach (MethodInfo m in patch.GetMethods(All))
            if (m.Name is "Prefix" or "Postfix" or "Finalizer" or "Transpiler" or "Prepare" or "TargetMethod" && !m.ContainsGenericParameters) m.MethodHandle.GetFunctionPointer();   // (compiles it; RuntimeHelpers.PrepareMethod does nothing in Unity's Mono, tried in the game)
    }

    /// <summary>A Harmony patch that could not be applied at start-up (Plugin), for the check's block.</summary>
    internal static void PatchFailed(string what) => _failedPatches.Add(what);

    /// <summary>The patches that failed at start-up (for the Problems card).</summary>
    internal static IReadOnlyList<string> FailedPatches => _failedPatches;

    private static List<(string feature, string members)> _missing;

    /// <summary>The features off because a game / mod part they read by name is missing: (feature, its missing members), worked out once.</summary>
    internal static IReadOnlyList<(string feature, string members)> MissingFeatures()
    {
        if (_missing != null) return _missing;
        var list = new List<(string, string)>();
        try
        {
            foreach (var g in Checks().Where(c => c.found == false).GroupBy(c => c.feature))
                list.Add((g.Key, string.Join(", ", g.Select(c => c.member))));
        }
        catch (Exception e) { Plugin.LogOnce("game-check-list", e); }
        _missing = list;
        return list;
    }

    /// <summary>
    /// Every member Sensor View reads by name: (feature it serves, member, found). Found is null for a mod that is not installed
    /// (not counted). Keep this list in step with the code: every Reflect.Field / AccessTools.Field / Method / TypeByName on a game or
    /// mod member belongs here.
    /// </summary>
    private static IEnumerable<(string feature, string member, bool? found)> Checks()
    {
        const string torpedoes = "Torpedo search patterns (snake / circle)";
        yield return Game(torpedoes, typeof(Torpedo), "stateMachine");
        yield return Game(torpedoes, typeof(PerformSnakeSearch), "_startSnakeSearchTime");
        yield return Game(torpedoes, typeof(PerformCircleSearch), "_circleSearchAngle");
        yield return Game(torpedoes, typeof(PerformCircleSearch), "_circleCompleted");
        yield return Game(torpedoes, typeof(PerformCircleSearch), "_circleCompletedTime");
        yield return Game("Torpedo spiral search circle", typeof(SpiralSearchDown), "_spiralTurnRate");
        yield return Game("Torpedo spiral search circle", typeof(SpiralSearchUp), "_spiralTurnRate");
        yield return Game("Wake-homer reach", typeof(Constants), "MAX_WAKEGOMING_SENSOR_RANGE");
        yield return Game("Towed sonars' Active Sonar line", typeof(TowedSystem), "_towedSensor");
        yield return Game("The game's own fires on ships (GameFx)", typeof(Compartments), "_severeFireEffects");
        yield return Game("The game's own fires on ships (GameFx)", typeof(Compartments), "_moderateFireEffects");
        yield return Game("The game's own fires on ships (GameFx)", typeof(Compartments), "_smallFireEffects");
        // ... and the inner FireEffect's particle system and playing flag (GameFx.GameFires; code read 2026-12-15 D7)
        Type fireEffect = typeof(Compartments).GetNestedType("FireEffect", BindingFlags.Public | BindingFlags.NonPublic);
        if (fireEffect == null) yield return ("The game's own fires on ships (GameFx)", "Compartments.FireEffect", false);
        else
        {
            yield return Game("The game's own fires on ships (GameFx)", fireEffect, "_fireEffectPS");
            yield return Game("The game's own fires on ships (GameFx)", fireEffect, "IsPlaying");
        }
        yield return Game("Cavitation: not twice under the water", typeof(CameraManager), "_particleCamera");
        yield return Game("Gun rounds", typeof(Projectile), "_currentPos");
        yield return Game("Gun rounds", typeof(Projectile), "_lastPos");
        yield return Game("CIWS rounds", typeof(CIWS), "_tracerPositions");
        yield return Game("CIWS rounds", typeof(CIWS), "_tracersStreamPS");
        yield return Game("CIWS rounds", typeof(CIWS), "_baseSystem");
        yield return Game("Illuminator dish aim", typeof(SensorSystem), "_mountRotatable");
        yield return Game("Fair mode: quiet contacts keep their track level", typeof(Vehicle), "_bestTrack");
        yield return Game("Mouse over the game's windows and menus", typeof(MouseControlState), "_isMouseOverNoesis");
        yield return Game("Mouse over the game's windows and menus", typeof(MouseControlState), "_isMouseOverContextMenu");
        yield return Game("Clicks on Sensor View's menu kept from the 3D world", typeof(MouseControlState), "_currentState");
        yield return Game("Bearings and error ellipses turned to the map's north", typeof(Utils), "TrueHeadingToUnityYaw");
        yield return Game("RBU depth charges' burst depth", typeof(RBU), "_detonationDepth");
        yield return Game("Laser designator spot", typeof(SensorSystemLaserDesignator), "TryDesignateTargetWithLaser");
        yield return Game("End markers: why a missile's guidance was lost", typeof(Missile), "_lastConnectionLossReason");
        yield return Game("Old settings cleaned out of the cfg", typeof(ConfigFile), "OrphanedEntries");
        yield return Game("Chaff puffs", typeof(ChaffCloud), "_clouds");
        // land fires: LandUnit._fires is a list of the game's fire type, whose fields are read too
        const string fires = "Fires on land units";
        yield return Game(fires, typeof(LandUnit), "_fires");
        Type fireType = FindField(typeof(LandUnit), "_fires") is FieldInfo ff && ff.FieldType.IsGenericType ? ff.FieldType.GetGenericArguments()[0] : null;
        if (fireType != null)
        {
            yield return Game(fires, fireType, "FireEffectGOs");
            yield return Game(fires, fireType, "System");
            yield return Game(fires, fireType, "ShouldCease");
        }

        yield return Game("QA harness: weapon systems by ammunition", typeof(ObjectBase), "_ammunitionToWeaponSystemsDictionary");
        yield return Game("QA harness: camera pitch", typeof(CameraBase), "_pivotPitchAngle");
        yield return Game("QA harness: camera heading", typeof(CameraBase), "_pivotYawAngle");
        yield return Game("QA harness: camera distance", typeof(FollowCamera), "_maxDistanceFromPivot");
        yield return Game("QA harness: mission path", typeof(Globals), "currentMissionFilePath");

        // Metric Units (speed in m/s): by type name, its assembly name is not ours to know; not installed = not counted
        Type metric = AccessTools.TypeByName("MetricUnits.Units");
        yield return ("Metric Units: speed in m/s", "MetricUnits.Units.Speed", metric == null ? (bool?)null : Has(metric, "Speed"));

        // other mods: checked only when the mod's assembly is loaded
        yield return Mod("Guided Shells: guided rounds", "GuidedShells", "GuidedShells.Api", "IsGuided");
    }

    /// <summary>Once, at the first mission start: one line when all is there, else one warning block of what is off and why.</summary>
    internal static void CheckOnce()
    {
        if (_checked) return;
        _checked = true;
        try
        {
            var missing = new List<(string feature, string member)>();
            int total = 0, skipped = 0;
            foreach (var (feature, member, found) in Checks())
            {
                if (found == null) { skipped++; continue; }
                total++;
                if (found == false) missing.Add((feature, member));
            }
            string mods = skipped > 0 ? $" ({skipped} for mods not installed not checked)" : "";
            if (missing.Count == 0 && _failedPatches.Count == 0)
            {
                Plugin.Log.LogInfo($"Game check: all {total} game and mod parts Sensor View reads by name are there{mods}.");
                return;
            }
            var lines = new List<string>();
            if (missing.Count > 0)
            {
                lines.Add($"Game check: {missing.Count} of {total} game / mod parts Sensor View reads by name are missing (renamed by a game or " +
                          $"mod update?){mods}. These features are off:");
                foreach (var g in missing.GroupBy(x => x.feature))
                {
                    lines.Add("    " + g.Key + ": " + string.Join(", ", g.Select(x => x.member)));
                    foreach (var x in g) if (_alike.TryGetValue(x.member, out string like)) lines.Add($"        {x.member}: {like}");
                }
            }
            if (_failedPatches.Count > 0)
            {
                lines.Add($"Game check: {_failedPatches.Count} patch(es) failed at start-up (details above in the log):");
                foreach (string p in _failedPatches) lines.Add("    " + p);
            }
            Plugin.Log.LogWarning(string.Join(System.Environment.NewLine, lines) + ErrorLog.Versions());
        }
        catch (Exception e) { Plugin.LogOnce("game-check", e); }
    }

    private static readonly Dictionary<string, string> _alike = new Dictionary<string, string>();

    private static (string, string, bool?) Game(string feature, Type t, string member)
    {
        bool there = Has(t, member);
        if (!there) _alike[t.Name + "." + member] = ErrorLog.Alike(t, member);
        return (feature, t.Name + "." + member, there);
    }

    private static (string, string, bool?) Mod(string feature, string assembly, string typeName, string member)
    {
        bool loaded = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == assembly);
        if (!loaded) return (feature, typeName + "." + member, null);
        Type t = AccessTools.TypeByName(typeName);
        return (feature, typeName + "." + member, t != null && Has(t, member));
    }

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>A field, property or method of that name on the type or a base type (plain reflection: no Harmony warnings).</summary>
    private static bool Has(Type t, string member)
    {
        try
        {
            for (Type c = t; c != null; c = c.BaseType)
            {
                if (c.GetField(member, All) != null || c.GetProperty(member, All) != null) return true;
                if (c.GetMethods(All).Any(m => m.Name == member)) return true;
            }
        }
        catch (Exception e) { Plugin.LogOnce("game-check-" + t.Name + "." + member, e); }
        return false;
    }

    private static FieldInfo FindField(Type t, string name)
    {
        for (Type c = t; c != null; c = c.BaseType)
            if (c.GetField(name, All) is FieldInfo f) return f;
        return null;
    }
}
