using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using SeaPower.Torpedo_States;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Weapon by weapon, what the game's own rules say the weapon will do next. Everything here is read from the weapon's live state and
/// its ammunition parameters; nothing is guessed from outside the game.
///  - Missiles: the line to the aim point with ticks where the game changes the flight (seeker switch-on, terminal approach,
///    pop-up, dive, sea-skim start, final altitude), from Missile.cs / BearingLaunchPrediction.ShouldActivateMissileSeeker.
///  - Torpedoes: the run-out to the aim point and the enable ring (BearingLaunchPrediction.ShouldEnterTorpedoSearch: within 0.5 nm,
///    or the seeker sees the aim point), then the search geometry of the mode it is in (circle / re-attack circle, snake lane).
///  - Free-falling bombs and unguided rockets: the impact point by the game's own Ballistics.GetEstimatedBombImpactPoint, with the arc.
///  - ASROC and RBU: their splash point (they fly a ballistic arc tuned to the aim point).
///  - Depth charges (air-dropped and RBU): the fuze depth below the splash.
///  - Anti-radiation missiles: the radar they home on (RadiationSeeker._targetSensorSystem).
///  - Laser designators: the beam to what they illuminate.
/// </summary>
internal static partial class Scene
{
    /// <summary>Short texts at world points, drawn with the other labels by TextGL.</summary>
    internal static readonly List<(Vector3 pos, string text, Color col)> Notes = new List<(Vector3, string, Color)>();

    private const float KnotsToUnits = 0.0076554087f;       // 1 kt in Unity units per second (the game's own constant)
    private const float TorpedoEnableRange = 13.779748f;    // 0.5 nm: BearingLaunchPrediction.ShouldEnterTorpedoSearch

    private static AccessTools.FieldRef<RBU, float> _rbuDetonationDepth;
    private static bool _rbuBound;

    internal static bool AimPoint(WeaponBase wb, out Vector3 aim)
    {
        aim = default;
        GeoPosition g = wb.AimPointGeoPosition;
        if (double.IsNaN(g._latitude) || double.IsNaN(g._longitude) || (g._latitude == 0.0 && g._longitude == 0.0)) return false;
        aim = g.ToUnity();
        if (float.IsNaN(aim.x) || float.IsNaN(aim.z)) return false;
        return (aim - wb.transform.position).sqrMagnitude < 4000f * 4000f;
    }

    /// <summary>A short tick across a horizontal line, a few pixels long, with an optional note.</summary>
    private static void Tick(Vector3 p, Vector3 along, Color col, Camera cam, float wppScale, string note)
    {
        float depth = Mathf.Max(0.001f, Vector3.Dot(p - cam.transform.position, cam.transform.forward));
        float h = Sz(6f, wppScale * depth);
        Vector3 n = new Vector3(along.z, 0f, -along.x);
        if (n.sqrMagnitude < 1e-8f) n = cam.transform.right;
        n.Normalize();
        Line(p - n * h, p + n * h, col, 0.9f, 0.9f);
        if (!string.IsNullOrEmpty(note)) Notes.Add((p, note, col));
    }

    private static void Cross(Vector3 p, Color col, float alpha, Camera cam, float wppScale, float pixels)
    {
        float depth = Mathf.Max(0.001f, Vector3.Dot(p - cam.transform.position, cam.transform.forward));
        float h = Sz(pixels, wppScale * depth);
        Vector3 r = cam.transform.right * h, u = cam.transform.up * h;
        Line(p - r - u, p + r + u, col, alpha, alpha);
        Line(p - r + u, p + r - u, col, alpha, alpha);
    }

    /// <summary>
    /// A missile with no seeker and no link that flies a profile on its own (Tomahawk land attack, Scud, Trident, ATACMS, CJ-10 ...):
    /// unguided for its always-shown route, but it gets the full missile label (stage, impact time, "inertial").
    /// </summary>
    internal static bool IsInertialMissile(WeaponBase w) => w is Missile && IsDumb(w);

    /// <summary>
    /// Unguided munitions: no seeker and no mid-course guidance (free-fall bombs, depth charges, unguided rockets, RBU, straight-running
    /// torpedoes), and ASROC, whose flight is ballistic. Their line is always shown and their label is just the name.
    /// </summary>
    internal static bool IsDumb(WeaponBase w)
    {
        if (w == null || w._ap == null) return false;
        if (w is ASROC) return true;
        if (w is Bomb b && (b._ap._subType == Ammunition.Type.Sonobuoy || b._ap._subType == Ammunition.Type.Paratrooper || b._ap._subType == Ammunition.Type.Fueltank))
            return false;
        if (w._ap._guidanceType != AmmunitionParameters.GuidanceType.None) return false;
        var mcc = w._ap._midCourseCorrection;
        if (mcc != null && !mcc.IsNone) return false;
        return w is Bomb || w is UnguidedRocket || w is RBU || w is Torpedo || w is Missile;
    }

    /// <summary>Called from the plan pass for the weapons the view shows routes of.</summary>
    private static void WeaponPlan(Contact c, WeaponBase wb, Camera cam, float wppScale)
    {
        if (!Plugin.RoutesBy.On(Cats.Of(wb)) || wb._ap == null) return;
        Color col = c.Color;
        // missiles: no plan at all (no route, no stage marks)
        if (wb is Missile) { }
        // a torpedo whose seeker or launch failed: no attack path or search pattern (it is not going to attack anything)
        else if (wb is Torpedo t) { if (!wb._seekerMalfunction.Value && !wb._launchMalfunction.Value) TorpedoPlan(t, col, cam, wppScale); }
        else if (wb is ASROC asroc) AsrocDrop(asroc, col, cam, wppScale);
        else if (wb is RBU) SplashPoint(wb, col, cam, wppScale);
        else if (wb is Bomb || wb is UnguidedRocket) FallPlan(wb, col, cam, wppScale);
        DepthFuze(wb, col, cam, wppScale);
    }

    // ---- missiles ----------------------------------------------------------------------------------------------

    /// <summary>A hollow ring facing the camera, a few pixels across, with its note beside it.</summary>
    private static void StageRing(Vector3 at, Color col, Camera cam, float wppScale, string note)
    {
        float depth = Vector3.Dot(at - cam.transform.position, cam.transform.forward);
        if (depth <= 0.001f) return;
        float r = Sz(6f, wppScale * depth);
        Color c = col;
        c.a = 0.9f;
        Arc(at, cam.transform.right, cam.transform.up, r, 0f, Mathf.PI * 2f, c);
        if (!string.IsNullOrEmpty(note)) Notes.Add((at + cam.transform.right * r, note, col));
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private static Color SeekerColorFor(AmmunitionParameters.GuidanceType g)
    {
        switch (g)
        {
            case AmmunitionParameters.GuidanceType.ActiveRadarHoming:
            case AmmunitionParameters.GuidanceType.SemiActiveRadarHoming:
            case AmmunitionParameters.GuidanceType.AntiRadiationHoming:
                return RadarColor;
            case AmmunitionParameters.GuidanceType.ActiveSonarHoming:
            case AmmunitionParameters.GuidanceType.PassiveSonarHoming:
            case AmmunitionParameters.GuidanceType.ActivePassiveSonarHoming:
            case AmmunitionParameters.GuidanceType.WakeHoming:
                return SonarColor;
            default:
                return SeekerColor;
        }
    }

    // ---- torpedoes ---------------------------------------------------------------------------------------------

    private static bool IsSearching(WeaponBase.FlightStage s)
    {
        switch (s)
        {
            case WeaponBase.FlightStage.EnterSearchMode:
            case WeaponBase.FlightStage.EnterSpiralSearch:
            case WeaponBase.FlightStage.SpiralSearchDown:
            case WeaponBase.FlightStage.SpiralSearchUp:
            case WeaponBase.FlightStage.EnterSnakeSearch:
            case WeaponBase.FlightStage.PerformSnakeSearch:
            case WeaponBase.FlightStage.EnterCircleSearch:
            case WeaponBase.FlightStage.PerformCircleSearch:
            case WeaponBase.FlightStage.EnterLadderSearch:
            case WeaponBase.FlightStage.PerformLadderSearch:
            case WeaponBase.FlightStage.Reattack:
            case WeaponBase.FlightStage.ReattackCircle:
            case WeaponBase.FlightStage.TerminalApproach:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Where a running-out torpedo starts its search (BearingLaunchPrediction.ShouldEnterTorpedoSearch), not before it is in the water,
    /// never while it is on its wire, once any of:
    ///  - within 13.78 of the aim point by GeoPosition.GetDistance, which takes raw degrees of latitude and longitude alike: on the
    ///    sea that is an ellipse, 0.5 nm north-south and 0.5 nm x cos(latitude) east-west - drawn as that ellipse;
    ///  - a wake homer within the same measure of 27.56 (a 1 nm "ellipse"), and only while pointing within 2.5 degrees of the aim;
    ///  - the aim point within its seeker's range (active, passive, or by target depth for active-passive; wake seekers at most
    ///    6.89) and inside its field of view - marked on the run where that range is reached, which is usually first.
    /// </summary>
    private static void EnableZone(Torpedo t, Vector3 aim, Color col, Camera cam, float wppScale)
    {
        Vector3 flatAim = new Vector3(aim.x, 0f, aim.z);
        if (t._onWire) return;   // no search while on the wire
        SeekerBase seeker = t._seeker;
        if (seeker == null) return;
        // (the enable ring - 0.5 nm, 1 nm for wake homers, an ellipse by the game's lat/lon distance - is no longer drawn)
        // the seeker's own reach: the point on the run (straight at the aim, at the torpedo's depth) where the aim point comes
        // within seeker range - the 3D distance, so the depth difference counts
        float range = SeekerRangeOn(t, seeker, aim);
        Vector3 pos = t.transform.position;
        Vector3 flatPos = new Vector3(pos.x, 0f, pos.z);
        float dy = aim.y - pos.y;
        if (range <= Mathf.Abs(dy)) return;
        float reachFlat = Mathf.Sqrt(range * range - dy * dy);
        Vector3 toAim = flatAim - flatPos;
        float dist = toAim.magnitude;
        if (dist <= reachFlat || dist < 1e-4f) return;
        Vector3 at = flatAim - toAim / dist * reachFlat;
        at.y = pos.y;
        StageRing(at, col, cam, wppScale, S.NoteSeekerEnable.F(reachFlat / Runner.UnitsPerNm));
    }

    /// <summary>The seeker range the game tests the aim point against (SeekerBase.isInRange overrides).</summary>
    /// <summary>
    /// The game's cap on a wake seeker's reach, read from the game at run time (Constants.MAX_WAKEGOMING_SENSOR_RANGE; a const is
    /// baked into our dll when compiled, so it is read by name). 6.889874 = the 0.8.7 value, used when the name is gone.
    /// </summary>
    internal static readonly float WakeReachMax = ReadWakeReach();

    private static float ReadWakeReach()
    {
        try
        {
            System.Reflection.FieldInfo f = typeof(Constants).GetField("MAX_WAKEGOMING_SENSOR_RANGE",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (f != null && (f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null)) is float v && v > 0f) return v;
        }
        catch (System.Exception e) { Plugin.LogOnce("wake-reach", e); }
        return 6.889874f;
    }

    /// <summary>
    /// A spiralling torpedo's turn rate (deg/s): the game's own, from its spiral state (_spiralTurnRate), else the same formula
    /// (SpiralSearchDown / Up onEnter: 0.0159 x search speed / SpiralSearchRadius, at most the max turn rate).
    /// </summary>
    private static float SpiralRate(Torpedo t, AmmunitionParameters ap)
    {
        try
        {
            object state = _torpedoStates != null ? _torpedoStates(t)?.CurrentState : null;
            if (state is SpiralSearchDown down && _spiralDown != null && _spiralDown(down) > 0.01f) return _spiralDown(down);
            if (state is SpiralSearchUp up && _spiralUp != null && _spiralUp(up) > 0.01f) return _spiralUp(up);
        }
        catch (System.Exception e) { Plugin.LogOnce("spiral-rate", e); }
        return Mathf.Min(0.015915507f * ap._searchVelocityInKnots / Mathf.Max(ap._spiralSearchRadius, 0.01f), ap._maxTurnRateDegrees);
    }

    private static readonly AccessTools.FieldRef<SpiralSearchDown, float> _spiralDown = Reflect.Field<SpiralSearchDown, float>("_spiralTurnRate");
    private static readonly AccessTools.FieldRef<SpiralSearchUp, float> _spiralUp = Reflect.Field<SpiralSearchUp, float>("_spiralTurnRate");

    private static float SeekerRangeOn(Torpedo t, SeekerBase seeker, Vector3 aim)
    {
        AmmunitionParameters ap = t._ap;
        switch (seeker)
        {
            case WakeSeeker _: return Mathf.Min(ap._seekerPassiveRange, WakeReachMax);
            case ActivePassiveSonarSeeker _: return aim.y > -0.025f ? ap._seekerPassiveRange : ap._seekerActiveRange;
            case ActiveSonarSeeker _: return ap._seekerActiveRange;
            case PassiveSonarSeeker _: return ap._seekerPassiveRange;
            default: return 0f;
        }
    }

    private static void TorpedoPlan(Torpedo t, Color col, Camera cam, float wppScale)
    {
        ParachuteFall(t, col, cam, wppScale);
        AmmunitionParameters ap = t._ap;
        Vector3 pos = t.transform.position;
        WeaponBase.FlightStage stage = t._flightStage;
        Color sonar = SonarColor;

        // run-out: to the aim point, then the search starts where BearingLaunchPrediction.ShouldEnterTorpedoSearch says
        if (!IsSearching(stage) && AimPoint(t, out Vector3 aim))
        {
            EnableZone(t, aim, sonar, cam, wppScale);
        }

        float v = Mathf.Max(ap._searchVelocityInKnots, 1f) * KnotsToUnits;
        bool reattacking = stage == WeaponBase.FlightStage.Reattack || stage == WeaponBase.FlightStage.ReattackCircle;
        // Torpedo_States.Reattack only circles with ReattackMode Circle; with None (every decoy torpedo, and the torpedoes whose
        // ammunition sets ReattackMode=0) it runs straight on at full speed, holding its depth. A decoy (no seeker) in terminal
        // approach has no echo to steer by either: straight on too.
        bool straight = (reattacking && ap._reattackMode != AmmunitionParameters.ReattackMode.Circle)
                        || (IsDecoyTorpedo(t) && (stage == WeaponBase.FlightStage.TerminalApproach || stage == WeaponBase.FlightStage.EnterSearchMode));
        if (straight)
        {
            StraightRun(t, sonar, cam, wppScale, IsDecoyTorpedo(t) ? S.NoteDecoyRun.T : S.NoteReattackStraight.T);
            return;
        }
        switch (stage)
        {
            case WeaponBase.FlightStage.EnterCircleSearch:
            case WeaponBase.FlightStage.PerformCircleSearch:
                // the loops still to come (fixed in the world) and the total area they scan
                CircleScan(t, sonar, cam, wppScale);
                break;
            case WeaponBase.FlightStage.Reattack:
            case WeaponBase.FlightStage.ReattackCircle:
            {
                // turning at a constant rate at search speed: a circle of radius v / w, centred on the turn side (fixed while it turns)
                float degPerSec = ap._reattackCircleDegreesPerSecond;
                if (Mathf.Abs(degPerSec) < 0.01f) break;
                float r = v / (Mathf.Abs(degPerSec) * Mathf.Deg2Rad);
                Vector3 side = t.transform.right;
                side.y = 0f;
                side.Normalize();
                Vector3 centre = SteadyCentre(t, pos + side * (r * Mathf.Sign(degPerSec)), r);
                Ring(centre, r, sonar, 0.5f);
                Notes.Add((centre - new Vector3(0f, 0f, r), S.NoteReattackCircle.T, sonar));
                ReattackScan(centre, r, ap, sonar, cam, wppScale);
                break;
            }
            case WeaponBase.FlightStage.EnterSnakeSearch:
            case WeaponBase.FlightStage.PerformSnakeSearch:
                // the whole snake track from where the search began (fixed in the world) and the band it scans
                SnakeScan(t, sonar, cam, wppScale);
                break;
            // ladder search: nothing drawn (no stock torpedo uses it)
            case WeaponBase.FlightStage.EnterSpiralSearch:
            case WeaponBase.FlightStage.SpiralSearchDown:
            case WeaponBase.FlightStage.SpiralSearchUp:
            {
                // spiral: circling right (SpiralSearchDown/Up rotate at 0.0159 x speed / SpiralSearchRadius deg/s, at most the max turn
                // rate: a circle of SpiralSearchRadius nm) while it climbs and dives between the search depth and the shallow spiral
                // depth; the circle is fixed while it turns, with the ring its seeker scans
                float spiralRate = SpiralRate(t, ap);
                if (spiralRate > 0.01f)
                {
                    float sr = v / (spiralRate * Mathf.Deg2Rad);
                    Vector3 sside = t.transform.right;
                    sside.y = 0f;
                    sside.Normalize();
                    Vector3 sc = SteadyCentre(t, pos + sside * sr, sr);
                    Ring(sc, sr, sonar, 0.5f);
                    Notes.Add((sc - new Vector3(0f, 0f, sr), S.NoteSpiralCircle.T, sonar));
                    ReattackScan(sc, sr, ap, sonar, cam, wppScale, innerRing: false);
                    // the depths it searches between, as an I-shaped column standing on the north point of the ring (fixed: the ring's
                    // centre is held), hung from the sea surface by a thin line, labelled
                    DepthColumn(sc + new Vector3(0f, 0f, sr), t._minSpiralSearchDepth, t.SearchDepth, sonar, cam, wppScale);
                }
                // at the torpedo: the column between the shallow spiral depth and the search depth
                Line(new Vector3(pos.x, t._minSpiralSearchDepth, pos.z), new Vector3(pos.x, t.SearchDepth, pos.z), sonar, 0.6f, 0.6f);
                break;
            }
        }
    }

    /// <summary>
    /// A vertical column at a point (x, z) from depth a to depth b (Unity y, below 0), with notches across both ends like a capital
    /// I, a thin line up to the sea surface with a short mark there, and the depths as a label at its middle.
    /// </summary>
    private static void DepthColumn(Vector3 at, float a, float b, Color col, Camera cam, float wppScale)
    {
        float top = Mathf.Max(a, b), bottom = Mathf.Min(a, b);
        Vector3 surface = new Vector3(at.x, 0f, at.z), up = new Vector3(at.x, top, at.z), down = new Vector3(at.x, bottom, at.z);
        Line(surface, up, col, 0.3f, 0.3f);
        Line(up, down, col, 0.9f, 0.9f);
        void Notch(Vector3 p, float pixels, float alpha)
        {
            float depth = Mathf.Max(0.001f, Vector3.Dot(p - cam.transform.position, cam.transform.forward));
            Vector3 side = cam.transform.right * Sz(pixels, wppScale * depth);
            Line(p - side, p + side, col, alpha, alpha);
        }
        Notch(up, 5f, 0.9f);
        Notch(down, 5f, 0.9f);
        Notch(surface, 3f, 0.4f);
        float topFt = -top * Runner.MetersPerUnit * 3.28084f, bottomFt = -bottom * Runner.MetersPerUnit * 3.28084f;
        Notes.Add(((up + down) * 0.5f, S.NoteSearchDepth.F(topFt, bottomFt), col));
    }

    /// <summary>A torpedo running straight on: dashed along its heading for the run it has left (at most 20 nm), with a note.</summary>
    private static void StraightRun(Torpedo t, Color col, Camera cam, float wppScale, string note)
    {
        Vector3 pos = t.transform.position;
        Vector3 dir = t.transform.forward;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-8f) return;
        dir.Normalize();
        float run = RunLeft(t);
        float length = Mathf.Clamp(run > 0f ? run : 2f * Runner.UnitsPerNm, 0.5f, 20f * Runner.UnitsPerNm);
        Vector3 end = pos + dir * length;
        Dashed(pos, end, col, 0.55f, cam, wppScale);
        Cross(end, col, 0.8f, cam, wppScale, 4f);
        Notes.Add((pos + dir * Mathf.Min(length * 0.5f, 2f * Runner.UnitsPerNm), note, col));
        if (run > 0f) Notes.Add((end, S.NoteEndOfRun.T, col));
    }

    /// <summary>Distance a torpedo or missile can still run, from the game's remaining-range percentage of its maximum range.</summary>
    internal static float RunLeft(WeaponBase w)
    {
        // a torpedo with speed settings burns a fuel fraction against its range at the speed it runs (Torpedo.MoveTorpedo); the game
        // keeps the distance left at the present speed in RangeOnMap - the max-range figure below is short at search speed
        if (w is Torpedo t && t._ap != null && t._ap._torpedoSpeedSettings.Count > 0) return Mathf.Max(0f, t.RangeOnMap.Value);
        if (w._ap == null || w._ap._launchRangesInUnity.y <= 0f) return 0f;
        return Mathf.Max(0f, w._remainingRangePercent) * 0.01f * w._ap._launchRangesInUnity.y;
    }

    // ---- ballistic weapons -------------------------------------------------------------------------------------

    private static void SplashPoint(WeaponBase wb, Color col, Camera cam, float wppScale)
    {
        if (wb.transform.position.y <= 0.02f || !AimPoint(wb, out Vector3 aim)) return;
        Vector3 splash = new Vector3(aim.x, 0f, aim.z);
        // the game flies them on an arc tuned to land on the aim point; draw it as a curve leaving along the current velocity
        Vector3 p0 = wb.transform.position, v = wb.UnityVelocityVector;
        float vh = new Vector2(v.x, v.z).magnitude;
        float tFlight = vh > 1e-4f ? FlatDistance(p0, splash) / vh : 0f;
        Vector3 p1 = tFlight > 0f ? p0 + v * (tFlight * 0.5f) : (p0 + splash) * 0.5f;
        const int steps = 24;
        Vector3 prev = p0;
        for (int i = 1; i <= steps; i++)
        {
            float s = i / (float)steps;
            Vector3 p = (1f - s) * (1f - s) * p0 + 2f * (1f - s) * s * p1 + s * s * splash;
            if (i % 2 == 0) Line(prev, p, col, 0.5f, 0.5f);
            prev = p;
        }
        Cross(splash, col, 0.9f, cam, wppScale, 5f);
        Notes.Add((splash, string.IsNullOrEmpty(wb.ClassNameShort) ? S.NoteSplash.T : S.NoteNamedSplash.F(wb.ClassNameShort), col));
    }

    /// <summary>Free fall: the arc and impact point from the game's own estimator (gravity as the bomb uses it, no drag, as the game).</summary>
    private static void FallPlan(WeaponBase wb, Color col, Camera cam, float wppScale)
    {
        if (wb._ap._guidanceType != AmmunitionParameters.GuidanceType.None) return;
        if (wb is Bomb b && (b._ap._subType == Ammunition.Type.Sonobuoy || b._ap._subType == Ammunition.Type.Paratrooper || b._ap._subType == Ammunition.Type.Fueltank)) return;
        Vector3 pos = wb.transform.position;
        if (pos.y <= 0.02f) return;
        Vector3 vel = wb.UnityVelocityVector;
        float g = Mathf.Max(wb._ap._gravity, 0.1f) * 0.0148809375f;
        if (!Ballistics.GetEstimatedBombImpactPoint(pos, vel, g, 0f, out Vector3 impact, out float tti) || tti <= 0f || tti > 300f) return;
        const int steps = 24;
        Vector3 prev = pos;
        for (int i = 1; i <= steps; i++)
        {
            float t = tti * i / steps;
            Vector3 p = pos + vel * t + 0.5f * g * t * t * Vector3.down;
            if (i % 2 == 0) Line(prev, p, col, 0.45f, 0.45f);
            prev = p;
        }
        Cross(impact, col, 0.95f, cam, wppScale, 5f);
        Notes.Add((impact, S.NoteImpact.F(tti), col));
    }

    /// <summary>Depth charges: the fuze depth (set at launch to the target's depth, or the charge's maximum depth) below the splash.</summary>
    private static void DepthFuze(WeaponBase wb, Color col, Camera cam, float wppScale)
    {
        float depth = 0f;
        if (wb is Bomb b && b._ap._subType == Ammunition.Type.AirDepthCharge) depth = b._detonationDepth;
        else if (wb is RBU rbu)
        {
            if (!_rbuBound)
            {
                _rbuBound = true;
                try { _rbuDetonationDepth = AccessTools.FieldRefAccess<RBU, float>("_detonationDepth"); }
                catch (System.Exception e) { Plugin.LogOnce("rbu-depth", e); }
            }
            if (_rbuDetonationDepth != null) depth = _rbuDetonationDepth(rbu);
        }
        if (!(depth < -0.01f)) return;
        Vector3 pos = wb.transform.position;
        Vector3 surface = new Vector3(pos.x, 0f, pos.z), fuze = new Vector3(pos.x, depth, pos.z);
        if (pos.y > 0.02f && AimPoint(wb, out Vector3 aim))
        {
            surface = new Vector3(aim.x, 0f, aim.z);
            fuze = new Vector3(aim.x, depth, aim.z);
        }
        Dashed(surface, fuze, col, 0.55f, cam, wppScale);
        Tick(fuze, cam.transform.right, col, cam, wppScale, S.NoteFuze.F(-depth * Runner.MetersPerUnit * 3.28084f));
    }

    // ---- anti-radiation missiles and laser designators ---------------------------------------------------------


    private static void Lasers(ObjectBaseParameters obp, Camera cam, float wppScale)
    {
        if (!Plugin.ShowLasers.Value || obp._laserSystems == null) return;
        foreach (SensorSystemLaserDesignator laser in obp._laserSystems)
        {
            if (laser == null || !laser.IsOn.Value) continue;
            Vector3 from = LaserFrom(laser);
            foreach (ObjectBase target in laser._associatedTargets)
                if (target != null && !target.IsDestroyed) LaserBeam(laser, from, target, cam, wppScale);
            if (laser._targetObject != null && !laser._targetObject.IsDestroyed && !laser._associatedTargets.Contains(laser._targetObject))
                LaserBeam(laser, from, laser._targetObject, cam, wppScale);
        }
    }

    /// <summary>
    /// Where a laser beam starts (to-do 125): the game's own sensor position, unless the laser is an aircraft's built-in one on a Dummy mount
    /// (every base-game designator: Mount=Dummy, no MountPosition - the beam would start at the aircraft's middle); then the designator's
    /// point from the model (Radome.DesignatorPoint: sensor part, glass window, small part under the nose, angled nose face, belly bump,
    /// else the family average under the chin). A mount that names a real model part keeps the game's position.
    /// </summary>
    private static Vector3 LaserFrom(SensorSystemLaserDesignator laser)
    {
        Vector3 from = laser.SensorPosition;
        ObjectBase owner = laser._baseObject;
        if (owner == null || !owner.IsAirUnit) return from;
        GameObject mount = laser._mountObject;
        if (mount != null)
        {
            Vector3 local = owner.transform.InverseTransformPoint(mount.transform.position);
            bool atOrigin = local.sqrMagnitude < 1e-10f;
            if (!atOrigin || mount.GetComponentInChildren<MeshFilter>() != null) return from;   // a real part: the game's point is right
        }
        return Radome.DesignatorPoint(owner, out Vector3 p, out _) ? p : from;
    }

    /// <summary>
    /// Jammers that are on: a zigzag to what they jam - the unit or point an offensive jammer is set on (SensorSystemECM
    /// _associatedTarget / _associatedTargetPosition) and each weapon a defensive jammer is working on (ECM._jammedWeapons).
    /// </summary>
    private static void Jammers(ObjectBaseParameters obp, Camera cam, float wppScale)
    {
        if (!Plugin.ShowJamming.Value || obp._ecmSystems == null) return;
        foreach (SensorSystemECM ecm in obp._ecmSystems)
        {
            if (ecm == null || !ecm.IsOn.Value) continue;
            if (Views.Unseen(ecm._baseObject)) continue;
            Vector3 from = ecm.SensorPosition;
            if (Views.Flat && ecm._baseObject != null && Runner.DrawnShift.TryGetValue(ecm._baseObject, out Vector3 lie)) from += lie;
            // offensive jamming: the game jams what lies within JamConeFov / 2 of the line to the target point, in yaw only
            // (SensorSystemECM), out to the jammer's MaxRange - a flat wedge on the sea
            if (ecm._ecm?._ep != null)
            {
                if (DrawLog.On) DrawLog.Tag($"{DrawLog.Name(ecm._baseObject)} jammer {ecm._systemName} on {DrawLog.Name(ecm._associatedTarget)}", "Jamming");
                Vector3 jamAt = ecm._associatedTarget != null ? ecm._associatedTarget.transform.position : default;
                // (strict fair: aimed at where its track is drawn, nothing at an untracked one)
                if (ecm._associatedTarget != null && !ecm._associatedTarget.IsDestroyed)
                {
                    if (LinkEnd(ecm._associatedTarget, ref jamAt))
                        JamWedge(from, jamAt, ecm._ecm._ep._jamConeFov * 0.5f, ecm._ecm._ep._maxRange);
                }
                else if (ecm._geoPositionTargeted)
                    JamWedge(from, ecm._associatedTargetPosition.ToUnity(), ecm._ecm._ep._jamConeFov * 0.5f, ecm._ecm._ep._maxRange);
            }
            if (ecm._ecm?._jammedWeapons == null) continue;
            foreach (var kv in ecm._ecm._jammedWeapons)
                if (kv.Key != null && !kv.Key.IsDestroyed)
                {
                    Vector3 jammed = kv.Key.transform.position;
                    if (!Views.Flat || LinkEnd(kv.Key, ref jammed)) Zigzag(from, jammed, cam, wppScale);
                }
        }
    }

    /// <summary>A wedge lying on the sea from below the jammer towards the jammed point: edge lines, an arc at the end and a faint fill.</summary>
    private static void JamWedge(Vector3 jammer, Vector3 toward, float halfDeg, float range)
    {
        Vector3 o = new Vector3(jammer.x, 0f, jammer.z);
        Vector3 d = toward - jammer;
        d.y = 0f;
        if (d.sqrMagnitude < 1e-8f) return;
        float heading = Mathf.Atan2(d.x, d.z);
        float half = Mathf.Clamp(halfDeg, 0.5f, 90f) * Mathf.Deg2Rad;
        float r = Mathf.Clamp(range > 0f ? range : d.magnitude, 0.5f, 200f * Runner.UnitsPerNm);
        Color col = Style.Jamming;
        const int steps = 24;
        Vector3 Edge(float a) => o + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r;
        Vector3 left = Edge(heading - half), right = Edge(heading + half);
        DrawLog.Shape("jam wedge", o, Edge(heading), r * Mathf.Sin(half));
        Line(o, left, col, 0.6f, 0.15f * HorizonFactor(left));
        Line(o, right, col, 0.6f, 0.15f * HorizonFactor(right));
        Vector3 prev = left;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 next = Edge(heading - half + 2f * half * i / steps);
            float a = 0.25f * HorizonFactor(next);
            Line(prev, next, col, a, a);
            Tri(o, Alpha(col, 0.10f), prev, Alpha(col, 0.015f), next, Alpha(col, 0.015f));
            prev = next;
        }
    }

    private static void Zigzag(Vector3 a, Vector3 b, Camera cam, float wppScale)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f) return;
        Vector3 mid = (a + b) * 0.5f;
        float depth = Mathf.Max(0.001f, Vector3.Dot(mid - cam.transform.position, cam.transform.forward));
        float amp = Sz(4f, wppScale * depth);
        Vector3 side = Vector3.Cross(d / len, cam.transform.forward);
        if (side.sqrMagnitude < 1e-6f) side = cam.transform.right;
        side.Normalize();
        int n = Mathf.Clamp(Mathf.RoundToInt(len / (12f * wppScale * depth)), 4, 200);
        Vector3 prev = a;
        for (int i = 1; i <= n; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, i / (float)n) + (i < n ? side * (i % 2 == 0 ? amp : -amp) : Vector3.zero);
            Line(prev, p, Style.Jamming, 0.7f, 0.7f);
            prev = p;
        }
    }

    private static readonly System.Reflection.MethodInfo _tryDesignate =
        AccessTools.Method(typeof(SensorSystemLaserDesignator), "TryDesignateTargetWithLaser");

    /// <summary>
    /// The laser to its target. The game keeps a designator "highlighting" a target while it holds it in a channel, but a laser-guided
    /// seeker only sees the spot while the designator can really lase it right now (SensorSystemLaserDesignator.TryDesignateTargetWithLaser:
    /// within its MaxRange, in its field of view, daylight or night-capable, above the horizon, the first unit its ray meets) - the
    /// AI's designator drifts just past its range. A beam the bombs cannot see is drawn faint red with why.
    /// </summary>
    private static void LaserBeam(SensorSystemLaserDesignator laser, Vector3 from, ObjectBase target, Camera cam, float wppScale)
    {
        Vector3 spot = target.transform.position;
        if (!LinkEnd(target, ref spot)) return;   // strict fair: to where its track is drawn, none to an untracked one
        bool lit = true;
        // initiating = true for a target the designator points at but does not hold in a channel yet: with false the game's test
        // answers "no" for it before checking anything, and the beam was drawn red whatever the truth (found 2026-11-11, to-do 32)
        bool held = laser._associatedTargets.Contains(target);
        try { if (_tryDesignate != null) lit = (_tryDesignate.Invoke(laser, new object[] { target, !held }) as ObjectBase) == target; }
        catch (System.Exception e) { Plugin.LogOnce("laser-lit", e); }
        Color col = lit ? Style.Laser : Style.Warning;
        float a = lit ? 0.85f : 0.35f;
        // a straight tube of fixed radius (user 2026-11-09: "frustum with both bases the same radius"), glowing soft, rounded end;
        // no thin line through it (user: "supposed to be gone")
        // real size, but at least LaserMinWidthPx on screen at each end (so it widens on screen only where it would vanish)
        float lr = Plugin.LaserRadiusM.Value / Runner.MetersPerUnit;
        if (lr > 0f)
        {
            Vector3 cp = cam.transform.position, cf = cam.transform.forward;
            float px = 0.5f * Plugin.LaserMinWidthPx.Value * wppScale;
            float rFrom = Mathf.Max(lr, px * Mathf.Max(0.001f, Vector3.Dot(from - cp, cf)));
            float rSpot = Mathf.Max(lr, px * Mathf.Max(0.001f, Vector3.Dot(spot - cp, cf)));
            Frustum(from, rFrom, spot, rSpot, col, a * 0.5f, default, 0, true);
        }
        else Line(from, spot, col, a, a);   // radius 0: the old thin line
        // (no ring at the spot - user 2026-11-09: "remove the circle for the laser drawn at target")
        if (!lit)
        {
            float range = (spot - from).magnitude;
            string why = range > laser._maxRange ? S.NoteLaserRange.F(range / Runner.UnitsPerNm, laser._maxRange / Runner.UnitsPerNm) : S.NoteLaserOff.T;
            Notes.Add(((from + spot) * 0.5f, why, Style.Warning));
        }
    }
}
