using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using SeapowerUI;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// Orders with their height (user 2026-12-22: "waypoint for aircraft and subs, and weapon attacking preview on map"): a unit's waypoints where
/// it will fly or dive to, and the attack the game's order state is aiming, along the way the weapon takes. Both are read from the game each
/// time a picture is drawn; nothing is worked out here that the game has worked out itself.
/// </summary>
internal static class Orders
{
    internal const float Foot = 0.3048f / Game.MetresPerUnit;

    // ---- waypoints ----

    internal struct Point
    {
        internal Vector3 At;             // world, at its height
        internal string Text;            // the game's own note: arrival time, changes of height, speed, radar ...
        internal bool Current;
    }

    private static readonly List<Point> _course = new List<Point>();

    /// <summary>The unit's waypoints from the next one on. The list is reused.</summary>
    internal static List<Point> Course(ObjectBase o)
    {
        _course.Clear();
        if (o?._userRoot?.TaskViewModels == null) return _course;
        float height = o.transform.position.y;
        int n = 0;
        foreach (ITaskViewModel t in o._userRoot.TaskViewModels)
        {
            if (!(t is WaypointViewModel w) || w._task == null) continue;
            if (w._task is GoToRelativePoint r && r.target.value != null && r.target.value._taskforce != Globals._playerTaskforce) break;   // (tied to a contact: its true place)
            GeoPosition g = w._task.WaypointPosition;
            height = HeightOf(o, w._task, n == 0, height);
            if (g._latitude == 0.0 && g._longitude == 0.0) continue;
            _course.Add(new Point { At = Game.ToWorld(g) + Vector3.up * height, Text = w.ETAText, Current = n == 0 });
            n++;
        }
        return _course;
    }

    private static readonly List<Vector3> _route = new List<Vector3>();
    private static ObjectBase _routeOf;
    private static float _routeAt;

    /// <summary>
    /// The way the game has worked out from the unit through its waypoints (UserRootNode.SimulatedRoute: the line of its own map, on the sea), here with a height at every point: from
    /// one waypoint to the next as much higher or lower as it is further on. Worked out four times a second; the list is reused.
    /// </summary>
    internal static List<Vector3> Route(ObjectBase o, Vector3 from, List<Point> points)
    {
        List<GeoPosition> sea = o._userRoot?.SimulatedRoute;
        if (ReferenceEquals(o, _routeOf) && Time.unscaledTime - _routeAt < 0.25f && _route.Count > 0)
        {
            // (the unit has moved on, the game's world may have too)
            _route[0] = from;
            return _route;
        }
        _routeOf = o;
        _routeAt = Time.unscaledTime;
        _route.Clear();
        _route.Add(from);
        if (sea != null) for (int i = 0; i < sea.Count; i++) _route.Add(Game.ToWorld(sea[i]));
        if (_route.Count < points.Count + 1) { _route.Clear(); _route.Add(from); foreach (Point p in points) _route.Add(p.At); return _route; }
        // each waypoint's place on the way: the nearest point of it, one after the other
        int last = 0;
        float height = from.y;
        foreach (Point p in points)
        {
            int at = last;
            float best = float.MaxValue;
            for (int i = last + 1; i < _route.Count; i++)
            {
                float x = _route[i].x - p.At.x, z = _route[i].z - p.At.z, d = x * x + z * z;
                if (d < best) { best = d; at = i; }
            }
            if (at == last) break;
            float all = 0f, done = 0f;
            for (int i = last + 1; i <= at; i++) all += Flat(_route[i - 1], _route[i]);
            for (int i = last + 1; i <= at; i++)
            {
                done += Flat(_route[i - 1], _route[i]);
                Vector3 v = _route[i];
                v.y = Mathf.Lerp(height, p.At.y, all > 0f ? done / all : 1f);
                _route[i] = v;
            }
            height = p.At.y;
            last = at;
        }
        for (int i = last + 1; i < _route.Count; i++) { Vector3 v = _route[i]; v.y = height; _route[i] = v; }
        return _route;
    }

    /// <summary>How high one waypoint of its unit lies (world units), for its handle on the game's map.</summary>
    internal static float HeightOf(WaypointViewModel of)
    {
        ObjectBase o = of?._task?._baseObject;
        if (o?._userRoot?.TaskViewModels == null) return 0f;
        float height = o.transform.position.y;
        bool first = true;
        foreach (ITaskViewModel t in o._userRoot.TaskViewModels)
        {
            if (!(t is WaypointViewModel w) || w._task == null) continue;
            height = HeightOf(o, w._task, first, height);
            if (ReferenceEquals(w, of)) return height;
            first = false;
        }
        return 0f;
    }

    /// <summary>
    /// The height a waypoint sends its unit to, as GoToWaypointTask sets it when the unit turns to it. The one it is on its way to: the height the
    /// unit has been ordered to now. "No change": the last one goes on.
    /// </summary>
    private static float HeightOf(ObjectBase o, VisualActionTask t, bool current, float last)
    {
        if (!(o.IsAirUnit || o is Submarine || o is Biologic)) return 0f;
        if (current) return o.DesiredAltitude.Value;
        WaypointData.WaypointHeightState s = t is GoToRelativePoint r ? r._heightState.value : t is GoToRelativeToStationPoint p ? p._heightState.value : t._heightState.value;
        float[] flown = (o as Aircraft)?.Ap?._presetAltitudes ?? (o as Helicopter)?._hp?._presetAltitudes;
        switch (s)
        {
            case WaypointData.WaypointHeightState.Number: return (float)t.WaypointPosition._height;
            case WaypointData.WaypointHeightState.Surface: return 0f;
            case WaypointData.WaypointHeightState.Periscope: return o is Submarine up ? -up.SP._periscopeDepth : last;
            case WaypointData.WaypointHeightState.VeryLow:
            case WaypointData.WaypointHeightState.Low:
            case WaypointData.WaypointHeightState.Medium:
            case WaypointData.WaypointHeightState.High:
            case WaypointData.WaypointHeightState.VeryHigh:
                int step = s - WaypointData.WaypointHeightState.VeryLow;
                if (o is Submarine sub) return -sub.GetPresetDepthFeet(step + 2) * Foot;
                return flown != null && flown.Length > 0 ? flown[Mathf.Min(step, flown.Length - 1)] : last;
            case WaypointData.WaypointHeightState.Cruise: return o is Aircraft a ? a.Ap._cruiseAltitudeFeet * Foot : last;
            case WaypointData.WaypointHeightState.Ceiling: return o is Aircraft b ? b.Ap._ceiling : o is Helicopter h ? h._hp._ceiling : last;
            default: return last;
        }
    }

    // ---- the attack being aimed ----

    /// <summary>The attack the game is waiting for a target for, worked out for one picture.</summary>
    internal sealed class Attack
    {
        internal Vector3 From, To;
        internal bool Good, Shown;                       // it reaches; the game's own map draws a line for it
        internal readonly List<Vector3> Way = new List<Vector3>();
        internal float Seeker;                           // the height the seeker's area is drawn at
        internal Vector3 SeekerAt;                       // where on the way it comes on
        internal int SeekerLeg;                          // the point of Way after it; as many as Way has: there is no such place
        internal readonly List<(List<GeoPosition> line, bool faint)> Area = new List<(List<GeoPosition>, bool)>();
        internal readonly List<(Vector3 at, float degrees)> Circles = new List<(Vector3, float)>();   // (a search in circles)
        // a missile's seeker as it is: a cone from where it comes on to the target
        internal bool Cone, OnContact;
        internal Vector3 Eye, Axis;
        internal AmmunitionParameters Ammo;
        internal ObjectBase Target;              // null: a place
        internal float Reach, HalfWide, HalfHigh, Floor;  // world units, tangents of half its angles, the ground it ends on
        internal float Min, Max, NoEscape;               // degrees of latitude, as the game has them
        internal string Note;
    }

    private static readonly Attack _attack = new Attack();

    /// <summary>How high the place lies that the game writes distance and time at, and the seeker's area; for its own flat ones (Skin.Raise).</summary>
    internal static float NoteHeight { get; private set; }
    /// <summary>Marks has drawn the seeker's area in 3D: the game's flat one is not needed.</summary>
    internal static bool AreaDrawn;
    /// <summary>And the weapon's way: the game's flat line to the target is not needed.</summary>
    internal static bool WayDrawn;
    internal static readonly string[] _areaLines = { "BearingSeekerArc", "BearingSeekerSides", "BearingPortRail", "BearingStarboardRail", "BearingSeekerEndArc", "BearingCenterLine" };

    private static float _workedAt = -1f;
    private static object _workedFor;
    private static ObjectBase _workedOn;
    private static GeoPosition _workedAtPlace;
    private static bool _worked;

    /// <summary>The attack to draw: worked out anew eight times a second, and at once for another target or place.</summary>
    internal static Attack Aimed(Picture pic)
    {
        object s = Game.State;
        if (s == null || s.GetType().Name != "AttackingState") { _workedFor = null; NoteHeight = 0f; AreaDrawn = WayDrawn = false; return null; }
        ObjectBase on = Get<ObjectBase>(s, "_previewTarget");
        GeoPosition place = Get<GeoPosition>(s, "_bearingPreviewMousePosition");
        bool same = ReferenceEquals(s, _workedFor) && ReferenceEquals(on, _workedOn) && (on != null || place._latitude == _workedAtPlace._latitude && place._longitude == _workedAtPlace._longitude);
        // (a long way takes longer to work out: then less often, also while the mouse moves)
        if (Time.unscaledTime - _workedAt < (same ? Mathf.Max(0.125f, _took * 10f) : ReferenceEquals(s, _workedFor) ? _took * 4f : 0f)) { AreaDrawn = WayDrawn = false; return _worked ? _attack : null; }
        _workedAt = Time.unscaledTime; _workedFor = s; _workedOn = on; _workedAtPlace = place;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Attack a = Work(pic);
        _took = Mathf.Min((float)sw.Elapsed.TotalSeconds, 0.1f);
        _worked = a != null;
        return a;
    }

    private static float _took;   // seconds the last one was worked on

    /// <summary>For tests: milliseconds one calculation takes.</summary>
    internal static double TimeOne(Picture pic)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 5; i++) Work(pic);
        return sw.Elapsed.TotalMilliseconds / 5;
    }

    private static Attack Work(Picture pic)
    {
        object s = Game.State;
        NoteHeight = 0f;
        AreaDrawn = WayDrawn = false;
        if (s == null || s.GetType().Name != "AttackingState") return null;
        ObjectBase source = Get<ObjectBase>(s, "Source");
        AmmunitionParameters ap = Get<Ammunition>(s, "Ammo")?._ap;
        if (source == null || source.IsDestroyed || ap == null) return null;
        Attack a = _attack;
        a.Way.Clear(); a.Area.Clear(); a.Circles.Clear(); a.Note = null; a.Cone = false;
        a.Ammo = ap;
        a.Target = null;
        a.From = pic.View.PlaceOf(source, out Vector3 at) ? at : source.transform.position;
        a.Min = (float)Get<double>(s, "MinRangeInLat");
        a.Max = (float)Get<double>(s, "MaxRangeInLat");
        a.NoEscape = (float)Get<double>(s, "NoEscapeRangeInLat");
        a.Shown = Get<bool>(s, "IsBearingPreviewVisible");

        // what it is aimed at: a contact where the picture has it (fair modes: no higher than the map knows), or the sea under the mouse
        ObjectBase target = Get<ObjectBase>(s, "_previewTarget");
        bool ours = target != null && target._taskforce == Globals._playerTaskforce;
        Vector3 to, vel = Vector3.zero;
        a.Target = target;
        if (target != null)
        {
            if (target == source || target.IsDestroyed || !pic.View.PlaceOf(target, out to)) return a;
            if (!source.DoesAmmoMatchTarget(ap._ammunitionFileName, target, true)) return a;
            if (SensorViewApi.Info.ShowAllUnits || ours) vel = target.UnityVelocityVector;
            else
            {
                Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(target);
                if (v == null) return a;
                vel = v.UnityVelocityVector;
                if (to.y == 0f && target.IsAirUnit) to.y = Mathf.Max(0f, ap.TypicalTargetAlt);   // (height not known: what the game takes for a shot down a bearing)
            }
            vel.y = 0f;
        }
        else if (Get<bool>(s, "_bearingPreviewOverMap"))
        {
            to = Game.ToWorld(Get<GeoPosition>(s, "_bearingPreviewMousePosition"));
            if (ap._type == Ammunition.Type.Missile) to.y = Mathf.Max(0f, ap.TypicalTargetAlt);
        }
        else return a;

        // where the game's line ends: with a target, where they meet
        List<GeoPosition> line = Get<List<GeoPosition>>(s, "BearingValidTransitLine");
        if (line == null || line.Count < 2) line = Get<List<GeoPosition>>(s, "BearingInvalidTransitLine");
        Vector3? meet = null;
        if (a.Shown && target != null && line != null && line.Count > 1) meet = Game.ToWorld(line[line.Count - 1]);

        bool reached = Way(a, source, ap, to, vel, meet, target);
        a.To = a.Way.Count > 0 ? a.Way[a.Way.Count - 1] : to;
        float range = Flat(a.From, to), least = a.Min / PerUnit, most = a.Max / PerUnit;
        a.Good = a.Shown ? !Get<bool>(s, "IsBearingPreviewInvalid") && !Get<bool>(s, "IsTargetPreviewInvalid") : reached && range >= least && (most <= 0f || range <= most);
        if (a.Shown)
        {
            AddArea(a, s);
            if (Get<object>(s, "AdditionalTorpedoPreviews") is System.Collections.IEnumerable more)
                foreach (object spread in more) { AddLine(a, Get<List<GeoPosition>>(spread, "BearingValidTransitLine"), false); AddArea(a, spread); }
            if (ap._type == Ammunition.Type.Missile) Cone(a, s, ap, new Vector3((meet ?? to).x, to.y, (meet ?? to).z), target);
            NoteHeight = HeightAlong(a.Way, a.From, Flat(a.From, Game.ToWorld(Get<GeoPosition>(s, "BearingActivationPosition"))));
            a.Note = Get<string>(s, "BearingActivationDistanceText");
            if (Get<bool>(s, "IsBearingActivationTimeVisible")) a.Note += "\n" + Get<string>(s, "BearingActivationTimeText");
        }
        return a;
    }

    /// <summary>
    /// The seeker of a missile in 3D (user 2026-12-22: "the sensor range estimation is still in 2d mode"): the game's flat area gives where it comes on,
    /// how far it sees and how wide; it looks from the missile's height there to what is aimed at. As high as it is wide, but no higher than the
    /// weapon's own field of view (the game widens the flat one for a missile that weaves).
    /// </summary>
    private static void Cone(Attack a, object s, AmmunitionParameters ap, Vector3 aim, ObjectBase target)
    {
        List<GeoPosition> sides = Get<List<GeoPosition>>(s, "BearingSeekerSides"), arc = Get<List<GeoPosition>>(s, "BearingSeekerArc");
        if (sides == null || sides.Count < 3 || arc == null || arc.Count < 3) return;
        Vector3 eye = Game.ToWorld(sides[1]), edge = Game.ToWorld(sides[0]) - eye, middle = Game.ToWorld(arc[arc.Count / 2]) - eye;
        float half = Vector3.Angle(edge, middle), own = (target != null ? ap._narrowSeekerFOV : ap._wideSeekerFOV) * 0.5f;
        a.Reach = middle.magnitude;
        if (!(a.Reach > 0.01f) || half < 0.05f || half > 75f) return;   // (one that sees nearly all round has no cone: flat, at its height)
        eye = a.SeekerAt;
        Vector3 axis = aim - eye;
        // (on at the target: on along its course. Measured by the way left alone: by a share of its range, one fired two miles from a ship from 18,000 ft looked out level over it, user 2026-12-23)
        if (axis.magnitude < Mathf.Min(a.Reach * 0.02f, 0.05f * Game.UnitsPerNm)) axis = middle;
        a.Eye = eye;
        a.Axis = axis.normalized;
        a.HalfWide = Mathf.Tan(half * Mathf.Deg2Rad);
        a.HalfHigh = Mathf.Tan((own > 0.05f ? Mathf.Min(half, own) : half) * Mathf.Deg2Rad);
        a.Floor = target is LandUnit ? Mathf.Max(0f, aim.y) : 0f;   // (the sea for a ship: its middle moves with the waves, now above, now below a low missile)
        a.OnContact = target != null;
        a.Cone = true;
    }

    private const float PerUnit = 0.0006047522103382444f;   // the game's: degrees of latitude in a world unit, for ranges

    private static void AddArea(Attack a, object of)
    {
        foreach (string l in _areaLines) AddLine(a, Get<List<GeoPosition>>(of, l), true);
        if (Get<bool>(of, "IsBearingCircleVisible")) a.Circles.Add((Game.ToWorld(Get<GeoPosition>(of, "BearingCircleCenter")), Get<float>(of, "BearingCircleRadiusInLat")));
    }
    private static void AddLine(Attack a, List<GeoPosition> line, bool faint) { if (line != null && line.Count > 1) a.Area.Add((line, faint)); }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    /// <summary>The way the weapon takes. False: it does not get there.</summary>
    private static bool Way(Attack a, ObjectBase source, AmmunitionParameters ap, Vector3 to, Vector3 vel, Vector3? meet, ObjectBase target)
    {
        Vector3 from = a.From, end = meet ?? to;
        List<Vector3> way = a.Way;
        way.Add(from);
        a.SeekerLeg = int.MaxValue;
        a.Seeker = 0f;
        float len = Flat(from, end);
        if (len < 0.01f) return true;
        Vector3 Along(float d, float y) { Vector3 p = Vector3.LerpUnclamped(from, end, d / len); p.y = y; return p; }
        switch (ap._type)
        {
            case Ammunition.Type.Missile:
            {
                // where they meet: by the game's line, else by its estimate of the flight's time; the way there: Flight
                if (to.y < 0f) to.y = 0f;
                if (!meet.HasValue && vel.sqrMagnitude > 1e-8f)
                {
                    var r = MissileSimulator.EstimateShot(ap, from, source.IsAirUnit ? source._velocityInKnots : 0f, vel, to, source.IsAirUnit, targetEvasiveManuver: false, arrivalMargin: false);
                    if (r.InterceptTime > 0f) end = to + vel * r.InterceptTime;
                }
                end.y = to.y;
                len = Mathf.Max(0.01f, Flat(from, end));
                bool there = Flight.Fly(way, new Flight.Start(source, from, Launch(source, ap, from, end)), ap, end, to, target, target != null ? target.isAirTarget() : ap._targetType == Ammunition.Target.AAW);
                a.SeekerAt = AtDistance(way, end, len - SeekerFrom(len), out a.SeekerLeg);
                a.Seeker = a.SeekerAt.y;
                return there;
            }
            case Ammunition.Type.Torpedo:
            case Ammunition.Type.MOSS:
            {
                // down to its running depth, then level
                float deep = a.Seeker = Depth(source, ap, target, end), down = from.y > 1f ? 0f : Mathf.Min(len * 0.3f, Mathf.Abs(from.y - deep) * 3f);
                if (from.y > 1f) way.Add(Along(0f, 0f));
                way.Add(Along(down, deep));
                way.Add(Along(len, deep));
                return true;
            }
            case Ammunition.Type.Projectile:
            case Ammunition.Type.RBU:
            case Ammunition.Type.MLRS:
            case Ammunition.Type.ASROC:
            {
                // a thrown shell's arc, 45 degrees at its longest range; aimed further than that, it comes down there. A rocket's torpedo goes on down
                float most = Mathf.Max(ap._launchRangesInUnity.y, 0.01f), go = Mathf.Min(len, most), top = go * Mathf.Tan(0.5f * Mathf.Asin(go / most)) * 0.25f, down = go < len || ap._type == Ammunition.Type.ASROC ? 0f : to.y;
                for (int i = 1; i <= 32; i++) { float t = i / 32f; way.Add(Along(go * t, Mathf.Lerp(from.y, down, t) + 4f * top * t * (1f - t))); }
                if (ap._type == Ammunition.Type.ASROC && go == len) { a.Seeker = Depth(source, ap, target, end); way.Add(Along(len, a.Seeker)); }
                return go == len;
            }
            case Ammunition.Type.Bomb:
            case Ammunition.Type.Cluster:
            case Ammunition.Type.AerialRocket:
            case Ammunition.Type.AirDepthCharge:
            case Ammunition.Type.Paratrooper:
            case Ammunition.Type.Sonobuoy:
            {
                // on at its height to where it can let go, then falling
                float fall = Mathf.Min(len, Mathf.Max(a.Max / PerUnit, 0f)), go = len - fall;
                if (go > 0f) way.Add(Along(go, from.y));
                for (int i = 1; i <= 16; i++) { float t = i / 16f; way.Add(Along(go + fall * t, Mathf.Lerp(from.y, to.y, t * t))); }
                return true;
            }
            default:
                way.Add(Along(len, to.y));
                return true;
        }
    }

    /// <summary>Which way it leaves: along the aircraft; from a ship as its launcher stands, or as it will once it has turned to the target.</summary>
    private static Vector3 Launch(ObjectBase source, AmmunitionParameters ap, Vector3 from, Vector3 end)
    {
        Vector3 to = new Vector3(end.x - from.x, 0f, end.z - from.z).normalized;
        if (source.IsAirUnit) return source.transform.forward;
        try
        {
            List<WeaponSystem> all = source.GetWeaponSystemsForAmmunition(ap._ammunitionFileName, copyList: false);
            for (int i = 0; all != null && i < all.Count; i++)
            {
                if (!(all[i] is WeaponSystemLauncher l) || l._vwp == null || l._containers == null || l._containers.Count == 0) continue;
                Transform tube = l._containers[0]._gunObject != null ? l._containers[0]._gunObject.transform : l._vwp._mountObject != null ? l._vwp._mountObject.transform : null;
                if (tube == null) continue;
                Vector3 f = tube.forward;
                if (!l._vwp._isMountRotatable) return f;
                float up = l._vwp._areContainersRotatable && l._vwp._fixVerticalLaunchAngle > 0f ? l._vwp._fixVerticalLaunchAngle : Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
                return Quaternion.AngleAxis(-up, Vector3.Cross(Vector3.up, to)) * to;
            }
        }
        catch (Exception e) { Mod.LogOnce("launcher", e); }
        return (to + Vector3.up).normalized;
    }

    /// <summary>The point of a way that has this far to go to its end.</summary>
    private static Vector3 AtDistance(List<Vector3> way, Vector3 end, float left, out int leg)
    {
        leg = way.Count;
        if (left < 0.01f) return way[way.Count - 1];
        for (int i = way.Count - 1; i > 0; i--) if (Flat(way[i - 1], end) >= left) { leg = i; return Vector3.Lerp(way[i], way[i - 1], Mathf.InverseLerp(Flat(way[i], end), Flat(way[i - 1], end), left)); }
        leg = 0;
        return way[0];
    }

    /// <summary>How far along the way the seeker comes on: where the game's area begins.</summary>
    private static float SeekerFrom(float len)
    {
        object s = Game.State;
        List<GeoPosition> sides = Get<List<GeoPosition>>(s, "BearingSeekerSides");
        if (sides == null || sides.Count < 3) return len;
        return Mathf.Min(len, Flat(_attack.From, Game.ToWorld(sides[1])));
    }

    private static float HeightAlong(List<Vector3> way, Vector3 from, float d)
    {
        for (int i = 1; i < way.Count; i++)
        {
            float b = Flat(from, way[i]);
            if (b < d) continue;
            float a = Flat(from, way[i - 1]);
            return b - a < 0.001f ? way[i].y : Mathf.Lerp(way[i - 1].y, way[i].y, (d - a) / (b - a));
        }
        return way[way.Count - 1].y;
    }

    /// <summary>
    /// The depth a torpedo will run at, by Torpedo's own rules: under the layer for a ship (just under the surface without a layer), else the search
    /// depth set for it. For a submarine the game takes its side of the layer: that would give its depth away, so the set depth is shown.
    /// </summary>
    private static float Depth(ObjectBase source, AmmunitionParameters ap, ObjectBase target, Vector3 at)
    {
        const float off = 30f * Foot;
        float layer = Singleton<SeaPower.Environment>.Instance.getLayerHeight(Game.ToGeo(at));
        float usual = -Mathf.Abs(ap._defaultDepth), shallow = -(Mathf.Max(0f, ap._minDepthUnity) + off), deep = -(ap._maxDepthUnity - off), y;
        if (target != null && !(target is Submarine) && !(target is Biologic)) y = layer < 0f ? layer - off : shallow;
        else
        {
            AmmunitionParameters.SearchDepth set = source._searchDepthSettings.TryGetValue(ap._ammunitionFileName, out var own) ? own.Value : ap.SearchDepthSetting.Value;
            switch (set)
            {
                case AmmunitionParameters.SearchDepth.Shallow: y = shallow; break;
                case AmmunitionParameters.SearchDepth.AboveLayer: y = layer < 0f ? layer + off : usual; break;
                case AmmunitionParameters.SearchDepth.BelowLayer: y = layer < 0f ? layer - off : usual; break;
                case AmmunitionParameters.SearchDepth.Deep: y = deep; break;
                default: y = source is Submarine ? source.transform.position.y : usual; break;
            }
        }
        return Mathf.Min(0f, ap._maxDepthUnity > 0f ? Mathf.Max(y, -ap._maxDepthUnity * 0.9f) : y);
    }

    // ---- the game's order state is not public ----

    private static readonly Dictionary<(Type, string), Func<object, object>> _get = new Dictionary<(Type, string), Func<object, object>>();

    private static T Get<T>(object from, string name)
    {
        if (from == null) return default;
        var key = (from.GetType(), name);
        if (!_get.TryGetValue(key, out Func<object, object> get))
        {
            PropertyInfo p = name[0] != '_' ? AccessTools.Property(key.Item1, name) : null;
            FieldInfo f = p == null ? AccessTools.Field(key.Item1, name) : null;
            if (p != null) get = p.GetValue; else if (f != null) get = f.GetValue;
            else Mod.Log.LogWarning($"{key.Item1.Name} has no {name} any more: part of the attack preview is missing.");
            _get[key] = get;
        }
        return get != null && get(from) is T v ? v : default;
    }

    /// <summary>For tests: the attack as it is drawn now.</summary>
    internal static string Tell(Picture pic)
    {
        Attack a = Aimed(pic);
        if (a == null) return $"no attack ({Game.State?.GetType().Name})";
        string s = $"good {a.Good} game line {a.Shown} from {a.From.y / Foot:0} ft, {a.Way.Count} points in {Flight.Steps} steps, {Flat(a.From, a.To) / Game.UnitsPerNm:0.0} nm, ends {a.To.y / Foot:0} ft, seeker at {a.Seeker / Foot:0} ft, cone {(a.Cone ? $"{a.Reach / Game.UnitsPerNm:0.0} nm, {Mathf.Atan(a.HalfWide) * 2f * Mathf.Rad2Deg:0.0} x {Mathf.Atan(a.HalfHigh) * 2f * Mathf.Rad2Deg:0.0} deg, down {-Mathf.Asin(a.Axis.y) * Mathf.Rad2Deg:0.0} deg" : "none")}, {a.Area.Count} area lines, max {a.Max / PerUnit / Game.UnitsPerNm:0.0} nm, heights";
        for (int i = 0; i < a.Way.Count; i += Mathf.Max(1, a.Way.Count / 10)) s += $" {a.Way[i].y / Foot:0}";
        return s;
    }
}
