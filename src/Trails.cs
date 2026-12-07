using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Trails: a fading line behind each ship, submarine, aircraft, land unit and weapon through where the view has drawn it over the
/// last TrailSeconds (weapons: WeaponTrailSeconds, finer steps) of game time - Sensor View's own, not the game's smoke trails (user
/// 2026-11-02: "ingame trail sucks, build your own"); each type has its own switch (options menu). The points are the drawn positions (in fair mode the track's), so a trail shows nothing the view did not.
/// Positions are noted while the view is on whether or not trails are shown, so switching them on shows the recent past at once.
/// </summary>
internal static class Trails
{
    private sealed class Trail
    {
        internal readonly List<Vector3> Pos = new List<Vector3>();
        internal readonly List<double> Time = new List<double>();
        internal double Last;   // game time it was last noted
    }

    private static readonly Dictionary<ObjectBase, Trail> _trails = new Dictionary<ObjectBase, Trail>();
    private static int _pruneFrame;

    internal static void Forget() => _trails.Clear();

    /// <summary>The game moved the world by delta (Relocation): the stored points move with it.</summary>
    internal static void Shift(Vector3 delta)
    {
        foreach (Trail t in _trails.Values)
            for (int i = 0; i < t.Pos.Count; i++) t.Pos[i] += delta;
    }

    private static bool HasTrail(Contact c) =>
        c.Obj != null && !c.IsCountermeasure && !c.IsBuoy && !c.IsMine && !c.IsSurvivor && !c.Dead && !c.Bare;

    /// <summary>Notes this frame's drawn positions and, with Trails on, draws the trails. Opens and closes its own GL.LINES.</summary>
    internal static void Draw(List<Contact> contacts)
    {
        double now = GameTime.missionElapsedTime;
        float unitKeep = Mathf.Max(10f, Plugin.TrailSeconds.Value), maxKeep = unitKeep;   // weapons: their section's own trail length
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (!HasTrail(c)) continue;
            float keep = c.IsWeapon ? WeaponKeep(c) : unitKeep;
            if (keep > maxKeep) maxKeep = keep;
            // about 120 points over the whole trail; a weapon (fast, short trail) every 0.25 game s at most
            double step = Mathf.Max(c.IsWeapon ? 0.25f : 1f, keep / 120f);
            if (!_trails.TryGetValue(c.Obj, out Trail t))
            {
                t = new Trail();
                _trails[c.Obj] = t;
            }
            int n = t.Time.Count;
            if (n > 0 && now < t.Time[n - 1])   // game time went back (a reloaded save)
            {
                t.Pos.Clear();
                t.Time.Clear();
                n = 0;
            }
            if (n == 0 || now - t.Time[n - 1] >= step)
            {
                t.Pos.Add(c.Pos);
                t.Time.Add(now);
            }
            t.Last = now;
            int drop = 0;
            while (drop < t.Time.Count && now - t.Time[drop] > keep) drop++;
            if (drop > 0)
            {
                t.Pos.RemoveRange(0, drop);
                t.Time.RemoveRange(0, drop);
            }
        }
        if (Time.frameCount - _pruneFrame > 600) Prune(now, maxKeep);
        if (!Plugin.TrailsBy.Any || !Features.Ours(Feature.Trails)) return;   // (positions are still noted)

        GL.Begin(GL.LINES);
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (!HasTrail(c) || !_trails.TryGetValue(c.Obj, out Trail t) || t.Pos.Count == 0) continue;
            if (!Plugin.TrailsBy.On(Cats.Of(c.Obj))) continue;
            float keep = c.IsWeapon ? WeaponKeep(c) : unitKeep;
            Color col = c.Color;
            float strength = (c.Live ? 0.5f : 0.3f) * (1f - c.Dim);
            Looks.Trail(Scene.Gl, t.Pos, t.Time, c.Pos, now, keep, col, strength);
            DebugState.Drawn("trail");
        }
        GL.End();
    }

    private static float WeaponKeep(Contact c) => Mathf.Max(5f, LookSettings.WeaponTrailSeconds.Of(Cats.Of(c.Obj)));

    /// <summary>Drops the trails of units gone, destroyed, or not drawn for longer than a trail lasts.</summary>
    private static void Prune(double now, float keep)
    {
        _pruneFrame = Time.frameCount;
        var gone = new List<ObjectBase>();
        foreach (var kv in _trails)
            if (kv.Key == null || kv.Key.IsDestroyed || now - kv.Value.Last > keep || now < kv.Value.Last) gone.Add(kv.Key);
        foreach (ObjectBase k in gone) _trails.Remove(k);
    }
}
