using System;
using System.Collections.Generic;
using SeaPower;
using SeaPower.LiveMap;
using SeapowerUI;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// What the map itself draws over Sensor View's picture, each only where the game's own lines - flat on the sea - do not say it already: the error ellipses at a contact's height, what is
/// not known about that height, your own units' height above or below the sea, your course and the attack being aimed (Orders) at theirs; brackets round the unit under the
/// mouse. (Those on the selected unit are Sensor View's.)
///
/// The rule for heights (user 2026-12-22: the flat map gives where a contact may be, x and z, never y - and this one can be tilted): the 3D
/// map never knows more than the flat one. In the fair modes (SensorViewCameraView.FlatContacts) another side's contact stands at the height
/// the flat map prints for it, which is there once a sensor of yours has measured it: a line to the sea, its ellipse with a second one at that
/// height. Not measured, it lies on the sea and the height is drawn as unknown - the ellipse goes up as a column, a fixed contact as a single
/// line, fading out at a height that is the same for every aircraft; for a submarine down, the same depth for every one. Straight from
/// above all of it is the ellipse: the flat map's picture.
/// </summary>
internal static class Marks
{
    private const float Foot = 0.3048f / Game.MetresPerUnit;
    private const float Ceiling = 50000f * Foot, Floor = -1500f * Foot;   // (every contact's: nothing to read from it)
    private const int Round = 72;
    /// <summary>A seeker's area this far off the sea (pixels) is drawn at its height instead of on the sea.</summary>
    internal const float AreaOff = 3f;

    private static Color _ellipse, _own, _course;

    private static float _range, _perDegree;        // from bottom to top; world units in a degree of latitude, as the map lies here
    private static Vector3 _thick;                  // a pixel across and up the picture: lines that matter are drawn twice

    internal static void Draw(Picture pic, Camera cam)
    {
        MapPalette pal = Game.Map?.DisplayMap?.PaletteOrDay;
        if (pal == null) return;
        _ellipse = Of(pal.ColorOf(MapColor.Ellipse));
        _own = Light(Of(pal.ColorOf(MapColor.Friendly)));
        _course = Light(Of(pal.ColorOf(MapColor.WaypointsLine)));
        bool fair = !SensorViewApi.Info.ShowAllUnits, tilted = pic.Tilt < 87f;
        SensorViewCameraView view = pic.View;
        _range = pic.Range;
        Game.Lie(pic.Centre, out float unitsPerMetre, out _);
        _perDegree = unitsPerMetre * 111319.49f;
        _thick = (cam.transform.right + cam.transform.up) * (_range / Mathf.Max(1, pic.Height) * 0.7f);
        _px = _range / Mathf.Max(1, pic.Height);
        _at.Clear();
        if (fair && tilted) for (int i = 0; i < view.Count; i++) _at[view.ObjectAt(i)] = view.PlaceAt(i);
        GL.Begin(GL.LINES);
        try
        {
            bool signs = (view.Layers & SensorViewLayers.Symbols) != 0;
            if (tilted && signs)
            {
                // the game's map draws an ellipse for every track that has one, on the sea; here it goes up to the contact. Its numbers are read as they are now, so it grows as there
                if (fair && Game.Map.MapKnownUnits != null && Chart.LayerOn("CONTACT_ELLIPSE"))
                    foreach (MapUnitViewModel m in Game.Map.MapKnownUnits.AllUnits)
                    {
                        ObjectBase o = m?.Unit?.BaseObject;
                        ErrorEllipseViewModel e = o != null && o._taskforce != Globals._playerTaskforce ? m.Unit.ErrorEllipse : null;
                        if (e == null) continue;
                        bool known = SensorViewCameraView.KnownHeight(o, out float h);
                        if (known && _at.TryGetValue(o, out Vector3 drawn)) h = drawn.y;
                        Ellipse(e, Ahead(o, e), known ? h : HeightOf(o), known);
                    }
                for (int i = 0; i < view.Count; i++)
                {
                    ObjectBase o = view.ObjectAt(i);
                    Vector3 at = view.PlaceAt(i);
                    bool own = o._taskforce == Globals._playerTaskforce;
                    if (own || !fair || Mathf.Abs(at.y) > 0.001f) Stem(at, own ? _own : _ellipse);
                    else if (HeightOf(o) != 0f && !(Entry(o)?.ErrorEllipse != null)) Line(at, at + Vector3.up * HeightOf(o), Fade(_ellipse, 0.45f), Fade(_ellipse, 0f));
                }
            }
            if ((view.Layers & SensorViewLayers.GuidanceLines) != 0) Targets(view, pal, fair);
            ObjectBase sel = Game.Selected;
            pic.RouteRaised = false;
            if (signs && Rows.Webs.Value && Chart.LayerOn("FORMATION_ELEMENTS")) Webs(view, Light(Of(pal.ColorOf(MapColor.FormationMembershipLine))));
            // (the unit the game shows below stays when nothing is selected on the map any more: then its course goes, as the game's does, user 2026-12-23)
            if (sel != null && sel._taskforce == Globals._playerTaskforce && Chart.Of(sel)?.Selected == true && view.PlaceOf(sel, out Vector3 s)) Way(pic, cam, sel, s, tilted);
            if (signs && pic.Hover != null && pic.Hover != sel && view.PlaceOf(pic.Hover, out Vector3 under)) Brackets(cam, under, view.SymbolPixels * 1.125f * _px);
            try { Aimed(pic, cam, pal, tilted); }
            catch (Exception e) { Mod.LogOnce("attack-preview", e); }
        }
        finally { GL.End(); }
        try { Warnings(pic, cam, pal); }
        catch (Exception e) { Mod.LogOnce("warnings", e); }
        if (Rows.Pivot.Value && (pic.Moved > 0f || pic.Under)) Pivot(pic, cam);
    }

    /// <summary>From each missile, torpedo and guided bomb to what it goes for, as the game's map draws it (WeaponContactViewModel; user 2026-12-23: "there is no green line"): yours, and one of
    /// theirs when the game would show its line - its seeker pings or radiates and is on a unit that can tell. To where the target stands in this picture.</summary>
    private static readonly HashSet<WeaponBase> _aimed = new HashSet<WeaponBase>();   // weapons that have had a target

    private static void Targets(SensorViewCameraView view, MapPalette pal, bool fair)
    {
        Color ours = Light(Of(pal.ColorOf(MapColor.WeaponVectorAllied))), theirs = Light(Of(pal.ColorOf(MapColor.WeaponVectorEnemy)));
        ObjectBase sel = Game.Selected, followed = SensorViewApi.SafeFocus;
        for (int i = 0; i < view.Count; i++)
        {
            if (!(view.ObjectAt(i) is WeaponBase w) || w._ap == null || w._seeker == null) continue;
            var kind = w._seeker._guidanceType;
            if (!(w._ap._type == Ammunition.Type.Missile || w._ap._type == Ammunition.Type.Torpedo || w._ap._type == Ammunition.Type.Bomb && kind != AmmunitionParameters.GuidanceType.None)) continue;
            if (w is Missile m && m.GroupWingman.Value) continue;   // (it flies with its leader)
            bool own = w._taskforce == Globals._playerTaskforce;
            if (!own && fair && !((kind == AmmunitionParameters.GuidanceType.ActiveRadarHoming || kind == AmmunitionParameters.GuidanceType.ActiveSonarHoming || kind == AmmunitionParameters.GuidanceType.ActivePassiveSonarHoming) && w.TargetedAtUnitWhichCanReportDetection())) continue;
            ObjectBase target = w.CurrentStrongestTargetEcho != null ? w.CurrentStrongestTargetEcho._objectBase : w.CurrentIntendedTargetObject;
            Vector3 from = view.PlaceAt(i), to = default;
            if (target != null) { if (_aimed.Count > 1000) _aimed.Clear(); _aimed.Add(w); }
            if (target == null || !view.PlaceOf(target, out to))
            {
                // (its target is gone, or nobody of yours holds it any more: no line to where it was, user 2026-12-23. One fired at a place keeps its line to there)
                if (_aimed.Contains(w)) continue;
                GeoPosition g = w.GetMapTargetPosition(Globals._playerTaskforce);
                if (g._latitude == 0.0 && g._longitude == 0.0) continue;
                to = Game.ToWorld(g);
                if (Flat(from, to) < 0.05f) continue;      // (it has none: the game gives the weapon's own place)
            }
            Color c = Fade(own ? ours : theirs, w == sel || w == followed ? 0.95f : 0.5f);
            if (w == sel || w == followed) Thick(from, to, c, c); else Line(from, to, c, c);
        }
    }

    /// <summary>From each unit of a formation to its leader, yours and your allies' (user 2026-12-23: "fleet webbing to indicate which group they are in"). The game's map ties its
    /// labels together so; those are left out here, and the lines went with them.</summary>
    private static void Webs(SensorViewCameraView view, Color c)
    {
        c.a = 0.4f;
        for (int i = 0; i < view.Count; i++)
        {
            ObjectBase o = view.ObjectAt(i);
            if (o == null || o.IsFormationLeader || Chart.FormationOf(o) == null) continue;
            ObjectBase leader = o.Formation.LeaderStation?.UnitObject;
            if (leader != null && leader != o && view.PlaceOf(leader, out Vector3 at)) Line(view.PlaceAt(i), at, c, c);
        }
    }

    /// <summary>Round what the mouse is on, as on the game's map: what a click would take.</summary>
    private static void Brackets(Camera cam, Vector3 at, float half)
    {
        Vector3 x = cam.transform.right * half, y = cam.transform.up * half;
        var c = new Color(1f, 1f, 1f, 0.75f);
        const float arm = 2f / 3f;
        for (int i = 0; i < 4; i++)
        {
            Vector3 sx = i < 2 ? x : -x, sy = i % 2 == 0 ? y : -y, corner = at + sx + sy;
            Thick(corner, corner - sx * arm, c, c);
            Thick(corner, corner - sy * arm, c, c);
        }
    }

    /// <summary>The point the map turns and tilts about (user 2026-12-22: "a center dot indicating the pivot"): in the middle of the picture, on the sea or
    /// as high or deep as it was taken (then with a line to the sea and its height); only while the map is moved ("make the center dot only appear when moving").</summary>
    private static void Pivot(Picture pic, Camera cam)
    {
        // (blue, and there all the time, while the view or the dot itself is under the sea: the sign of it, user 2026-12-23)
        float seen = pic.Under ? 1f : pic.Moved;
        Color ink = pic.Under ? new Color(0.2f, 0.62f, 1f, 1f) : Color.white;
        Color Ink(float alpha) => new Color(ink.r, ink.g, ink.b, alpha);
        Vector3 sea = Game.ToWorld(pic.Centre), at = sea + Vector3.up * pic.Lift;
        float px = _range / Mathf.Max(1, pic.Height) * Picture.Scale;
        Vector3 x = cam.transform.right * px, y = cam.transform.up * px;
        if (Mathf.Abs(pic.Lift) > 30f * Foot)
        {
            var l = Ink(0.7f * seen);
            GL.Begin(GL.LINES);
            Thick(at, sea, l, Fade(l, 0.5f));
            Diamond(sea, px * 6f, l);
            GL.End();
            pic.View.Text(pic.Width * 0.5f + 12f * Picture.Scale, pic.Height * 0.5f - 18f * Picture.Scale, (Mathf.Round(pic.Lift / Foot / 100f) * 100f).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " ft", Ink(seen));
        }
        GL.Begin(GL.TRIANGLES);
        Disc(at, x * 4.5f, y * 4.5f, new Color(0f, 0f, 0f, 0.7f * seen));
        Disc(at, x * 3f, y * 3f, Ink(seen));
        GL.End();
        if (!pic.Turning && !pic.Under) return;
        GL.Begin(GL.LINES);
        var c = Ink(0.8f);
        float r = px * 26f;
        Vector3 last = at + Vector3.right * r;
        for (int i = 1; i <= Round; i++)
        {
            float t = i * Mathf.PI * 2f / Round;
            Vector3 p = at + new Vector3(Mathf.Cos(t) * r, 0f, Mathf.Sin(t) * r);
            Thick(last, p, c, c);
            last = p;
        }
        GL.End();
    }

    /// <summary>
    /// Radar warning and jamming of your own units, where the game's map has flat signs (user 2026-12-23: "RWR is still in 2d so it can be invisible when turning sideways"): the same
    /// outlines turned about their bearing, a cone and a horn. Straight from above that is the game's picture, from the side it is as large, along the bearing it is a disc. Level: a
    /// warning receiver gives a bearing, no height.
    /// </summary>
    private static void Warnings(Picture pic, Camera cam, MapPalette pal)
    {
        if (!Chart.LayerOn("UNASSIGNED_INFO")) return;
        Color radar = Of(pal.ColorOf(MapColor.Rwr)), jam = Of(pal.ColorOf(MapColor.Jammed));
        radar.a = jam.a = 0.95f;
        float px = _px * Picture.Scale;
        GL.Begin(GL.TRIANGLES);
        try
        {
            for (int i = 0; i < pic.View.Count; i++)
            {
                ObjectBase o = pic.View.ObjectAt(i);
                if (o == null || !o.IsPlayerObject) continue;
                Vector3 at = pic.View.PlaceAt(i);
                foreach (float yaw in o._jamBearings) Horn(cam, at, yaw, 15f * px, 8f * px, 36f * px, 20f * px, jam);
                foreach (float yaw in o._rwrBearings) Horn(cam, at, yaw, 15f * px, 0f, 55f * px, 8f * px, radar)   /* (the game's is 5: end on that was lost behind the symbol) */;
            }
        }
        finally { GL.End(); }
    }

    /// <summary>A solid round a line from a unit: so wide where it begins, so wide where it ends. Only the faces turned to the camera, so it needs no depth.</summary>
    private static void Horn(Camera cam, Vector3 from, float yaw, float near, float nearWide, float far, float farWide, Color c)
    {
        const int sides = 20;
        Vector3 d = new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad)), right = new Vector3(d.z, 0f, -d.x), eye = -cam.transform.forward;
        Vector3 a = from + d * near, b = from + d * far;
        bool front = Vector3.Dot(d, eye) > 0f;   // (which of its two ends is seen)
        Vector3 Out(int i) { float t = i * Mathf.PI * 2f / sides; return right * Mathf.Cos(t) + Vector3.up * Mathf.Sin(t); }
        for (int i = 0; i < sides; i++)
        {
            Vector3 r0 = Out(i), r1 = Out(i + 1);
            float lit = Vector3.Dot(((r0 + r1).normalized * (far - near) - d * (farWide - nearWide)).normalized, eye);
            if (lit > 0f)
            {
                GL.Color(Shade(c, lit));
                GL.Vertex(a + r0 * nearWide); GL.Vertex(b + r0 * farWide); GL.Vertex(b + r1 * farWide);
                GL.Vertex(a + r0 * nearWide); GL.Vertex(b + r1 * farWide); GL.Vertex(a + r1 * nearWide);
            }
            Vector3 end = front ? b : a;
            float wide = front ? farWide : nearWide;
            GL.Color(Shade(c, Mathf.Abs(Vector3.Dot(d, eye))));
            GL.Vertex(end); GL.Vertex(end + r0 * wide); GL.Vertex(end + r1 * wide);
        }
    }

    private static Color Shade(Color c, float lit) { float k = Mathf.Lerp(0.65f, 1f, lit); return new Color(c.r * k, c.g * k, c.b * k, c.a); }

    private static void Disc(Vector3 at, Vector3 x, Vector3 y, Color c)
    {
        GL.Color(c);
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f, b = (i + 1) * Mathf.PI / 8f;
            GL.Vertex(at); GL.Vertex(at + x * Mathf.Cos(a) + y * Mathf.Sin(a)); GL.Vertex(at + x * Mathf.Cos(b) + y * Mathf.Sin(b));
        }
    }

    private static Vehicle Entry(ObjectBase o) => Globals._playerTaskforce?.PlottingTable?.VehicleForObject(o);

    /// <summary>How far from the sea it could be, by its kind alone: up for what flies, down for what dives, 0 for the rest.</summary>
    private static float HeightOf(ObjectBase o)
    {
        switch (o._type)
        {
            case ObjectBase.ObjectType.Aircraft:
            case ObjectBase.ObjectType.Helicopter:
            case ObjectBase.ObjectType.Missile:
                return Ceiling;
            case ObjectBase.ObjectType.Submarine:
            case ObjectBase.ObjectType.Torpedo:
                return Floor;
            default:
                return 0f;
        }
    }

    private static float _px;                        // a pixel of the picture in world units
    private static readonly Dictionary<ObjectBase, Vector3> _at = new Dictionary<ObjectBase, Vector3>();   // where the contacts are drawn (fair, tilted)

    /// <summary>How far a contact has gone since the game last moved its ellipse: one with a fix is drawn every frame, at its real place (nothing for an
    /// estimate, whose ellipse says where it may be). Without this a second line stood beside every aircraft on the tilted map.</summary>
    private static Vector3 Ahead(ObjectBase o, ErrorEllipseViewModel e)
    {
        if (!_at.TryGetValue(o, out Vector3 at)) return Vector3.zero;
        Vector3 real = o.transform.position, c = Game.ToWorld(e.Center);
        float x = at.x - real.x, z = at.z - real.z;
        return x * x + z * z > 1e-6f ? Vector3.zero : new Vector3(at.x - c.x, 0f, at.z - c.z);
    }

    private static void Ellipse(ErrorEllipseViewModel e, Vector3 ahead, float height, bool known)
    {
        if (height == 0f) return;
        float a = e.SemiMajorAxis * _perDegree, b = e.SemiMinorAxis * _perDegree;
        if (!(a > 0f) || a > 1e5f || known && a < 3f * _px) return;   // (no more than a dot: the contact's own line to the sea is there)
        Vector3 c = Game.ToWorld(e.Center) + ahead;
        float yaw = Utils.TrueHeadingToUnityYaw(e.Heading, e.Center) * Mathf.Deg2Rad;
        Vector3 major = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * a, minor = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw)) * b;
        Vector3 up = Vector3.up * height, last = c + major;
        float rim = known ? 0.6f : 0.10f;
        for (int i = 1; i <= Round; i++)
        {
            float t = i * Mathf.PI * 2f / Round;
            Vector3 p = c + major * Mathf.Cos(t) + minor * Mathf.Sin(t);
            Line(last + up, p + up, Fade(_ellipse, rim), Fade(_ellipse, rim));
            if (known ? i % 9 == 0 : i % 4 == 0) Line(p, p + up, Fade(_ellipse, known ? 0.2f : 0.32f), Fade(_ellipse, known ? 0.2f : 0.02f));
            last = p;
        }
    }

    /// <summary>A known height: a line to the sea with a foot.</summary>
    private static void Stem(Vector3 at, Color c)
    {
        Vector3 foot = Foot0(at);
        if (Mathf.Abs(at.y - foot.y) < 30f * Foot) return;      // (on the ground or the sea: a tank, a site, a ship)
        Line(at, foot, Fade(c, 0.6f), Fade(c, 0.35f));
        float r = _range * 0.004f;
        Line(foot - Vector3.right * r, foot + Vector3.right * r, Fade(c, 0.6f), Fade(c, 0.6f));
        Line(foot - Vector3.forward * r, foot + Vector3.forward * r, Fade(c, 0.6f), Fade(c, 0.6f));
    }

    /// <summary>
    /// The selected unit's course on the tilted map: the way the game has worked out for it, turns and all, lifted to the heights its waypoints send it to, with a line to the sea at each
    /// waypoint. On the sea the game's own map draws it. The game's note beside each waypoint (arrival time, change of height, speed ...) stands where the waypoint is: ours
    /// takes the labels' place.
    /// </summary>
    private static void Way(Picture pic, Camera cam, ObjectBase o, Vector3 from, bool raised)
    {
        List<Orders.Point> points = Orders.Course(o);
        if (points.Count == 0) return;
        float r = _range * 0.006f;
        Color c = _course;
        if (raised && Chart.LayerOn("WAYPOINT_PATH"))
        {
            List<Vector3> way = Orders.Route(o, from, points);
            for (int i = 1; i < way.Count; i++)
                if (Mathf.Abs(way[i].y) > 100f * Foot) { pic.RouteRaised = true; break; }
            // (the game's own line on the sea goes then, all of it is drawn here; user 2026-12-23: "I think the bottom side should not render")
            for (int i = 1; i < way.Count && pic.RouteRaised; i++) Thick(way[i - 1], way[i], c, c);
        }
        foreach (Orders.Point w in points)
        {
            Vector3 p = w.At, foot = Foot0(p);
            if (raised && Mathf.Abs(p.y - foot.y) > 30f * Foot)
            {
                Line(p, foot, Fade(c, 0.7f), Fade(c, 0.35f));
            }
            // (not where the unit is already, on its station in a formation: only the label would suffer)
            Vector3 off = cam.WorldToScreenPoint(p) - cam.WorldToScreenPoint(from);
            if (off.x * off.x + off.y * off.y < 900f * Picture.Scale * Picture.Scale) continue;
            if (!string.IsNullOrEmpty(w.Text) && w.Text != "N/A" && Chart.LayerOn(w.Current ? "WAYPOINT_CURRENT_TEXT" : "WAYPOINT_OTHER_TEXT")) Note(pic, cam, raised ? p : foot, w.Text, c);
        }
    }

    // ---- the attack being aimed ----

    /// <summary>
    /// The way the weapon will take to what the mouse is on, at its height; the seeker's area at the height it comes on. The weapon's ranges, and all of it on the
    /// flat map, are the game's own.
    /// </summary>
    private static void Aimed(Picture pic, Camera cam, MapPalette pal, bool tilted)
    {
        Orders.Attack a = Orders.Aimed(pic);
        if (a == null) return;
        if (a.Way.Count < 2) return;
        Color c = Light(Of(pal.ColorOf(a.Good ? MapColor.WeaponVectorAllied : MapColor.WeaponMaxRange))), area = Light(Of(pal.ColorOf(MapColor.DrawingLine)));
        // one line, the way it flies; tilted also a line down from its end (user 2026-12-22: "clean up"; its shadow on the sea went 2026-12-23, as a course's)
        // up to where the seeker comes on: from there its area says where it goes (user 2026-12-23: "estimated flight travel up to seeker enable then draw the seeker, no more line")
        bool whole = a.SeekerLeg >= a.Way.Count || !a.Shown;
        for (int i = 1; i < (whole ? a.Way.Count : a.SeekerLeg); i++)
            Thick(a.Way[i - 1], a.Way[i], c, c);
        if (!whole && a.SeekerLeg > 0) Thick(a.Way[a.SeekerLeg - 1], a.SeekerAt, c, c);
        if (whole && tilted && Mathf.Abs(a.To.y) > 30f * Foot) Line(a.To, Foot0(a.To), Fade(c, 0.5f), Fade(c, 0.3f));
        float r = _range * 0.006f;
        Vector3 x = cam.transform.right * r, y = cam.transform.up * r;
        Thick(a.To - x - y, a.To + x + y, c, c);
        Thick(a.To - x + y, a.To + x - y, c, c);
        Orders.WayDrawn = true;
        // (an area less than three pixels off the sea would only double the game's lines)
        float off = Mathf.Abs(a.Seeker) * Mathf.Cos(pic.Tilt * Mathf.Deg2Rad) / _range * pic.Height;
        if (tilted && a.Cone && (pic.View.Layers & SensorViewLayers.SeekerCones) != 0 && SensorViewApi.PlannedSeeker(a.Ammo, a.Target, out Color seeker, out float strength, out float ceiling))
        {
            Cone(a, seeker, strength, ceiling);
            Orders.AreaDrawn = true;
        }
        else if (tilted && off > AreaOff)
        {
            Orders.AreaDrawn = true;
            foreach (var (at, degrees) in a.Circles) Ring(at + Vector3.up * a.Seeker, degrees, area);
            foreach (var (line, faint) in a.Area)
            {
                Color l = faint ? area : c;
                for (int i = 1; i < line.Count; i++) Line(Game.ToWorld(line[i - 1]) + Vector3.up * a.Seeker, Game.ToWorld(line[i]) + Vector3.up * a.Seeker, l, l);
            }
        }
    }

    /// <summary>What the seeker sees: a cone as long as its range, cut flat where it meets the sea or the ground, and on top by the ceiling of a shot at ships (rising ahead, as for the one in
    /// flight: Scene.FovShape). Solid, no lines (user). Cut as a body, by planes, each cut filled: looked at ray by ray, rays a hair above and below level ended miles apart, and with
    /// every small move of the aim other bites were gone from a low one (user 2026-12-23: "some random pulsing eating in radar cut"). Called between lines.</summary>
    private static readonly List<(Vector3 at, Color c)> _slice = new List<(Vector3, Color)>();

    private static void Cone(Orders.Attack a, Color c, float strength, float ceilingDeg)
    {
        // (a missile at ships: the slice the one in flight has, Sensor View's own)
        _slice.Clear();
        if (SensorViewApi.SearchSliceOf(_slice, a.Eye, a.Axis, Mathf.Atan(a.HalfWide) * Mathf.Rad2Deg, a.Reach, ceilingDeg, c, c.a * strength))
        {
            GL.End();
            GL.Begin(GL.TRIANGLES);
            foreach (var (at, col) in _slice) { GL.Color(col); GL.Vertex(at); }
            GL.End();
            GL.Begin(GL.LINES);
            return;
        }
        Vector3 right = Vector3.Cross(Vector3.up, a.Axis).normalized, up = Vector3.Cross(a.Axis, right), ahead = new Vector3(a.Axis.x, 0f, a.Axis.z);
        if (right.sqrMagnitude < 0.5f) { right = Vector3.right; up = Vector3.forward; }
        // kept is what lies at dot(plane, p - eye) + w >= 0; never the eye itself cut away
        _cut[0] = new Vector4(0f, 1f, 0f, Mathf.Max(0f, a.Eye.y - a.Floor));
        _cuts = 1;
        if (ceilingDeg > 0f && ahead.sqrMagnitude > 1e-6f)
        {
            Vector3 n = (ahead.normalized * Mathf.Tan(Mathf.Min(ceilingDeg, 80f) * Mathf.Deg2Rad) - Vector3.up).normalized;
            _cut[_cuts++] = new Vector4(n.x, n.y, n.z, 0f);
        }
        for (int k = 0; k <= Deep; k++)
            for (int i = 0; i <= Round; i++)
            {
                float t = i % Round * Mathf.PI * 2f / Round, out_ = (float)k / Deep;
                _end[k, i] = (a.Axis + right * (a.HalfWide * out_ * Mathf.Cos(t)) + up * (a.HalfHigh * out_ * Mathf.Sin(t))).normalized * a.Reach;
            }
        _eye = a.Eye;
        foreach (List<Vector3> l in _rims) l.Clear();
        GL.End();
        GL.Begin(GL.TRIANGLES);
        Color side = Fade(c, strength), end = Fade(c, Mathf.Min(1f, strength * 1.6f));
        GL.Color(side);
        for (int i = 0; i < Round; i++) Piece(Vector3.zero, _end[Deep, i], _end[Deep, i + 1], 0, true);
        GL.Color(end);
        for (int k = 0; k < Deep; k++)
            for (int i = 0; i < Round; i++)
            {
                Piece(_end[k, i], _end[k + 1, i], _end[k + 1, i + 1], 0, true);
                if (k > 0) Piece(_end[k, i], _end[k + 1, i + 1], _end[k, i + 1], 0, true);
            }
        for (int j = 0; j < _cuts; j++) { GL.Color(j == 0 ? end : side); Fill(j); }
        GL.End();
        GL.Begin(GL.LINES);
    }

    private const int Deep = 8;
    private static readonly Vector3[,] _end = new Vector3[Deep + 1, Round + 1];   // (from the eye, as all of these)
    private static Vector3 _eye;
    private static readonly Vector4[] _cut = new Vector4[2];
    private static int _cuts;
    private static readonly List<Vector3>[] _rims = { new List<Vector3>(), new List<Vector3>() };   // where the body's skin crosses each plane
    private static readonly List<(float turn, Vector3 at)> _round = new List<(float, Vector3)>();
    private static Vector3[] _bit = new Vector3[8], _next = new Vector3[8];

    /// <summary>A triangle of the cone's skin, or of a filled cut, less what the planes from this one on take away.</summary>
    private static void Piece(Vector3 p, Vector3 q, Vector3 r, int first, bool skin)
    {
        _bit[0] = p; _bit[1] = q; _bit[2] = r;
        int n = 3;
        for (int j = first; j < _cuts && n >= 3; j++)
        {
            var plane = new Vector3(_cut[j].x, _cut[j].y, _cut[j].z);
            int m = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 u = _bit[i], v = _bit[(i + 1) % n];
                float du = Vector3.Dot(plane, u) + _cut[j].w, dv = Vector3.Dot(plane, v) + _cut[j].w;
                if (du >= 0f) _next[m++] = u;
                if (du >= 0f == dv >= 0f) continue;
                Vector3 x = Vector3.Lerp(u, v, du / (du - dv));
                _next[m++] = x;
                if (skin) _rims[j].Add(x);
            }
            (_bit, _next) = (_next, _bit);
            n = m;
        }
        for (int i = 1; i + 1 < n; i++) { GL.Vertex(_eye + _bit[0]); GL.Vertex(_eye + _bit[i]); GL.Vertex(_eye + _bit[i + 1]); }
    }

    /// <summary>The flat face a plane leaves: the body bulges outward everywhere, so the points on its rim go round their middle in order.</summary>
    private static void Fill(int j)
    {
        List<Vector3> rim = _rims[j];
        if (rim.Count < 3) return;
        var n = new Vector3(_cut[j].x, _cut[j].y, _cut[j].z);
        Vector3 x = Vector3.Cross(n, Mathf.Abs(n.x) < 0.9f ? Vector3.right : Vector3.forward).normalized, y = Vector3.Cross(n, x), mid = Vector3.zero;
        foreach (Vector3 p in rim) mid += p / rim.Count;
        _round.Clear();
        foreach (Vector3 p in rim) _round.Add((Mathf.Atan2(Vector3.Dot(p - mid, y), Vector3.Dot(p - mid, x)), p));
        _round.Sort((p, q) => p.turn.CompareTo(q.turn));
        for (int i = 0; i < _round.Count; i++) Piece(mid, _round[i].at, _round[(i + 1) % _round.Count].at, j + 1, false);
    }

    private static void Ring(Vector3 at, float degrees, Color c)
    {
        float r = degrees * _perDegree;
        if (!(r > 0f) || r > 1e5f) return;
        Vector3 last = new Vector3(at.x + r, at.y, at.z);
        for (int i = 1; i <= Round * 2; i++)
        {
            float t = i * Mathf.PI / Round;
            var p = new Vector3(at.x + r * Mathf.Cos(t), at.y, at.z + r * Mathf.Sin(t));
            Line(last, p, c, c);
            last = p;
        }
    }

    private static void Note(Picture pic, Camera cam, Vector3 at, string text, Color c)
    {
        Vector3 p = cam.WorldToScreenPoint(at);
        if (p.x < 0f || p.y < 0f || p.x > pic.Width || p.y > pic.Height) return;
        float x = p.x + 12f * Picture.Scale, y = pic.Height - p.y + 4f * Picture.Scale;
        c = Color.Lerp(c, Color.white, 0.35f);
        c.a = 1f;
        foreach (string line in text.Split('\n')) { pic.View.Text(x, y, line, c); y += 15f / 13f * Rows.TextSize.Value; }
    }

    private static void Diamond(Vector3 p, float r, Color c)
    {
        Line(p + Vector3.forward * r, p + Vector3.right * r, c, c); Line(p + Vector3.right * r, p - Vector3.forward * r, c, c);
        Line(p - Vector3.forward * r, p - Vector3.right * r, c, c); Line(p - Vector3.right * r, p + Vector3.forward * r, c, c);
    }

    /// <summary>What is under a place: the sea, or the land where there is some (user 2026-12-23: "the line which goes down, goes down below the terrain, at least for tanks").</summary>
    private static Vector3 Foot0(Vector3 p) => new Vector3(p.x, p.y > 0f && TerrainUtils.TryGetLCCHeightAt(Game.ToGeo(p), out float ground) && ground > 0f ? Mathf.Min(ground, p.y) : 0f, p.z);
    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    private static void Thick(Vector3 a, Vector3 b, Color ca, Color cb) { Line(a, b, ca, cb); Line(a + _thick, b + _thick, ca, cb); }

    private static Color Of(Noesis.Color c) => new Color(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
    /// <summary>The game's map colours are made for a light map: the dark ones raised until they show on this one.</summary>
    private static Color Light(Color c)
    {
        float bright = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
        Color l = bright >= 0.5f ? c : Color.Lerp(c, Color.white, (0.5f - bright) / (1f - bright));
        l.a = c.a;
        return l;
    }
    private static Color Fade(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);
    private static void Line(Vector3 a, Vector3 b, Color ca, Color cb) { GL.Color(ca); GL.Vertex(a); GL.Color(cb); GL.Vertex(b); }
}
