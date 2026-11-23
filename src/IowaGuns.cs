using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// IOWA-GUNS - a REMOVABLE block (user 2026-11-13): the Rapid Guns mod and the Guided Shells guidance, cut down to the Iowa
/// and tied to [Debug] IowaSurprise. While that setting is off none of the three patches below is installed (they are
/// removed again when it is switched off), so the game's gun and shell code runs untouched.
///
/// With the setting on:
///  1. Burst - the stock Iowa's (usn_bb_iowa*) six 5"/38 mounts (weapon record MK28) become 133-round burst guns: 133 rounds
///     0.01 s apart, then 3 s. Set on the gun when it is created (missions and saves loaded while the setting is on).
///  2. Frame cap - WeaponSystemGun.fire() fires one round per frame at most; on any Iowa (usn_bb_iowa*, sv_bb_iowa*) it is
///     re-run until the gun's own schedule reaches the clock (Rapid Guns' FirePatch).
///  3. Guidance - shells from an Iowa's 5"/38 mounts (records named *MK28*) are radio-command guided while one of the mount's
///     radars holds the target: the aim point follows the target, up to 2000 m from the gun's own aim, 1000 m/s, every 0.05 s
///     (Guided Shells' Guidance.Step with the numbers of usn_cal_5in38_rc). No data files are needed.
/// Each part stands down when the stand-alone mod does the same job: part 2 when Rapid Guns is loaded, part 3 for a shell
/// Guided Shells already guides; part 1 finds no MK28 mount when Rapid Guns' Iowa override renamed it.
///
/// TO REMOVE: delete this file, the "IOWA-GUNS" line in Plugin.cs (IowaGuns.Apply) and the "IOWA-GUNS" line in Rounds.IsGuided.
/// </summary>
internal static class IowaGuns
{
    // ---- numbers (the Rapid Guns record MK28_BURST133 and the Guided Shells round usn_cal_5in38_rc) ----
    const int BurstRounds = 133;
    const float BurstGapSeconds = 0.01f, BurstDelaySeconds = 3f;
    const int BurstFireRate = 1847;                    // the game's average rate for that burst: 60 * 133 / (3 + 132 * 0.01)
    const int MaxShotsPerFrame = 200;
    const float MetersToUnity = 0.0148809375f;
    const float MaxCorrection = 2000f * MetersToUnity; // how far the aim may move from the gun's own aim point
    const float SteerSpeed = 1000f * MetersToUnity;    // how fast the shell's path may shift, per second
    const float Interval = 0.05f;                      // seconds between guidance updates

    internal static bool On => Plugin.IowaSurprise != null && Plugin.IowaSurprise.Value;

    static Harmony _harmony;
    static bool _patched, _failed;

    /// <summary>Called once from Plugin: installs the patches now if the setting is on, and follows the setting afterwards.</summary>
    internal static void Apply()
    {
        try
        {
            Plugin.IowaSurprise.SettingChanged += (_, _) => Sync();
            Sync();
        }
        catch (Exception e) { Plugin.Log.LogError("Iowa guns: " + e); }
    }

    static void Sync()
    {
        if (_failed) return;
        try
        {
            if (On && !_patched)
            {
                Bind();
                _harmony ??= new Harmony(Entry.Guid + ".iowaguns");
                _harmony.CreateClassProcessor(typeof(BurstPatch)).Patch();
                _harmony.CreateClassProcessor(typeof(FirePatch)).Patch();
                _harmony.CreateClassProcessor(typeof(MovePatch)).Patch();
                _patched = true;
                Plugin.Log.LogInfo("Iowa guns: on (5 in burst, no frame cap, guided 5 in - Iowa only)");
            }
            else if (!On && _patched)
            {
                _harmony.UnpatchSelf();
                _patched = false;
                _flights.Clear();
                Plugin.Log.LogInfo("Iowa guns: off, patches removed");
            }
        }
        catch (Exception e)
        {
            _failed = true;
            try { _harmony?.UnpatchSelf(); } catch { }
            _patched = false;
            Plugin.Log.LogError("Iowa guns patch failed (no effect on anything else): " + e);
        }
    }

    // ---- private game fields ----
    static AccessTools.FieldRef<WeaponSystemGun, double> GunFireTime;
    static AccessTools.FieldRef<WeaponSystemGun, int> BurstCount, ShotNumber;
    static AccessTools.FieldRef<WeaponSystemGun, float> BurstGap, BurstDelay, ShellReload;
    static AccessTools.FieldRef<GunBarrel, GunBarrel.State> BarrelState;
    static AccessTools.FieldRef<Projectile, double> ShellFireTime;

    static void Bind()
    {
        if (GunFireTime != null) return;
        BurstCount = AccessTools.FieldRefAccess<WeaponSystemGun, int>("_burstCount");
        ShotNumber = AccessTools.FieldRefAccess<WeaponSystemGun, int>("_currentShotNumber");
        BurstGap = AccessTools.FieldRefAccess<WeaponSystemGun, float>("_delayBetweenShotsinBurst");
        BurstDelay = AccessTools.FieldRefAccess<WeaponSystemGun, float>("_burstDelay");
        ShellReload = AccessTools.FieldRefAccess<WeaponSystemGun, float>("_shellReloadTime");
        BarrelState = AccessTools.FieldRefAccess<GunBarrel, GunBarrel.State>("_state");
        ShellFireTime = AccessTools.FieldRefAccess<Projectile, double>("_fireTime");
        GunFireTime = AccessTools.FieldRefAccess<WeaponSystemGun, double>("_fireTime");
    }

    // ---- which units / guns ----
    static bool NameStarts(ObjectBase u, string prefix)
    {
        string n = u?._obp?._objectIniName;
        return n != null && n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsStockIowa(ObjectBase u) => NameStarts(u, "usn_bb_iowa");
    static bool IsIowa(ObjectBase u) => NameStarts(u, "usn_bb_iowa") || NameStarts(u, "sv_bb_iowa");
    static bool IsFiveInch(WeaponSystem ws) => ws is WeaponSystemGun && ws._systemName != null && ws._systemName.IndexOf("MK28", StringComparison.OrdinalIgnoreCase) >= 0;

    // ---- the stand-alone mods ----
    static bool? _rapidGuns;
    static bool RapidGunsLoaded => _rapidGuns ??= AccessTools.TypeByName("RapidGuns.Entry") != null;

    static bool _gsLooked;
    static Func<Projectile, bool> _gsIsGuided;

    static bool GuidedShellsGuides(Projectile p)
    {
        if (!_gsLooked)
        {
            _gsLooked = true;
            try
            {
                var m = AccessTools.TypeByName("GuidedShells.Api")?.GetMethod("IsGuided", new[] { typeof(Projectile) });
                if (m != null) _gsIsGuided = (Func<Projectile, bool>)Delegate.CreateDelegate(typeof(Func<Projectile, bool>), m);
            }
            catch (Exception e) { Plugin.LogOnce("iowa-guns-gs", e); }
        }
        if (_gsIsGuided == null) return false;
        try { return _gsIsGuided(p); } catch { _gsIsGuided = null; return false; }
    }

    /// <summary>This shell is one of ours to guide (for Rounds: drawn as a guided shell).</summary>
    internal static bool Guides(Projectile p) =>
        _patched && p != null && IsFiveInch(p._ws) && IsIowa(p._launchPlatform) && !GuidedShellsGuides(p);

    // ================= 1. burst =================

    [HarmonyPatch(typeof(WeaponSystemGun), nameof(WeaponSystemGun.init))]
    static class BurstPatch
    {
        // before init(): it fills the mount from the magazine up to _maxAmmoCount
        static void Prefix(WeaponSystemGun __instance)
        {
            try
            {
                if (!On || __instance?._vwp == null) return;
                if (!string.Equals(__instance._systemName, "MK28", StringComparison.OrdinalIgnoreCase) || !IsStockIowa(__instance._baseObject)) return;
                var vwp = __instance._vwp;
                vwp._fireRatePerMinute = BurstFireRate;
                vwp._internalAmmoCount = BurstRounds;
                vwp._maxAmmoCount = BurstRounds;
                vwp._magazineReloadTime = BurstDelaySeconds;
                BurstCount(__instance) = BurstRounds;
                BurstDelay(__instance) = BurstDelaySeconds;
                BurstGap(__instance) = BurstGapSeconds;
                ShellReload(__instance) = 60f / BurstFireRate;
            }
            catch (Exception e) { Plugin.LogOnce("iowa-guns-burst", e); }
        }
    }

    // ================= 2. frame cap (Rapid Guns' FirePatch, Iowa only) =================

    sealed class Clock { public double LastNow = double.NaN; }
    static readonly ConditionalWeakTable<WeaponSystemGun, Clock> Clocks = new ConditionalWeakTable<WeaponSystemGun, Clock>();
    static bool _inside;

    [HarmonyPatch(typeof(WeaponSystemGun), nameof(WeaponSystemGun.fire))]
    static class FirePatch
    {
        static void Prefix(WeaponSystemGun __instance, out double __state) => __state = GunFireTime(__instance);

        static void Postfix(WeaponSystemGun __instance, double __state)
        {
            if (_inside || !On || RapidGunsLoaded || !IsIowa(__instance._baseObject)) return;
            double now = GameTime.missionElapsedTime;
            var clock = Clocks.GetOrCreateValue(__instance);
            double prevNow = clock.LastNow;
            clock.LastNow = now;
            if (GunFireTime(__instance) == __state) return;   // no round this call

            // when the round just fired was due: its interval after the previous round, but no earlier than the
            // previous frame (no backlog from before the gun started shooting)
            double floor = double.IsNaN(prevNow) ? now : Math.Max(prevNow, now - 2.0);
            double last = Math.Max(floor, Math.Min(now, __state + IntervalBefore(__instance)));
            _inside = true;
            try
            {
                LaunchPending(__instance);
                for (int i = 0; i < MaxShotsPerFrame; i++)
                {
                    double gap = IntervalNext(__instance);
                    if (gap <= 0 || last + gap > now) break;
                    double before = now - gap - 1e-9;
                    GunFireTime(__instance) = before;
                    __instance.fire();
                    if (GunFireTime(__instance) == before) break;   // blocked: reloading, empty, out of the arc...
                    last += gap;
                    LaunchPending(__instance);
                }
                GunFireTime(__instance) = last;   // keep the gun's own schedule for the next frame
            }
            catch (Exception e) { Plugin.LogOnce("iowa-guns-fire", e); }
            finally { _inside = false; }
        }
    }

    /// <summary>Time fire() waits before the NEXT round, from the gun's burst state.</summary>
    static double IntervalNext(WeaponSystemGun g)
    {
        if (BurstCount(g) > 1) return ShotNumber(g) < BurstCount(g) ? BurstGap(g) : BurstDelay(g);
        return ShellReload(g);
    }

    /// <summary>The wait that came before the round just fired (shot 1 of a burst followed the burst delay).</summary>
    static double IntervalBefore(WeaponSystemGun g)
    {
        if (BurstCount(g) > 1) return ShotNumber(g) <= 1 ? BurstDelay(g) : BurstGap(g);
        return ShellReload(g);
    }

    /// <summary>Barrels told to fire launch their shell now instead of on the next frame.</summary>
    static void LaunchPending(WeaponSystemGun g)
    {
        List<GunBarrel> barrels = g._barrels;
        if (barrels == null) return;
        for (int i = 0; i < barrels.Count; i++)
            if (barrels[i] != null && BarrelState(barrels[i]) == GunBarrel.State.Fire) barrels[i].update();
    }

    // ================= 3. guidance (Guided Shells' Guidance.Step, Iowa 5 in only) =================

    /// <summary>Per shell in flight (shells are pooled and reused: a new _fireTime means a new flight).</summary>
    sealed class Flight
    {
        public double FireTime, NextCheck;
        public Vector3 OriginalAim, Desired;
        public bool HasDesired, Linked, Reported;
    }

    static readonly Dictionary<Projectile, Flight> _flights = new Dictionary<Projectile, Flight>();
    static int _reported;

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.MoveProjectile))]
    static class MovePatch
    {
        static void Prefix(Projectile __instance)
        {
            try { if (On) Step(__instance); }
            catch (Exception e) { Plugin.LogOnce("iowa-guns-move", e); }
        }
    }

    static void Step(Projectile p)
    {
        if (!IsFiveInch(p._ws) || !IsIowa(p._launchPlatform)) return;
        if (p.getState() != Projectile.State.Traveling || GuidedShellsGuides(p)) return;
        double fireTime = ShellFireTime(p);
        if (!_flights.TryGetValue(p, out Flight f))
        {
            if (_flights.Count > 2000) Prune();
            f = new Flight { FireTime = double.NaN };
            _flights[p] = f;
        }
        if (f.FireTime != fireTime)
        {
            f.FireTime = fireTime;
            f.OriginalAim = p._projectileAimGeoPosition.ToUnity();
            f.HasDesired = f.Linked = f.Reported = false;
            f.NextCheck = 0;
        }
        double now = GameTime.missionElapsedTime;
        float flown = (float)(now - fireTime);
        float left = (float)(p._toTargetTime - flown);
        if (left <= 0f || p._toTargetTime <= 0.0) return;   // at or past its aim point: it flies on, unguided
        ObjectBase target = p._targetObject;

        if (now >= f.NextCheck)
        {
            f.NextCheck = now + Interval;
            string why = target == null ? "no target" : target.IsDestroyed ? "target destroyed" : Director(p, target);
            bool was = f.Linked;
            f.Linked = why == null;
            // the first flights: say whether each is guided and why not (LogOutput.log)
            if (_reported < 20 && (!f.Reported || was != f.Linked))
            {
                _reported++;
                f.Reported = true;
                Plugin.Log.LogInfo($"Iowa guns: {p._pp?._ammunitionFileName} from {p._launchPlatform?.name} at {target?.name}: " +
                    (f.Linked ? "guided" : "not guided - " + why) + $" ({flown:F1} s of {p._toTargetTime:F1} s)");
            }
            if (f.Linked)
            {
                // where the target will be when the shell arrives; a surface target keeps the gun's aim height (the sea / the hull)
                Vector3 lead = target.transform.position + target.UnityVelocityVector * left;
                if (!target.isAirTarget()) lead.y = f.OriginalAim.y;
                Vector3 d = lead - f.OriginalAim;
                if (d.sqrMagnitude > MaxCorrection * MaxCorrection) d = d.normalized * MaxCorrection;
                f.Desired = f.OriginalAim + d;
                f.HasDesired = true;
            }
        }
        if (!f.HasDesired) return;

        // move the aim toward the wanted point; the shell sits at (time flown / flight time) of the way from the gun to its aim, so an
        // aim move of A shifts the shell by A x that fraction - capped so the shell's path shifts at most SteerSpeed a second
        Vector3 aim = p._projectileAimGeoPosition.ToUnity();
        Vector3 move = f.Desired - aim;
        float frac = Mathf.Clamp(flown / (float)p._toTargetTime, 0.05f, 1f);
        float maxMove = SteerSpeed * Mathf.Max(GameTime.fixedDeltaTime, 1e-4f) / frac;
        if (move.sqrMagnitude > maxMove * maxMove) move = move.normalized * maxMove;
        if (move.sqrMagnitude < 1e-12f) return;
        p._projectileAimGeoPosition = new GeoPosition(aim + move);
    }

    /// <summary>Null when one of the mount's radars is on, holds the target and has it in range; else why not.</summary>
    static string Director(Projectile p, ObjectBase target)
    {
        if (!(p._ws is WeaponSystemGun gun) || gun._vwp == null) return "not fired by a gun";
        string why = "no radar on the gun";
        foreach (SensorSystem s in gun._vwp._associatedSensors)
        {
            if (!(s is SensorSystemRadar radar)) continue;
            if (radar.Inoperable.Value || !radar.IsOn.Value) { why = radar._systemName + " off or broken"; continue; }
            if (!radar.IsAimedAtTarget(target)) { why = radar._systemName + " does not hold the target"; continue; }
            float dist = Vector3.Distance(radar.SensorPosition, target.transform.position);
            if (radar.GetRange(target, default).Distance < dist) { why = radar._systemName + " out of range"; continue; }
            return null;
        }
        return why;
    }

    static void Prune()
    {
        var dead = new List<Projectile>();
        foreach (var kv in _flights)
            if (kv.Key == null || kv.Key.getState() != Projectile.State.Traveling) dead.Add(kv.Key);
        foreach (Projectile p in dead) _flights.Remove(p);
    }
}
