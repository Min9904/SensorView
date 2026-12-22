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
        // for the after-trail (to-do 123): how it was last drawn, and when (real seconds)
        internal float SeenReal, Keep;
        internal Color Col;
        internal Cat Cat;
        internal int DrawnFrame = -1;
        internal bool Own;
    }

    /// <summary>Real seconds a trail stays (fading out) after its unit or weapon is destroyed or gone (to-do 123, user 2026-12-15:
    /// "trail should exist briefly 5s after main thing was destroyed").</summary>
    private const float AfterSeconds = 5f;

    /// <summary>Noisemakers and sea decoys get trails too (to-do 123); chaff, buoys, mines and survivors do not.</summary>
    private static bool TrailedCountermeasure(Contact c) =>
        c.IsCountermeasure && c.Obj != null && Scene.KindOfCm(c.Obj) is Scene.CmKind k && (k == Scene.CmKind.Noisemaker || k == Scene.CmKind.SeaDecoy);

    private static readonly Dictionary<ObjectBase, Trail> _trails = new Dictionary<ObjectBase, Trail>();
    private static int _pruneFrame;

    internal static void Forget() => _trails.Clear();

    /// <summary>Drops every trail that is not your side's (Runner.DropLooserMode).</summary>
    internal static void ForgetOthers()
    {
        var gone = new List<ObjectBase>();
        foreach (ObjectBase o in _trails.Keys) if (o == null || o._taskforce != Globals._playerTaskforce) gone.Add(o);
        foreach (ObjectBase o in gone) _trails.Remove(o);
    }

    /// <summary>The game moved the world by delta (Relocation): the stored points move with it.</summary>
    internal static void Shift(Vector3 delta)
    {
        foreach (Trail t in _trails.Values)
            for (int i = 0; i < t.Pos.Count; i++) t.Pos[i] += delta;
    }

    private static bool HasTrail(Contact c) =>
        c.Obj != null && (!c.IsCountermeasure || TrailedCountermeasure(c)) && !c.IsBuoy && !c.IsMine && !c.IsSurvivor && !c.Dead && !c.Bare && !c.LabelOnly && !c.Ring && !c.NoTrail;

    /// <summary>Notes this frame's drawn positions (once a frame, whoever draws them: Runner.LateUpdate).</summary>
    internal static void Note(List<Contact> contacts)
    {
        double now = GameTime.missionElapsedTime;
        float unitKeep = Mathf.Max(10f, Plugin.TrailSeconds.Value), maxKeep = unitKeep;   // weapons: their section's own trail length
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            // an estimated position (yellow ring) jumps from estimate to estimate: no trail, and the old one is dropped so a later
            // fix starts a new trail instead of joining the jumps with long straight lines (user 2026-12-17)
            if ((c.Ring || c.NoTrail) && c.Obj != null) { _trails.Remove(c.Obj); continue; }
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
    }

    private static readonly List<Vector3> _onSea = new List<Vector3>();

    /// <summary>A trail's points; on the sea for another side's in a map without heights (Views.Flat).</summary>
    private static List<Vector3> Points(Trail t, bool own)
    {
        if (own || !Views.Flat) return t.Pos;
        _onSea.Clear();
        foreach (Vector3 p in t.Pos) _onSea.Add(new Vector3(p.x, 0f, p.z));
        return _onSea;
    }

    /// <summary>Draws the trails (with Trails on). Opens and closes its own GL.LINES.</summary>
    internal static void Draw(List<Contact> contacts)
    {
        double now = GameTime.missionElapsedTime;
        float unitKeep = Mathf.Max(10f, Plugin.TrailSeconds.Value);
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
            t.Own = c.Own;
            Looks.Trail(Scene.Gl, Points(t, c.Own), t.Time, c.Pos, now, keep, col, strength);
            DebugState.Drawn("trail");
            t.SeenReal = Time.unscaledTime;
            t.Keep = keep;
            t.Col = col;
            t.Cat = Cats.Of(c.Obj);
            t.DrawnFrame = Time.frameCount;
        }
        // after-trails: a trail drawn until its unit or weapon was destroyed / removed stays AfterSeconds, fading out
        float real = Time.unscaledTime;
        foreach (var kv in _trails)
        {
            Trail t = kv.Value;
            if (t.DrawnFrame < 0 || t.DrawnFrame == Time.frameCount || t.Pos.Count < 2) continue;
            if (!(kv.Key == null || kv.Key.IsDestroyed)) continue;   // (alive but not drawn now: filtered or out of view - nothing)
            float age = real - t.SeenReal;
            if (age >= AfterSeconds || !Plugin.TrailsBy.On(t.Cat)) continue;
            List<Vector3> pts = Points(t, t.Own);
            Looks.Trail(Scene.Gl, pts, t.Time, pts[pts.Count - 1], now, t.Keep, t.Col, 0.5f * (1f - age / AfterSeconds));
            DebugState.Drawn("trail.after");
        }
        GL.End();
    }

    private static float WeaponKeep(Contact c) => Mathf.Max(5f, LookSettings.WeaponTrailSeconds.Of(Cats.Of(c.Obj)));

    /// <summary>Drops the trails of units gone, destroyed, or not drawn for longer than a trail lasts.</summary>
    private static void Prune(double now, float keep)
    {
        _pruneFrame = Time.frameCount;
        var gone = new List<ObjectBase>();
        float real = Time.unscaledTime;
        foreach (var kv in _trails)
        {
            bool ended = kv.Key == null || kv.Key.IsDestroyed;
            // an ended one is kept for its after-trail (AfterSeconds real seconds)
            if ((ended && real - kv.Value.SeenReal > AfterSeconds + 1f) || (!ended && now - kv.Value.Last > keep) || now < kv.Value.Last) gone.Add(kv.Key);
        }
        foreach (ObjectBase k in gone) _trails.Remove(k);
    }
}
