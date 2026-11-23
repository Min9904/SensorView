using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Where a guidance link really leaves its launcher when the guiding system is a pod - the AN/AWW-9 datalink pod of the Walleye II.
/// The game loads a container's sensor (WeaponSystemHardpoint.LoadSensorSystem, section "ContainerSS&lt;n&gt;") on a dummy mount at the
/// unit's centre, while the pod's model hangs on its station. Found the game's way: the hardpoint whose associated sensors hold the system,
/// the station of its current loadout carrying a container (ammunition Type=Container) whose [SensorSystems] name that system, and the
/// station's position (plus a "|variant" offset and first position) in the unit's visible-objects space, as
/// WeaponSystemHardpoint.LoadWeaponContainerObject places the pod. Cached per system; no module found = the caller's default end.
/// </summary>
internal static class Modules
{
    private static readonly Dictionary<SensorSystem, (Transform space, Vector3 local)?> _pods = new Dictionary<SensorSystem, (Transform, Vector3)?>();

    internal static void Forget() => _pods.Clear();

    internal static bool TryPod(SensorSystem guide, out Vector3 world)
    {
        world = default;
        if (guide == null || guide._sectionName == null || !guide._sectionName.StartsWith("ContainerSS", StringComparison.Ordinal)) return false;
        if (!_pods.TryGetValue(guide, out var found))
        {
            try { found = Find(guide); }
            catch (Exception e) { Plugin.LogOnce("pod", e); found = null; }
            if (_pods.Count > 300) _pods.Clear();
            _pods[guide] = found;
        }
        if (found == null || found.Value.space == null) return false;
        world = found.Value.space.TransformPoint(found.Value.local);
        return true;
    }

    private static (Transform, Vector3)? Find(SensorSystem guide)
    {
        ObjectBase owner = guide._baseObject;
        ObjectBaseParameters obp = owner != null ? owner._obp : null;
        if (obp == null || obp._visibleObjectsParent == null || string.IsNullOrEmpty(obp._objectIniName)) return null;
        IniHandler unit = Utils.openIniFile(owner.IsAirUnit ? "/aircraft" : "/vessels", "/" + obp._objectIniName + ".ini", logErrors: false);
        if (unit == null) return null;
        foreach (WeaponSystem ws in obp._weaponSystems)
        {
            if (!(ws is WeaponSystemHardpoint hp) || hp._vwp == null || !hp._vwp._associatedSensors.Contains(guide)) continue;
            string sec = hp._sectionName, load = sec + hp._loadoutType;
            int stations = unit.readValue(sec, "NumberOfStations", 1, performLogging: false);
            for (int j = 1; j <= stations; j++)
            {
                string[] parts = unit.readValue(load, "Station" + j, "", performLogging: false).Split('|');
                string ammo = parts[0].Trim();
                if (ammo.Length == 0) continue;
                ammo = Utils.ResolveDateBasedAmmo(unit, ammo);
                if (string.IsNullOrEmpty(ammo)) continue;
                IniHandler pod = Utils.openIniFile("/ammunition", "/" + ammo + ".ini", logErrors: false);
                if (pod == null || pod.readValue("General", "Type", "", performLogging: false).ToLowerInvariant() != "container"
                    || !NamesSystem(pod, guide._systemName)) continue;
                Vector3 p = unit.readValue(sec, "Station" + j, Vector3.zero, performLogging: false);
                if (parts.Length > 1)
                {
                    string variant = parts[1].Trim();
                    Vector3 rot = unit.readValue(sec, $"Station{j}Rotation", Vector3.zero, performLogging: false);
                    p += unit.readValue(sec, variant + "Offset", Vector3.zero, performLogging: false);
                    List<Vector3> list = unit.readValue(sec, variant + "Positions", new List<Vector3>(), performLogging: false);
                    if (list != null && list.Count > 0) p += Quaternion.Euler(rot) * list[0];
                }
                return (obp._visibleObjectsParent.transform, p);
            }
        }
        return null;
    }

    private static bool NamesSystem(IniHandler pod, string system)
    {
        int n = pod.readValue("SensorSystems", "NumberOfSensorSystems", 0, performLogging: false);
        for (int i = 1; i <= n; i++)
            if (string.Equals(pod.readValue("SensorSystem" + i, "SystemName", "", performLogging: false), system, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
