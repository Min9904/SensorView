using AnchorChain;
using SeaPower;
using SensorView;

namespace SensorViewSatellite;

// Sensor View addon for satellite guidance mods (moved out of Sensor View 2026-11-09, was [Compat] SatelliteGuidance):
// - Euromod Anchorchain Expansion Pack's SATCOM mid-course (MidCourseCorrection=4, its SATCOMMCC): label "SATCOM" - flies to its
//   stored intercept point, no launcher or radar link. Without this addon Sensor View calls it an unknown guidance type.
// - a guiding system the game places more than 50 nm up - higher than any aircraft or mast - is a mod's satellite stand-in (the
//   Euromod Type 45's eu_GPS_Receiver sits ~127 nm above the ship): label "satellite link", no beam on the target, and its
//   radio-command link drawn as a datalink line (DatalinkOnly).

[ACPlugin("local.sensorview.satellite", "Sensor View - Euromod support", "1.0", after: new[] { "local.sensorview" })]
public class Entry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        if (!SensorViewApi.Has("truth")) return;
        SensorViewApi.RegisterModule("addon.satellite", new SatelliteGuidance());
    }
}

public sealed class SatelliteGuidance : SensorViewModule
{
    private const float SatelliteAboveNm = 50f;

    public override int MinApi => 8;
    public override string Name => "Euromod support";   // was "Satellite guidance support" (renamed 2026-11-12); ids unchanged
    public override string Description => "Euromod SATCOM and satellite stand-ins: named, no beam, datalink line.";

    private static bool IsSatcom(AmmunitionParameters.MidCourseCorrection mcc) =>
        mcc != null && (mcc.Index == 4 || mcc.GetType().Name == "SATCOMMCC");

    private static bool IsSatellite(SensorSystem s)
    {
        if (s == null) return false;
        try { return s.SensorPosition.y > SatelliteAboveNm * SensorViewApi.Info.UnitsPerNm; } catch { return false; }
    }

    public override string GuidanceState(WeaponBase weapon)
    {
        var mcc = weapon?._ap?._midCourseCorrection;
        if (mcc == null) return null;
        if (IsSatcom(mcc)) return "SATCOM";
        if ((mcc.IsRadioCommand || mcc.IsDatalink) && IsSatellite(weapon._guidingRadarSystem)) return "satellite link";
        return null;
    }

    public override bool? DatalinkOnly(SensorSystemRadar radar) => IsSatellite(radar) ? true : (bool?)null;
}
