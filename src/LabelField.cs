using System;
using System.Collections.Generic;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Where every label of a map goes (user 2026-12-22: "all symbol and labels should be always appearing, and work out which labels to keep due to
/// that rule"): no contact is ever without one, so what gives way is what a label says and where it stands. Works on boxes only, no game types
/// (tools/LabelTest runs it alone).
///  1. Everyone gets at least its name, the most important first: a missile or torpedo is counted in with a like-named one close by ("3x ..."; its symbol and
///     vector stay its own); else at its symbol, on the side that is free; else to the right of its symbol over whatever is there, as the game's own map has all of its labels
///     (user, of a version that moved them away with lines to their symbols: "not great, maybe base it on the actual map"). Those are drawn
///     fainter and under the others: zooming in parts them.
///  2. What room is left goes to longer labels, in the same order.
/// Labels keep off other contacts' symbols while they can. A label stays where it was as long as that is free, and grows only into room that has been
/// free for a moment, so nothing jumps about.
/// </summary>
internal sealed class LabelField
{
    internal struct Want
    {
        internal object Key;               // whose it is
        internal string Group;             // null: never counted in with others (units; user: "only missile / torpedo should be grouped")
        internal Vector2 At;               // its symbol (pixels from the top left)
        internal float Beside;             // half the symbol
        internal float Priority;           // the lowest first
        internal Vector2 Name, Short, Full; // sizes; x = 0: there is none
        internal int Most;                 // how long it may be: 0 name, 1 short, 2 full
        internal bool Now;                 // that long whatever the room (selected, under the mouse)
    }

    internal sealed class Spot
    {
        internal Vector2 Off;              // its top left corner from the symbol
        internal Vector2 Size;
        internal int Level, Side, Count = 1;
        internal object With;              // counted in with this one's
        internal bool Forced;              // no room: over something
        internal float Under;              // how many labels deep it lies there (0: free)
        internal float GrowSince = -1f;
        internal int Seen;
    }

    private const float Gap = 4f, Cell = 64f, Together = 60f, StillTogether = 80f, CountWidth = 24f, GrowAfter = 0.6f;
    private const int Sides = 8;           // right, left, over, under, and the corners

    private readonly Dictionary<object, Spot> _spots = new Dictionary<object, Spot>();
    private readonly Dictionary<(int, int), List<int>> _boxCells = new Dictionary<(int, int), List<int>>(), _symbolCells = new Dictionary<(int, int), List<int>>();
    private readonly Stack<List<int>> _spare = new Stack<List<int>>();
    private readonly List<Rect> _boxes = new List<Rect>(), _symbols = new List<Rect>();
    private readonly List<int> _order = new List<int>(), _leaders = new List<int>();
    private readonly List<object> _gone = new List<object>();
    private float _width, _height;
    private int _solve;

    internal bool TryGet(object key, out Spot s) => _spots.TryGetValue(key, out s);

    internal void Clear() => _spots.Clear();

    internal void Solve(List<Want> wants, float width, float height, float now)
    {
        _width = width; _height = height;
        _solve++;
        Empty(_boxCells); Empty(_symbolCells);
        _boxes.Clear(); _symbols.Clear(); _order.Clear(); _leaders.Clear();
        for (int i = 0; i < wants.Count; i++)
        {
            Want w = wants[i];
            float r = Mathf.Min(w.Beside, 14f);
            _symbols.Add(new Rect(w.At.x - r, w.At.y - r, r * 2f, r * 2f));
            Put(_symbolCells, _symbols[i], i);
            _boxes.Add(default);
            _order.Add(i);
        }
        _order.Sort((a, b) => { int c = wants[a].Priority.CompareTo(wants[b].Priority); return c != 0 ? c : a.CompareTo(b); });

        foreach (int i in _order) First(wants, i, now);
        foreach (int i in _order) Grow(wants, i, now);
        foreach (int i in _order)
        {
            Spot s = _spots[wants[i].Key];
            s.Under = s.Forced && s.With == null ? Hit(_boxCells, _boxes, _boxes[i], i) / Mathf.Max(1f, s.Size.x * s.Size.y) : 0f;
        }

        _gone.Clear();
        foreach (var kv in _spots) if (kv.Value.Seen != _solve) _gone.Add(kv.Key);
        foreach (object k in _gone) _spots.Remove(k);
    }

    private static Vector2 SizeOf(in Want w, int level) => level == 2 && w.Full.x > 0f ? w.Full : level >= 1 && w.Short.x > 0f ? w.Short : w.Name;

    private void First(List<Want> wants, int i, float now)
    {
        Want w = wants[i];
        bool had = _spots.TryGetValue(w.Key, out Spot s);
        if (!had) _spots[w.Key] = s = new Spot();
        object with = s.With;
        int level = w.Now ? w.Most : 0;
        Vector2 size = SizeOf(w, level);
        s.Seen = _solve;
        s.Count = 1;
        s.With = null;
        bool forced = had && s.Forced;
        s.Forced = false;
        if (w.Now) s.Level = level;
        if (!w.Now && Join(wants, i, s, with)) return;
        if (had && with == null && !forced && Free(w, i, s.Side, size, true)) { Take(w, i, s, s.Side, size); return; }
        int side = -1;
        for (int k = 0; k < Sides && side < 0; k++) if (Free(w, i, k, size, true)) side = k;
        for (int k = 0; k < Sides && side < 0; k++) if (Free(w, i, k, size, false)) side = k;   // (over a symbol rather than over another label)
        if (side >= 0) { Take(w, i, s, side, size); return; }
        s.Forced = true;
        Take(w, i, s, 0, size);
    }

    /// <summary>Counts it in with a like-named label close by, the one it was with before any other; false: there is none.</summary>
    private bool Join(List<Want> wants, int i, Spot s, object before)
    {
        Want w = wants[i];
        if (w.Group == null) return false;
        int best = -1;
        float near = float.MaxValue;
        foreach (int l in _leaders)
        {
            Want o = wants[l];
            if (o.Group != w.Group || o.Now) continue;
            bool same = before != null && (ReferenceEquals(o.Key, before) || o.Key.Equals(before));
            float d = (o.At - w.At).magnitude;
            if (d > (same ? StillTogether : Together)) continue;
            if (same) d = -1f;
            if (d < near) { near = d; best = l; }
        }
        if (best < 0) return false;
        Spot to = _spots[wants[best].Key];
        if (to.Count++ == 1)
        {
            Rect wide = _boxes[best];
            wide.width += CountWidth;
            if (to.Side is 1 or 5 or 7) wide.x -= CountWidth;
            to.Off = wide.position - wants[best].At;
            to.Size = wide.size;
            Set(best, wide);
        }
        s.With = wants[best].Key;
        s.Level = 0;
        return true;
    }

    private void Grow(List<Want> wants, int i, float now)
    {
        Want w = wants[i];
        Spot s = _spots[w.Key];
        if (w.Now || s.With != null) return;
        int was = s.Level, can = 0;
        // (one that counts others in says how many before its line, and never more than the one line)
        var more = new Vector2(s.Count > 1 ? CountWidth : 0f, 0f);
        if (!s.Forced)
            for (int level = Mathf.Min(w.Most, s.Count > 1 ? 1 : 2); level > 0 && can == 0; level--)
                if ((level == 1 ? w.Short.x : w.Full.x) > 0f && Free(w, i, s.Side, SizeOf(w, level) + more, true)) can = level;
        if (can <= was) s.GrowSince = -1f;
        else if (s.GrowSince < 0f) s.GrowSince = now;
        s.Level = can <= was ? can : now - s.GrowSince >= GrowAfter ? can : Mathf.Min(was, can);
        if (s.Level > 0) Take(w, i, s, s.Side, SizeOf(w, s.Level) + more);
    }

    // ---- boxes ----

    private static Rect Box(in Want w, int side, Vector2 size)
    {
        float r = w.Beside + Gap;
        const float line = 7f;             // (half a row: a label beside its symbol has its first row level with it)
        switch (side)
        {
            case 0: return new Rect(w.At.x + r, w.At.y - line, size.x, size.y);
            case 1: return new Rect(w.At.x - r - size.x, w.At.y - line, size.x, size.y);
            case 2: return new Rect(w.At.x - size.x * 0.5f, w.At.y - r - size.y, size.x, size.y);
            case 3: return new Rect(w.At.x - size.x * 0.5f, w.At.y + r, size.x, size.y);
            case 4: return new Rect(w.At.x + r * 0.6f, w.At.y - r * 0.6f - size.y, size.x, size.y);
            case 5: return new Rect(w.At.x - r * 0.6f - size.x, w.At.y - r * 0.6f - size.y, size.x, size.y);
            case 6: return new Rect(w.At.x + r * 0.6f, w.At.y + r * 0.6f, size.x, size.y);
            default: return new Rect(w.At.x - r * 0.6f - size.x, w.At.y + r * 0.6f, size.x, size.y);
        }
    }

    private bool Free(in Want w, int i, int side, Vector2 size, bool symbols) => FreeBox(Box(w, side, size), i, symbols);

    private bool FreeBox(Rect b, int i, bool symbols)
    {
        if (b.x < 0f || b.y < 0f || b.xMax > _width || b.yMax > _height) return false;
        return Hit(_boxCells, _boxes, b, i, true) == 0f && (!symbols || Hit(_symbolCells, _symbols, b, i, true) == 0f);
    }

    /// <summary>How much of a box others cover (square pixels; not number i's own). A pixel of touching does not count. any: the first
    /// one is enough.</summary>
    private static float Hit(Dictionary<(int, int), List<int>> cells, List<Rect> of, Rect b, int i, bool any = false)
    {
        float sum = 0f;
        int x0 = Mathf.FloorToInt(b.x / Cell), x1 = Mathf.FloorToInt(b.xMax / Cell), y0 = Mathf.FloorToInt(b.y / Cell), y1 = Mathf.FloorToInt(b.yMax / Cell);
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                if (cells.TryGetValue((x, y), out List<int> l))
                    foreach (int k in l)
                    {
                        if (k == i) continue;
                        Rect o = of[k];
                        float w = Mathf.Min(b.xMax, o.xMax) - Mathf.Max(b.x, o.x), h = Mathf.Min(b.yMax, o.yMax) - Mathf.Max(b.y, o.y);
                        if (!(w > 1f) || !(h > 1f)) continue;
                        if (any) return 1f;
                        sum += w * h;
                    }
        return sum;
    }

    private void Take(in Want w, int i, Spot s, int side, Vector2 size)
    {
        Rect b = Box(w, side, size);
        s.Side = side;
        s.Off = b.position - w.At;
        s.Size = size;
        if (_boxes[i].width == 0f) _leaders.Add(i);
        Set(i, b);
    }

    private void Set(int i, Rect b)
    {
        if (_boxes[i].width > 0f) Drop(_boxCells, _boxes[i], i);
        _boxes[i] = b;
        Put(_boxCells, b, i);
    }

    private void Put(Dictionary<(int, int), List<int>> cells, Rect b, int i)
    {
        int x0 = Mathf.FloorToInt(b.x / Cell), x1 = Mathf.FloorToInt(b.xMax / Cell), y0 = Mathf.FloorToInt(b.y / Cell), y1 = Mathf.FloorToInt(b.yMax / Cell);
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            {
                if (!cells.TryGetValue((x, y), out List<int> l)) cells[(x, y)] = l = _spare.Count > 0 ? _spare.Pop() : new List<int>();
                l.Add(i);
            }
    }

    private static void Drop(Dictionary<(int, int), List<int>> cells, Rect b, int i)
    {
        int x0 = Mathf.FloorToInt(b.x / Cell), x1 = Mathf.FloorToInt(b.xMax / Cell), y0 = Mathf.FloorToInt(b.y / Cell), y1 = Mathf.FloorToInt(b.yMax / Cell);
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                if (cells.TryGetValue((x, y), out List<int> l)) l.Remove(i);
    }

    private void Empty(Dictionary<(int, int), List<int>> cells)
    {
        foreach (List<int> l in cells.Values) { l.Clear(); _spare.Push(l); }
        cells.Clear();
    }
}
