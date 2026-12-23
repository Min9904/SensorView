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

    public override int MinApi => 11;
    public override string Name => "Euromod support";   // was "Satellite guidance support" (renamed 2026-11-12); ids unchanged
    public override string Description => "Euromod SATCOM and satellite stand-ins: named, with a symbol of their own (a ground dish), no beam, datalink line.";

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

    /// <summary>A satellite receiver's dish (user 2026-12-23), in the label styles with symbols.</summary>
    private const string Dish = "S1.5:11.40 9.05 10.28 9.54 9.09 9.78 7.87 9.75 6.68 9.46 5.59 8.92 4.64 8.16 3.88 7.21 3.34 6.12 3.05 4.93 3.02 3.71 3.26 2.52 3.75 1.40;S1.5:11.40 9.05 3.75 1.40/7.6 5.4 10.6 2.6/4.4 12.2 10.4 12.2/7.2 9.8 7.4 12.2;F:10 1.7 11.7 1.7 11.7 3.4 10 3.4 10 1.7";

    public override string GuidanceSymbol(WeaponBase weapon, string state) => state == "SATCOM" || state == "satellite link" ? Dish : null;

    public override bool? DatalinkOnly(SensorSystemRadar radar) => IsSatellite(radar) ? true : (bool?)null;
}
