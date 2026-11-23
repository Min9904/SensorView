using System;
using System.Collections.Generic;
using System.Reflection;
using AnchorChain;
using BepInEx.Logging;
using HarmonyLib;
using SeaPower;
using SensorView;
using UnityEngine;

namespace SensorViewExtendedGuidance;

// Sensor View addon for ExtendedGuidance (Euromod - Anchorchain Expansion Pack, Workshop 3784474738). Moved out of Sensor View
// 2026-11-09 (it was built in: EgStatus.cs, SceneIlluminators' EG glue, the chaff model, [Compat] ExtendedGuidance). Everything is
// read from EG by reflection and given to Sensor View through its extension API (8): guidance state + colour, tracking, loss cause,
// notching, seeker search sweep, the dish EG has given a missile, datalink-only radars, its radar-warning rule, chaff strength.

[ACPlugin("local.sensorview.extendedguidance", "Sensor View - ExtendedGuidance support", "1.0", after: new[] { "local.sensorview" })]
public class Entry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        Addon.Log = BepInEx.Logging.Logger.CreateLogSource("SV-ExtendedGuidance");
        if (!SensorViewApi.Has("notching")) { Addon.Log.LogWarning("Sensor View is older than API 8 - addon not loaded"); return; }
        // EG patches ObjectBase.HandleEngageTasks and works: Sensor View's Problems box need not warn about it
        SensorViewApi.TrustEngagePatch("euromod.extended-guidance");
        SensorViewApi.TrustEngagePatch("ExtendedGuidance");
        SensorViewApi.RegisterModule(Addon.Id, new Addon());
    }
}

public sealed class Addon : SensorViewModule
{
    internal const string Id = "addon.extendedguidance";
    internal static ManualLogSource Log;
    internal static SensorViewSetting<bool> StatusOn, SweepOn;

    public override int MinApi => 8;
    public override string Name => "ExtendedGuidance support";
    public override string Description => "Reads Euromod's ExtendedGuidance: guidance states, notching, seeker sweep, illuminators, datalink radars, chaff.";

    public override void Settings(SensorViewSettings s)
    {
        StatusOn = s.Switch("Status", "Missile state (labels, fading tracking cones, end markers)", true,
            "Missile labels show ExtendedGuidance's guidance state (SARH track, ARH coast / notch (4s), Chaff track ...), a seeker's tracking " +
            "cone fades while it has lost the track, and end markers say why (notch, clutter, jamming ...).");
        SweepOn = s.Switch("Sweep", "Seeker search sweep (the beam inside search cones)", true,
            "The narrow seeker beam where a searching seeker looks now, inside its search cone.");
    }

    // ---- log + problems ----

    private static readonly HashSet<string> _once = new HashSet<string>();

    internal static void LogOnce(string key, Exception e)
    {
        if (_once.Add(key)) Log?.LogError($"{key}: {e}");
    }

    internal static void Info(string s) => Log?.LogInfo(s);

    /// <summary>A part of EG not found (an EG update renamed it): logged and listed in Sensor View's Problems box.</summary>
    internal static void Missing(string s)
    {
        Log?.LogWarning(s);
        SensorViewApi.ReportProblem(Id, "ExtendedGuidance changed: " + s, "Sensor View's ExtendedGuidance addon needs an update for this part.", true);
    }

    // ---- the API 8 answers ----

    public override void Frame(SensorViewInfo info)
    {
        Eg.CheckRunning();
    }

    public override string GuidanceState(WeaponBase weapon) => EgStatus.Of(weapon);

    public override Color? GuidanceColour(WeaponBase weapon, string state)
    {
        Color c = EgStatus.ColourOf(state);
        return c == default ? (Color?)null : c;
    }

    public override bool? SeekerTracking(WeaponBase weapon)
    {
        string s = EgStatus.Of(weapon);
        return s == null ? (bool?)null : !EgStatus.NotTracking(s);
    }

    public override string LossCause(WeaponBase weapon) => EgStatus.Cause(EgStatus.Of(weapon));

    public override bool? Notching(WeaponBase weapon, out ObjectBase target)
    {
        bool on = EgStatus.Notched(weapon, out target);
        return on ? true : (bool?)null;
    }

    public override bool? SeekerLook(WeaponBase weapon, out Vector3 direction, out float beamDegrees) =>
        EgStatus.SeekerLook(weapon, out direction, out beamDegrees) ? true : (bool?)null;

    public override bool? Illuminator(WeaponBase missile, out SensorSystemRadar radar, out ObjectBase target)
    {
        target = null;
        radar = missile is Missile m ? Eg.Illuminator(m, out target) : null;
        if (radar == null) target = null;
        return radar != null ? true : (bool?)null;
    }

    public override bool? DatalinkOnly(SensorSystemRadar radar) => Eg.Active ? Eg.Link(radar) : (bool?)null;

    /// <summary>
    /// EG's radar-warning rule: an active-radar missile with a datalink (RIM-66P / Aster 30) keeps the radar's channel after pitbull,
    /// but the warning is then its own seeker's - the radar holding its channel draws no beam for it. false = no beam; null = Sensor
    /// View's own rule.
    /// </summary>
    public override bool? IsLighting(SensorSystemRadar radar, ObjectBase target)
    {
        if (!Eg.Active || radar == null || target == null || radar._associatedWeapons == null) return null;
        bool any = false;
        foreach (ObjectBase o in radar._associatedWeapons)
        {
            if (!(o is Missile m) || m.CurrentIntendedTargetObject != target) continue;
            any = true;
            if (Eg.WarnsThroughRadar(m)) return null;
        }
        return any ? false : (bool?)null;
    }

    public override bool? ChaffState(WeaponBase chaff, float ageSeconds, out float strength, out float spreadMetres) =>
        Eg.Chaff(chaff, ageSeconds, out strength, out spreadMetres) ? true : (bool?)null;

    public override void OnEvent(SensorViewEvent e)
    {
        if (e.Kind == SensorViewEventKind.MissionEnd) { EgStatus.Forget(); Eg.Forget(); }
    }
}

/// <summary>ExtendedGuidance itself: running, datalink carriers, the dish it gives a missile, its warning rule, its chaff model.</summary>
internal static class Eg
{
    private const string HarmonyId = "euromod.extended-guidance";
    private static int _state;   // 0 not looked yet, 1 running, -1 not
    private static float _checked = -100f;

    /// <summary>EG's Harmony patches are in (it applies them at start-up once its own guard allows; loaded but inactive = not running).</summary>
    internal static bool Active
    {
        get
        {
            if (_state == 0 || (_state == -1 && Time.unscaledTime - _checked > 10f)) CheckRunning(force: true);
            return _state == 1;
        }
    }

    internal static void CheckRunning(bool force = false)
    {
        if (!force && Time.unscaledTime - _checked < 10f) return;
        _checked = Time.unscaledTime;
        bool on = false;
        try { on = Harmony.HasAnyPatches(HarmonyId); } catch (Exception e) { Addon.LogOnce("eg-check", e); }
        int was = _state;
        _state = on ? 1 : -1;
        if (was == _state) return;
        bool loaded = false;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "ExtendedGuidance") { loaded = true; break; }
        Addon.Info(on ? "ExtendedGuidance is running" : "ExtendedGuidance not running");
        // (user 2026-11-10: no Problems warning when EG is off or missing - only the log line above; the addon just stays idle.
        //  Nothing cleared here either, so an "ExtendedGuidance changed" report stays listed.)
    }

    // ---- datalink carriers ----

    private static Func<SensorSystemRadar, bool> _carrier;
    private static bool _carrierTried;
    private static readonly Dictionary<SensorSystem, (bool link, float at)> _link = new Dictionary<SensorSystem, (bool, float)>();

    /// <summary>EG's own answer whether the radar only carries a datalink (its private Runtime.DatalinkCarrier); null when unreadable.</summary>
    internal static bool? Link(SensorSystemRadar r)
    {
        if (!_carrierTried)
        {
            _carrierTried = true;
            try
            {
                var m = AccessTools.Method(AccessTools.TypeByName("ExtendedGuidance.Runtime"), "DatalinkCarrier", new[] { typeof(SensorSystemRadar) });
                if (m != null) _carrier = (Func<SensorSystemRadar, bool>)Delegate.CreateDelegate(typeof(Func<SensorSystemRadar, bool>), m);
            }
            catch (Exception e) { Addon.LogOnce("eg-carrier", e); }
            if (_carrier == null) Addon.Missing("its datalink check (Runtime.DatalinkCarrier) not found - arrays drawn Sensor View's way");
        }
        if (_carrier == null || r == null) return null;
        if (_link.TryGetValue(r, out var c) && Time.unscaledTime - c.at < 10f) return c.link;
        bool link;
        try { link = _carrier(r); }
        catch (Exception e) { Addon.LogOnce("eg-carrier-call", e); return null; }
        if (_link.Count > 500) _link.Clear();
        _link[r] = (link, Time.unscaledTime);
        return link;
    }

    // ---- the dish EG gives a semi-active missile ----

    private static System.Collections.IDictionary _states;
    private static FieldInfo _illum, _illumTarget;
    private static bool _statesTried;

    /// <summary>EG's Runtime.States[missile].Illuminator / IlluminationTarget: set when it reserves the dish, before it has turned.</summary>
    internal static SensorSystemRadar Illuminator(Missile m, out ObjectBase target)
    {
        target = null;
        if (m == null || !Active) return null;
        if (!_statesTried)
        {
            _statesTried = true;
            try
            {
                Type st = AccessTools.TypeByName("ExtendedGuidance.State");
                _states = AccessTools.Field(AccessTools.TypeByName("ExtendedGuidance.Runtime"), "States")?.GetValue(null) as System.Collections.IDictionary;
                _illum = st != null ? AccessTools.Field(st, "Illuminator") : null;
                _illumTarget = st != null ? AccessTools.Field(st, "IlluminationTarget") : null;
            }
            catch (Exception e) { Addon.LogOnce("eg-states", e); }
            if (_states == null || _illum == null) Addon.Missing("its illuminator state (Runtime.States / State.Illuminator) not found - dish beams wait for the dish to turn");
        }
        if (_states == null || _illum == null) return null;
        object state;
        try { if (!_states.Contains(m)) return null; state = _states[m]; }
        catch (Exception e) { Addon.LogOnce("eg-state", e); return null; }
        if (state == null || !(_illum.GetValue(state) is SensorSystemRadar r)) return null;
        target = _illumTarget?.GetValue(state) as ObjectBase;
        return r;
    }

    /// <summary>
    /// The game's warning for this missile's target comes through its guiding radar: a radio-command link (warns the whole flight) or
    /// a semi-active missile being guided; otherwise (active radar with a datalink) the warning is its own seeker's.
    /// </summary>
    internal static bool WarnsThroughRadar(Missile m)
    {
        if (m._guidingRadarSystem == null || m.ConnectionLost.Value) return false;
        if (m._ap?._midCourseCorrection != null && m._ap._midCourseCorrection.GivesRWRWarning) return true;
        return m._seeker != null && m._seeker._guidanceType == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming;
    }

    // ---- chaff ----

    private static MethodInfo _strength, _spread;
    private static bool _chaffTried;

    /// <summary>EG's ChaffModel.Strength(age, life, rating) / (0.5 + rating) and ChaffModel.Spread(age).</summary>
    internal static bool Chaff(WeaponBase w, float age, out float strength, out float spreadM)
    {
        strength = 0f;
        spreadM = 0f;
        if (w?._ap == null || !Active) return false;
        if (!_chaffTried)
        {
            _chaffTried = true;
            Type t = AccessTools.TypeByName("ExtendedGuidance.ChaffModel");
            _strength = t?.GetMethod("Strength", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(double), typeof(double), typeof(double) }, null);
            _spread = t?.GetMethod("Spread", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(double) }, null);
            if (_strength == null || _spread == null) Addon.Missing("its chaff model (ChaffModel.Strength / Spread) not found - chaff drawn Sensor View's way");
        }
        if (_strength == null || _spread == null) return false;
        float life = w._ap._defensiveEffectTime;
        float rating = Mathf.Clamp01(w._ap._decoySpoofChance);
        try
        {
            double s = (double)_strength.Invoke(null, new object[] { (double)age, (double)life, (double)rating });
            strength = Mathf.Clamp01((float)(s / (0.5 + rating)));
            spreadM = (float)(double)_spread.Invoke(null, new object[] { (double)age });
            return true;
        }
        catch (Exception e) { Addon.LogOnce("eg-chaff-model", e); _strength = null; return false; }
    }

    internal static void Forget() => _link.Clear();
}
