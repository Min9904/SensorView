using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

namespace SensorView;

/// <summary>One row of the options menu: a setting (ConfigEntry), a custom switch, or a piece the menu draws itself.</summary>
internal sealed class MenuItem
{
    internal enum Shape { Row, Heading, Info, Cells, Content }
    internal Shape Kind;
    internal string Tab, Group, Sub, Label, Note;
    internal int Side = -1;                      // its card's place: 0 left, 1 right, 2 full width (-1 = by height)
    internal ConfigEntryBase Entry;              // null for a custom switch
    internal float Min, Max, Step;               // number settings: slider range and step
    internal Func<bool> Get;                     // custom switch (not a cfg entry)
    internal Action<bool> Set;
    internal Action Press;                       // a button (extension API 10) ...
    internal string PressText, PressKey;         // ... what is on it, and the row's text key
    internal SensorViewLayers Layer;             // says "(layer off)" while the view in the world does not draw this layer
    internal Func<bool> Visible;                 // shown only while this is true
    internal Func<bool> Blocked;                 // hybrid view rules it out: shown under a black tint, not clickable
    internal string Help;                        // what it does (the help line; else the cfg description)
    internal float Scale = 1f;                   // a number shown x this (e.g. metres stored, feet shown); Min / Max / Step are in shown units
    internal string Suffix, ZeroText;            // after the number (" ft", "%"); shown in place of 0
    internal Units.Q Unit;                       // to-do 69: shown in nm / ft / kts (Scale, Min, Max, Step in those) - metric multiplies them by Units.Factor
    internal bool Colour;                        // the row IS a SensorViewColors.cfg hex colour
    internal ConfigEntry<string> ColourEntry;    // the colour this row draws in (preview square + hex box before the text)
    internal Func<string> SharedHex;             // the colour an empty ColourEntry follows
    internal Func<float> Shared;                 // the value a negative number follows
    internal string Says;                        // a note right under the row ...
    internal Func<bool> SaysWhen;                // ... while this is true
    internal MenuItem Parent;                    // behind this row's gear
    internal string Page;                        // ... on this page of it (tab buttons at its top)
    internal readonly List<MenuItem> Children = new List<MenuItem>();
    internal bool Indent;                        // belongs to the row above
    internal Func<string> LiveText;              // Info: a text that changes (its title in Label)
    internal ConfigEntry<bool> Follows;          // an add-on's row that can take Sensor View's value (API 15): two buttons, own / Sensor View
    internal Func<string> FollowedText;          // ... what Sensor View's value is now, as text
    internal string[] Picks;                     // a row of buttons that is no setting (API 15): their texts ...
    internal Func<int> Picked;                   // ... which one is lit (-1: none) ...
    internal Action<int> Pick;                   // ... and a click on one
    internal ConfigEntry<bool>[] Cells;          // a row of a switch table (null = no switch there)
    internal OptionsMenu.Part Part;              // Content: which piece

    /// <summary>Every setting the row changes.</summary>
    internal IEnumerable<ConfigEntryBase> Entries
    {
        get
        {
            if (Entry != null) yield return Entry;
            if (Follows != null) yield return Follows;
            if (ColourEntry != null && ColourEntry != Entry) yield return ColourEntry;
            if (Cells != null) foreach (var c in Cells) if (c != null) yield return c;
        }
    }

    internal MenuItem When(Func<bool> visible) { Visible = visible; return this; }
    internal MenuItem Tint(Func<bool> blocked) { Blocked = blocked; return this; }
    internal MenuItem In(SensorViewLayers layer) { Layer = layer; return this; }
    internal MenuItem Under(MenuItem parent, string page = null) { Parent = parent; Page = page; parent.Children.Add(this); return this; }
    internal MenuItem Times(float scale, Units.Q unit = Units.Q.None) { Scale = scale; Unit = unit; return this; }
    internal MenuItem Say(string text, Func<bool> when) { Says = text; SaysWhen = when; return this; }
    internal MenuItem Indented() { Indent = true; return this; }
    internal MenuItem Zero(string text) { ZeroText = text; return this; }

    /// <summary>The row's text key: menu.row.&lt;cfg section&gt;.&lt;cfg key&gt; (colours menu.row.colour....), or from tab and label.</summary>
    internal string Key => _key ??= "menu.row." + (Entry != null
        ? (Colour ? "colour." : "") + Entry.Definition.Section + "." + Entry.Definition.Key
        : PressKey != null ? PressKey.Substring("menu.row.".Length) : SettingsCatalog.Slug(Tab) + "." + SettingsCatalog.Slug(Label));
    private string _key;

    internal string GroupKey => "menu.group." + SettingsCatalog.Slug(Tab) + "." + SettingsCatalog.Slug(Group);
    internal string SubKey => Sub == null ? null : "menu.sub." + SettingsCatalog.Slug(Sub);

    /// <summary>What the menu shows (the text table's, else the English label).</summary>
    internal string LabelText => Units.Relabel(Tx.Get(Key, Label));
    internal string GroupText => Tx.Get(GroupKey, Group);
    internal string SubText => Sub == null ? null : Tx.Get(SubKey, Sub);
    internal string NoteText => Note == null ? null : Tx.Get("menu.note." + SettingsCatalog.Slug(Note), Note);

    /// <summary>The help line under the page while the mouse is on the row.</summary>
    internal string HelpKey => "menu.help." + Key.Substring("menu.row.".Length);
    internal string HelpDefault => string.IsNullOrEmpty(Help) ? Entry?.Description?.Description : Help;
    internal string HelpText => HelpDefault == null ? null : Tx.Get(HelpKey, HelpDefault);
}

/// <summary>
/// Every row of the options menu: the simple menu (user 2026-12-22), as saved in the menu editor (layout version 201; made from it by
/// tools/menu-port/catalog.py). Tabs, blocks (foldable, in the side list), cards, rows; a row's finer settings sit behind its gear.
/// Rows that stand for several older settings are the [Menu] entries of MenuSettings.cs. Built once; the menu draws, searches and
/// resets from this list only.
/// </summary>
internal static class SettingsCatalog
{
    internal static readonly List<MenuItem> All = new List<MenuItem>();
    /// <summary>Blocks folded until the user opens them (by GroupKey).</summary>
    internal static readonly HashSet<string> FoldedByDefault = new HashSet<string>();
    private static readonly Dictionary<string, List<MenuItem>> _sections = new Dictionary<string, List<MenuItem>>();
    private static bool _built;

    internal const string Tactical = "Tactical view", Weapons = "Weapons & gear", Appearance = "Appearance", General = "General", Mods = "Mods", Developer = "Developer cut";

    // where the next rows go
    private static string _tab, _group, _sub;
    private static int _side;

    private static void Tab(string t) { _tab = t; _group = _sub = null; _side = -1; }

    private static void Block(string g, bool folded = false)
    {
        _group = g;
        _sub = null;
        if (folded) FoldedByDefault.Add("menu.group." + Slug(_tab) + "." + Slug(g));
    }

    private static void Card(string s, int side) { _sub = s; _side = side; }

    private static Dictionary<string, ConfigEntryBase> _byName;

    internal static object ValueOf(string setting)
    {
        if (_byName == null)
        {
            Build();
            _byName = new Dictionary<string, ConfigEntryBase>();
            foreach (MenuItem it in All)
                if (it.Entry != null && !it.Colour) _byName[(Values.Owns(it.Entry) ? "values|" : "") + it.Entry.Definition.Section + "|" + it.Entry.Definition.Key] = it.Entry;
        }
        if (setting == null || !_byName.TryGetValue(setting, out ConfigEntryBase e)) return null;
        object v = e.BoxedValue;
        return v is Enum ? Convert.ToInt32(v) : v;
    }

    /// <summary>The first row of each block of a tab, in order (the side list).</summary>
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

    internal static void Build()
    {
        if (_built) return;
        _built = true;

        // (made by menu-build/catalog.py from the menu editor's layout: change the layout and run it again, or edit here and leave it)
        Func<bool> fullLabels = () => M.UnitLabels.Value == M.LabelMode.Full || M.WeaponLabels.Value == M.LabelMode.Full, anyLabels = () => M.UnitLabels.Value != M.LabelMode.Off || M.WeaponLabels.Value != M.LabelMode.Off;

        // ================================ World view ================================
        Tab(Tactical);
        Block("Layers");
        Card("World", 0);
        MenuItem grid = Row("Sea grid", "Draw a reference grid on the sea.", Plugin.ShowGrid).Tint(() => Plugin.HybridView.Value && !Plugin.HybridGrid.Value);
        Tone("Colour", "Its colour.", "Grid").Under(grid);
        Row("3D models", "Show models for all eligible units and weapons.", M.Models).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value);
        Row("Symbols", "Track symbols, drop lines, bearing fans, mines and sonobuoys.", M.Symbols);
        MenuItem trails = Row("Trails", "Show movement history for units and weapons.", M.Trails);
        Num("Unit history", "Game seconds of movement to keep for units.", Plugin.TrailSeconds, 30f, 1800f, 30f, " s").Under(trails);
        Num("Weapon history", "Game seconds of movement to keep for weapons.", Plugin.WeaponTrailSeconds, 5f, 600f, 5f, " s").Under(trails);
        Row("Shorten crowded trails", "Where many trails lie close together, as in a rocket salvo, they fade out sooner: the more, the sooner.", M.TrailsThin).Under(trails);
        Num("Shorten when more than", "Up to this many trails side by side keep their whole length; with more, they fade out sooner.", Values.TrailCrowd, 1f, 30f, 1f, " trails").When(() => M.TrailsThin.Value).Under(trails);
        Num("Keep after unit is gone", "How long a trail stays, fading out, after its unit or weapon is destroyed or has landed or hit. Real seconds.", Values.TrailStays, 0f, 60f, 1f, " s").Under(trails);
        Block("Contacts");
        Card("Visibility", 0);
        Row("Mode", "Choose how much information Sensor View can reveal.", Plugin.Visibility);
        Content(OptionsMenu.Part.ModeText, "What the mode shows");
        Custom("Hide unidentified units in 3D", "The game's own option (Options > Gameplay). Strict fair always turns it on.", () => Runner.HideOption, Runner.SetHideOption).When(() => !Plugin.Strict && !Plugin.AllUnits);
        Row("Undetected units and weapons", "Every unit and weapon in the mission at its true position, detected or not.", ViewRules.CustomAll).When(() => ViewRules.Custom);
        Row("Others' sensors and guidance", "Beams, seeker cones, guidance lines, routes and data of other sides' units and weapons, as for your own.", ViewRules.CustomSystems).When(() => ViewRules.Custom);
        Row("True positions", "Contacts are where they really are, not where your sensors place them. A lost one stays at its last known place.", ViewRules.CustomPlaces).When(() => ViewRules.Custom && !ViewRules.All);
        Row("Heights and depths", "Fixed: never known. As measured: once one of your sensors has measured it. True: always the real one.", ViewRules.CustomHeights).When(() => ViewRules.Custom && !ViewRules.All);
        Row("Undetected incoming weapons", "Weapons your side has not detected, when they go for your aircraft or the unit you follow, or belong to a salvo you have seen.", ViewRules.CustomUndetected).When(() => ViewRules.Custom && !ViewRules.All);
        Row("Weapon details", "Time to impact, decoyed, jammed, target lost, why a weapon missed and who shot it down.", ViewRules.CustomDetails).When(() => ViewRules.Custom);
        Row("Enemies as names only", "Enemies and unidentified contacts are only a symbol and a name at the map's position: no model, beams or trail.", ViewRules.CustomNames).When(() => ViewRules.Custom && !ViewRules.All);
        Row("Limit view to the horizon", "Hide objects beyond the combined horizon of the camera and the object.", Plugin.HorizonLimit).When(() => Plugin.AllUnits);
        Row("Show models hidden by the game", "Show models even when the game hides unidentified units in 3D. Only available with every unit shown (Cheat, or Custom) and Sensor View models.", Plugin.ForceModels).Tint(() => Plugin.HybridView.Value).When(() => Plugin.AllUnits && M.Models.Value);
        Row("Smooth contact movement", "Move contacts with a radar or visual fix every frame. Off moves them only when the game's map updates.", Plugin.SteadyContacts).When(() => !Plugin.AllUnits);
        Num("Lost contacts fade over", "How long a lost contact remains at its last known position, in game seconds.", Plugin.LostFadeSeconds, 0f, 600f, 10f, " s").When(() => !Plugin.AllUnits);
        Num("Airborne units of unknown height at", "How high another side's aircraft, helicopter or missile is drawn until one of your sensors has measured its height.", Values.UnknownAirHeight, 500f, 50000f, 500f, " ft").When(() => !Plugin.AllUnits);
        Card("Sides", 1);
        Row("Own", "Show units you command. Allies have the same colour.", Plugin.ShowOwnUnits, "Own");
        Row("Hostile", "Show contacts classified as hostile.", Plugin.ShowHostile, "Hostile");
        Row("Neutral", "Show neutral contacts.", Plugin.ShowNeutral, "Neutral");
        Row("Unknown", "Show contacts whose side has not been determined.", Plugin.ShowUnknown, "Unknown");
        Card("Units shown", 1);
        Row("Ships", "Show surface ships.", Plugin.ShowSurface);
        Row("Submarines", "Show submarines.", Plugin.ShowSub);
        Row("Aircraft and helicopters", "Show aircraft and helicopters.", Plugin.ShowAir);
        Row("Ground units", "Show land units and sites.", Plugin.ShowGround);
        Block("Track information");
        Card("Labels", 0);
        MenuItem labelStyle = Row("Label style", "Labels: short, in words. Symbols: symbols with units. Symbols only: no units.", M.LabelStyle).When(() => !M.ClassicLabels.Value).Say("Only Full labels have a style.", () => !fullLabels());
        Row("Label rows", "Fewer rows are wider. 4 rows suit both speeds.", M.LabelRows).When(() => !M.ClassicLabels.Value && fullLabels()).Under(labelStyle);
        Row("Speed shown", "Relative is to the selected unit or followed weapon; a minus means it is moving away.", M.LabelSpeed).When(() => !M.ClassicLabels.Value && fullLabels()).Under(labelStyle);
        Num("Text size", "Size of the text and symbols in labels. The map has its own.", Values.TextSize, 8f, 32f, 1f, " px").When(() => anyLabels());
        MenuItem unitLabels = Row("Unit labels", "Off: the symbol only. Names only: the name. Full: every value, in the label style.", M.UnitLabels);
        Row("Speed, altitude and status", "Include unit statistics and status flags in full labels.", M.UnitStatus).When(() => M.UnitLabels.Value == M.LabelMode.Full).Under(unitLabels);
        Tone("Activity alerts", "Active sonar, emissions and cavitation.", "Alert").When(() => M.UnitLabels.Value == M.LabelMode.Full && M.UnitStatus.Value).Under(unitLabels);
        Tone("Surfaced submarines", "Highlight a submarine at the surface.", "Surfaced").When(() => M.UnitLabels.Value == M.LabelMode.Full && M.UnitStatus.Value).Under(unitLabels);
        MenuItem weaponLabels = Row("Weapon labels", "Off: the symbol only. Names only: the name. Full: every value, in the label style.", M.WeaponLabels);
        Row("Speed, altitude and fuel", "Include available flight data in weapon labels.", M.FlightData).When(() => M.WeaponLabels.Value == M.LabelMode.Full).Under(weaponLabels);
        Row("Guidance and status", "Show guidance state, damage and failures.", M.WeaponStatus).When(() => M.WeaponLabels.Value == M.LabelMode.Full).Under(weaponLabels);
        Tone("Warnings", "Warning colour for lost targets, damage and failures.", "Warning").When(() => M.WeaponLabels.Value == M.LabelMode.Full && M.WeaponStatus.Value).Under(weaponLabels);
        Row("Crew reaction (OODA)", "Behind a contact's name, for the selected unit: a tick once its crew has worked the contact out and may engage, the seconds left until then, or wait while others come first. As on the game's map.", M.CrewReaction).When(() => anyLabels());
        Row("Group units", "Units of one formation, yours and your allies', whose symbols overlap share one label: Ticonderoga +3. Every unit keeps its symbol. The map has its own switch.", Plugin.GroupUnits).In(SensorViewLayers.Symbols);
        Row("Overlapping labels", "On: every contact keeps its label; crowded ones say less and may lie over each other. Off: where labels would overlap, only the more important one is drawn.", M.OverlappingLabels).When(() => !Plugin.GroupUnits.Value && anyLabels());
        MenuItem groupSalvos = Row("Group munitions", "Nearby missiles of the same type, side and course share one label (4x). Each keeps its symbol. The map has its own switch.", Plugin.GroupSalvos).When(() => M.WeaponLabels.Value != M.LabelMode.Off);
        Num("Group within", "Screen distance at which missiles join a salvo.", Plugin.SalvoRadiusPixels, 8f, 96f, 1f, " px").Under(groupSalvos);
        Row("Relative speed", "Show speed relative to the selected unit or followed weapon.", Plugin.ShowRadial).When(() => M.ClassicLabels.Value);
        Card("Symbols and movement", 1);
        MenuItem symbolSize = Row("Symbol size", "Fixed on screen: the same size at any distance. Scale with zoom: large close up, smaller further away.", M.SymbolSize).In(SensorViewLayers.Symbols);
        Num("Size on screen", "From the middle of the symbol to its edge. With Scale with zoom this is its size close up; it never gets larger.", Plugin.IconPixels, 4f, 30f, 1f, " px").Under(symbolSize);
        Num("Real size", "The symbol shrinks with distance like a thing of this size at sea (middle to edge). Larger: it stays big until further out. Smaller: it starts to shrink sooner.", Plugin.SymbolFeet, 100f, 5000f, 50f, " ft").When(() => Plugin.FixedSizes.Value).Under(symbolSize);
        Num("Smallest on screen", "Far away the symbol stops shrinking at this size, so it can still be read.", Plugin.FixedMinPixels, 2f, 20f, 1f, " px").When(() => Plugin.FixedSizes.Value).Under(symbolSize);
        Num("Outline opacity", "Opacity of track symbol outlines.", Plugin.SymbolLineOpacity, 0f, 100f, 5f, "%").Times(100f).Under(symbolSize);
        Row("Drop lines to sea level", "Connect airborne and submerged tracks to the sea surface to show height or depth.", M.DropLines).In(SensorViewLayers.Symbols);

        // ================================ Weapons & gear ================================
        Tab(Weapons);
        Block("Weapons");
        Card("Sensors and weapons", 0);
        MenuItem beams = Row("Radar, laser and jamming", "One switch for all radar, illuminator, CIWS and laser beams on every platform. Guidance lines and seeker cones have their own controls.", M.Beams);
        Row("Radar origin", "Use the centre of the radar dish when available, or the mounting point of the sensor.", M.RadarOrigin).Under(beams);
        Row("Place from the model's shape", "Find dishes, domes, radomes and seeker noses in the model. Switch off if a modded ship has beams in odd places.", Plugin.ShapeRules).Under(beams);
        Num("Dish aim tolerance", "Show the beam once the dish is within this angle of the target.", Plugin.DishAimTolerance, 1f, 45f, 1f, "°").Under(beams);
        Row("Soft glow", "Add a halo to supported outgoing beams. Radar returns and dashed guidance lines stay sharp.", Plugin.SoftBeams).Under(beams);
        Num("Glow width", "Glow width relative to the beam.", Plugin.BeamGlowWidth, 1.2f, 4f, 0.1f, "×").When(() => Plugin.SoftBeams.Value).Under(beams);
        Num("Glow strength", "Intensity of the soft edge.", Plugin.BeamGlowStrength, 0f, 100f, 5f, "%").Times(100f).When(() => Plugin.SoftBeams.Value).Under(beams);
        Num("Minimum laser width", "Keep distant lasers at least this wide on screen.", Plugin.LaserMinWidthPx, 0f, 10f, 0.5f, " px").Under(beams);
        Num("Laser radius", "Radius of laser designator beams.", Plugin.LaserRadiusM, 0.1f, 30f, 0.1f, " ft").Times(3.28084f, Units.Q.Height).Under(beams);
        Tone("Radar beams and seekers", "Shared by radar beams and radar seekers.", "Radar").Under(beams);
        Tone("Laser beams and returns", "Shared by laser designation and reception.", "Laser").Under(beams);
        Row("Jamming", "Show jammer sectors and zigzag lines to affected weapons. The colour also applies to home-on-jam tracking.", Plugin.ShowJamming, "Jamming").In(SensorViewLayers.Beams).Under(beams);
        MenuItem seekerCones = Row("Seeker cones", "Search shows where a seeker looks before lock. Tracking shows the path to its target. Use the gear to choose seeker types.", M.Cones);
        SeekerRow(0).Under(seekerCones, "Seeker types");
        SeekerRow(1).Under(seekerCones, "Seeker types");
        SeekerRow(2).Under(seekerCones, "Seeker types");
        SeekerRow(3).Under(seekerCones, "Seeker types");
        SeekerRow(4).Under(seekerCones, "Seeker types");
        SeekerRow(5).Under(seekerCones, "Seeker types");
        SeekerRow(6).Under(seekerCones, "Seeker types");
        SeekerRow(7).Under(seekerCones, "Seeker types");
        SeekerRow(8).Under(seekerCones, "Seeker types");
        Tone("Radar beams and seekers", "Shared by radar beams and radar seekers.", "Radar").Under(seekerCones, "Shared colours");
        Tone("Laser beams and returns", "Shared by laser designation and reception.", "Laser").Under(seekerCones, "Shared colours");
        Tone("Infrared and TV", "Infrared and TV seeker colour.", "InfraredSeeker").Under(seekerCones, "Shared colours");
        Tone("Sonar", "Acoustic seeker cones and the sonar layer.", "Sonar").Under(seekerCones, "Shared colours");
        Tone("Radar return", "Return from an illuminated target to a semi-active radar seeker.", "SemiActiveReceiveLink").Under(seekerCones, "Shared colours");
        SeekerLook(0, 0).Under(seekerCones, "Search colours");
        SeekerLook(2, 0).Under(seekerCones, "Search colours");
        SeekerLook(3, 0).Under(seekerCones, "Search colours");
        SeekerLook(4, 0).Under(seekerCones, "Search colours");
        SeekerLook(6, 0).Under(seekerCones, "Search colours");
        SeekerLook(7, 0).Under(seekerCones, "Search colours");
        SeekerLook(0, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(1, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(2, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(3, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(4, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(5, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(6, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(7, 1).Under(seekerCones, "Tracking colours");
        SeekerLook(8, 1).Under(seekerCones, "Tracking colours");
        Num("Cone opacity", "Default tracking opacity. Search starts at half this value. Individual adjustments take priority.", Plugin.ConeOpacity, 0f, 50f, 1f, "%").Times(100f).When(() => M.Cones.Value != M.ConeMode.Off).Under(seekerCones, "Shared colours");
        Num("Return opacity", "Default opacity for radar and laser returns. Individual adjustments take priority. Beam glow does not apply.", Plugin.ReceiveConeOpacity, 0f, 100f, 2f, "%").Times(100f).When(() => (Seekers.Shows(Seekers.Type.Semi, true) || Seekers.Shows(Seekers.Type.Laser, true))).Under(seekerCones, "Shared colours");
        MenuItem guidanceLines = Row("Guidance lines", "Show data links, command lines and wires for the selected or followed launcher, or all eligible launchers. Visibility rules still apply.", M.Links);
        Tone("Data link", "Dashed line from the guiding unit.", "Datalink").Under(guidanceLines);
        Tone("Radio command", "Colour for radio-command lines.", "RadioCommand").Under(guidanceLines);
        Tone("Missile group", "Links from the leader to other missiles.", "SwarmLink").Under(guidanceLines);
        Row("Weapon effects", "Gun rounds, tracers, motor flames, explosions, splashes, fires and end markers.", M.WeaponEffects);
        MenuItem countermeasures = Row("Decoys", "Show deployed countermeasures.", M.Decoys);
        Tone("Colour", "Its colour.", "Countermeasure").Under(countermeasures);
        Row("Every chaff puff", "Mark each puff the game laid inside the chaff cloud.", Plugin.ChaffPuffs).Under(countermeasures);
        Row("Decoy labels", "Show available names and remaining time on decoys.", M.DecoyLabels).When(() => M.Decoys.Value).Under(countermeasures);
        Row("Line to the decoy", "Connect a fooled weapon to the decoy it follows, where the mode allows.", Plugin.DecoyCaptureLines, "Spoofed").When(() => M.Decoys.Value).Under(countermeasures);
        Row("Underwater gear", "Towed arrays, variable-depth and dipping sonar, MAD, cables, cavitation, wakes and the sonar layer.", M.UnderwaterGear);
        Card("Beam and cone shape", 1);
        Row("Surface search", "How the search area of a missile at ships or land is drawn. Slice: flat sides from the seeker to a curved wall on the sea, at the end of its range; from high up it slants down. Full cone: the whole round cone of its seeker.", M.SurfaceSearch).When(() => (M.Cones.Value == M.ConeMode.Search || M.Cones.Value == M.ConeMode.Both));
        Row("Clip beams and cones at sea level", "Keep radar, laser and jamming shapes above water and sonar below.", Plugin.ClipAtSea);
        Row("Rounded beam and cone ends", "Cap beams and cones with a dome. Switch off for flat ends.", Plugin.RoundedConeEnds);
        Num("Overlap limit", "Where many beams and cones overlap, stop getting darker after this many layers. Zero removes the limit.", Plugin.FillLayerCap, 0f, 7f, 1f, "").Zero("No limit");
        Row("Soft glow on seeker cones", "A halo round seeker cones, like the beams'. Off: clean edges. Its width and strength are the beams'.", M.ConeGlow).When(() => Plugin.SoftBeams.Value);
        Block("Weapon effects");
        Card("Guns and missiles", 0);
        MenuItem gunRounds = Row("Gun rounds and CIWS tracers", "Show shells and close-in weapon fire, in the game's own colours.", M.GunRounds).In(SensorViewLayers.WeaponEffects);
        Row("CIWS tracers", "Use the game's tracer particles or draw thin dashes at simulated rounds.", M.Tracers).Under(gunRounds);
        Num("Tracer width", "Thickness of CIWS streaks.", Plugin.CiwsTracerScale, 0.5f, 6f, 0.1f, "×").When(() => Plugin.CiwsGameTracers.Value).Under(gunRounds);
        Num("Tracer brightness", "Brightness of CIWS streaks.", Plugin.CiwsTracerBrightness, 0.5f, 5f, 0.1f, "×").When(() => Plugin.CiwsGameTracers.Value).Under(gunRounds);
        Num("Smoke puffs stay", "Real seconds the puff stays where a round ends in the air or on land.", Values.SmokeStays, 0.5f, 20f, 0.5f, " s").Under(gunRounds);
        Put(new MenuItem { Label = "Smoke puffs", Help = "Colour of that puff.", Entry = Values.SmokeColour, Colour = true, ColourEntry = Values.SmokeColour }).Under(gunRounds);
        MenuItem gunAimCrosses = Row("Gun aim crosses", "Mark the predicted point of impact for slow-firing guns.", M.GunCross, "GunShell").In(SensorViewLayers.WeaponEffects);
        Num("Hide at or above", "Hide aim crosses on guns firing at this rate or faster.", Plugin.FastGunRpm, 10f, 600f, 10f, " rpm").Under(gunAimCrosses);
        Tone("Guided shells", "Colour of the cross of a guided shell.", "GuidedShell").Under(gunAimCrosses);
        Row("Missile motor flames", "Show the game's exhaust flame during a motor burn.", Plugin.GameLookJets).In(SensorViewLayers.WeaponEffects).Tint(() => Plugin.HybridView.Value);
        Row("Vapour cone at Mach 1", "The game's own vapour cone round an aircraft at the speed of sound.", Plugin.ShowShockCones).Tint(() => Plugin.HybridView.Value);
        MenuItem endMarkers = Row("End markers", "Show an X and the available reason when a weapon ends.", M.EndMarkers).In(SensorViewLayers.WeaponEffects);
        Num("Stay for", "Real seconds before an end marker disappears.", Plugin.DeathMarkerSeconds, 2f, 60f, 1f, " s").Under(endMarkers);
        Card("Impacts and damage", 1);
        MenuItem explosions = Row("Explosions", "Show weapon explosions and hit flashes.", M.Explosions, "Explosion").In(SensorViewLayers.WeaponEffects).Tint(() => Plugin.HybridView.Value);
        Tone("Failed warheads", "Small explosion from a malfunctioning warhead.", "DudExplosion").Under(explosions);
        Num("Duration", "Duration of each explosion.", Plugin.ExplosionSeconds, 0.3f, 5f, 0.1f, " s").Under(explosions);
        Num("Opacity", "Explosion fill opacity.", Plugin.ExplosionOpacity, 0f, 50f, 1f, "%").Times(100f).Under(explosions);
        Row("Water splashes", "Show impacts on the sea surface.", M.Splashes, "ShellSplash").In(SensorViewLayers.WeaponEffects).Tint(() => Plugin.HybridView.Value);
        Row("Fires on board", "Show fires on damaged units.", Plugin.ShowFires).In(SensorViewLayers.WeaponEffects).Tint(() => Plugin.HybridView.Value);
        MenuItem destroyedUnits = Row("Destroyed units", "Keep wrecks until the game removes them or fade them after a delay.", M.Destroyed, "Destroyed");
        Num("Show for", "Time to keep a destroyed contact.", Plugin.DestroyedHideSeconds, 0f, 1800f, 30f, " s").When(() => M.Destroyed.Value == M.DeadMode.Fade).Under(destroyedUnits);
        Block("Buoys, mines and survivors");
        Card("Other contacts", 0);
        Row("Sonobuoys", "Off, their symbol only, or with labels. The selected one always has its label.", M.Sonobuoys, "Sonobuoy").In(SensorViewLayers.Symbols);
        Row("Sea mines", "Show known mines using a spiked symbol.", Plugin.ShowMines, "SeaMine").In(SensorViewLayers.Symbols);
        Row("Survivors", "Show life rafts, ejected pilots and parachutists.", Plugin.ShowSurvivors, "Survivors");
        Block("Underwater equipment");
        Card("Sensors and cables", 0);
        Row("Towed arrays", "Show deployed towed sonar arrays.", M.TowedArrays, "TowedArray").In(SensorViewLayers.Underwater);
        Row("Variable-depth sonar", "Show variable-depth sonar bodies.", M.Vds, "Vds").In(SensorViewLayers.Underwater);
        Row("Dipping sonar", "Show a lowered sonar beneath a helicopter.", M.DippingSonar, "DippingSonar").In(SensorViewLayers.Underwater);
        Row("Magnetic anomaly detectors", "Show MAD equipment.", M.Mad, "MadBird").In(SensorViewLayers.Underwater);
        Row("Tow cables", "Connect visible towed equipment to its platform.", M.TowCables, "TowedCable").In(SensorViewLayers.Underwater);
        Card("Underwater motion", 1);
        Row("Towed decoys", "Show towed acoustic decoys.", M.TowedDecoys, "TowedDecoy").In(SensorViewLayers.Underwater);
        MenuItem wakes = Row("Ship wakes", "Dots along the wake, in the ship's colour: always for your own and allied ships, for others where they sailed while your side tracked them.", M.Wakes).In(SensorViewLayers.Underwater);
        Num("Dot size", "Size of the wake dots, here and on the map. The game's own map has 2.9.", Values.WakeDot, 0.5f, 10f, 0.1f, " px").Under(wakes);
        Row("Cavitation", "Propeller bubbles of ships and submarines your side can hear, within 10 nm of the ship or submarine you select or follow.", M.Cavitation).In(SensorViewLayers.Underwater);
        Row("Sea bed columns", "Connect submerged contacts to the sea floor.", M.Seabed);

        // ================================ Appearance ================================
        Tab(Appearance);
        Block("3D view");
        Card("World", 0);
        Num("Draw distance", "Limit how far away contacts can be drawn. Zero removes the distance limit.", Plugin.DrawDistanceNm, 0f, 300f, 5f, " nm").Zero("Unlimited");
        Tone("Background", "Sky and background colour in Sensor View.", "Background").Tint(() => Plugin.HybridView.Value);
        Card("Model visibility", 1);
        Num("Draw models from", "Smaller contacts keep their map symbol.", M.ModelMinPixels, 1f, 50f, 1f, " px").Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value);
        Row("Hide symbol when model is visible", "Keep the model clear of the contact symbol.", M.HideSymbol).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value);
        Row("Weapons on launchers and pylons", "Draw carried weapons before launch.", Plugin.CarriedMunitions).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value);
        Block("Model style");
        Card("Lighting", 0);
        MenuItem modelStyle = Row("Style", "Holographic glows, Flat uses solid colours, Plastic uses game lighting, and CPU is matte with an outline; its gear has everything about the light.", M.ModelStyle).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value).Say("CPU shading can lower the frame rate.", () => M.ModelStyle.Value == M.StyleMode.CPU);
        Row("Surface detail", "Include the game's surface detail under plastic lighting.", Plugin.ShadeGameDetail).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.Plastic).Under(modelStyle);
        Num("Softness", "Width of the light to dark transition.", Plugin.ShadeSoftness, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Light from below", "A faint light onto the shaded side, so it keeps its shape.", Plugin.ShadeBounce, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Pale highlights", "How far lit surfaces run toward white.", Plugin.ShadeGlowWhite, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Sheen", "Strength of the highlight reflected from the model.", Plugin.ShadeSheen, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Sheen size", "Spread the highlight over more of the surface.", Plugin.ShadeSheenSize, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Rim light", "Highlight along the silhouette.", Plugin.ShadeRim, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Rim width", "Width of the highlight around the silhouette.", Plugin.ShadeRimWidth, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Saturation", "Adjust colour intensity.", Plugin.ShadeSaturation, 0f, 1.5f, 0.05f, "×").When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU).Under(modelStyle);
        Num("Opacity", "Opacity of CPU models. The other styles have their own. Below 100% they have no outline.", Plugin.ShadeOpacity, 5f, 100f, 5f, "%").Times(100f).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        Num("Opacity", "One opacity for all models. Plastic and CPU have their own.", M.ModelOpacity, 5f, 100f, 1f, "%").Times(100f).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && (M.ModelStyle.Value == M.StyleMode.Holographic || M.ModelStyle.Value == M.StyleMode.Flat));
        Num("Opacity", "Opacity of Plastic models.", M.PlasticOpacity, 5f, 100f, 1f, "%").Times(100f).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.Plastic);
        Row("Light stands still", "The light stays where it is in the world, like a sun. Off: it goes round with the camera.", Plugin.ShadeLightFixed).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        Num("Light angle", "Where the light comes from, clockwise from north.", Plugin.ShadeLightAngle, -180f, 180f, 5f, "°").When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        Num("Light height", "Height of the model light above the horizon.", Plugin.ShadeLightHeight, 0f, 90f, 5f, "°").When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        Num("Shadow brightness", "Brightness of unlit surfaces.", Plugin.ShadeDark, 0f, 90f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        MenuItem modelGlow = Num("Glow", "Colour brightness for all models.", M.ModelGlow, 0.1f, 4f, 0.05f, "×").Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && (M.ModelStyle.Value == M.StyleMode.Holographic || M.ModelStyle.Value == M.StyleMode.Flat));
        Row("Bloom", "Add a halo around bright surfaces.", Plugin.GlowBloom).Under(modelGlow);
        MenuItem edgeLines = Row("Draw edges", "Thin lines along the hard edges of the model.", M.EdgesPlain).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && (M.ModelStyle.Value == M.StyleMode.Holographic || M.ModelStyle.Value == M.StyleMode.Flat));
        Num("Edge opacity", "Outline strength.", Plugin.EdgeOpacity, 0f, 100f, 5f, "%").Times(100f).Under(edgeLines);
        Num("Edge glow", "Brightness of model outlines.", Plugin.EdgeGlow, 0.2f, 3f, 0.05f, "×").Under(edgeLines);
        Num("Draw edges from", "Minimum model size for drawing outlines.", Plugin.EdgeMinPixels, 0f, 400f, 5f, " px").Under(edgeLines);
        Num("Edge angle", "Minimum angle for drawing an edge.", Plugin.EdgeAngle, 5f, 90f, 1f, "°").Under(edgeLines);
        MenuItem edgesShaded = Row("Draw edges", "Thin lines along the hard edges of the model.", M.EdgesShaded).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && (M.ModelStyle.Value == M.StyleMode.Plastic || M.ModelStyle.Value == M.StyleMode.CPU));
        Num("Edge opacity", "Outline strength.", Plugin.EdgeOpacity, 0f, 100f, 5f, "%").Times(100f).Under(edgesShaded);
        Num("Edge glow", "Brightness of model outlines.", Plugin.EdgeGlow, 0.2f, 3f, 0.05f, "×").Under(edgesShaded);
        Num("Draw edges from", "Minimum model size for drawing outlines.", Plugin.EdgeMinPixels, 0f, 400f, 5f, " px").Under(edgesShaded);
        Num("Edge angle", "Minimum angle for drawing an edge.", Plugin.EdgeAngle, 5f, 90f, 1f, "°").Under(edgesShaded);
        Card("Surface", 1);
        MenuItem shadeOutline = Row("Outline", "A thin bright line round the silhouette.", Plugin.ShadeOutline).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        Num("Thickness", "How thick that line is.", Plugin.ShadeOutlineWidth, 0.5f, 5f, 0.1f, " px").When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU && Plugin.ShadeOutline.Value).Under(shadeOutline);
        Num("Surface glow", "Strength of the glow on lit surfaces.", Plugin.ShadeGlow, 0f, 100f, 5f, "%").Times(100f).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        Num("Contrast", "Adjust light and shade separation.", Plugin.ShadeContrast, 0.5f, 1.6f, 0.05f, "×").When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.CPU);
        Row("Front surface only", "Keep internal faces from building up through a transparent hull.", M.FrontOnly).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value);
        Row("Solid aircraft", "Keep aircraft opaque apart from glass.", Plugin.AircraftSolid).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && (M.ModelStyle.Value == M.StyleMode.Holographic || M.ModelStyle.Value == M.StyleMode.Flat));
        Row("Solid aircraft", "Keep aircraft opaque apart from glass.", M.PlasticAircraftSolid).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.Plastic);
        Row("Solid weapons", "Draw weapons without transparency.", Plugin.MunitionsOpaque).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value);
        Row("Hide railings and nets", "Skip small cutout parts that can obscure the model.", Plugin.ModelSkipCutouts).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value);
        Row("Detailed land sites", "Draw roads, runways, fences and buildings of land sites with the game's own textures.", Plugin.LandSiteDetail).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value);
        Row("Hide ground plates under land sites", "Leave out large flat decals at the base of land sites so the terrain shows.", Plugin.ModelSkipGroundPlates).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && !Plugin.LandSiteDetail.Value);
        Num("Smoothness", "How smooth a surface looks under game lighting.", Plugin.ShadeGameSmoothness, 0f, 100f, 5f, "%").Times(100f).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.Plastic);
        Num("Metallic", "Metallic response to light.", Plugin.ShadeGameMetallic, 0f, 100f, 5f, "%").Times(100f).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.Plastic);
        Row("Shadows", "Use the game's model shadows.", Plugin.ShadeGameShadows).Tint(() => Plugin.HybridView.Value && !Plugin.HybridModels.Value).When(() => M.Models.Value && M.ModelStyle.Value == M.StyleMode.Plastic);
        Block("Land and sea");
        Card("Terrain", 0);
        Row("Terrain", "Topographic: colours by height. Shaded: gray relief. Classic: the first look. As in the game: the game's own ground, as far as the game has it loaded.", M.TerrainLook).Tint(() => Plugin.HybridView.Value && !Plugin.HybridTerrain.Value);
        MenuItem terrainTopoLook = Row("Topographic look", "The looks of the R.A.T.S. Topographic Map by Lukas Struckl (Ratte), with permission; Cold is Sensor View's own. The last nine are bright: symbols and labels stand out less. Own file: the look file changed last in BepInEx/config/SeaPowerTopo/themes.", M.TopoColours).Tint(() => Plugin.HybridView.Value && !Plugin.HybridTerrain.Value).When(() => M.TerrainLook.Value == M.TerrainMode.Topographic);
        Num("Colour strength", "How much of a plain gray the look covers.", M.TopoStrength, 0.1f, 1.2f, 0.05f, "%").Times(100f).Under(terrainTopoLook);
        Num("Chart safety depth", "The depth where shallow water ends on a chart.", M.TopoSafety, 20f, 1600f, 20f, " ft").When(() => M.TopoColours.Value == SensorViewTopoLook.EcdisDay).Under(terrainTopoLook);
        Put(new MenuItem { Label = "Look as a file", Help = "Writes the look above into a file you can change with a text editor, and turns on Own file. What you save there is taken over by itself.", PressText = "Save",
            Press = () => { if (SensorViewTopo.Save(M.TopoColours.Value)) M.TopoColours.Value = SensorViewTopoLook.OwnFile; } }).Under(terrainTopoLook);
        Row("Stepped height bands", "Separate terrain heights into distinct colour bands.", Plugin.TerrainBands).Tint(() => Plugin.HybridView.Value && !Plugin.HybridTerrain.Value).When(() => M.TerrainLook.Value == M.TerrainMode.Topographic);
        MenuItem terrainRelief = Num("Height exaggeration", "Strength of the terrain relief.", Plugin.TerrainRelief, 1f, 10f, 0.5f, "×").Tint(() => Plugin.HybridView.Value && !Plugin.HybridTerrain.Value).When(() => (M.TerrainLook.Value == M.TerrainMode.Shaded || M.TerrainLook.Value == M.TerrainMode.Topographic));
        Num("Relief shading", "Strength of the light and shade on slopes.", Plugin.TerrainHillshade, 0f, 130f, 10f, "%").Times(100f).Under(terrainRelief);
        Row("Cast shadows", "Show shadows cast by terrain.", Plugin.TerrainShadows).Under(terrainRelief);
        MenuItem terrainContours = Row("Contour lines", "Trace lines of equal terrain height.", Plugin.TerrainContours).Tint(() => Plugin.HybridView.Value && !Plugin.HybridTerrain.Value).When(() => M.TerrainLook.Value != M.TerrainMode.Off && M.TerrainLook.Value != M.TerrainMode.Game);
        Num("Contour spacing", "Height between contour lines.", Plugin.TerrainContourFeet, 50f, 2000f, 50f, " ft").Under(terrainContours);
        Card("Water", 1);
        Row("Sonar layer", "Show the thermocline while following a ship or submarine.", Plugin.ShowLayer).In(SensorViewLayers.Underwater).Tint(() => Plugin.HybridView.Value && !Plugin.HybridGrid.Value);
        Block("Every colour", folded: true);
        Card("Scene", 0);
        EveryColour("Scene");
        Card("Contacts", 0);
        EveryColour("Contacts");
        Card("Sensors and weapons", 1);
        EveryColour("Sensors and weapons");

        // ================================ General ================================
        Tab(General);
        Block("Controls");
        Card("Sensor View", 0);
        Custom("Sensor View on", "Switch the overlay on or off during the mission.", () => Runner.On, v => { if (v != Runner.On) Runner.Toggle(); });
        Row("Start missions in Sensor View", "Open the overlay automatically on the next mission.", Plugin.StartOn);
        Row("Hybrid view", "Keep the game's own 3D world and draw Sensor View over it.", Plugin.HybridView).Say("Beam glow is off in Hybrid view.", () => Plugin.HybridView.Value);
        Row("Add Sensor View models", "Draw the overlay models as well as the game's models.", Plugin.HybridModels).Indented();
        Row("Add Sensor View terrain", "Draw Sensor View terrain over the game.", Plugin.HybridTerrain).Indented();
        Row("Add Sensor View grid and layer", "Use the overlay grid and sonar layer settings in hybrid view.", Plugin.HybridGrid).Indented();
        Heading("Keybinds");
        Row("Toggle Sensor View", "Press a key to assign it. Shift plus this key opens the options menu.", Plugin.ToggleKey);
        Row("Next preset", "Press this key in a mission to load the next of the presets at the bottom of this menu.", Plugin.PresetKey);
        Row("Next label style", "Press this key in a mission to go from Labels to Symbols and Symbols only.", M.LabelStyleKey);
        Row("Toggle hybrid view", "Press this key in a mission to switch hybrid view on or off.", M.HybridKey);
        Card("Menu", 1);
        Row("Main button", "Keep the button visible, collapse it to an arrow or hide it.", M.MainButton);
        Num("Button opacity", "Opacity of the button background.", Plugin.PanelOpacity, 15f, 100f, 5f, "%").Times(100f).When(() => M.MainButton.Value != M.ButtonMode.Hidden);
        Num("Menu size", "Size of the in-game menu at your screen resolution.", Plugin.MenuScale, 50f, 200f, 5f, "%").Times(100f);
        Block("Measurements and sound");
        Card("Measurements", 0);
        Row("Units", "Auto follows the Metric Units mod when support is enabled and the mod is available. Game uses knots, feet and nautical miles.", Plugin.UnitsMode);
        Row("Metric speed", "Speed units for metric labels.", Plugin.MetricSpeed).When(() => Plugin.UnitsMode.Value == Units.Mode.Metric);
        Card("Sound", 1);
        Row("Keep minimum volume when zooming out", "The unit the camera follows never gets quieter than the volume below, however far you zoom out. Off: as in the game.", Plugin.KeepMinimumVolume);
        Num("Minimum volume", "How loud that unit stays, of its loudest.", Plugin.MinimumVolume, 5f, 100f, 5f, "%").When(() => Plugin.KeepMinimumVolume.Value);
        Block("Troubleshooting");
        Card("Problems", 0);
        Content(OptionsMenu.Part.Problems, "Missing mods and errors");
        Card("Everything", 1);
        Content(OptionsMenu.Part.ResetAll, "Reset everything");

        // ================================ Mods ================================
        Tab(Mods);
        ModsBlock();
        Block("Exceptions and mod files");
        WhoDrawsCard();
        Card("Exceptions", 1);
        Content(OptionsMenu.Part.Exceptions, "Exceptions in use");
        Card("Files", 0);
        Content(OptionsMenu.Part.Files, "Files read");

        // ================================ Developer cut ================================
        Tab(Developer);
        Block("Routes and rings");
        Card("Weapon routes", 0);
        Row("Routes and search patterns", "Show predicted routes and patterns for the selected or followed weapon, or every weapon.", M.Routes);
        Card("Rings", 1);
        MenuItem rangeRings = Row("Range rings", "Show distance rings around the selected unit.", Plugin.ShowRangeRings, "RangeRings");
        Row("Compass letters", "N, E, S and W round the outermost ring.", M.RingCompass).Under(rangeRings);
        MenuItem radarRings = Row("Radar rings", "Show effective radar ranges for the selected unit, your side or every unit.", M.RadarRings);
        Row("Search rings", "Show the surface radar horizon, the air radar horizon or both.", M.RingType).Under(radarRings);
        Num("Air target altitude", "Target altitude used to calculate air search range.", Plugin.AirRingAltitudeMeters, 0f, 65000f, 1f, " ft").Times(3.28084f, Units.Q.Height).When(() => M.RingType.Value != M.RingTypeMode.Surface).Under(radarRings);
        Row("Sonar pings", "Show active sonar pulses.", Plugin.ShowPings);
        Block("Extras");
        Card("Labels", 0);
        Row("Classic labels", "Full labels with one line for each statistic, in place of the label style, in the view and on the map.", M.ClassicLabels);
        Block("Debugging");
        Card("Diagnostics", 0);
        Row("Performance log", "Write frame times and drawing counts every ten seconds.", Plugin.PerfLog);
        Row("Drawing log", "List the beams, cones and fans drawn and the options controlling them.", Plugin.DrawLogOn);
        Row("Identify extension drawings", "Show each extension's name, colour and time.", Plugin.ExtensionDebug).When(() => Plugin.ShowExtensions.Value);
        MenuItem debugRecord = Row("Record frames", "Collect drawing data for automated tests. This can lower the frame rate.", Plugin.DebugRecord);
        Num("Save every", "Write a debug state file at this interval. Zero saves only on request.", Plugin.DebugDumpSeconds, 0f, 120f, 1f, " s").Zero("Manual").Under(debugRecord);
        Card("Debug status", 1);
        Content(OptionsMenu.Part.DebugStatus, "Debug status");
    }

    private static MenuItem Put(MenuItem it)
    {
        it.Tab = _tab; it.Group = _group; it.Sub = _sub; it.Side = _side;
        All.Add(it);
        return it;
    }

    private static MenuItem Row(string label, string help, ConfigEntryBase e, string colour = null) =>
        Put(new MenuItem { Label = label, Help = help, Entry = e, ColourEntry = Colour(colour) });

    private static MenuItem Num(string label, string help, ConfigEntry<float> e, float min, float max, float step, string suffix, string colour = null) =>
        Put(new MenuItem { Label = label, Help = help, Entry = e, Min = min, Max = max, Step = step, Suffix = suffix, ColourEntry = Colour(colour) });

    private static MenuItem Custom(string label, string help, Func<bool> get, Action<bool> set) => Put(new MenuItem { Label = label, Help = help, Get = get, Set = set });

    /// <summary>A colour of its own row.</summary>
    private static MenuItem Tone(string label, string help, string colour)
    {
        ConfigEntry<string> e = Colour(colour);
        return Put(new MenuItem { Label = label, Help = help, Entry = e, Colour = true, ColourEntry = e });
    }

    private static MenuItem Heading(string label) => Put(new MenuItem { Kind = MenuItem.Shape.Heading, Label = label });
    private static MenuItem Info(string text) => Put(new MenuItem { Kind = MenuItem.Shape.Info, Label = text });
    private static MenuItem Content(OptionsMenu.Part part, string label) => Put(new MenuItem { Kind = MenuItem.Shape.Content, Part = part, Label = label });

    /// <summary>The Mods block: drawn from the running extensions (OptionsMenu.ModsBlock); these rows are its fixed switches.</summary>
    private static void ModsBlock()
    {
        Block("All mods");
        Card(null, 2);
        Row("Show drawings from other mods", "The switch for everything other mods add: extensions and [Rule:] labels.", Plugin.ShowExtensions);
        // (after this block: one for each add-on, OptionsMenu.ExtensionBlocks)
        Block("Guided Shells");
        Card(null, 2);
        Row("Use Guided Shells", "Use the Guided Shells mod's radio-command shell information when installed. Laser-guided shells always show.", Plugin.CompatGuidedShells);
        Block("Metric Units");
        Card(null, 2);
        Row("Use Metric Units", "Follow the Metric Units mod while Units is on Auto. When off, Auto uses game units.", Plugin.CompatMetricUnits);
    }

    private static void WhoDrawsCard()
    {
        Card("Who draws it", 0);
        Content(OptionsMenu.Part.WhoDraws, "Features mods can take over");
    }

    /// <summary>A seeker type's two switches: before lock, after lock.</summary>
    private static MenuItem SeekerRow(int type) => Put(new MenuItem
    {
        Kind = MenuItem.Shape.Cells, Label = Seekers.Names[type], Cells = new[] { Seekers.On[type, 0], Seekers.On[type, 1] },
        Help = "Search: the field of view before lock. Tracking: the path to a locked target.",
    });

    /// <summary>A seeker type's own colour and opacity in one phase; it follows the shared ones until edited.</summary>
    private static MenuItem SeekerLook(int type, int phase)
    {
        var t = (Seekers.Type)type;
        return Put(new MenuItem
        {
            Label = Seekers.Names[type], Entry = Seekers.Opacity[type, phase], ColourEntry = Seekers.Colour[type, phase], Min = 0f, Max = 100f, Step = 0.5f, Suffix = "%", Scale = 100f,
            Help = "Colour and opacity of this cone. It follows the shared values until you edit it; the arrow brings them back.",
            SharedHex = () => Seekers.SharedColour(t)?.Value, Shared = () => Seekers.SharedOpacity(t, phase == 1),
        });
    }

    private static readonly Dictionary<string, string> _colourCards = new Dictionary<string, string> { ["Scene"] = "Scene", ["Contacts"] = "Contacts", ["Sensors"] = "Sensors and weapons" };

    private static void EveryColour(string card)
    {
        foreach (var (entry, section) in Style.Entries)
        {
            string key = entry.Definition.Key;
            if (!_colourCards.TryGetValue(section, out string c) || c != card || key == "Fire" || key == "CiwsRound") continue;   // (these two only colour stand-ins)
            Put(new MenuItem { Label = key == "GunShell" ? "Gun aim cross" : Words(key), Help = "The same colour as on its own row elsewhere in this menu.", Entry = entry, Colour = true, ColourEntry = entry });
        }
    }

    private static ConfigEntry<string> Colour(string key) => key == null ? null : Style.EntryNamed(key);

    /// <summary>"Weapons &amp; gear" -> "weapons_gear" (text keys).</summary>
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

    // (2026-12-24, 168): the tab is shown as "World view"; its key "Tactical view" stays for add-ons, texts and the saved tab
    internal static string TabText(string tab) => Tx.Get("menu.tab." + Slug(tab), tab == Tactical ? "World view" : tab);

    /// <summary>Every text key the menu uses (tabs, blocks, cards, rows, notes), for the template.</summary>
    internal static IEnumerable<TextKey> TextKeys()
    {
        Build();
        var seen = new HashSet<string>();
        foreach (string tab in OptionsMenu.Tabs)
            if (seen.Add("menu.tab." + Slug(tab))) yield return new TextKey("menu.tab." + Slug(tab), tab);
        foreach (MenuItem it in All)
        {
            if (seen.Add(it.GroupKey)) yield return new TextKey(it.GroupKey, it.Group, "a block in the " + it.Tab + " tab");
            if (it.Sub != null && seen.Add(it.SubKey)) yield return new TextKey(it.SubKey, it.Sub, "a card's title");
            if (it.Kind == MenuItem.Shape.Content) continue;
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
