using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using SeaPower.Torpedo_States;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Torpedo search patterns, fixed in the world, from the game's own search states:
///  - snake (Torpedo_States.PerformSnakeSearch): heading = H + SnakeSearchAngle x sin(2 pi (t - t0) / SnakeSearchTurnCycleTime), H and t0 taken
///    when the search began, at search speed. The whole track is drawn from where the search began, and the total scan area as
///    a band along the base course (the track's swing plus the seeker's reach sideways).
///  - circle (Torpedo_States.PerformCircleSearch): turns a full circle at CircleDegreesPerSecond, runs straight on for
///    CircleMoveFwdAfterCircleInSeconds, again, until the fuel is gone. The loops still to come are drawn, and the total scan area
///    as a capsule from the first loop to the last (each loop reaches its radius plus the seeker's reach outwards).
///  - re-attack circle (Torpedo_States.Reattack, ReattackMode Circle): one circle for ever; the scan area is a ring.
///  - ASROC (and other weapons carrying a torpedo): the scan area its torpedo will search, at the splash point.
/// </summary>
internal static partial class Scene
{
    // (null when the game has no such field: Reflect.Field - the search patterns go, not the whole drawing)
    private static readonly AccessTools.FieldRef<Torpedo, StateMachine> _torpedoStates = Reflect.Field<Torpedo, StateMachine>("stateMachine");
    private static readonly AccessTools.FieldRef<PerformSnakeSearch, double> _snakeStart = Reflect.Field<PerformSnakeSearch, double>("_startSnakeSearchTime");
    private static readonly AccessTools.FieldRef<PerformCircleSearch, float> _circleAngle = Reflect.Field<PerformCircleSearch, float>("_circleSearchAngle");
    private static readonly AccessTools.FieldRef<PerformCircleSearch, bool> _circleDone = Reflect.Field<PerformCircleSearch, bool>("_circleCompleted");
    private static readonly AccessTools.FieldRef<PerformCircleSearch, double> _circleDoneTime = Reflect.Field<PerformCircleSearch, double>("_circleCompletedTime");

    /// <summary>The centre of the first search loop seen for each circling torpedo, so the scan area keeps its start.</summary>
    private static readonly Dictionary<Torpedo, Vector3> _firstLoop = new Dictionary<Torpedo, Vector3>();
    private static readonly List<Vector3> _scanPath = new List<Vector3>();

    private const float MaxSearchSeconds = 3600f;

    private static Vector3 HeadingDir(float deg)
    {
        float h = deg * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(h), 0f, Mathf.Cos(h));
    }

    /// <summary>How far the seeker reaches sideways when searching (active / passive range by its guidance); 0 = no scan area.</summary>
    private static float ScanRange(AmmunitionParameters ap)
    {
        switch (ap._guidanceType)
        {
            case AmmunitionParameters.GuidanceType.ActiveSonarHoming: return ap._seekerActiveRange;
            case AmmunitionParameters.GuidanceType.PassiveSonarHoming: return ap._seekerPassiveRange;
            case AmmunitionParameters.GuidanceType.ActivePassiveSonarHoming: return Mathf.Max(ap._seekerActiveRange, ap._seekerPassiveRange);
            default: return 0f;
        }
    }

    private static float SearchSpeed(AmmunitionParameters ap) => Mathf.Max(ap._searchVelocityInKnots, 1f) * KnotsToUnits;

    private static float SearchSeconds(float run, float v) => Mathf.Clamp(run > 0f ? run / v : 600f, 1f, MaxSearchSeconds);

    // ---- snake ------------------------------------------------------------------------------------------------------

    /// <summary>One torpedo's snake track, fixed in the world when its search is first seen (2026-11-10: it was worked out afresh and
    /// hung on the torpedo's position every frame, so the whole track shook with every small difference between the game's run and ours).</summary>
    private static readonly Dictionary<Torpedo, (double t0, Vector3 origin, float heading, float end)> _snakes =
        new Dictionary<Torpedo, (double, Vector3, float, float)>();
    private const float SnakeReanchor = 60f / GameNumbers.MetresPerUnit;   // the torpedo this far off the held track: the track is laid again

    /// <summary>A torpedo in snake search: its whole track from the search start (fixed in the world) and the band it scans.</summary>
    private static void SnakeScan(Torpedo t, Color col, Camera cam, float wppScale)
    {
        AmmunitionParameters ap = t._ap;
        double t0 = GameTime.missionElapsedTime;
        if (_torpedoStates != null && _snakeStart != null && _torpedoStates(t)?.CurrentState is PerformSnakeSearch snake) t0 = _snakeStart(snake);
        float since = Mathf.Max(0f, (float)(GameTime.missionElapsedTime - t0));
        Vector3 pos = t.transform.position;
        float v = SearchSpeed(ap);
        bool held = _snakes.TryGetValue(t, out var k) && System.Math.Abs(k.t0 - t0) < 0.5;
        if (held)
        {
            SnakePath(k.heading, k.end, since, ap, out Vector3 nowAt, out _);
            Vector3 off = k.origin + nowAt - pos;
            off.y = 0f;
            if (off.magnitude > SnakeReanchor) held = false;
        }
        if (!held)
        {
            float heading = t.EstimatedTargetHeading, end = since + SearchSeconds(RunLeft(t), v);
            SnakePath(heading, end, since, ap, out Vector3 nowAt, out _);
            k = (t0, new Vector3(pos.x - nowAt.x, 0f, pos.z - nowAt.z), heading, end);
            if (_snakes.Count > 100) _snakes.Clear();
            _snakes[t] = k;
        }
        SnakePath(k.heading, k.end, since, ap, out _, out float maxLat);
        Vector3 shift = new Vector3(k.origin.x, pos.y, k.origin.z);
        for (int i = 0; i < _scanPath.Count; i++) _scanPath[i] += shift;
        DrawSnake(k.heading, maxLat, ap, pos.y, col, cam, wppScale, S.NoteSnakeSearch.T);
    }

    /// <summary>
    /// The snake track in _scanPath, from the search start to the end of the run, placed so that it passes through 'at' at time
    /// 'now' (seconds since the search began). maxLat = the widest swing off the base course.
    /// </summary>
    private static void SnakeTrack(Vector3 at, float headingDeg, float now, float end, AmmunitionParameters ap, out float maxLat)
    {
        SnakePath(headingDeg, end, now, ap, out Vector3 atNow, out maxLat);
        Vector3 shift = new Vector3(at.x - atNow.x, at.y, at.z - atNow.z);
        for (int i = 0; i < _scanPath.Count; i++) _scanPath[i] += shift;
    }

    /// <summary>
    /// The snake track from the search start (at the origin) to 'end' seconds, in fixed time steps - the same points whatever
    /// 'now' is, so the drawn line does not crawl; atNow = where the torpedo is on it at 'now' (between two steps).
    /// </summary>
    private static void SnakePath(float headingDeg, float end, float now, AmmunitionParameters ap, out Vector3 atNow, out float maxLat)
    {
        float v = SearchSpeed(ap);
        float cycle = Mathf.Max(ap._snakeSearchTurnCycleTime, 0.5f);
        float w = 2f * Mathf.PI / cycle, amp = ap._snakeSearchAngle;
        float dt = Mathf.Clamp(cycle / 32f, 0.05f, 1f);
        Vector3 baseDir = HeadingDir(headingDeg), n = new Vector3(baseDir.z, 0f, -baseDir.x);
        _scanPath.Clear();
        Vector3 p = Vector3.zero;
        atNow = Vector3.zero;
        bool haveNow = false;
        maxLat = 0f;
        float tau = 0f;
        for (int guard = 0; tau < end && guard < 40000; guard++)
        {
            if (guard % 2 == 0) _scanPath.Add(p);
            maxLat = Mathf.Max(maxLat, Mathf.Abs(Vector3.Dot(p, n)));
            float step = Mathf.Min(dt, end - tau);
            Vector3 d = HeadingDir(headingDeg + amp * Mathf.Sin(w * tau)) * v;
            if (!haveNow && now <= tau + step) { atNow = p + d * Mathf.Max(0f, now - tau); haveNow = true; }
            p += d * step;
            tau += step;
        }
        _scanPath.Add(p);
        maxLat = Mathf.Max(maxLat, Mathf.Abs(Vector3.Dot(p, n)));
        if (!haveNow) atNow = p;
    }

    /// <summary>The track in _scanPath and its scan band: the base course through the track, the swing plus the seeker's sideways reach.</summary>
    private static void DrawSnake(float headingDeg, float maxLat, AmmunitionParameters ap, float y, Color col, Camera cam, float wppScale, string note)
    {
        if (_scanPath.Count < 2) return;
        for (int i = 1; i < _scanPath.Count; i++) Line(_scanPath[i - 1], _scanPath[i], col, 0.5f, 0.5f);
        Vector3 start = _scanPath[0], end = _scanPath[_scanPath.Count - 1];
        Notes.Add((Vector3.Lerp(start, end, 0.3f), note, col));
        float range = ScanRange(ap);
        if (range <= 0f) return;
        Vector3 dir = HeadingDir(headingDeg), n = new Vector3(dir.z, 0f, -dir.x);
        float half = Mathf.Clamp(ap._seekerFOV * 0.5f, 1f, 179f);
        float reach = range * Mathf.Sin(Mathf.Min(Mathf.Abs(ap._snakeSearchAngle) + half, 90f) * Mathf.Deg2Rad);
        // the track swings out to one side of its start line and back, so the band covers its real sideways extent plus the seeker's
        // reach either side; it starts at the search start and ends where the run ends (user 2026-11-10: "box should draw to the end of
        // the path rather than the max sensor range" - one seeker range past it left a stretch of box with no track in it)
        float lo = 0f, hi = 0f;
        for (int i = 0; i < _scanPath.Count; i++)
        {
            float lat = Vector3.Dot(_scanPath[i] - start, n);
            lo = Mathf.Min(lo, lat);
            hi = Mathf.Max(hi, lat);
        }
        float width = (hi - lo) * 0.5f + reach;
        float along1 = Vector3.Dot(end - start, dir);
        Vector3 origin = start + n * ((hi + lo) * 0.5f);
        origin.y = y;
        Band(origin, origin + dir * along1, n, width, ScanColor(col), cam, wppScale);
        Notes.Add((origin + dir * along1 + n * width, S.NoteScanWide.F(2f * width / Runner.UnitsPerNm), ScanColor(col)));
    }

    // ---- circle ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The centre of the circle a torpedo is turning on, held steady: worked out once (a turn radius to the turning side) and kept
    /// while the torpedo stays on that circle in the same stage, so it does not shake with the torpedo's frame-to-frame steps.
    /// </summary>
    private static readonly Dictionary<Torpedo, (Vector3 centre, WeaponBase.FlightStage stage, float radius)> _circles =
        new Dictionary<Torpedo, (Vector3, WeaponBase.FlightStage, float)>();

    internal static Vector3 SteadyCentre(Torpedo t, Vector3 computed, float r)
    {
        Vector3 pos = t.transform.position;
        if (_circles.TryGetValue(t, out var held) && held.stage == t._flightStage && Mathf.Abs(held.radius - r) < r * 0.05f)
        {
            float off = new Vector2(pos.x - held.centre.x, pos.z - held.centre.z).magnitude;
            if (Mathf.Abs(off - r) < r * 0.15f) return new Vector3(held.centre.x, pos.y, held.centre.z);
        }
        _circles[t] = (computed, t._flightStage, r);
        if (_circles.Count > 100) PruneCircles();
        return computed;
    }

    private static void PruneCircles()
    {
        var gone = new List<Torpedo>();
        foreach (var kv in _circles) if (kv.Key == null || kv.Key.IsDestroyed) gone.Add(kv.Key);
        foreach (Torpedo t in gone) _circles.Remove(t);
    }

    /// <summary>
    /// A torpedo in circle search, built from the game's loop rules rather than stepped (so it is steady): each loop is a full
    /// circle that ends where it began, on the heading the loops are counted from, then a straight run of
    /// CircleMoveFwdAfterCircleInSeconds; the next loop starts there. The current loop, the loops still to come (until the fuel is
    /// gone, at most 40) and the scan area from the first loop seen to the last.
    /// </summary>
    private static void CircleScan(Torpedo t, Color col, Camera cam, float wppScale)
    {
        AmmunitionParameters ap = t._ap;
        float rate = ap._circleDegreesPerSecond;
        if (Mathf.Abs(rate) < 0.01f) return;
        float angle = 0f;
        bool done = false;
        float doneFor = 0f;
        if (_torpedoStates != null && _circleAngle != null && _circleDone != null && _circleDoneTime != null
            && _torpedoStates(t)?.CurrentState is PerformCircleSearch circle)
        {
            angle = _circleAngle(circle);
            done = _circleDone(circle);
            doneFor = (float)(GameTime.missionElapsedTime - _circleDoneTime(circle));
        }
        Vector3 pos = t.transform.position;
        float v = SearchSpeed(ap), sgn = Mathf.Sign(rate);
        float r = v / (Mathf.Abs(rate) * Mathf.Deg2Rad);
        float fwd = Mathf.Max(0f, ap._circleMoveFwdAfterCircleInSeconds) * v;
        Vector3 dir = HeadingDir(t.EstimatedTargetHeading), right = new Vector3(dir.z, 0f, -dir.x);
        float budget = v * SearchSeconds(RunLeft(t), v);
        float loop = 2f * Mathf.PI * r;
        _centres.Clear();
        Vector3 start;   // where the next loop begins
        if (!done)
        {
            _legEnds.Remove(t);   // circling again: the next run gets its own end
            Vector3 h = HeadingDir(t.EstimatedTargetHeading + angle);
            Vector3 c0 = SteadyCentre(t, pos + new Vector3(h.z, 0f, -h.x) * (r * sgn), r);
            _centres.Add(c0);
            Ring(c0, r, col, 0.5f);
            budget -= loop * Mathf.Clamp01(1f - Mathf.Abs(angle) / 360f);
            Vector3 loopStart = c0 - right * (r * sgn);
            start = loopStart + dir * fwd;
            Line(loopStart, start, col, 0.5f, 0.5f);
        }
        else
        {
            _circles.Remove(t);   // between loops: the next loop gets its own centre
            float leg = Mathf.Max(0f, fwd - doneFor * v);
            // the run goes the way the torpedo points: the loops' heading plus what is left of the last turn (PerformCircleSearch)
            Vector3 runDir = t.transform.forward;
            runDir.y = 0f;
            if (runDir.sqrMagnitude > 1e-6f) dir = runDir.normalized;
            // where this straight run ends, worked out once per run (to-do 108: worked out from the torpedo every frame, the run's end and
            // every loop still to come moved with each speed / heading difference); kept while the same run lasts
            double doneAt = GameTime.missionElapsedTime - doneFor;
            // (laid again when the torpedo has drifted off the held run by more than SnakeReanchor, or the run's end is behind it)
            Vector3 fresh = pos + dir * leg;
            if (_legEnds.TryGetValue(t, out var held) && System.Math.Abs(held.doneAt - doneAt) < 0.5
                && new Vector2(held.end.x - fresh.x, held.end.z - fresh.z).magnitude < SnakeReanchor
                && Vector3.Dot(new Vector3(held.end.x - pos.x, 0f, held.end.z - pos.z), dir) >= 0f) start = held.end;
            else
            {
                start = fresh;
                if (_legEnds.Count > 100) PruneLegs();
                _legEnds[t] = (doneAt, start);
            }
            start.y = pos.y;
            Line(pos, start, col, 0.5f, 0.5f);
            budget -= new Vector2(start.x - pos.x, start.z - pos.z).magnitude;
        }
        start.y = pos.y;
        for (int k = 0; k < 40 && budget > 0f; k++)
        {
            Vector3 c = start + right * (r * sgn);
            _centres.Add(c);
            Ring(c, r, col, 0.35f);
            budget -= loop;
            if (budget <= 0f) break;
            Line(start, start + dir * fwd, col, 0.35f, 0.35f);
            start += dir * fwd;
            budget -= fwd;
        }
        if (_centres.Count == 0) return;
        Notes.Add((_centres[0] - new Vector3(0f, 0f, r), S.NoteCircleSearch.T, col));
        if (!_firstLoop.TryGetValue(t, out Vector3 first))
        {
            first = _centres[0];
            _firstLoop[t] = first;
            if (_firstLoop.Count > 100) PruneLoops();
        }
        _scanPath.Clear();
        DrawLoops(first, _centres[_centres.Count - 1], ap, pos.y, col, cam, wppScale, null);
    }

    private static readonly List<Vector3> _centres = new List<Vector3>();
    /// <summary>A circle-search torpedo between loops: when the straight run began (game time) and where it ends (CircleScan).</summary>
    private static readonly Dictionary<Torpedo, (double doneAt, Vector3 end)> _legEnds = new Dictionary<Torpedo, (double, Vector3)>();

    private static void PruneLegs()
    {
        var gone = new List<Torpedo>();
        foreach (var kv in _legEnds) if (kv.Key == null || kv.Key.IsDestroyed) gone.Add(kv.Key);
        foreach (Torpedo t in gone) _legEnds.Remove(t);
        if (_legEnds.Count > 100) _legEnds.Clear();
    }

    /// <summary>
    /// The circle-search track from now to the end of the run in _scanPath (from the game's loop rules), and the centre of each loop
    /// (the current one first). headingDeg = the heading the loops are counted from (EstimatedTargetHeading).
    /// </summary>
    private static List<Vector3> CircleTrack(Vector3 at, float headingDeg, float angle, bool done, float doneFor, float seconds, AmmunitionParameters ap)
    {
        _scanPath.Clear();
        _centres.Clear();
        float rate = ap._circleDegreesPerSecond;
        if (Mathf.Abs(rate) < 0.01f) return _centres;
        float v = SearchSpeed(ap);
        float r = v / (Mathf.Abs(rate) * Mathf.Deg2Rad);
        float fwd = Mathf.Max(0f, ap._circleMoveFwdAfterCircleInSeconds);
        float dt = Mathf.Clamp(2.5f / Mathf.Abs(rate), 0.05f, 1f);
        Vector3 p = at;
        bool newLoop = !done;
        int guard = 0;
        for (float tau = 0f; tau <= seconds && guard < 20000; tau += dt, guard++)
        {
            float h = headingDeg + angle;
            if (newLoop)
            {
                Vector3 d = HeadingDir(h);
                Vector3 right = new Vector3(d.z, 0f, -d.x);
                _centres.Add(p + right * (r * Mathf.Sign(rate)));
                newLoop = false;
            }
            if (guard % 2 == 0) _scanPath.Add(p);
            p += HeadingDir(h) * (v * dt);
            if (done)
            {
                doneFor += dt;
                if (doneFor > fwd) { done = false; newLoop = true; }
            }
            else
            {
                angle += rate * dt;
                if (Mathf.Abs(angle) >= 360f) { angle -= 360f * Mathf.Sign(angle); done = true; doneFor = 0f; }
            }
        }
        _scanPath.Add(p);
        if (_centres.Count == 0) _centres.Add(at + HeadingDir(headingDeg) * (v * fwd));
        return _centres;
    }

    /// <summary>The track in _scanPath and the capsule every loop from 'first' to 'last' scans.</summary>
    private static void DrawLoops(Vector3 first, Vector3 last, AmmunitionParameters ap, float y, Color col, Camera cam, float wppScale, string note)
    {
        for (int i = 1; i < _scanPath.Count; i++) Line(_scanPath[i - 1], _scanPath[i], col, 0.5f, 0.5f);
        if (_scanPath.Count > 0 && note != null) Notes.Add((_scanPath[Mathf.Min(_scanPath.Count - 1, 6)], note, col));
        float range = ScanRange(ap);
        if (range <= 0f) return;
        float r = SearchSpeed(ap) / (Mathf.Max(Mathf.Abs(ap._circleDegreesPerSecond), 0.01f) * Mathf.Deg2Rad);
        float half = Mathf.Clamp(ap._seekerFOV * 0.5f, 1f, 179f) * Mathf.Deg2Rad;
        float outer = Mathf.Sqrt(r * r + range * range + 2f * r * range * Mathf.Min(1f, Mathf.Sin(half)));
        first.y = y;
        last.y = y;
        Capsule(first, last, outer, ScanColor(col), cam, wppScale);
        Notes.Add((last + new Vector3(0f, 0f, outer), S.NoteScanAcross.F(2f * outer / Runner.UnitsPerNm), ScanColor(col)));
    }

    /// <summary>Re-attack circle: one circle for ever; the ring its seeker covers (inside: as close in as the seeker looks).</summary>
    private static void ReattackScan(Vector3 centre, float r, AmmunitionParameters ap, Color col, Camera cam, float wppScale, bool innerRing = true)
    {
        float range = ScanRange(ap);
        if (range <= 0f) return;
        float half = Mathf.Clamp(ap._seekerFOV * 0.5f, 1f, 179f) * Mathf.Deg2Rad;
        float s = Mathf.Min(1f, Mathf.Sin(half));
        float outer = Mathf.Sqrt(r * r + range * range + 2f * r * range * s);
        float inner = range >= r * s ? r * Mathf.Max(0f, Mathf.Cos(half)) : Mathf.Sqrt(Mathf.Max(0f, r * r + range * range - 2f * r * range * s));
        Color sc = ScanColor(col);
        Capsule(centre, centre, outer, sc, cam, wppScale);
        if (innerRing && inner > 0.02f) DashedRing(centre, inner, sc, 0.35f, cam, wppScale);
        Notes.Add((centre + new Vector3(0f, 0f, outer), S.NoteScanArea.T, sc));
    }

    // ---- what a carried torpedo will search -------------------------------------------------------------------------

    /// <summary>The scan area of the torpedo an ASROC (or a torpedo-carrying missile) puts in at its splash, along its flight heading.</summary>
    internal static void SplashScan(Vector3 splash, Vector3 velocity, AmmunitionParameters torp, Color col, Camera cam, float wppScale)
    {
        if (torp == null) return;
        Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
        if (flat.sqrMagnitude < 1e-10f) return;
        float heading = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        // its default search depth: the game stores DefaultDepth (feet in the ini) already in units, negative (Mk 48 200 ft = -0.91);
        // at least 3 ft down (until 2026-11-04 it was divided by 220 again, which put the area ~3 ft deep)
        float y = Mathf.Min(torp._defaultDepth, -3f / 220.47266f);
        Vector3 at = new Vector3(splash.x, y, splash.z);
        float v = SearchSpeed(torp);
        float seconds = SearchSeconds(torp._launchRangesInUnity.y, v);
        switch (torp.SearchModeSetting.Value)
        {
            case AmmunitionParameters.SearchMode.Snake:
                SnakeTrack(at, heading, 0f, seconds, torp, out float maxLat);
                DrawSnake(heading, maxLat, torp, y, col, cam, wppScale, S.NoteTorpedoSnake.T);
                break;
            case AmmunitionParameters.SearchMode.Circle:
            {
                List<Vector3> centres = CircleTrack(at, heading, 0f, false, 0f, seconds, torp);
                if (centres.Count > 0) DrawLoops(centres[0], centres[centres.Count - 1], torp, y, col, cam, wppScale, S.NoteTorpedoCircle.T);
                break;
            }
            default:
            {
                float range = ScanRange(torp);
                if (range > 0f)
                {
                    Capsule(at, at, range, ScanColor(col), cam, wppScale);
                    Notes.Add((at + new Vector3(0f, 0f, range), S.NoteTorpedoReach.T, ScanColor(col)));
                }
                break;
            }
        }
    }

    // ---- shapes -------------------------------------------------------------------------------------------------------

    private static Color ScanColor(Color col) => Color.Lerp(col, SonarColor, 0.5f);

    /// <summary>A flat rectangle from a to b, halfWidth either side along n: dashed border only, no fill (to-do 108; Looks.Band).</summary>
    private static void Band(Vector3 a, Vector3 b, Vector3 n, float halfWidth, Color col, Camera cam, float wppScale) => Looks.Band(Gl, a, b, n, halfWidth, col);

    /// <summary>A flat capsule (a circle when a == b) of radius r: dashed outline only (to-do 108; Looks.Capsule).</summary>
    private static void Capsule(Vector3 a, Vector3 b, float r, Color col, Camera cam, float wppScale) => Looks.Capsule(Gl, a, b, r, col);

    private static void PruneLoops()
    {
        var gone = new List<Torpedo>();
        foreach (var kv in _firstLoop) if (kv.Key == null || kv.Key.IsDestroyed) gone.Add(kv.Key);
        foreach (Torpedo t in gone) _firstLoop.Remove(t);
    }

    internal static void ForgetScans()
    {
        _firstLoop.Clear();
        _snakes.Clear();
        _circles.Clear();
        _legEnds.Clear();
    }

    /// <summary>The game moved the world by delta (Relocation): held loop centres, snake origins and run ends move with it.</summary>
    internal static void ShiftScans(Vector3 delta)
    {
        if (_circles.Count > 0)
            foreach (Torpedo t in new List<Torpedo>(_circles.Keys)) { var c = _circles[t]; c.centre += delta; _circles[t] = c; }
        if (_snakes.Count > 0)
            foreach (Torpedo t in new List<Torpedo>(_snakes.Keys)) { var k = _snakes[t]; k.origin += delta; _snakes[t] = k; }
        if (_legEnds.Count > 0)
            foreach (Torpedo t in new List<Torpedo>(_legEnds.Keys)) { var e = _legEnds[t]; e.end += delta; _legEnds[t] = e; }
    }
}
