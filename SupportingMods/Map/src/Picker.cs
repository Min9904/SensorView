using System.Collections.Generic;
using SeaPower;
using SeapowerUI;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// What a click on a map means (user 2026-12-22: "I also have some trouble clicking installations and bases"). The game's own map gives a click to the
/// symbol that lies on top, and has none at all for units your side has not found - which this one shows in the show-everything mode. Here: the
/// nearest symbol, else whose label is under the mouse; clicking the same place again goes on to the next one there.
/// </summary>
internal static class Picker
{
    private static readonly List<ObjectBase> _here = new List<ObjectBase>();
    private static Vector2 _last;
    private static ObjectBase _lastPick;

    private static bool Any(Picture pic, Vector2 px)
    {
        pic.View.PickAll(px, Mod.ClickPixels.Value * Picture.Scale, _here);
        return _here.Count > 0;
    }

    /// <summary>Under the mouse now: the one a click would take.</summary>
    internal static ObjectBase Under(Picture pic, Vector2 px) => !Any(pic, px) ? null : Again(px) && _here.Contains(_lastPick) ? _lastPick : _here[0];

    private static bool Again(Vector2 px) => _lastPick != null && (px - _last).sqrMagnitude < 25f * Picture.Scale * Picture.Scale;

    /// <summary>A click: the nearest, or the next one after the last when the same place is clicked again. Selected as the game's map does it where that knows the unit.</summary>
    internal static ObjectBase Click(Picture pic, Vector2 px)
    {
        if (!Any(pic, px)) { _lastPick = null; return null; }
        ObjectBase o = _here[0];
        if (Again(px))
        {
            int i = _here.IndexOf(_lastPick);
            if (i >= 0) o = _here[(i + 1) % _here.Count];
        }
        _last = px;
        _lastPick = o;
        MapUnitViewModel m = Chart.Of(o);   // (the game's own map's: it passes the choice on to all others)
        if (m != null) m.Selected = true;
        else pic.View.Select(o);
        return o;
    }

    /// <summary>For an order: the nearest unit there the game's map knows (it takes no other as a target; in Cheat an attack does: Unseen), by its symbol only - beside a label is open sea.</summary>
    internal static MapUnitViewModel Target(Picture pic, Vector2 px, float radius = 13f)
    {
        for (int i = 0; i < pic.View.Count; i++) if ((pic.View.PixelAt(i) - px).sqrMagnitude < radius * radius * Picture.Scale * Picture.Scale) { _near = true; break; }
        if (!_near) { Unseen.Aim(null); return null; }
        _near = false;
        pic.View.PickAll(px, radius * Picture.Scale, _here);
        foreach (ObjectBase o in _here)
            if ((Chart.Of(o) ?? Made(o)) is MapUnitViewModel m) { Unseen.Aim(o); return m; }
        Unseen.Aim(null);
        return null;
    }

    private static bool _near;

    private static MapUnitViewModel Made(ObjectBase o)
    {
        try { return Unseen.Entry(o); }
        catch (System.Exception e) { Mod.LogOnce("unseen-entry", e); return null; }
    }
}
