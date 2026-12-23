using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Sensor frustums, decoy torpedo pulses and cavitation bubbles.
///  - Frustums: every link cone between a sensor and what it is on is a cut cone. At a weapon it is MunitionConeEndWidth of the
///    weapon's width wide; at a ship's sensor as wide as the sensor's own model; at an aircraft it starts from a point; at the target
///    it runs on past the target's middle until the whole target is inside.
///  - A seeker's tracking frustum is hidden while the target is outside the seeker's widest field of view (field of view or gimbal).
/// </summary>
internal static partial class Scene
{
    private static readonly Dictionary<SensorSystem, (float radius, Transform dish, Vector3 local, string kind, int frame)> _sensorRadius = new Dictionary<SensorSystem, (float, Transform, Vector3, string, int)>();

    /// <summary>Half the configured share of the model width, or of the estimated body diameter when the model has no width.</summary>
    private static float MunitionEndRadius(float modelWidth, AmmunitionParameters ap)
    {
        if (!(modelWidth > 0f && modelWidth < float.PositiveInfinity))
        {
            float area = ap?._frontalAreaM2 ?? 0f;
            float volume = ap?._volumeM3 ?? 0f;
            float mass = ap?._massInKg ?? 0f;
            // Diameter of a circle with the frontal area. With no area, approximate a cylinder 12 diameters long.
            // If volume is omitted too, use a bulk density of 1,400 kg/m³ and the mass of a small missile as the last default.
            float diameter = area > 0f && area < float.PositiveInfinity ? 2f * Mathf.Sqrt(area / Mathf.PI)
                : Mathf.Pow((volume > 0f && volume < float.PositiveInfinity ? volume
                    : (mass > 0f && mass < float.PositiveInfinity ? mass : 100f) / 1400f) / (3f * Mathf.PI), 1f / 3f);
            modelWidth = Mathf.Clamp(diameter, 0.05f, 3f) / Runner.MetersPerUnit;
        }
        return 0.5f * Mathf.Max(0f, LookSettings.MunitionConeWidth.Now) * modelWidth;
    }

    /// <summary>The radius that holds the whole target.</summary>
    private static float CaptureRadius(ObjectBase o)
    {
        return Mathf.Max(o != null ? Models.RadiusOf(o) : 0f, 0.04f);
    }

    private const float ModuleMaxRadius = 6f / 67.200066f;   // a radar module is at most ~12 m across; anything bigger is ship

    /// <summary>
    /// Where an illuminator / radar beam starts and how wide it is there. A radar whose ini names a separate dish object (Radar=, a child
    /// mesh of the mount on 189 of the 421 targeting radars: SPG-55, SPG-51, SPG-60 ...) starts at the middle of that dish, as wide as the
    /// dish. Every other radar (mount only, dummy mount, or a dish with no mesh) starts at the sensor position, as wide as the whole
    /// module (the director or pedestal the antenna sits on: from the mount up through its parents while they stay within ~12 m
    /// across; a sensor with no model at all is about 4 m). Either way 20 % narrower. 0 on an aircraft (a point, as before).
    /// Re-measured every few seconds; the dish centre follows the dish as it turns.
    /// </summary>
    private static float SensorBeam(SensorSystem s, out Vector3 start)
    {
        float r = SensorBeamAtUnit(s, out start);
        // fair mode: a unit drawn at an estimated spot (its stand-in model there) - its beams start from the stand-in too
        ObjectBase owner = s != null ? s._baseObject : null;
        start += DrawnOff(owner);
        return r;
    }

    private static float SensorBeamAtUnit(SensorSystem s, out Vector3 start)
    {
        start = s != null ? s.SensorPosition : Vector3.zero;
        if (s == null) return 0f;
        ObjectBase owner = s._baseObject;
        if (owner == null) return 0f;
        // a mod author's exact beam start (to-do 46): [Unit:<ini>] <radar>.BeamStart, else [Radar:<radar>] BeamStart
        if (BeamOverride(s, out Vector3 setAt, out float setR)) { start = setAt; return setR; }
        if (owner is LandUnit && GroundRadar(s, owner, out Vector3 groundAt, out float groundR)) { start = groundAt; return groundR; }
        if (!owner.IsAirUnit && TurretRadar(s, owner, out Vector3 turretAt, out float turretR)) { start = turretAt; return turretR; }
        float r0 = SensorBeamShape(s, owner, ref start);
        // sanity (to-do 46): a beam start the shape rules put outside the ship's own box (+25 %) is a bad pick on an odd model - the
        // sensor's own position instead
        if (!owner.IsAirUnit && !Models.InBox(owner, start, 0.25f))
        {
            ShapeReport(owner, s, start);
            start = s.SensorPosition;
        }
        return r0;
    }

    internal enum RadarRole { None, Search, SearchAndTrack, Track }

    /// <summary>
    /// What a radar does, from game data only (to-do 125, user 2026-12-16 "between search radar and tracking, and the combo ones"):
    /// sensors.ini Type=Targeting -> Track (the game builds a FireControlRadar); Search / DirectedSearch -> a SearchRadar, which is
    /// SearchAndTrack when one of the unit's weapons lists it as its guidance sensor (AssociatedSensors, AssociatedSensorN, or a loadout's
    /// AssociatedSensorsReplace - read from the live weapon systems: SPY-1A, SPQ-9, Big Bird, Blindfire, fighter radars), else Search.
    /// Not the channel counts: TargetChannels / WeaponChannels = 1 is copied into nearly every sensors.ini entry (SPS-67 surface search).
    /// </summary>
    internal static RadarRole RoleOf(SensorSystem s)
    {
        if (!(s is SensorSystemRadar r)) return RadarRole.None;
        if (r._type == SensorSystemRadar.RadarType.Targeting) return RadarRole.Track;
        if (_roleCache.TryGetValue(s, out var c) && Time.frameCount - c.frame < 600) return c.role;
        RadarRole role = RadarRole.Search;
        var systems = s._baseObject?._obp?._weaponSystems;
        if (systems != null)
            foreach (WeaponSystem ws in systems)
                if (ws?._vwp?._associatedSensors != null && ws._vwp._associatedSensors.Contains(s)) { role = RadarRole.SearchAndTrack; break; }
        if (_roleCache.Count > 2000) _roleCache.Clear();
        _roleCache[s] = (role, Time.frameCount);
        return role;
    }

    private static readonly Dictionary<SensorSystem, (RadarRole role, int frame)> _roleCache = new Dictionary<SensorSystem, (RadarRole, int)>();

    private static readonly HashSet<string> _shapeLogged = new HashSet<string>();

    /// <summary>
    /// To-do 125 step 4: a weapons radar (target / weapon channels) that the game gives nothing but a Dummy at the unit's origin - no
    /// dish part, no MountPosition (a self-contained SAM vehicle in a mod; base game: Rapier Blindfire) - would beam from the ground
    /// under the vehicle's middle. Game data instead: the weapon that lists this radar (AssociatedSensors) and has a mount with a model
    /// of its own (the launcher turret) - the beam starts at the top of that mount. No such weapon: unchanged.
    /// </summary>
    private static bool TurretRadar(SensorSystem s, ObjectBase owner, out Vector3 at, out float radius)
    {
        at = default;
        radius = 0f;
        if (!(s is SensorSystemRadar radar) || s._sensorObject != null) return false;
        if (RoleOf(s) == RadarRole.Search) return false;   // search-only radars keep the game's position
        GameObject mount = s._mountObject;
        if (mount != null && (owner.transform.InverseTransformPoint(mount.transform.position).sqrMagnitude > 1e-10f
                              || RendererBounds(mount.transform, owner, out _))) return false;   // a real mount point or part
        if (!WeaponMountTop(s, owner, out at, out radius, out string weapon, out string mountName)) return false;
        string key = (owner._obp?._objectIniName ?? "?") + "|" + s._systemName + "|turret";
        if (_shapeLogged.Count <= 300 && _shapeLogged.Add(key))
            Plugin.Log.LogInfo($"Shape rules: {s._systemName} on {owner._obp?._objectIniName} has no mount point of its own - beams start on " +
                               $"top of {weapon}'s mount ({mountName}), the weapon it guides.");
        return true;
    }

    /// <summary>The mount object of the weapon that lists this sensor (AssociatedSensors), when it has a model of its own.</summary>
    private static bool WeaponMountOf(SensorSystem s, ObjectBase owner, out GameObject mount, out string weapon)
    {
        mount = null; weapon = null;
        var systems = owner._obp?._weaponSystems;
        if (systems == null) return false;
        foreach (WeaponSystem ws in systems)
        {
            var sensors = ws?._vwp?._associatedSensors;
            if (sensors == null || !sensors.Contains(s)) continue;
            GameObject wm = ws._vwp._mountObject;
            if (wm == null || wm.transform == owner.transform || !RendererBounds(wm.transform, owner, out _)) continue;
            mount = wm; weapon = ws._systemName;
            return true;
        }
        return false;
    }

    /// <summary>The top of the mount of the weapon that lists this sensor (AssociatedSensors), when that mount has a model of its own.</summary>
    private static bool WeaponMountTop(SensorSystem s, ObjectBase owner, out Vector3 at, out float radius, out string weapon, out string mountName)
    {
        at = default; radius = 0f; weapon = mountName = null;
        var systems = owner._obp?._weaponSystems;
        if (systems == null) return false;
        foreach (WeaponSystem ws in systems)
        {
            var sensors = ws?._vwp?._associatedSensors;
            if (sensors == null || !sensors.Contains(s)) continue;
            GameObject wm = ws._vwp._mountObject;
            if (wm == null || wm.transform == owner.transform || !RendererBounds(wm.transform, owner, out Bounds b)) continue;
            at = new Vector3(b.center.x, b.max.y, b.center.z);
            radius = Mathf.Max(0.25f * Mathf.Min(b.size.x, b.size.z), 0.05f / Runner.MetersPerUnit);
            weapon = ws._systemName; mountName = wm.name;
            return true;
        }
        return false;
    }

    /// <summary>
    /// To-do 125, ground units: a radar that tracks or guides weapons, on the game's empty Dummy mount with no radar part of its own
    /// (SensorObject), whose game position cannot be right - the unit's origin (Redut Plinth Net, SA-3 launcher Pop Group Search: the
    /// beam would start in the ground) or outside the model (Rapier Blindfire and SA-3 launcher Pop Group: 0.17 up, five times the
    /// vehicle's height): the top of the mount of the weapon it guides, else the top of the model. A position on the model stands
    /// (FPS-20 / TPS-27 radomes, SA-8's turret). Game data and the model only, no list.
    /// </summary>
    private static bool GroundRadar(SensorSystem s, ObjectBase owner, out Vector3 at, out float radius)
    {
        at = default;
        radius = 0f;
        if (!(s is SensorSystemRadar radar) || s._sensorObject != null) return false;
        if (RoleOf(s) == RadarRole.Search) return false;   // search-only radars keep the game's position
        GameObject mount = s._mountObject;
        if (mount != null && mount.transform != owner.transform && RendererBounds(mount.transform, owner, out _)) return false;   // a real part
        Vector3 g = mount != null ? mount.transform.position : s.SensorPosition;
        Transform ot = owner.transform;
        bool atOrigin = ot.InverseTransformPoint(g).sqrMagnitude < 1e-10f;
        bool outside = !Models.InBox(owner, g, 0.05f);
        string rule;
        if (!atOrigin && !outside)
        {
            // on the model (SA-8: the game's point is inside the turret): a forward dish near that point (within half the model's
            // height), else the game's position stands (user / agy review 2026-12-16)
            if (!RendererBounds(ot, owner, out Bounds mb0)) return false;
            if (!TwinShape(s, ot, owner, out at, out radius, out string nearNote, false, true, true, g, 0.5f * mb0.size.y)) return false;
            rule = nearNote + " near the game's point";
        }
        else if (WeaponMountOf(s, owner, out GameObject wm, out string weapon)
                 && TwinShape(s, wm.transform, owner, out at, out radius, out string wNote, false, true))
            rule = $"{wNote} on {weapon}'s mount ({wm.name}), the weapon it guides";
        else if (WeaponMountTop(s, owner, out at, out radius, out weapon, out string mountName))
        {
            // the middle of that mount, not its top (user 2026-12-16: Rapier's dot sat on a tiny dome on top)
            if (wm != null && RendererBounds(wm.transform, owner, out Bounds wb)) at = wb.center;
            rule = $"middle of {weapon}'s mount ({mountName}), the weapon it guides";
        }
        else if (RendererBounds(ot, owner, out Bounds ub))
        {
            // user 2026-12-16 (Redut: the top of the model was the missile canister): no radar modelled -> the middle of the model
            at = ub.center;
            radius = Mathf.Clamp(0.05f * Mathf.Min(ub.size.x, ub.size.z), 0.05f / Runner.MetersPerUnit, ModuleMaxRadius);
            rule = "middle of the model (no radar part, no weapon mount with a model)";
        }
        else return false;
        string key = (owner._obp?._objectIniName ?? "?") + "|" + s._systemName + "|ground";
        if (_shapeLogged.Count <= 300 && _shapeLogged.Add(key))
            Plugin.Log.LogInfo($"Shape rules: {s._systemName} on {owner._obp?._objectIniName}: the game's position " +
                               $"{(atOrigin ? "is the unit's origin" : "is outside the model")} - beams start at {rule}.");
        return true;
    }

    private static void ShapeReport(ObjectBase owner, SensorSystem s, Vector3 at)
    {
        string key = (owner._obp?._objectIniName ?? "?") + "|" + s._systemName;
        if (_shapeLogged.Count > 300 || !_shapeLogged.Add(key)) return;
        Plugin.Log.LogInfo($"Shape rules: beam start of {s._systemName} on {owner._obp?._objectIniName} came out outside the ship's model - " +
            "the sensor's own position is used (set [Radar:...] BeamStart in the exceptions file to place it exactly).");
    }

    /// <summary>[Unit:&lt;ini&gt;] &lt;radar&gt;.BeamStart = x,y,z (metres, the unit's own axes: x right, y up, z forward) and
    /// &lt;radar&gt;.BeamRadius (metres), else the same keys without the radar prefix under [Radar:&lt;radar&gt;].</summary>
    internal static bool BeamOverride(SensorSystem s, out Vector3 start, out float radius)
    {
        start = default;
        radius = 0f;
        ObjectBase owner = s?._baseObject;
        if (owner == null) return false;
        string ini = owner._obp?._objectIniName, name = s._systemName;
        string at = ini != null ? Exceptions.Get("Unit", ini, name + ".BeamStart") : null;
        string rad = ini != null ? Exceptions.Get("Unit", ini, name + ".BeamRadius") : null;
        if (string.IsNullOrEmpty(at)) { at = Exceptions.Get("Radar", name, "BeamStart"); rad = Exceptions.Get("Radar", name, "BeamRadius"); }
        if (string.IsNullOrEmpty(at)) return false;
        string[] p = at.Split(',');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (p.Length != 3 || !float.TryParse(p[0].Trim(), System.Globalization.NumberStyles.Float, ci, out float x)
            || !float.TryParse(p[1].Trim(), System.Globalization.NumberStyles.Float, ci, out float y)
            || !float.TryParse(p[2].Trim(), System.Globalization.NumberStyles.Float, ci, out float z))
        {
            Plugin.LogOnce("beam-override-" + name, new System.FormatException($"BeamStart for {name} must be x,y,z in metres, got '{at}'"));
            return false;
        }
        start = owner.transform.TransformPoint(new Vector3(x, y, z) / Runner.MetersPerUnit);
        float rm = 1.5f;
        if (!string.IsNullOrEmpty(rad)) float.TryParse(rad.Trim(), System.Globalization.NumberStyles.Float, ci, out rm);
        radius = Mathf.Max(0.05f, rm) / Runner.MetersPerUnit;
        return true;
    }

    private static float SensorBeamShape(SensorSystem s, ObjectBase owner, ref Vector3 start)
    {
        // an aircraft's radar: the antenna behind the radome, found from the model's shape (Radome, the same rule for every aircraft);
        // else 90 % of the way from its tail to its nose and 10 % of its height below the centre line, a frustum whose start is 5 %
        // of the aircraft's width across - not the sensor's own position
        if (owner.IsAirUnit)
        {
            if (!(s is SensorSystemRadar)) return 0f;
            // a tail radar (tail-gun fire control / tail warning) is not the nose radar: its own point at the tail
            if (Radome.IsTailRadar(s, owner) && Radome.TailPoint(s, owner, out Vector3 tail, out float tailR)) { start = tail; return tailR; }
            if (Radome.Get(owner, out Vector3 ant, out float antR)) { start = ant; return antR; }
            start = Models.SeekerPointOf(owner, 0.9f) - owner.transform.up * (0.1f * Models.HeightOf(owner));
            return 0.5f * 0.05f * Models.WidthOf(owner);
        }
        if (!_sensorRadius.TryGetValue(s, out var c) || Time.frameCount - c.frame >= 300)
        {
            float r = 0f, moduleR = 0f, dishR = 0f, mountOwnR = 0f;
            Transform dishT = null;
            Vector3 local = Vector3.zero, dishCentre = Vector3.zero, domeCentre = Vector3.zero;
            bool dome = false, pending = false;
            string shapeNote = "";
            try
            {
                GameObject mount = s._mountObject;
                Transform stop = owner._obp?._visibleObjectsParent != null ? owner._obp._visibleObjectsParent.transform : owner.transform;
                for (Transform t = mount != null ? mount.transform : null; t != null && t != stop && t != owner.transform; t = t.parent)
                {
                    float tr = RendererRadius(t, owner);
                    if (tr > ModuleMaxRadius) break;
                    if (tr > moduleR) moduleR = tr;
                }
                if (s._sensorObject != null && RendererBounds(s._sensorObject.transform, owner, out Bounds db))
                {
                    // the dish's own shape (to-do 19): its true radius across the face and the face's middle; else the old box
                    // half-diagonal (~1.4x a round dish face-on, more when turned)
                    if (TwinShape(s, s._sensorObject.transform, owner, out Vector3 tc, out float tr2, out string twinNote)) { dishR = tr2; dishCentre = tc; shapeNote = twinNote; }
                    else if (DishShape(s._sensorObject.transform, owner, out Vector3 dc, out float dr, out shapeNote)) { dishR = dr; dishCentre = dc; }
                    else
                    {
                        // a locked dish model still being copied back (MeshReader): the box half-diagonal is ~1.4x the face, which
                        // showed as a beam briefly too wide (user 2026-11-01) - meanwhile ~the face (0.7 x), looked at again in 15 frames
                        pending = shapeNote.StartsWith("dish model locked");
                        dishR = db.extents.magnitude * (pending ? 0.7f : 1f);
                        dishCentre = db.center;
                    }
                }
                // no separate dish: a dome or director - its own mount's size, not the whole chain of parents up to ~12 m
                else if (mount != null && RendererBounds(mount.transform, owner, out Bounds mb))
                {
                    Vector3 e = owner.transform.InverseTransformVector(mb.extents);
                    float wx = Mathf.Abs(e.x), wz = Mathf.Abs(e.z), wy = Mathf.Abs(e.y);
                    float narrow = Mathf.Min(wx, wz), wide = Mathf.Max(wx, wz);
                    if (narrow > 0f && narrow <= ModuleMaxRadius)
                    {
                        mountOwnR = narrow;
                        // round seen from above and not flat: a radome - the beam starts inside it, at its middle
                        if (narrow / wide >= 0.75f && wy >= 0.5f * narrow) { domeCentre = mb.center; dome = true; }
                        // to-do 125 (2026-12-16): a tracking radar whose game position is the FOOT of its mount (bottom 30 % of the mount's
                        // model: SA-11 Front Dome and Nike TTR on the ground, Bass Tilt's base plate, gun directors' pedestals) - the middle
                        // of the mount's model instead (shape125 results/mount-foot-survey.md + mount-foot-sheet.png: 66 of 77, 18 types)
                        else if ((RoleOf(s) == RadarRole.Track || RoleOf(s) == RadarRole.SearchAndTrack) && mb.size.y > 0f
                                 && s.SensorPosition.y - mb.min.y < 0.3f * mb.size.y)
                        { domeCentre = mb.center; dome = true; shapeNote = "mount middle (game position at its foot)"; }
                    }
                }
                if (s._sensorObject == null && mount != null && mount.transform != owner.transform
                    && TwinShape(s, mount.transform, owner, out Vector3 mtc, out float mtr, out string mtNote,
                                 RoleOf(s) == RadarRole.Track || RoleOf(s) == RadarRole.SearchAndTrack,   // tracking radars: also one main dish (Cross Sword)
                                 owner is LandUnit && (RoleOf(s) == RadarRole.Track || RoleOf(s) == RadarRole.SearchAndTrack))   // land: forward dish / front dome
                    && Plugin.BeamFromDish.Value && mtr <= ModuleMaxRadius)
                {
                    r = mtr;
                    dishT = mount.transform;
                    local = dishT.InverseTransformPoint(mtc);
                    dishR = mtr;
                    dome = false;
                    shapeNote = mtNote;
                }
                else if (Plugin.BeamFromDish.Value && dishR > 0f && dishR <= ModuleMaxRadius)
                {
                    r = dishR;
                    dishT = s._sensorObject.transform;
                    local = dishT.InverseTransformPoint(dishCentre);
                }
                else if (Plugin.BeamFromDish.Value && mountOwnR > 0f)
                {
                    r = Mathf.Min(mountOwnR, moduleR > 0f ? moduleR : mountOwnR);
                    if (dome && mount != null)
                    {
                        dishT = mount.transform;
                        local = dishT.InverseTransformPoint(domeCentre);
                    }
                }
                else
                {
                    r = moduleR > 0f ? moduleR : 0.03f;
                }
            }
            catch (System.Exception e) { Plugin.LogOnce("sensor-size", e); }
            string kind = dishT != null ? (dome ? "dome" : "dish") : (s._sensorObject != null && dishR <= 0f ? "dish has no model" : (moduleR <= 0f ? "no model" : "mount only"));
            c = (r * 0.8f, dishT, local, kind, pending ? Time.frameCount - 285 : Time.frameCount);
            if (_sensorRadius.Count > 500) _sensorRadius.Clear();
            _sensorRadius[s] = c;
            // the numbers, for your own side's radars (once per sensor, so the log can be read instead of looking at pictures)
            if (owner.IsPlayerObject && !pending && _beamLogged.Count < 60 && _beamLogged.Add(s))   // count first: the set no longer grows (bug list 2026-11-12 #22)
            {
                const float m = 67.200066f;
                Vector3 sp = s.SensorPosition;
                Vector3 begin = dishT != null ? dishT.TransformPoint(local) : sp;
                string mode = dishT != null ? (dome ? "DOME (mount's own round model)" : "DISH") : (s._sensorObject == null ? (mountOwnR > 0f ? "mount's own size (no separate dish object)" : "module (no separate dish object)") : (dishR <= 0f ? "module (dish object has no model)" : "module (dish too big or switched off)"));
                Plugin.Log.LogInfo($"Beam start {owner.getUIDAndName()} / {s._systemName}: {mode}; module {moduleR * m:0.0} m, dish {dishR * m:0.0} m{(shapeNote.Length > 0 ? " (" + shapeNote + ")" : "")}, " +
                                   $"mount {mountOwnR * m:0.0} m, beam radius {c.radius * m:0.0} m; starts {(begin - sp).magnitude * m:0.0} m from the sensor position ({(begin.y - sp.y) * m:+0.0;-0.0} m up)");
            }
        }
        if (c.dish != null) start = c.dish.TransformPoint(c.local);
        return c.radius;
    }

    private static readonly HashSet<SensorSystem> _beamLogged = new HashSet<SensorSystem>();
    private static readonly List<MeshFilter> _dishFilters = new List<MeshFilter>();
    private static readonly Dictionary<SensorSystem, (Transform root, bool ok, Vector3 local, float radius, string note)> _twin =
        new Dictionary<SensorSystem, (Transform, bool, Vector3, float, string)>();

    /// <summary>
    /// To-do 125: a radar with two dishes side by side (ShapeCore AntennaCore.Twin, from the raw mesh of the radar's own part and its
    /// children, see-through mesh dishes included): identical dishes -> beam from between them with one dish's radius (Head Light on
    /// Kiev, Moskva, Kara, Kresta II: the big target-tracking pair, not the middle of the whole cluster); one dish plainer -> that one,
    /// the transmitter (Hawk HPI). mainDish (a tracking radar that is only a mount part): else its one main dish (Cross Sword's front
    /// dish, gun directors' dishes - AntennaCore.Find). Measured once per radar in the unit's own axes (y up), kept in the part's frame so it turns with it.
    /// False for everything else (one dish, locked model): the caller's own rules. Off with ShapeRules.
    /// </summary>
    private static bool TwinShape(SensorSystem s, Transform root, ObjectBase owner, out Vector3 centre, out float radius, out string note, bool mainDish = false,
                                  bool front = false, bool nearOnly = false, Vector3 nearWorld = default, float nearR = 0f)
    {
        centre = default; radius = 0f; note = "";
        if (!Plugin.ShapeRules.Value || root == null) return false;
        if (_twin.TryGetValue(s, out var c) && c.root == root)
        {
            if (!c.ok) return false;
            centre = root.TransformPoint(c.local); radius = c.radius * root.lossyScale.x; note = c.note; return true;
        }
        Models.DetailedUnder(root, owner, _dishFilters);
        var X = new List<float>(); var Y = new List<float>(); var Z = new List<float>(); var T = new List<int>();
        Transform ot = owner.transform;
        bool locked = false;
        foreach (MeshFilter mf in _dishFilters)
        {
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) continue;
            if (!MeshReader.Get(mesh, out MeshReader.Data md)) { locked = true; continue; }
            Matrix4x4 w = mf.transform.localToWorldMatrix;
            int b = X.Count;
            foreach (Vector3 v in md.Verts) { Vector3 q = ot.InverseTransformPoint(w.MultiplyPoint3x4(v)); X.Add(q.x); Y.Add(q.y); Z.Add(q.z); }
            foreach (int t in md.Tris) T.Add(b + t);
        }
        _dishFilters.Clear();
        if (locked || X.Count == 0) return false;   // not cached: looked at again once the model is readable, or there
        AntennaPick p = nearOnly ? default : AntennaCore.Find(X, Y, Z, T, mainDish);
        // land units (user / agy review 2026-12-16): no twin or main dish - the forward dish / front dome of the mount
        if (!p.Ok && front)
        {
            Vector3 f = ot.InverseTransformDirection(root.forward);
            Vector3 nl = ot.InverseTransformPoint(nearWorld);
            p = AntennaCore.Front(X, Y, Z, T, f.x, f.y, f.z, nearOnly, nl.x, nl.y, nl.z, nearR / Mathf.Max(ot.lossyScale.x, 1e-9f));
        }
        if (_twin.Count > 1000) _twin.Clear();
        if (!p.Ok) { _twin[s] = (root, false, default, 0f, ""); return false; }
        Vector3 world = ot.TransformPoint(new Vector3(p.X, p.Y, p.Z));
        float rWorld = p.Radius * ot.lossyScale.x;
        const float m = 67.200066f;
        note = p.Front ? (p.Single ? $"forward dish {p.FaceA * m:0.0} m" : $"front dome {p.FaceA * m:0.0} m") : p.Single ? $"main dish {p.FaceA * m:0.0} m on the mount" : p.Transmit ? $"twin dishes {p.FaceA * m:0.0} m, one plainer: the transmitter" : $"twin dishes {p.FaceA * m:0.0} m: between them";
        _twin[s] = (root, true, root.InverseTransformPoint(world), rWorld / Mathf.Max(root.lossyScale.x, 1e-9f), note);
        string key = (owner._obp?._objectIniName ?? "?") + "|" + s._systemName + "|twin";
        if (_shapeLogged.Count <= 300 && _shapeLogged.Add(key))
            Plugin.Log.LogInfo($"Shape rules: {s._systemName} on {owner._obp?._objectIniName}: {note}, beam radius {rWorld * m:0.0} m.");
        centre = world; radius = rWorld;
        return true;
    }

    /// <summary>
    /// A radar dish's true size from its own points (to-do 19, the aircraft radome idea for ships): the principal axes of the dish
    /// part's vertices - the thinnest one is where it faces, the two others span its face. centre = the middle of the face, radius =
    /// half the larger face extent. Only when it looks like a dish: readable, its face 0.5-12 m across, the two face extents within
    /// 2:1 and the depth at most 1.5 x the face (the dish part often carries its feed housing: SPG-62 2.5 m across, 2.2 m deep). False (note says why): the caller keeps the old box size.
    /// </summary>
    private static bool DishShape(Transform dish, ObjectBase owner, out Vector3 centre, out float radius, out string note)
    {
        if (!Plugin.ShapeRules.Value) { centre = default; radius = 0f; note = "shape rules off"; return false; }   // to-do 46
        const float m = 67.200066f;
        centre = default;
        radius = 0f;
        Models.DetailedUnder(dish, owner, _dishFilters);
        var pts = new List<Vector3>();
        int locked = 0;
        foreach (MeshFilter mf in _dishFilters)
        {
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) continue;
            // a locked dish model is copied back from the graphics card (MeshReader): the old size until it arrives
            if (!MeshReader.Get(mesh, out MeshReader.Data md)) { locked++; continue; }
            Matrix4x4 w = mf.transform.localToWorldMatrix;
            foreach (Vector3 v in md.Verts) pts.Add(w.MultiplyPoint3x4(v));
        }
        _dishFilters.Clear();
        if (pts.Count < 8) { note = locked > 0 ? "dish model locked, not read (yet) - old size" : "too few points - old size"; return false; }
        Vector3 mean = Vector3.zero;
        foreach (Vector3 p in pts) mean += p;
        mean /= pts.Count;
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (Vector3 p in pts)
        {
            Vector3 q = p - mean;
            xx += q.x * q.x; xy += q.x * q.y; xz += q.x * q.z; yy += q.y * q.y; yz += q.y * q.z; zz += q.z * q.z;
        }
        Vector3[] axes = PrincipalAxes(new[,] { { xx, xy, xz }, { xy, yy, yz }, { xz, yz, zz } });
        var lo = new float[3];
        var hi = new float[3];
        for (int k = 0; k < 3; k++) { lo[k] = float.MaxValue; hi[k] = float.MinValue; }
        foreach (Vector3 p in pts)
            for (int k = 0; k < 3; k++)
            {
                float d = Vector3.Dot(p - mean, axes[k]);
                lo[k] = Mathf.Min(lo[k], d);
                hi[k] = Mathf.Max(hi[k], d);
            }
        // axes come largest spread first: 0 and 1 span the face, 2 is the depth
        float a = hi[0] - lo[0], b = hi[1] - lo[1], depth = hi[2] - lo[2];
        float face = Mathf.Max(a, b);
        note = $"shape: face {a * m:0.0} x {b * m:0.0} m, depth {depth * m:0.0} m";
        if (face * m < 0.5f || face * m > 12f || Mathf.Min(a, b) < 0.5f * face || depth > 1.5f * face) { note += " - not dish-like, old size"; return false; }
        centre = mean;
        for (int k = 0; k < 3; k++) centre += axes[k] * (0.5f * (lo[k] + hi[k]));
        radius = 0.5f * face;
        return true;
    }

    /// <summary>Eigenvectors of a symmetric 3x3 matrix (Jacobi rotations), sorted by eigenvalue, largest first.</summary>
    private static Vector3[] PrincipalAxes(float[,] a)
    {
        var v = new float[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int sweep = 0; sweep < 24; sweep++)
        {
            int p = 0, q = 1;
            float big = Mathf.Abs(a[0, 1]);
            if (Mathf.Abs(a[0, 2]) > big) { p = 0; q = 2; big = Mathf.Abs(a[0, 2]); }
            if (Mathf.Abs(a[1, 2]) > big) { p = 1; q = 2; big = Mathf.Abs(a[1, 2]); }
            if (big < 1e-12f) break;
            float theta = 0.5f * Mathf.Atan2(2f * a[p, q], a[q, q] - a[p, p]);
            float c = Mathf.Cos(theta), s = Mathf.Sin(theta);
            for (int k = 0; k < 3; k++)
            {
                float akp = a[k, p], akq = a[k, q];
                a[k, p] = c * akp - s * akq;
                a[k, q] = s * akp + c * akq;
            }
            for (int k = 0; k < 3; k++)
            {
                float apk = a[p, k], aqk = a[q, k];
                a[p, k] = c * apk - s * aqk;
                a[q, k] = s * apk + c * aqk;
            }
            for (int k = 0; k < 3; k++)
            {
                float vkp = v[k, p], vkq = v[k, q];
                v[k, p] = c * vkp - s * vkq;
                v[k, q] = s * vkp + c * vkq;
            }
        }
        var order = new[] { 0, 1, 2 };
        System.Array.Sort(order, (i, j) => a[j, j].CompareTo(a[i, i]));
        var axes = new Vector3[3];
        for (int k = 0; k < 3; k++) axes[k] = new Vector3(v[0, order[k]], v[1, order[k]], v[2, order[k]]).normalized;
        return axes;
    }

    /// <summary>The box round the meshes under a part of a unit, on its most detailed model whatever the game shows now (Models.DetailedUnder); false: none.</summary>
    private static bool RendererBounds(Transform t, ObjectBase owner, out Bounds b)
    {
        Models.DetailedUnder(t, owner, _boxFilters);
        bool any = false;
        b = default;
        foreach (MeshFilter mf in _boxFilters)
        {
            MeshRenderer mr = mf != null && mf.sharedMesh != null ? mf.GetComponent<MeshRenderer>() : null;
            if (mr == null || !mr.enabled) continue;
            Bounds box = Models.BoxOf(mf, mr);
            if (!any) { b = box; any = true; }
            else b.Encapsulate(box);
        }
        _boxFilters.Clear();
        return any;
    }

    private static readonly List<MeshFilter> _boxFilters = new List<MeshFilter>();

    private static float RendererRadius(Transform t, ObjectBase owner) => RendererBounds(t, owner, out Bounds b) ? b.extents.magnitude : 0f;

    /// <summary>
    /// How much of the target a munition's frustum still holds, from the seeker's own field of view (_seekerFOV, narrow when it was
    /// launched at a target). Far out the whole target is inside; once the target would fill more than SeekerFovFill of the view
    /// (0.5 = half of it), the frustum's angle stays at that share of the view, so its target end (and how far it runs past the
    /// target) narrows steadily with range onto the aim point - a narrow seeker starts early, a wide one late, any approach.
    /// </summary>
    private static float DiveCapture(WeaponBase wb, Vector3 nose, Vector3 target, float radius)
    {
        float fov = wb._ap != null ? wb._ap._seekerFOV : 0f;
        if (fov <= 0f || fov >= 179f) return radius;
        float fill = Mathf.Clamp(LookSettings.SeekerFovFill.Now, 0.05f, 1f);
        float half = Mathf.Clamp(fov * 0.5f * fill, 0.1f, 85f) * Mathf.Deg2Rad;
        float range = (target - nose).magnitude;
        return Mathf.Max(Mathf.Min(radius, range * Mathf.Tan(half)), radius * 0.02f);
    }

    /// <summary>The target lies inside the seeker's widest field of view (its field of view or its gimbal limit) around the weapon's nose.</summary>
    private static bool InSeekerView(WeaponBase wb, Vector3 nose, Vector3 target)
    {
        target -= _endShift;   // (by where it really is: at the drawn height a cone vanished on the way in, strict fair, 2026-12-22)
        AmmunitionParameters ap = wb._ap;
        if (ap == null) return true;
        float widest = Mathf.Max(ap._seekerFOV, ap._seekerGimbalFOV);
        if (widest <= 0f || widest >= 359f) return true;
        // as SeekerBase.isInSensorFOV: a wake seeker sees all round (the game sets its angle to 350), a missile popping up / popped
        // up is tested flat, and so is a weapon whose data ignores the height difference (to-do 32, 2026-11-11)
        if (wb._seeker is WakeSeeker) return true;
        Vector3 fwd = wb.transform.forward;
        if (wb is Missile m && (m._poppingUp || m._hasPoppedUp))
        {
            target.y = 0f;
            nose.y = 0f;
            fwd.y = 0f;
        }
        if (ap._ignoreHeightDifferenceForTargetDist)
        {
            target.y = nose.y;
            fwd.y = 0f;
        }
        Vector3 to = target - nose;
        if (to.sqrMagnitude < 1e-8f || fwd.sqrMagnitude < 1e-8f) return true;
        return Vector3.Angle(fwd, to) <= widest * 0.5f;
    }

    /// <summary>
    /// A frustum between two ends. An end that "captures" is a target: the frustum runs on past its middle by its radius and is wide
    /// enough there that the whole target is inside. The other end has the given radius (0 = a point).
    /// </summary>
    private static void Link(Vector3 from, float rFrom, bool captureFrom, Vector3 to, float rTo, bool captureTo, Color col, float alpha, Vector3 cutNormal = default)
    {
        Vector3 d = to - from;
        float len = d.magnitude;
        if (len < 1e-3f) return;
        Vector3 axis = d / len;
        Vector3 a = from, b = to;
        float ra = rFrom, rb = rTo;
        if (captureTo)
        {
            float total = len + rTo;
            b = to + axis * rTo;
            rb = Mathf.Max(rTo, ra + (rTo - ra) * total / len);
        }
        if (captureFrom)
        {
            float total = len + rFrom;
            a = from - axis * rFrom;
            ra = Mathf.Max(rFrom, rFrom * (total - rb) / len);
        }
        // the end that is not a target is the seeker: that is the end cut flat
        Frustum(a, ra, b, rb, col, alpha, cutNormal, captureFrom ? (captureTo ? 0 : 2) : 1);
    }

    /// <summary>A field-of-view frustum: from the seeker end (radius r0) along axis, opening at the half angle, out to length.</summary>
    /// <summary>
    /// ceilingDeg >= 0: cut on top by a ceiling that starts at the seeker and rises ahead (along the axis' level heading) at that angle -
    /// a surface shot's search basket (Scene.SurfaceFan): with the sea cut below, a thick fan whose height grows with range.
    /// </summary>
    /// skimNear > 0 (a sea-skimmer, Scene.SkimNear; user 2026-11-03, screenshot with lines from the missile: "I need it to project
    /// like this"): instead, what the seeker looks down on, projected from the seeker - under a plane from the seeker to skimTop (world
    /// units) above the sea at the full length ("as tall as a carrier"), above a plane from the seeker down to the sea at skimNear x
    /// length, and above the sea; both planes level across the heading; every cut face filled.
    /// </summary>
    private static void FovFrustum(Vector3 nose, float r0, Vector3 axis, float halfAngleDeg, float length, Color col, float alpha, Vector3 cutNormal = default,
                                   float ceilingDeg = -1f, float skimNear = -1f, float skimTop = 0f)
    {
        _ofSeeker = true;
        try { FovShape(nose, r0, axis, halfAngleDeg, length, col, alpha, cutNormal, ceilingDeg, skimNear, skimTop); }
        finally { _ofSeeker = false; }
    }

    /// <summary>A seeker's cone onto its target (Link, with the seeker cones' own glow switch).</summary>
    private static void SeekerLink(Vector3 from, float rFrom, Vector3 to, float rTo, bool captureTo, Color col, float alpha, Vector3 cutNormal, bool captureFrom = false)
    {
        _ofSeeker = true;
        try { Link(from, rFrom, captureFrom, to, rTo, captureTo, col, alpha, cutNormal); }
        finally { _ofSeeker = false; }
    }

    private static void FovShape(Vector3 nose, float r0, Vector3 axis, float halfAngleDeg, float length, Color col, float alpha, Vector3 cutNormal, float ceilingDeg, float skimNear, float skimTop)
    {
        if (axis.sqrMagnitude < 1e-8f || length < 1e-3f) return;
        axis.Normalize();
        Vector3 level = new Vector3(axis.x, 0f, axis.z);
        if (skimNear > 0f && nose.y > 1e-4f && level.sqrMagnitude > 1e-6f)
        {
            level.Normalize();
            float along = Vector3.Dot(nose, level);
            // top: from the seeker to skimTop above the sea at the full length: y <= nose.y - tanT x (distance ahead)
            float tanT = (nose.y - Mathf.Max(0f, skimTop)) / length;
            _topN = -level * tanT - Vector3.up;
            _topD = nose.y + tanT * along;
            _topCut = true;
            // bottom: from the seeker down to the sea at skimNear x length: y >= nose.y - tanB x (distance ahead)
            float tanB = nose.y / Mathf.Max(1e-4f, skimNear * length);
            _botN = Vector3.up + level * tanB;
            _botD = -(nose.y + tanB * along);
            _botCut = true;
            _forceSea = true;   // the strip lies on the water whatever ClipAtSea says
            // finally: an exception must not leave the cuts on for later shapes (bug list 2026-11-12 #18)
            try { Frustum(nose, r0, nose + axis * length, r0 + Mathf.Tan(halfAngleDeg * Mathf.Deg2Rad) * length, col, alpha, cutNormal, 1); }
            finally { _topCut = _botCut = _forceSea = false; }
            return;
        }
        if (ceilingDeg >= 0f && level.sqrMagnitude > 1e-6f)
        {
            // keep y <= nose.y + tan * (distance ahead): f(p) = dot(n, p) + d >= 0
            level.Normalize();
            float tan = Mathf.Tan(Mathf.Clamp(ceilingDeg, 0f, 80f) * Mathf.Deg2Rad);
            _topN = level * tan - Vector3.up;
            _topD = nose.y - tan * Vector3.Dot(nose, level);
            _topCut = true;
        }
        try { Frustum(nose, r0, nose + axis * length, r0 + Mathf.Tan(halfAngleDeg * Mathf.Deg2Rad) * length, col, alpha, cutNormal, 1); }
        finally { _topCut = false; }
    }

    /// <summary>The ceiling of a surface shot's search basket while it is drawn (FovFrustum): keep dot(_topN, p) + _topD >= 0.</summary>
    private static bool _topCut;
    private static Vector3 _topN;
    private static float _topD;
    // a sea-skimmer's floor (keep dot(_botN, p) + _botD >= 0) and its sea cut whatever ClipAtSea says
    private static bool _botCut, _forceSea;
    private static Vector3 _botN;
    private static float _botD;

    /// <summary>Which side of the sea surface (y = 0, the plane the drop lines end on) the shape being drawn keeps: +1 above, -1 below, 0 all.</summary>
    private static int _seaKeep;
    /// <summary>While a weapon's links are drawn: the side its seeker works on (+1 above, -1 below); 0 = go by the colour.</summary>
    private static int _coneSea;

    /// <summary>
    /// [Display] ClipAtSea (user 2026-11-01, to-do 54): a beam or cone is cut at the sea surface - radar, seeker, laser, jamming
    /// shapes keep the part above the water, sonar shapes (drawn in the sonar colour: sonar beams, sonar-homing torpedo seekers) only the
    /// part below it, so neither shows in the other medium. A seeker's cone goes by the kind of seeker (_coneSea): each kind may have a colour
    /// of its own (2026-12-22: a torpedo's cone in any other colour was cut away whole).
    /// </summary>
    private static int SeaSide(Color col)
    {
        if (!LookSettings.ClipAtSea.Now) return 0;
        if (_coneSea != 0) return _coneSea;
        Color s = Style.Sonar;
        bool sonar = Mathf.Abs(col.r - s.r) < 0.004f && Mathf.Abs(col.g - s.g) < 0.004f && Mathf.Abs(col.b - s.b) < 0.004f;
        return sonar ? -1 : 1;
    }

    private static Vector3[] _polyP = new Vector3[8], _polyQ = new Vector3[8];
    private static Color[] _polyC = new Color[8], _polyD = new Color[8];

    /// <summary>
    /// A triangle of the shape being drawn, cut by the sea surface (_seaKeep) and a surface shot's ceiling (_topCut): the polygon that
    /// is left (colours interpolated) as a fan of triangles.
    /// </summary>
    private static void SeaTri(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc)
    {
        if (_seaKeep == 0 && !_topCut && !_botCut) { Tri(a, ca, b, cb, c, cc); return; }
        _polyP[0] = a; _polyP[1] = b; _polyP[2] = c;
        _polyC[0] = ca; _polyC[1] = cb; _polyC[2] = cc;
        int n = 3;
        _capPlane = 1;
        if (_seaKeep != 0) n = ClipPoly(n, new Vector3(0f, _seaKeep, 0f), 0f);
        _capPlane = 2;
        if (_topCut && n >= 3) n = ClipPoly(n, _topN, _topD);
        _capPlane = 3;
        if (_botCut && n >= 3) n = ClipPoly(n, _botN, _botD);
        _capPlane = 0;
        for (int i = 1; i + 1 < n; i++) Tri(_polyP[0], _polyC[0], _polyP[i], _polyC[i], _polyP[i + 1], _polyC[i + 1]);
    }

    // where the shape being drawn crosses the sea (1) and the ceiling (2): the outline of the cut, filled by FinishCuts
    private static int _capPlane;
    private static readonly List<(Vector3 p, Color c)> _capSea = new List<(Vector3, Color)>(), _capTop = new List<(Vector3, Color)>(),
        _capBot = new List<(Vector3, Color)>();
    private static readonly List<(float angle, Vector3 p, Color c)> _capSorted = new List<(float, Vector3, Color)>();

    /// <summary>
    /// After a cut shape: fills each cut with a cap (user 2026-11-01: "nothing to fill the gap") - the shapes are convex, so the points
    /// where their triangles crossed a plane outline a convex polygon on it; sorted round their middle and drawn as a fan. The sea cap
    /// is cut by the ceiling too.
    /// </summary>
    private static void FinishCuts()
    {
        // each cap is cut by the planes applied after its own (sea, then ceiling, then a sea-skimmer's floor): their crossing points
        // were found on triangles already cut by the earlier planes
        if (!_noCaps)
        {
            if (_capSea.Count >= 3) CapPolygon(_capSea, new Vector3(0f, 1f, 0f), 1);
            if (_capTop.Count >= 3) CapPolygon(_capTop, _topN, 2);
            if (_capBot.Count >= 3) CapPolygon(_capBot, _botN, 3);
        }
        _capSea.Clear();
        _capTop.Clear();
        _capBot.Clear();
    }

    private static void CapPolygon(List<(Vector3 p, Color c)> pts, Vector3 normal, int own)
    {
        Vector3 n = normal.normalized;
        Vector3 e1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, e2 = Vector3.Cross(n, e1);
        Vector3 mid = Vector3.zero;
        Vector4 sum = Vector4.zero;
        foreach (var q in pts) { mid += q.p; sum += (Vector4)q.c; }
        mid /= pts.Count;
        Color midC = sum / pts.Count;
        _capSorted.Clear();
        foreach (var q in pts)
        {
            Vector3 r = q.p - mid;
            _capSorted.Add((Mathf.Atan2(Vector3.Dot(r, e2), Vector3.Dot(r, e1)), q.p, q.c));
        }
        _capSorted.Sort((x, y) => x.angle.CompareTo(y.angle));
        for (int i = 0; i < _capSorted.Count; i++)
        {
            var a = _capSorted[i];
            var b = _capSorted[(i + 1) % _capSorted.Count];
            if ((b.p - a.p).sqrMagnitude < 1e-12f) continue;
            bool byTop = own < 2 && _topCut, byBot = own < 3 && _botCut;
            if (!byTop && !byBot) { Tri(mid, midC, a.p, a.c, b.p, b.c); continue; }
            _polyP[0] = mid; _polyP[1] = a.p; _polyP[2] = b.p;
            _polyC[0] = midC; _polyC[1] = a.c; _polyC[2] = b.c;
            int m = 3;
            if (byTop) m = ClipPoly(m, _topN, _topD);
            if (byBot && m >= 3) m = ClipPoly(m, _botN, _botD);
            for (int k = 1; k + 1 < m; k++) Tri(_polyP[0], _polyC[0], _polyP[k], _polyC[k], _polyP[k + 1], _polyC[k + 1]);
        }
    }

    /// <summary>Clips the polygon in _polyP / _polyC to dot(normal, p) + d >= 0 (Sutherland-Hodgman, one plane); returns its new size.</summary>
    private static int ClipPoly(int n, Vector3 normal, float d)
    {
        int m = 0;
        for (int i = 0; i < n && m < 7; i++)
        {
            Vector3 p = _polyP[i], q = _polyP[(i + 1) % n];
            Color cp = _polyC[i], cq = _polyC[(i + 1) % n];
            float dp = Vector3.Dot(normal, p) + d, dq = Vector3.Dot(normal, q) + d;
            if (dp >= 0f) { _polyQ[m] = p; _polyD[m] = cp; m++; }
            if ((dp >= 0f) != (dq >= 0f) && m < 8)
            {
                float t = dp / (dp - dq);
                _polyQ[m] = Vector3.Lerp(p, q, t);
                _polyD[m] = Color.Lerp(cp, cq, t);
                if (_capPlane == 1) _capSea.Add((_polyQ[m], _polyD[m]));
                else if (_capPlane == 2) _capTop.Add((_polyQ[m], _polyD[m]));
                else if (_capPlane == 3) _capBot.Add((_polyQ[m], _polyD[m]));
                m++;
            }
        }
        (_polyP, _polyQ) = (_polyQ, _polyP);
        (_polyC, _polyD) = (_polyD, _polyC);
        return m;
    }

    private const int FrustumSteps = 28, RoundCapLevels = 6;
    internal const int FrustumRingSteps = FrustumSteps;

    // a module's cross-section for the next Frustum (API 5, Truth.Section): ring points in cone radii, x across (u), y up (v)
    private static Vector2[] _outline;
    private static int _outlineFrame = -1;

    internal static void SetOutline(Vector2[] ring) { _outline = ring; _outlineFrame = Time.frameCount; }

    internal static void ClearOutline() => _outline = null;

    /// <summary>
    /// A point of a rounded cone end. The cone runs from 'from' (radius rFrom) along axis to 'end' (radius rEnd), len long.
    /// The ring direction points away from the axis, s = 1 on the rim .. 0 on the axis. Range-true: the line from the start disc (radius rFrom x s) at angle
    /// halfA x s off the axis, len long. nose (narrow cones): half an ellipse from the flat rim out to half the end's radius past it.
    /// </summary>
    private static Vector3 CapPoint(Vector3 from, Vector3 axis, Vector3 ring, float rFrom, float len, float halfA, bool nose,
                                    Vector3 end, float rEnd, float s)
    {
        float ang = halfA * s;
        if (nose) return end + ring * (rEnd * s) + axis * (0.5f * Mathf.Abs(rEnd) * Mathf.Sqrt(Mathf.Max(0f, 1f - s * s)));
        return from + ring * (rFrom * s) + (axis * Mathf.Cos(ang) + ring * Mathf.Sin(ang)) * len;
    }

    private static readonly Vector2[] _unitRing = UnitRing();
    private static Vector2[] UnitRing()
    {
        var ring = new Vector2[FrustumSteps + 1];
        for (int i = 0; i < FrustumSteps; i++)
        {
            float angle = i * Mathf.PI * 2f / FrustumSteps;
            ring[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        ring[FrustumSteps] = ring[0];
        return ring;
    }

    private static readonly Vector3[] _ringDirs = new Vector3[FrustumSteps + 1];
    private static readonly Vector3[] _ringA = new Vector3[FrustumSteps + 1], _ringB = new Vector3[FrustumSteps + 1];

    // soft beams: the glow is nested 3D shells round the beam (user 2026-11-09: glow "not 2d"). v6, 2026-11-11 (to-do 106, user:
    // "too much separation and also it disappears when head on / right behind"): what the eye adds up along a line of sight is
    // the shells it crosses, so the glow at a distance from the beam is the number of shells wider than that. v5 hid each
    // shell's outline by fading every corner to nothing where the surface is edge-on to the camera - which also emptied the
    // glow right next to the beam (the gap), and all of it when looking along the beam (every side wall is edge-on then).
    // Now: more shells, packed close to the beam and thinning outward (radius grows with the square of the step), each equally
    // faint, so the glow is strongest at the beam and falls off smoothly; and the edge-on fade only takes a shell down to
    // ShellFloor, never to nothing, so the glow is the same thing from every side, head on included.
    // (the numbers - how many shells, their radii, alpha and fade - are in Looks.cs, shared with tools/OfflineRender, scene soft-beam)
    private static bool _shell;
    /// <summary>What is being drawn is a weapon's seeker cone, not a beam: its glow has a switch of its own ([Menu] ConeGlow, to-do 150).</summary>
    private static bool _ofSeeker;
    private static Vector3 _shellA, _shellAxis, _shellCam;
    private static float _shellLen;

    private static float ShellFade(Vector3 p) => Looks.ShellFade(p, _shellA, _shellAxis, _shellLen, _shellCam);

    private static void GlowHalo(Vector3 a, float ra, Vector3 b, float rb, Color col, float alpha, Vector3 cutNormal, int cutEnd, bool roundCap)
    {
        float gw = LookSettings.BeamGlowWidth.Now, strength = LookSettings.BeamGlowStrength.Now;
        if (strength <= 0f || gw <= 1f || alpha <= 0f) return;
        int shells = GlowShellsFor(a, ra, b, rb, gw);
        float each = Looks.GlowAlpha(alpha, strength, shells);
        if (ShareGlow(a, ra * gw, b, rb * gw, Alpha(col, each), shells, roundCap, cutEnd)) return;
        Vector2[] outline = _outline;   // the module cross-section belongs to the beam itself
        _outline = null;
        _shell = true;
        _shellA = a;
        _shellLen = (b - a).magnitude;
        _shellAxis = (b - a) / Mathf.Max(_shellLen, 1e-6f);
        _shellCam = _camPos;   // (Draw sets it from the camera; the menu's pictures set it themselves)
        // every shell the same faint alpha: all of them together (front and back wall) give about the beam's own brightness x
        // the strength setting just outside the beam
        try
        {
            for (int k = 1; k <= shells; k++)
            {
                float m = Looks.GlowScale(k, gw, shells);
                Frustum(a, ra * m, b, rb * m, col, each, cutNormal, cutEnd, roundCap, coarse: shells <= 6);
            }
        }
        finally { _shell = false; _outline = outline; }   // bug list 2026-11-12 #18
    }

    // At full density the outer shells of an overlapping pile approach solid opacity, even with the fill cap.
    // Share an existing 3D halo when the two screenspace profiles are close and their glow and cap settings agree.
    private static bool ShareGlow(Vector3 a, float ra, Vector3 b, float rb, Color color, int shells, bool roundCap, int cutEnd)
    {
        if (!_shareOverlappingGlow || _pvActive || _drawCam == null || _topCut || _botCut || _forceSea || _outline != null) return false;
        if (LookSettings.ClipAtSea.Now)
        {
            float pad = 1.6f * Mathf.Max(ra, rb);
            if (Mathf.Min(a.y, b.y) <= pad && Mathf.Max(a.y, b.y) >= -pad) return false;
        }
        const float u = 0.25f, v = 0.9f;
        Vector3 pa = _drawCam.WorldToScreenPoint(Vector3.Lerp(a, b, u));
        Vector3 pb = _drawCam.WorldToScreenPoint(Vector3.Lerp(a, b, v));
        float radiusA = Mathf.Lerp(ra, rb, u), radiusB = Mathf.Lerp(ra, rb, v);
        if (pa.z <= _drawCam.nearClipPlane + radiusA || pb.z <= _drawCam.nearClipPlane + radiusB) return false;
        float wpp = GlowWorldPerPixel();
        var footprint = new Looks.GlowFootprint(pa, radiusA / PixelSizeAtDepth(wpp, pa.z), pb, radiusB / PixelSizeAtDepth(wpp, pb.z));
        int capStyle = roundCap && LookSettings.RoundedConeEnds.Now ? cutEnd + 1 : 0;
        foreach (var other in _visibleGlows)
        {
            if (shells == other.shells && capStyle == other.capStyle && color.Equals(other.color)
                && Looks.SameGlowFootprint(footprint, other.footprint)) return true;
        }
        _visibleGlows.Add((footprint, color, shells, capStyle));
        return false;
    }

    private static readonly Plane[] _viewPlanes = new Plane[6];
    private static int _viewPlanesFrame = -1;
    private static Camera _viewPlanesCam;

    /// <summary>The box round a..b, grown by r (a rounded end bulges up to its radius), is outside the main view's camera frustum.
    /// Never in the menu's pictures.</summary>
    private static bool OffScreen(Vector3 a, Vector3 b, float r)
    {
        if (_pvActive || _drawCam == null) return false;
        if (_viewPlanesFrame != Time.frameCount || _viewPlanesCam != _drawCam)
        {
            GeometryUtility.CalculateFrustumPlanes(_drawCam, _viewPlanes);
            _viewPlanesFrame = Time.frameCount;
            _viewPlanesCam = _drawCam;
        }
        var box = new Bounds((a + b) * 0.5f, Vector3.zero);
        box.Encapsulate(a);
        box.Encapsulate(b);
        box.Expand(r * 2f);
        return !GeometryUtility.TestPlanesAABB(_viewPlanes, box);
    }

    private static float GlowWorldPerPixel()
    {
        float halfHeight = _drawCam.orthographic ? _drawCam.orthographicSize : Mathf.Tan(_drawCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        return 2f * halfHeight / Mathf.Max(1, _drawCam.pixelHeight);
    }

    private static float PixelSizeAtDepth(float wpp, float depth) => _drawCam.orthographic ? wpp : wpp * depth;

    private static int GlowShellsFor(Vector3 a, float ra, Vector3 b, float rb, float gw)
    {
        if (_pvActive || _drawCam == null) return Looks.GlowShells;
        Transform ct = _drawCam.transform;
        Vector3 forward = ct.forward, eye = ct.position;
        float da = Vector3.Dot(a - eye, forward), db = Vector3.Dot(b - eye, forward);
        if (da <= _drawCam.nearClipPlane + ra * gw || db <= _drawCam.nearClipPlane + rb * gw) return Looks.GlowShells;
        // Along a straight cone the ratio of radius to camera depth is monotonic. Either end can be the larger one on screen.
        float wpp = GlowWorldPerPixel();
        float px = gw * Mathf.Max(ra / PixelSizeAtDepth(wpp, da), rb / PixelSizeAtDepth(wpp, db));
        return Mathf.Clamp(Mathf.CeilToInt(px / 4f), 3, Looks.GlowShells);
    }

    /// <summary>
    /// A solid cut cone from a (radius ra) to b (radius rb), both ends capped; fainter towards b. cutEnd 1 / 2 (a / b) with a normal:
    /// that end is cut obliquely - every line of the cone is stopped at the plane through the end's centre with that normal, so the
    /// cap is the plane's section of the cone (an ellipse unless the cone runs along the normal). A cone that runs (nearly) parallel
    /// to the plane, or whose cut would fall past its far end, is left square.
    /// roundCap ([Display] RoundedConeEnds; user 2026-11-02: "round off, for everything, even the tracking cone"; the game's map draws
    /// a seeker's sector with a rounded end): the end that is not the seeker's cut end - b, or a when b is the cut one (a radar-bounce /
    /// receive cone runs from the target to the missile, user: "could see tracking beam rounded, not radar bounce") - is a dome: wide
    /// cones range-true (every rim point the cone's length out along its own line, the dome's middle on the end); narrow cones, where
    /// that bulge is under half the end's radius (invisible: "I don't see rounded end at all"), a rounded nose of half the end's radius.
    /// </summary>
    private static void Frustum(Vector3 a, float ra, Vector3 b, float rb, Color col, float alpha, Vector3 cutNormal = default, int cutEnd = 0,
                                bool roundCap = true, bool coarse = false)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f) return;
        Vector3 axis = d / len;
        Vector2[] shape = _outline != null && _outlineFrame == Time.frameCount ? _outline : null;
        bool soft = !_shell && !Views.Map && !Plugin.HybridView.Value && (_ofSeeker ? M.ConeGlow.Value && Plugin.SoftBeams.Value : LookSettings.SoftBeams.Now) && (_drawCam != null || _pvActive);   // (no glow on a map: user 2026-12-22)
        if (!_shell)
        {
            float width = soft && LookSettings.BeamGlowStrength.Now > 0f ? Mathf.Max(1f, LookSettings.BeamGlowWidth.Now) : 1f;
            float pad = 1.6f * Mathf.Max(ra, rb) * width;
            // Oblique rims can extrapolate behind the cone. The cut test allows a line-normal dot as low as 0.05,
            // so a rim can move by up to twenty times its distance from the cut plane.
            if (cutEnd != 0 && cutNormal.sqrMagnitude > 1e-8f)
            {
                float along = Vector3.Dot(axis, cutNormal.normalized);
                float across = Mathf.Sqrt(Mathf.Max(0f, 1f - along * along));
                pad += 20f * (cutEnd == 1 ? ra : rb) * width * across;
            }
            if (shape != null)
            {
                float reach = 1f;
                foreach (Vector2 point in shape) reach = Mathf.Max(reach, point.magnitude);
                pad *= reach;
            }
            if (OffScreen(a, b, pad)) { ClearOutline(); return; }
            ConeCount++;
            DrawLog.Shape("cone", a, b, Mathf.Max(ra, rb));
        }
        if (soft) GlowHalo(a, ra, b, rb, col, alpha, cutNormal, cutEnd, roundCap);
        Vector3 u = Vector3.Cross(axis, Vector3.up);
        if (u.sqrMagnitude < 1e-4f) u = Vector3.right;
        u.Normalize();
        Vector3 v = Vector3.Cross(axis, u);
        Color near = Alpha(col, alpha), far = Alpha(col, alpha * 0.55f);
        _outline = null;
        int stride = coarse ? 2 : 1;
        int steps = FrustumSteps / stride;
        for (int i = 0; i <= steps; i++)
        {
            Vector2 p = shape != null ? shape[i] : _unitRing[i * stride];
            Vector3 ring = u * p.x + v * p.y;
            _ringDirs[i] = ring;
            _ringA[i] = a + ring * ra;
            _ringB[i] = b + ring * rb;
        }
        if (!LookSettings.RoundedConeEnds.Now || shape != null) roundCap = false;
        bool roundA = roundCap && cutEnd == 2, roundB = roundCap && cutEnd != 2;
        // the rounded end's frame: from the other end towards it
        Vector3 rFromP = roundA ? b : a, rEndP = roundA ? a : b, rAxis = roundA ? -axis : axis;
        float rFromR = roundA ? rb : ra, rEndR = roundA ? ra : rb;
        float halfA = Mathf.Atan2(rEndR - rFromR, len);
        bool nose = len * (1f - Mathf.Cos(halfA)) < 0.5f * Mathf.Abs(rEndR);
        Vector3[] rRing = roundA ? _ringA : _ringB;
        if ((roundA || roundB) && !nose)
            for (int i = 0; i <= steps; i++)
                rRing[i] = CapPoint(rFromP, rAxis, _ringDirs[i], rFromR, len, halfA, false, rEndP, rEndR, 1f);
        Vector3 ca = a, cb = b;
        if (cutEnd != 0 && cutNormal.sqrMagnitude > 1e-8f)
        {
            cutNormal.Normalize();
            Vector3[] cut = cutEnd == 1 ? _ringA : _ringB, other = cutEnd == 1 ? _ringB : _ringA;
            Vector3 centre = cutEnd == 1 ? a : b;
            bool ok = true;
            for (int i = 0; i < steps && ok; i++)
            {
                Vector3 dir = other[i] - cut[i];
                float along = Vector3.Dot(dir, cutNormal);
                ok = along > 0.05f * dir.magnitude && Vector3.Dot(centre - cut[i], cutNormal) / along < 0.9f;
            }
            if (ok)
            {
                Vector3 sum = Vector3.zero;
                for (int i = 0; i <= steps; i++)
                {
                    Vector3 dir = other[i] - cut[i];
                    cut[i] += dir * (Vector3.Dot(centre - cut[i], cutNormal) / Vector3.Dot(dir, cutNormal));
                    if (i < steps) sum += cut[i];
                }
                if (cutEnd == 1) ca = sum / steps; else cb = sum / steps;
            }
        }
        _seaKeep = _forceSea ? 1 : _wholeShape ? 0 : SeaSide(col);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 pa = _ringA[i - 1], na = _ringA[i], pb = _ringB[i - 1], nb = _ringB[i];
            SeaTri(pa, near, pb, far, nb, far);              // side
            if (ra > 1e-5f) SeaTri(pa, near, nb, far, na, near);
            if (roundA) Dome(rFromP, rAxis, rFromR, len, halfA, nose, rEndP, rEndR, i, coarse ? 3 : RoundCapLevels, pa, na, near);
            else if (ra > 1e-5f) SeaTri(ca, near, pa, near, na, near);        // near cap
            if (roundB) Dome(rFromP, rAxis, rFromR, len, halfA, nose, rEndP, rEndR, i, coarse ? 3 : RoundCapLevels, pb, nb, far);
            else SeaTri(cb, far, pb, far, nb, far);          // far cap, so it reads as a solid
        }
        FinishCuts();
        _seaKeep = 0;
    }

    /// <summary>One wedge (ring steps i - 1 .. i) of a rounded end: rings from the rim (p0 / n0) in to the axis.</summary>
    private static void Dome(Vector3 from, Vector3 axis, float rFrom, float len, float halfA, bool nose, Vector3 end,
                             float rEnd, int i, int levels, Vector3 rimP, Vector3 rimN, Color c)
    {
        for (int k = 0; k < levels; k++)
        {
            float s0 = 1f - k / (float)levels, s1 = 1f - (k + 1) / (float)levels;
            Vector3 p0 = k == 0 ? rimP : CapPoint(from, axis, _ringDirs[i - 1], rFrom, len, halfA, nose, end, rEnd, s0);
            Vector3 n0 = k == 0 ? rimN : CapPoint(from, axis, _ringDirs[i], rFrom, len, halfA, nose, end, rEnd, s0);
            Vector3 p1 = CapPoint(from, axis, _ringDirs[i - 1], rFrom, len, halfA, nose, end, rEnd, s1);
            Vector3 n1 = CapPoint(from, axis, _ringDirs[i], rFrom, len, halfA, nose, end, rEnd, s1);
            SeaTri(p0, c, n0, c, n1, c);
            if (k < levels - 1) SeaTri(p0, c, n1, c, p1, c);
        }
    }

    // ---- decoy torpedoes -----------------------------------------------------------------------------------------

    /// <summary>A mobile submarine simulator (MOSS, MG-44, MG-74 ...): a torpedo of ammunition subtype MOSS.</summary>
    internal static bool IsDecoyTorpedo(ObjectBase o)
    {
        return o is Torpedo t && t._ap != null && t._ap._subType == Ammunition.Type.MOSS;
    }

    // ---- cavitation ------------------------------------------------------------------------------------------------

    private static readonly Dictionary<ObjectBase, (List<Transform> props, int frame)> _props = new Dictionary<ObjectBase, (List<Transform>, int)>();

    /// <summary>The propellers of a ship or submarine: the mounts of its propulsion systems (the game spins them); else the stern.</summary>
    private static List<Transform> PropsOf(ObjectBase obj)
    {
        if (_props.TryGetValue(obj, out var cached) && Time.frameCount - cached.frame < 600) return cached.props;
        var list = cached.props ?? new List<Transform>();
        list.Clear();
        var obp = obj._obp;
        if (obp != null)
        {
            void Scan(List<BaseSystem> systems)
            {
                if (systems == null) return;
                foreach (BaseSystem sys in systems)
                    if ((sys is VesselPropulsionSystem || sys is SubmarinePropulsionSystem) && sys._mountObject != null)
                        list.Add(sys._mountObject.transform);
            }
            Scan(obp._systems);
            Scan(obp._miscSystems);
        }
        if (_props.Count > 300) _props.Clear();
        _props[obj] = (list, Time.frameCount);
        return list;
    }

    private const float CavitationRangeUnits = 10f * 1852f / 67.200066f;   // only within 10 nm of the selected / spectated unit

    /// <summary>
    /// Cavitating ships and submarines (as their label says, so only what your side hears in fair mode), while the unit you have
    /// selected or spectate is a surface ship or a submarine: that unit and those within 10 nm of it. The game's own cavitation effect
    /// as the game draws it (its particles, texture and colours; GameParticlesAnyMedium - its own shader only works under water),
    /// above and below the water (to-do 101, user 2026-12-21: "render as is ingame", "both above and below water", only "when
    /// selecting surface or sub"). The game shows it only through its particle camera near / under the water; while that camera is on
    /// it shows it itself, and Sensor View draws nothing more.
    /// A unit without the game's effect (or whose effect cannot be drawn) keeps the fizzing plume imitation.
    /// </summary>
    private static void DrawCavitation(Camera cam, List<Contact> contacts, float wppScale)
    {
        if (!Features.Ours(Feature.Cavitation)) return;
        ObjectBase spec = Runner.Spectated;
        ObjectBase sel = Singleton<ObjectsManager>.InstanceExists() ? Singleton<ObjectsManager>.Instance.getActiveObject() : null;
        if (!ShipOrSub(spec)) spec = null;
        if (!ShipOrSub(sel)) sel = null;
        if (spec == null && sel == null) return;   // (also with CavitationForAll: it only lifts the 10 nm limit)
        bool full = Plugin.AllCavitation.Value;   // (was Full mode) every cavitating unit, at any range (fair mode: those your side hears)
        // the game's own particle camera (layer 18, on while the camera is near or under the water) shows it already: not twice
        // (that camera is on just above the water too, but its bubbles have a shader that shows them only from below: user 2026-12-23, "cavitation not rendering above water")
        bool gameShows = cam.transform.position.y < 0f && GameParticleCameraOn();
        _cavFallback.Clear();
        // the game's effect first: its own material's pass (outside any GL.Begin)
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (!c.Cavitating || c.Obj == null) continue;
            if (Runner.HiddenUnit(c.Obj)) continue;   // a unit the game hides in 3D: its propellers are not seen (the label still says Cavitating)
            if (!full && !(c.Obj == spec || c.Obj == sel || Near(c.Pos, spec) || Near(c.Pos, sel))) continue;
            ParticleSystem ps = GameCavitation(c.Obj);
            if (ps == null) { _cavFallback.Add(i); continue; }
            if (gameShows) continue;
            Vector3 shift = c.Pos - c.Obj.transform.position;
            bool drawn = true;
            try
            {
                ParticleSystem[] systems = SystemsUnder(ps, ps.gameObject);
                // no camera of the game sees them above water: keep them simulating, every frame (view off / on gives them their culling back)
                if (systems != null) foreach (ParticleSystem s in systems) Runner.KeepSimulating(s);
                if (systems == null || systems.Length == 0) drawn = false;
                else foreach (ParticleSystem s in systems)
                        if (s != null && s.particleCount > 0 && !GameParticlesAnyMedium(s, cam, shift)) drawn = false;
            }
            catch (System.Exception e) { Plugin.LogOnce("cavitation-game", e); drawn = false; }
            if (!drawn) _cavFallback.Add(-1 - i);   // the game's particles, drawn as bubbles
        }
        if (_cavFallback.Count == 0) return;
        Runner.LinePass();   // GameParticles set the particle material's pass
        bool begun = false;
        Vector3 right = cam.transform.right, up = cam.transform.up, fwd = cam.transform.forward;
        // (try / finally, 2026-11-10: an error in a plume used to leave GL.Begin open for everything drawn after it)
        try
        {
            foreach (int code in _cavFallback)
            {
                Contact c = contacts[code >= 0 ? code : -1 - code];
                if (!begun) { GL.Begin(GL.LINES); begun = true; }
                Vector3 shift = c.Pos - c.Obj.transform.position;
                if (code < 0) { GameBubbles(GameCavitation(c.Obj), shift, cam, right, up, fwd, wppScale); continue; }
                List<Transform> props;
                try { props = PropsOf(c.Obj); }
                catch (System.Exception e) { Plugin.LogOnce("props", e); continue; }
                int seed = c.Obj.GetInstanceID();
                if (props.Count == 0) Plume(Models.SternOf(c.Obj) + shift, DefaultPropRadius, c.Obj, seed, cam, right, up, fwd, wppScale);
                for (int k = 0; k < props.Count; k++)
                    if (props[k] != null) Plume(props[k].position + shift, PropRadius(props[k], c.Obj), c.Obj, seed + k * 7919, cam, right, up, fwd, wppScale);
            }
        }
        finally { if (begun) GL.End(); }
    }

    /// <summary>Contacts whose cavitation is drawn by Sensor View's own look this frame: index = the plume, -1 - index = the game's
    /// particles as bubbles (its material could not be drawn).</summary>
    private static readonly List<int> _cavFallback = new List<int>();

    private static readonly HarmonyLib.AccessTools.FieldRef<CameraManager, Camera> _particleCamRef = Reflect.Field<CameraManager, Camera>("_particleCamera");

    /// <summary>The game's particle camera (CameraManager._particleCamera: the underwater layer 18) is rendering.</summary>
    internal static bool GameParticleCameraOn() => GameParticleCamera() != null;

    /// <summary>That camera while it is on, else null.</summary>
    internal static Camera GameParticleCamera()
    {
        if (_particleCamRef == null || !Singleton<CameraManager>.InstanceExists()) return null;
        try { Camera pc = _particleCamRef(Singleton<CameraManager>.Instance); return pc != null && pc.enabled ? pc : null; }
        catch (System.Exception e) { Plugin.LogOnce("particle-camera", e); return null; }
    }

    private static bool ShipOrSub(ObjectBase o) =>
        o != null && (o._type == ObjectBase.ObjectType.Vessel || o._type == ObjectBase.ObjectType.Submarine);

    // ---- shock cones (to-do 111) ------------------------------------------------------------------------------------

    private static readonly Dictionary<ParticleSystem, ParticleSystem[]> _coneSystems = new Dictionary<ParticleSystem, ParticleSystem[]>();
    private static Material _coneMat;
    private static ParticleSystem.Particle[] _coneParts = new ParticleSystem.Particle[128];

    /// <summary>
    /// The game's vapour cone (AircraftParameters._shockCone, [Particles] ShockCone, played by Aircraft between Mach 0.99 and 1.01;
    /// its children: extras, MiG-25 wing vortices) on each drawn aircraft: the live particles, mesh particles as their own mesh,
    /// others as soft discs, in their own colour. Not in the hybrid view (the game shows its own there). Fair mode: moved with the track.
    /// </summary>
    private static void DrawShockCones(Camera cam, List<Contact> contacts)
    {
        if (!Plugin.ShowShockCones.Value || Plugin.HybridView.Value) return;
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (!(c.Obj is Aircraft ac) || c.Dead || Runner.HiddenUnit(c.Obj)) continue;
            ParticleSystem root;
            try { root = ac.Ap?._shockCone; } catch { continue; }
            if (root == null) continue;
            // keep it simulating although no camera sees it (the sensor view's camera draws nothing of the scene)
            if (!_coneSystems.TryGetValue(root, out ParticleSystem[] systems))
            {
                systems = root.GetComponentsInChildren<ParticleSystem>(true);
                if (_coneSystems.Count > 300) _coneSystems.Clear();
                _coneSystems[root] = systems;
            }
            // every frame, not only when first cached: view off hands the systems their own culling back (Runner.Restore) while the cache
            // stays, so after view on they would stay culled - frozen / empty (to-do 124 C3); returns at once when already set
            foreach (ParticleSystem s in systems) Runner.KeepSimulating(s);
            Vector3 shift = c.Pos - c.Obj.transform.position;
            try
            {
                foreach (ParticleSystem s in systems)
                    if (s != null && s.particleCount > 0 && !(GameLook && GameParticles(s, cam, shift, c.Color))) ConeSystem(s, shift, cam);
            }
            catch (System.Exception e) { Plugin.LogOnce("shock-cone", e); }
        }
    }

    private static void ConeSystem(ParticleSystem ps, Vector3 shift, Camera cam)
    {
        if (_coneMat == null)
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return;
            _coneMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _coneMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _coneMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _coneMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            _coneMat.SetInt("_ZWrite", 0);
            _coneMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
        }
        int count = ps.particleCount;
        if (_coneParts.Length < count) _coneParts = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(count)];
        int n = ps.GetParticles(_coneParts);
        ParticleSystem.MainModule main = ps.main;
        Transform space = main.simulationSpace == ParticleSystemSimulationSpace.Local ? ps.transform
                        : main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
        var rend = ps.GetComponent<ParticleSystemRenderer>();
        Mesh mesh = rend != null && rend.renderMode == ParticleSystemRenderMode.Mesh ? rend.mesh : null;
        bool localAlign = rend != null && rend.alignment == ParticleSystemRenderSpace.Local;
        Vector3 right = cam.transform.right, up = cam.transform.up;
        for (int i = 0; i < n; i++)
        {
            ParticleSystem.Particle p = _coneParts[i];
            Color col = p.GetCurrentColor(ps);
            float a = Mathf.Clamp01(col.a * 1.5f);
            if (a < 0.01f) continue;
            col = Color.Lerp(col, Color.white, 0.3f);
            col.a = a;
            Vector3 pos = (space != null ? space.TransformPoint(p.position) : p.position) + shift;
            _coneMat.color = mesh != null ? col : Color.white;   // discs carry their colour per vertex
            _coneMat.SetPass(0);
            if (mesh != null)
            {
                Quaternion rot = Quaternion.Euler(p.rotation3D);
                if (localAlign) rot = ps.transform.rotation * rot;
                Vector3 size = p.GetCurrentSize3D(ps);
                for (int s = 0; s < Mathf.Max(1, mesh.subMeshCount); s++) Graphics.DrawMeshNow(mesh, Matrix4x4.TRS(pos, rot, size), s);
            }
            else
            {
                float r = p.GetCurrentSize(ps) * 0.5f;
                GL.Begin(GL.TRIANGLES);
                const int steps = 12;
                Color edge = col;
                edge.a = 0f;
                for (int k = 0; k < steps; k++)
                {
                    float t0 = k * Mathf.PI * 2f / steps, t1 = (k + 1) * Mathf.PI * 2f / steps;
                    GL.Color(col); GL.Vertex(pos);
                    GL.Color(edge); GL.Vertex(pos + (right * Mathf.Cos(t0) + up * Mathf.Sin(t0)) * r);
                    GL.Color(edge); GL.Vertex(pos + (right * Mathf.Cos(t1) + up * Mathf.Sin(t1)) * r);
                }
                GL.End();
            }
        }
    }

    /// <summary>The unit's cavitation ParticleSystem (VesselParameters / SubmarineParameters._cavitation, [Particles] Cavitation), or null.</summary>
    private static ParticleSystem GameCavitation(ObjectBase obj)
    {
        switch (obj._obp)
        {
            case VesselParameters vp: return vp._cavitation;
            case SubmarineParameters sp: return sp._cavitation;
            default: return null;
        }
    }

    private static ParticleSystem.Particle[] _bubbles = new ParticleSystem.Particle[256];

    /// <summary>
    /// The game's cavitation particles as they are now: each one a small circle facing the camera, its own size and colour (made a
    /// little brighter to read on the dark view). Fair mode: moved by 'shift' to where your side holds the unit. Inside GL.LINES.
    /// </summary>
    private static void GameBubbles(ParticleSystem ps, Vector3 shift, Camera cam, Vector3 right, Vector3 up, Vector3 fwd, float wppScale)
    {
        // no camera sees the underwater layer from above, and Unity may pause a system nobody sees: keep it simulating
        Runner.KeepSimulating(ps);
        ParticleSystem.MainModule main = ps.main;
        int count = ps.particleCount;
        if (count == 0) return;
        if (_bubbles.Length < count) _bubbles = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(count)];
        int n = ps.GetParticles(_bubbles);
        Transform space = main.simulationSpace == ParticleSystemSimulationSpace.Local ? ps.transform
                        : main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
        Vector3 camPos = cam.transform.position;
        Color tint = Color.Lerp(Style.Alert, Color.white, 0.45f);
        for (int i = 0; i < n; i++)
        {
            ParticleSystem.Particle q = _bubbles[i];
            Vector3 pos = (space != null ? space.TransformPoint(q.position) : q.position) + shift;
            float depth = Vector3.Dot(pos - camPos, fwd);
            if (depth <= 0.001f) continue;
            Color col = q.GetCurrentColor(ps);
            float a = Mathf.Clamp01(col.a * 1.6f);
            if (a < 0.02f) continue;
            col = Color.Lerp(col, tint, 0.35f);
            col.a = a;
            float px = wppScale * depth;
            float r = Mathf.Max(q.GetCurrentSize(ps) * 0.5f, 1f * px);
            if (r > 400f * px) continue;
            Vector3 prev = pos + right * r;
            int steps = r < 3f * px ? 4 : 10;
            for (int k = 1; k <= steps; k++)
            {
                float t = k * Mathf.PI * 2f / steps;
                Vector3 next = pos + (right * Mathf.Cos(t) + up * Mathf.Sin(t)) * r;
                GL.Color(col); GL.Vertex(prev);
                GL.Color(col); GL.Vertex(next);
                prev = next;
            }
        }
    }

    private static bool Near(Vector3 p, ObjectBase o)
    {
        if (o == null) return false;
        Vector3 d = p - o.transform.position;
        d.y = 0f;
        return d.sqrMagnitude <= CavitationRangeUnits * CavitationRangeUnits;
    }

    private static float Hash01(int n)
    {
        unchecked
        {
            uint x = (uint)n * 2654435761u;
            x ^= x >> 15;
            x *= 2246822519u;
            x ^= x >> 13;
            return (x & 0xFFFFFF) / 16777216f;
        }
    }

    private const float DefaultPropRadius = 2.5f / 67.200066f;   // a 5 m propeller, when the model has none of its own
    private static readonly Dictionary<Transform, (float radius, int frame)> _propRadius = new Dictionary<Transform, (float, int)>();

    /// <summary>Half the size of the propeller model (its blades) under the propulsion mount, re-measured every ten seconds or so.</summary>
    private static float PropRadius(Transform prop, ObjectBase owner)
    {
        if (_propRadius.TryGetValue(prop, out var cached) && Time.frameCount - cached.frame < 600) return cached.radius;
        float r = 0f;
        try { r = RendererRadius(prop, owner); }
        catch (System.Exception e) { Plugin.LogOnce("prop-size", e); }
        // nothing drawn under the mount, or a mount that holds far more than a propeller: a 5 m propeller
        if (r <= 0f || r > 6f / 67.200066f) r = DefaultPropRadius;
        if (_propRadius.Count > 500) _propRadius.Clear();
        _propRadius[prop] = (r, Time.frameCount);
        return r;
    }

    /// <summary>
    /// One propeller's plume, as wide as the propeller: a dozen bubbles born across the propeller disc, carried straight aft for a few
    /// propeller diameters and rising a little, growing and fading out. Each bubble loops on its own phase. Real size only.
    /// </summary>
    private static void Plume(Vector3 at, float propRadius, ObjectBase unit, int seed, Camera cam, Vector3 right, Vector3 up, Vector3 fwd, float wppScale)
    {
        DrawPropellerPlume(at, propRadius, unit.transform.forward, seed, cam.transform.position, right, up, fwd, wppScale);
    }

    private static void DrawPropellerPlume(Vector3 at, float propRadius, Vector3 heading, int seed,
                                          Vector3 camPos, Vector3 right, Vector3 up, Vector3 fwd, float wppScale)
    {
        float depth = Vector3.Dot(at - camPos, fwd);
        if (depth <= 0.001f) return;
        float px = wppScale * depth;   // world units per pixel here
        if (propRadius < 1.5f * px) return;   // too small to see at this distance
        Vector3 aft = -heading;
        if (aft.sqrMagnitude < 1e-6f) aft = Vector3.back;
        aft.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, aft);
        if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
        side.Normalize();
        Vector3 lift = Vector3.Cross(aft, side).normalized;
        if (lift.y < 0f) lift = -lift;
        Looks.CavitationPlume(Gl, at, propRadius, aft, side, lift, seed, right, up, Color.Lerp(Style.Alert, Color.white, 0.45f), Time.unscaledTime);
    }

    internal static void ForgetUnits()
    {
        _ownModel.Clear();
        _props.Clear();
        _sensorRadius.Clear();
        _roleCache.Clear();
        _twin.Clear();
        _propRadius.Clear();
    }
}
