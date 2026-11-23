using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using SensorView;
using SeaPower;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace SensorViewExtendedGuidance;

/// <summary>
/// ExtendedGuidance's guidance state for a missile (user 2026-11-03: "there is notching"): the same text it writes into the game's
/// selected-missile row - "SARH track", "ARH coast / notch (4s)", "SARH memory / illum. lost", "Chaff track", "DL guidance",
/// "Guidance ended" ... (its GuidanceStatus.Format; the loss causes are its LossReason flags: notch, clutter, jamming, outside FOV,
/// multipath, emitter silent, illumination). Read by calling its private Runtime.WriteMissileRow(view, missile, now) on a stand-in
/// ObjectMissileControlViewModel (made without its constructor: the row's ObjectState setter only stores the text and fires a
/// change event nobody listens to), so the text is exactly EG's, for every missile, not only the selected one. Read at most four
/// times a real second per missile (EG refreshes its row four times a simulated second). Null without EG, for a missile EG does not
/// track, or with [Display] ExtendedGuidanceStatus off.
/// </summary>
internal static class EgStatus
{
    private static MethodInfo _write;
    private static Func<double> _now;
    private static ObjectMissileControlViewModel _view;
    private static bool _tried, _broken;
    private static readonly Dictionary<Missile, (string text, float at)> _cache = new Dictionary<Missile, (string, float)>();

    private static bool Ready()
    {
        if (_broken || !Addon.StatusOn.Value || !Eg.Active) return false;
        if (_tried) return _write != null;
        _tried = true;
        try
        {
            Type rt = AccessTools.TypeByName("ExtendedGuidance.Runtime"), api = AccessTools.TypeByName("ExtendedGuidance.Api");
            _write = rt == null ? null : AccessTools.Method(rt, "WriteMissileRow", new[] { typeof(ObjectMissileControlViewModel), typeof(Missile), typeof(double) });
            _now = api == null ? null : AccessTools.Field(api, "Now")?.GetValue(null) as Func<double>;
            _view = (ObjectMissileControlViewModel)FormatterServices.GetUninitializedObject(typeof(ObjectMissileControlViewModel));
        }
        catch (Exception e) { Addon.LogOnce("eg-status-init", e); _write = null; }
        if (_write == null || _now == null)
        {
            _write = null;
            Addon.Missing("ExtendedGuidance: its missile status (Runtime.WriteMissileRow / Api.Now) not found - labels show Sensor View's own guidance text");
            return false;
        }
        Addon.Info("ExtendedGuidance missile status read for labels, tracking cones and end markers");
        return true;
    }

    /// <summary>EG's guidance state for this missile now (its first line), or null.</summary>
    internal static string Of(WeaponBase w)
    {
        if (!(w is Missile m) || m == null || !Ready()) return null;
        float t = Time.unscaledTime;
        if (_cache.TryGetValue(m, out var c) && t - c.at < 0.25f) return c.text;
        string text = null;
        try
        {
            _view.ObjectState = null;
            if (_write.Invoke(null, new object[] { _view, m, _now() }) is bool ok && ok)
            {
                text = _view.ObjectState;
                int br = text == null ? -1 : text.IndexOf("<LineBreak/>", StringComparison.Ordinal);
                if (br >= 0) text = text.Substring(0, br);
                if (string.IsNullOrEmpty(text)) text = null;
            }
        }
        catch (Exception e)
        {
            // (a changed EG: stop asking, keep Sensor View's own texts)
            Addon.LogOnce("eg-status", e);
            _broken = true;
            text = null;
        }
        if (_cache.Count > 400) _cache.Clear();
        _cache[m] = (text, t);
        return text;
    }

    /// <summary>EG has no live track for it: "&lt;what&gt; / &lt;why&gt;" (coasting, memory, reacquiring, link or track lost).</summary>
    internal static bool NotTracking(string status) => status != null && status.IndexOf(" / ", StringComparison.Ordinal) >= 0;

    /// <summary>The loss cause in a not-tracking state worth an end marker: notch, clutter, jamming ... (not plain "reacquiring").</summary>
    internal static string Cause(string status)
    {
        if (!NotTracking(status)) return null;
        string why = status.Substring(status.IndexOf(" / ", StringComparison.Ordinal) + 3);
        int p = why.IndexOf(" (", StringComparison.Ordinal);
        if (p >= 0) why = why.Substring(0, p);
        why = why.Trim();
        return why.Length == 0 || why == "reacquiring" || why == "track stale" || why == "link lost" ? null : why;
    }

    /// <summary>The label colour: decoyed orange-red, lost / ended red, coasting orange, tracking the label's own.</summary>
    internal static Color ColourOf(string status)
    {
        if (status == null) return default;
        if (status.EndsWith("decoy track", StringComparison.Ordinal) || status == "Chaff track") return SensorViewApi.Info.Colour("Spoofed");
        if (status == "Guidance ended" || status == "Seeker failure" || status.StartsWith("Unguided", StringComparison.Ordinal)) return SensorViewApi.Info.Colour("Warning");
        return NotTracking(status) ? SensorViewApi.Info.Colour("Alert") : default;
    }

    // ---- the notch ----------------------------------------------------------------------------------------------------------------
    // ExtendedGuidance's radar kernel (Kernel.Evaluate) flags LossReason.Notch when the intended target's echo is lost in clutter and
    // more than half of that clutter has the target's own Doppler (its radial speed within twice the clutter's Doppler width - a
    // target flying across the seeker's line of sight). Each seeker update stores it as State.StatusReason (Runtime ~3454).

    private const int NotchFlag = 8;   // ExtendedGuidance.LossReason.Notch
    private static System.Collections.IDictionary _states;
    private static FieldInfo _reasonF, _modeF, _intendedF;
    private static bool _notchTried;

    /// <summary>
    /// The missile's seeker (on) has its intended target in the Doppler notch now (EG's own flag). Remembered for the target's label
    /// (NotchingNow) when the missile is your side's or Show all units is on.
    /// </summary>
    internal static bool Notched(WeaponBase w, out ObjectBase target)
    {
        target = null;
        if (!(w is Missile m) || m == null || !Ready()) return false;
        // asked by Runner.Remember for every collected missile and again by the beams pass: once a frame per missile
        if (_notchFrame.TryGetValue(m, out var done) && done.frame == Time.frameCount) { target = done.target; return done.target != null; }
        bool on = NotchedNow(w, m, out target);
        if (_notchFrame.Count > 400) _notchFrame.Clear();
        _notchFrame[m] = (Time.frameCount, on ? target : null);
        return on;
    }

    private static readonly Dictionary<Missile, (int frame, ObjectBase target)> _notchFrame = new Dictionary<Missile, (int, ObjectBase)>();

    private static bool NotchedNow(WeaponBase w, Missile m, out ObjectBase target)
    {
        target = null;
        if (!_notchTried)
        {
            _notchTried = true;
            try
            {
                Type st = AccessTools.TypeByName("ExtendedGuidance.State");
                _states = AccessTools.Field(AccessTools.TypeByName("ExtendedGuidance.Runtime"), "States")?.GetValue(null) as System.Collections.IDictionary;
                _reasonF = st == null ? null : AccessTools.Field(st, "StatusReason");
                _modeF = st == null ? null : AccessTools.Field(st, "Mode");
                _intendedF = st == null ? null : AccessTools.Field(st, "Intended");
            }
            catch (Exception e) { Addon.LogOnce("eg-notch-init", e); }
            if (_states == null || _reasonF == null || _modeF == null || _intendedF == null)
            {
                _states = null;
                Addon.Missing("ExtendedGuidance: its seeker state (State.StatusReason / Mode / Intended) not found - no notch marks");
            }
        }
        if (_states == null) return false;
        try
        {
            if (!_states.Contains(m)) return false;
            object s = _states[m];
            if (s == null || (int)_modeF.GetValue(s) != 0) return false;
            if ((Convert.ToInt32(_reasonF.GetValue(s)) & NotchFlag) == 0) return false;
            target = _intendedF.GetValue(s) as ObjectBase;
        }
        catch (Exception e) { Addon.LogOnce("eg-notch", e); _states = null; return false; }
        if (target == null || target.IsDestroyed) { target = null; return false; }
        return true;
    }


    // ---- the seeker's search sweep --------------------------------------------------------------------------------------------
    // ExtendedGuidance's SeekerAntenna.Frame sweeps a searching seeker's narrow beam in a raster round its cue (a spiral round the
    // cue, every fourth look back on the cue, with slew and dwell limits). It writes only a flat heading into the game's
    // IRSeeker.SeekerLookDirection, so its 3D look direction is read from State.Track instead: LookDirection for an infra-red
    // seeker, Antenna.Direction for a radar seeker once the antenna has initialised. The beam's full width is the missile's
    // _seekerFOV for infra-red, else Profile.Beam (12 deg by default); an AESA's beam widens as the cosine of the off-boresight
    // angle. Drawn by Scene.SweepBeam inside the (dimmer) search cone; read at most once a frame per missile.

    private static System.Collections.IDictionary _lookStates;
    private static FieldInfo _lookModeF, _lookTrackF, _lookConfigF, _lookLookF, _lookAntennaF, _lookAntInitF, _lookAntDirF, _lookProfileF, _lookBeamF, _lookAntennaNameF, _lookVX, _lookVY, _lookVZ;
    private static PropertyInfo _lookInfraredP;
    private static bool _lookTried;
    private static readonly Dictionary<Missile, (int frame, bool ok, Vector3 dir, float beam)> _lookFrame = new Dictionary<Missile, (int, bool, Vector3, float)>();

    /// <summary>
    /// Where this missile's ExtendedGuidance seeker looks now and its full beam width (degrees), for the search sweep inside its
    /// search cone. False without EG, when the seeker is off (Mode != 0), before a radar antenna has initialised, or for a bad
    /// direction. To-do 66; [Display] ExtendedGuidanceSweep.
    /// </summary>
    internal static bool SeekerLook(WeaponBase w, out Vector3 dir, out float beamDeg)
    {
        dir = default;
        beamDeg = 0f;
        if (!Addon.SweepOn.Value || !Eg.Active) return false;
        if (!(w is Missile m) || m == null) return false;
        if (_lookFrame.TryGetValue(m, out var c) && c.frame == Time.frameCount)
        {
            dir = c.dir;
            beamDeg = c.beam;
            return c.ok;
        }
        bool ok = false;
        Vector3 d = default;
        float b = 0f;
        if (LookReady())
        {
            try
            {
                if (_lookStates.Contains(m))
                {
                    object s = _lookStates[m];
                    if (s != null && Convert.ToInt32(_lookModeF.GetValue(s)) == 0)
                    {
                        object config = _lookConfigF.GetValue(s);
                        object profile = config == null ? null : _lookProfileF.GetValue(config);
                        object track = _lookTrackF.GetValue(s);
                        bool infrared = profile != null && _lookInfraredP.GetValue(profile) is bool ir && ir;
                        Vector3 look = default;
                        bool got = false;
                        if (infrared)
                            got = track != null && ToDirection(_lookLookF.GetValue(track), out look);
                        else
                        {
                            object ant = track == null ? null : _lookAntennaF.GetValue(track);
                            if (ant != null && _lookAntInitF.GetValue(ant) is bool init && init)
                                got = ToDirection(_lookAntDirF.GetValue(ant), out look);
                        }
                        if (got && profile != null)
                        {
                            float width = 0f;
                            if (infrared) width = w._ap._seekerFOV;
                            else if (_lookBeamF.GetValue(profile) is double bd)
                            {
                                width = (float)bd;
                                if ((_lookAntennaNameF.GetValue(profile) as string) == "AESA")
                                {
                                    float cos = Mathf.Cos(Vector3.Angle(w.transform.forward, look) * Mathf.Deg2Rad);
                                    width = Mathf.Min(180f, width / Mathf.Max(0.02f, cos));
                                }
                            }
                            if (width > 0f && !float.IsNaN(width) && !float.IsInfinity(width))
                            {
                                d = look;
                                b = width;
                                ok = true;
                            }
                        }
                    }
                }
            }
            catch (Exception e) { Addon.LogOnce("eg-sweep", e); _lookStates = null; }
        }
        if (_lookFrame.Count > 400) _lookFrame.Clear();
        _lookFrame[m] = (Time.frameCount, ok, d, b);
        dir = d;
        beamDeg = b;
        return ok;
    }

    private static bool LookReady()
    {
        if (!Eg.Active) return false;
        if (_lookTried) return _lookStates != null;
        _lookTried = true;
        try
        {
            Type st = AccessTools.TypeByName("ExtendedGuidance.State"), rt = AccessTools.TypeByName("ExtendedGuidance.Runtime");
            _lookStates = rt == null ? null : AccessTools.Field(rt, "States")?.GetValue(null) as System.Collections.IDictionary;
            _lookModeF = st == null ? null : AccessTools.Field(st, "Mode");
            _lookTrackF = st == null ? null : AccessTools.Field(st, "Track");
            _lookConfigF = st == null ? null : AccessTools.Field(st, "Config");
            Type trackT = _lookTrackF == null ? null : _lookTrackF.FieldType;
            _lookLookF = trackT == null ? null : AccessTools.Field(trackT, "LookDirection");
            _lookAntennaF = trackT == null ? null : AccessTools.Field(trackT, "Antenna");
            Type antT = _lookAntennaF == null ? null : _lookAntennaF.FieldType;
            _lookAntDirF = antT == null ? null : AccessTools.Field(antT, "Direction");
            _lookAntInitF = antT == null ? null : AccessTools.Field(antT, "Initialized");
            Type configT = _lookConfigF == null ? null : _lookConfigF.FieldType;
            _lookProfileF = configT == null ? null : AccessTools.Field(configT, "Profile");
            Type profileT = _lookProfileF == null ? null : _lookProfileF.FieldType;
            _lookBeamF = profileT == null ? null : AccessTools.Field(profileT, "Beam");
            _lookAntennaNameF = profileT == null ? null : AccessTools.Field(profileT, "Antenna");
            _lookInfraredP = profileT == null ? null : AccessTools.Property(profileT, "Infrared");
            Type vT = _lookLookF == null ? null : _lookLookF.FieldType;
            _lookVX = vT == null ? null : AccessTools.Field(vT, "X");
            _lookVY = vT == null ? null : AccessTools.Field(vT, "Y");
            _lookVZ = vT == null ? null : AccessTools.Field(vT, "Z");
        }
        catch (Exception e) { Addon.LogOnce("eg-sweep-init", e); }
        if (_lookStates == null || _lookModeF == null || _lookTrackF == null || _lookConfigF == null || _lookLookF == null ||
            _lookAntennaF == null || _lookAntDirF == null || _lookAntInitF == null || _lookProfileF == null || _lookBeamF == null ||
            _lookAntennaNameF == null || _lookInfraredP == null || _lookVX == null || _lookVY == null || _lookVZ == null)
        {
            _lookStates = null;
            Addon.Missing("ExtendedGuidance: its seeker search track (State.Track / Config.Profile) not found - no seeker search sweep");
        }
        return _lookStates != null;
    }

    private static bool ToDirection(object v, out Vector3 dir)
    {
        dir = default;
        if (v == null) return false;
        float x = (float)Convert.ToDouble(_lookVX.GetValue(v));
        float y = (float)Convert.ToDouble(_lookVY.GetValue(v));
        float z = (float)Convert.ToDouble(_lookVZ.GetValue(v));
        if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(y) || float.IsInfinity(z)) return false;
        Vector3 d = new Vector3(x, y, z);
        float len2 = d.sqrMagnitude;
        if (len2 < 0.25f || float.IsNaN(len2) || float.IsInfinity(len2)) return false;
        dir = d / Mathf.Sqrt(len2);
        return true;
    }

    internal static void Forget()
    {
        _cache.Clear();
        _notchFrame.Clear();
        _lookFrame.Clear();
    }
}
