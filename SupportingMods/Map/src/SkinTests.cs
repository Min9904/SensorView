using System;
using MapControl;
using Noesis;
using SeaPower;
using SeapowerUI;
using UnityEngine;

namespace SensorViewMap;

/// <summary>Skin: what TestCommands does with a map - real mouse input to the interface, and where things stand.</summary>
internal sealed partial class Skin
{
    /// <summary>A key held down for the next mouse commands.</summary>
    internal static string TestKey;

    internal void CentreOn(ObjectBase o) { if (_map != null && o != null) { _map.ResetTransformCenter(); _map.Center = new Location(Game.ToGeo(o.transform.position)); } }
    internal void ZoomTo(float level) { if (_map != null) { _zoomGoal = float.NaN; _map.ResetTransformCenter(); _map.ZoomLevel = level; } }
    internal void TurnTo(float heading, float tilt) { if (_map != null) _map.Heading = heading; TiltTo(tilt); }

    internal string TestWheel(float x, float y, int delta)
    {
        if (_map == null) return "no map";
        Point p = _root.PointToScreen(new Point(x * _root.ActualWidth, y * _root.ActualHeight));
        float was = _map.ZoomLevel;
        _root.View.MouseMove((int)p.X, (int)p.Y);
        _root.View.MouseWheel((int)p.X, (int)p.Y, delta);
        return $"zoom {was} -> {_map.TargetZoomLevel}";
    }

    /// <summary>Where the game's control and our picture put the same units (pixels of the map from the top left).</summary>
    internal string Compare()
    {
        MapBase v = _map;
        if (v == null || !Pic.Ready) return $"no map: wanted {Wanted}, view {Game.ViewOf(Map) != null}, loaded {Game.ViewOf(Map)?.IsLoaded}, covered {_covered}";
        string s = $"covered {_covered} follow {Follow} heading {v.Heading:0} tilt {_tilt:0} pivot {_pivot / Orders.Foot:0} ft zoom {v.ZoomLevel:0.0} ({v.MinZoomLevel:0.0} to {v.MaxZoomLevel:0.0}) control {v.ActualWidth:0}x{v.ActualHeight:0} in {_root.ActualWidth:0}x{_root.ActualHeight:0} picture {Pic.Width}x{Pic.Height}, {Pic.Range / Game.UnitsPerNm:0.0} nm high, drawn {Pic.View.Count} in {_took:0.0} ms; {Pic.LandNote}";
        float scale = Picture.Scale, worst = 0f;
        int n = 0;
        foreach (MapUnitViewModel m in Map.MapKnownUnits.AllUnits)
        {
            ObjectBase o = m?.Unit?.BaseObject;
            if (o == null || o is WeaponBase) continue;
            Point p = v.LocationToView(new GeoPosition(m.Latitude, m.Longitude));
            float gx = p.X, gy = p.Y;
            if (gx < 0f || gy < 0f || gx > _root.ActualWidth || gy > _root.ActualHeight) continue;
            Vector3 q = Pic.View.Camera.WorldToScreenPoint(Game.ToWorld(new GeoPosition(m.Latitude, m.Longitude)));
            float ox = q.x / scale, oy = (Pic.Height - q.y) / scale;
            worst = Mathf.Max(worst, Mathf.Sqrt((gx - ox) * (gx - ox) + (gy - oy) * (gy - oy)));
            n++;
        }
        return s + $" | {n} units, game and picture furthest apart {worst:0.00} px";
    }

    /// <summary>Mouse input at a part of the map (0..1 from the top left).</summary>
    internal string TestMouse(float x, float y, MouseButton button, float toX = -1f, float toY = -1f)
    {
        if (_map == null || _root == null) return "no map";
        Noesis.View v = _root.View;
        Point At(float fx, float fy) => _root.PointToScreen(new Point(fx * _root.ActualWidth, fy * _root.ActualHeight));
        Point p = At(x, y);
        string before = Game.State?.GetType().Name;
        GeoPosition c0 = _map.ViewToGeoPosition(new Point(_map.ActualWidth * 0.5f, _map.ActualHeight * 0.5f + _shift));
        v.MouseMove((int)p.X, (int)p.Y);
        v.MouseButtonDown((int)p.X, (int)p.Y, button);
        if (toX >= 0f) for (int k = 1; k <= 6; k++) { p = At(Mathf.Lerp(x, toX, k / 6f), Mathf.Lerp(y, toY, k / 6f)); v.MouseMove((int)p.X, (int)p.Y); }
        v.MouseButtonUp((int)p.X, (int)p.Y, button);
        GeoPosition c1 = _map.ViewToGeoPosition(new Point(_map.ActualWidth * 0.5f, _map.ActualHeight * 0.5f + _shift));
        ObjectBase sel = Game.Selected;
        return $"{button} at {p.X:0},{p.Y:0}: {before} -> {Game.State?.GetType().Name}, selected {sel?.ClassNameShort} '{sel?.DisplayNameShort}', order {sel?.CurrentOrder.Value?.OrderType}, menu {MainGameView.Instance.ContextMenuCanvas.ContextMenu.IsOpen}, waypoints {sel?.ExportWaypoints().Count}, heading {_map.Heading:0} tilt {_tilt:0} pivot {_pivot / Orders.Foot:0} ft follow {Follow}, map moved {(Game.ToWorld(c1) - Game.ToWorld(c0)).magnitude / Game.UnitsPerNm:0.0} nm";
    }

    /// <summary>The waypoint handles the sweep has, with how far each is moved up (pixels).</summary>
    internal string Handles()
    {
        string s = "";
        foreach (Raised r in _lift.Values) if (r.Way != null) s += $" {-r.Up.Y:0.0}";
        return s;
    }

    internal string TestHover(float x, float y)
    {
        if (_map == null || _root == null) return "no map";
        Point p = _root.PointToScreen(new Point(x * _root.ActualWidth, y * _root.ActualHeight));
        _root.View.MouseMove((int)p.X, (int)p.Y);
        return $"mouse at {p.X:0},{p.Y:0}, state {Game.State?.GetType().Name}, over {Pic.Hover?.ClassNameShort}";
    }

    /// <summary>A unit in the picture whose name has this in it, and where (0..1 from the top left).</summary>
    private bool See(string name, out ObjectBase o, out float x, out float y)
    {
        for (int i = 0; i < Pic.View.Count; i++)
        {
            o = Pic.View.ObjectAt(i);
            if (o.ClassNameShort.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
            Vector3 p = Pic.View.Camera.WorldToScreenPoint(Pic.View.PlaceAt(i));
            x = p.x / Pic.Width; y = 1f - p.y / Pic.Height;
            if (x > 0f && y > 0f && x < 1f && y < 1f) return true;
        }
        o = null; x = y = 0f;
        return false;
    }

    internal string TestHover(string name) => _map == null ? "no map" : See(name, out ObjectBase o, out float x, out float y) ? $"{o.ClassNameShort} at {x:0.000},{y:0.000}: " + TestHover(x, y) : "not in the picture";
    internal string TestOn(string name, MouseButton button) => _map == null ? "no map" : See(name, out ObjectBase o, out float x, out float y) ? o.ClassNameShort + ": " + TestMouse(x, y, button) : "not in the picture";
}
