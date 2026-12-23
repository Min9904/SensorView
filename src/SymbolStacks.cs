using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Symbols that lie over each other in a map (user 2026-12-23: "go look at how game deal with overlapping symbol and do the same"). The game's chart, with Auto Label Placement on
/// (MapLabelSolverJob, class Formation): units of one formation whose signs overlap are one sign, the leader's, with a small count at its lower right; the others' sign, speed line and
/// label are not drawn and cannot be clicked. Units of different formations, and contacts of another side, are never merged. The selected one always keeps its own. Who belongs
/// together says SensorViewCameraView.GroupOf. Beams, trails and models are not touched.
/// </summary>
internal sealed class SymbolStacks
{
    // the game: signs 22.5 pixels across merge when they touch, and part again a good deal later (its reach is 39.4)
    private const float Touch = 2.25f, Part = 1.45f;   // half symbols; times that

    /// <summary>The view in the world's (switch "Group units"); a camera view has its own.</summary>
    internal static readonly SymbolStacks Main = new SymbolStacks();
    /// <summary>Of the picture being drawn.</summary>
    internal static SymbolStacks Now => Views.Now != null ? Views.Now.Stacks : Main;

    /// <summary>Your own and your allies' units by formation. Another side's never: it would tell who belongs together.</summary>
    private static readonly Func<ObjectBase, object> _formation = o =>
    {
        if (o is WeaponBase || o.IsDestroyed || o.Formation == null || o._taskforce == null) return null;
        Taskforce us = Globals._playerTaskforce;
        return o._taskforce == us || us != null && us.RelationshipTo(o._taskforce) == RelationsState.Friendly ? o.Formation : null;
    };

    /// <summary>For the view in the world, once its models are drawn: a unit that shows as its model has no symbol to merge.</summary>
    internal static void BuildMain(Camera cam, List<Contact> contacts)
    {
        bool on = Plugin.GroupUnits.Value && Features.Ours(Feature.Symbols) && Layers.On(SensorViewLayers.Symbols);
        Main.Build(cam, contacts, on ? _formation : null, 0f, Scene.ContactSymbolShown);
    }

    private struct One { internal ObjectBase Obj; internal object Group; internal Vector2 At; internal int Rank; internal float Half; }

    private readonly List<One> _all = new List<One>();
    private readonly List<int> _heads = new List<int>();
    private Dictionary<ObjectBase, ObjectBase> _under = new Dictionary<ObjectBase, ObjectBase>(), _was = new Dictionary<ObjectBase, ObjectBase>();
    private Dictionary<ObjectBase, int> _count = new Dictionary<ObjectBase, int>(), _had = new Dictionary<ObjectBase, int>();

    /// <summary>Its symbol is not drawn: another one stands for it.</summary>
    internal bool Under(ObjectBase o) => _under.Count > 0 && !ReferenceEquals(o, null) && _under.ContainsKey(o);

    /// <summary>How many its symbol stands for: 1 alone, 0 for one that lies under another.</summary>
    internal int Of(ObjectBase o) => ReferenceEquals(o, null) ? 1 : _under.ContainsKey(o) ? 0 : _count.TryGetValue(o, out int n) ? n : 1;

    internal bool Any => _count.Count > 0;

    internal void Clear() { _under.Clear(); _was.Clear(); _count.Clear(); _had.Clear(); }

    /// <summary>half: half a symbol's width in pixels; 0: each as large as it is drawn there. counts: contacts that have a symbol (null: all).</summary>
    internal void Build(Camera cam, List<Contact> contacts, Func<ObjectBase, object> groupOf, float half, Func<Contact, bool> counts = null)
    {
        if (groupOf == null) { if (_under.Count > 0 || _count.Count > 0) Clear(); return; }
        (_under, _was) = (_was, _under);
        (_count, _had) = (_had, _count);
        _under.Clear();
        _count.Clear();
        _all.Clear();
        _heads.Clear();
        float width = cam.pixelWidth, height = cam.pixelHeight;
        foreach (Contact c in contacts)
        {
            if (c.Obj == null || c.Dead || c.IsWeapon || c.IsCountermeasure || c.IsBuoy || c.IsMine || c.IsSurvivor) continue;
            if (counts != null && !counts(c)) continue;
            object group = groupOf(c.Obj);
            if (group == null) continue;
            Vector3 p = cam.WorldToScreenPoint(c.Pos);
            // (one outside the picture cannot stand for one inside)
            if (p.z <= 0f || p.x < 0f || p.y < 0f || p.x > width || p.y > height) continue;
            _all.Add(new One { Obj = c.Obj, Group = group, At = p, Half = half > 0f ? half : Scene.SymbolPixelsAt(cam, p.z), Rank = c.Selected || c.Obj == Runner.Spectated ? 0 : c.Obj.IsFormationLeader ? 1 : _had.ContainsKey(c.Obj) ? 2 : 3 });
        }
        _all.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Obj.GetInstanceID().CompareTo(b.Obj.GetInstanceID()));
        for (int i = 0; i < _all.Count; i++)
        {
            One o = _all[i];
            int head = -1;
            float near = float.MaxValue;
            if (o.Rank > 0)
            {
                bool was = _was.TryGetValue(o.Obj, out ObjectBase before);
                foreach (int h in _heads)
                {
                    One q = _all[h];
                    if (!ReferenceEquals(q.Group, o.Group) && !q.Group.Equals(o.Group)) continue;
                    float touch = (q.Half + o.Half) * 0.5f * Touch;
                    float d = Mathf.Max(Mathf.Abs(q.At.x - o.At.x), Mathf.Abs(q.At.y - o.At.y));
                    if (d > (was ? touch * Part : touch)) continue;
                    if (was && ReferenceEquals(before, q.Obj)) d = -1f;
                    if (d < near) { near = d; head = h; }
                }
            }
            if (head < 0) { _heads.Add(i); continue; }
            ObjectBase by = _all[head].Obj;
            _under[o.Obj] = by;
            _count[by] = _count.TryGetValue(by, out int n) ? n + 1 : 2;
        }
        _was.Clear();
        _had.Clear();
    }
}
