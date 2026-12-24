using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;
using SeaPower;
using SeapowerUI;
using SensorView;
using UniRx;

namespace SensorViewMap;

/// <summary>
/// Cheat only (user 2026-12-24, to-do 167: "SV cheat mode allows targeting unseen enemy by default with option to bypass sensor range"): attack orders on units your side has not found, and as an
/// option without regard to what the shooter's sensors reach. The order goes the game's own way (AttackingState, with its salvo, formation and "wrong target" answers): it only gets a map entry
/// made for the moment, one the game's map never sees, so the target stays as unknown to your side as it was. Then two things the game asks of a target are answered here, for these orders
/// only: that somebody holds it (EngageTask._ignoreIfUndetected, the game's own switch) and that the crew has worked on it (AI.IsProcessed).
/// </summary>
internal static class Unseen
{
    /// <summary>Allowed now: never in Fair, Strict, or Custom without undetected units.</summary>
    internal static bool On => SensorViewApi.ShowsEverything && Rows.UnseenTargets?.Value == true;
    private static bool Far => SensorViewApi.ShowsEverything && Rows.PastSensors?.Value == true;

    // orders given: who at whom
    private static readonly HashSet<(ObjectBase, ObjectBase)> _unseen = new HashSet<(ObjectBase, ObjectBase)>(), _far = new HashSet<(ObjectBase, ObjectBase)>();
    private static ObjectBase _aimer, _aimedAt;      // being aimed now

    internal static readonly FieldInfo UnitOf = AccessTools.Field(typeof(MapUnitViewModel), "<Unit>k__BackingField"), Identified = AccessTools.Field(typeof(Vehicle), "<Identified>k__BackingField"),
        Side = AccessTools.Field(typeof(Vehicle), "<UnitTaskforce>k__BackingField");
    private static MapUnitViewModel _entry;
    private static ObjectBase _entryOf;

    private static bool Known(ObjectBase o) => o.GetMapVehicle(Globals._playerTaskforce) != null;

    /// <summary>A map entry for an attack on a unit the game's map does not have; null: no such order now.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static MapUnitViewModel Entry(ObjectBase o)
    {
        if (!On || o == null || o.IsDestroyed || o._taskforce == Globals._playerTaskforce || Known(o) || Game.State?.GetType().Name != "AttackingState") return null;
        if (_entry != null && ReferenceEquals(_entryOf, o)) return _entry;
        if (UnitOf == null || Identified == null || Side == null) return null;
        // (bare: their constructors would sign them up with the map and the plotting table)
        var v = (Vehicle)FormatterServices.GetUninitializedObject(typeof(Vehicle));
        v.Object = o;
        Identified.SetValue(v, new ReactiveProperty<bool>(false));
        Side.SetValue(v, new ReactiveProperty<Taskforce>());
        var m = (MapUnitViewModel)FormatterServices.GetUninitializedObject(typeof(MapUnitViewModel));
        UnitOf.SetValue(m, v);
        _entryOf = o;
        return _entry = m;
    }

    /// <summary>The unit an order is being aimed at (its range preview asks what the sensors reach).</summary>
    internal static void Aim(ObjectBase target)
    {
        _aimedAt = Far ? target : null;
        _aimer = _aimedAt != null ? Game.Selected : null;
    }

    internal static void Forget() { _unseen.Clear(); _far.Clear(); _entry = null; _entryOf = _aimer = _aimedAt = null; }

    internal static string Tell() => $"on {On}, past sensors {Far}, orders on unseen units {_unseen.Count}, past sensors {_far.Count}";

    // ---- asked by the patches ----

    /// <summary>An order was given to a unit: by hand, not by the crew itself.</summary>
    internal static void Ordered(ObjectBase shooter, ObjectBase target, EngageTask task)
    {
        if (task == null || shooter == null || target == null || !SensorViewApi.ShowsEverything || shooter._taskforce != Globals._playerTaskforce || target._taskforce == shooter._taskforce) return;
        if (_unseen.Count > 2000) _unseen.Clear();
        if (_far.Count > 2000) _far.Clear();
        if (Rows.UnseenTargets?.Value == true && !Known(target)) { task._ignoreIfUndetected = true; _unseen.Add((shooter, target)); }
        if (Far) { task._ignoreIfUndetected = true; _far.Add((shooter, target)); }
    }

    internal static bool Worked(ObjectBase shooter, ObjectBase target) => _unseen.Count > 0 && _unseen.Contains((shooter, target));

    /// <summary>This shooter needs no sensor for this target. (Switched off, or out of Cheat: at once no more.)</summary>
    internal static bool Reaches(ObjectBase shooter, ObjectBase target)
        => (_far.Count > 0 || _aimer is not null) && target is not null && (_far.Contains((shooter, target)) || ReferenceEquals(shooter, _aimer) && ReferenceEquals(target, _aimedAt)) && Far;
}

// Postfixes only, each of its own: one the game no longer has takes its own detail away and nothing else. All ask Unseen, which knows nothing outside Cheat.

[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.InsertEngageTask))]
internal static class UnseenOrderPatch
{
    private static void Postfix(ObjectBase __instance, ObjectBase targetObject, bool autoAttack, EngageTask __result)
    {
        if (autoAttack) return;
        try { Unseen.Ordered(__instance, targetObject, __result); }
        catch (Exception e) { Mod.LogOnce("unseen-order", e); }
    }
}

/// <summary>A crew works through its contacts before it shoots: it never gets to one it does not have.</summary>
[HarmonyPatch(typeof(AI), nameof(AI.IsProcessed))]
internal static class UnseenCrewPatch
{
    private static void Postfix(ObjectBase targetObject, ObjectBase ____baseObject, ref bool __result) { if (!__result && Unseen.Worked(____baseObject, targetObject)) __result = true; }
}

[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.CantSeeAirTarget))]
internal static class FarSeenPatch
{
    private static void Postfix(ObjectBase __instance, ObjectBase targetObject, ref bool __result) { if (__result && Unseen.Reaches(__instance, targetObject)) __result = false; }
}

/// <summary>The range an aircraft waits for, and the one the preview prints.</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.GetMaxEngagementRanges))]
internal static class FarRangePatch
{
    private static void Postfix(ObjectBase __instance, ObjectBase targetObject, ref ObjectBase.EngagementRange __result)
    {
        if (!Unseen.Reaches(__instance, targetObject)) return;
        __result.SensorRange = __result.TerrainRange = __result.UnscreenedSensorRange = float.MaxValue;
        __result.SensorData.EngagementIssues = null;
    }
}

[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.GetMaxRangeForFCR))]
internal static class FarFcrPatch
{
    private static void Postfix(ObjectBase __instance, ObjectBase targetObject, ref ObjectBase.FcrRangeData __result) { if (Unseen.Reaches(__instance, targetObject)) { __result.Range = float.MaxValue; __result.Issue = null; } }
}

[HarmonyPatch(typeof(WeaponSystem), nameof(WeaponSystem.CheckTargetIsDetectableByFCR))]
internal static class FarIlluminatorPatch
{
    private static void Postfix(WeaponSystem __instance, ref bool __result) { if (!__result && Unseen.Reaches(__instance._baseObject, __instance._targetObject)) __result = true; }
}

[HarmonyPatch(typeof(WeaponSystem), nameof(WeaponSystem.IsVisionRequirementMet))]
internal static class FarSearchPatch
{
    private static void Postfix(WeaponSystem __instance, ObjectBase targetObject, ref bool __result) { if (!__result && Unseen.Reaches(__instance._baseObject, targetObject)) __result = true; }
}

/// <summary>The launcher also waits until the target is over its radar's horizon.</summary>
[HarmonyPatch(typeof(WeaponSystemLauncher), "CalculateHorizon")]
internal static class FarHorizonPatch
{
    private static bool Prefix(WeaponSystemLauncher __instance, ObjectBase targetObject) => !Unseen.Reaches(__instance._baseObject, targetObject);
}

/// <summary>In flight (user 2026-12-24: "Ignore sensor range" guides too): a missile fired by such an order keeps its launcher's link to its target, whatever the guiding radar reaches or sees. In place of
/// Missile.CheckRadioConnection, which asks for range, horizon and a free ray. Still the game's: a free guidance channel, the radar being on, its arcs, the missile's own seeker, and decoys.</summary>
[HarmonyPatch(typeof(Missile), "CheckRadioConnection")]
internal static class FarLinkPatch
{
    private static bool Prefix(Missile __instance)
    {
        ObjectBase target = null;
        try
        {
            target = __instance.CurrentIntendedTargetObject;
            if (!Unseen.Reaches(__instance._launchPlatform, target) || target == null || target.IsDestroyed) return true;
            SensorSystem radar = __instance._guidingRadarSystem;
            if (radar == null || !radar.IsGuidingWeapon(__instance) && !radar.TryToAddWeapon(__instance)) return true;
            if (__instance._seeker._guidanceType == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming) __instance._seeker.setCurrentTarget(target);
            __instance.ConnectionLost.Value = false;
            return false;
        }
        catch (Exception e) { Mod.LogOnce("unseen-link", e); return true; }
    }
}
