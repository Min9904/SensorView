using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MapControl;
using SeaPower;
using SeaPower.LiveMap;
using SeapowerUI;
using SeapowerUI.ViewModels;
using SensorView;

namespace SensorViewMap;

/// <summary>
/// The parts of the game's map this mod finds by name, looked for once at the start: what a game update has renamed stands in the log and in Sensor View's Problems card, instead of a piece of
/// the map quietly missing (2026-12-24). Every name read from the game as a text belongs in Check.
/// </summary>
internal static class Parts
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Compiles the methods of a patch that Harmony calls now; throws when one names a member this game no longer has (as Sensor View's Reflect.Fits: else the error comes inside the game's own method).</summary>
    internal static void Fits(Type patch)
    {
        foreach (MethodInfo m in patch.GetMethods(All))
            if (m.Name is "Prefix" or "Postfix" or "Finalizer" or "Transpiler" or "Prepare" or "TargetMethod" && !m.ContainsGenericParameters) m.MethodHandle.GetFunctionPointer();   // (compiles it; RuntimeHelpers.PrepareMethod does nothing in Unity's Mono)
    }

    internal static void Report(string title, string detail)
    {
        try { SensorViewApi.ReportProblem("addon.map", "Map: " + title, detail, true); }
        catch (Exception e) { Mod.LogOnce("report", e); }
    }

    internal static void Check()
    {
        try
        {
            var gone = new List<(string what, string name)>();
            int all = 0;
            foreach (var (what, name, there) in Names()) { all++; if (!there) gone.Add((what, name)); }
            if (gone.Count == 0) { Mod.Log.LogInfo($"Game check: all {all} parts of the game's map found by name are there."); return; }
            foreach (var g in gone.GroupBy(x => x.what))
            {
                string names = string.Join(", ", g.Select(x => x.name));
                Mod.Log.LogWarning($"Game check: {g.Key}: not in this game: {names}" + string.Concat(g.Select(x => "\n    " + x.name + ": " + Like(x.name))));
                Report(g.Key + " (off or incomplete after a game update)", "Not found by name: " + names);
            }
        }
        catch (Exception e)
        {
            Mod.LogOnce("game-check", e);
            Report("the game's map code has changed", e.GetBaseException().Message);
        }
    }

    private static IEnumerable<(string what, string name, bool there)> Names()
    {
        Assembly game = typeof(SceneMapViewModel).Assembly;
        // the order the game waits for (its class is not public: Orders.Get)
        const string aim = "Preview of an attack";
        const string state = "SeapowerUI.ViewModels.AttackingState";
        Type attack = game.GetType(state), spread = game.GetType(state + "+TorpedoSpreadPreview");
        yield return (aim, "AttackingState", attack != null);
        yield return (aim, "TorpedoSpreadPreview", spread != null);
        if (attack != null)
            foreach (string n in new[] { "Source", "Ammo", "_previewTarget", "_bearingPreviewMousePosition", "_bearingPreviewOverMap", "MinRangeInLat", "MaxRangeInLat", "NoEscapeRangeInLat",
                "IsBearingPreviewVisible", "IsBearingPreviewInvalid", "IsTargetPreviewInvalid", "BearingValidTransitLine", "BearingInvalidTransitLine", "AdditionalTorpedoPreviews",
                "BearingActivationPosition", "BearingActivationDistanceText", "BearingActivationTimeText", "IsBearingActivationTimeVisible" }.Concat(Orders._areaLines).Concat(_circle))
                yield return (aim, "AttackingState." + n, Has(attack, n));
        if (spread != null)
            foreach (string n in new[] { "BearingValidTransitLine" }.Concat(Orders._areaLines).Concat(_circle)) yield return (aim, "TorpedoSpreadPreview." + n, Has(spread, n));
        const string mouse = "Mouse on the map";
        yield return (mouse, "DefaultInteractionState", game.GetType("SeapowerUI.ViewModels.DefaultInteractionState") != null);
        yield return (mouse, "UnitSelectedState", game.GetType("SeapowerUI.ViewModels.UnitSelectedState") != null);
        yield return ("Courses drawn once, not twice", "BehavioursViewModel.PathSource", game.GetType("SeapowerUI.BehavioursViewModel+PathSource") != null);
        yield return Of("Tilting the map", typeof(ViewTransform), "MapToViewMatrix");
        yield return Of("Tilting the map", typeof(ViewTransform), "ViewToMapMatrix");
        yield return Of("Tilting the map", typeof(MapBase), "UpdateTransform");
        yield return Of("Tilting the map", typeof(MapGraticule), "OnViewportChanged");
        yield return Of("The map's own windows", typeof(SceneMapViewModel), "Update");
        yield return Of("The map's own windows", typeof(Window), "MarkUserPositioned");
        yield return Of("Aiming on the map", typeof(MapInstance), "View");
        yield return Of("Attack orders on undetected units", typeof(MapUnitViewModel), "<Unit>k__BackingField");
        yield return Of("Attack orders on undetected units", typeof(Vehicle), "<Identified>k__BackingField");
        yield return Of("Attack orders on undetected units", typeof(Vehicle), "<UnitTaskforce>k__BackingField");
        yield return Of("Attack orders on undetected units", typeof(AI), "_baseObject");
        yield return Of("Guiding past sensor range", typeof(Missile), "CheckRadioConnection");
        yield return Of("Guiding past sensor range", typeof(WeaponSystemLauncher), "CalculateHorizon");
        yield return Of("Night colours", typeof(SceneMapViewModel), "_palette");
        yield return Of("Night colours", typeof(MapPalette), "<Setting>k__BackingField");
        yield return Of("Ground as in the game", typeof(AutogenParameters), "_GeoTerrainParameters");
        yield return Of("Ground of the map", typeof(TerrainManager), "LCCDataLock");
    }

    private static readonly string[] _circle = { "IsBearingCircleVisible", "BearingCircleCenter", "BearingCircleRadiusInLat" };

    private static string Like(string name)
    {
        int dot = name.LastIndexOf('.');
        Type t = dot < 0 ? null : typeof(SceneMapViewModel).Assembly.GetTypes().FirstOrDefault(x => x.Name == name.Substring(0, dot));
        return t != null ? SensorViewApi.MembersLike(t, name.Substring(dot + 1)) : "the class is gone";
    }

    private static (string, string, bool) Of(string what, Type t, string member) => (what, t.Name + "." + member, Has(t, member));

    /// <summary>A field, property or method of that name, on the type or one it is made from.</summary>
    private static bool Has(Type t, string member)
    {
        for (Type c = t; c != null; c = c.BaseType)
            if (c.GetMember(member, All).Length > 0) return true;
        return false;
    }
}
