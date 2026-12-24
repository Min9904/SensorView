using BepInEx.Configuration;

namespace SensorView;

/// <summary>
/// What the view may show, in one place (2026-12-24). Cheat, Fair and Strict are fixed: no setting changes what they give away (user: "player aren't supposed to access those anyways"). Custom is the player's own
/// difficulty: every rule is a row of the options menu, and it begins as Fair (user: "make a custom difficulty for player to free pick"). Code that decides what may be seen asks here for the rule it
/// is about, never for the name of a mode.
/// </summary>
internal static class ViewRules
{
    internal enum HeightRule { Fixed, Measured, True }

    internal static ConfigEntry<bool> CustomAll, CustomSystems, CustomPlaces, CustomUndetected, CustomDetails, CustomNames;
    internal static ConfigEntry<HeightRule> CustomHeights;

    internal static void Bind(ConfigFile cfg)
    {
        const string s = "Custom";
        CustomAll = cfg.Bind(s, "ShowEverything", false, "Mode = Custom: every unit and weapon in the mission at its true position, detected or not. The rules about positions, heights and undetected weapons then have nothing to do.");
        CustomSystems = cfg.Bind(s, "OthersSensorsAndGuidance", false, "Mode = Custom: other sides' radar beams, seeker cones, guidance lines, routes and own data, as for your units.");
        CustomPlaces = cfg.Bind(s, "TruePositions", false, "Mode = Custom: a contact your side holds is drawn where it really is, also when its position is only estimated. A lost one stays at its last known place.");
        CustomHeights = cfg.Bind(s, "Heights", HeightRule.Measured, "Mode = Custom: height and depth of other sides' contacts. Fixed: never known. Measured: once one of your sensors has measured it. True: always the real one.");
        CustomUndetected = cfg.Bind(s, "UndetectedWeapons", true, "Mode = Custom: weapons your side has not detected are shown when they go for your aircraft or the unit you follow, belong to a salvo you hold, or are close to the camera (as in Fair).");
        CustomDetails = cfg.Bind(s, "WeaponDetails", true, "Mode = Custom: what only the game knows about weapons: time to impact, decoyed, jammed, target lost, why one missed, who shot it down.");
        CustomNames = cfg.Bind(s, "EnemiesAsNamesOnly", false, "Mode = Custom: enemies and unidentified contacts are only their name at the map's position, no symbol, model or beams; allies are only their model (as in Strict).");
    }

    private static Plugin.VisibilityMode Mode => Plugin.Visibility.Value;
    internal static bool Custom => Mode == Plugin.VisibilityMode.Custom;

    /// <summary>Everything in the mission at its true position; else only what your side has tracked.</summary>
    internal static bool All => Mode == Plugin.VisibilityMode.Everything || Custom && CustomAll.Value;
    /// <summary>Other sides' beams, seekers, guidance and inside data as for your own.</summary>
    internal static bool Systems => Mode == Plugin.VisibilityMode.Everything || Custom && CustomSystems.Value;
    /// <summary>A held contact is drawn where it is, not where the map has it.</summary>
    internal static bool TruePlaces => Custom && CustomPlaces.Value;
    internal static HeightRule Heights => Mode == Plugin.VisibilityMode.Strict ? HeightRule.Fixed : Custom ? CustomHeights.Value : HeightRule.Measured;
    /// <summary>Weapons your side does not hold (at your aircraft, anti-air, the rest of a salvo, near the camera).</summary>
    internal static bool Undetected => Mode != Plugin.VisibilityMode.Strict && (!Custom || CustomUndetected.Value);
    /// <summary>Time to impact, decoyed, jammed, why it missed ...: what neither the game's map nor its 3D view says.</summary>
    internal static bool Details => Mode != Plugin.VisibilityMode.Strict && (!Custom || CustomDetails.Value);
    /// <summary>Enemies and unidentified ones are a name label only, allies a model only (Runner.StrictOutsider).</summary>
    internal static bool NamesOnly => Mode == Plugin.VisibilityMode.Strict || Custom && CustomNames.Value && !CustomAll.Value;

    /// <summary>Another number for every other set of rules: what was noted under the old one may have to go.</summary>
    internal static int Stamp => (int)Mode * 1000 + (Custom ? (CustomAll.Value ? 1 : 0) + (CustomSystems.Value ? 2 : 0) + (CustomPlaces.Value ? 4 : 0) + (CustomUndetected.Value ? 8 : 0) + (CustomDetails.Value ? 16 : 0)
        + (CustomNames.Value ? 32 : 0) + 64 * (int)CustomHeights.Value : 0);
}
