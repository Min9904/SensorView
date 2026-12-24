using System;
using System.Collections.Generic;
using System.Diagnostics;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The questions the view asks about guidance (extension API 4, to-do 74 stage 3; user's example: "a mod making SARH illuminate only
/// at terminal"). Each is asked of the running modules that answer it (SensorViewModule.IsLighting / Illuminator / SeekerTracking /
/// GuidanceState / DatalinkOnly), in load order, first non-null answer wins; with none, Sensor View's own answer: the game's state,
/// and ExtendedGuidance's through its glue (EgStatus, Scene.EgIlluminator / EgLink) - the built-in provider, asked last. Answers are
/// cached for the frame. The draw sites keep every fair-mode rule: a provider says what is true, the view what may be seen.
/// Also the display filter (Filter): cosmetic changes to a shape just before it is drawn.
/// </summary>
internal static class Truth
{
    private static int _frame = -1;
    private static readonly Dictionary<(SensorSystemRadar, ObjectBase), bool?> _lighting = new Dictionary<(SensorSystemRadar, ObjectBase), bool?>();
    private static readonly Dictionary<WeaponBase, string> _guidance = new Dictionary<WeaponBase, string>();
    private static readonly Dictionary<WeaponBase, bool?> _tracking = new Dictionary<WeaponBase, bool?>();
    private static readonly Dictionary<WeaponBase, (bool? answer, SensorSystemRadar radar, ObjectBase target)> _illum =
        new Dictionary<WeaponBase, (bool?, SensorSystemRadar, ObjectBase)>();
    private static readonly Dictionary<SensorSystemRadar, bool?> _datalink = new Dictionary<SensorSystemRadar, bool?>();

    private static void NewFrame()
    {
        if (_frame == Time.frameCount) return;
        _frame = Time.frameCount;
        _lighting.Clear();
        _guidance.Clear();
        _tracking.Clear();
        _illum.Clear();
        _datalink.Clear();
        _notch.Clear();
        _look.Clear();
    }

    private static bool Asking(Func<Extensions.Entry, bool> wants) => Extensions.Active && Extensions.AnyWants(wants);

    /// <summary>A provider's answer whether the radar lights the target now; null = none (the view's own rule decides).</summary>
    internal static bool? Lighting(SensorSystemRadar radar, ObjectBase target)
    {
        if (radar == null || target == null || !Asking(e => e.WantsLighting)) return null;
        NewFrame();
        var key = (radar, target);
        if (_lighting.TryGetValue(key, out bool? v)) return v;
        v = null;
        foreach (Extensions.Entry e in Extensions.All)
        {
            if (!e.WantsLighting || !e.Runs) continue;
            long t0 = Stopwatch.GetTimestamp();
            try { v = e.Module.IsLighting(radar, target); }
            catch (Exception ex) { Extensions.FailEntry(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (v.HasValue) break;
        }
        _lighting[key] = v;
        return v;
    }

    /// <summary>The weapon's guidance state line: a provider's, else ExtendedGuidance's (EgStatus.Of), else null.</summary>
    internal static string GuidanceState(WeaponBase w)
    {
        if (w == null) return null;
        if (!Asking(e => e.WantsGuidance)) return null;
        NewFrame();
        if (_guidance.TryGetValue(w, out string v)) return v;
        v = null;
        foreach (Extensions.Entry e in Extensions.All)
        {
            if (!e.WantsGuidance || !e.Runs) continue;
            long t0 = Stopwatch.GetTimestamp();
            try { v = e.Module.GuidanceState(w); }
            catch (Exception ex) { Extensions.FailEntry(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (v != null) break;
        }
        _guidance[w] = v;
        return v;
    }

    /// <summary>The symbol an addon gives for the guidance state it answered (API 11); '\0': none, the word stands there.</summary>
    internal static char GuidanceSymbol(WeaponBase w, string state)
    {
        foreach (Extensions.Entry e in Extensions.All)
        {
            if (!e.WantsSymbol || !e.Runs) continue;
            long t0 = Stopwatch.GetTimestamp();
            string outline = null;
            try { outline = e.Module.GuidanceSymbol(w, state); }
            catch (Exception ex) { Extensions.FailEntry(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (outline != null) return LabelSymbols.Own(outline);
        }
        return '\0';
    }

    /// <summary>
    /// The seeker is not tracking now (coasting, memory, reacquiring, lost): a provider's answer, else the guidance state's own
    /// "what / why" form (EgStatus.NotTracking). False when nothing says so.
    /// </summary>
    internal static bool NotTracking(WeaponBase w)
    {
        if (w == null) return false;
        if (Asking(e => e.WantsTracking))
        {
            NewFrame();
            if (!_tracking.TryGetValue(w, out bool? v))
            {
                v = null;
                foreach (Extensions.Entry e in Extensions.All)
                {
                    if (!e.WantsTracking || !e.Runs) continue;
                    long t0 = Stopwatch.GetTimestamp();
                    try { v = e.Module.SeekerTracking(w); }
                    catch (Exception ex) { Extensions.FailEntry(e, ex); }
                    e.Ticks += Stopwatch.GetTimestamp() - t0;
                    if (v.HasValue) break;
                }
                _tracking[w] = v;
            }
            if (v.HasValue) return !v.Value;
        }
        return false;
    }

    /// <summary>The radar illuminating this missile and its target: a provider's (false = none), else ExtendedGuidance's.</summary>
    internal static SensorSystemRadar Illuminator(WeaponBase w, out ObjectBase target)
    {
        target = null;
        if (w == null) return null;
        if (Asking(e => e.WantsIlluminator))
        {
            NewFrame();
            if (!_illum.TryGetValue(w, out var c))
            {
                c = (null, null, null);
                foreach (Extensions.Entry e in Extensions.All)
                {
                    if (!e.WantsIlluminator || !e.Runs) continue;
                    long t0 = Stopwatch.GetTimestamp();
                    try
                    {
                        bool? a = e.Module.Illuminator(w, out SensorSystemRadar r, out ObjectBase t);
                        if (a.HasValue) c = (a, r, t);
                    }
                    catch (Exception ex) { Extensions.FailEntry(e, ex); }
                    e.Ticks += Stopwatch.GetTimestamp() - t0;
                    if (c.answer.HasValue) break;
                }
                _illum[w] = c;
            }
            if (c.answer == true) { target = c.target; return c.radar; }
            if (c.answer == false) return null;
        }
        return null;
    }

    /// <summary>A provider's answer whether the radar only carries a datalink (no beam on targets); null = the view's own rule.</summary>
    internal static bool? DatalinkOnly(SensorSystem radar)
    {
        if (!(radar is SensorSystemRadar r) || !Asking(e => e.WantsDatalink)) return null;
        NewFrame();
        if (_datalink.TryGetValue(r, out bool? v)) return v;
        v = null;
        foreach (Extensions.Entry e in Extensions.All)
        {
            if (!e.WantsDatalink || !e.Runs) continue;
            long t0 = Stopwatch.GetTimestamp();
            try { v = e.Module.DatalinkOnly(r); }
            catch (Exception ex) { Extensions.FailEntry(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (v.HasValue) break;
        }
        _datalink[r] = v;
        return v;
    }

    // ---- API 8 ----

    private static readonly Dictionary<WeaponBase, (bool on, ObjectBase target)> _notch = new Dictionary<WeaponBase, (bool, ObjectBase)>();
    private static readonly Dictionary<ObjectBase, float> _notchedUnits = new Dictionary<ObjectBase, float>();
    private static readonly Dictionary<WeaponBase, (bool on, Vector3 dir, float deg)> _look = new Dictionary<WeaponBase, (bool, Vector3, float)>();

    /// <summary>First answer of the modules that want it (load order), timed per module; default when none answers.</summary>
    private static T Ask<T>(Func<Extensions.Entry, bool> wants, Func<SensorViewModule, T> call, Func<T, bool> answered)
    {
        T v = default;
        foreach (Extensions.Entry e in Extensions.All)
        {
            if (!wants(e) || !e.Runs) continue;
            long t0 = Stopwatch.GetTimestamp();
            try { v = call(e.Module); }
            catch (Exception ex) { Extensions.FailEntry(e, ex); v = default; }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (answered(v)) return v;
        }
        return default;
    }

    // ---- API 14: decoys that fly, lasers, empty carriers, steered launches ----

    private static readonly Dictionary<WeaponBase, bool> _flying = new Dictionary<WeaponBase, bool>();
    private static readonly Dictionary<string, bool> _laser = new Dictionary<string, bool>();
    private static int _flyingFrame = -1, _laserModules = -1;

    /// <summary>A decoy that flies by itself, whatever the game's object is (SensorViewModule.FlyingDecoy).</summary>
    internal static bool FlyingDecoy(WeaponBase w)
    {
        if (w == null || !Asking(e => e.WantsDecoy)) return false;
        if (_flyingFrame != Time.frameCount) { _flyingFrame = Time.frameCount; _flying.Clear(); }
        if (!_flying.TryGetValue(w, out bool v)) _flying[w] = v = Ask(e => e.WantsDecoy, m => m.FlyingDecoy(w), x => x.HasValue) == true;
        return v;
    }

    /// <summary>Rounds that are a laser's (SensorViewModule.LaserRounds), asked once for each kind of ammunition.</summary>
    internal static bool LaserRounds(AmmunitionParameters ap)
    {
        if (ap?._ammunitionFileName == null || !Asking(e => e.WantsLaser)) return false;
        int modules = 0;
        foreach (Extensions.Entry e in Extensions.All) if (e.WantsLaser && e.Runs) modules++;
        if (modules != _laserModules) { _laserModules = modules; _laser.Clear(); }   // (one was switched on or off)
        if (!_laser.TryGetValue(ap._ammunitionFileName, out bool v)) _laser[ap._ammunitionFileName] = v = Ask(e => e.WantsLaser, m => m.LaserRounds(ap), x => x.HasValue) == true;
        return v;
    }

    internal static bool SpentCarrier(WeaponBase w) => w != null && Asking(e => e.WantsSpent) && Ask(e => e.WantsSpent, m => m.SpentCarrier(w), x => x.HasValue) == true;

    internal static SensorViewLaunch LaunchControl(AmmunitionParameters ap) => ap != null && Asking(e => e.WantsLaunch) ? Ask(e => e.WantsLaunch, m => m.LaunchControl(ap), x => x != null) : null;

    /// <summary>The colour of a guidance state line, from the module that knows it; default (the label's colour) otherwise.</summary>
    internal static Color GuidanceColour(WeaponBase w, string state)
    {
        if (w == null || state == null || !Asking(e => e.WantsColour)) return default;
        Color? c = Ask(e => e.WantsColour, m => m.GuidanceColour(w, state), x => x.HasValue);
        return c ?? default;
    }

    /// <summary>
    /// The seeker has a target in its Doppler notch (once a frame per weapon). The target is remembered as "notching" for 0.6 real s
    /// for the label flag and SensorViewInfo.Notching - only for your own missiles or with Everything shown (fair mode).
    /// </summary>
    internal static bool Notched(WeaponBase w, out ObjectBase target)
    {
        target = null;
        if (w == null || !Asking(e => e.WantsNotch)) return false;
        NewFrame();
        if (!_notch.TryGetValue(w, out var c))
        {
            ObjectBase t = null;
            bool? a = Ask(e => e.WantsNotch, m => { bool? r = m.Notching(w, out ObjectBase x); t = x; return r; }, x => x.HasValue);
            c = (a == true && t != null, a == true ? t : null);
            _notch[w] = c;
            if (c.on && (ViewRules.Systems || w._taskforce == Globals._playerTaskforce))
            {
                if (_notchedUnits.Count > 200) _notchedUnits.Clear();
                _notchedUnits[c.target] = Time.unscaledTime;
            }
        }
        target = c.target;
        return c.on;
    }

    internal static bool NotchingNow(ObjectBase o) => o != null && _notchedUnits.TryGetValue(o, out float t) && Time.unscaledTime - t < 0.6f;

    /// <summary>Where a searching seeker looks now and how wide its beam is (degrees), from the module that knows.</summary>
    internal static bool SeekerLook(WeaponBase w, out Vector3 dir, out float beamDeg)
    {
        dir = default;
        beamDeg = 0f;
        if (w == null || !Asking(e => e.WantsLook)) return false;
        NewFrame();
        if (!_look.TryGetValue(w, out var c))
        {
            Vector3 d = default;
            float b = 0f;
            bool? a = Ask(e => e.WantsLook, m => { bool? r = m.SeekerLook(w, out Vector3 x, out float y); d = x; b = y; return r; }, x => x.HasValue);
            c = (a == true, d, b);
            _look[w] = c;
        }
        dir = c.dir;
        beamDeg = c.deg;
        return c.on;
    }

    /// <summary>Why the seeker has lost its track now, from the module that knows; null while tracking or unknown.</summary>
    internal static string LossCause(WeaponBase w) =>
        w == null || !Asking(e => e.WantsCause) ? null : Ask(e => e.WantsCause, m => m.LossCause(w), x => x != null);

    /// <summary>A chaff cloud's strength and spread (metres) from the module that models it; false = none (the view's estimate).</summary>
    internal static bool ChaffState(WeaponBase chaff, float age, out float strength, out float spreadM)
    {
        strength = 0f;
        spreadM = 0f;
        if (chaff == null || !Asking(e => e.WantsChaff)) return false;
        float s = 0f, r = 0f;
        bool? a = Ask(e => e.WantsChaff, m => { bool? x = m.ChaffState(chaff, age, out float y, out float z); s = y; r = z; return x; }, x => x.HasValue);
        if (a != true) return false;
        strength = s;
        spreadM = r;
        return true;
    }

    // ---- display filters ----

    private static readonly SensorViewShape _shape = new SensorViewShape();

    /// <summary>
    /// Runs the display filters on a shape about to be drawn; false = a filter hid it. col / opacity come back as the filters left
    /// them. Nothing is asked (and nothing allocated) while no running module filters.
    /// </summary>
    internal static bool Filter(SensorViewShapeKind kind, ObjectBase from, WeaponBase weapon, ObjectBase target, SensorSystem radar,
                                ref Color col, ref float opacity)
    {
        if (DebugState.Recording) DebugState.Shape(kind, from, weapon, target, radar, col, opacity);
        bool filters = Asking(e => e.WantsFilter), sections = kind <= SensorViewShapeKind.ReceiveCone && Asking(e => e.WantsSection);
        if (!filters && !sections) return true;
        _shape.Kind = kind;
        _shape.From = from;
        _shape.Weapon = weapon;
        _shape.Target = target;
        _shape.Radar = radar;
        _shape.Color = col;
        _shape.Opacity = opacity;
        _shape.Hidden = false;
        if (sections) Section();
        if (!filters) return true;
        foreach (Extensions.Entry e in Extensions.All)
        {
            if (!e.WantsFilter || !e.Runs) continue;
            long t0 = Stopwatch.GetTimestamp();
            try { e.Module.FilterShape(_shape); }
            catch (Exception ex) { Extensions.FailEntry(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (_shape.Hidden) { Scene.ClearOutline(); return false; }
        }
        col = _shape.Color;
        opacity = Mathf.Clamp01(_shape.Opacity);
        return true;
    }

    // ---- cross-sections (API 5) ----

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vector2[], Vector2[]> _resampled =
        new System.Runtime.CompilerServices.ConditionalWeakTable<Vector2[], Vector2[]>();

    /// <summary>The first module's outline for the shape in _shape, resampled to the frustum's ring (cached per array), handed to the next Frustum.</summary>
    private static void Section()
    {
        foreach (Extensions.Entry e in Extensions.All)
        {
            if (!e.WantsSection || !e.Runs) continue;
            Vector2[] outline = null;
            long t0 = Stopwatch.GetTimestamp();
            try { outline = e.Module.CrossSection(_shape); }
            catch (Exception ex) { Extensions.FailEntry(e, ex); }
            e.Ticks += Stopwatch.GetTimestamp() - t0;
            if (outline == null || outline.Length < 3) continue;
            if (!_resampled.TryGetValue(outline, out Vector2[] ring))
            {
                ring = Resample(outline, Scene.FrustumRingSteps);
                _resampled.Add(outline, ring);
            }
            Scene.SetOutline(ring);
            return;
        }
    }

    /// <summary>The outline where the ray at each of steps + 1 angles round the middle meets it (star-shaped outlines).</summary>
    internal static Vector2[] Resample(Vector2[] poly, int steps)
    {
        var ring = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i * Mathf.PI * 2f / steps;
            Vector2 d = new Vector2(Mathf.Cos(t), Mathf.Sin(t));
            float best = -1f;
            for (int k = 0; k < poly.Length; k++)
            {
                Vector2 a = poly[k], b = poly[(k + 1) % poly.Length], e = b - a;
                float den = d.x * e.y - d.y * e.x;
                if (Mathf.Abs(den) < 1e-9f) continue;
                float s = (a.x * e.y - a.y * e.x) / den;          // along the ray
                float u = (a.x * d.y - a.y * d.x) / den;          // along the edge
                if (s > 0f && u >= -1e-5f && u <= 1f + 1e-5f && s > best) best = s;
            }
            ring[i] = d * (best > 0f ? best : 1f);
        }
        return ring;
    }

    internal static void Forget()
    {
        _frame = -1;
        _notchedUnits.Clear();
        _lighting.Clear();
        _guidance.Clear();
        _tracking.Clear();
        _illum.Clear();
        _datalink.Clear();
        _notch.Clear();
        _look.Clear();
    }
}
