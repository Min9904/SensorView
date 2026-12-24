using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The settings behind the simple options menu (user 2026-12-22, menu editor layout version 201). One row of that menu often stands for
/// many of the older per-type settings ([Ship] Trails, [Ship.SAM] Trails ...): its own entry sits in [Menu] and is pushed into all of
/// them (at the start and on every change), so the drawing code keeps reading what it always read. What had no older setting (label
/// detail, guidance lines off, one switch / colour / opacity per seeker type) is read from here directly.
/// </summary>
internal static class M
{
    internal enum LabelMode { Off, NamesOnly, Full }
    /// <summary>LabelStyle.Mode without Classic, which has a switch of its own (ClassicLabels).</summary>
    internal enum LabelLook { Labels, Symbols, SymbolsOnly }
    internal enum SymbolSizeMode { FixedOnScreen, ScaleWithZoom }
    internal enum RadarOriginMode { Dish, Sensor }
    internal enum LinkMode { Off, Selected, All }
    internal enum ConeMode { Off, Search, Tracking, Both }
    internal enum SurfaceSearchMode { Slice, FullCone }
    internal enum TracerMode { Game, Dashes }
    internal enum DeadMode { Hide, Fade, Keep }
    internal enum BuoyMode { Off, SymbolOnly, Labels }
    internal enum SeabedMode { Off, Followed, All }
    internal enum StyleMode { Holographic, Flat, Plastic, CPU }
    internal enum TerrainMode { Off, Classic, Shaded, Topographic, Game }
    internal enum ButtonMode { Hidden, Folded, Shown }
    internal enum RouteMode { Off, Selected, All }
    internal enum RadarRingMode { Off, Selected, Own, All }
    internal enum RingTypeMode { Surface, Air, Both }

    /// <summary>Button texts that are not simply the value's name split into words.</summary>
    internal static readonly Dictionary<object, string> Names = new Dictionary<object, string>
    {
        [LabelMode.NamesOnly] = "Names only", [BuoyMode.SymbolOnly] = "Symbol only", [BuoyMode.Labels] = "With labels", [TerrainMode.Game] = "As in the game", [LabelLook.SymbolsOnly] = "Symbols only", [SensorView.LabelStyle.RowCount.Two] = "2", [SensorView.LabelStyle.RowCount.Three] = "3",
        [SensorView.LabelStyle.RowCount.Four] = "4", [SymbolSizeMode.FixedOnScreen] = "Fixed on screen", [SymbolSizeMode.ScaleWithZoom] = "Scale with zoom",
        [SurfaceSearchMode.FullCone] = "Full cone",
        [Units.Mode.Imperial] = "Game",
        [Units.SpeedUnit.KilometresPerHour] = "km/h", [Units.SpeedUnit.MetresPerSecond] = "m/s",
        [Plugin.VisibilityMode.Everything] = "Cheat", [Plugin.VisibilityMode.PlayerTracks] = "Fair", [Plugin.VisibilityMode.Strict] = "Strict fair", [ViewRules.HeightRule.Measured] = "As measured",
    };

    internal static ConfigEntry<LabelMode> UnitLabels, WeaponLabels;
    internal static ConfigEntry<LabelLook> LabelStyle;
    internal static ConfigEntry<SensorView.LabelStyle.RowCount> LabelRows;
    internal static ConfigEntry<SensorView.LabelStyle.SpeedKind> LabelSpeed;
    internal static ConfigEntry<bool> UnitStatus, FlightData, WeaponStatus, Trails, DropLines, Beams, GunRounds, GunCross, EndMarkers, Explosions,
        Splashes, Decoys, DecoyLabels, TowedArrays, Vds, DippingSonar, Mad, TowCables, TowedDecoys, Models, HideSymbol, FrontOnly;
    /// <summary>Layers of the view in the world that had no switch of their own (Layers.cs).</summary>
    internal static ConfigEntry<bool> Symbols, WeaponEffects, UnderwaterGear;
    internal static ConfigEntry<SensorViewTopoLook> TopoColours;
    internal static ConfigEntry<float> TopoStrength, TopoSafety;
    internal static ConfigEntry<float> ModelMinPixels, ModelOpacity, ModelGlow;
    internal static ConfigEntry<SymbolSizeMode> SymbolSize;
    internal static ConfigEntry<RadarOriginMode> RadarOrigin;
    internal static ConfigEntry<LinkMode> Links;
    internal static ConfigEntry<ConeMode> Cones;
    internal static ConfigEntry<SurfaceSearchMode> SurfaceSearch;
    internal static ConfigEntry<TracerMode> Tracers;
    internal static ConfigEntry<DeadMode> Destroyed;
    internal static ConfigEntry<BuoyMode> Sonobuoys;
    internal static ConfigEntry<SeabedMode> Seabed;
    internal static ConfigEntry<StyleMode> ModelStyle;
    internal static ConfigEntry<TerrainMode> TerrainLook;
    internal static ConfigEntry<ButtonMode> MainButton;
    internal static ConfigEntry<RouteMode> Routes;
    internal static ConfigEntry<RadarRingMode> RadarRings;
    internal static ConfigEntry<RingTypeMode> RingType;
    internal static ConfigEntry<KeyCode> HybridKey, LabelStyleKey;
    internal static ConfigEntry<bool> CrewReaction, ConeGlow, TrailsThin, RingCompass;
    /// <summary>New with the menu of 2026-12-24 (to-do 168).</summary>
    internal static ConfigEntry<bool> ClassicLabels, OverlappingLabels, Wakes, Cavitation, EdgesPlain, EdgesShaded, PlasticAircraftSolid;
    internal static ConfigEntry<float> PlasticOpacity;

    /// <summary>Aircraft solid whatever the opacity: Plastic has a switch of its own.</summary>
    internal static bool AircraftSolid => ModelStyle.Value == StyleMode.Plastic ? PlasticAircraftSolid.Value : Plugin.AircraftSolid.Value;
    /// <summary>Edge lines in the present style: one switch for the unshaded styles, one for the shaded.</summary>
    internal static bool Edges(bool unshaded) => (unshaded ? EdgesPlain : EdgesShaded).Value;
    private static ConfigEntry<int> _layout;

    private static ConfigFile _cfg;
    private static readonly List<Action> _pushes = new List<Action>();

    /// <summary>Flat model style: the plain side colour, without the glow's gain over it (Models).</summary>
    internal static float StyleGain => ModelStyle != null && ModelStyle.Value == StyleMode.Flat ? 1f / 1.6f : 1f;

    /// <summary>Binds the [Menu] entries and pushes them into the older settings (Plugin.Init, after everything else is bound).</summary>
    internal static void Bind(ConfigFile cfg)
    {
        _cfg = cfg;
        _pushes.Clear();
        Func<Cat, bool> unit = c => c.R == Role.Unit, weapon = c => c.R != Role.Unit && c.R != Role.Countermeasure, counter = c => c.R == Role.Countermeasure;

        UnitLabels = New("UnitLabels", LabelMode.Full, "Labels of units: Off, NamesOnly or Full (every value, in the label style).", v => All(Plugin.LabelsBy, v != LabelMode.Off, unit));
        UnitStatus = New("UnitLabelStatus", true, "Full unit labels: speed, altitude, status flags. Off = the name only.");
        WeaponLabels = New("WeaponLabels", LabelMode.Full, "Labels of weapons: Off, NamesOnly or Full.", v => All(Plugin.LabelsBy, v != LabelMode.Off, weapon));
        FlightData = New("WeaponLabelFlightData", true, "Full weapon labels: speed, altitude, fuel.");
        WeaponStatus = New("WeaponLabelStatus", true, "Full weapon labels: guidance state, damage and failures.");
        LabelStyle = New("LabelStyle", LabelLook.Symbols, "How full labels look: Labels (short, words), Symbols (symbols and units) or SymbolsOnly (symbols, no units).");
        ClassicLabels = New("ClassicLabels", false, "Full labels with one line for each statistic, in place of the label style, in the view and on the map.");
        OverlappingLabels = New("OverlappingLabels", false, "While Group units is off: every contact keeps its label, crowded ones say less and may lie over each other. Off: where labels would overlap, only the more important one is drawn.", v => OverlapPush());
        Plugin.GroupUnits.SettingChanged += (s, a) => OverlapPush();
        ConeGlow = New("ConeGlow", true, "A soft halo round seeker cones, like the beams' (its width and strength too). Off: cones with clean edges.");
        TrailsThin = New("ShortenCrowdedTrails", true, "Where many trails lie close together on the screen they fade out sooner, the more of them the sooner.");
        RingCompass = New("RangeRingCompass", false, "The letters N, E, S, W round the range rings.");
        CrewReaction = New("CrewReaction", true, "Behind a contact's name, for the selected unit: a tick once its crew has worked the contact out and may engage, the seconds left until then, or wait while others come first.");
        LabelRows = New("LabelRows", SensorView.LabelStyle.RowCount.Three, "Rows of the Labels / Symbols / SymbolsOnly styles: Two, Three or Four.");
        LabelSpeed = New("LabelSpeed", SensorView.LabelStyle.SpeedKind.Speed, "Speed in those styles: Speed, Relative (to the selected unit or followed weapon; minus = opening) or Both.");
        SymbolSize = New("SymbolSize", SymbolSizeMode.ScaleWithZoom, "Symbols a constant size on the screen, or a size in the world.", v => Plugin.FixedSizes.Value = v == SymbolSizeMode.ScaleWithZoom);
        // (from here on: what only switches a layer of the view in the world is read by Layers; its older per-type copies stay on, a map draws by them too)
        Symbols = New("Symbols", true, "Track symbols, drop lines, direction pointers and bearing fans in the view in the world.");
        WeaponEffects = New("WeaponEffects", true, "Gun rounds, tracers, motor flames, explosions, splashes, fires and end markers in the view in the world.");
        UnderwaterGear = New("UnderwaterGear", true, "Towed gear, dipping sonar, cables, cavitation, wakes and the sonar layer in the view in the world.");
        Trails = New("Trails", true, "Trails of units and weapons.", v => All(Plugin.TrailsBy, true));
        DropLines = New("DropLines", true, "Lines from airborne and submerged tracks to the sea surface.", v => All(Plugin.DropLinesBy, v));

        Beams = New("Beams", true, "Radar, illuminator, CIWS and laser beams of every platform.", v =>
        {
            All(Plugin.BeamsBy, true);
            Plugin.CiwsRadarBeams.Value = true;
            Plugin.ShowLasers.Value = true;
        });
        RadarOrigin = New("RadarOrigin", RadarOriginMode.Dish, "Beams start at the radar dish, or at the sensor's mounting point.", v => Plugin.BeamFromDish.Value = v == RadarOriginMode.Dish);
        Links = New("GuidanceLines", LinkMode.Selected, "Data links, command lines and wires: Off, of the selected / followed launcher, or All.", v => All(Plugin.AllLinksBy, v == LinkMode.All));
        Cones = New("SeekerCones", ConeMode.Both, "Seeker cones: Off, Search, Tracking or Both.", v =>
        {
            All(Plugin.SearchConesBy, v != ConeMode.Tracking);
            All(Plugin.TrackingConesBy, v != ConeMode.Search);
        });
        SurfaceSearch = New("SurfaceSearch", SurfaceSearchMode.Slice, "Search area of missiles at ships or land: Slice (flat sides, a curved wall on the sea at the end of its range) or FullCone.");
        // (what the Shape page had: fixed since 2026-12-24)
        _pushes.Add(() => { Plugin.SeekerFromShape.Value = true; Plugin.ObliqueCones.Value = true; });
        Seekers.Bind(cfg);

        GunRounds = New("GunRounds", true, "Shells and close-in weapon fire.", v => All(Plugin.RoundsBy, v));
        Tracers = New("CiwsTracers", TracerMode.Game, "CIWS fire as the game's tracers, or thin dashes at the simulated rounds.", v => Plugin.CiwsGameTracers.Value = v == TracerMode.Game);
        GunCross = New("GunAimCrosses", true, "A cross where a slow-firing gun aims.");
        EndMarkers = New("EndMarkers", true, "An X and the reason where a weapon ended.", v => All(Plugin.EndMarkersBy, v));
        Explosions = New("Explosions", true, "Explosions and hit flashes.", v => All(Plugin.ExplosionsBy, v));
        Splashes = New("Splashes", true, "Impacts on the sea surface.", v => All(Plugin.SplashesBy, v));
        Destroyed = New("DestroyedUnits", DeadMode.Fade, "Destroyed units: Hide, Fade after a delay, or Keep.", v =>
        {
            Plugin.ShowDestroyed.Value = v != DeadMode.Hide;
            Plugin.KeepDestroyed.Value = v == DeadMode.Keep;
        });
        Decoys = New("Countermeasures", true, "Chaff, flares, noisemakers and decoys.", v => All(Plugin.CountermeasuresBy, true));
        DecoyLabels = New("CountermeasureLabels", false, "Names and remaining time on countermeasures.", v => { All(Plugin.LabelsBy, v, counter); Plugin.CountermeasureLabels.Value = v; });

        TowedArrays = New("TowedArrays", true, "Towed sonar arrays.", v => All(Plugin.TowedBy, true));
        Vds = New("VariableDepthSonar", true, "Variable depth sonar bodies.");
        DippingSonar = New("DippingSonar", true, "A helicopter's lowered sonar.");
        Mad = New("Mad", true, "Magnetic anomaly detectors.");
        TowCables = New("TowCables", true, "Cables between towed gear and its platform.");
        TowedDecoys = New("TowedDecoys", true, "Towed acoustic decoys.");
        Wakes = New("ShipWakes", true, "Ship wakes as dots: your own and allied ships' always, others' where they sailed while your side tracked them.", v => Plugin.ShowWakeBubbles.Value = v);
        Sonobuoys = New("Sonobuoys", Plugin.ShowSonobuoys.Value ? BuoyMode.Labels : BuoyMode.Off, "Dropped sonar buoys: Off, their symbol only, or with labels (the selected one always has its label).");
        Cavitation = New("PropellerBubbles", true, "Propeller bubbles of ships and submarines within 10 nm of the ship or submarine you select or follow.", v => Plugin.AllCavitation.Value = false);
        Seabed = New("SeabedColumns", SeabedMode.Off, "Columns from submerged contacts to the sea bed: Off, Followed or All.", v =>
        {
            All(Plugin.SeabedBy, v != SeabedMode.Off);
            All(Plugin.AllSeabedBy, v == SeabedMode.All);
        });

        Models = New("Models", true, "3D models of units and weapons.", v => All(Plugin.ModelsBy, v));
        ModelMinPixels = New("ModelMinPixels", 8f, "Contacts smaller than this on the screen keep their symbol (pixels).", v => All(Plugin.ModelMinPixelsBy, v));
        HideSymbol = New("HideSymbolWithModel", true, "No symbol while the model is drawn.", v => All(Plugin.HideSymbolBy, v));
        FrontOnly = New("ModelFrontSurfaceOnly", true, "Only the model's nearest surface.", v => All(Plugin.FrontOnlyBy, v));
        ModelOpacity = New("ModelOpacity", 0.3f, "Opacity of the models in the styles Holographic and Flat (0 to 1).", v => OpacityPush());
        PlasticOpacity = New("PlasticOpacity", 0.55f, "Opacity of the models in the style Plastic (0 to 1).", v => OpacityPush());
        PlasticAircraftSolid = New("PlasticAircraftSolid", false, "Style Plastic: aircraft and helicopters solid whatever the opacity.");
        EdgesPlain = New("EdgesUnshaded", true, "Thin lines along the hard edges of the model, in the styles Holographic and Flat.");
        EdgesShaded = New("EdgesShaded", false, "Thin lines along the hard edges of the model, in the styles Plastic and CPU.");
        ModelGlow = New("ModelGlow", 1.6f, "Colour brightness of the models.", v => All(Plugin.ModelGlowBy, v));
        ModelStyle = New("ModelStyle", StyleMode.Plastic, "Holographic glows, Flat is the plain side colour, Plastic uses the game's lighting, CPU the mod's own shading.", v =>
        {
            Plugin.ModelShading.Value = v == StyleMode.Plastic || v == StyleMode.CPU;
            Plugin.ShadeGameLighting.Value = v == StyleMode.Plastic;
            Plugin.ShadeOnGpu.Value = false;
            Plugin.ShadeFallback.Value = v == StyleMode.CPU ? Plugin.ShadeFallbackMode.CpuShading : Plugin.ShadeFallbackMode.Flat;
            OpacityPush();
        });
        TerrainLook = New("Terrain", TerrainMode.Topographic, "Terrain: Off, Classic, Shaded, Topographic, or Game (the ground as the game draws it).", v =>
        {
            Plugin.ShowTerrain.Value = v != TerrainMode.Off;
            if (v != TerrainMode.Off && v != TerrainMode.Game)
                Plugin.TerrainLook.Value = v == TerrainMode.Classic ? Plugin.TerrainLookMode.Classic : v == TerrainMode.Shaded ? Plugin.TerrainLookMode.Shaded : Plugin.TerrainLookMode.Topographic;
        });

        TopoColours = New("TerrainTopoLook", SensorViewTopoLook.StandardNight, "Terrain on Topographic: which look (those of the R.A.T.S. Topographic Map; Cold is Sensor View's own; OwnFile: the look file changed last in BepInEx/config/SeaPowerTopo/themes).");
        TopoStrength = New("TerrainTopoStrength", 1f, "Terrain on Topographic: how strongly its colours cover a plain gray (1 = as the look has it).");
        TopoSafety = New("TerrainTopoSafetyFeet", 100f, "Terrain on Topographic, look EcdisDay: the depth in feet where shallow water ends.");
        string[] looks = SensorViewTopo.Names;
        for (int i = 0; i < looks.Length; i++) Names[(SensorViewTopoLook)i] = looks[i];

        MainButton = New("MainButton", ButtonMode.Shown, "The main button: Hidden, Folded to an arrow, or Shown.", v =>
        {
            Plugin.ShowButton.Value = v != ButtonMode.Hidden;
            Plugin.ButtonCollapsed.Value = v == ButtonMode.Folded;
        });
        Routes = New("Routes", RouteMode.Selected, "Predicted routes and search patterns: Off, of the selected / followed weapon, or All.", v =>
        {
            All(Plugin.RoutesBy, v != RouteMode.Off);
            All(Plugin.AllRoutesBy, v == RouteMode.All);
        });
        RadarRings = New("RadarRings", RadarRingMode.Off, "Radar range rings: Off, of the selected unit, your side, or every unit.", v =>
        {
            Plugin.ShowRadarRings.Value = v != RadarRingMode.Off;
            Plugin.RingsFor.Value = v == RadarRingMode.All ? Plugin.RingScope.All : v == RadarRingMode.Own ? Plugin.RingScope.Own : Plugin.RingScope.Selected;
        });
        RingType = New("RadarRingType", RingTypeMode.Both, "Radar rings against surface targets, air targets, or both.", v =>
        {
            Plugin.RingsSurface.Value = v != RingTypeMode.Air;
            Plugin.RingsAir.Value = v != RingTypeMode.Surface;
        });
        LabelStyleKey = cfg.Bind("General", "LabelStyleKey", KeyCode.None, "Goes on to the next label style in a mission: Labels, Symbols, SymbolsOnly.");
        HybridKey = cfg.Bind("General", "HybridKey", KeyCode.None, "Switches hybrid view on and off in a mission.");

        // rows that use the older single setting itself: it is copied into its per-section copies
        Mirror(LookSettings.ConeOpacity); Mirror(LookSettings.MunitionConeWidth); Mirror(LookSettings.SeekerFramePosition); Mirror(LookSettings.SeekerFovFill);
        Mirror(LookSettings.BeamGlowWidth); Mirror(LookSettings.BeamGlowStrength); Mirror(LookSettings.SurfaceSearchFanDeg);
        Mirror(LookSettings.FastGunRpm);
        Mirror(LookSettings.WeaponTrailSeconds); Mirror(LookSettings.DeathMarkerSeconds); Mirror(LookSettings.ExplosionSeconds); Mirror(LookSettings.ExplosionOpacity);
        Mirror(LookSettings.SeekerFromShape); Mirror(LookSettings.ObliqueCones); Mirror(LookSettings.RoundedConeEnds); Mirror(LookSettings.SoftBeams);
        Mirror(LookSettings.ClipAtSea); Mirror(LookSettings.GameLookJets); Mirror(LookSettings.MunitionsOpaque);
        Mirror(LookSettings.CarriedMunitions); Mirror(LookSettings.CountermeasureLabels); Mirror(LookSettings.ChaffPuffs); Mirror(LookSettings.DecoyCaptureLines);
        Mirror(LookSettings.GameLookCountermeasures);

        _layout = cfg.Bind("Menu", "Layout", 0, "Internal: version of the options menu's settings (1 = the simple menu of 2026-12-22).");
        if (_layout.Value < 1) Migrate();
        if (_layout.Value < 2) NewCpuLook();
        if (_layout.Value < 3) NewMenu();
        foreach (Action push in _pushes) push();
    }

    private static ConfigEntry<T> New<T>(string key, T standard, string description, Action<T> push = null)
    {
        ConfigEntry<T> e = _cfg.Bind("Menu", key, standard, description);
        if (push == null) return e;
        void Do() { try { push(e.Value); } catch (Exception x) { Plugin.LogOnce("menu-push-" + key, x); } }
        e.SettingChanged += (s, a) => Do();
        _pushes.Add(Do);
        return e;
    }

    private static void OpacityPush()
    {
        if (ModelStyle == null || PlasticOpacity == null) return;   // (still being bound)
        All(Plugin.ModelOpacityBy, ModelStyle.Value == StyleMode.Plastic ? PlasticOpacity.Value : ModelOpacity.Value);
    }

    private static void OverlapPush()
    {
        Plugin.EveryLabel.Value = OverlappingLabels.Value && !Plugin.GroupUnits.Value;
        Plugin.HideOverlappingLabels.Value = !Plugin.EveryLabel.Value;
    }

    private static void All<T>(PerCat<T> p, T value, Func<Cat, bool> which = null)
    {
        foreach (var (cat, e) in p.Slots) if (which == null || which(cat)) e.Value = value;
    }

    private static void Mirror<T>(LookSettings.Look<T> look)
    {
        void Do() { foreach (var (_, e) in look.By.Slots) e.Value = look.Global.Value; }
        look.Global.SettingChanged += (s, a) => Do();
        _pushes.Add(Do);
    }

    /// <summary>
    /// First start with the simple menu: a copy of the settings file is kept (*.before-simple-menu), then every setting that has no row of
    /// its own any more goes back to its default, so nothing stays changed where the menu cannot show it. Rows that use an older
    /// setting as it is keep the player's value.
    /// </summary>
    private static void Migrate()
    {
        try
        {
            string path = _cfg.ConfigFilePath;
            if (File.Exists(path) && !File.Exists(path + ".before-simple-menu")) File.Copy(path, path + ".before-simple-menu");
        }
        catch (Exception e) { Plugin.LogOnce("menu-migrate-backup", e); }
        SettingsCatalog.Build();
        var shown = new HashSet<ConfigEntryBase>();
        foreach (MenuItem it in SettingsCatalog.All) foreach (ConfigEntryBase e in it.Entries) shown.Add(e);
        foreach (ConfigEntryBase e in Hidden()) if (e != null && !shown.Contains(e)) e.BoxedValue = e.DefaultValue;
        _layout.Value = 1;
        Plugin.Log.LogInfo("Options: simple menu, settings without a row put back to their defaults (old file kept as *.before-simple-menu).");
    }

    /// <summary>
    /// The CPU model style is matte since 2026-12-23 (user, after War Thunder's sensor view), with new defaults. A settings file has the old ones written out: each value nobody
    /// had changed goes to the new default, a changed one stays.
    /// </summary>
    private static void NewCpuLook()
    {
        int n = 0;
        foreach (var (e, old) in new[]
        {
            (Plugin.ShadeLightAngle, -140f), (Plugin.ShadeLightHeight, 55f), (Plugin.ShadeSoftness, 0.45f), (Plugin.ShadeDark, 0.25f), (Plugin.ShadeGlow, 0.3f), (Plugin.ShadeGlowWhite, 0.55f),
            (Plugin.ShadeRim, 1f), (Plugin.ShadeRimWidth, 0.8f), (Plugin.ShadeContrast, 1.15f), (Plugin.ShadeSaturation, 1.2f),
        })
            if (Mathf.Abs(e.Value - old) < 1e-4f) { e.Value = (float)e.DefaultValue; n++; }
        _layout.Value = 2;
        Plugin.Log.LogInfo($"Options: CPU model style, {n} of 10 values moved to the new look's defaults.");
    }

    /// <summary>
    /// The menu of 2026-12-24 (to-do 168). What a file holds from before goes to its successor; a removed choice (Compact, Classic, Fan ...) cannot be read any more and falls to the
    /// new standard by itself. New standards of the looks: only values nobody had changed move. A copy of the file is kept first (*.before-menu-2026-12-24).
    /// </summary>
    private static void NewMenu()
    {
        try
        {
            string path = _cfg.ConfigFilePath;
            if (File.Exists(path) && !File.Exists(path + ".before-menu-2026-12-24")) File.Copy(path, path + ".before-menu-2026-12-24");
        }
        catch (Exception e) { Plugin.LogOnce("menu-3-backup", e); }
        int n = 0;
        void Move(ConfigEntry<float> e, float old, float to) { if (Mathf.Abs(e.Value - old) < 1e-4f && Mathf.Abs(old - to) > 1e-4f) { e.Value = to; n++; } }
        if (string.Equals(Plugin.Orphan(_cfg, "Menu", "Wakes"), "Off", StringComparison.OrdinalIgnoreCase)) Wakes.Value = false;
        if (Plugin.EveryLabel.Value || !Plugin.HideOverlappingLabels.Value) OverlappingLabels.Value = true;
        EdgesPlain.Value = Plugin.ModelEdges.Value != Plugin.EdgeMode.Off;
        EdgesShaded.Value = Plugin.ModelEdges.Value == Plugin.EdgeMode.Always;
        if (Plugin.MinimumVolume.Value <= 0f) { Plugin.KeepMinimumVolume.Value = false; Plugin.MinimumVolume.Value = (float)Plugin.MinimumVolume.DefaultValue; }
        Move(Plugin.MunitionConeWidth, 0.3f, 0.1f); Move(Plugin.SeekerFovFill, 1f, 0.3f);
        // CPU: "Night edge", Plastic: "Glassy" (user 2026-12-24, from pictures)
        Move(Plugin.ShadeLightAngle, -45f, -135f); Move(Plugin.ShadeLightHeight, 45f, 20f); Move(Plugin.ShadeDark, 0.36f, 0.14f); Move(Plugin.ShadeGlowWhite, 0.3f, 0.1f);
        Move(Plugin.ShadeRim, 0f, 1f); Move(Plugin.ShadeRimWidth, 0.35f, 0.45f); Move(Plugin.ShadeBounce, 0.5f, 0.3f);
        if (Plugin.ShadeOutline.Value) { Plugin.ShadeOutline.Value = false; n++; }
        // (1 and 0.4: the user's own numbers from before this look was picked)
        if (Mathf.Abs(Plugin.ShadeGameSmoothness.Value - 1f) < 1e-4f && Mathf.Abs(Plugin.ShadeGameMetallic.Value - 0.4f) < 1e-4f) { Plugin.ShadeGameSmoothness.Value = 0.9f; Plugin.ShadeGameMetallic.Value = 0.2f; n += 2; }
        Move(Plugin.ShadeGameSmoothness, 0.2f, 0.9f); Move(Plugin.ShadeGameMetallic, 0.3f, 0.2f);
        _layout.Value = 3;
        Plugin.Log.LogInfo($"Options: menu of 2026-12-24, {n} look values moved to the new standards (old file kept as *.before-menu-2026-12-24).");
    }

    /// <summary>Look settings the menu used to show and no longer does.</summary>
    private static IEnumerable<ConfigEntryBase> Hidden() => new ConfigEntryBase[]
    {
        Plugin.FairModels,
        Plugin.ShowOwnWeapons, Plugin.ShowOtherWeapons, Plugin.ShowWeaponsAtUs, Plugin.UnitStats,
        Plugin.GameEffectsOverlay, Plugin.GameLookEffects, Plugin.GameLookTint, Plugin.GameLookCountermeasures,
        Plugin.TerrainSunAzimuth, Plugin.TerrainSunHeight,
    };
}

/// <summary>
/// One switch, colour and opacity per seeker type and phase (search / tracking). A colour "" or an opacity -1 follows the shared value
/// (the seeker's usual colour; Cone opacity, half of it while searching; Return opacity for semi-active radar and laser).
/// </summary>
internal static class Seekers
{
    internal enum Type { Active, Semi, Infrared, TV, AntiRadiation, Laser, Sonar, Wake, HomeOnJam }
    internal static readonly string[] Names = { "Active radar", "Semi-active radar", "Infrared", "TV", "Anti-radiation", "Laser", "Sonar", "Wake homing", "Home on jam" };
    internal const int Count = 9;
    internal static bool HasSearch(Type t) => t != Type.Semi && t != Type.Laser && t != Type.HomeOnJam;

    // [type, 0 = search / 1 = tracking]; null where the type has no search cone
    internal static readonly ConfigEntry<bool>[,] On = new ConfigEntry<bool>[Count, 2];
    internal static readonly ConfigEntry<string>[,] Colour = new ConfigEntry<string>[Count, 2];
    internal static readonly ConfigEntry<float>[,] Opacity = new ConfigEntry<float>[Count, 2];

    internal static void Bind(ConfigFile cfg)
    {
        for (int i = 0; i < Count; i++)
            for (int p = 0; p < 2; p++)
            {
                var t = (Type)i;
                if (p == 0 && !HasSearch(t)) continue;
                string k = t + (p == 0 ? "Search" : "Tracking");
                On[i, p] = cfg.Bind("Seekers", k, !(t == Type.AntiRadiation && p == 0), Names[i] + (p == 0 ? ": the field of view before lock." : ": the path to a locked target."));
                Colour[i, p] = cfg.Bind("Seekers", k + "Colour", "", "Colour of that cone (hex RRGGBB); empty = the shared colour.");
                Opacity[i, p] = cfg.Bind("Seekers", k + "Opacity", -1f, "Opacity of that cone (0 to 1); -1 = the shared opacity.");
            }
    }

    internal static Type Of(SeekerBase seeker) => Of(seeker?._guidanceType);

    private static Type Of(AmmunitionParameters.GuidanceType? guidance)
    {
        switch (guidance)
        {
            case AmmunitionParameters.GuidanceType.ActiveRadarHoming: return Type.Active;
            case AmmunitionParameters.GuidanceType.SemiActiveRadarHoming: return Type.Semi;
            case AmmunitionParameters.GuidanceType.AntiRadiationHoming: return Type.AntiRadiation;
            case AmmunitionParameters.GuidanceType.TVHoming: return Type.TV;
            case AmmunitionParameters.GuidanceType.LaserHoming: return Type.Laser;
            case AmmunitionParameters.GuidanceType.ActiveSonarHoming:
            case AmmunitionParameters.GuidanceType.PassiveSonarHoming:
            case AmmunitionParameters.GuidanceType.ActivePassiveSonarHoming: return Type.Sonar;
            case AmmunitionParameters.GuidanceType.WakeHoming: return Type.Wake;
            default: return Type.Infrared;
        }
    }

    /// <summary>This seeker type's cone is on in this phase (Seeker cones and the type's own switch).</summary>
    internal static bool Shows(Type t, bool tracking)
    {
        // (off in the view in the world: a map still has them, by its own layer; it may have a choice of its own too)
        int own = Views.Now?.SeekerCones ?? 0;
        M.ConeMode m = own >= 1 && own <= 3 ? (M.ConeMode)own : M.Cones.Value;
        if (m == M.ConeMode.Off ? Views.Now == null : m == (tracking ? M.ConeMode.Search : M.ConeMode.Tracking)) return false;
        ConfigEntry<bool> e = On[(int)t, tracking ? 1 : 0];
        return e != null && e.Value;
    }

    internal static ConfigEntry<string> SharedColour(Type t) => Style.EntryNamed(
        t == Type.Active || t == Type.AntiRadiation ? "Radar" : t == Type.Semi ? "SemiActiveReceiveLink" : t == Type.Laser ? "Laser"
        : t == Type.Sonar || t == Type.Wake ? "Sonar" : t == Type.HomeOnJam ? "Jamming" : "InfraredSeeker");

    private static readonly Dictionary<string, Color> _parsed = new Dictionary<string, Color>();

    internal static Color ColourOf(Type t, bool tracking, Color shared)
    {
        string hex = Colour[(int)t, tracking ? 1 : 0]?.Value;
        if (string.IsNullOrEmpty(hex)) return shared;
        if (!_parsed.TryGetValue(hex, out Color c))
        {
            if (!ColorUtility.TryParseHtmlString("#" + hex.Trim().TrimStart('#'), out c)) c = shared;
            if (_parsed.Count > 200) _parsed.Clear();   // (dragging in the colour wheel)
            _parsed[hex] = c;
        }
        return c;
    }

    /// <summary>The look of a weapon's search cone before it is fired (SensorViewApi.PlannedSeeker): what Scene.WeaponLinks will give it.</summary>
    internal static bool Planned(AmmunitionParameters ap, ObjectBase target, out Color colour, out float opacity, out float ceilingDeg)
    {
        colour = default;
        opacity = 0f;
        ceilingDeg = -1f;
        if (ap == null) return false;
        const AmmunitionParameters.GuidanceType none = AmmunitionParameters.GuidanceType.None;
        AmmunitionParameters.GuidanceType g = target is LandUnit && ap._landAttackGuidanceType != none ? ap._landAttackGuidanceType
            : target is Vessel && ap._vesselAttackGuidanceType != none ? ap._vesselAttackGuidanceType : ap._guidanceType;
        Type t = Of(g);
        bool tracking = !HasSearch(t);
        if (!Shows(t, tracking)) return false;
        if (!ColorUtility.TryParseHtmlString("#" + SharedColour(t)?.Value?.Trim().TrimStart('#'), out Color shared)) shared = Style.Radar;
        colour = ColourOf(t, tracking, shared);
        opacity = OpacityOf(t, tracking);
        bool atAir = target != null ? target.IsAirUnit || target is WeaponBase : ap.TypicalTargetAlt > 0f;
        if (!atAir && ap._type == Ammunition.Type.Missile && M.SurfaceSearch.Value == M.SurfaceSearchMode.Slice && Plugin.SurfaceSearchFanDeg.Value > 0f) ceilingDeg = Plugin.SurfaceSearchFanDeg.Value;
        return true;
    }

    /// <summary>The opacity a cone follows until it has its own.</summary>
    internal static float SharedOpacity(Type t, bool tracking) => t == Type.Semi || t == Type.Laser ? Plugin.ReceiveConeOpacity.Value : Plugin.ConeOpacity.Value * (tracking ? 1f : 0.5f);

    internal static float OpacityOf(Type t, bool tracking)
    {
        float v = Opacity[(int)t, tracking ? 1 : 0]?.Value ?? -1f;
        return v >= 0f ? v : SharedOpacity(t, tracking);
    }
}
