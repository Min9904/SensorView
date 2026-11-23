using System;
using System.IO;
using HarmonyLib;
using SeaPower;

namespace SensorView;

/// <summary>
/// [Debug] IowaSurprise (user 2026-11-09, hidden at the end of Etc / Debug, off by default): when a mission loads, every player- or enemy-side
/// base Iowa (usn_bb_iowa) has a 10 % chance to become a supercharged test Iowa: the enemy's sv_bb_iowa_super (the SV17 fast Iowa without
/// the SS-N-19), the player's sv_bb_iowa_fast (with it). Rewrites the mission's in-memory ini just before SceneCreator.loadVessels reads it; saved games are left alone (their
/// units are already what they were). Needs the SensorViewTests data folder ticked (the unit file must exist in a loaded folder).
/// The only gameplay change in Sensor View - everything else only draws.
/// </summary>
[HarmonyPatch(typeof(SceneCreator), "loadVessels")]
internal static class IowaSurprise
{
    internal const string From = "usn_bb_iowa", To = "sv_bb_iowa_super", ToPlayer = "sv_bb_iowa_fast";   // the player's keeps the SS-N-19 (user)
    internal const float Chance = 0.1f;

    private static void Prefix(SceneCreator __instance, IniHandler ini)
    {
        if (!Plugin.IowaSurprise.Value || ini == null || __instance == null) return;
        try
        {
            if (string.Equals(ini.readValue("File", "SaveFile", "", performLogging: false), "True", StringComparison.OrdinalIgnoreCase)) return;
            var rnd = new System.Random();
            // the player's and the enemy's Iowas alike (user 2026-11-09: "also affect player unit as well")
            foreach (string side in new[] { __instance.PlayerSideName, __instance.EnemySideName })
            {
            if (string.IsNullOrEmpty(side)) continue;
            string to = side == __instance.PlayerSideName ? ToPlayer : To;
            if (!UnitLoaded(to))
            {
                Plugin.Log.LogInfo("Iowa surprise: " + to + ".ini is in no ticked data folder (SensorViewTests) - " + side + " Iowas not swapped");
                continue;
            }
            if (!int.TryParse(ini.readValue("Mission", "NumberOf" + side + "Vessels", "0", performLogging: false), out int n)) continue;
            for (int i = 1; i <= n; i++)
            {
                string section = side + "Vessel" + i;
                if (!string.Equals(ini.readValue(section, "Type", "", performLogging: false).Trim(), From, StringComparison.OrdinalIgnoreCase)) continue;
                double roll = rnd.NextDouble();
                if (roll >= Chance) { Plugin.Log.LogInfo($"Iowa surprise: {section} stays a normal Iowa (roll {roll:0.00})"); continue; }
                ini.writeValue(section, "Type", to);
                Plugin.Log.LogInfo($"Iowa surprise: {section} is now the supercharged Iowa {to} (roll {roll:0.00})");
            }
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("iowa-surprise", e);
        }
    }

    /// <summary>The unit file is in a ticked data folder (as Utils.openVirtualIniFile looks it up).</summary>
    private static bool UnitLoaded(string to)
    {
        var dirs = Singleton<FileManager>.Instance?.Directories;
        if (dirs == null) return false;
        foreach (var d in dirs)
            if (d != null && d.IsChecked && File.Exists(Path.Combine(d.DirectoryInfo.FullName, "vessels", to + ".ini"))) return true;
        return false;
    }
}
