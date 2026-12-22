using System;
using System.Collections.Generic;
using SeaPower;
using SeaPower.LiveMap;
using SeapowerUI;
using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// What the map itself draws over Sensor View's picture: the game's error ellipses, what is not known about a contact's height, your own
/// units' height above or below the sea, your courses and the attack being aimed (Orders). (The brackets on the selected unit are Sensor View's.)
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
        GL.Begin(GL.LINES);
        try
        {
            // the game's map draws an ellipse for every track that has one; its numbers are read as they are now, so it grows as there
            if (Game.Map.MapKnownUnits != null && Game.Map.DisplayMap.DisplayState.IsLayerVisible("CONTACT_ELLIPSE"))
                foreach (MapUnitViewModel m in Game.Map.MapKnownUnits.AllUnits)
                {
                    ObjectBase o = m?.Unit?.BaseObject;
                    ErrorEllipseViewModel e = o != null && o._taskforce != Globals._playerTaskforce ? m.Unit.ErrorEllipse : null;
                    if (e == null) continue;
                    bool known = SensorViewCameraView.KnownHeight(o, out float h);
                    Ellipse(e, fair && tilted ? known ? h : HeightOf(o) : 0f, known, pic.Ellipses);
                }
            if (tilted)
                for (int i = 0; i < view.Count; i++)
                {
                    ObjectBase o = view.ObjectAt(i);
                    Vector3 at = view.PlaceAt(i);
                    bool own = o._taskforce == Globals._playerTaskforce;
                    if (own || !fair || at.y > 0.001f) Stem(at, own ? _own : _ellipse);
                    else if (HeightOf(o) != 0f && !(Entry(o)?.ErrorEllipse != null)) Line(at, at + Vector3.up * HeightOf(o), Fade(_ellipse, 0.45f), Fade(_ellipse, 0f));
                }
            ObjectBase sel = MapWindow.Selected;
            if (sel != null && pic.Courses && sel._taskforce == Globals._playerTaskforce && view.PlaceOf(sel, out Vector3 s)) Way(pic, cam, sel, s, tilted, pic.Ellipses);
            try { Aimed(pic, cam, pal, tilted, pic.Ellipses); }
            catch (Exception e) { Mod.LogOnce("attack-preview", e); }
        }
        finally { GL.End(); }
        if (Mod.Pivot.Value && pic.Moved > 0f) Pivot(pic, cam);
    }

    /// <summary>The point the map turns and tilts about (user 2026-12-22: "a center dot indicating the pivot"): on the sea, in the middle of the picture,
    /// only while the map is moved ("make the center dot only appear when moving").</summary>
    private static void Pivot(Picture pic, Camera cam)
    {
        Vector3 at = Game.ToWorld(pic.Centre);
        float px = _range / Mathf.Max(1, pic.Height) * Picture.Scale;
        Vector3 x = cam.transform.right * px, y = cam.transform.up * px;
        GL.Begin(GL.TRIANGLES);
        Disc(at, x * 4.5f, y * 4.5f, new Color(0f, 0f, 0f, 0.7f * pic.Moved));
        Disc(at, x * 3f, y * 3f, new Color(1f, 1f, 1f, pic.Moved));
        GL.End();
        if (!pic.Turning) return;
        GL.Begin(GL.LINES);
        var c = new Color(1f, 1f, 1f, 0.8f);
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

    private static void Ellipse(ErrorEllipseViewModel e, float height, bool known, bool flat)
    {
        if (!flat && height == 0f) return;   // (the game draws the ellipse on the sea itself)
        float a = e.SemiMajorAxis * _perDegree, b = e.SemiMinorAxis * _perDegree;
        if (!(a > 0f) || a > 1e5f) return;
        Vector3 c = Game.ToWorld(e.Center);
        float yaw = Utils.TrueHeadingToUnityYaw(e.Heading, e.Center) * Mathf.Deg2Rad;
        Vector3 major = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * a, minor = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw)) * b;
        Vector3 up = Vector3.up * height, last = c + major;
        for (int i = 1; i <= Round; i++)
        {
            float t = i * Mathf.PI * 2f / Round;
            Vector3 p = c + major * Mathf.Cos(t) + minor * Mathf.Sin(t);
            if (flat) Line(last, p, _ellipse, _ellipse);
            if (height != 0f)
            {
                float rim = known ? 0.6f : 0.10f;
                Line(last + up, p + up, Fade(_ellipse, rim), Fade(_ellipse, rim));
                if (known ? i % 9 == 0 : i % 4 == 0) Line(p, p + up, Fade(_ellipse, known ? 0.2f : 0.32f), Fade(_ellipse, known ? 0.2f : 0.02f));
            }
            last = p;
        }
    }

    /// <summary>A known height: a line to the sea with a foot.</summary>
    private static void Stem(Vector3 at, Color c)
    {
        if (Mathf.Abs(at.y) < 30f * Foot) return;
        var foot = new Vector3(at.x, 0f, at.z);
        Line(at, foot, Fade(c, 0.6f), Fade(c, 0.35f));
        float r = _range * 0.004f;
        Line(foot - Vector3.right * r, foot + Vector3.right * r, Fade(c, 0.6f), Fade(c, 0.6f));
        Line(foot - Vector3.forward * r, foot + Vector3.forward * r, Fade(c, 0.6f), Fade(c, 0.6f));
    }

    /// <summary>
    /// The selected unit's course: through its waypoints at the height or depth they send it to, each with a line to the sea, and the game's own note
    /// beside it (arrival time, change of height, speed ...: in the game's map a label, and ours takes the labels' place).
    /// </summary>
    private static void Way(Picture pic, Camera cam, ObjectBase o, Vector3 from, bool raised, bool sea)
    {
        List<Orders.Point> way = Orders.Course(o);
        if (way.Count == 0) return;
        float r = _range * 0.006f;
        Color c = _course;
        Vector3 last = from;
        MapDisplayState layers = Game.Map.DisplayMap.DisplayState;
        foreach (Orders.Point w in way)
        {
            Vector3 p = w.At, foot = new Vector3(p.x, 0f, p.z);
            bool high = raised && (Mathf.Abs(p.y) > 100f * Foot || Mathf.Abs(last.y) > 100f * Foot);
            if (sea || high)
            {
                Thick(last, p, c, c);   // (on the sea the game's own map draws it)
                if (high) Line(new Vector3(last.x, 0f, last.z), foot, Fade(c, 0.3f), Fade(c, 0.3f));
            }
            if (high && Mathf.Abs(p.y) > 30f * Foot)
            {
                Line(p, foot, Fade(c, 0.7f), Fade(c, 0.35f));
                Diamond(foot, r * 0.6f, Fade(c, 0.5f));
            }
            if (sea) Diamond(p, r, c);   // (there its handle stands in for it, raised as well: TacMap)
            if (!string.IsNullOrEmpty(w.Text) && w.Text != "N/A" && layers.IsLayerVisible(w.Current ? "WAYPOINT_CURRENT_TEXT" : "WAYPOINT_OTHER_TEXT")) Note(pic, cam, p, w.Text, c);
            last = p;
        }
    }

    // ---- the attack being aimed ----

    /// <summary>
    /// The way the weapon will take to what the mouse is on, at its height, with a fence down to the sea; the seeker's area at the height it comes
    /// on. The game's own map draws the flat version itself; in the window of its own (sea) that and the weapon's ranges are drawn here.
    /// </summary>
    private static void Aimed(Picture pic, Camera cam, MapPalette pal, bool tilted, bool sea)
    {
        Orders.Attack a = Orders.Aimed(pic);
        if (a == null) return;
        if (sea)
        {
            a.From.y = 0f;
            Ring(a.From, a.Min, Of(pal.ColorOf(MapColor.WeaponMinRange)));
            Ring(a.From, a.Max, Of(pal.ColorOf(MapColor.WeaponMaxRange)));
            Ring(a.From, a.NoEscape, Of(pal.ColorOf(MapColor.WeaponNoEscapeRange)));
        }
        if (a.Way.Count < 2) return;
        Color c = Light(Of(pal.ColorOf(a.Good ? MapColor.WeaponVectorAllied : MapColor.WeaponMaxRange))), area = Light(Of(pal.ColorOf(MapColor.DrawingLine)));
        // one line, the way it flies; tilted also its shadow on the sea and a line down from its end (user 2026-12-22: "clean up")
        for (int i = 1; i < a.Way.Count; i++)
        {
            Thick(a.Way[i - 1], a.Way[i], c, c);
            if (tilted) Line(Foot0(a.Way[i - 1]), Foot0(a.Way[i]), Fade(c, 0.3f), Fade(c, 0.3f));
        }
        if (tilted && Mathf.Abs(a.To.y) > 30f * Foot) Line(a.To, Foot0(a.To), Fade(c, 0.5f), Fade(c, 0.3f));
        float r = _range * 0.006f;
        Vector3 x = cam.transform.right * r, y = cam.transform.up * r;
        Thick(a.To - x - y, a.To + x + y, c, c);
        Thick(a.To - x + y, a.To + x - y, c, c);
        Orders.WayDrawn = true;
        // (an area less than three pixels off the sea would only double the game's lines)
        float off = Mathf.Abs(a.Seeker) * Mathf.Cos(pic.Tilt * Mathf.Deg2Rad) / _range * pic.Height;
        if (tilted && a.Cone)
        {
            Cone(a, area);
            Orders.AreaDrawn = true;
        }
        else if (sea || tilted && off > AreaOff)
        {
            Orders.AreaDrawn = true;
            foreach (var (at, degrees) in a.Circles) Ring(at + Vector3.up * a.Seeker, degrees, area);
            foreach (var (line, faint) in a.Area)
            {
                Color l = faint ? area : c;
                for (int i = 1; i < line.Count; i++) Line(Game.ToWorld(line[i - 1]) + Vector3.up * a.Seeker, Game.ToWorld(line[i]) + Vector3.up * a.Seeker, l, l);
            }
        }
        if (sea && !string.IsNullOrEmpty(a.Note)) Note(pic, cam, a.To, a.Note, c);
    }

    /// <summary>What the seeker sees: a cone as long as its range, cut off where it meets the ground - the patch it looks at there. Solid, no lines (user). Its far
    /// end is looked at ray by ray, not only round its rim: part of it may lie on the ground and part be at the end of its range (the rim alone made
    /// "a random cut"). Called between lines.</summary>
    private static void Cone(Orders.Attack a, Color c)
    {
        Vector3 right = Vector3.Cross(Vector3.up, a.Axis).normalized, up = Vector3.Cross(a.Axis, right);
        if (right.sqrMagnitude < 0.5f) { right = Vector3.right; up = Vector3.forward; }
        for (int k = 0; k <= Deep; k++)
            for (int i = 0; i <= Round; i++)
            {
                float t = i * Mathf.PI * 2f / Round, out_ = (float)k / Deep;
                Vector3 d = (a.Axis + right * (a.HalfWide * out_ * Mathf.Cos(t)) + up * (a.HalfHigh * out_ * Mathf.Sin(t))).normalized;
                float far = a.Reach;
                if (d.y < -1e-5f && a.Eye.y > a.Floor) far = Mathf.Min(far, (a.Eye.y - a.Floor) / -d.y);
                _end[k, i] = a.Eye + d * far;
            }
        GL.End();
        GL.Begin(GL.TRIANGLES);
        GL.Color(Fade(c, 0.12f));
        for (int i = 0; i < Round; i++) { GL.Vertex(a.Eye); GL.Vertex(_end[Deep, i]); GL.Vertex(_end[Deep, i + 1]); }
        GL.Color(Fade(c, 0.2f));
        for (int k = 0; k < Deep; k++)
            for (int i = 0; i < Round; i++)
            {
                GL.Vertex(_end[k, i]); GL.Vertex(_end[k + 1, i]); GL.Vertex(_end[k + 1, i + 1]);
                if (k > 0) { GL.Vertex(_end[k, i]); GL.Vertex(_end[k + 1, i + 1]); GL.Vertex(_end[k, i + 1]); }
            }
        GL.End();
        GL.Begin(GL.LINES);
    }

    private const int Deep = 16;
    private static readonly Vector3[,] _end = new Vector3[Deep + 1, Round + 1];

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
        foreach (string line in text.Split('\n')) { pic.View.Text(x, y, line, c); y += 15f; }
    }

    private static void Diamond(Vector3 p, float r, Color c)
    {
        Line(p + Vector3.forward * r, p + Vector3.right * r, c, c); Line(p + Vector3.right * r, p - Vector3.forward * r, c, c);
        Line(p - Vector3.forward * r, p - Vector3.right * r, c, c); Line(p - Vector3.right * r, p + Vector3.forward * r, c, c);
    }

    private static Vector3 Foot0(Vector3 p) => new Vector3(p.x, 0f, p.z);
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
