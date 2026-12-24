using System;
using System.Collections.Generic;
using SeaPower;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// A missile flown before it is fired, by the game's own rules (Missile.cs) and as far as it can be with its own code: the stages of a flight from
/// Missile.CreateWaypointConfigs, the point to steer for from Waypoint.UpdateAndGetActiveWaypoint (made to run without a missile), thrust, drag, best loft height and
/// turn limits from MissileSimulator and WeaponBase. So every weapon flies as its file says, also other mods'. What is written anew here is what
/// lies between them: drop, boost, turning the nose, when a stage begins.
/// </summary>
internal static class Flight
{
    private const float KnotsToUnits = Game.KnotsToUnits;
    private const float Gravity = Game.Gravity;

    /// <summary>What it is let go with: from where, which way its nose looks, and how the aircraft or ship moves.</summary>
    internal struct Start
    {
        public bool Air;
        public Vector3 At, Nose, Up, Forward;
        public float Knots;
        public Start(ObjectBase source, Vector3 at, Vector3 nose)
        {
            GameObject root = source.getRootGameObject();   // (what the game carries it along with, also while the aircraft rolls and dodges)
            Transform body = root != null ? root.transform : source.transform;
            Air = source.IsAirUnit; At = at; Nose = nose; Up = body.up; Forward = body.forward; Knots = source._velocityInKnots;
        }
    }

    /// <summary>Flies from its launch towards end (where it meets its target) and writes the way. seen: where the target is at the launch - the height to climb to is chosen for that distance. False: it does not get there. aims: for the check against real
    /// flights only - the point it aimed at at each time (seconds since launch, place).</summary>
    internal static bool Fly(List<Vector3> way, Start start, AmmunitionParameters ap, Vector3 end, Vector3 seen, ObjectBase target, bool atAir, List<(float T, Vector3 At)> aims = null, float given = -1f)
    {
        bool there = Run(way, start, ap, end, seen, target, atAir, aims, given);
        // (steering switches to and fro between holding its height and going down: each step a hair up or down, not something to look at)
        for (int pass = 0; pass < 2; pass++)
        {
            Vector3 before = way.Count > 0 ? way[0] : default;
            for (int i = 1; i < way.Count - 1; i++) { Vector3 here = way[i]; way[i] = (before + here * 2f + way[i + 1]) * 0.25f; before = here; }
        }
        return there;
    }

    private static bool Run(List<Vector3> way, Start start, AmmunitionParameters ap, Vector3 end, Vector3 seen, ObjectBase target, bool atAir, List<(float T, Vector3 At)> aims, float given)
    {
        bool air = start.Air, simple = ap.Kinematics == AmmunitionParameters.KinematicsLevel.None;
        Vector3 pos = start.At, carried = start.Forward * (start.Knots * KnotsToUnits), nose = start.Nose;
        float knots = air ? start.Knots : 0f, t = 0f, dropped = 0f;
        int aimed = 0;
        if (aims != null && aims.Count > 0) end = aims[0].At;

        // let go: falling along with the aircraft
        if (air && ap._dropDuration > 0f)
        {
            Vector3 fall = -start.Up * (ap._dropEjectVelocityInKnots * KnotsToUnits);
            for (; dropped < ap._dropDuration; dropped += 0.1f)
            {
                fall += Vector3.down * (Gravity * 0.1f);
                pos += (fall + start.Forward * (knots * KnotsToUnits)) * 0.1f;
                way.Add(pos);
            }
            if (Mathf.Abs(nose.y) > 0.01f) nose = Turn(nose, new Vector3(nose.x, 0f, nose.z).normalized, GameCode.FallTurn * Mathf.Deg2Rad * ap._dropDuration);
        }
        if (pos.y < 0f) { pos.y = 0f; way.Add(pos); if (nose.y < 0.3f) nose = new Vector3(nose.x, 0.5f, nose.z).normalized; }   // (from under water)

        // the stages of its flight
        Vector3 launch = pos;
        GeoPosition aim = Geo(end), last = Geo(launch);
        var made = new Missile.WaypointCreationContext
        {
            Ap = ap, IsAirTarget = atAir, TerrainFollow = ap._terrainFollowFlight, UsingSubmunition = target != null && ap.IsTorpedoDeliveryShot(target), StartAngle = Mathf.Asin(Mathf.Clamp(nose.y, -1f, 1f)) * Mathf.Rad2Deg,
            SelectivePopUpDisabled = ap._selectivePopUp && ap._terminalPopUpDist > 0f && target != null && !(target is Submarine) && !(target is Vessel small && small.VP._displacement <= GameCode.SmallShip), LaunchAltUnity = start.At.y,
        };
        float drag = ap.GetDragFactor(air);
        Loft = -1f;
        var stages = new List<Waypoint>();
        Waypoint.Context now = default;
        float top = float.MinValue;
        foreach (Missile.WaypointConfig c in Missile.CreateWaypointConfigs(made))
        {
            stages.Add(new Waypoint(new Waypoint.DistanceToTargetWaypoint(c.DistanceToTarget), c.Settings, now));
            if (c.Settings.PitchMode == Waypoint.ToHeightType.KappaLoft && c.Settings.LoftHeight.HasValue) top = Mathf.Max(top, c.Settings.LoftHeight.Value.Altitude);
        }
        if (!simple && top > float.MinValue)
        {
            // (Missile.TuneWaypoints: the best height to climb to, as if an aircraft turned and ran)
            Vector3 at = seen, run = target != null ? target.UnityVelocityVector : Vector3.zero;
            if (target != null && target.IsAirUnit)
            {
                MissileSimulator.FleePerformance f = MissileSimulator.GetFleePerformance(target);
                run = new Vector3(at.x - start.At.x, 0f, at.z - start.At.z).normalized * (f.MaxSpeedKnots * KnotsToUnits);
                at.y = Mathf.Clamp(f.EscapeAltUnity, 0f, at.y);
            }
            float least = Mathf.Max(start.At.y, at.y);
            if (top > least)
            {
                float best = Loft = given >= 0f ? given : MissileSimulator.SearchOptimalLoftAltitude(ap, start.At, at, run, start.Knots, air, drag, least, top);
                foreach (Waypoint w in stages)
                {
                    if (w.WpSettings.PitchMode != Waypoint.ToHeightType.KappaLoft || !w.WpSettings.LoftHeight.HasValue) continue;
                    Waypoint.HeightSettings h = w.WpSettings.LoftHeight.Value;
                    h.Altitude = best;
                    w.WpSettings.LoftHeight = h;
                    w.InvalidateLoftCache();
                }
            }
        }
        // (Missile.FastForwardWaypoints: those it is past already)
        while (stages.Count > 1 && Flat(pos, seen) <= ((Waypoint.DistanceToTargetWaypoint)stages[0].Wp).Distance) stages.RemoveAt(0);

        if (aims != null) Note = Stages(stages) + $" of {top / Orders.Foot:0}";

        float burn = MissileSimulator.BurnEndTime(ap, air), straight = Mathf.Max(0f, ap._initialFlightPhaseDuration), terminalAfter = ap._terminalDelay >= 0f ? ap._terminalDelay : BearingLaunchPrediction.MissileGoActiveTime(ap) * 0.8f;
        float life = ap._maxFlightTime > 0f ? ap._maxFlightTime : 600f, was = 0f, flatWas = float.MaxValue, gone = 0f, nearest = float.MaxValue, pitchWas = 0f, off = 0f;
        bool toBearing = !(atAir && air), arc = false, lined = false;
        // a mod may steer its first seconds: out along the launch axis, a turn on the spot, then its own flight (SensorViewLaunch; not for one let go in the air)
        SensorViewLaunch by = air || Plain ? null : SensorViewApi.LaunchOf(ap);
        const float metre = 1f / Game.MetresPerUnit;
        int part = by == null ? 4 : 0;                       // 0 straight, 1 turning, 2 its climb stops, 3 handing over, 4 its own flight
        Vector3 axis = nose, moves = by == null ? default : axis * (by.EjectionSpeed * metre) + carried;
        bool cold = by != null && (by.Soft || by.EjectFirst);
        float unlit = 0f, inPart = 0f, away = 0f, climb0 = 0f, steep = Mathf.Asin(Mathf.Clamp(axis.y, -1f, 1f)) * Mathf.Rad2Deg;
        if (by != null && by.ReplacesStraight) straight = 0f;
        if (cold) knots = moves.magnitude / KnotsToUnits;
        int stage = 0;                                       // 1 loft, 2 sea skimming, 3 final height, 4 terminal
        float cruise = 0f;                                   // since when it cruises
        bool calm = false;                                   // flies level and steady: long steps do
        Steps = 0;
        for (; Steps < Budget && t < life; Steps++)
        {
            if (aims != null) { while (aimed < aims.Count - 1 && aims[aimed].T < t + dropped) aimed++; end = aims[aimed].At; aim = Geo(end); }
            Vector3 togo = end - pos;
            float dist = togo.magnitude, flat = Flat(pos, end), v = Mathf.Max(knots * KnotsToUnits, 1e-4f), rate = WeaponBase.GLimitedTurnRate(ap, knots), facing = Vector3.Angle(nose, togo);
            // it is there, or has gone by
            if (dist < Mathf.Max(v * 0.05f, 0.02f)) { way.Add(end); return true; }
            bool closer = flat <= flatWas;
            flatWas = flat;
            if (facing < 60f) lined = true;
            if (dist < nearest) nearest = dist;
            else if (lined && facing > 90f && !closer)   // (high on a steep climb the target lies behind too, but it still comes nearer over the ground)
            {
                bool hit = nearest < Mathf.Max(0.45f, v * 0.06f);   // (30 m: its fuze or the last correction)
                if (hit) way.Add(end);
                return hit;
            }
            // a cruise: level at its height, its speed and its course held. Nothing changes until the next stage, so it goes there at once
            if (!calm) cruise = t;
            else if (simple && aims == null && t - cruise > 5f)
            {
                float next = 0f;
                void Stop(float d) { if (d < flat) next = Mathf.Max(next, d); }
                foreach (Waypoint w in stages) if (w.Wp is Waypoint.DistanceToTargetWaypoint far) Stop(far.Distance);
                Stop(ap._terminalApproachDist); Stop(ap._finalFlightPhaseDistToTargetUnity); Stop(ap._seaSkimmingStartDistToTargetUnity); Stop(ap._terminalPopUpDist);
                float run = Mathf.Min(flat - next - v * 10f, Mathf.Min((life - t) * v, ap._launchRangesInUnity.y - gone));
                if (run > v * 5f)
                {
                    Vector3 there = pos + new Vector3(togo.x, 0f, togo.z).normalized * run;
                    int parts = Mathf.CeilToInt(run / Game.UnitsPerNm);
                    for (int i = 1; i <= parts; i++) way.Add(Vector3.Lerp(pos, there, (float)i / parts));
                    pos = there; gone += run; t += run / v; cruise = t; flatWas = float.MaxValue; nearest = float.MaxValue;
                    continue;
                }
            }
            float dt = Mathf.Clamp(dist / v / 60f, 0.02f, 0.4f);
            if (calm) dt = Mathf.Max(dt, dist / v / 1000f);
            // (low over the sea: never so long that it could turn down and lose half its height in one step)
            if (t >= straight && pos.y > 0f) dt = Mathf.Min(dt, Mathf.Max(0.05f, Mathf.Sqrt(pos.y * 0.5f / (v * Mathf.Max(rate, 1f) * Mathf.Deg2Rad))));
            if (t < straight + 1f || facing > 3f && dist < v * 6f) dt = Mathf.Min(dt, 0.05f);
            if (part < 4) dt = 0.03f;
            else if (off > 2f) dt = Mathf.Min(dt, 0.1f);     // (still turning: long steps made small stairs)

            // ---- which stage it is in (Missile.MaintainHeight): the simple ones fly each at its own speed
            if (t >= straight)
            {
                if (flat < ap._terminalApproachDist && t + dropped >= terminalAfter) stage = 4;
                else if (stage < 4 && flat < ap._finalFlightPhaseDistToTargetUnity) stage = 3;
                else if (stage <= 2 && flat < ap._seaSkimmingStartDistToTargetUnity && (ap._loftToSkim || stage != 1)) stage = 2;
                else if (stage <= 1) stage = 1;
            }

            // ---- the nose
            float pitch = -Mathf.Asin(Mathf.Clamp(nose.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (part < 4) { inPart += dt; if (part < 2 && t > by.MaxSeconds) part = by.StopsClimb ? 2 : 3; }
            if (part == 0) { if (away >= by.Clearance) { part = 1; if (!by.Soft) cold = false; } }
            else if (t >= straight || air && atAir)   // (a launch control turns it only where the game steers: not in the straight first part, unless that is replaced)
            {
                now.UnityPosition = pos;
                now.GeoPosition = Geo(pos);
                now.VelocityVector = nose * v;
                now.FlatVelocity = new Vector2(nose.x, nose.z).magnitude * v;
                now.StallSpeedKnots = ap.MinVelocity;
                now.MotorBurning = t < burn;
                now.LastWaypoint = last;
                foreach (Waypoint w in stages) w.UpdateContext(now);
                if (!arc)
                {
                    // (Missile.UpdateLaunchArcGuidanceStart: a straight line to the target begins only once it no longer climbs over it)
                    Waypoint.ToHeightType kind = stages.Count > 0 ? stages[0].WpSettings.PitchMode : Waypoint.ToHeightType.Immediate;
                    bool line = kind == Waypoint.ToHeightType.Linear || kind == Waypoint.ToHeightType.AggressiveArc || kind == Waypoint.ToHeightType.SlowArc;
                    if (line && Mathf.Atan2(nose.y, Mathf.Max(new Vector2(nose.x, nose.z).magnitude, 1e-3f)) > Mathf.Atan2(togo.y, Mathf.Max(flat, 1e-3f))) last = now.GeoPosition;
                    else arc = true;
                }
                Waypoint.UpdateAndGetActiveWaypoint(ref stages, ref last, aim, dt);
                Vector3 goal = end, after = end;
                bool loft = false;
                if (stages.Count > 0 && !stages[0].WpStatus.Done)
                {
                    goal = stages[0].WpStatus.DesiredPosition.ToUnity();
                    after = stages[0].WpStatus.FuturePosition.ToUnity();
                    loft = stages[0].WpSettings.PitchMode == Waypoint.ToHeightType.KappaLoft;
                }
                if (toBearing && (facing < 5f || t > straight + 10f)) toBearing = false;
                if (toBearing && ap._toBearingTurnRateDegrees > rate) rate = ap._toBearingTurnRateDegrees;
                if (!atAir && !loft && goal != after)
                {
                    // (Missile.SetMissileCourse: it holds its height as long as it can still make the bend later)
                    float most = toBearing && ap._toBearingTurnRateDegrees > 0f ? ap._toBearingTurnRateDegrees : ap._maxTurnRateDegrees, climb = nose.y * v;
                    Vector3 course = (after - goal).normalized, side = goal - pos;
                    float bend = Mathf.Abs(Mathf.Asin(Mathf.Clamp(course.y, -1f, 1f)) - Mathf.Asin(Mathf.Clamp(nose.y, -1f, 1f))) * Mathf.Rad2Deg;
                    float yaw = Vector3.Angle(new Vector3(nose.x, 0f, nose.z), new Vector3(side.x, 0f, side.z)), both = Mathf.Sqrt(yaw * yaw + bend * bend);
                    float share = both > 0.001f ? bend / both : 1f, left = climb != 0f ? (after.y - pos.y) / climb : 0f;
                    if (left > 0.1f && bend / left > most * share) goal.y = pos.y;
                }
                Vector3 want = goal - pos;
                if (want.sqrMagnitude > 1e-10f)
                {
                    want.Normalize();
                    off = Vector3.Angle(nose, want);
                    if (calm && off > 0.5f) dt = Mathf.Min(dt, 0.1f);   // (it begins to steer again)
                    if (part == 1)
                    {
                        if (by.FixedPitch.HasValue || by.RelativePitch.HasValue)
                        {
                            float up1 = Mathf.Clamp(by.FixedPitch ?? steep + by.RelativePitch.Value, -90f, 90f) * Mathf.Deg2Rad;
                            Vector3 level = new Vector3(want.x, 0f, want.z).normalized;
                            want = level * Mathf.Cos(up1) + Vector3.up * Mathf.Sin(up1);
                        }
                        nose = Turn(nose, want, by.TurnRate * Mathf.Deg2Rad * dt);
                        if (Vector3.Angle(nose, want) <= by.Tolerance) { part = by.StopsClimb ? 2 : 3; inPart = 0f; }
                        goto turned;
                    }
                    if (part == 2) goto turned;
                    float up = stage == 4 && ap._terminalVerticalTurnRate > 0f ? ap._terminalVerticalTurnRate : rate;
                    bool apart = simple ? Mathf.Abs(up - ap._maxTurnRateDegrees) > 1f : !atAir && Mathf.Abs(up - rate) > 1f;
                    if (apart)
                    {
                        float yaw = Mathf.MoveTowardsAngle(Mathf.Atan2(nose.x, nose.z) * Mathf.Rad2Deg, Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg, rate * dt);
                        float high = Mathf.MoveTowards(-pitch, Mathf.Asin(Mathf.Clamp(want.y, -1f, 1f)) * Mathf.Rad2Deg, up * dt);
                        nose = Quaternion.Euler(-high, yaw, 0f) * Vector3.forward;
                    }
                    else nose = Turn(nose, want, rate * Mathf.Deg2Rad * dt);
                }
            }
            else if (ap._performsSlightBallisticInitialFlight && pitch < -GameCode.BallisticFrom) nose = Turn(nose, new Vector3(nose.x, 0f, nose.z).normalized, GameCode.BallisticTurn * Mathf.Deg2Rad * dt);
            else if (air && !atAir && ap._dropDuration > 0f && Mathf.Abs(pitch) > GameCode.LevelFrom) nose = Turn(nose, new Vector3(nose.x, 0f, nose.z).normalized, GameCode.LevelTurn * Mathf.Deg2Rad * dt);

            turned:
            if (part == 2) { if (climb0 == 0f) climb0 = Mathf.Max(moves.y, 1e-5f); if (inPart >= by.StopSeconds) { part = 3; inPart = 0f; cold = false; } }
            if (part == 3) { if (cold) cold = false; if (inPart >= by.Handoff) part = 4; }

            // ---- its speed
            if (cold)
            {
                // (thrown out, its motor not lit yet)
                moves += Vector3.down * (Gravity * dt);
                if (part == 2) moves.y = Mathf.Min(moves.y, climb0 * Mathf.Clamp01(1f - inPart / Mathf.Max(by.StopSeconds, 0.01f)));
                pos += moves * dt;
                away += Mathf.Max(0f, Vector3.Dot(moves, axis)) * dt / metre;
                knots = Mathf.Max(moves.magnitude / KnotsToUnits, 1f);
                pitchWas = -Mathf.Asin(Mathf.Clamp(nose.y, -1f, 1f)) * Mathf.Rad2Deg;
                t += dt; unlit += dt;
                way.Add(pos);
                continue;
            }
            float push = MissileSimulator.CalculateThrustOverTime(ap, air, t - unlit, dt);
            if (simple)
            {
                float limit = stage == 4 && ap._terminalVelocityInKnots > 0f ? ap._terminalVelocityInKnots : stage == 1 && ap._maxLoftVelocityInKnots > 0f ? ap._maxLoftVelocityInKnots : ap._maxVelocityInKnots;
                knots = knots > limit ? Mathf.Max(limit, knots - ap._deceleration * 9.8f * 1.94384f * dt) : Mathf.Min(limit, knots + push);
            }
            else
            {
                float turned = (pitch - pitchWas) / dt;
                knots += push - MissileSimulator.CalculateDrag(pos.y, v, dt, pitch, drag, push > 0f, end.y, ap.LiftFactor, ap.MinVelocity, turned);
                if (push <= 0f && knots < ap.MinVelocity) return false;       // it stalls
            }
            pitchWas = pitch;
            knots = Mathf.Max(knots, 1f);
            calm = part == 4 && t > straight && off < 0.5f && Mathf.Abs(pitch) < 2f && Mathf.Abs(knots - was) <= dt;   // (a knot a second)
            was = knots;

            // (let go without a drop, it keeps what the ship or aircraft moved with, less and less, for two seconds)
            Vector3 go = nose * (knots * KnotsToUnits * dt);
            if (part < 4 && (by.KeepsMomentum || by.StopsClimb || part == 3 && by.Soft))
            {
                // (it goes on the way it went, more and more the way its nose points)
                float v1 = knots * KnotsToUnits;
                if (part == 3) moves = Vector3.Slerp(moves, nose * v1, Mathf.SmoothStep(0f, 1f, inPart / Mathf.Max(by.Handoff, 0.01f))).normalized * v1;
                else if (part > 0) moves = (moves + nose * Mathf.Max(0f, v1 - moves.magnitude)).normalized * v1;
                else moves = nose * v1;
                if (part == 2) moves.y = Mathf.Min(moves.y, climb0 * Mathf.Clamp01(1f - inPart / Mathf.Max(by.StopSeconds, 0.01f)));
                go = moves * dt;
            }
            away += part == 0 ? Vector3.Dot(go, axis) / metre : 0f;
            if (t < 2f && dropped <= 0f) go += carried * (dt * (1f - t / 2f));
            pos += go;
            gone += new Vector2(go.x, go.z).magnitude;
            t += dt;
            way.Add(pos);
            if (pos.y < 0f) { pos.y = 0f; way[way.Count - 1] = pos; return Flat(pos, end) < 1.5f; }
            if (simple && gone > ap._launchRangesInUnity.y * 1.01f) return false;   // out of fuel
        }
        return false;
    }

    /// <summary>For the check against real flights: the stages it was given.</summary>
    internal static string Note = "";
    /// <summary>For the same check: without what a mod does to its first seconds.</summary>
    internal static bool Plain;
    internal static float Loft = -1f;
    /// <summary>Steps the last one took, and the most it may: only against one that would circle for ever (many files give no longest flight time).</summary>
    internal static int Steps;
    internal const int Budget = 20000;
    internal static string Stages(List<Waypoint> all)
    {
        string s = "";
        foreach (Waypoint w in all) s += $" {(w.Wp is Waypoint.DistanceToTargetWaypoint d ? (d.Distance / Game.UnitsPerNm).ToString("0.0") : w.Wp.GetType().Name)}:{w.WpSettings.PitchMode}{(w.WpSettings.LoftHeight.HasValue ? "@" + (w.WpSettings.LoftHeight.Value.Altitude / Orders.Foot).ToString("0") : "")}";
        return s;
    }

    /// <summary>The nose turned by at most so many radians. (RotateTowards leaves out turns under a quarter of a degree unless it may change the length too: missiles sank slowly into the sea.)</summary>
    private static Vector3 Turn(Vector3 nose, Vector3 to, float most) => Vector3.RotateTowards(nose, to, most, most).normalized;
    private static GeoPosition Geo(Vector3 v) => new GeoPosition(v);
    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
