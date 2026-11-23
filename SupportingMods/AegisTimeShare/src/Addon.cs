using System;
using System.Reflection;
using AnchorChain;
using HarmonyLib;
using SeaPower;
using SensorView;

namespace SensorViewAegisTimeShare;

// Sensor View addon for our Aegis Time Share mod: while it runs, an illuminator dish's beam goes only to the one target the dish is
// on now (its _targetObject, which the mod turns every slice) - at once, no waiting for the dish to come round - and none to the
// other targets it holds. Moved out of Sensor View 2026-11-09 (it was [Compat] AegisTimeShare).

[ACPlugin("local.sensorview.aegistimeshare", "Sensor View - Aegis Time Share support", "1.0", after: new[] { "local.sensorview", "local.aegistimeshare" })]
public class Entry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        if (!SensorViewApi.Has("truth")) return;
        SensorViewApi.RegisterModule("addon.aegistimeshare", new TimeShareBeams());
    }
}

public sealed class TimeShareBeams : SensorViewModule
{
    public override int MinApi => 8;
    public override string Name => "Aegis Time Share support";
    public override string Description => "Illuminator dish beams follow Aegis Time Share's turns (only the target a dish is on now).";

    private PropertyInfo _active;
    private bool _looked;

    /// <summary>The mod is loaded and running (its Runner.Active: on, and not stood down for ExtendedGuidance).</summary>
    private bool ModRunning()
    {
        if (!_looked)
        {
            _looked = true;
            _active = AccessTools.Property(AccessTools.TypeByName("AegisTimeShare.Runner"), "Active");
            if (_active == null) SensorViewApi.ReportProblem("addon.aegistimeshare", "Aegis Time Share not loaded",
                "This addon only draws for the Aegis Time Share mod: tick it in the mod list, or untick this addon.");
        }
        try { return _active != null && _active.GetValue(null) is bool b && b; } catch { return false; }
    }

    public override bool? IsLighting(SensorSystemRadar radar, ObjectBase target)
    {
        if (radar == null || radar._type != SensorSystemRadar.RadarType.Targeting || radar._isDatalinkGuidance) return null;
        if (radar.getMode() != SensorSystemRadar.Mode.Illuminate || !radar._isGuiding || !ModRunning()) return null;
        return ReferenceEquals(radar._targetObject, target);
    }
}
