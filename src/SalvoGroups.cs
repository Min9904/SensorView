using System;
using System.Collections.Generic;
using System.Globalization;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>Which missiles of one camera's last picture share a label; each keeps its symbol (user 2026-12-23). Also for its click picker.</summary>
internal sealed class SalvoGroups
{
    internal static readonly SalvoGroups Main = new SalvoGroups();   // (a camera view has its own: SensorViewCameraView.Salvos)

    private const float SplitScale = 1.25f, CloseJoinScale = 1.12f;
    private const float JoinCourse = 0.990268f, SplitCourse = 0.978148f;   // cosines of 8 and 12 degrees
    private const float CloseUnits = 0.08f * Runner.UnitsPerNm;

    internal struct Plot
    {
        internal ObjectBase Obj;
        internal string Name, Ammo, CountedLine, SourceLine;
        internal RelationsState Rel;
        internal bool Own, LabelPlaced;
        internal Taskforce Side;
        internal Vector3 Pos, Screen, Course, CourseOrigin;
        internal int Leader, Count, Next, LabelLine, NameAt;
    }

    private sealed class Picture
    {
        internal readonly List<Plot> Plots = new List<Plot>();
        internal readonly Dictionary<ObjectBase, int> Index = new Dictionary<ObjectBase, int>();

        internal void Clear() { Plots.Clear(); Index.Clear(); }
    }

    private Picture _picture = new Picture(), _previous = new Picture();
    // Store only leaders in the grid. A dense salvo takes one bucket entry, regardless of its number of members.
    private readonly Dictionary<(int x, int y, string name, RelationsState rel, bool own, Taskforce side, string ammo), int> _heads
        = new Dictionary<(int, int, string, RelationsState, bool, Taskforce, string), int>();
    private Camera _camera;
    private Plugin.VisibilityMode _mode;
    private float _radius;

    internal IReadOnlyList<Plot> Plots => _picture.Plots;

    internal void Clear()
    {
        if (ReferenceEquals(_camera, null)) return;
        _picture.Clear();
        _previous.Clear();
        _heads.Clear();
        _camera = null;
    }

    internal void Shift(Vector3 delta)
    {
        // Screen points still match the last picture. Move the stored plots used for course and spacing.
        for (int i = 0; i < _picture.Plots.Count; i++)
        {
            Plot p = _picture.Plots[i];
            p.Pos += delta;
            p.CourseOrigin += delta;
            _picture.Plots[i] = p;
        }
    }

    internal bool TryGet(ObjectBase obj, out Plot plot)
    {
        if (_picture.Index.Count != 0 && obj is WeaponBase && obj != null && _picture.Index.TryGetValue(obj, out int i))
        {
            plot = _picture.Plots[i];
            return true;
        }
        plot = default;
        return false;
    }

    internal bool IsMember(ObjectBase obj) => TryGet(obj, out Plot p) && p.Count == 0;

    /// <summary>Where the label of a group goes (pixels, from the bottom left): at the right of all of them, level with their middle.</summary>
    internal Vector3 LabelPlace(in Plot leader)
    {
        if (leader.Count <= 1) return leader.Screen;
        int number = _picture.Index[leader.Obj];
        float right = float.MinValue, sum = 0f;
        int n = 0;
        foreach (Plot p in _picture.Plots)
        {
            if (p.Leader != number) continue;
            right = Mathf.Max(right, p.Screen.x);
            sum += p.Screen.y;
            n++;
        }
        return n == 0 ? leader.Screen : new Vector3(right, sum / n, leader.Screen.z);
    }

    internal bool Matches(Camera cam) => _camera == cam && _mode == Plugin.Visibility.Value;

    internal void PlaceLabel(ObjectBase obj)
    {
        int i = _picture.Index[obj];
        Plot p = _picture.Plots[i];
        p.LabelPlaced = true;
        _picture.Plots[i] = p;
    }

    internal void Build(Camera cam, List<Contact> contacts)
    {
        // (a map that shows everything: "symbols and vector should not collapse into one, only label do", user 2026-12-22 - LabelField does that)
        if (Views.Now != null && Views.Now.EveryLabel || !Plugin.GroupSalvos.Value || !Features.Ours(Feature.Symbols) || !Features.Ours(Feature.Labels) || !Plugin.LabelsBy.Any)
        {
            Clear();
            return;
        }
        float radius = Plugin.SalvoRadiusPixels.Value;
        if (_camera != cam || _mode != Plugin.Visibility.Value || _radius != radius) Clear();
        _camera = cam;
        _mode = Plugin.Visibility.Value;
        _radius = radius;
        (_picture, _previous) = (_previous, _picture);
        _picture.Clear();
        _heads.Clear();
        bool all = _mode == Plugin.VisibilityMode.Everything;
        Rect viewport = cam.pixelRect;
        float near = cam.nearClipPlane, far = cam.farClipPlane;
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            // Keep focus contacts separate. Match ClickPick's fair limit: following an estimate would expose the true spot.
            if (!c.IsWeapon || !(c.Obj is WeaponBase m) || c.Bare || c.LabelOnly || c.Dead || !c.Live || !c.Identified || c.Selected || c.Obj == Runner.Spectated
                || (!all && !c.Own && (c.Place != 0 || c.Ring)) || !Plugin.LabelsBy.On(Cats.Of(m)) || !Scene.ContactSymbolShown(c)) continue;
            Vector3 screen = cam.WorldToScreenPoint(c.Pos);
            if (screen.z < near || screen.z > far || !viewport.Contains(screen) || !FindName(c, out int line, out int nameAt)) continue;

            var p = new Plot
            {
                Obj = m, Name = Runner.Title(c.Line1), Rel = c.Rel, Own = c.Own,
                Side = all ? m._taskforce : null, Ammo = all ? m._ap?._ammunitionFileName : null,
                Pos = c.Pos, Screen = screen, CourseOrigin = c.Pos, LabelLine = line, NameAt = nameAt, Leader = -1,
            };
            if (all || c.Own) p.Course = c.Vel.normalized;
            else if (_previous.Index.TryGetValue(m, out int oldIndex))
            {
                Plot old = _previous.Plots[oldIndex];
                // Compare only what this view plotted. Vehicle velocity can use the missile's actual velocity in fair mode.
                Vector3 movement = c.Pos - old.CourseOrigin;
                if (movement.sqrMagnitude >= 0.01f) p.Course = movement.normalized;
                else { p.Course = old.Course; p.CourseOrigin = old.CourseOrigin; }
            }
            if (_picture.Index.TryAdd(m, _picture.Plots.Count)) _picture.Plots.Add(p);
        }

        // Give previous group leaders first choice, then attach members in display order. The leader must still be visible.
        for (int i = 0; i < _previous.Plots.Count; i++)
        {
            Plot old = _previous.Plots[i];
            if (old.Count > 1 && _picture.Index.TryGetValue(old.Obj, out int index)) Attach(index);
        }
        for (int i = 0; i < _picture.Plots.Count; i++)
            if (_picture.Plots[i].Leader < 0) Attach(i);
        for (int i = 0; i < _picture.Plots.Count; i++)
        {
            Plot p = _picture.Plots[i];
            if (p.Count <= 1) continue;
            p.SourceLine = Runner.Lines[p.LabelLine].text;
            if (_previous.Index.TryGetValue(p.Obj, out int oldIndex))
            {
                Plot old = _previous.Plots[oldIndex];
                if (old.Count == p.Count && old.SourceLine == p.SourceLine && old.NameAt == p.NameAt)
                    p.CountedLine = old.CountedLine;
            }
            if (p.CountedLine == null)
                p.CountedLine = p.SourceLine.Insert(p.NameAt, p.Count.ToString(CultureInfo.InvariantCulture) + "× ");
            _picture.Plots[i] = p;
        }
        _previous.Clear();
    }

    private static bool FindName(Contact c, out int line, out int at)
    {
        // A custom layout or extension can omit the type name. Only count names the normal label would expose.
        if (!string.IsNullOrEmpty(c.Line1))
            for (int i = c.LineStart; i < c.LineStart + c.LineCount; i++)
            {
                if (Runner.Lines.Kinds[i] != "name") continue;
                int start = Runner.Lines[i].text?.IndexOf(c.Line1, StringComparison.Ordinal) ?? -1;
                if (start >= 0) { line = i; at = start; return true; }
            }
        line = at = -1;
        return false;
    }

    private void Attach(int index)
    {
        List<Plot> plots = _picture.Plots;
        Plot p = plots[index];
        float split = _radius * SplitScale;
        int x = Mathf.FloorToInt(p.Screen.x / split), y = Mathf.FloorToInt(p.Screen.y / split);
        var key = (x, y, p.Name, p.Rel, p.Own, p.Side, p.Ammo);
        int leader = -1;
        float nearest = split * split;
        if (_previous.Index.TryGetValue(p.Obj, out int oldIndex))
        {
            Plot old = _previous.Plots[oldIndex];
            ObjectBase oldLeader = _previous.Plots[old.Leader].Obj;
            if (old.Leader != oldIndex && _picture.Index.TryGetValue(oldLeader, out int j))
            {
                Plot q = plots[j];
                if (q.Leader == j && (p.Name, p.Rel, p.Own, p.Side, p.Ammo) == (q.Name, q.Rel, q.Own, q.Side, q.Ammo)
                    && ((Vector2)(p.Screen - q.Screen)).sqrMagnitude <= nearest && Vector3.Dot(p.Course, q.Course) >= SplitCourse)
                    leader = j;
            }
        }
        if (leader < 0 && p.Course.sqrMagnitude > 0f)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!_heads.TryGetValue((x + dx, y + dy, p.Name, p.Rel, p.Own, p.Side, p.Ammo), out int j)) continue;
                for (; j >= 0; j = plots[j].Next)
                {
                    Plot q = plots[j];
                    float d = ((Vector2)(p.Screen - q.Screen)).sqrMagnitude;
                    if (d >= nearest || Vector3.Dot(p.Course, q.Course) < JoinCourse) continue;
                    // Close formation at sea can join slightly sooner. The screen limit still lets zoom split it.
                    float join = (p.Pos - q.Pos).sqrMagnitude <= CloseUnits * CloseUnits ? _radius * CloseJoinScale : _radius;
                    if (d > join * join) continue;
                    leader = j;
                    nearest = d;
                }
            }
        }
        if (leader < 0)
        {
            p.Leader = index;
            p.Count = 1;
            if (p.Course.sqrMagnitude > 0f)
            {
                p.Next = _heads.TryGetValue(key, out int head) ? head : -1;
                _heads[key] = index;
            }
        }
        else
        {
            p.Leader = leader;
            Plot q = plots[leader];
            q.Count++;
            plots[leader] = q;
        }
        plots[index] = p;
    }
}
