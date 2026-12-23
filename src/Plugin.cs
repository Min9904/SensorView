using System.Collections.Generic;
using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using BepInEx.Logging;
using SeaPower;
using UnityEngine;

namespace SensorView;

internal static class Plugin
{
    internal const string Version = "0.1.0";
    internal const string ConfigFileName = "SensorView.cfg";

    internal static ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("SensorView");

    internal enum VisibilityMode { Everything, PlayerTracks, Strict }
    internal enum RingScope { Selected, Own, All }

    internal static ConfigEntry<bool> Enabled, ShowButton, StartOn, HybridView, ShowLabels, ShowGrid, ShowVelocity, ShowDropLines, SeabedColumns, ShowOwnUnits;
    internal static ConfigEntry<float> PrecisionMarginNm, FreezeAboveNm;
    internal static ConfigEntry<bool> ContactEllipses, MapContacts, SteadyContacts;
    internal static ConfigEntry<float> LostFadeSeconds;
    internal static ConfigEntry<bool> GameEffectsOverlay;
    internal static ConfigEntry<bool> GameLookEffects, GameLookJets, GameLookCountermeasures;   // the game's effects, tinted (GameFx.cs)
    internal static ConfigEntry<float> GameLookTint;
    internal static ConfigEntry<bool> CompatGuidedShells, CompatMetricUnits;   // [Compat] built-in support for other mods
    internal static ConfigEntry<bool> ShowExtensions, HorizonLimit, ShowBeams, ShowRadial, ShowWeaponData, ShowAir, ShowSurface, ShowSub, ShowGround;
    internal static ConfigEntry<bool> ShowFriendly, ShowNeutral, ShowHostile, ShowUnknown, ShowOwnWeapons, ShowOtherWeapons, ShowWeaponsAtUs;
    internal static ConfigEntry<bool> HideOverlappingLabels, EveryLabel, ShowTrails, FullMode, CiwsGameTracers, CiwsRadarBeams;
    internal static ConfigEntry<bool> GroupSalvos, GroupUnits;
    internal static ConfigEntry<float> SalvoRadiusPixels;
    // the ships' gear, split out of Jammers (BeamsBy) and Towed arrays (TowedBy) - menu layout editor v4, ships only
    internal static ConfigEntry<bool> ShipMad, ShipVds, ShipTowedDecoys, ShipTowCables;
    internal static ConfigEntry<float> TrailSeconds;
    internal static ConfigEntry<float> DrawDistanceNm, MinimumVolume, FixedVolume;
    internal static ConfigEntry<float> DishAimTolerance;
    internal static ConfigEntry<bool> ClipAtSea;
    internal static ConfigEntry<float> SurfaceSearchFanDeg;
    internal static ConfigEntry<string> MenuTab;
    internal static ConfigEntry<string> ExtensionsOff, FeatureOwners;
    internal static ConfigEntry<bool> ButtonCollapsed;
    internal static ConfigEntry<bool> CarriedMunitions, SeaSkimmerCut;
    internal static ConfigEntry<float> SeaSkimmerEndHeightM, SeaSkimmerStartPercent;
    internal static ConfigEntry<string> MenuFolds;
    internal static ConfigEntry<float> MenuScale, MenuX, MenuY;
    /// <summary>SensorView.cfg (the options menu lists, resets and saves presets of its entries).</summary>
    internal static ConfigFile Cfg;

    /// <summary>"Show all units" on (Everything): every unit and weapon at its true position; off = fair mode.</summary>
    internal static bool AllUnits => Visibility.Value == VisibilityMode.Everything;

    /// <summary>Fair or Strict fair: only what your side has tracked (every former "PlayerTracks" test).</summary>
    internal static bool Fair => Visibility.Value != VisibilityMode.Everything;

    /// <summary>
    /// Strict fair (to-do 120, user 2026-12-17): no more than the game's map or its 3D view would show. Own units keep everything;
    /// identified allies and neutrals the fair-mode rules; every other contact (enemy, unidentified) is a name label at the map's
    /// position and nothing else (Runner.StrictOutsider, Contact.LabelOnly).
    /// </summary>
    internal static bool Strict => Visibility.Value == VisibilityMode.Strict;

    /// <summary>The game's Hide Unidentified In 3D before Strict was chosen: "on" / "off", "" outside Strict (Runner.FollowHideOption).</summary>
    internal static ConfigEntry<string> StrictReturn;

    /// <summary>"Full mode" on: none of the focus-only limits (routes, links, cavitation, seabed columns, wakes, destroyed units fading);
    /// separate from Show all units - in fair mode the fair rule still decides what may be seen.</summary>
    /// <summary>Everything the old Full mode lifted is on (every route / link / sea bed column, every wake, all cavitation, wrecks
    /// kept) - for the QA log and the extension API; Full mode itself became those switches (user 2026-11-02).</summary>
    internal static bool Full => AllRoutesBy != null && AllRoutesBy.All && AllLinksBy.All && AllSeabedBy.All && AllCavitation.Value && KeepDestroyed.Value;

    // per-type copies of the shared switches (options menu tabs Ship / Air / Anti-surface / Anti-air / Etc, user 2026-11-02)
    internal static PerCat<bool> CountermeasuresBy, TowedBy;
    internal static ConfigEntry<bool> ShowSurvivors;

    /// <summary>The towed gear switch of the unit kind that owns it.</summary>
    internal static bool TowedOn(ObjectBase owner) => TowedBy.On(new Cat(Cats.KindOf(owner), Role.Unit));
    internal static PerCat<bool> LabelsBy, ModelsBy, FrontOnlyBy, HideSymbolBy, TrailsBy, BeamsBy, DropLinesBy, SeabedBy, SearchConesBy,
        TrackingConesBy, RoutesBy, EndMarkersBy, WeaponDataBy, WeaponStatesBy, RoundsBy, ExplosionsBy, SplashesBy, AllRoutesBy, AllLinksBy, AllSeabedBy;
    internal static PerCat<float> ModelOpacityBy, ModelGlowBy, ModelMinPixelsBy;
    internal static ConfigEntry<bool> AllCavitation, KeepDestroyed, PerTypeMigrated;
    internal static ConfigEntry<float> WeaponTrailSeconds;
    internal static ConfigEntry<int> PerTypeLayout;
    internal static ConfigEntry<float> FillLayerCap;
    // the old top view window (TopView.cs), back for comparison with the mod Sensor View Map
    internal enum ScreenCorner { TopLeft, TopRight, BottomLeft, BottomRight }
    internal static ConfigEntry<float> TopViewRangeNm, TopViewSize, TopViewX, TopViewY, TopViewEveryFrames;
    internal static ConfigEntry<bool> TopViewEnabled, TopViewWindow, TopViewMinimap;
    internal static ConfigEntry<ScreenCorner> TopViewCorner;

    /// <summary>
    /// The horizon limit: a switch of "Show all units, enemy" (Mode tab, listed only while that is on; back on whenever it is turned
    /// off), never in fair mode, where your side's tracks are drawn wherever they are. A contact is drawn only within the camera's
    /// geometric horizon plus its own height's horizon.
    /// </summary>
    internal static bool Horizon => AllUnits && HorizonLimit.Value;
    internal static ConfigEntry<VisibilityMode> Visibility;
    internal static ConfigEntry<bool> ShowModels, ForceModels, GlowBloom, ShowCountermeasures, ShowDeathMarkers;
    internal static ConfigEntry<float> FastGunRpm, DeathMarkerSeconds, ExplosionSeconds, ExplosionOpacity, PanelOpacity, CiwsTracerScale, CiwsTracerBrightness;
    internal static ConfigEntry<bool> ShowExplosions, ShowRangeRings, ShowRadarRings, RingsAir, RingsSurface;
    internal static ConfigEntry<RingScope> RingsFor;
    internal static ConfigEntry<bool> HideSymbolWithModel, ShowWakeBubbles, ShowRounds, FairModels, ShowDestroyed, ShowBearingFans, SearchCones, TrackingCones, ShowLayer, ShowSonobuoys, ShowTowedCables, ShowFires, ShowPings, WeaponPlans, ShowLasers, ShowSplashes, ShowMines, WeaponStates, ShowJamming, DrawLogOn;
    internal static ConfigEntry<bool> ChaffPuffs, DecoyCaptureLines;   // to-do 65 (2026-11-05)
    internal static ConfigEntry<Units.Mode> UnitsMode;                 // to-do 69 (2026-11-05)
    internal static ConfigEntry<Units.SpeedUnit> MetricSpeed;
    internal static ConfigEntry<float> AirRingAltitudeMeters;
    internal static ConfigEntry<float> ConeOpacity, ReceiveConeOpacity, MunitionConeWidth, DestroyedHideSeconds, SeekerFovFill, SeekerFramePosition;
    internal static ConfigEntry<bool> SeekerFromShape;
    internal static ConfigEntry<bool> ObliqueCones, BeamFromDish, MunitionsOpaque, RoundedConeEnds, PerfLog, ExtensionDebug, SoftBeams, IowaSurprise;
    internal static ConfigEntry<float> LaserRadiusM, LaserMinWidthPx, BeamGlowWidth, BeamGlowStrength;
    internal static ConfigEntry<bool> UnitStats, ShowTerrain, TerrainBands;
    internal static ConfigEntry<float> ModelOpacity, ModelGlow, ModelMinPixels;
    internal static ConfigEntry<bool> ModelFrontOnly;
    // model shading (to-do 58, option 2; defaults = the user's pick in the shading demo 2026-11-09)
    internal static ConfigEntry<bool> ModelShading, ModelSkipCutouts, ModelSkipGroundPlates, LandSiteDetail, AircraftSolid, ShadeOnGpu, ShadeGameLighting, ShadeGameShadows, ShadeGameDetail;
    internal static ConfigEntry<float> ShadeGameSmoothness, ShadeGameMetallic;
    internal enum ShadeFallbackMode { CpuShading, Flat }
    internal enum TerrainLookMode { Topographic, Shaded, Classic }
    internal static ConfigEntry<TerrainLookMode> TerrainLook;
    internal static ConfigEntry<bool> TerrainShadows, TerrainContours, ShowShockCones, CountermeasureLabels;
    internal static ConfigEntry<float> TerrainHillshade, TerrainRelief, TerrainContourFeet, TerrainSunAzimuth, TerrainSunHeight;
    internal enum EdgeMode { Off, FlatOnly, Always }
    internal static ConfigEntry<EdgeMode> ModelEdges;
    internal static ConfigEntry<bool> EdgeUseShading;
    internal static ConfigEntry<float> EdgeAngle, EdgeOpacity, EdgeGlow, EdgeMinPixels, EdgeMinFeature;
    internal static ConfigEntry<ShadeFallbackMode> ShadeFallback;
    internal static ConfigEntry<bool> ShadeLightFixed, ShadeOutline;
    internal static ConfigEntry<float> ShadeOpacity, ShadeOutlineWidth, ShadeBounce;
    internal static ConfigEntry<float> ShadeLightAngle, ShadeLightHeight, ShadeSoftness, ShadeDark, ShadeGlow, ShadeGlowWhite, ShadeSheen, ShadeSheenSize,
        ShadeRim, ShadeRimWidth, ShadeContrast, ShadeSaturation;
    internal static ConfigEntry<KeyCode> ToggleKey, PresetKey;
    internal static ConfigEntry<bool> HybridTerrain, HybridGrid, HybridModels;
    internal static ConfigEntry<string> PresetCycle;
    internal static ConfigEntry<bool> FixedSizes, ShapeRules;
    internal static ConfigEntry<float> SymbolFeet, FixedMinPixels;
    internal static ConfigEntry<float> VelocitySeconds, IconPixels, SymbolLineOpacity, ButtonOffsetX, ButtonOffsetY;
    internal static ConfigEntry<bool> DebugRecord;
    internal static ConfigEntry<bool> DebugCommands;
    internal static ConfigEntry<float> DebugDumpSeconds;

    /// <summary>Every error LogOnce has written so far (key and message), for the debug state file.</summary>
    internal static readonly List<string> Errors = new List<string>();

    internal static string ModDirectory
    {
        get
        {
            string dir = null;
            try { dir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location); } catch { }
            return string.IsNullOrEmpty(dir) ? Paths.ConfigPath : dir;
        }
    }

    /// <summary>
    /// Where a settings file lives: BepInEx/config/&lt;name&gt; (user 2026-11-12). Not beside the dll: for a Workshop player that is
    /// Steam's own item folder, which a Workshop update can rewrite, and an uploaded copy would ship the uploader's settings.
    /// An older file beside the dll (oldName) is moved over once, so nobody loses their settings.
    /// </summary>
    internal static string SettingsFile(string name, string oldName)
    {
        string path = Path.Combine(Paths.ConfigPath, name);
        try
        {
            string old = Path.Combine(ModDirectory, oldName);
            if (!File.Exists(path) && File.Exists(old))
            {
                Directory.CreateDirectory(Paths.ConfigPath);
                File.Move(old, path);
                Log?.LogInfo($"Settings moved from {old} to {path}");
            }
        }
        catch (System.Exception e) { Log?.LogWarning($"Could not move {oldName} to BepInEx/config ({e.Message}); starting from {path}"); }
        return path;
    }

    private static void BindPerType(ConfigFile config)
    {
        var units = new List<Cat> { new Cat(Kind.Ship, Role.Unit), new Cat(Kind.Sub, Role.Unit), new Cat(Kind.Air, Role.Unit), new Cat(Kind.Other, Role.Unit),
                                    new Cat(Kind.Misc, Role.Unit) };
        // the weapon groups by weapon class (user 2026-11-24; Cat.Has): ships SAM / SSM / guns / ASW, submarines SAM / SSM / ASW,
        // aircraft AAM / ASM / guns / bombs and rockets / ASW, ground units SAM / SSM / guns
        var weapons = new List<Cat>
        {
            new Cat(Kind.Ship, Role.Sam), new Cat(Kind.Ship, Role.Ssm), new Cat(Kind.Ship, Role.Gun), new Cat(Kind.Ship, Role.Asw),
            new Cat(Kind.Sub, Role.Sam), new Cat(Kind.Sub, Role.Ssm), new Cat(Kind.Sub, Role.Asw),
            new Cat(Kind.Air, Role.Sam), new Cat(Kind.Air, Role.Ssm), new Cat(Kind.Air, Role.Gun), new Cat(Kind.Air, Role.Bomb), new Cat(Kind.Air, Role.Asw),
            new Cat(Kind.Other, Role.Sam), new Cat(Kind.Other, Role.Ssm), new Cat(Kind.Other, Role.Gun),
        };
        var all = new List<Cat>(units); all.AddRange(weapons);
        var counters = new List<Cat> { new Cat(Kind.Ship, Role.Countermeasure), new Cat(Kind.Sub, Role.Countermeasure), new Cat(Kind.Air, Role.Countermeasure) };
        var allAndCounters = new List<Cat>(all); allAndCounters.AddRange(counters);
        var dropUnits = new List<Cat> { new Cat(Kind.Sub, Role.Unit), new Cat(Kind.Air, Role.Unit) }; dropUnits.AddRange(weapons);
        // sea bed columns: the submarine itself, and torpedoes (ASW, or anti-ship from a ship / sub / aircraft)
        // (torpedoes are always ASW now, Cats.RoleOf: no anti-surface copies)
        var seabed = new List<Cat> { new Cat(Kind.Sub, Role.Unit), new Cat(Kind.Ship, Role.Asw), new Cat(Kind.Sub, Role.Asw), new Cat(Kind.Air, Role.Asw) };
        LabelsBy = new PerCat<bool>(config, "Labels", true, "Class / altitude / speed text next to each track (of this unit kind, or the weapons of this group).", ShowLabels, allAndCounters);
        CountermeasuresBy = new PerCat<bool>(config, "Countermeasures", true, "Chaff, decoys and noisemakers this unit kind drops (chaff as a cloud with its puffs and life, powered decoys as a diamond, noisemakers as sound rings; follow the Own / Other weapons filters).", ShowCountermeasures, counters);
        ModelsBy = new PerCat<bool>(config, "Models", true, "Draw the real meshes as glowing translucent solids when big enough on the screen.", ShowModels, all);
        ModelOpacityBy = new PerCat<float>(config, "ModelOpacity", 0.3f, "0 to 1. Model opacity.", ModelOpacity, all);
        ModelGlowBy = new PerCat<float>(config, "ModelGlow", 1.6f, "Model colour gain (above 1 brighter than the symbol; feeds the bloom).", ModelGlow, all);
        ModelMinPixelsBy = new PerCat<float>(config, "ModelMinPixels", 8f, "Below this size on the screen only the symbol is drawn.", ModelMinPixels, all);
        FrontOnlyBy = new PerCat<bool>(config, "ModelFrontSurfaceOnly", true, "Draw only the model's nearest surface (still see-through), so inner parts do not pile up into a blob.", ModelFrontOnly, all);
        HideSymbolBy = new PerCat<bool>(config, "HideSymbolWithModel", true, "The symbol is left out while the model is drawn.", HideSymbolWithModel, all);
        TrailsBy = new PerCat<bool>(config, "Trails", true, "Fading trails (Sensor View's own, also for weapons).", ShowTrails, all);
        WeaponTrailSeconds = config.Bind("Display", "WeaponTrailSeconds", 60f, "How long a weapon's trail reaches back, in game seconds (units: TrailSeconds).");
        BeamsBy = new PerCat<bool>(config, "Beams", true,
            "Unit sections: the unit's own jammers, towed cables and MAD. Weapon sections: this unit kind's radar beams on targets for weapons of " +
            "this class (gun-only radars and CIWS beams: guns), and the guidance / datalink lines and seeker cones of these weapons.", ShowBeams, all);
        DropLinesBy = new PerCat<bool>(config, "DropLines", true, "A line from airborne or submerged tracks down to the sea surface.", ShowDropLines, dropUnits);
        SeabedBy = new PerCat<bool>(config, "SeabedColumns", true, "A column from the followed submarine / torpedo down to the sea bed.", SeabedColumns, seabed);
        AllSeabedBy = new PerCat<bool>(config, "SeabedColumnsForAll", false, "Sea bed columns under every submarine / torpedo, not only the followed one (was Full mode).", FullMode, seabed);
        SearchConesBy = new PerCat<bool>(config, "SearchCones", true, "Seeker search cones of these weapons.", SearchCones, weapons);
        TrackingConesBy = new PerCat<bool>(config, "TrackingCones", true, "Seeker tracking / lock cones of these weapons.", TrackingCones, weapons);
        RoutesBy = new PerCat<bool>(config, "Routes", true, "Predicted routes and patterns of these weapons (gun aim crosses too).", WeaponPlans, weapons);
        AllRoutesBy = new PerCat<bool>(config, "RoutesForAll", false, "Routes of every weapon of this group, not only the followed / selected ones (was Full mode).", FullMode, weapons);
        AllLinksBy = new PerCat<bool>(config, "LinksForAll", false, "Guidance and datalink lines of every unit's weapons of this group, not only the followed / selected unit's (was Full mode).", FullMode, weapons);
        EndMarkersBy = new PerCat<bool>(config, "EndMarkers", true, "An X and the reason where one of these weapons ended.", ShowDeathMarkers, weapons);
        WeaponDataBy = new PerCat<bool>(config, "WeaponData", true, "Speed / time / distance in the labels of these weapons.", ShowWeaponData, weapons);
        WeaponStatesBy = new PerCat<bool>(config, "WeaponStates", true, "Stage / fuel / status in the labels of these weapons.", WeaponStates, weapons);
        // gun shells are only ever in the guns groups (Cats.Of(Projectile))
        RoundsBy = new PerCat<bool>(config, "GunRounds", true, "Gun shells of this unit kind's guns (also CIWS rounds).", ShowRounds,
                                    weapons.FindAll(c => c.R == Role.Gun));
        TowedBy = new PerCat<bool>(config, "TowedGear", true, "Towed arrays, VDS, towed decoys, dipping sonars and MAD of this unit kind, with their cables.", ShowTowedCables,
                                   new List<Cat> { new Cat(Kind.Ship, Role.Unit), new Cat(Kind.Sub, Role.Unit), new Cat(Kind.Air, Role.Unit) });
        ExplosionsBy = new PerCat<bool>(config, "Explosions", true, "Blast spheres of these weapons (guns: also CIWS hits and kills).", ShowExplosions, weapons);
        SplashesBy = new PerCat<bool>(config, "ShellSplashes", true, "Splash rings where these rounds hit the sea.", ShowSplashes, weapons);
        ShipMad = config.Bind("Ship", "Mad", true, "A ship's fixed MAD (split out of the ship's Jammers switch).");
        ShipVds = config.Bind("Ship", "Vds", true, "A ship's variable depth sonar body (split out of the ship's towed gear switch).");
        ShipTowedDecoys = config.Bind("Ship", "TowedDecoys", true, "A ship's towed torpedo decoys (Nixie-type), split out of the ship's towed gear switch.");
        ShipTowCables = config.Bind("Ship", "TowCables", true, "The tow cables of a ship's arrays, VDS and decoys (off: only their ends are drawn).");
        LookSettings.Bind(config, weapons);   // the Etc look settings' per-section copies (layout 6)
        AllCavitation = config.Bind("Submarine", "CavitationForAll", false, "Cavitation of every unit at any range, not only near the followed / selected one (was Full mode).");
        KeepDestroyed = config.Bind("Etc", "KeepDestroyedUnits", false, "Destroyed units stay until the game removes them, ignoring DestroyedSeconds (was Full mode).");
        PerTypeMigrated = config.Bind("General", "PerTypeMigrated", false, "Internal: the shared switches were copied into the [Ship] / [Air] / [Etc] settings once.");
        PerTypeLayout = config.Bind("General", "PerTypeLayout", 0, "Internal: version of the per-unit / per-weapon-group settings layout (2 = Ship / Submarine / Air / Etc with weapon groups).");
        if (PerTypeLayout.Value < 2) MigrateLayout(config);
        if (PerTypeLayout.Value < 3)
        {
            // 3 (2026-11-03): countermeasures per launcher kind, seeded from the old shared switch
            foreach (var (_, e) in CountermeasuresBy.Slots) e.Value = ShowCountermeasures.Value;
            PerTypeLayout.Value = 3;
            try { config.Save(); } catch (Exception e) { LogOnce("migrate-save-3", e); }
        }
        if (PerTypeLayout.Value < 4)
        {
            // 4 (2026-11-03): towed gear per unit kind from the old shared switch; survivors and mines ([Misc]) start as ships did;
            // the copies nothing reads any more (gun rounds of ASW groups, sea bed columns of anti-surface groups) leave the file
            foreach (var (_, e) in TowedBy.Slots) e.Value = ShowTowedCables.Value;
            Cat misc = new Cat(Kind.Misc, Role.Unit), shipCat = new Cat(Kind.Ship, Role.Unit);
            foreach (var p in new[] { LabelsBy, ModelsBy, FrontOnlyBy, HideSymbolBy, TrailsBy })
                if (p[misc] != null && p[shipCat] != null) p[misc].Value = p[shipCat].Value;
            if (ModelOpacityBy[misc] != null) ModelOpacityBy[misc].Value = ModelOpacityBy[shipCat].Value;
            if (ModelGlowBy[misc] != null) ModelGlowBy[misc].Value = ModelGlowBy[shipCat].Value;
            if (ModelMinPixelsBy[misc] != null) ModelMinPixelsBy[misc].Value = ModelMinPixelsBy[shipCat].Value;
            try
            {
                if (AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(config) is Dictionary<ConfigDefinition, string> orphans)
                {
                    var drop = new List<ConfigDefinition>();
                    foreach (var kv in orphans)
                        if ((kv.Key.Key == "GunRounds" && kv.Key.Section.EndsWith(".ASW"))
                            || ((kv.Key.Key == "SeabedColumns" || kv.Key.Key == "SeabedColumnsForAll") && kv.Key.Section.EndsWith(".AntiSurface")))
                            drop.Add(kv.Key);
                    foreach (var d in drop) orphans.Remove(d);
                }
            }
            catch (Exception e) { LogOnce("migrate-4-orphans", e); }
            PerTypeLayout.Value = 4;
            try { config.Save(); } catch (Exception e) { LogOnce("migrate-save-4", e); }
        }
        if (PerTypeLayout.Value < 5)
        {
            // 5 (2026-11-24): weapon groups by weapon class. Dev phase (user: "override"): no values carried over - the new
            // [*.Missiles] / [*.Guns] / [Air.Bombs] sections start from their defaults, [*.ASW] keeps its values; the old
            // [*.AntiAir] / [*.AntiSurface] entries leave the file (a copy of the file is kept first, next to it)
            try
            {
                string path = config.ConfigFilePath;
                if (File.Exists(path) && !File.Exists(path + ".before-weapon-classes")) File.Copy(path, path + ".before-weapon-classes");
            }
            catch (Exception e) { LogOnce("migrate-5-backup", e); }
            try
            {
                if (AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(config) is Dictionary<ConfigDefinition, string> orphans)
                {
                    var drop = new List<ConfigDefinition>();
                    foreach (var kv in orphans)
                        if (kv.Key.Section.EndsWith(".AntiAir") || kv.Key.Section.EndsWith(".AntiSurface")) drop.Add(kv.Key);
                    foreach (var d in drop) orphans.Remove(d);
                }
            }
            catch (Exception e) { LogOnce("migrate-5-orphans", e); }
            PerTypeLayout.Value = 5;
            try { config.Save(); } catch (Exception e) { LogOnce("migrate-save-5", e); }
        }
        if (PerTypeLayout.Value < 6) MigrateMenuLayout4(config);
        M.Bind(config);   // the simple menu's own entries, pushed into the settings above
    }

    /// <summary>[Sound] KeepSoundZoomedOut and SoundListenerDistanceM (until 2026-12-23) as a minimum volume, then out of the file.</summary>
    private static void OldSound(ConfigFile config)
    {
        try
        {
            if (!(AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(config) is Dictionary<ConfigDefinition, string> old)) return;
            var keep = new ConfigDefinition("Sound", "KeepSoundZoomedOut");
            var metres = new ConfigDefinition("Sound", "SoundListenerDistanceM");
            if (old.TryGetValue(keep, out string on) && on.Trim().Equals("false", StringComparison.OrdinalIgnoreCase)) MinimumVolume.Value = 0f;
            else if (old.TryGetValue(metres, out string m) && float.TryParse(m, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float d) && d > 0f && d != 300f)
                MinimumVolume.Value = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.Round(Runner.MetersPerUnit * 100f / d), 1f, 100f);
            old.Remove(keep);
            old.Remove(metres);
        }
        catch (Exception e) { LogOnce("old-sound", e); }
    }

    /// <summary>
    /// Layout 6 (2026-11-24, menu layout editor v4, dev phase: no values carried over - user "override"): missiles split into SAM / SSM
    /// ([*.SAM] / [*.SSM], aircraft [Air.AAM] / [Air.ASM]); the Etc look settings got one copy per weapon / countermeasure section
    /// (they start from the old single value). The [*.Missiles] entries of the first weapon-class build leave the file; a copy of the
    /// file is kept first (*.before-menu-layout-4).
    /// </summary>
    private static void MigrateMenuLayout4(ConfigFile config)
    {
        try
        {
            string path = config.ConfigFilePath;
            if (File.Exists(path) && !File.Exists(path + ".before-menu-layout-4")) File.Copy(path, path + ".before-menu-layout-4");
        }
        catch (Exception e) { LogOnce("migrate-6-backup", e); }
        try
        {
            if (AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(config) is Dictionary<ConfigDefinition, string> orphans)
            {
                var drop = new List<ConfigDefinition>();
                foreach (var kv in orphans)
                    if (kv.Key.Section.EndsWith(".Missiles") || kv.Key.Section.EndsWith(".AntiAir") || kv.Key.Section.EndsWith(".AntiSurface")) drop.Add(kv.Key);
                foreach (var d in drop) orphans.Remove(d);
            }
        }
        catch (Exception e) { LogOnce("migrate-6-orphans", e); }
        LookSettings.Seed();
        PerTypeLayout.Value = 6;
        try { config.Save(); } catch (Exception e) { LogOnce("migrate-save-6", e); }
    }

    /// <summary>
    /// Fills the per-unit / per-weapon-group settings once. Unit sections [Ship] / [Air] / [Etc] keep what the first per-type build
    /// wrote (same names); never migrated before: from the old shared key. [Submarine] starts as [Ship]. Weapon sections take the first
    /// build's [AntiAir] / [AntiSurface] value (now orphaned in the file, then removed) or else the old shared key.
    /// </summary>
    private static void MigrateLayout(ConfigFile config)
    {
        Dictionary<ConfigDefinition, string> orphans = null;
        try { orphans = AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(config) as Dictionary<ConfigDefinition, string>; }
        catch (Exception e) { LogOnce("orphans", e); }
        void Seed<T>(PerCat<T> p)
        {
            foreach (var (cat, entry) in p.Slots)
            {
                if (cat.R == Role.Unit)
                {
                    if (cat.K == Kind.Sub)
                    {
                        var ship = p[new Cat(Kind.Ship, Role.Unit)];
                        if (ship != null && PerTypeMigrated.Value) entry.BoxedValue = ship.BoxedValue;
                        else if (p.Old != null) entry.BoxedValue = p.Old.BoxedValue;
                    }
                    else if (!PerTypeMigrated.Value && p.Old != null) entry.BoxedValue = p.Old.BoxedValue;
                    continue;
                }
                string oldSection = cat.R == Role.Sam ? "AntiAir" : "AntiSurface";   // (the first build's sections; layout 1 only)
                var def = new ConfigDefinition(oldSection, p.Key);
                if (orphans != null && orphans.TryGetValue(def, out string text))
                {
                    try { entry.SetSerializedValue(text); } catch (Exception e) { LogOnce("migrate-value", e); }
                }
                else if (p.Old != null) entry.BoxedValue = p.Old.BoxedValue;
            }
        }
        foreach (var p in new[] { LabelsBy, ModelsBy, FrontOnlyBy, HideSymbolBy, TrailsBy, BeamsBy, DropLinesBy, SeabedBy, SearchConesBy, TrackingConesBy,
                                  RoutesBy, EndMarkersBy, WeaponDataBy, WeaponStatesBy, RoundsBy, ExplosionsBy, SplashesBy, AllRoutesBy, AllLinksBy, AllSeabedBy })
            Seed(p);
        Seed(ModelOpacityBy);
        Seed(ModelGlowBy);
        Seed(ModelMinPixelsBy);
        if (!PerTypeMigrated.Value && FullMode.Value) { AllCavitation.Value = true; KeepDestroyed.Value = true; }
        // the first build's [AntiAir] / [AntiSurface] sections and [Ship] CavitationForAll / DropLines / SeabedColumns(ForAll) are gone
        // (the submarine has those now): drop them from the file
        if (orphans != null)
        {
            var drop = new List<ConfigDefinition>();
            foreach (var kv in orphans)
                if (kv.Key.Section == "AntiAir" || kv.Key.Section == "AntiSurface"
                    || (kv.Key.Section == "Ship" && (kv.Key.Key == "CavitationForAll" || kv.Key.Key == "DropLines" || kv.Key.Key == "SeabedColumns" || kv.Key.Key == "SeabedColumnsForAll")))
                {
                    if (kv.Key.Section == "Ship" && kv.Key.Key == "CavitationForAll" && bool.TryParse(kv.Value, out bool cav) && cav) AllCavitation.Value = true;
                    drop.Add(kv.Key);
                }
            foreach (var d in drop) orphans.Remove(d);
        }
        PerTypeMigrated.Value = true;
        PerTypeLayout.Value = 2;
        try { config.Save(); } catch (Exception e) { LogOnce("migrate-save", e); }
        Log.LogInfo("Options: settings laid out per unit (Ship / Submarine / Air / Etc) and weapon group (anti-air / anti-surface / ASW).");
    }

    private static bool _initialized;

    internal static void Init()
    {
        if (_initialized) return;
        _initialized = true;
        var config = new ConfigFile(SettingsFile(Entry.Guid + ".cfg", ConfigFileName), true);
        // registering a setting writes the whole file while this is on: 850+ times, 6.5 s of every game start. Written once at the end instead
        config.SaveOnConfigSet = false;
        Cfg = config;
        try { Init(config); }
        finally
        {
            config.SaveOnConfigSet = true;   // every change in the options menu is written to SensorView.cfg at once, so it is kept across missions and restarts
            try { config.Save(); } catch (Exception e) { LogOnce("settings-save", e); }
        }
    }

    private static void Init(ConfigFile config)
    {
        Extensions.Register("SensorView.Rules", new Rules());   // [Rule:...] sections of SensorViewExceptions.ini
        Extensions.Register("SensorView.Guidance", new GuidanceRules());   // [Guidance:...] sections (extension API 5)
        // Sensor View's own features built as modules (to-do 74 stage 5)
        Extensions.RegisterCore("SensorView.SonarPings", new SonarPingsModule());
        Extensions.RegisterCore("SensorView.Fires", new FiresModule());
        try { Tx.Load(); } catch (Exception e) { LogOnce("text-load", e); }   // the menu's words before the first mission (again at each mission start)
        Enabled = config.Bind("General", "Enabled", true, "Master switch. false = the mod does nothing (same as unticking it in the Mods menu).");
        ToggleKey = config.Bind("General", "ToggleKey", KeyCode.RightBracket, "Switches between the normal 3D view and the sensor view in a mission; with Shift it opens / closes the options menu.");
        PresetKey = config.Bind("General", "PresetKey", KeyCode.None,
            "Loads the next preset (presets/*.ini, the options menu's Presets card) each press, in name order; a short note under the main " +
            "button names it. None = off (to-do 73).");
        PresetCycle = config.Bind("General", "PresetCycle", "",
            "Which presets the preset key goes through: empty = all, or a comma list of preset names in the order wanted (e.g. ASW, Air defence, Clean).");
        ShowButton = config.Bind("General", "ShowButton", true,
            "Small clickable button at the top right of the screen (view on / off) with a gear that opens the options menu. Drawn under the " +
            "game's own interface, hidden with the HUD, and only clickable where no game window covers it.");
        ButtonOffsetX = config.Bind("General", "ButtonOffsetX", 0f, "Move the button in from the right edge, in pixels (+ = further left). Dragging the main button sets this and ButtonOffsetY.");
        ButtonOffsetY = config.Bind("General", "ButtonOffsetY", 69f,
            "Move the button down, in pixels from the top edge (69 = below the game's time-compression buttons).");
        MenuTab = config.Bind("General", "MenuTabName", "Tactical view", "The options menu tab last open (by name).");
        ShowSurvivors = config.Bind("Misc", "ShowSurvivors", true, "Life rafts (downed aircrew, ships' survivors) and ejected pilots coming down.");
        SeaSkimmerCut = config.Bind("Display", "SeaSkimmerCut", true,
            "A sea-skimming anti-ship missile's search cone is drawn as what its seeker looks down on, projected from the seeker: under a " +
            "line from the seeker to SeaSkimmerEndHeightM above the sea at the seeker range, above a line from the seeker down to the sea at " +
            "SeaSkimmerSeaPercent of the range, and above the sea; off = the usual cone.");
        SeaSkimmerStartPercent = config.Bind("Display", "SeaSkimmerSeaPercent", 5f, "Where the strip's lower edge reaches the sea, in % of the seeker range (1 to 95).");
        SeaSkimmerEndHeightM = config.Bind("Display", "SeaSkimmerEndHeightM", 75f, "End height: the strip's height above the sea at the seeker range, in metres (75 reaches the top of the tallest ships; the menu shows it in feet).");
        CarriedMunitions = config.Bind("Display", "CarriedMunitions", true,
            "Unit models include the munitions still on them (missiles and bombs on an aircraft's pylons, a launcher's loaded rounds).");
        MenuFolds = config.Bind("General", "MenuFolds", "", "Options menu sections opened / folded away by hand (key=1 open, key=0 folded).");
        ButtonCollapsed = config.Bind("General", "ButtonCollapsed", false,
            "The small button folded away to one arrow at the screen edge (click the arrow to bring it back).");
        MenuScale = config.Bind("General", "MenuScale", 1f, "Size of the options menu (1 = sized for a 1080-line screen, scaled with the screen height).");
        MenuX = config.Bind("General", "MenuX", -1f, "Options menu position from the left, in 1080-line pixels (-1 = centred). Dragging its title bar sets it.");
        MenuY = config.Bind("General", "MenuY", -1f, "Options menu position from the top, in 1080-line pixels (-1 = centred).");
        PanelOpacity = config.Bind("General", "PanelOpacity", 0.6f, "How solid the main button and options menu backgrounds are (1 = solid, 0.3 = very see-through).");
        StartOn = config.Bind("General", "StartInSensorView", false, "Start every mission in the sensor view.");
        HybridView = config.Bind("General", "HybridView", false,
            "Keep the game's 3D picture (hybrid): while the sensor view is on, the game's own 3D picture stays (camera, models, terrain, water, " +
            "effects untouched) and Sensor View draws its overlay on top - beams, cones, links, routes, symbols, labels, rings, end markers, rounds, " +
            "explosions; HybridTerrain / HybridGrid / HybridModels add its own world layers. The presets Hybrid and Sensor view set these together.");
        HybridView.SettingChanged += (s, e) => Log.LogInfo("Hybrid view " + (HybridView.Value ? "on" : "off"));
        // to-do 104 (user 2026-11-09/10): hybrid is now a preset (presets/Hybrid.ini) built from ordinary settings - these say which of
        // Sensor View's own world layers still draw on top of the game's picture (all off = the old hybrid view)
        HybridTerrain = config.Bind("General", "HybridTerrain", false,
            "With the game's 3D picture kept (HybridView): Sensor View's own terrain is drawn over it too (the [Display] terrain settings apply).");
        HybridGrid = config.Bind("General", "HybridGrid", false,
            "With the game's 3D picture kept (HybridView): Sensor View's sea grid, range rings and sonar layer are drawn over it too ([Display] Grid applies).");
        HybridModels = config.Bind("General", "HybridModels", false,
            "With the game's 3D picture kept (HybridView): Sensor View's own unit models are drawn over the game's (the model settings apply).");
        ShowLabels = config.Bind("Display", "Labels", true, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Class / altitude / speed text next to each track.");
        ShowGrid = config.Bind("Display", "Grid", true, "Sea grid and range rings.");
        ShowVelocity = config.Bind("Display", "VelocityVectors", false, "A line from each track in its direction of travel.");
        VelocitySeconds = config.Bind("Display", "VelocityVectorSeconds", 120f, "How far ahead the velocity vector reaches, in seconds of travel.");
        ShowDropLines = config.Bind("Display", "DropLines", true, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: A line from every airborne or submerged track down to the sea surface.");
        SeabedColumns = config.Bind("Display", "SeabedColumns", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: The spectated submarine or torpedo, and torpedoes the spectated unit launched, under water: a column from them down to the sea bed (the game's terrain height there), notched at " +
            "the bottom and labelled with the depth of water left under them in feet.");
        ShowOwnUnits = config.Bind("Display", "OwnUnits", true, "Draw your own side's units too (panel: Show > Own units).");
        IconPixels = config.Bind("Display", "IconPixels", 11f, "Size of the track symbols on the screen, in pixels (half width).");
        // to-do 107 (user 2026-11-10 "implement 107 ... for each"): marks get a real size in the world instead of a size on the screen
        FixedSizes = config.Bind("Display", "FixedSizes", true,
            "Symbols, end markers, rings, crosses, ticks, fire cells, chaff / blast minimums keep a real size in the world (SymbolFeet), so " +
            "they grow and shrink with the ships as you zoom; each keeps its old proportion to the symbol. Off: sized on the screen " +
            "(IconPixels) at any distance, as before. Line widths, dashes and text always stay screen-sized.");
        // to-do 46 (user 2026-11-10): one switch for every rule that reads a model's shape
        ShapeRules = config.Bind("Display", "ShapeRules", true,
            "Read each model's shape to place things: radar dishes and domes, phased-array faces, an aircraft's radar behind its radome, a " +
            "missile's seeker at its nose. Off: simple placement for every unit (the sensor's own position, the model's box) - a quick fix " +
            "when a modded ship gets beams in odd places. Mod authors can also set a radar's beam start exactly: [Radar:<name>] or " +
            "[Unit:<ini>] BeamStart / BeamRadius in their SensorViewExceptions.ini (EXTENSIONS.md).");
        SymbolFeet = config.Bind("Display", "SymbolFeet", 600f, "With FixedSizes: the half width of a track symbol in the world, in feet (other marks scale with it).");
        FixedMinPixels = config.Bind("Display", "FixedMinPixels", 6f, "With FixedSizes: marks never draw smaller than this on the screen, in pixels, so far ones stay visible.");
        SymbolLineOpacity = config.Bind("Display", "SymbolLineOpacity", 0.6f,
            "Opacity of the track symbol outlines (0-1). They are 1 pixel lines; lower makes them look thinner and less bold. Selection brackets are not affected.");
        Style.Init();
        Visibility = config.Bind("Visibility", "Mode", VisibilityMode.PlayerTracks,
            "Everything = every unit and weapon in the mission at its true position (like War Thunder's sensor view). " +
            "PlayerTracks = fair play: only what your own side's plotting table has tracked, at the position your sensors estimate " +
            "(identified class names only once identified; beams only for your own units). " +
            "Strict = strict fair: no more than the game's own map and 3D view show - your own units keep everything, identified allies " +
            "and neutrals the fair rules, every other contact is only its name at the map's position. Choosing Strict turns the game's " +
            "Hide Unidentified In 3D on; leaving it puts that option back as it was (StrictReturn).");
        StrictReturn = config.Bind("Visibility", "StrictReturn", "",
            "Set by Sensor View: whether the game's Hide Unidentified In 3D was on or off when Strict was chosen (on / off; empty = not in " +
            "Strict). Leaving Strict puts the option back to it.");
        MapContacts = config.Bind("Visibility", "MapContacts", true,
            "Fair mode: identified tracks and tracks with a precise fix (radar / visual) are drawn where they really are; an unidentified track whose " +
            "position is only estimated is drawn with a DASHED symbol at the map's position (moves when the minimap does), as military symbols mark a " +
            "suspected position; a lost (faded) track stays dashed at its last known spot and fades out over LostFadeSeconds.");
        SteadyContacts = config.Bind("Visibility", "SteadyContacts", true,
            "Fair and Strict: a contact with a fix (radar, visual) moves every frame, on maps with its measured height too. Off: it is carried on " +
            "from one update of the game's map to the next. Contacts without a fixed place (ESM, sonar bearings) follow the game's map either way.");
        LostFadeSeconds = config.Bind("Visibility", "LostFadeSeconds", 120f,
            "Fair mode with MapContacts: game seconds a lost (faded) track takes to fade out at its last known position.");
        ContactEllipses = config.Bind("Visibility", "ContactEllipses", false,
            "Fair mode, experimental (off): draw tracks by how well the game knows their position - precise at the true position, else at the " +
            "game's estimate with its error ellipse, or held still when the ellipse is huge (PrecisionMarginNm / FreezeAboveNm). Off = every " +
            "track with a position is drawn where it really is.");
        PrecisionMarginNm = config.Bind("Visibility", "PrecisionMarginNm", 0.25f,
            "Fair mode: a track whose error ellipse (the game's, as on the map) is smaller than this (nm; or 1.5 hull lengths for big ships) " +
            "counts as precise and is drawn where it really is. Larger: drawn at the game's estimate with the ellipse outline, moving when the map does.");
        FreezeAboveNm = config.Bind("Visibility", "FreezeAboveNm", 4f,
            "Fair mode: a track whose error ellipse is larger than this (nm) is held where it was last drawn, dimmed, with no ellipse.");

        HorizonLimit = config.Bind("Visibility", "HorizonLimit", true,
            "With Mode = Cheat (General tab; listed only then): off = contacts beyond the camera's horizon are drawn too. " +
            "Set back to on whenever Show all units is turned off; never applied in fair mode.");
        DrawDistanceNm = config.Bind("Visibility", "DrawDistanceNm", 0f,
            "Sensor view: draw contacts, weapons, rounds, explosions and end markers only up to this distance from the camera (nm), in " +
            "both modes; the selected unit is always drawn. 0 = no limit.");
        MinimumVolume = config.Bind("Sound", "MinimumVolume", 20f,
            "The unit the camera follows is never quieter than this (percent), however far you zoom out (with or without the sensor view). 0 = as in the game.");
        FixedVolume = config.Bind("Sound", "FixedVolume", 0f,
            "The unit the camera follows is always this loud (percent), near or far; MinimumVolume then has no effect. 0 = off.");
        OldSound(config);
        ShowBeams = config.Bind("Display", "SensorBeams", true, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Beams from radars, illuminators, jammers and sonars to what they track, datalink and lock lines, seeker cones, towed cables.");
        ShowRadial = config.Bind("Display", "RadialSpeed", true, "Relative speed in the label, to the weapon you follow (else the selected unit), in kts: plain = closing, minus = opening.");
        ShowWeaponData = config.Bind("Display", "WeaponData", true, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Speed, time in flight and distance travelled for missiles, torpedoes and other weapons.");
        ShowAir = config.Bind("Filters", "Air", true, "Show air contacts (aircraft, helicopters).");
        ShowSurface = config.Bind("Filters", "Surface", true, "Show ships on the surface.");
        ShowGround = config.Bind("Filters", "Ground", true, "Show land units (SAM sites, radars, airbases' units).");
        ShowSub = config.Bind("Filters", "Subsurface", true, "Show submarines.");
        ShowFriendly = config.Bind("Filters", "Friendly", true, "Show units of friendly sides (not your own).");
        ShowNeutral = config.Bind("Filters", "Neutral", true, "Show neutral units.");
        ShowHostile = config.Bind("Filters", "Hostile", true, "Show hostile units.");
        ShowUnknown = config.Bind("Filters", "Unknown", true, "Show units whose side is not known.");
        ShowOwnWeapons = config.Bind("Filters", "OwnWeapons", true, "Show your side's missiles, torpedoes, bombs and rockets (and its countermeasures).");
        ShowOtherWeapons = config.Bind("Filters", "OtherWeapons", true, "Show other sides' weapons that are not aimed at your side (and their countermeasures).");
        ShowWeaponsAtUs = config.Bind("Filters", "WeaponsAimedAtUs", true, "Show other sides' weapons aimed (commanded or locked) at one of your units or weapons.");
        ShowCountermeasures = config.Bind("Display", "Countermeasures", true, "NO LONGER READ (2026-11-03): seeded [Ship/Submarine/Air.Countermeasures] Countermeasures once.");
        EveryLabel = config.Bind("Display", "EveryLabel", false,
            "Main view: no label is left out where labels would cover each other. They say less there (one line, then the name alone; missiles and torpedoes of " +
            "one name share one, \"3x ...\") and may lie over each other. Maps always do this. On: \"Hide overlapping labels\" has no meaning.");
        HideOverlappingLabels = config.Bind("Display", "HideOverlappingLabels", true,
            "Labels are placed most important first and one that would overlap a placed label is left out. false = every label is drawn.");
        GroupSalvos = config.Bind("Display", "GroupSalvos", true,
            "Nearby missiles of the same displayed type and side on similar courses share one label. Requires visible symbols and type labels. Each view groups at its own zoom.");
        GroupUnits = config.Bind("Display", "GroupUnits", false,
            "In the view in the world: your own and allied units of one formation whose symbols overlap share one label. Every unit keeps its symbol. The map has a switch of its own.");
        SalvoRadiusPixels = config.Bind("Display", "SalvoRadiusPixels", 28f,
            new ConfigDescription("Screen distance in pixels at which missiles join a salvo. They split a little beyond this distance.",
                new AcceptableValueRange<float>(8f, 96f)));
        ShowTrails = config.Bind("Display", "Trails", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: A fading line behind each ship, submarine, aircraft and land unit showing where it has been (fair mode: where its track was drawn).");
        TrailSeconds = config.Bind("Display", "TrailSeconds", 300f, "How far back the trails reach, in game seconds.");
        FullMode = config.Bind("Display", "FullMode", false,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Full mode (panel Mode tab; not the same as Show all units): nothing is held back to declutter - routes of every weapon, every " +
            "unit's datalink and guidance lines, cavitation at any range, seabed columns under every submarine and torpedo, every ship's " +
            "wake, destroyed units stay until the game removes them. In fair mode the fair rule still applies (routes and links only " +
            "for your own weapons, wakes only of ships your side tracks). false = focused on the unit you follow / select.");
        ShowDeathMarkers = config.Bind("Display", "WeaponEndMarkers", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: A fading X and a note where a weapon ended, with the game's own reason: hit / shot down a target, shot down by a weapon, gun or CIWS, dud, missed (the game's hit roll), decoyed, jammed, guidance lost (and why), hit the sea or land, out of fuel / end of run, self-destructed, too deep. In fair mode a weapon of another side whose track was lost before it ended leaves no X, unless it hit one of yours.");
        DeathMarkerSeconds = config.Bind("Display", "WeaponEndMarkerSeconds", 8f, "Real seconds a weapon-end marker stays.");
        ShowRadarRings = config.Bind("Radar rings", "RadarRings", false,
            "A ring on the sea at each active radar's range, labelled with the radar's name, its type (SURF / AIR) and the range in nm. " +
            "The range is the radar's catalogue range limited by its radar horizon, so a surface ring is far shorter than an air ring.");
        RingsFor = config.Bind("Radar rings", "RingsFor", RingScope.Selected,
            "Whose radars get rings: Selected = only the unit you have selected, Own = your side's units (and the selected one), All = every unit.");
        RingsSurface = config.Bind("Radar rings", "SurfaceRings", true, "Solid rings for radars that see surface targets (target height 10 m).");
        RingsAir = config.Bind("Radar rings", "AirRings", true, "Dashed rings for radars that see air targets (target height AirRingAltitudeMeters). A radar that sees both gets both rings.");
        AirRingAltitudeMeters = config.Bind("Radar rings", "AirRingAltitudeMeters", 3000f, "Altitude of the air target the air ring is worked out for.");
        ShowWakeBubbles = config.Bind("Display", "WakeBubbles", true,
            "The wake of a ship a wake-homing torpedo is running at, a dot for each wake bubble it drops (what the torpedo follows), as on the game's map, with the point where the torpedo's course meets it.");
        CiwsGameTracers = config.Bind("Display", "CiwsGameTracers", true,
            "CIWS and aircraft-gun fire drawn from the game's own tracer particles (their position, speed, colour, size and streak " +
            "length, as the normal 3D view shows them), with grey puffs / splashes where the game ends a round. false = the old thin " +
            "dashes at the game's simulated hit rounds.");
        CiwsRadarBeams = config.Bind("Display", "CiwsRadarBeams", true,
            "A radar beam from a CIWS (or an aircraft gun's radar) onto the target it is firing at (held 2 s between bursts): from its own " +
            "fire-control radar's dish when it has one (AK-630 + Bass Tilt), else from the mount's dome (Phalanx). None when its radar is out.");
        CiwsTracerBrightness = config.Bind("Display", "CiwsTracerBrightness", 2f, "How much brighter than in the game the CIWS / aircraft-gun tracers are drawn (more opaque and whiter; 1 = the game's own colour).");
        CiwsTracerScale = config.Bind("Display", "CiwsTracerScale", 3f, "How much wider than in the game the CIWS / aircraft-gun tracers are drawn (the length is the game's own; 1 = the game's width).");
        FastGunRpm = config.Bind("Display", "FastGunRpm", 110f,
            "Guns firing this many rounds a minute or more (anti-air autocannons: Bofors 40 mm 240, AK-725 200, 37 mm 180, 57 mm Type 66 115; " +
            "main guns are 100 or less) draw no aim cross: their stream of shells shows where they fire.");
        ShowRounds = config.Bind("Display", "GunRounds", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Gun shells and CIWS rounds as bright streaks (CIWS rounds as thin tracer dashes).");
        ShowDestroyed = config.Bind("Display", "DestroyedUnits", true,
            "Destroyed and sinking units stay drawn in gray (model glow, symbol and label) for DestroyedSeconds.");
        DestroyedHideSeconds = config.Bind("Display", "DestroyedSeconds", 600f,
            "Game seconds a destroyed unit stays drawn (gray) after it is destroyed; then it disappears from the view. 0 = until the game removes it.");
        ExtensionsOff = config.Bind("Display", "ModExtensionsOff", "",
            "Mod extensions switched off one by one (comma list of their ids; the options menu's Mods tab sets this).");
        FeatureOwners = config.Bind("Display", "FeatureOwners", "",
            "Who draws a Sensor View feature that mods take over (Mods tab): feature=module id pairs, sensorview = Sensor View's own; " +
            "a feature not listed goes to the first module in the load order that claims it.");
        CompatGuidedShells = config.Bind("Compat", "GuidedShells", true,
            "Built-in support for the Guided Shells mod: its radio-command shells drawn as guided rounds (red). Off: drawn as plain shells. " +
            "Laser-guided shells are the game's own and always show as guided - e.g. the Alaska-class cruiser's 203 mm CLGP rounds.");
        CompatMetricUnits = config.Bind("Compat", "MetricUnits", true,
            "Built-in support for the Metric Units mod: Units = Auto follows it. Off: Auto always shows the game's own units.");
        GameEffectsOverlay = config.Bind("Display", "GameEffectsOverlay", false,
            "Show the game's own effects (smoke, splashes, explosions, fires, exhaust, tracers: its effect layers) in the sensor view, and switch " +
            "off Sensor View's own imitations of them - explosions, shell splashes and round puffs, fire boxes (to-do 35). Off: Sensor View's " +
            "own drawings only. Effects Sensor View already reads from the game (CIWS tracers, cavitation, vapour cones) stay either way.");
        GameEffectsOverlay.SettingChanged += (s, e) => Runner.GameEffectsChanged();
        GameLookEffects = config.Bind("Display", "GameLookEffects", true,
            "Draw some of the game's own effects as the game does, in Sensor View's colours (GameLookTint): missile motor jets, chaff " +
            "clouds and flares, noisemaker and towed decoy bubbles, the Mach vapour cone. Where the game shows one of these, Sensor View's " +
            "own look for it (chaff cloud outline, flare dots, bubble rings) is left out. Not used while GameEffectsOverlay or the hybrid view is on.");
        GameLookJets = config.Bind("Display", "GameLookJets", true, "With GameLookEffects: missiles' motor flames (the jet, not the smoke trail).");
        GameLookCountermeasures = config.Bind("Display", "GameLookCountermeasures", true,
            "With GameLookEffects: the game's chaff clouds, flares and noisemaker bubbles instead of Sensor View's own looks for them.");
        GameLookTint = config.Bind("Display", "GameLookTint", 0.5f,
            "With GameLookEffects: how far the game's effect colours are pulled toward Sensor View's (0 = the game's own colours, 1 = ours).");
        ShowExtensions = config.Bind("Display", "ModExtensions", true,
            "Draw tab 'Mod extensions': labels and shapes added by other mods (SensorViewApi.RegisterExtension) and by [Rule:...] sections " +
            "of SensorViewExceptions.ini.");
        ShowTerrain = config.Bind("Display", "Terrain", true,
            "The terrain (land and sea bed) drawn grayed out: land light gray shaded by slope, the sea bed dark and fading with depth.");
        TerrainBands = config.Bind("Display", "TerrainBands", true,
            "Terrain coloured in stepped height bands with flat-shaded faces (a rough, map-like look) instead of a smooth blend.");
        // to-do 17 (user 2026-11-10: "look at R.A.T.S. Topographic Map mod and copy" + War Thunder's shaded terrain)
        TerrainLook = config.Bind("Display", "TerrainLook", TerrainLookMode.Topographic,
            "Terrain colours. Topographic: height and depth colours of the Topographic Map mod (night look). Shaded: dark gray land lit by " +
            "the sun, like War Thunder's tactical view. Classic: Sensor View's older green / brown ramp.");
        TerrainHillshade = config.Bind("Display", "TerrainHillshade", 0.8f,
            "Hill shading strength: slopes facing the sun lighter, slopes facing away darker (0 = off, 1.3 = strongest). Not used by Classic.");
        TerrainRelief = config.Bind("Display", "TerrainRelief", 3f,
            "How much the hill shading and shadows exaggerate the heights (1 = true slopes; low hills hardly show at 1).");
        TerrainShadows = config.Bind("Display", "TerrainShadows", true,
            "Hills cast shadows away from the sun (worked out over the loaded terrain), so heights read at a glance. Not used by Classic.");
        TerrainSunAzimuth = config.Bind("Display", "TerrainSunAzimuth", 315f, "Where the terrain's light comes from, degrees (0 north, 90 east; 315 = north-west, as maps do).");
        TerrainSunHeight = config.Bind("Display", "TerrainSunHeight", 35f, "How high the terrain's light stands, degrees (lower = longer shadows).");
        TerrainContours = config.Bind("Display", "TerrainContours", true,
            "Contour lines on land (every TerrainContourFeet, every fifth one bolder; the coastline bold) and depth contours on the sea bed " +
            "(50, 100, 200, 500, 1000, 2000, 5000, 10000, 15000, 20000 ft).");
        TerrainContourFeet = config.Bind("Display", "TerrainContourFeet", 300f, "Height between land contour lines, in feet.");
        CountermeasureLabels = config.Bind("Weapons", "CountermeasureLabels", false,
            "Text labels on chaff, flares, noisemakers and decoys (name, time left). Off: the shapes only (to-do 93).");
        ShowShockCones = config.Bind("Display", "ShockCones", true,
            "The game's own vapour cone round an aircraft at the sound barrier ([Particles] ShockCone; the game plays it between Mach 0.99 " +
            "and 1.01), drawn in the sensor view as the game has it (to-do 111). The hybrid view shows the game's own.");
        UnitStats = config.Bind("Display", "UnitStats", true,
            "Ship, submarine and aircraft labels list one stat per line: name, speed, noise (dB), depth (submarines) or altitude (aircraft), " +
            "and in orange Emission (radar or jammer on), Active Sonar (pinging) and Cavitating (with bubble rings at the propellers). " +
            "In fair mode the orange lines and an enemy's noise appear only when your side detects them (ESM, sonar intercept, passive sonar).");
        WeaponPlans = config.Bind("Weapons", "WeaponPlans", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: What each weapon will do next by the game's own rules: missiles - the remaining waypoint route (with planned heights) to " +
            "the aim point with ticks where the seeker switches on, terminal approach, pop-up, dive, sea-skim and final altitude start; " +
            "torpedoes - route to the aim " +
            "point, the enable zone (the game's ellipse) and seeker-enable mark, then the search pattern (circle / re-attack circle, snake lane, ladder course, spiral " +
            "depths); free-falling bombs and unguided rockets - the arc and impact point (the game's own estimator); ASROC / RBU - the " +
            "splash point; depth charges - the fuze depth; anti-radiation missiles - the radar they home on; gun shells - where each gun laid its rounds. " +
            "Without Full mode only for the weapon you follow / select and weapons heading for it; in fair mode only for your own weapons.");
        WeaponStates = config.Bind("Weapons", "WeaponStates", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Weapon labels show the flight stage the game has the weapon in (launch, cruise, sea-skim, pop-up, terminal, enable, snake " +
            "search, re-attack, parachute ...), and for your own weapons fuel / run left, launch or seeker malfunction, jammed, on wire.");
        ShowLasers = config.Bind("Weapons", "LaserDesignators", true, "Laser designator beams from the designating unit to what it illuminates.");
        ShowSplashes = config.Bind("Weapons", "ShellSplashes", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Rounds and weapons that burst on the sea surface without hitting anything get a splash ring and a water column instead of " +
            "the red blast sphere, so the fall of shot reads at a glance.");
        ShowJamming = config.Bind("Weapons", "Jamming", true,
            "Jammers that are switched on: an offensive jammer shows its jamming cone as a flat wedge on the sea (the game's jam cone " +
            "width, in yaw, out to the jammer's range); a defensive jammer a zigzag to each incoming weapon it is working on.");
        UnitsMode = config.Bind("Display", "Units", Units.Mode.Auto,
            "Units shown in the view and the menu. Auto: metric while the Metric Units mod runs (with its speed unit), else the game's own " +
            "(nm, ft, kts). Imperial: always nm / ft / kts. Metric: km / m and the metric speed below. Only what is shown changes.");
        MetricSpeed = config.Bind("Display", "MetricSpeed", Units.SpeedUnit.KilometresPerHour,
            "Speed in metric: km/h or m/s (Auto with the Metric Units mod uses that mod's choice).");
        ChaffPuffs = config.Bind("Weapons", "ChaffPuffs", true,
            "Chaff: a small ring at every puff the game laid, held where it was laid, inside the cloud's size rings.");
        DecoyCaptureLines = config.Bind("Weapons", "DecoyCaptureLines", true,
            "A dashed line from a weapon's seeker to the chaff / decoy / noisemaker it is locked on, labelled decoyed (IR / radar / sonar).");
        ShowMines = config.Bind("Weapons", "SeaMines", true, "Sea mines as a spiked symbol labelled MINE (in fair mode only those your side knows of).");
        ShowPings = config.Bind("Display", "SonarPings", false,
            "Active sonars (hull, towed / VDS, dipping, active sonobuoys) send a sphere (cut at the sea surface: a dome under a hull sonar) out at the speed of sound in water to their active " +
            "range, once per round trip; your own (or, in Everything mode, any) send an echo arc back from each target they hold.");
        ShowFires = config.Bind("Display", "Fires", true,
            "Fires on board, as small boxes rising from each burning compartment where the game shows its fire (more boxes for a bigger fire).");
        ShowTowedCables = config.Bind("Display", "TowedCables", true,
            "Tow cables of towed sonar arrays, towed decoys and dipping sonars, along the cable shape the game simulates, while deployed.");
        ShowSonobuoys = config.Bind("Display", "Sonobuoys", true,
            "Sonobuoys as small diamonds labelled active / passive with the hydrophone depth, a line down to the hydrophone, and for your own buoys their range and time left.");
        DrawLogOn = config.Bind("Debug", "DrawLog", false,
            "Debug: writes drawlog.txt beside the dll - every cone, beam, wedge and bearing fan the view draws, with the unit and system " +
            "that drew it, its length and width, and the setting that hides it (new shapes as they appear, the 10 biggest every 10 s).");
        DebugCommands = config.Bind("Debug", "DebugCommands", false,
            "Debug: read debug-command.txt beside the dll once a second and run the commands in it (test hooks). Off: the file is ignored.");
        DebugRecord = config.Bind("Debug", "DebugRecord", false,
            "Records what the view draws each frame so it can be written out as data (debug/*.json) - for automated tests; a little slower while on.");
        DebugDumpSeconds = config.Bind("Debug", "DebugDumpSeconds", 0f,
            "With DebugRecord: write a state file every this many real seconds (0 = only when a test asks: QA 'dump' or debug-command.txt).");
        SearchCones = config.Bind("Display", "SeekerSearchCones", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: A seeker that is switched on but has nothing locked shows its search cone: the seeker's field of view out to its range, " +
            "fainter than a lock cone.");
        TrackingCones = config.Bind("Display", "SeekerTrackingCones", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: A seeker that is on something (locked, homing on an echo, a semi-active receive cone, home on jam) shows its cone onto that " +
            "target. Off hides those cones only; radar beams and datalink lines stay.");
        ShowLayer = config.Bind("Display", "SonarLayer", true,
            "The sonar layer (thermocline) under the selected unit, at the depth the game uses for sonar, as a translucent grid with its depth in feet.");
        ShowBearingFans = config.Bind("Visibility", "BearingFans", true,
            "Fair mode: a track your side only has a bearing for (passive sonar, ESM - the map shows a bearing fan) is drawn as that fan on " +
            "the sea, from the sensor out along the bearing, as wide as the bearing error. Tracks with a position are drawn where the unit " +
            "really is, every frame.");
        FairModels = config.Bind("Models", "FairModeModels", true,
            "In fair mode (Visibility Mode = PlayerTracks), an identified track gets its model too. Unidentified tracks stay symbols.");
        HideSymbolWithModel = config.Bind("Models", "HideSymbolWithModel", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: While a unit's model is drawn, its symbol (circle, dome, bowl and the selection brackets) is left out. The label stays.");
        ShowRangeRings = config.Bind("Display", "RangeRings", false,
            "Circles around the selected unit with their nm labels and bearing ticks, and the circles for radar and sonar range. Off: only the sea grid.");
        ReceiveConeOpacity = config.Bind("Display", "ReceiveConeOpacity", 0.30f,
            "Opacity of receive cones where they leave the target: seekers that home on an illuminated target (semi-active radar, " +
            "semi-active laser) draw their cone from the target into the seeker head, as wide as the weapon.");
        MunitionConeWidth = config.Bind("Display", "MunitionConeEndWidth", 0.3f,
            "Sensor cones are drawn as frustums: at a weapon's end the frustum is this fraction of the weapon's width across (0.3 = 30 % of the missile's width); " +
            "at a ship's sensor it is as wide as the sensor itself; at an aircraft it starts from a point; at the target it runs on until " +
            "the whole target is inside. Seeker cones are hidden while the target is outside the seeker's widest field of view.");
        SeekerFramePosition = config.Bind("Display", "SeekerFramePosition", 0.8f,
            "Where along a munition's model its seeker cone starts, from the tail (0) to the nose tip (1): 0.8 = 80 % of the way to the front, " +
            "1 = the very tip.");
        SeekerFromShape = config.Bind("Display", "SeekerFromShape", true,
            "Missiles: the seeker cones start just ahead of where the model's nose cone levels off, on the nose's own centre line (found from " +
            "the model's shape, once per missile type). Off, or a shape that cannot be read: SeekerFramePosition on the model box's centre line.");
        MunitionsOpaque = config.Bind("Display", "MunitionsOpaque", true,
            "Missiles, torpedoes, bombs and other munitions are drawn solid instead of with the model opacity. Off: the same translucency as ships.");
        BeamFromDish = config.Bind("Display", "BeamFromDish", true,
            "Illuminator / fire-control radar beams start at the middle of the radar's separate dish (when the unit's model has one) and are as wide as " +
            "the dish. Off, or for radars with only a mount: the beam starts at the sensor and is as wide as the whole radar module. Always 20 % narrower.");
        DishAimTolerance = config.Bind("Display", "DishAimTolerance", 10f,
            "A single-target fire-control / illuminator dish (SPG-62, SPG-51 ...) draws its beam on a target once the game's own dish faces " +
            "it within this many degrees (left / right) - the game turns the dish to the target it guides on, slowing as it closes in. " +
            "Aegis-type ships' arrays (SPY-1) draw no beam on targets, only the datalink line to the missile.");
        ClipAtSea = config.Bind("Display", "ClipAtSea", true,
            "Beams and cones are cut at the sea surface: radar, seeker, laser and jamming shapes keep only the part above the water, sonar " +
            "shapes (sonar beams, sonar-homing torpedo seekers - drawn in the sonar colour) only the part below it.");
        SurfaceSearchFanDeg = config.Bind("Display", "SurfaceSearchFanDeg", 3f,
            "A missile fired at a ship or land: its seeker's search cone is cut on top by a ceiling that starts at the seeker and rises this many " +
            "degrees ahead (so it is taller further out), and by the sea below (ClipAtSea) - a thick fan along the sea instead of a cone up into " +
            "the sky. 0: no ceiling.");
        SoftBeams = config.Bind("Display", "SoftBeams", true,
            "Every beam and cone (radar, CIWS, command and laser beams, seeker tracking, search and receive cones, addon cones) gets a soft " +
            "glow halo round it (brightest at the shape, fading out), like a flashlight. The shape itself is drawn as before.");
        TopViewEnabled = config.Bind("TopView", "Enabled", false, "The old top view window (Alt + the toggle key). Off since 2026-12-22: the addon Sensor View - Map took its place.");
        TopViewWindow = config.Bind("TopView", "Window", false,
            "A window with Sensor View seen from straight above, north up, over the unit the camera follows (Alt + the toggle key). Works " +
            "with the view on or off.");
        TopViewMinimap = config.Bind("TopView", "Minimap", false, "Show the top view as a compact minimap. Switch with the Mini and Expand buttons.");
        TopViewCorner = config.Bind("TopView", "MinimapCorner", ScreenCorner.TopRight, "Screen corner for the minimap. Open the top view and use Mini to dock it there.");
        TopViewRangeNm = config.Bind("TopView", "RangeNm", 20f, "How far the top view shows, across (nm; mouse wheel over it, - / +).");
        TopViewSize = config.Bind("TopView", "Size", 420f, "The top view's picture size (px, square, 240 to 1400).");
        TopViewEveryFrames = config.Bind("TopView", "EveryFrames", 2f, "The top view is drawn every this many frames (1 = every frame; it costs " +
            "about as much as the view itself each time it is drawn).");
        TopViewX = config.Bind("TopView", "X", 40f, "Where the top view window is (px from the left).");
        TopViewY = config.Bind("TopView", "Y", 120f, "Where the top view window is (px from the top).");
        FillLayerCap = config.Bind("Display", "FillLayerCap", 4f,
            "Overlapping beams and cones: at most this many filled layers on one spot, so where many overlap the area gets darker but never " +
            "solid (one cone already shows its front and back wall: 2-3 layers). Nearly coincident cones share their glow. 0: no cap or shared glow. 1 to 7.");
        BeamGlowWidth = config.Bind("Display", "BeamGlowWidth", 2f, "Soft beams: the glow reaches this many times the beam's radius.");
        BeamGlowStrength = config.Bind("Display", "BeamGlowStrength", 0.5f, "Soft beams: the glow's brightness against the beam's (0 to 1).");
        LaserRadiusM = config.Bind("Weapons", "LaserRadiusM", 0.5f,
            "Laser designator beams: a straight tube of this radius (metres; the menu shows feet) from the designator to the spot. 0.5 m is " +
            "about a real designator's spot (~1 m across at a few nm: a few cm at the pod, 0.1-0.3 mrad spread). 0: a thin line.");
        LaserMinWidthPx = config.Bind("Weapons", "LaserMinWidthPx", 3f,
            "Laser designator beams: never thinner than this on screen (pixels), so the real-size tube stays visible from far away.");
        RoundedConeEnds = config.Bind("Display", "RoundedConeEnds", true,
            "Every cone and beam (seeker search and tracking cones, radar and dish beams) ends in a dome at its length from the start, as the " +
            "game's map draws a seeker's sector, instead of a flat disc. Off: flat ends (fewer triangles).");
        PerfLog = config.Bind("Debug", "PerfLog", false,   // was true: a line every 10 s for every player (bug list 2026-11-12 #33)
            "Every 10 real seconds in a mission, one \"Perf\" line in LogOutput.log: fps and frame time, Sensor View's own draw and collect time " +
            "(average and worst), and what it drew (contacts, cones, triangles, shells, models, text).");
        IowaSurprise = config.Bind("Debug", "IowaSurprise", false,
            "Gameplay, not display: when a mission loads, each base Iowa on the player's or the enemy's side has a 10 % chance to be the supercharged test Iowa " +
            "(sv_bb_iowa_super; needs the SensorViewTests data folder ticked). Saved games are not changed. " +
            "While on, every Iowa also gets: 133-round bursts from the stock Iowa's 5 inch mounts, guns that keep their real fire rate at low fps / high time compression, " +
            "and radio-command guided 5 inch shells (IowaGuns.cs). Off = none of that code is installed.");
        ExtensionDebug = config.Bind("Debug", "ExtensionDebug", false,
            "Debug for addons (to-do 80): every extension's world and screen drawing (and the label lines it changed) in its own colour, " +
            "its name and draw time at the first thing it drew, and a top-left panel listing every extension with its time and what it drew.");
        ObliqueCones = config.Bind("Display", "ObliqueSeekerCones", true,
            "A munition's seeker cone is cut flat at the seeker end by a plane square to the weapon's own heading (an obliquely cut cone: " +
            "the cut is an ellipse when the cone points away from the heading). Off: the cut is square to the cone's own axis.");
        SeekerFovFill = config.Bind("Display", "SeekerFovFill", 1f,
            "Close in, a seeker frustum narrows onto the aim point once the target would fill more than this share of the seeker's " +
            "field of view (0.5 = half of it, 1 = all of it); from there its angle stays at that share, so it narrows steadily with range.");
        ConeOpacity = config.Bind("Display", "SeekerConeOpacity", 0.12f, "Opacity of the solid seeker cones: active seekers (as wide as the target), true passive seekers (as wide as their field of view), search cones at half (nose end; the far end is about half again).");
        ShowExplosions = config.Bind("Explosions", "Explosions", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Blasts as an expanding, nearly transparent red sphere sized by the game's real blast radius (a small gray one for a malfunctioning warhead).");
        ExplosionSeconds = config.Bind("Explosions", "Seconds", 1.6f, "Real seconds the sphere takes to expand and fade.");
        ExplosionOpacity = config.Bind("Explosions", "Opacity", 0.14f, "Opacity of the sphere when it starts (it fades to 0).");
        ShowModels = config.Bind("Models", "Models", true,
            "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Draw the real hull / airframe / weapon meshes as glowing translucent solids in the contact's colour when the symbol would be bigger than ModelMinPixels.");
        ModelOpacity = config.Bind("Models", "Opacity", 0.3f, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: 0 to 1. Overlapping surfaces add up, so lower values show more of the structure.");
        ModelGlow = config.Bind("Models", "Glow", 1.6f, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Colour gain; above 1 the model is brighter than the symbol colour (feeds the bloom).");
        ModelMinPixels = config.Bind("Models", "MinPixels", 8f, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Below this size on the screen only the symbol is drawn.");
        ModelShading = config.Bind("Models", "Shading", true,
            "Shade the models: lighter or darker by each surface's angle to a light that follows the camera, a soft surface glow in the side " +
            "colour and a rim light on the outline, so their shape reads (War Thunder-like). Off: one flat colour as before. Worked out on the " +
            "CPU per model point, again only when the model or the camera turns.");
        ShadeGameLighting = config.Bind("Models", "ShadeGameLighting", false,
            "Light the models with the game's own lighting instead of Sensor View's shading: the game's Standard shader in the side colour, " +
            "lit by the game's sun and sky as its 3D view is (darker at dusk and night, fog as the game has it). Nothing added. The Shade* " +
            "light settings do not apply then.");
        ShadeGameSmoothness = config.Bind("Models", "ShadeGameSmoothness", 0.2f, "Game lighting: surface smoothness (0 = matte, 1 = glossy).");
        ShadeGameMetallic = config.Bind("Models", "ShadeGameMetallic", 0.3f,
            "Game lighting: how metallic the surfaces are (0 = paint / plastic, 1 = bare metal reflecting the game's sky).");
        ShadeGameShadows = config.Bind("Models", "ShadeGameShadows", true,
            "Game lighting: the models cast and receive the game's sun shadows (superstructure shading the deck). Only solid models " +
            "(opacity 1) receive shadows. Costs some frame time, as the game's own shadows do; none when the game's shadows are off.");
        ShadeGameDetail = config.Bind("Models", "ShadeGameDetail", true,
            "Game lighting: borrow the surface detail of the game's own model materials (normal map: plating, panel lines; occlusion " +
            "map: dark corners), still in the side colour. Parts without such maps stay smooth.");
        ShadeOnGpu = config.Bind("Models", "ShadeOnGpu", true,
            "Shade on the graphics card with Sensor View's own shader (sensorview_shaders.bundle beside the dll) when it is there and loads: " +
            "per pixel, almost no CPU. Otherwise ShadeFallback decides.");
        ShadeFallback = config.Bind("Models", "ShadeFallback", ShadeFallbackMode.CpuShading,
            "When the graphics-card shader is off, missing or will not load (e.g. after a game update): CpuShading = the same look worked " +
            "out on the CPU (costs frame time while the camera turns); Flat = one flat colour as before shading.");
        ModelEdges = config.Bind("Models", "EdgeLines", EdgeMode.FlatOnly,
            "Thin bright lines along the model's hard edges (hull lines, corners, masts, wings) and open edges, worked out once per mesh. " +
            "FlatOnly = only while models are drawn flat (no shading); Always = also over shaded models; Off.");
        EdgeAngle = config.Bind("Models", "EdgeAngle", 30f, "Two faces meeting at more than this angle (degrees) make an edge line. Read when a mesh is first seen.");
        EdgeUseShading = config.Bind("Models", "EdgeUseShading", true, "Only edges the model itself shades hard (its vertices split there) can be edge lines; smooth-shaded round domes, dishes and cylinders get none across their facets. false = by angle alone. Read when a mesh is first seen.");
        EdgeMinFeature = config.Bind("Models", "EdgeMinFeature", 0.03f, "Edge lines that join into a piece smaller than this share of the part's size (0.03 = 3 %: portholes, vents, small fittings) are left out. 0 = keep all. Read when a mesh is first seen.");
        EdgeOpacity = config.Bind("Models", "EdgeOpacity", 0.8f, "0 to 1. Opacity of the edge lines.");
        EdgeGlow = config.Bind("Models", "EdgeGlow", 1.3f, "Edge colour gain on top of the model glow.");
        EdgeMinPixels = config.Bind("Models", "EdgeMinPixels", 40f, "Models smaller than this on the screen get no edge lines.");
        ModelSkipCutouts = config.Bind("Models", "SkipCutoutParts", true,
            "Leave out the parts the game draws with cut-out textures (railings, nets, hull numbers): without the texture they show as solid panels.");
        LandSiteDetail = config.Bind("Models", "LandSiteDetail", true,
            "Fixed land sites (airbases, ports, SAM sites ...): their ground, roads, runways, fences and buildings are drawn with the game's own textures, tinted in the side colour. Off: plain side colour.");
        ModelSkipGroundPlates = config.Bind("Models", "SkipLandGroundPlates", true,
            "Leave out large, flat terrain decals at the base of land sites so the terrain shows through.");
        AircraftSolid = config.Bind("Models", "AircraftSolid", true,
            "Aircraft and helicopters drawn solid whatever the model opacity; only their glass (canopy, windshield) stays see-through.");
        ShadeLightAngle = config.Bind("Models", "ShadeLightAngle", -45f, "Where the light comes from, degrees clockwise from north (-45 = north-west); with ShadeLightFixed off round the camera's view (0 = from behind the camera).");
        ShadeLightHeight = config.Bind("Models", "ShadeLightHeight", 45f, "How high the light stands, degrees above the horizon.");
        ShadeLightFixed = config.Bind("Models", "ShadeLightFixed", true, "The light stands still in the world like a sun (ShadeLightAngle = degrees from north, clockwise; height above the horizon). Off: it goes round with the camera.");
        ShadeOutline = config.Bind("Models", "ShadeOutline", true, "A thin bright line round the model's silhouette.");
        ShadeOutlineWidth = config.Bind("Models", "ShadeOutlineWidth", 1.1f, "How thick that line is, in pixels.");
        ShadeOpacity = config.Bind("Models", "ShadeOpacity", 1f, "Opacity of models in the CPU style (1 = solid); the other styles have ModelOpacity.");
        ShadeBounce = config.Bind("Models", "ShadeBounce", 0.5f, "Light thrown back from below onto the shaded side, so it keeps its shape (0 = none).");
        ShadeSoftness = config.Bind("Models", "ShadeSoftness", 0.08f, "0 = a hard edge between lit and dark sides, 1 = a soft wrap-around fade.");
        ShadeDark = config.Bind("Models", "ShadeDark", 0.36f, "Brightness of the side facing away from the light (0 = black).");
        ShadeGlow = config.Bind("Models", "ShadeGlow", 0f, "Surface glow: the model gives off its own light in its colour, strongest where lit.");
        ShadeGlowWhite = config.Bind("Models", "ShadeGlowWhite", 0.3f, "How far the lit parts run toward white.");
        ShadeSheen = config.Bind("Models", "ShadeSheen", 0f, "Sheen (0 = matte).");
        ShadeSheenSize = config.Bind("Models", "ShadeSheenSize", 0f, "Sheen size: 0 = a tight glint, 1 = broad satin.");
        ShadeRim = config.Bind("Models", "ShadeRim", 0f, "Rim light on the model's outline.");
        ShadeRimWidth = config.Bind("Models", "ShadeRimWidth", 0.35f, "Rim width: 0 = a thin edge, 1 = wide.");
        ShadeContrast = config.Bind("Models", "ShadeContrast", 1.05f, "Contrast of the shaded colour.");
        ShadeSaturation = config.Bind("Models", "ShadeSaturation", 1.05f, "Colour strength (0 = grey, 1 = the side colour as is).");
        ModelFrontOnly = config.Bind("Models", "FrontSurfaceOnly", true, "NO LONGER READ - replaced by the per-type settings in [Ship] / [Air] / [AntiSurface] / [AntiAir] / [Etc] (options menu); it only seeded them once. Was: Draw only each model's nearest surface (still see-through), so decks and parts inside the hull no longer pile up into a bright blob. false = every surface adds up, as before.");
        ForceModels = config.Bind("Models", "ForceHiddenModels", true,
            "In Everything mode, units the game hides because they are unidentified get their model back while the sensor view is on.");
        GlowBloom = config.Bind("Models", "GlowBloom", true,
            "Leave the game's bloom effect running in the sensor view so bright models glow. If the picture looks washed out, set false.");
        BindPerType(config);
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid);
            harmony.CreateClassProcessor(typeof(ForceVisible)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("ForceVisible patch failed, hidden units stay without a model: " + e); Reflect.PatchFailed("ForceVisible patch failed, hidden units stay without a model");
        }
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".iowa");
            harmony.CreateClassProcessor(typeof(IowaSurprise)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("Iowa surprise patch failed (no effect on anything else): " + e);
        }
        IowaGuns.Apply();   // IOWA-GUNS (removable, see IowaGuns.cs): Iowa burst / frame cap / guided 5 in, only while IowaSurprise is on
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".blast");
            harmony.CreateClassProcessor(typeof(BlastPatch)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("BlastPatch failed, no explosion spheres: " + e); Reflect.PatchFailed("BlastPatch failed, no explosion spheres");
        }
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".airburst");
            harmony.CreateClassProcessor(typeof(AirburstPatch)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("AirburstPatch failed, shells that burst in the air draw no sphere: " + e); Reflect.PatchFailed("AirburstPatch failed, shells that burst in the air draw no sphere");
        }
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".ciwseffects");
            harmony.CreateClassProcessor(typeof(CiwsUpdatePatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsEffectPatch)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("CIWS effect patches failed, CIWS / gun round puffs are not drawn: " + e); Reflect.PatchFailed("CIWS effect patches failed, CIWS / gun round puffs are not drawn");
        }
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".endpos");
            harmony.CreateClassProcessor(typeof(DestructionPatch)).Patch();
            harmony.CreateClassProcessor(typeof(DestroyedFlagPatch)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("End position patches failed, weapon end markers use the last collected position: " + e); Reflect.PatchFailed("End position patches failed, weapon end markers use the last collected position");
        }
        try
        {
            // why weapons end (Ends.cs): kills of weapons and their killer, units hit, decoyed / jammed, the game's destruction reasons
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".ends");
            harmony.CreateClassProcessor(typeof(KillPatch)).Patch();
            harmony.CreateClassProcessor(typeof(ShellHitPatch)).Patch();
            harmony.CreateClassProcessor(typeof(CiwsKillPatch)).Patch();
            harmony.CreateClassProcessor(typeof(HitUnitPatch)).Patch();
            harmony.CreateClassProcessor(typeof(DecoyedPatch)).Patch();
            harmony.CreateClassProcessor(typeof(JammedPatch)).Patch();
            harmony.CreateClassProcessor(typeof(DestructionLogPatch)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("End-reason patches failed, weapon end markers fall back to guesses: " + e); Reflect.PatchFailed("End-reason patches failed, weapon end markers fall back to guesses");
        }
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".hoj");
            harmony.CreateClassProcessor(typeof(JamEchoPatch)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("Home-on-jam patch failed, missiles homing on jammers are drawn as their main seeker: " + e); Reflect.PatchFailed("Home-on-jam patch failed, missiles homing on jammers are drawn as their main seeker");
        }
        try
        {
            var harmony = new HarmonyLib.Harmony(Entry.Guid + ".mouse");
            harmony.CreateClassProcessor(typeof(MouseStatePatch)).Patch();
        }
        catch (Exception e)
        {
            Log.LogError("Mouse state patch failed, a click on the Sensor View menu may also reach the 3D world: " + e); Reflect.PatchFailed("Mouse state patch failed, a click on the Sensor View menu may also reach the 3D world");
        }
        try
        {
            // to-do 87: the game's interface (Noesis) takes no mouse event while the pointer is on the menu (NoesisMousePatch)
            // (NoesisView is in the global namespace of Noesis.NoesisGUI.dll, not in Noesis)
            System.Type nv = HarmonyLib.AccessTools.TypeByName("NoesisView") ?? HarmonyLib.AccessTools.TypeByName("Noesis.NoesisView");
            System.Reflection.MethodBase pe = nv == null ? null
                : HarmonyLib.AccessTools.Method(nv, "ProcessEvent", new[] { typeof(UnityEngine.Event), typeof(bool), typeof(bool) });
            if (pe == null) Reflect.PatchFailed("Menu clicks while the game's interface is under the menu: NoesisView.ProcessEvent not found");
            else new HarmonyLib.Harmony(Entry.Guid + ".noesis").Patch(pe, prefix: new HarmonyLib.HarmonyMethod(typeof(NoesisMousePatch), "Prefix"));
        }
        catch (Exception e)
        {
            Log.LogError("Noesis mouse patch failed, the game's interface under the menu may take its clicks: " + e); Reflect.PatchFailed("Noesis mouse patch failed, the game's interface under the menu may take its clicks");
        }
        Runner.Ensure();
        QA.Init();
        Log.LogInfo($"Sensor View {Version} loaded. Config: {Cfg?.ConfigFilePath}");
    }

    /// <summary>Enabled in the config and ticked in the Mods menu.</summary>
    internal static bool Active => Enabled.Value && EnabledInModsMenu();

    private static float _menuCheckedAt = -100f;
    private static bool _menuValue = true;

    internal static bool EnabledInModsMenu()
    {
        if (Time.unscaledTime - _menuCheckedAt < 2f) return _menuValue;
        _menuCheckedAt = Time.unscaledTime;
        try
        {
            if (!Singleton<FileManager>.InstanceExists()) return _menuValue = true;
            string mine = Path.GetFullPath(ModDirectory).TrimEnd('/', '\\');
            foreach (var d in Singleton<FileManager>.Instance.Directories)
            {
                string p = d?.DirectoryInfo?.FullName;
                if (!string.IsNullOrEmpty(p) && string.Equals(Path.GetFullPath(p).TrimEnd('/', '\\'), mine, StringComparison.OrdinalIgnoreCase))
                    return _menuValue = d.IsChecked;
            }
        }
        catch (Exception e)
        {
            Log.LogWarning("Could not read Mods menu state: " + e.Message);
        }
        return _menuValue = true;
    }

    private static readonly System.Collections.Generic.HashSet<string> _logged = new System.Collections.Generic.HashSet<string>();
    internal static void LogOnce(string key, Exception e)
    {
        if (_logged.Add(key))
        {
            Log.LogError($"[{key}] {e}");
            if (Errors.Count >= 200) Errors.RemoveAt(0);
            Errors.Add(key + ": " + e);
        }
        QA.Error(key, e);
    }
}
