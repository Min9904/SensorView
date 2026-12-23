using SensorView;
using UnityEngine;

namespace SensorViewMap;

/// <summary>Which topographic look the map has now, with its settings. The looks and the user's own look file are Sensor View's (SensorViewTopo).</summary>
internal static class TopoFile
{
    private static readonly float[] _feet = { 0f, 50f, 100f, 250f, 500f, 1000f, 2500f };

    internal static (string look, float relief, float strength, float every, float safety) Now() =>
        (SensorViewTopo.Of(Rows.Topo.Value), Rows.Relief.Value / 100f, Rows.Strength.Value / 100f, _feet[Mathf.Clamp((int)Rows.Every.Value, 0, _feet.Length - 1)] * 0.3048f, Rows.Safety.Value * 0.3048f);

    internal static void Save() { if (SensorViewTopo.Save(Rows.Topo.Value)) Rows.Topo.Value = SensorViewTopoLook.OwnFile; }
}
