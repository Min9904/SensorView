using System;

namespace SensorView;

/// <summary>
/// API 10 (2026-12-23): what a Sensor View picture is made of. Every picture has its own set: the view in the world the options menu's "Layers" (user: "people who
/// just want a 3d map ... should have the in world view though, so like just the terrain, models, sea grid, make it option accessible rather than a single
/// option"), a camera view SensorViewCameraView.Layers.
/// </summary>
[Flags]
public enum SensorViewLayers
{
    None = 0,
    /// <summary>Land and sea bed.</summary>
    Terrain = 1,
    SeaGrid = 2,
    Models = 4,
    /// <summary>Track symbols and what else marks a contact: drop lines, direction pointers, error ellipses, bearing fans, mines, sonobuoys.</summary>
    Symbols = 8,
    Labels = 16,
    Trails = 32,
    /// <summary>Radar, illuminator, CIWS and laser beams, jamming.</summary>
    Beams = 64,
    SeekerCones = 128,
    /// <summary>Data links, command lines, wires, planned routes.</summary>
    GuidanceLines = 256,
    /// <summary>Gun rounds, tracers, motor flames, explosions, splashes, fires, end markers.</summary>
    WeaponEffects = 512,
    /// <summary>Chaff, flares, noisemakers and the lines to them.</summary>
    Decoys = 1024,
    /// <summary>Towed arrays, variable-depth and dipping sonar, MAD, towed decoys, cables, cavitation, wakes, sonar layer and pings.</summary>
    Underwater = 2048,
    All = 4095,
}

/// <summary>
/// Which layers the picture being drawn has. Nearly every draw site asks Features.Ours, and that asks here. The view in the world has no list of its own: a layer is the
/// setting that always switched it (Trails, Beams ...); only Symbols, Weapon effects and Underwater gear got new ones. Those settings must not take
/// things out of a map, so the older per-type copies of the plain switches stay on (MenuSettings) and this decides. While contacts are collected (no picture
/// is being drawn) a layer counts as on when any picture wants it.
/// </summary>
internal static class Layers
{
    private static readonly SensorViewLayers[] _of = new SensorViewLayers[Enum.GetValues(typeof(Feature)).Length];
    private static SensorViewLayers _main = SensorViewLayers.All, _any = SensorViewLayers.All;

    /// <summary>The view in the world is being drawn (Runner).</summary>
    internal static bool DrawingMain;

    static Layers()
    {
        void Set(SensorViewLayers layer, params Feature[] features) { foreach (Feature f in features) _of[(int)f] = layer; }
        Set(SensorViewLayers.Terrain, Feature.Terrain);
        Set(SensorViewLayers.SeaGrid, Feature.Grid);
        Set(SensorViewLayers.Models, Feature.Models);
        Set(SensorViewLayers.Symbols, Feature.Symbols, Feature.Fans);
        Set(SensorViewLayers.Labels, Feature.Labels);
        Set(SensorViewLayers.Trails, Feature.Trails);
        Set(SensorViewLayers.Beams, Feature.Beams, Feature.CiwsBeams, Feature.Lasers, Feature.Jamming, Feature.RadarRings);
        Set(SensorViewLayers.SeekerCones, Feature.SeekerCones);
        Set(SensorViewLayers.GuidanceLines, Feature.Links, Feature.Routes);
        Set(SensorViewLayers.WeaponEffects, Feature.Rounds, Feature.Explosions, Feature.EndMarkers, Feature.Fires);
        Set(SensorViewLayers.Underwater, Feature.Wakes, Feature.Layer, Feature.Cavitation, Feature.Pings, Feature.Cables, Feature.CablesTowed, Feature.CablesVds,
            Feature.CablesDipping, Feature.CablesMad, Feature.CablesDecoys);
    }

    internal static SensorViewLayers Of(Feature f) => _of[(int)f];

    /// <summary>The view in the world's own, as the settings were at the start of this frame.</summary>
    internal static SensorViewLayers Main => _main;

    internal static SensorViewLayers Now
    {
        get
        {
            SensorViewCameraView view = Views.Now;
            return view != null ? view.Plain ? _main : view.Layers : DrawingMain ? _main : _any;
        }
    }

    internal static bool On(SensorViewLayers layer) => (Now & layer) != 0;

    /// <summary>Once a frame, before the contacts are collected.</summary>
    internal static void Read()
    {
        SensorViewLayers l = SensorViewLayers.None;
        if (M.TerrainLook.Value != M.TerrainMode.Off) l |= SensorViewLayers.Terrain;
        if (Plugin.ShowGrid.Value) l |= SensorViewLayers.SeaGrid;
        if (M.Models.Value) l |= SensorViewLayers.Models;
        if (M.Symbols.Value) l |= SensorViewLayers.Symbols;
        if (Labels) l |= SensorViewLayers.Labels;
        if (M.Trails.Value) l |= SensorViewLayers.Trails;
        if (M.Beams.Value) l |= SensorViewLayers.Beams;
        if (M.Cones.Value != M.ConeMode.Off) l |= SensorViewLayers.SeekerCones;
        if (M.Links.Value != M.LinkMode.Off) l |= SensorViewLayers.GuidanceLines;
        if (M.WeaponEffects.Value) l |= SensorViewLayers.WeaponEffects;
        if (M.Decoys.Value) l |= SensorViewLayers.Decoys;
        if (M.UnderwaterGear.Value) l |= SensorViewLayers.Underwater;
        _main = l;
        _any = (Runner.On ? l : SensorViewLayers.None) | Views.Wanted;
    }

    // ---- the settings with more than two values, as a switch (the menu's Layers): off, and back to what it was ----

    private static M.LabelMode _units = M.LabelMode.Full, _weapons = M.LabelMode.Full;
    private static M.TerrainMode _terrain = M.TerrainMode.Topographic;
    private static M.ConeMode _cones = M.ConeMode.Both;
    private static M.LinkMode _links = M.LinkMode.Selected;

    internal static bool Labels
    {
        get => M.UnitLabels.Value != M.LabelMode.Off || M.WeaponLabels.Value != M.LabelMode.Off;
        set
        {
            if (value == Labels) return;
            if (!value) { _units = M.UnitLabels.Value; _weapons = M.WeaponLabels.Value; }
            M.UnitLabels.Value = value ? _units : M.LabelMode.Off;
            M.WeaponLabels.Value = value ? _weapons : M.LabelMode.Off;
        }
    }

    internal static bool Terrain
    {
        get => M.TerrainLook.Value != M.TerrainMode.Off;
        set { if (value != Terrain) { if (!value) _terrain = M.TerrainLook.Value; M.TerrainLook.Value = value ? _terrain : M.TerrainMode.Off; } }
    }

    internal static bool Cones
    {
        get => M.Cones.Value != M.ConeMode.Off;
        set { if (value != Cones) { if (!value) _cones = M.Cones.Value; M.Cones.Value = value ? _cones : M.ConeMode.Off; } }
    }

    internal static bool Links
    {
        get => M.Links.Value != M.LinkMode.Off;
        set { if (value != Links) { if (!value) _links = M.Links.Value; M.Links.Value = value ? _links : M.LinkMode.Off; } }
    }
}
