using System;
using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Home on jam. A radar seeker with a passive back-up (AmmunitionParameters._secondaryPassiveRadarGuidanceType HomeOnJam / Full: Harpoon,
/// Tomahawk, SM-1 / SM-2, AIM-54A, SA-N-6 ...) that finds no echo of its own calls SeekerBase.searchPassiveRadioEmissionTarget, which locks
/// the strongest jammer (HomeOnJam) or emitter (Full) in its field of view. Its echoes are made by createSensorEchoForAntiRadiationSeeker,
/// which is patched here (a plain method: no loop, no try, so the HarmonyX leave bug does not apply) to remember which seeker heard what.
/// A semi-active seeker practically never gets there (its own lock does not fail while the link holds); for it the game's home on jam is
/// that the target's jamming is ignored in the control-range check - see SemiActive.
/// </summary>
internal static class HomeOnJam
{
    private static readonly Dictionary<(SeekerBase, ObjectBase), (double time, int frame)> _heard = new Dictionary<(SeekerBase, ObjectBase), (double, int)>();
    private static readonly List<(SeekerBase, ObjectBase)> _stale = new List<(SeekerBase, ObjectBase)>();

    internal static void Heard(SeekerBase seeker, ObjectBase obj)
    {
        if (seeker == null || obj == null || seeker is RadiationSeeker) return;
        _heard[(seeker, obj)] = (GameTime.missionElapsedTime, Time.frameCount);
        if (_heard.Count > 400) Prune();
    }

    /// <summary>
    /// The weapon's seeker is homing on an emission right now: its back-up passive search heard the object it is locked on (or holds the
    /// echo of) within the last few frames or game second (the search runs at every seeker update while its own radar finds nothing).
    /// </summary>
    internal static bool Active(WeaponBase wb, out ObjectBase jammer)
    {
        jammer = null;
        SeekerBase seeker = wb?._seeker;
        if (seeker == null || seeker is RadiationSeeker || wb._ap == null || !seeker.isActive()) return false;
        if (wb._ap._secondaryPassiveRadarGuidanceType == AmmunitionParameters.SecondaryPassiveRadarGuidanceType.None) return false;
        if (seeker._guidanceType == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming) return SemiActive(wb, out jammer);
        ObjectBase on = seeker._lockedOnTarget;
        if (on == null && wb.CurrentStrongestTargetEcho != null) on = wb.CurrentStrongestTargetEcho._objectBase;
        if (on == null || on.IsDestroyed || !_heard.TryGetValue((seeker, on), out var t)) return false;
        bool fresh = Time.frameCount - t.frame <= 5 || GameTime.missionElapsedTime - t.time < 1.0;
        if (fresh) jammer = on;
        return fresh;
    }

    private static readonly Dictionary<WeaponBase, (bool on, int frame)> _semiActive = new Dictionary<WeaponBase, (bool, int)>();

    /// <summary>
    /// A semi-active missile homes on jam the game's way: with a back-up type and a target that carries a noise jammer in its bands
    /// (ObjectBase.HomeOnJamOptions: homeOnJamApplies - the game's own "Home on jam" engagement issue), its in-flight control range
    /// (Missile ~3862: GetSensorRange -> GetMaxRangeForFCR with those options) ignores the target's jamming. It counts as homing on jam
    /// while that is what keeps it guided: its link holds, and without the home-on-jam options the jammed control range
    /// (GetMaxRangeForFCR with plain options) would be short of the target. Re-worked out every 20 frames per missile.
    /// </summary>
    private static bool SemiActive(WeaponBase wb, out ObjectBase jammer)
    {
        jammer = null;
        ObjectBase target = wb.CurrentIntendedTargetObject;
        ObjectBase launcher = wb._launchPlatform;
        if (target == null || target.IsDestroyed || launcher == null || wb.ConnectionLost.Value || wb._guidingRadarSystem == null) return false;
        if (_semiActive.TryGetValue(wb, out var c) && Time.frameCount - c.frame < 20)
        {
            if (c.on) jammer = target;
            return c.on;
        }
        bool on = false;
        try
        {
            var plain = new ObjectBase.SensorRangeOptions { IgnoreLookdownPenalty = true };
            ObjectBase.HomeOnJamOptions(launcher, target, wb._ap, plain, out bool applies);
            if (applies)
            {
                float jammed = launcher.GetMaxRangeForFCR(new Ammunition(wb._ap), target, -1f, plain).Range;
                float distance = (target.transform.position - wb._guidingRadarSystem.SensorPosition).magnitude;
                on = jammed >= 0f && jammed < distance;
            }
        }
        catch (Exception e) { Plugin.LogOnce("hoj-semi-active", e); }
        _semiActive[wb] = (on, Time.frameCount);
        if (_semiActive.Count > 300)
        {
            _stale2.Clear();
            foreach (var kv in _semiActive) if (kv.Key == null || kv.Key.IsDestroyed) _stale2.Add(kv.Key);
            foreach (WeaponBase w in _stale2) _semiActive.Remove(w);
        }
        if (on) jammer = target;
        return on;
    }

    private static readonly List<WeaponBase> _stale2 = new List<WeaponBase>();

    private static void Prune()
    {
        _stale.Clear();
        foreach (var kv in _heard)
            if (kv.Key.Item1 == null || kv.Key.Item2 == null || GameTime.missionElapsedTime - kv.Value.time > 5.0 || GameTime.missionElapsedTime < kv.Value.time)
                _stale.Add(kv.Key);
        foreach (var k in _stale) _heard.Remove(k);
    }

    internal static void Forget()
    {
        _heard.Clear();
        _semiActive.Clear();
    }
}

[HarmonyPatch(typeof(SeekerBase), "createSensorEchoForAntiRadiationSeeker")]
internal static class JamEchoPatch
{
    private static void Postfix(SeekerBase __instance, ObjectBase obj)
    {
        try { HomeOnJam.Heard(__instance, obj); }
        catch (Exception e) { Plugin.LogOnce("hoj", e); }
    }
}
