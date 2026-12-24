using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Illuminator and fire-control dishes drawn from the game's own state (2026-11-01, user: "read the dish's rotation", replacing the
/// 2026-10-30 drawn time-share, which forced a state the game does not have and drew a second beam next to the game's real dish).
/// The game turns a single-target dish to the target it guides on (SensorSystemRadar Update: AlignToTarget(_targetObject) while
/// _isGuiding, else the pre-launch target, else back to rest; the mount turns about its up axis, slowing as it closes in). A dish
/// draws its beam on a target once the game's mount faces it within [Display] DishAimTolerance degrees - not only once it has
/// settled. Base game: the dish is on its SM-2's target from before launch to impact; Euromod ExtendedGuidance: a dish is reserved
/// only near the end (notes 199), so its beam shows when the dish has swung over.
/// Aegis-type ships (a guiding array plus single-target dishes): the array (SPY-1, a mod's eu_AEGIS_BL*) draws no beam on targets - the
/// user's call (2026-11-01, "hide the spy1"); with ExtendedGuidance it is only the datalink carrier and lights nothing. Its datalink
/// line to the missile stays (Scene.GuidanceStart).
/// </summary>
internal static partial class Scene
{
    private static AccessTools.FieldRef<SensorSystem, bool> _mountRotatableRef;
    private static bool _mountRotatableFailed;

    /// <summary>SensorSystem._mountRotatable (protected): the game turns this radar's mount; unreadable - taken as true.</summary>
    private static bool MountRotatable(SensorSystem r)
    {
        if (_mountRotatableRef == null && !_mountRotatableFailed)
        {
            try { _mountRotatableRef = AccessTools.FieldRefAccess<SensorSystem, bool>("_mountRotatable"); }
            catch (System.Exception e) { _mountRotatableFailed = true; Plugin.LogOnce("mount-rotatable", e); }
        }
        return _mountRotatableRef == null || _mountRotatableRef(r);
    }

    /// <summary>A single-target illuminator dish (one target channel, illuminate mode, a fire-control radar; not an array).</summary>
    private static bool IsDishIlluminator(SensorSystemRadar r)
    {
        return r != null && r._type == SensorSystemRadar.RadarType.Targeting && r._mode == SensorSystemRadar.Mode.Illuminate
               && r._targetChannels == 1 && !Arrays.IsArray(r);
    }

    private static readonly System.Collections.Generic.Dictionary<ObjectBase, (bool shared, int frame)> _sharedShip =
        new System.Collections.Generic.Dictionary<ObjectBase, (bool, int)>();

    /// <summary>The ship has a guiding array and at least one dish illuminator - Aegis-type (cached, looked at again every ten seconds or so).</summary>
    internal static bool IsSharedIlluminationShip(ObjectBase ship)
    {
        if (ship == null || ship.IsAirUnit || ship._obp == null) return false;
        if (_sharedShip.TryGetValue(ship, out var c) && Time.frameCount - c.frame < 600) return c.shared;
        bool array = false, dish = false;
        foreach (SensorSystemRadar r in ship._obp._targetingRadarSystems) { if (Arrays.IsArray(r)) array = true; if (IsDishIlluminator(r)) dish = true; }
        foreach (SensorSystemRadar r in ship._obp._searchRadarSystems) if (Arrays.IsArray(r)) array = true;
        bool shared = array && dish;
        if (_sharedShip.Count > 500) _sharedShip.Clear();
        _sharedShip[ship] = (shared, Time.frameCount);
        return shared;
    }

    /// <summary>The ship's guiding array (the first one found), for the datalink line's start.</summary>
    private static SensorSystemRadar ArrayOf(ObjectBase ship)
    {
        if (ship?._obp == null) return null;
        foreach (SensorSystemRadar r in ship._obp._targetingRadarSystems) if (Arrays.IsArray(r)) return r;
        foreach (SensorSystemRadar r in ship._obp._searchRadarSystems) if (Arrays.IsArray(r)) return r;
        return null;
    }

    /// <summary>The array of an Aegis-type ship: no beam on targets (its datalink line to the missile stays).</summary>
    private static bool HiddenArray(SensorSystem radar)
    {
        return radar is SensorSystemRadar r && Arrays.IsArray(r) && IsSharedIlluminationShip(r._baseObject);
    }

    /// <summary>
    /// A single-target fire-control dish the game turns (Targeting, one target channel, not an array, a turning mount): its beam on
    /// a target only while the game's mount faces it within DishAimTolerance degrees (left / right about the mount's up axis - the
    /// part the game aims at the target; the dish's tilt follows on its own). angle = how far off it is now (0 when not read).
    /// </summary>
    private static bool DishOffTarget(SensorSystem radar, ObjectBase target, out float angle)
    {
        angle = 0f;
        if (!(radar is SensorSystemRadar r) || r._type != SensorSystemRadar.RadarType.Targeting || r._targetChannels != 1 || Arrays.IsArray(r)) return false;
        GameObject mount = r._mountObject;
        if (mount == null || r._degreesPerSecond < 0.001f || !MountRotatable(r)) return false;
        Transform t = mount.transform;
        Vector3 to = Vector3.ProjectOnPlane(target.transform.position - t.position, t.up);
        Vector3 f = Vector3.ProjectOnPlane(t.forward, t.up);
        if (to.sqrMagnitude < 1e-8f || f.sqrMagnitude < 1e-8f) return false;
        angle = Vector3.Angle(f, to);
        return angle > Plugin.DishAimTolerance.Value;
    }

    /// <summary>No beam on targets from this radar (Sensor View's own rule; addons answer DatalinkOnly first): the array of an
    /// Aegis-type ship (HiddenArray).</summary>
    private static bool HideTargetBeam(SensorSystem radar) => HiddenArray(radar);

    // ---- beam hold: no flashes ---------------------------------------------------------------------------------------------------
    // The game's per-frame radar warning on a target (Missile.IsGivingRWRWarning: CurrentTarget == target) blinks off for single
    // frames while a dish lights it, so its beam flashed (user 2026-11-02: "I saw some flashes while illuminating target").

    internal static float BeamHoldSeconds = 1.5f;
    private static readonly System.Collections.Generic.Dictionary<(SensorSystem, ObjectBase), float> _beamHeld =
        new System.Collections.Generic.Dictionary<(SensorSystem, ObjectBase), float>();
    private static readonly System.Collections.Generic.List<(SensorSystem, ObjectBase)> _heldScratch =
        new System.Collections.Generic.List<(SensorSystem, ObjectBase)>();

    /// <summary>
    /// A target beam was drawn this frame: remember it, so a one-frame drop does not blank it. A single-target dish that now lights
    /// another target drops its held beams at once (user: "what if missile hit and target switches") - no ghost beam to the old one.
    /// </summary>
    private static void HoldBeam(SensorSystem radar, ObjectBase target)
    {
        if (radar._targetChannels == 1)
        {
            _heldScratch.Clear();
            foreach (var key in _beamHeld.Keys) if (key.Item1 == radar && key.Item2 != target) _heldScratch.Add(key);
            foreach (var key in _heldScratch) _beamHeld.Remove(key);
        }
        _beamHeld[(radar, target)] = Time.unscaledTime;
    }

    /// <summary>
    /// Beams drawn in the last 1.5 real seconds but not this frame are drawn again - only while the target is alive and still in the
    /// radar's channels (or its dish target) and the radar is on: a hit, a switch to another target or a released channel ends the
    /// beam at once.
    /// </summary>
    private static void HeldBeams()
    {
        if (_beamHeld.Count == 0) return;
        float now = Time.unscaledTime;
        _heldScratch.Clear();
        _heldScratch.AddRange(_beamHeld.Keys);
        foreach (var key in _heldScratch)
        {
            var (radar, target) = key;
            bool still = radar?._baseObject != null && !radar._baseObject.IsDestroyed && radar.IsOn.Value
                         && target != null && !target.IsDestroyed
                         && (radar._targetObject == target || (radar._associatedTargets != null && radar._associatedTargets.Contains(target)));
            // a truth provider that says it is not lit ends the beam at once
            if (still && radar is SensorSystemRadar sr && Truth.Lighting(sr, target) == false) still = false;
            if (!still || now - _beamHeld[key] > BeamHoldSeconds) { _beamHeld.Remove(key); continue; }
            if (!Illuminated.Contains(key)) TargetBeam(radar, target, force: true, held: true);
        }
    }

    /// <summary>
    /// The missile has flown past this target: the target is behind it (more than 90 degrees off its flight path) and the range is
    /// opening (user 2026-11-03: the MiG-31's illuminator stayed on its F-15 after the AA-6 missed). The game keeps a missed missile in
    /// its radar's channel until it self-destructs and ExtendedGuidance keeps its illuminator through its recovery window (Runtime
    /// .Illuminator: RecoveryScope skips the envelope check), but a missile past its target is no reason for a beam.
    /// </summary>
    internal static bool PastTarget(Missile m, ObjectBase target)
    {
        if (m == null || target == null) return false;
        Vector3 to = target.transform.position - m.transform.position;
        Vector3 v = m.UnityVelocityVector;
        if (v.sqrMagnitude < 1e-6f) v = m.transform.forward;
        if (Vector3.Dot(v, to) >= 0f) return false;
        return Vector3.Dot(to, target.UnityVelocityVector - v) > 0f;
    }

    internal static void ForgetIlluminators()
    {
        _sharedShip.Clear();
        _beamHeld.Clear();
    }
}
