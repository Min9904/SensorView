using System.Collections.Generic;
using AnchorChain;
using SensorView;

// Sensor View addon (API 7), shipped in SensorViewSupportingMods since 2026-11-12, still the example for addon palettes: offers a colour palette. It shows in the options menu's General tab, Colour presets, as
// "Colour-blind safe (red-green) (from addon.colourblind)" with a Load button; nothing changes until the user loads it.
// Colours: Paul Tol's "vibrant" scheme, made to stay apart for red-green colour blindness, on the colours that must not be confused
// (sides, radar / sonar / infra-red, jamming, laser); every other colour keeps its default. Keys are the names in SensorViewColors.cfg.
// This palette was built into Sensor View until 2026-11-09; it now lives here as the example for addon palettes.

[ACPlugin("local.sensorview.colourblind", "Sensor View - Colour-blind palette", "1.0", after: new[] { "local.sensorview" })]
public class ColourBlindPaletteEntry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        if (!SensorViewApi.Has("colourpresets")) return;   // older Sensor View: no palettes from addons
        SensorViewApi.OfferColourPreset("addon.colourblind", "Colour-blind safe (red-green)", new Dictionary<string, string>
        {
            ["Own"] = "33BBEE", ["Friendly"] = "0077BB", ["Hostile"] = "CC3311", ["Neutral"] = "BBBBBB", ["Unknown"] = "F0E442",
            ["Radar"] = "EE3377", ["Sonar"] = "009988", ["InfraredSeeker"] = "EE7733", ["Jamming"] = "AA4499", ["Laser"] = "DDCC77",
            ["Explosion"] = "CC3311", ["Alert"] = "EE7733", ["Surfaced"] = "CC3311",
        });
    }
}
