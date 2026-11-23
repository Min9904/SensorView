using System;
using AnchorChain;
using UnityEngine;

namespace SensorView;

[ACPlugin(Entry.Guid, "Sensor View", Plugin.Version)]
public class Entry : IAnchorChainMod
{
    public const string Guid = "local.sensorview";

    public void TriggerEntryPoint()
    {
        try
        {
            Plugin.Init();
        }
        catch (Exception e)
        {
            Debug.LogError($"[SensorView] failed to initialize: {e}");
            try { BepInEx.Logging.Logger.CreateLogSource("SensorView").LogError($"Failed to initialize: {e}"); } catch { }
        }
    }
}
