using System;
using System.Collections.Generic;
using System.Globalization;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The command structure delay of the game's chart (to-do 154, user 2026-12-23: "you see those (checkmark), those are the one"): how far the crew of the selected unit has got with a
/// contact. Only read, never worked out here: AI._processedObjects (the tick: it may engage), _objectsBeingProcessed with IsOrientQueued ("wait": others first) and
/// GetOrientCost (seconds left, with a tenth; it runs on below zero until the crew has taken the contact over), as MapUnitViewModel writes them.
/// </summary>
internal static class Reaction
{
    private static readonly HashSet<ObjectBase> _ready = new HashSet<ObjectBase>();
    private static readonly Dictionary<ObjectBase, float> _left = new Dictionary<ObjectBase, float>();   // NaN: waits its turn
    private static int _frame = -1;

    private static void Read()
    {
        if (_frame == Time.frameCount) return;
        _frame = Time.frameCount;
        _ready.Clear();
        _left.Clear();
        if (!M.CrewReaction.Value || !Singleton<RenderPosition>.InstanceExists()) return;
        ObjectBase by = Singleton<RenderPosition>.Instance.getSelectedObject();
        if (by == null || !by.AcceptsOrdersFromPlayer || by._ai == null) return;
        foreach (ObjectBase o in by._ai._processedObjects) if (!ReferenceEquals(o, null)) _ready.Add(o);
        foreach (var p in by._ai._objectsBeingProcessed)
            if (!ReferenceEquals(p.obj, null))
                _left[p.obj] = by._ai.IsOrientQueued(p.obj) ? float.NaN : (float)(by._ai.GetOrientCost(p.obj) - GameTime.missionElapsedTime + p.startTime);
    }

    /// <summary>What stands behind the contact's name now; null: nothing (no unit of yours selected, or it has not begun).</summary>
    internal static string Of(ObjectBase o, bool words)
    {
        if (ReferenceEquals(o, null)) return null;
        try { Read(); }
        catch (Exception e) { Plugin.LogOnce("reaction", e); }
        if (_ready.Contains(o)) return words ? "(" + LabelSymbols.Ready + ")" : LabelSymbols.Ready.ToString();
        if (!_left.TryGetValue(o, out float left)) return null;
        if (float.IsNaN(left)) return words ? "(" + S.ReactionWait.T + ")" : LabelSymbols.Waiting.ToString();
        string s = left.ToString("0.0", CultureInfo.InvariantCulture);
        return words ? "(" + s + ")" : LabelSymbols.Waiting + s;
    }
}
