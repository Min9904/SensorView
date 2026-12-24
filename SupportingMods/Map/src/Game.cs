using System;
using System.Reflection;
using HarmonyLib;
using MapControl;
using Noesis;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using Unity.Mathematics;
using UnityEngine;

namespace SensorViewMap;

/// <summary>The game's own map and order code, as the Sensor View maps use it.</summary>
internal static class Game
{
    internal static MainGameViewModel Main => Globals._mainGameViewModel;
    internal static SceneMapViewModel Map => Main != null ? Main.Map : null;

    internal static bool Loading => Singleton<LoadScreen>.InstanceExists() && Singleton<LoadScreen>.Instance.cameraObject != null && Singleton<LoadScreen>.Instance.cameraObject.enabled;

    /// <summary>A mission is running with its interface up. Not while its loading screen is up.</summary>
    internal static bool Ready => !Loading && Main != null && Main.gameObject.activeInHierarchy && Map != null && MainGameView.Instance != null && Globals._playerTaskforce != null;

    internal static ObjectBase Selected => SensorView.SensorViewApi.Info?.Selected;

    private static readonly PropertyInfo _view = AccessTools.Property(typeof(MapInstance), "View");

    /// <summary>The control that shows a map (null while its window is closed): some order states ask it for the palette.</summary>
    internal static MapBase ViewOf(SceneMapViewModel map)
    {
        MapInstance i = map?.DisplayMap?.Instance;
        return i != null && _view != null ? _view.GetValue(i) as MapBase : null;
    }

    internal static IInteractionState State => Main?.StateManager?.CurrentState?.Value;

    /// <summary>The game waits for a target or a place: attacking, a waypoint, a drawing tool ... (not the plain states).</summary>
    internal static bool Aiming
    {
        get
        {
            string n = State?.GetType().Name;
            return n != null && n != "DefaultInteractionState" && n != "UnitSelectedState";
        }
    }

    /// <summary>Attacking and the like take the right button; the drawing tools take the left one.</summary>
    internal static bool Drawing => Aiming && !State.GetType().Name.StartsWith("Attack", StringComparison.Ordinal) && !State.GetType().Name.StartsWith("AutoAttack", StringComparison.Ordinal);

    /// <summary>
    /// A mouse event on our map handed to the game's order code, as its own map does (InteractionStateBroker): first with the unit under
    /// the mouse, then, if that state lets it through, with the sea at that place. So attacks, waypoints, formation orders and context
    /// menus are the game's, with its rules and keys (Shift, Ctrl, Alt).
    /// </summary>
    internal static bool Mouse(SceneMapViewModel map, MapBase view, RoutedEventArgs args, MapUnitViewModel unit, GeoPosition at)
    {
        IInteractionState s = State;
        if (s == null || map == null) return false;
        bool handled = false;
        if (unit != null && s.MouseAction(unit, args, at, view, ref handled) == HitTestResultBehavior.Stop) return true;
        handled = false;
        s.MouseAction(map.DisplayMap, args, at, view, ref handled);
        return handled;
    }

    // ---- places ----

    // numbers the game has written out in its own code (tools/UpdateCheck looks after a game update whether it still uses them)
    internal const float MetresPerUnit = 67.200066f;
    internal const float KnotsToUnits = 0.0076554087f;     // world units a second in a knot
    internal const float Gravity = 0.145982f;
    internal const float TileUnits = 330.71396f;           // world units of one terrain tile
    internal const float UnitsPerNm = 1852f / MetresPerUnit;

    // The game's own two conversions (Utils) round to a float while the place is still counted in tiles from the corner of the world: steps of up to half a metre and more, several pixels
    // on a map zoomed in closely, where the picture then trembled (user 2026-12-23: "smooth out movement when zooming in"). The same sums, rounded last.
    private const double Tile = TileUnits;

    internal static GeoPosition ToGeo(Vector3 world)
    {
        Vector2 mid = Globals._currentCenterTile;
        if (!Globals.LCCTerrain.Enabled.Data) return Utils.worldPositionFromUnityToLongLat(new Vector3(world.x, 0f, world.z), mid);
        var tile = new double2(world.x / Tile + Mathf.FloorToInt(mid.x) + 0.5, -world.z / Tile + Mathf.FloorToInt(mid.y) + 0.5);
        GeoPosition g = Globals.LCCTerrain.LambertProjection.Data.InverseTransform(GridFrame.LccTileToProjected(tile, Globals.LCCTerrain.MapExtent.Data, Globals.LCCTerrain.TexSize.Data));
        g._height = 0.0;
        return g;
    }

    internal static Vector3 ToWorld(GeoPosition g)
    {
        Vector2 mid = Globals._currentCenterTile;
        if (Globals.LCCTerrain.Enabled.Data)
        {
            double2 tile = Utils.longLatToLccTileCoord(g);
            return new Vector3((float)(Tile * (tile.x - Mathf.FloorToInt(mid.x) - 0.5)), 0f, (float)(-Tile * (tile.y - Mathf.FloorToInt(mid.y) - 0.5)));
        }
        Vector3 v = Utils.longLatToLocalV3(g, mid);
        v.y = 0f;
        return v;
    }

    /// <summary>
    /// How the game's world lies on the globe at a place: world units in a metre of the Earth, and true north as a yaw. The world is a
    /// Lambert projection laid out per mission, so neither is a constant: in "Strawberries Can Kill" a world mile is a third of a map mile
    /// (measured 2026-12-22). From two places a little north and south.
    /// </summary>
    internal static void Lie(GeoPosition at, out float unitsPerMetre, out float north)
    {
        const double step = 0.05;   // degrees
        GeoPosition a = at, b = at;
        b._latitude = Math.Min(89.9, at._latitude + step);
        a._latitude = Math.Max(-89.9, at._latitude - step);
        Vector3 d = ToWorld(b) - ToWorld(a);
        unitsPerMetre = d.magnitude / (float)((b._latitude - a._latitude) * 111319.49079327358);
        north = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        if (!(unitsPerMetre > 1e-6f)) { unitsPerMetre = 1f / MetresPerUnit; north = North(at); }
    }

    /// <summary>True north at a place, as a yaw in the world (the game's grid turns away from it with the longitude).</summary>
    internal static float North(GeoPosition at) => Utils.TrueHeadingToUnityYaw(0f, at);
}
