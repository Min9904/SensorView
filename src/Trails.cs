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
        internal bool Own, High;
        internal readonly Dictionary<object, float> Room = new Dictionary<object, float>(2);   // by picture (the main view: Main): how much of its length it has, 1 = all
    }

    // ---- many at once (to-do 148, user 2026-12-23: "maybe it goes out faster the denser there is") ----

    internal static float CrowdCell = 56f;     // pixels
    internal static float Crowd = 4f;            // so many side by side keep their whole length
    private static readonly object Main = new object();
    private static readonly Dictionary<object, int> _thinnedAt = new Dictionary<object, int>();
    private static readonly Dictionary<(int, int), int> _cells = new Dictionary<(int, int), int>();
    private static readonly HashSet<(int, int)> _seen = new HashSet<(int, int)>();
    private static readonly List<(Trail t, int from, int to)> _tracks = new List<(Trail, int, int)>();
    private static readonly List<(int, int)> _path = new List<(int, int)>();

    /// <summary>
    /// How much room each trail has in this picture. The screen in squares: how many trails cross each, and for a trail the mean over the squares it crosses. Up to Crowd (four) a square: all of
    /// its length; n: Crowd / n of what it has flown. Counted by the whole trail, not the shortened one, or it would swing. A few times a second, eased in between.
    /// </summary>
    private static void MakeRoom(List<Contact> contacts, Camera cam, object picture)
    {
        bool thin = M.TrailsThin.Value && cam != null;
        if (_thinnedAt.TryGetValue(picture, out int last) && Time.frameCount - last < 8 && Time.frameCount >= last) return;
        if (_thinnedAt.Count > 16) _thinnedAt.Clear();
        _thinnedAt[picture] = Time.frameCount;
        _cells.Clear(); _tracks.Clear(); _path.Clear();
        for (int i = 0; i < contacts.Count && thin; i++)
        {
            Contact c = contacts[i];
            if (!HasTrail(c) || !_trails.TryGetValue(c.Obj, out Trail t) || t.Pos.Count == 0 || !Plugin.TrailsBy.On(Cats.Of(c.Obj))) continue;
            int from = _path.Count;
            _seen.Clear();
            int step = Mathf.Max(1, t.Pos.Count / 40);
            for (int k = 0; k <= t.Pos.Count; k += step)
            {
                Vector3 p = cam.WorldToScreenPoint(k < t.Pos.Count ? t.Pos[k] : c.Pos);
                if (p.z <= 0f || p.x < 0f || p.y < 0f || p.x > cam.pixelWidth || p.y > cam.pixelHeight) continue;
                var cell = ((int)(p.x / CrowdCell), (int)(p.y / CrowdCell));
                if (!_seen.Add(cell)) continue;
                _path.Add(cell);
                _cells[cell] = _cells.TryGetValue(cell, out int n) ? n + 1 : 1;
            }
            _tracks.Add((t, from, _path.Count));
        }
        foreach (var (t, from, to) in _tracks)
        {
            float sum = 0f;
            for (int k = from; k < to; k++) sum += _cells[_path[k]];
            float n = to > from ? sum / (to - from) : 0f, want = n <= Crowd ? 1f : Mathf.Max(0.06f, Crowd / n);
            t.Room[picture] = t.Room.TryGetValue(picture, out float now) ? Mathf.Lerp(now, want, 0.35f) : want;
        }
        if (!thin) foreach (Trail t in _trails.Values) t.Room.Clear();
    }

    private static float RoomOf(Trail t, object picture) => t.Room.TryGetValue(picture, out float r) ? r : 1f;

    /// <summary>Real seconds a trail stays (fading out) after its unit or weapon is destroyed or gone (to-do 123, user 2026-12-15:
    /// "trail should exist briefly 5s after main thing was destroyed").</summary>
    internal static float AfterSeconds = 5f;

    /// <summary>Noisemakers and sea decoys get trails too (to-do 123); chaff, buoys, mines and survivors do not.</summary>
    private static bool TrailedCountermeasure(Contact c) =>
        c.IsCountermeasure && c.Obj != null && Scene.KindOfCm(c.Obj) is Scene.CmKind k && k != Scene.CmKind.Chaff;

    private static readonly Dictionary<ObjectBase, Trail> _trails = new Dictionary<ObjectBase, Trail>();
    private static int _pruneFrame;

    internal static void Forget() { _trails.Clear(); _thinnedAt.Clear(); }

    /// <summary>Drops every trail that is not your side's (Runner.DropLooserMode: the mode changed).</summary>
    internal static void ForgetOthers()
    {
        var gone = new List<ObjectBase>();
        foreach (ObjectBase o in _trails.Keys) if (o == null || o._taskforce != Globals._playerTaskforce) gone.Add(o);
        foreach (ObjectBase o in gone) _trails.Remove(o);
    }

    /// <summary>A contact drawn at a made-up height is at its measured one from now on (or the other way): its trail goes with it, or a tall line would join the two.</summary>
    internal static void Level(ObjectBase o, float height)
    {
        if (!_trails.TryGetValue(o, out Trail t)) return;
        for (int i = 0; i < t.Pos.Count; i++) { Vector3 p = t.Pos[i]; p.y = height; t.Pos[i] = p; }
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
        if (own || t.High || !Views.Flat) return t.Pos;
        _onSea.Clear();
        foreach (Vector3 p in t.Pos) _onSea.Add(new Vector3(p.x, 0f, p.z));
        return _onSea;
    }

    /// <summary>Draws the trails (with Trails on). Opens and closes its own GL.LINES.</summary>
    internal static void Draw(List<Contact> contacts, Camera cam)
    {
        double now = GameTime.missionElapsedTime;
        float unitKeep = Mathf.Max(10f, Plugin.TrailSeconds.Value);
        if (!Plugin.TrailsBy.Any || !Features.Ours(Feature.Trails)) return;   // (positions are still noted)
        object picture = (object)Views.Now ?? Main;
        MakeRoom(contacts, cam, picture);

        GL.Begin(GL.LINES);
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (!HasTrail(c) || !_trails.TryGetValue(c.Obj, out Trail t) || t.Pos.Count == 0) continue;
            if (!Plugin.TrailsBy.On(Cats.Of(c.Obj))) continue;
            float keep = c.IsWeapon ? WeaponKeep(c) : unitKeep;
            Color col = c.Color;
            float room = RoomOf(t, picture);
            // (of the length it has now: a rocket flies for seconds, the setting is a minute)
            if (room < 1f) keep = Mathf.Max(0.4f, Mathf.Min(keep, (float)(now - t.Time[0])) * room);
            float strength = (c.Live ? 0.5f : 0.3f) * (1f - c.Dim) * Mathf.Lerp(0.6f, 1f, room);
            t.Own = c.Own;
            // (one whose height the game's map prints is drawn up there, and so is the way it came, user 2026-12-23: "why is enemy trail starting from bottom")
            t.High = !c.Own && (ViewRules.Heights == ViewRules.HeightRule.True || ViewRules.Heights == ViewRules.HeightRule.Measured && Views.KnownHeight(c.Obj, out _));
            // (on a map without heights another side's trail is its way over the sea: it ends under the contact, not up at it)
            Vector3 end = !c.Own && !t.High && Views.Flat ? new Vector3(c.Pos.x, 0f, c.Pos.z) : c.Pos;
            Looks.Trail(Scene.Gl, Points(t, c.Own), t.Time, end, now, keep, col, strength);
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
            float age = real - t.SeenReal, after = AfterSeconds * Mathf.Lerp(0.15f, 1f, RoomOf(t, picture));   // (many rockets that end together leave no wall of trails)
            if (age >= after || !Plugin.TrailsBy.On(t.Cat)) continue;
            List<Vector3> pts = Points(t, t.Own);
            Looks.Trail(Scene.Gl, pts, t.Time, pts[pts.Count - 1], now, t.Keep, t.Col, 0.5f * (1f - age / after) * Mathf.Lerp(0.6f, 1f, RoomOf(t, picture)));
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
