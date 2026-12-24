using System;
using System.Reflection;
using HarmonyLib;
using MapControl;
using Noesis;
using SeaPower.LiveMap;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace SensorViewMap;

// What is hooked into the game's map code. Each asks which map it is for (Skin.Of): one without the Sensor View look is left as it is.

/// <summary>The control's positions to pixels and back (elements, mouse, dragging): pressed together up and down about the point the map is held by.</summary>
[HarmonyPatch(typeof(ViewTransform), nameof(ViewTransform.SetTransform))]
internal static class TiltPatch
{
    private static readonly MethodInfo _toView = AccessTools.PropertySetter(typeof(ViewTransform), "MapToViewMatrix"), _toMap = AccessTools.PropertySetter(typeof(ViewTransform), "ViewToMapMatrix");

    private static void Prepare() { if (_toView == null || _toMap == null) throw new MissingMemberException("ViewTransform", "MapToViewMatrix / ViewToMapMatrix"); }

    private static void Postfix(ViewTransform __instance, Point viewCenter)
    {
        Skin skin = Skin.Of(__instance);
        float s = skin?.Squash ?? 1f, down = skin?.ShiftFor(__instance.Scale) ?? 0f;
        if (s > 0.9999f && down == 0f) return;
        try
        {
            Matrix m = __instance.MapToViewMatrix;
            m = new Matrix(m.M11, m.M12 * s, m.M21, m.M22 * s, m.OffsetX, viewCenter.Y + (m.OffsetY - viewCenter.Y) * s + down);
            _toView.Invoke(__instance, new object[] { m });
            m.Invert();
            _toMap.Invoke(__instance, new object[] { m });
        }
        catch (Exception e) { Mod.LogOnce("tilt", e); }
    }
}

/// <summary>The same for the lines and areas, which the game works out on its own (MapViewport).</summary>
[HarmonyPatch(typeof(MapViewport), nameof(MapViewport.From))]
internal static class TiltViewportPatch
{
    private static void Postfix(MapBase map, ref MapViewport __result)
    {
        double s = Skin.Of(map)?.Squash ?? 1f;
        if (s > 0.9999) return;
        __result.MapToView.c0.y *= s;
        __result.MapToView.c1.y *= s;
        __result.ViewToMap.c1 /= s;
    }
}

/// <summary>A bearing's angle on the tilted map (arrow heads, course lines the game turns).</summary>
[HarmonyPatch(typeof(MapControl.MapPanel), nameof(MapControl.MapPanel.ScreenAngle))]
internal static class TiltAnglePatch
{
    private static void Postfix(MapBase map, ref double __result)
    {
        double s = Skin.Of(map)?.Squash ?? 1f;
        if (s > 0.9999) return;
        double a = __result * Math.PI / 180.0;
        __result = Math.Atan2(Math.Sin(a), Math.Cos(a) * s) * 180.0 / Math.PI;
    }
}

/// <summary>The wheel zooms about the middle of the Sensor View map, where its dot is, not about the mouse (user 2026-12-22). The game's own chart: as before.</summary>
[HarmonyPatch(typeof(MapBase), nameof(MapBase.ZoomMap))]
internal static class ZoomPatch
{
    // (the wheel asks for so much more than the zoom it is at now: Skin.ZoomBy adds that to where a zoom still running is going, so no notch of a fast turn is lost)
    private static bool Prefix(MapBase __instance, float zoomLevel)
    {
        Skin skin = Skin.Of(__instance);
        if (skin == null) return true;
        skin.ZoomBy(zoomLevel - __instance.ZoomLevel);
        return false;
    }
}

/// <summary>The left button's drag: ours on a Sensor View map, so it also works where the sea is seen from its edge; with Ctrl it moves the pivot up and down (Skin.Drag).</summary>
[HarmonyPatch]
internal static class DragPatch
{
    // (the game's class is not public)
    private static readonly Type _type = AccessTools.TypeByName("SeapowerUI.SceneEdit.Behaviours.MapDragger");
    private static readonly MethodInfo _mapOf = AccessTools.PropertyGetter(_type, "DraggedMap");

    private static MethodBase TargetMethod() => AccessTools.Method(_type, "MapDrag");

    private static bool Prefix(object __instance, DragDeltaEventArgs args, ref Point ____lastDelta)
    {
        MapBase map = _mapOf?.Invoke(__instance, null) as MapBase;
        Skin skin = map != null ? Skin.Of(map) : null;
        if (skin == null) return true;
        try { skin.Drag(args.HorizontalChange - ____lastDelta.X, args.VerticalChange - ____lastDelta.Y, Skin.Ctrl); }
        catch (Exception e) { Mod.LogOnce("drag", e); }
        ____lastDelta = new Point(args.HorizontalChange, args.VerticalChange);
        return false;
    }
}

[HarmonyPatch(typeof(MapCamera), "LateUpdate")]
internal static class MapDrawPatch
{
    private static void Postfix(MapCamera __instance)
    {
        try { Skin.Of(__instance)?.Draw(__instance); }
        catch (Exception e) { Mod.LogOnce("map-draw", e); }
    }
}

/// <summary>Our windows' maps live with the game's: brought up to date with them, gone before them. Nothing of ours may throw in here: it would end the game's own OnStart / OnLateUpdate / OnDestroy.</summary>
[HarmonyPatch(typeof(MainGameViewModel), nameof(MainGameViewModel.OnLateUpdate))]
internal static class MapsUpdatePatch
{
    private static void Postfix() { try { Windows.LateUpdate(); } catch (Exception e) { Mod.LogOnce("maps-update", e); } }
}

[HarmonyPatch(typeof(MainGameViewModel), nameof(MainGameViewModel.OnStart))]
internal static class MapsStartPatch
{
    private static void Prefix() { try { Windows.CloseAll(); } catch (Exception e) { Mod.LogOnce("maps-close", e); } }
}

[HarmonyPatch(typeof(MainGameViewModel), "OnDestroy")]
internal static class MapsEndPatch
{
    private static void Prefix() { try { Windows.CloseAll(); } catch (Exception e) { Mod.LogOnce("maps-close", e); } }
}

/// <summary>
/// The game's windows share one animation for growing to full screen, and each hears when it has ended: with a second map open, enlarging one stretched the other too (seen 2026-12-23).
/// Only the window that is enlarged stretches, only one that was stretched shrinks again.
/// </summary>
[HarmonyPatch(typeof(SeapowerUI.Window), "Kfa_Completed")]
internal static class MaximizePatch { private static bool Prefix(SeapowerUI.Window __instance) => __instance.Maximized; }

[HarmonyPatch(typeof(SeapowerUI.Window), "Restore_Completed")]
internal static class RestorePatch { private static bool Prefix(SeapowerUI.Window __instance) => !__instance.Maximized && float.IsNaN(__instance.Width); }

/// <summary>
/// The game's unit symbols, as its map makes them (each has a MapSelectionBehaviour on its canvas "UnitIcon"): symbol, side mark, brackets, the count of a stack and the
/// speed line can be made invisible. The canvas itself stays, with its transparent square for the mouse, the damage dot, the note under the
/// mouse, the waypoints and everything else that hangs on it.
/// </summary>
[HarmonyPatch(typeof(MapSelectionBehaviour), "OnLoaded")]
internal static class UnitIconPatch
{
    // (a new symbol: at once, not only with the next sweep)
    private static void Postfix(MapSelectionBehaviour __instance)
    {
        try
        {
            if (__instance.AssociatedObject is Canvas c && c.Name == "UnitIcon" && c.DataContext is MapUnitViewModel && Skin.Of(Skin.Above<MapBase>(c)) != null) Set(c, true);
        }
        catch (Exception e) { Mod.LogOnce("unit-icon", e); }
    }

    /// <summary>The symbol's canvas in a unit's panel: the panel has two, the speed line's and the symbol's.</summary>
    internal static Canvas IconIn(UIElement e)
    {
        if (!(e is Panel p)) return null;
        for (int i = 0; i < p.Children.Count && i < 4; i++) if (p.Children[i] is Canvas c && c.Name == "UnitIcon") return c;
        return null;
    }

    internal static void Set(Canvas c, bool hide)
    {
        float o = hide ? 0f : 1f;
        int contents = 0;
        for (int i = 0; i < c.Children.Count && i < 6; i++)
        {
            UIElement child = c.Children[i];
            if (child is ContentControl && contents < 2) { contents++; child.Opacity = o; }   // the symbol, the friendly-side mark
            else if (child is Path || child is Border) child.Opacity = o;                    // the selection brackets, how many are stacked here
        }
        // the speed line is the canvas before it
        if (VisualTreeHelper.GetParent(c) is Panel panel && panel.Children.Count > 0 && panel.Children[0] is Canvas speed && !ReferenceEquals(speed, c)) speed.Opacity = o;
    }
}

/// <summary>The game does not draw its 3D view while its own map covers it: the same for a Sensor View map that fills the screen (the view behind it costs most of the time of a frame).</summary>
[HarmonyPatch(typeof(MainGameViewModel), "UpdateWorldRenderingPause")]
internal static class CoveredPatch
{
    private static void Postfix(MainGameViewModel __instance)
    {
        try
        {
            if (!Windows.CoverAll || __instance.WorldViewDetached || __instance.ShowPip3D || !__instance.IsHudVisible || !SeaPower.Singleton<SeaPower.CameraManager>.InstanceExists()) return;
            SeaPower.Singleton<SeaPower.CameraManager>.Instance.SetRenderingPaused(true);
        }
        catch (Exception e) { Mod.LogOnce("covered", e); }
    }
}
