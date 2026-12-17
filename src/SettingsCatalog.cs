using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

namespace SensorView;

/// <summary>One row of the options menu: a setting (ConfigEntry) or a custom switch, where it sits and how it is edited.</summary>
internal sealed class MenuItem
{
    internal string Tab, Group, Sub, Label, Note;
    internal string SubSub;                      // a sub-heading inside the heading card (editor "####"), null = none
    internal ConfigEntryBase Entry;              // null for a custom switch
    internal float Min, Max, Step;               // number settings: slider range and step
    internal Func<bool> Get;                     // custom switch (not a cfg entry)
    internal Action<bool> Set;
    internal Func<bool> Visible;                 // shown only while this is true
    internal string Help;                        // a custom switch's help line (settings use their cfg description)
    internal string HelpTopic;                   // a "?" on the row opens this preview (Scene.Preview topic)
    internal float Scale = 1f;                   // a number shown x this (e.g. metres stored, feet shown); Min / Max / Step are in shown units
    internal Units.Q Unit;                       // to-do 69: shown in nm / ft / kts (Scale, Min, Max, Step in those) - metric multiplies them by Units.Factor
    internal bool Colour;                        // the row IS a SensorViewColors.cfg hex colour
    internal ConfigEntry<string> ColourEntry;    // the colour this row draws in (preview square + hex box before the text)

    /// <summary>The row's text key: menu.row.&lt;cfg section&gt;.&lt;cfg key&gt; (colours menu.row.colour....), or from tab and label.</summary>
    internal string Key => _key ??= "menu.row." + (Entry != null
        ? (Colour ? "colour." : "") + Entry.Definition.Section + "." + Entry.Definition.Key
        : SettingsCatalog.Slug(Tab) + "." + SettingsCatalog.Slug(Label));
    private string _key;

    internal string GroupKey => "menu.group." + SettingsCatalog.Slug(Tab) + "." + SettingsCatalog.Slug(Group);
    internal string SubKey => Sub == null ? null : "menu.sub." + SettingsCatalog.Slug(Sub);

    /// <summary>What the menu shows (the text table's, else the English label).</summary>
    internal string LabelText => Units.Relabel(Tx.Get(Key, Label));
    internal string GroupText => Tx.Get(GroupKey, Group);
    internal string SubText => Sub == null ? null : Tx.Get(SubKey, Sub);
    internal string SubSubText => SubSub == null ? null : Tx.Get("menu.subsub." + SettingsCatalog.Slug(SubSub), SubSub);
    internal string NoteText => Note == null ? null : Tx.Get("menu.note." + SettingsCatalog.Slug(Note), Note);

    /// <summary>The help line under the page while the mouse is on the row: the cfg description (or the custom switch's text).</summary>
    internal string HelpKey => "menu.help." + Key.Substring("menu.row.".Length);
    internal string HelpDefault => Help ?? Entry?.Description?.Description;
    internal string HelpText => HelpDefault == null ? null : Tx.Get(HelpKey, HelpDefault);
    /// <summary>The row gets a "?" that opens its full help under it (not colours, not self-explanatory rows: SettingsCatalog.Obvious).</summary>
    internal bool NeedsHelp => !Colour && HelpDefault != null && !SettingsCatalog.Obvious.Contains((Label ?? "").Trim());
}

/// <summary>
/// Every row of the options menu (user 2026-11-03: unit tabs Surface / Ground, Subsurface, Air, each one long page of foldable
/// sections - the unit, then its own weapons by weapon class (2026-11-24: missiles / guns / bombs and rockets / torpedoes and ASW) and countermeasures, each split into
/// headings: on the launcher, in flight, effects, models, for every unit; ground units share the Surface tab - then General, Etc,
/// Exceptions and Mods). Rows show their colour first where one applies. Built once; the menu draws, searches, resets and saves
/// presets from this list only.
/// </summary>
internal static class SettingsCatalog
{
    internal static readonly List<MenuItem> All = new List<MenuItem>();
    /// <summary>Row labels that explain themselves: no "?" (the hover line under the page still shows their help).</summary>
    internal static readonly HashSet<string> Obvious = new HashSet<string>
    {
        "Sensor view",
        "Start missions in sensor view",
        "Key (with Shift: this menu)",
        "Own units",
        "Friendly",
        "Neutral",
        "Hostile",
        "Unknown",
        "Own weapons",
        "Other weapons",
        "Weapons aimed at us",
        "Button folded to an arrow",
        "Button background opacity",
        "Menu size",
        "Sea mines",
        "Survivors (life rafts, ejected pilots)",
        "Trails",
        "Destroyed units stay until the game removes them",
        "Grid",
        "Terrain",
        "Sun height (deg)",
        "Contour spacing (ft)",
        "Labels on countermeasures",
        "Towed decoy wash (bubble cone)",
        "Metric speed",
        "Hide overlapping labels",
        "Symbol size (px)",
        "Beam glow width (x beam)",
        "Beam glow strength",
        "Keep the game's bloom (glow)",
        "Game lighting: smoothness",
        "Game lighting: metallic",
        "Edge lines (outline)",
        "Edge line opacity",
        "Edge line brightness",
        "No edge lines below (pixels)",
        "Light height (deg)",
        "Softness (hard to soft)",
        "Dark side brightness",
        "Surface glow",
        "Glow toward white",
        "Sheen",
        "Sheen size (tight to broad)",
        "Rim light",
        "Rim width",
        "Contrast",
        "Colour strength",
        "Unit trail length (game s)",
        "Weapon trail length (game s)",
        "End markers stay for (s)",
        "Explosion lasts (s)",
        "Explosion opacity",
        "Velocity vector length (s)",
        "Velocity vectors",
        "Wakes of every ship",
        "Sea bed column under the followed sub",
        "Sea bed columns under every sub",
        "Cavitation of every unit",
        "Drop line to the surface",
        "Drop lines",
        "Laser designators",
        "Laser beam minimum width (px)",
        "Search cones",
        "Tracking cones",
        "Sea bed column under the followed torpedo",
        "CIWS tracer brightness",
        "CIWS tracer width",
        "Splashes",
        "Routes of every weapon",
        "Guidance lines of every unit",
        "Sea bed columns under every torpedo",
        "Models",
        "Hide the symbol under a model",
        "Opacity",
        "Glow",
        "Drawn from size (px)",
    };
    /// <summary>Sections folded until the user opens them (by GroupKey).</summary>
    internal static readonly HashSet<string> FoldedByDefault = new HashSet<string>();
    /// <summary>A section's short name in the menu's side list and its indent there (by GroupKey; others use their name, no indent).</summary>
    private static readonly Dictionary<string, (string nav, int level)> Nav = new Dictionary<string, (string, int)>();
    private static readonly Dictionary<string, List<MenuItem>> _sections = new Dictionary<string, List<MenuItem>>();
    private static bool _built;

    internal const string Surface = "Surface", Subsurface = "Subsurface", Air = "Air", Ground = "Ground", General = "General", Etc = "Etc",
        Exceptions = "Exceptions", Mods = "Mods";

    // where the next rows go
    private static string _tab, _group, _sub, _subSub, _groupKey;
    /// <summary>The unit kind / weapon class of each unit, weapon and countermeasure section (by GroupKey): menu syncs pair sections by it.</summary>
    internal static readonly Dictionary<string, Cat> SectionCat = new Dictionary<string, Cat>();

    private static void Tab(string t) { _tab = t; _group = null; _sub = null; _subSub = null; }

    private static void Section(string g, bool folded = false, string nav = null, int level = 0)
    {
        _group = g;
        _sub = null;
        _subSub = null;
        string key = "menu.group." + Slug(_tab) + "." + Slug(g);
        _groupKey = key;
        if (folded) FoldedByDefault.Add(key);
        if (nav != null || level > 0) Nav[key] = (nav ?? g, level);
    }

    /// <summary>The first row of each section of a tab, in order (the side list).</summary>
    internal static List<MenuItem> Sections(string tab)
    {
        Build();
        if (_sections.TryGetValue(tab, out var list)) return list;
        list = new List<MenuItem>();
        string last = null;
        foreach (MenuItem it in All)
            if (it.Tab == tab && it.GroupKey != last) { list.Add(it); last = it.GroupKey; }
        _sections[tab] = list;
        return list;
    }

    /// <summary>A section's name in the side list and its indent level.</summary>
    internal static (string text, int level) NavOf(MenuItem first) =>
        Nav.TryGetValue(first.GroupKey, out var n) ? (Tx.Get(NavKey(first.GroupKey), n.nav), n.level) : (first.GroupText, 0);

    private static string NavKey(string groupKey) => "menu.nav." + groupKey.Substring("menu.group.".Length);

    private static void Sub(string s) { _sub = s; _subSub = null; }
    /// <summary>A sub-heading inside the current heading card (a divider: the rows after it, down to the next one, belong to it).</summary>
    private static void SubSub(string s) => _subSub = s;

    internal static void Build()
    {
        if (_built) return;
        _built = true;

        // tabs and sections as the user laid them out in the menu layout editor (v4, 2026-11-24): one tab per unit type, weapon
        // sections by weapon class, missiles split by their designed target (Cats.RoleOf)
        // ================================ Surface ================================
        Tab(Surface);
        UnitSection("Ships", new Cat(Kind.Ship, Role.Unit), Plugin.ShowSurface, ship: true);
        WeaponSection("Ships' weapons: SAM", Kind.Ship, Role.Sam, "On the ship", "SAM");
        WeaponSection("Ships' weapons: SSM", Kind.Ship, Role.Ssm, "On the ship", "SSM");
        WeaponSection("Ships' weapons: guns and CIWS", Kind.Ship, Role.Gun, "On the ship", "Guns and CIWS");
        WeaponSection("Ships' weapons: torpedoes and ASW", Kind.Ship, Role.Asw, "On the ship", "Torpedoes and ASW");
        CounterSection("Ships' countermeasures", Kind.Ship);

        // ================================ Subsurface ================================
        Tab(Subsurface);
        UnitSection("Submarines", new Cat(Kind.Sub, Role.Unit), Plugin.ShowSub, sub: true);
        WeaponSection("Submarines' weapons: SAM", Kind.Sub, Role.Sam, "On the submarine", "SAM");
        WeaponSection("Submarines' weapons: SSM", Kind.Sub, Role.Ssm, "On the submarine", "SSM");
        WeaponSection("Submarines' weapons: torpedoes", Kind.Sub, Role.Asw, "On the submarine", "Torpedoes");
        CounterSection("Submarines' countermeasures", Kind.Sub);

        // ================================ Air ================================
        Tab(Air);
        UnitSection("Aircraft and helicopters", new Cat(Kind.Air, Role.Unit), Plugin.ShowAir, air: true);
        WeaponSection("Aircraft's weapons: AAM", Kind.Air, Role.Sam, "On the aircraft", "AAM");
        WeaponSection("Aircraft's weapons: ASM", Kind.Air, Role.Ssm, "On the aircraft", "ASM");
        WeaponSection("Aircraft's weapons: guns and cannons", Kind.Air, Role.Gun, "On the aircraft", "Guns");
        WeaponSection("Aircraft's weapons: bombs and rockets", Kind.Air, Role.Bomb, "On the aircraft", "Bombs and rockets");
        WeaponSection("Aircraft's weapons: torpedoes and ASW", Kind.Air, Role.Asw, "On the aircraft", "Torpedoes and ASW");
        CounterSection("Aircraft's countermeasures", Kind.Air);

        // ================================ Ground ================================
        Tab(Ground);
        UnitSection("Ground units", new Cat(Kind.Other, Role.Unit), Plugin.ShowGround);
        WeaponSection("Ground units' weapons: SAM", Kind.Other, Role.Sam, "On the unit", "SAM");
        WeaponSection("Ground units' weapons: SSM", Kind.Other, Role.Ssm, "On the unit", "SSM");
        WeaponSection("Ground units' weapons: guns", Kind.Other, Role.Gun, "On the unit", "Guns");

        // ================================ General ================================
        Tab(General);
        Section("View");
        Custom("Sensor view", () => Runner.On, v => { if (v != Runner.On) Runner.Toggle(); },
            "Switches the sensor view on and off (the same as its key and the main button).");
        Add("Keep the game's 3D picture (hybrid)", Plugin.HybridView);
        Add("  with our terrain", Plugin.HybridTerrain);
        Add("  with our sea grid and rings", Plugin.HybridGrid);
        Add("  with our models", Plugin.HybridModels);
        Add("Key (with Shift: this menu)", Plugin.ToggleKey);
        Add("Next preset key", Plugin.PresetKey);
        Add("Start missions in sensor view", Plugin.StartOn, note: "next mission");
        Custom("Show all units, enemy", () => Plugin.AllUnits, v =>
        {
            Plugin.Visibility.Value = v ? Plugin.VisibilityMode.Everything : Plugin.VisibilityMode.PlayerTracks;
            if (!v) Plugin.HorizonLimit.Value = true;   // as the old panel: turning it off puts the horizon limit back on
        }, "On: every unit and weapon in the mission at its true position. Off (fair mode): only what your side has tracked, where " +
           "your sensors put it.");
        Custom("Strict fair", () => Plugin.Strict, v =>
        {
            Plugin.Visibility.Value = v ? Plugin.VisibilityMode.Strict : Plugin.VisibilityMode.PlayerTracks;
        }, "No more than the game's own map and 3D view show. Your own units keep everything; identified allies and neutrals keep the " +
           "fair-mode rules; every other contact is only its name at the map's position - no model, symbol, beams, cones, lines or end " +
           "marks - and your own weapons' labels and end marks lose what only the truth knows (time to impact, decoyed, jammed, why it " +
           "missed). The game's Hide unidentified in 3D switches it on and off too.");
        Add("Horizon limit", Plugin.HorizonLimit, visible: () => Plugin.AllUnits);
        Num("Draw distance (nm, 0 = no limit)", Plugin.DrawDistanceNm, 0f, 300f, 5f);
        All[All.Count - 1].Unit = Units.Q.Distance;
        Custom("Hide unidentified in 3D (game option)", () => Runner.HideOption, Runner.SetHideOption,
            "The game's own option (Options > Gameplay): unidentified contacts are not drawn in 3D. Turning it on switches Sensor View to " +
            "strict fair; turning it off goes back to the mode it was in.");
        Section("Sound");
        Add("Keep sound when zoomed out", Plugin.KeepSoundZoomedOut);
        // stored in metres, shown in feet like every height and short distance (to-do 69 made the unit switchable)
        Num("Listener stays within (ft)", Plugin.SoundListenerDistanceM, 150f, 10000f, 50f, visible: () => Plugin.KeepSoundZoomedOut.Value);
        All[All.Count - 1].Scale = 3.28084f;
        All[All.Count - 1].Unit = Units.Q.Height;
        Section("Fair mode");
        Add("Map contacts (dashed symbols)", Plugin.MapContacts);
        Num("Lost track fades over (s)", Plugin.LostFadeSeconds, 0f, 600f, 10f);
        Num("Precise below (nm)", Plugin.PrecisionMarginNm, 0f, 5f, 0.05f);
        All[All.Count - 1].Unit = Units.Q.Distance;
        Num("Freeze position above (nm)", Plugin.FreezeAboveNm, 0f, 20f, 0.5f);
        All[All.Count - 1].Unit = Units.Q.Distance;
        Add("Bearing-only fans", Plugin.ShowBearingFans);
        Add("Models for identified tracks", Plugin.FairModels);
        Section("Show sides");
        Add("Own units", Plugin.ShowOwnUnits, colour: "Own");
        Add("Friendly", Plugin.ShowFriendly, colour: "Friendly");
        Add("Neutral", Plugin.ShowNeutral, colour: "Neutral");
        Add("Hostile", Plugin.ShowHostile, colour: "Hostile");
        Add("Unknown", Plugin.ShowUnknown, colour: "Unknown");
        Section("Show weapons");
        Add("Own weapons", Plugin.ShowOwnWeapons);
        Add("Other weapons", Plugin.ShowOtherWeapons);
        Add("Weapons aimed at us", Plugin.ShowWeaponsAtUs);
        Section("Menu and button");
        Add("Main button", Plugin.ShowButton);
        Add("Button folded to an arrow", Plugin.ButtonCollapsed);
        Num("Button background opacity", Plugin.PanelOpacity, 0.15f, 1f, 0.05f);
        Num("Menu size", Plugin.MenuScale, 0.5f, 2f, 0.05f);

        // ================================ Etc ================================
        Tab(Etc);
        Section("Other units");
        Add("Sea mines", Plugin.ShowMines, colour: "SeaMine");
        Add("Survivors (life rafts, ejected pilots)", Plugin.ShowSurvivors, colour: "Survivors");
        Cat misc = new Cat(Kind.Misc, Role.Unit);
        Sub("Survivors and mines");
        Per("Labels", Plugin.LabelsBy, misc);
        Per("Trails", Plugin.TrailsBy, misc);
        ModelRows(misc, "Survivors' and mines' models");
        Sub("Destroyed units");
        Add("Destroyed units", Plugin.ShowDestroyed, colour: "Destroyed");
        Num("Destroyed units stay for (s)", Plugin.DestroyedHideSeconds, 0f, 1800f, 30f, visible: () => !Plugin.KeepDestroyed.Value);
        Add("Destroyed units stay until the game removes them", Plugin.KeepDestroyed);
        Section("Scene");
        Add("Grid", Plugin.ShowGrid, colour: "Grid");
        Add("Terrain", Plugin.ShowTerrain);
        Add("Grid on land", Plugin.TerrainGrid, colour: "TerrainGrid");
        Add("Stepped terrain bands", Plugin.TerrainBands);
        Add("Terrain look", Plugin.TerrainLook, visible: () => Plugin.ShowTerrain.Value);
        Num("Hill shading", Plugin.TerrainHillshade, 0f, 1.3f, 0.1f, visible: () => Plugin.ShowTerrain.Value && Plugin.TerrainLook.Value != Plugin.TerrainLookMode.Classic);
        Num("Relief (height exaggeration)", Plugin.TerrainRelief, 1f, 10f, 0.5f, visible: () => Plugin.ShowTerrain.Value && Plugin.TerrainLook.Value != Plugin.TerrainLookMode.Classic);
        Add("Terrain shadows", Plugin.TerrainShadows, visible: () => Plugin.ShowTerrain.Value && Plugin.TerrainLook.Value != Plugin.TerrainLookMode.Classic);
        Num("Sun direction (deg)", Plugin.TerrainSunAzimuth, 0f, 359f, 15f, visible: () => Plugin.ShowTerrain.Value && Plugin.TerrainLook.Value != Plugin.TerrainLookMode.Classic);
        Num("Sun height (deg)", Plugin.TerrainSunHeight, 5f, 85f, 5f, visible: () => Plugin.ShowTerrain.Value && Plugin.TerrainLook.Value != Plugin.TerrainLookMode.Classic);
        Add("Contour lines", Plugin.TerrainContours, visible: () => Plugin.ShowTerrain.Value);
        Num("Contour spacing (ft)", Plugin.TerrainContourFeet, 50f, 2000f, 50f, visible: () => Plugin.ShowTerrain.Value && Plugin.TerrainContours.Value);
        Add("Sonar layer (thermocline)", Plugin.ShowLayer, colour: "Sonar");
        Add("Vapour cone at Mach 1 (game effect)", Plugin.ShowShockCones);
        Add("Game's own effects instead of ours (explosions, splashes, fire, smoke, exhaust)", Plugin.GameEffectsOverlay);
        Add("Game's effects in Sensor View colours (missile jets, chaff, flares, noisemakers, vapour cone)", Plugin.GameLookEffects);
        // missile jets / countermeasures game look, cut at the sea, chaff puffs, decoy lines, towed decoy wash and countermeasure labels:
        // one copy per weapon / countermeasure section now (menu layout editor v4, SPLIT rows; LookSettings)
        Num("  colour: game to Sensor View", Plugin.GameLookTint, 0f, 1f, 0.05f);
        Add("Jamming", Plugin.ShowJamming, colour: "Jamming");
        Section("Labels and symbols");
        Add("Units", Plugin.UnitsMode);
        Add("Metric speed", Plugin.MetricSpeed, visible: () => Plugin.UnitsMode.Value != Units.Mode.Imperial);
        Add("Hide overlapping labels", Plugin.HideOverlappingLabels);
        Add("One stat per label line", Plugin.UnitStats);
        Add("Relative speed in labels", Plugin.ShowRadial);
        Add("Fixed real-world sizes", Plugin.FixedSizes);
        Add("Place beams and seekers from the model's shape", Plugin.ShapeRules);
        Num("Symbol size (ft)", Plugin.SymbolFeet, 100f, 5000f, 50f, visible: () => Plugin.FixedSizes.Value);
        Num("Smallest on screen (px)", Plugin.FixedMinPixels, 2f, 20f, 1f, visible: () => Plugin.FixedSizes.Value);
        Num("Symbol size (px)", Plugin.IconPixels, 4f, 30f, 1f);
        Num("Symbol outline opacity", Plugin.SymbolLineOpacity, 0f, 1f, 0.05f);
        Section("Models look");
        Add("Show models the game hides", Plugin.ForceModels);
        Add("Keep the game's bloom (glow)", Plugin.GlowBloom, note: "on view re-toggle");
        Section("Render");   // the ships' model rows (menu layout editor v4: "whole thing goes to render tab in etc")
        ModelRows(new Cat(Kind.Ship, Role.Unit), "Ships' models");
        Section("Model shading");
        Add("Shade the models (light, glow, rim)", Plugin.ModelShading);
        Add("Use the game's lighting (its sun and sky)", Plugin.ShadeGameLighting, visible: () => Plugin.ModelShading.Value);
        Num("Game lighting: smoothness", Plugin.ShadeGameSmoothness, 0f, 1f, 0.05f, visible: () => Plugin.ModelShading.Value && Plugin.ShadeGameLighting.Value);
        Num("Game lighting: metallic", Plugin.ShadeGameMetallic, 0f, 1f, 0.05f, visible: () => Plugin.ModelShading.Value && Plugin.ShadeGameLighting.Value);
        Add("Game lighting: shadows", Plugin.ShadeGameShadows, visible: () => Plugin.ModelShading.Value && Plugin.ShadeGameLighting.Value);
        Add("Game lighting: surface detail from the game's models", Plugin.ShadeGameDetail, visible: () => Plugin.ModelShading.Value && Plugin.ShadeGameLighting.Value);
        Add("Shade on the graphics card (when its shader is installed)", Plugin.ShadeOnGpu, visible: () => Plugin.ModelShading.Value);
        Add("Without the graphics-card shader", Plugin.ShadeFallback, visible: () => Plugin.ModelShading.Value);
        Add("Edge lines (outline)", Plugin.ModelEdges);
        Func<bool> ed = () => Plugin.ModelEdges.Value != Plugin.EdgeMode.Off;
        Num("Edge line opacity", Plugin.EdgeOpacity, 0f, 1f, 0.05f, visible: ed);
        Num("Edge line brightness", Plugin.EdgeGlow, 0.2f, 3f, 0.05f, visible: ed);
        Num("Edge angle (deg, new meshes)", Plugin.EdgeAngle, 5f, 90f, 1f, visible: ed);
        Num("No edge lines below (pixels)", Plugin.EdgeMinPixels, 0f, 400f, 5f, visible: ed);
        Add("Aircraft solid (glass stays see-through)", Plugin.AircraftSolid);
        Add("Leave out railings and nets (cut-out parts)", Plugin.ModelSkipCutouts);
        Func<bool> sh = () => Plugin.ModelShading.Value;
        Num("Light angle round the view (deg)", Plugin.ShadeLightAngle, -180f, 180f, 5f, visible: sh);
        Num("Light height (deg)", Plugin.ShadeLightHeight, 0f, 90f, 5f, visible: sh);
        Num("Softness (hard to soft)", Plugin.ShadeSoftness, 0f, 1f, 0.05f, visible: sh);
        Num("Dark side brightness", Plugin.ShadeDark, 0f, 0.9f, 0.05f, visible: sh);
        Num("Surface glow", Plugin.ShadeGlow, 0f, 1f, 0.05f, visible: sh);
        Num("Glow toward white", Plugin.ShadeGlowWhite, 0f, 1f, 0.05f, visible: sh);
        Num("Sheen", Plugin.ShadeSheen, 0f, 1f, 0.05f, visible: sh);
        Num("Sheen size (tight to broad)", Plugin.ShadeSheenSize, 0f, 1f, 0.05f, visible: sh);
        Num("Rim light", Plugin.ShadeRim, 0f, 1f, 0.05f, visible: sh);
        Num("Rim width", Plugin.ShadeRimWidth, 0f, 1f, 0.05f, visible: sh);
        Num("Contrast", Plugin.ShadeContrast, 0.5f, 1.6f, 0.05f, visible: sh);
        Num("Colour strength", Plugin.ShadeSaturation, 0f, 1.5f, 0.05f, visible: sh);
        Section("Times");
        Num("Unit trail length (game s)", Plugin.TrailSeconds, 30f, 1800f, 30f);
        Num("Velocity vector length (s)", Plugin.VelocitySeconds, 10f, 600f, 10f);
        Section("Off by default");
        Add("Velocity vectors", Plugin.ShowVelocity);
        Add("Sonar pings", Plugin.ShowPings, colour: "Sonar");
        Add("Range rings (selected unit)", Plugin.ShowRangeRings, colour: "RangeRings");
        Add("Error ellipses (fair mode)", Plugin.ContactEllipses);
        Add("Radar rings", Plugin.ShowRadarRings, colour: "Radar");
        Add("Radar rings for", Plugin.RingsFor, visible: () => Plugin.ShowRadarRings.Value);
        Add("Surface search rings", Plugin.RingsSurface, visible: () => Plugin.ShowRadarRings.Value);
        Add("Air search rings", Plugin.RingsAir, visible: () => Plugin.ShowRadarRings.Value);
        Num("Air ring target altitude (ft)", Plugin.AirRingAltitudeMeters, 0f, 65000f, 500f, visible: () => Plugin.ShowRadarRings.Value);
        All[All.Count - 1].Scale = 3.28084f;   // stored in metres
        All[All.Count - 1].Unit = Units.Q.Height;
        Section("Debug");
        Add("Performance line in the log every 10 s", Plugin.PerfLog);
        Add("Draw log (LogOutput.log)", Plugin.DrawLogOn);
        Add("Record what the view draws (automated tests)", Plugin.DebugRecord);
        Num("Write a state file every (s, 0 = on request)", Plugin.DebugDumpSeconds, 0f, 120f, 1f, visible: () => Plugin.DebugRecord.Value);
        Add("Extension debug view (each addon's drawing in its own colour, named, timed)", Plugin.ExtensionDebug);
        Add("Iowa surprise (gameplay: 10 % of Iowas, yours and the enemy's, are the test super Iowa; every Iowa gets 133-round 5 in bursts, uncapped fire rate, guided 5 in)", Plugin.IowaSurprise);
        Section("Colours", folded: true);
        foreach (var (entry, section) in Style.Entries)
        {
            Sub(section);
            All.Add(new MenuItem { Tab = _tab, Group = _group, Sub = _sub, SubSub = _subSub, Label = Words(entry.Definition.Key), Entry = entry, Colour = true, ColourEntry = entry });
        }

        // ================================ Mods: the master switch; each extension is listed live by OptionsMenu ================================
        Tab(Mods);
        Section("Mod extensions");
        Add("Draw what other mods add (extensions, [Rule:] labels)", Plugin.ShowExtensions);
        Section("Built-in support for other mods");
        Add("Guided Shells mod (radio-command shells; laser-guided ones like the Alaska-class cruiser's 203 mm CLGP always show)", Plugin.CompatGuidedShells);
        Add("Metric Units (Units = Auto follows it)", Plugin.CompatMetricUnits);
    }

    /// <summary>A unit kind itself: show, label, trails, its own gear, its model.</summary>
    private static void UnitSection(string group, Cat c, ConfigEntry<bool> show, bool ship = false, bool sub = false, bool air = false)
    {
        Section(group);
        SectionCat[_groupKey] = c;
        Sub("Show");
        Add(group == "Ground units" ? "Show ground units" : group == "Ships" ? "Show surface ships" : group == "Submarines" ? "Show submarines" : "Show aircraft and helicopters", show);
        Per("Labels", Plugin.LabelsBy, c);
        Per("Trails", Plugin.TrailsBy, c);
        if (ship)
        {
            Sub("Around the ship");
            Add("Wakes", Plugin.ShowWakeBubbles, colour: "WakeBubble");
            Add("Wakes of every ship", Plugin.AllWakes, colour: "WakeBubble");
            Add("Fires", Plugin.ShowFires, colour: "Fire");
        }
        if (sub)
        {
            Sub("Around the submarine");
            Per("Drop line to the surface", Plugin.DropLinesBy, c);
            Per("Sea bed column under the followed sub", Plugin.SeabedBy, c);
            Per("Sea bed columns under every sub", Plugin.AllSeabedBy, c);
            Add("Cavitation of every unit", Plugin.AllCavitation, colour: "Alert");
        }
        if (air)
        {
            Sub("Around the aircraft");
            Per("Drop lines", Plugin.DropLinesBy, c);
        }
        Sub("Sensors and gear");
        if (ship)   // one switch per kind of gear (menu layout editor v4)
        {
            Per("Jammers", Plugin.BeamsBy, c, colour: "Jamming");
            Add("MAD", Plugin.ShipMad, colour: "MadBird");
            Per("Towed arrays", Plugin.TowedBy, c, colour: "TowedArray");
            Add("VDS", Plugin.ShipVds, colour: "Vds");
            Add("Towed decoys", Plugin.ShipTowedDecoys, colour: "TowedDecoy");
            Add("Cables", Plugin.ShipTowCables, colour: "TowedCable");
        }
        else
        {
            string gear = sub ? "Towed arrays and jammers" : air ? "Jammers and MAD" : "Jammers and gear";
            Per(gear, Plugin.BeamsBy, c, colour: air ? "MadBird" : "Jamming");
            if (sub || air)
                Per(sub ? "Towed arrays and decoys, with cables" : "Towed MAD and dipping sonar", Plugin.TowedBy, c, colour: air ? "MadBird" : null);
        }
        if (!ship) ModelRows(c);   // the ships' model rows are in Etc > Render
    }

    /// <summary>
    /// One weapon group of a unit kind: what the launching unit draws, the munition in flight, its effects, its models, and the
    /// "for every unit" switches - every row only where that slot has the setting.
    /// </summary>
    private static void WeaponSection(string group, Kind k, Role r, string onLauncher, string nav)
    {
        Cat c = new Cat(k, r);
        string seeker = r == Role.Asw ? "Sonar" : "Radar";
        Section(group, folded: true, nav: nav, level: 1);
        SectionCat[_groupKey] = c;

        Sub(onLauncher);
        Per("Radar beams, guidance lines and cones", Plugin.BeamsBy, c, colour: r == Role.Asw ? "Sonar" : "Radar");
        if (k == Kind.Ship && r == Role.Sam)
        {
            Add("Illuminator beams start at the dish", Plugin.BeamFromDish, colour: "Radar");
            Num("Illuminator dish aim tolerance (deg)", Plugin.DishAimTolerance, 1f, 45f, 1f);
        }
        if (k == Kind.Ship && r == Role.Gun) Add("CIWS radar beams", Plugin.CiwsRadarBeams, colour: "Radar");
        // the aircraft's laser designator: one setting, in the place of the old air-to-surface section (user 2026-11-24)
        if (k == Kind.Air && r == Role.Bomb)
        {
            Add("Laser designators", Plugin.ShowLasers, colour: "Laser");
            Num("Laser beam radius (ft)", Plugin.LaserRadiusM, 0f, 30f, 0.1f, visible: () => Plugin.ShowLasers.Value);
            All[All.Count - 1].Scale = 3.28084f;   // stored in metres, shown in feet as the game shows lengths
            All[All.Count - 1].Unit = Units.Q.Height;
            Num("Laser beam minimum width (px)", Plugin.LaserMinWidthPx, 0f, 10f, 0.5f, visible: () => Plugin.ShowLasers.Value);
        }
        if (k == Kind.Air && r == Role.Asw) Add("Sonobuoys", Plugin.ShowSonobuoys, colour: "Sonobuoy");
        Look("Munitions still on the unit (pylons, launchers)", LookSettings.CarriedMunitions, c);

        Sub("In flight");
        Per("Labels", Plugin.LabelsBy, c);
        Per("Weapon data in labels", Plugin.WeaponDataBy, c);
        Per("Weapon state in labels", Plugin.WeaponStatesBy, c);
        Per("Trails", Plugin.TrailsBy, c);
        LookNum("  Trail length (game s)", LookSettings.WeaponTrailSeconds, c, 5f, 600f, 5f);
        Per("Search cones", Plugin.SearchConesBy, c, colour: seeker);
        Per("Tracking cones", Plugin.TrackingConesBy, c, colour: seeker);
        Per("Routes", Plugin.RoutesBy, c);
        if (k == Kind.Sub && r == Role.Asw) All[All.Count - 1].HelpTopic = "torpedoroute";
        Per("Drop lines", Plugin.DropLinesBy, c);
        if (r == Role.Asw)   // torpedoes are only in the Asw slots (Cats.RoleOf)
            Per("Sea bed column under the followed torpedo", Plugin.SeabedBy, c);
        Per("End markers", Plugin.EndMarkersBy, c);
        LookNum("  End markers stay for (s)", LookSettings.DeathMarkerSeconds, c, 2f, 60f, 1f);

        // this section's own copies of the old Etc "Cones and beams look" rows (only where the section has them: LookSettings.Bind)
        Sub("Cones and beams look");
        LookNum("Seeker cone opacity", LookSettings.ConeOpacity, c, 0f, 0.5f, 0.01f);
        LookNum("Cone end width", LookSettings.MunitionConeWidth, c, 0.05f, 1f, 0.05f);
        LookNum("Seeker start along the model", LookSettings.SeekerFramePosition, c, 0.5f, 1f, 0.01f);
        Look("Seeker start from the nose shape", LookSettings.SeekerFromShape, c);
        Look("Oblique seeker cone cut", LookSettings.ObliqueCones, c);
        Look("Rounded cone ends", LookSettings.RoundedConeEnds, c);
        LookNum("Close-in field of view fill", LookSettings.SeekerFovFill, c, 0.1f, 1f, 0.05f);
        Look("Glow round radar and laser beams", LookSettings.SoftBeams, c);
        LookNum("  Beam glow width (x beam)", LookSettings.BeamGlowWidth, c, 1.2f, 4f, 0.1f, visible: () => LookSettings.SoftBeams.Of(c));
        LookNum("  Beam glow strength", LookSettings.BeamGlowStrength, c, 0f, 1f, 0.05f, visible: () => LookSettings.SoftBeams.Of(c));
        Look("Cut beams and cones at the sea surface", LookSettings.ClipAtSea, c);
        if (LookNum("Surface search fan ceiling (deg)", LookSettings.SurfaceSearchFanDeg, c, 0.5f, 15f, 0.5f)) All[All.Count - 1].HelpTopic = "surfacefan";
        if (Look("Sea-skimmer search cone: only the strip of sea it sees", LookSettings.SeaSkimmerCut, c, colour: "Radar")) All[All.Count - 1].HelpTopic = "seaskimmer";
        LookNum("  Strip reaches the sea at (% of seeker range)", LookSettings.SeaSkimmerStartPercent, c, 1f, 95f, 1f, visible: () => LookSettings.SeaSkimmerCut.Of(c));
        if (LookNum("  End height (ft)", LookSettings.SeaSkimmerEndHeightM, c, 0f, 1000f, 10f, visible: () => LookSettings.SeaSkimmerCut.Of(c)))
        {
            All[All.Count - 1].Scale = 3.28084f;   // stored in metres, shown in feet as the game shows heights
            All[All.Count - 1].Unit = Units.Q.Height;
        }
        LookNum("No gun aim cross at or above (rpm)", LookSettings.FastGunRpm, c, 10f, 600f, 10f);

        Sub("Effects");
        bool ciws = k == Kind.Ship && r == Role.Gun;
        if (!ciws) Per("Gun rounds", Plugin.RoundsBy, c, colour: "GunShell");   // (guns sections only)
        Per(ciws ? "Explosions (and CIWS hits)" : "Explosions", Plugin.ExplosionsBy, c, colour: "Explosion");
        LookNum("  Explosion lasts (s)", LookSettings.ExplosionSeconds, c, 0.3f, 5f, 0.1f);
        LookNum("  Explosion opacity", LookSettings.ExplosionOpacity, c, 0f, 0.5f, 0.01f, colour: "Explosion");
        Per("Splashes", Plugin.SplashesBy, c, colour: "ShellSplash");
        if (ciws)   // the ships' guns: explosions, splashes, then the rounds and CIWS rows (editor layout v4)
        {
            Per("Gun rounds (and CIWS)", Plugin.RoundsBy, c, colour: "GunShell");
            Add("CIWS as the game's tracers", Plugin.CiwsGameTracers, colour: "CiwsRound");
            Num("CIWS tracer brightness", Plugin.CiwsTracerBrightness, 0.5f, 5f, 0.1f);
            Num("CIWS tracer width", Plugin.CiwsTracerScale, 0.5f, 6f, 0.1f);
        }
        Look("Missile jets: game effect in Sensor View colours", LookSettings.GameLookJets, c);

        ModelRows(c, "Munition models");
        Look("Munitions solid", LookSettings.MunitionsOpaque, c);

        Sub("For every unit, not only the followed / selected one");
        Per("Routes of every weapon", Plugin.AllRoutesBy, c);
        if (k == Kind.Sub && r == Role.Asw) All[All.Count - 1].HelpTopic = "torpedoroute";
        Per("Guidance lines of every unit", Plugin.AllLinksBy, c, colour: "Datalink");
        if (r == Role.Asw) Per("Sea bed columns under every torpedo", Plugin.AllSeabedBy, c);

        if (k == Kind.Ship && r == Role.Sam)
        {
            Sub("Missile");
            SubSub("SARH/TVM exclusive");
            Num("Semi-active receive cone opacity", Plugin.ReceiveConeOpacity, 0f, 1f, 0.02f, colour: "SemiActiveReceiveLink");
        }
    }

    private static void CounterSection(string group, Kind k)
    {
        Cat c = new Cat(k, Role.Countermeasure);
        Section(group, folded: true, nav: "Countermeasures", level: 1);
        SectionCat[_groupKey] = c;
        Sub("Show");
        Per("Countermeasures", Plugin.CountermeasuresBy, c, colour: "Countermeasure");
        Per("Labels", Plugin.LabelsBy, c);
        Look("Labels on countermeasures", LookSettings.CountermeasureLabels, c);
        Look("Chaff: every puff", LookSettings.ChaffPuffs, c, colour: "Countermeasure");
        Look("Line from a decoyed weapon to the decoy", LookSettings.DecoyCaptureLines, c, colour: "Spoofed");
        Look("Towed decoy wash (bubble cone)", LookSettings.TowedDecoyWash, c);
        Look("Chaff, flares and noisemakers: game effect in Sensor View colours", LookSettings.GameLookCountermeasures, c);
    }

    /// <summary>A section's own copy of a split look switch (LookSettings); false when the section has none.</summary>
    private static bool Look(string label, LookSettings.Look<bool> l, Cat cat, string colour = null)
    {
        if (l?.By[cat] == null) return false;
        Add(label, l.By[cat], colour: colour);
        return true;
    }

    private static bool LookNum(string label, LookSettings.Look<float> l, Cat cat, float min, float max, float step, Func<bool> visible = null, string colour = null)
    {
        if (l?.By[cat] == null) return false;
        Num(label, l.By[cat], min, max, step, visible: visible, colour: colour);
        return true;
    }

    /// <summary>The model rows of a slot: on / off, front surface only, symbol under it, opacity, glow, from what size.</summary>
    private static void ModelRows(Cat cat, string sub = "Model")
    {
        Sub(sub);
        Per("Models", Plugin.ModelsBy, cat);
        Per("Front surface only", Plugin.FrontOnlyBy, cat);
        Per("Hide the symbol under a model", Plugin.HideSymbolBy, cat);
        PerNum("Opacity", Plugin.ModelOpacityBy, cat, 0.05f, 1f, 0.01f);
        PerNum("Glow", Plugin.ModelGlowBy, cat, 0.1f, 4f, 0.05f);
        PerNum("Drawn from size (px)", Plugin.ModelMinPixelsBy, cat, 1f, 50f, 1f);
    }

    /// <summary>A slot's copy of a split switch (nothing when that slot has none).</summary>
    private static void Per(string label, PerCat<bool> p, Cat cat, string colour = null)
    {
        if (p?[cat] != null) Add(label, p[cat], colour: colour);
    }

    private static void PerNum(string label, PerCat<float> p, Cat cat, float min, float max, float step)
    {
        if (p?[cat] != null) Num(label, p[cat], min, max, step);
    }

    private static void Add(string label, ConfigEntryBase e, string note = null, Func<bool> visible = null, string colour = null)
    {
        if (e == null) return;
        All.Add(new MenuItem { Tab = _tab, Group = _group, Sub = _sub, SubSub = _subSub, Label = label, Entry = e, Note = note, Visible = visible, ColourEntry = Colour(colour) });
    }

    private static void Num(string label, ConfigEntry<float> e, float min, float max, float step, string note = null, Func<bool> visible = null, string colour = null)
    {
        if (e == null) return;
        All.Add(new MenuItem
        {
            Tab = _tab, Group = _group, Sub = _sub, SubSub = _subSub, Label = label, Entry = e, Min = min, Max = max, Step = step, Note = note, Visible = visible,
            ColourEntry = Colour(colour),
        });
    }

    private static void Custom(string label, Func<bool> get, Action<bool> set, string help = null)
    {
        All.Add(new MenuItem { Tab = _tab, Group = _group, Sub = _sub, SubSub = _subSub, Label = label, Get = get, Set = set, Help = help });
    }

    private static ConfigEntry<string> Colour(string key) => key == null ? null : Style.EntryNamed(key);

    /// <summary>"Ships' anti-air (SAM)" -> "ships_anti_air_sam" (text keys).</summary>
    internal static string Slug(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in (s ?? "").ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
        }
        return sb.ToString().Trim('_');
    }

    internal static string TabText(string tab) => Tx.Get("menu.tab." + Slug(tab), tab);

    /// <summary>Every text key the menu uses (tabs, sections, headings, rows, notes), for the template.</summary>
    internal static IEnumerable<TextKey> TextKeys()
    {
        Build();
        var seen = new HashSet<string>();
        foreach (string tab in OptionsMenu.Tabs)
            if (seen.Add("menu.tab." + Slug(tab))) yield return new TextKey("menu.tab." + Slug(tab), tab);
        foreach (MenuItem it in All)
        {
            if (seen.Add(it.GroupKey))
            {
                yield return new TextKey(it.GroupKey, it.Group, "a section in the " + it.Tab + " tab");
                if (Nav.TryGetValue(it.GroupKey, out var n)) yield return new TextKey(NavKey(it.GroupKey), n.nav, "its short name in the menu's side list");
            }
            if (it.Sub != null && seen.Add(it.SubKey)) yield return new TextKey(it.SubKey, it.Sub, "a heading inside sections");
            if (seen.Add(it.Key)) yield return new TextKey(it.Key, it.Label);
            if (it.Note != null && seen.Add("menu.note." + Slug(it.Note))) yield return new TextKey("menu.note." + Slug(it.Note), it.Note);
            if (it.HelpDefault != null && seen.Add(it.HelpKey)) yield return new TextKey(it.HelpKey, it.HelpDefault, "the help line while the mouse is on that row");
        }
    }

    /// <summary>"SemiActiveReceiveLink" -> "Semi active receive link".</summary>
    private static string Words(string key)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < key.Length; i++)
        {
            char ch = key[i];
            if (i > 0 && char.IsUpper(ch) && !char.IsUpper(key[i - 1])) sb.Append(' ').Append(char.ToLowerInvariant(ch));
            else sb.Append(ch);
        }
        return sb.ToString();
    }
}
