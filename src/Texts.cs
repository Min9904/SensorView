namespace SensorView;

/// <summary>
/// Every built-in piece of text Sensor View shows, with its key (see <see cref="Tx"/>). The options menu's tabs, groups and rows get
/// keys of their own from SettingsCatalog. Label layouts (which values go where) are in Layout.cs.
/// </summary>
internal static partial class S
{
    // ---- label words (values of label fields; where they sit is the layout's) ----
    internal static readonly TextKey Lost = new TextKey("label.lost", "lost", "a track your side lost");
    internal static readonly TextKey Destroyed = new TextKey("label.destroyed", "DESTROYED");
    internal static readonly TextKey Surfaced = new TextKey("label.surfaced", "SURFACED");
    internal static readonly TextKey Visible = new TextKey("label.visible", "Visible", "a submarine with a mast up");
    internal static readonly TextKey ActiveSonar = new TextKey("label.active_sonar", "Active Sonar");
    internal static readonly TextKey Notching = new TextKey("label.notching", "Notching", "a missile seeker has the unit in its Doppler notch (ExtendedGuidance)");
    internal static readonly TextKey Cavitating = new TextKey("label.cavitating", "Cavitating");
    internal static readonly TextKey Spoofed = new TextKey("label.spoofed", "SPOOFED");
    internal static readonly TextKey NoLink = new TextKey("label.no_link", "NO LINK");
    internal static readonly TextKey NoLinkWhy = new TextKey("label.no_link_why", "NO LINK: {0}", "{0} = why (a guidance-lost reason)");
    internal static readonly TextKey Jammed = new TextKey("label.jammed", "JAMMED");
    internal static readonly TextKey Wrecked = new TextKey("label.wrecked", "WRECKED", "damaged by a CIWS, falling");
    internal static readonly TextKey TargetLost = new TextKey("label.target_lost", "target lost");
    internal static readonly TextKey SeekerOn = new TextKey("label.seeker_on", "seeker on");
    internal static readonly TextKey OnWire = new TextKey("label.on_wire", "On Wire");
    internal static readonly TextKey WireOut = new TextKey("label.wire_out", "WIRE OUT");
    internal static readonly TextKey LaunchFail = new TextKey("label.launch_fail", "LAUNCH FAIL");
    internal static readonly TextKey SeekerFail = new TextKey("label.seeker_fail", "SEEKER FAIL");
    internal static readonly TextKey FailedMark = new TextKey("label.failed_mark", "X {0}", "first line of a failed weapon's label; {0} = the line");
    internal static readonly TextKey Survivors = new TextKey("label.survivors", "survivors");
    internal static readonly TextKey DownedPilot = new TextKey("label.downed_pilot", "downed pilot");
    internal static readonly TextKey EjectedPilot = new TextKey("label.ejected_pilot", "ejected pilot");
    internal static readonly TextKey Paratrooper = new TextKey("label.paratrooper", "paratrooper");
    internal static readonly TextKey Sonobuoy = new TextKey("label.sonobuoy", "Sonobuoy", "a sonobuoy with no class name");
    internal static readonly TextKey Falling = new TextKey("label.falling", "Falling");
    internal static readonly TextKey Mine = new TextKey("label.mine", "MINE");
    internal static readonly TextKey TowedDecoy = new TextKey("label.towed_decoy", "TOWED DECOY");
    internal static readonly TextKey Chaff = new TextKey("label.chaff", "CHAFF");
    internal static readonly TextKey Decoy = new TextKey("label.decoy", "DECOY");
    internal static readonly TextKey Noisemaker = new TextKey("label.noisemaker", "NOISEMAKER");
    internal static readonly TextKey PoweredDecoy = new TextKey("label.powered_decoy", "POWERED DECOY");
    internal static readonly TextKey CmSecondsLeft = new TextKey("label.cm_seconds_left", "{0} s", "chaff life left; {0} = seconds");
    internal static readonly TextKey CmDepth = new TextKey("label.cm_depth", "{0} ft", "noisemaker depth; {0} = feet");
    internal static readonly TextKey NoteDecoyedIr = new TextKey("note.decoyed_ir", "decoyed (IR)");
    internal static readonly TextKey NoteDecoyedRadar = new TextKey("note.decoyed_radar", "decoyed (radar)");
    internal static readonly TextKey NoteDecoyedSonar = new TextKey("note.decoyed_sonar", "decoyed (sonar)");
    internal static readonly TextKey UnknownAir = new TextKey("label.unknown_air", "AIR ?", "an unidentified track with no track number");
    internal static readonly TextKey UnknownSub = new TextKey("label.unknown_sub", "SUB ?");
    internal static readonly TextKey UnknownSurface = new TextKey("label.unknown_surface", "SURFACE ?");
    internal static readonly TextKey LaunchTransient = new TextKey("label.launch_transient", "{0} launch transient", "{0} = weapon name");
    internal static readonly TextKey EtaHours = new TextKey("label.eta_h", "{0}h", "time to impact: hours part");
    internal static readonly TextKey EtaMinutes = new TextKey("label.eta_m", "{0}m");
    internal static readonly TextKey EtaSeconds = new TextKey("label.eta_s", "{0}s");
    internal static readonly TextKey EtaUnsure = new TextKey("label.eta_unsure", "-", "time to impact when it cannot be trusted");

    // ---- the label styles' own words (LabelStyle.cs; the letters DL RC IOG SARH ARH IR ARM TV HOJ ASH PSH WH TRK are the same in every language) ----
    internal static readonly TextKey StyleWire = new TextKey("label.style.wire", "Wire");
    internal static readonly TextKey StyleWireOut = new TextKey("label.style.wire_out", "Wire Out");
    internal static readonly TextKey StyleLinkLost = new TextKey("label.style.link_lost", "Link Lost");
    internal static readonly TextKey StyleWingman = new TextKey("label.style.wingman", "Follows Leader");
    internal static readonly TextKey StyleLaser = new TextKey("label.style.laser", "Laser");
    internal static readonly TextKey StyleSpoofed = new TextKey("label.style.spoofed", "Spoofed");
    internal static readonly TextKey ReactionWait = new TextKey("label.reaction.wait", "wait");
    internal static readonly TextKey StyleJammed = new TextKey("label.style.jammed", "Jammed");
    internal static readonly TextKey StyleDamage = new TextKey("label.style.damage", "Damage {0}%", "{0} = percent");

    // ---- how a missile is guided now ----
    internal static readonly TextKey GuideHomeOnEmitter = new TextKey("guide.home_on_emitter", "home on emitter");
    internal static readonly TextKey GuideHomeOnJam = new TextKey("guide.home_on_jam", "home on jam");
    internal static readonly TextKey GuideIlluminated = new TextKey("guide.illuminated", "illuminated");
    internal static readonly TextKey GuideActiveRadar = new TextKey("guide.active_radar", "active radar");
    internal static readonly TextKey GuideInfrared = new TextKey("guide.infrared", "infra-red");
    internal static readonly TextKey GuideAntiRadiation = new TextKey("guide.anti_radiation", "anti-radiation");
    internal static readonly TextKey GuideLaser = new TextKey("guide.laser", "laser");
    internal static readonly TextKey GuideTv = new TextKey("guide.tv", "TV");
    internal static readonly TextKey GuideWingman = new TextKey("guide.wingman", "wingman");
    internal static readonly TextKey GuideInertial = new TextKey("guide.inertial", "inertial");
    internal static readonly TextKey GuideOnWire = new TextKey("guide.on_wire", "on wire");
    internal static readonly TextKey GuideWireOut = new TextKey("guide.wire_out", "WIRE OUT");
    internal static readonly TextKey GuideDatalink = new TextKey("guide.datalink", "datalink");
    internal static readonly TextKey GuideRadarCommand = new TextKey("guide.radar_command", "radar command");

    // ---- flight stages ----
    internal static readonly TextKey PhaseDecoyRun = new TextKey("phase.decoy_run", "decoy run");
    internal static readonly TextKey PhaseReattackStraight = new TextKey("phase.reattack_straight", "re-attack (straight)");
    internal static readonly TextKey PhaseDrop = new TextKey("phase.drop", "drop");
    internal static readonly TextKey PhaseLaunch = new TextKey("phase.launch", "launch");
    internal static readonly TextKey PhaseWaterEntry = new TextKey("phase.water_entry", "water entry");
    internal static readonly TextKey PhaseSurfacing = new TextKey("phase.surfacing", "surfacing");
    internal static readonly TextKey PhaseTurning = new TextKey("phase.turning", "turning");
    internal static readonly TextKey PhaseCruise = new TextKey("phase.cruise", "cruise");
    internal static readonly TextKey PhaseLoft = new TextKey("phase.loft", "loft");
    internal static readonly TextKey PhaseSeaSkim = new TextKey("phase.sea_skim", "sea-skim");
    internal static readonly TextKey PhaseFinalAlt = new TextKey("phase.final_alt", "final alt");
    internal static readonly TextKey PhaseAligning = new TextKey("phase.aligning", "aligning seeker");
    internal static readonly TextKey PhasePopUp = new TextKey("phase.pop_up", "pop-up");
    internal static readonly TextKey PhaseSearching = new TextKey("phase.searching", "searching");
    internal static readonly TextKey PhaseHoming = new TextKey("phase.homing", "homing");
    internal static readonly TextKey PhaseTerminal = new TextKey("phase.terminal", "terminal");
    internal static readonly TextKey PhaseSelfDestruct = new TextKey("phase.self_destruct", "self-destruct");
    internal static readonly TextKey PhaseDebris = new TextKey("phase.debris", "debris");
    internal static readonly TextKey PhaseAirPhase = new TextKey("phase.air_phase", "air phase");
    internal static readonly TextKey PhaseFlight = new TextKey("phase.flight", "flight");
    internal static readonly TextKey PhaseSeparation = new TextKey("phase.separation", "separation");
    internal static readonly TextKey PhaseParachute = new TextKey("phase.parachute", "parachute");
    internal static readonly TextKey PhaseCruising = new TextKey("phase.cruising", "Cruising", "a torpedo running out to its aim point");
    internal static readonly TextKey PhaseEnable = new TextKey("phase.enable", "enable");
    internal static readonly TextKey PhaseSpiral = new TextKey("phase.spiral_search", "spiral search");
    internal static readonly TextKey PhaseSnake = new TextKey("phase.snake_search", "snake search");
    internal static readonly TextKey PhaseCircle = new TextKey("phase.circle_search", "circle search");
    internal static readonly TextKey PhaseLadder = new TextKey("phase.ladder_search", "ladder search");
    internal static readonly TextKey PhaseReattack = new TextKey("phase.reattack", "re-attack");
    internal static readonly TextKey PhaseWireGuided = new TextKey("phase.wire_guided", "wire guided");

    // ---- why guidance was lost (the game's own reasons) ----
    internal static readonly TextKey LinkNoRadar = new TextKey("linkloss.no_radar", "no guiding radar");
    internal static readonly TextKey LinkRadarOff = new TextKey("linkloss.radar_off", "radar off");
    internal static readonly TextKey LinkTargetInvalid = new TextKey("linkloss.target_invalid", "target no longer valid");
    internal static readonly TextKey LinkRadarDestroyed = new TextKey("linkloss.radar_destroyed", "radar destroyed");
    internal static readonly TextKey LinkOutsideArc = new TextKey("linkloss.outside_arc", "target outside radar arc");
    internal static readonly TextKey LinkNoChannel = new TextKey("linkloss.no_channel", "no guidance channel");
    internal static readonly TextKey LinkRadarLost = new TextKey("linkloss.radar_lost_target", "radar lost the target");
    internal static readonly TextKey LinkNoTarget = new TextKey("linkloss.no_target", "no target");
    internal static readonly TextKey LinkBelowHorizon = new TextKey("linkloss.below_horizon", "below radar horizon");
    internal static readonly TextKey LinkBeyondRange = new TextKey("linkloss.beyond_range", "beyond radar range");
    internal static readonly TextKey LinkCannotSee = new TextKey("linkloss.cannot_see", "radar cannot see target");
    internal static readonly TextKey LinkMasked = new TextKey("linkloss.masked", "target masked");
    internal static readonly TextKey LinkBeyondControl = new TextKey("linkloss.beyond_control", "beyond control range");

    // ---- end markers (the X where a weapon ended) ----
    internal static readonly TextKey EndWeapon = new TextKey("end.weapon", "weapon", "name of a weapon with no name");
    internal static readonly TextKey EndTarget = new TextKey("end.target", "target", "name of something not identified");
    internal static readonly TextKey EndGunfire = new TextKey("end.gunfire", "gunfire");
    internal static readonly TextKey EndGun = new TextKey("end.gun", "{0} gun", "{0} = shell name");
    internal static readonly TextKey EndCiws = new TextKey("end.ciws", "CIWS");
    internal static readonly TextKey EndNamedCiws = new TextKey("end.named_ciws", "{0} CIWS", "{0} = CIWS name");
    internal static readonly TextKey EndDud = new TextKey("end.dud", "dud (warhead failed)");
    internal static readonly TextKey EndHit = new TextKey("end.hit", "hit {0}", "{0} = what it hit");
    internal static readonly TextKey EndMore = new TextKey("end.more", "{0} +{1}", "{0} = the reason, {1} = how many more it hit / shot down");
    internal static readonly TextKey EndDestroyedWeapon = new TextKey("end.destroyed_weapon", "destroyed {0}", "an anti-torpedo weapon; {0} = the torpedo");
    internal static readonly TextKey EndShotDownWeapon = new TextKey("end.shot_down_weapon", "shot down {0}", "{0} = the weapon it shot down");
    internal static readonly TextKey EndDestroyed = new TextKey("end.destroyed", "destroyed", "a torpedo killed");
    internal static readonly TextKey EndDestroyedBy = new TextKey("end.destroyed_by", "destroyed by {0}");
    internal static readonly TextKey EndShotDown = new TextKey("end.shot_down", "shot down");
    internal static readonly TextKey EndShotDownBy = new TextKey("end.shot_down_by", "shot down by {0}");
    internal static readonly TextKey EndLaunchFailed = new TextKey("end.launch_failed", "launch failed");
    internal static readonly TextKey EndMissed = new TextKey("end.missed", "missed {0}");
    internal static readonly TextKey EndMissedJammed = new TextKey("end.missed_jammed", "missed {0} (jammed)");
    internal static readonly TextKey EndDecoyed = new TextKey("end.decoyed", "decoyed");
    internal static readonly TextKey EndJammed = new TextKey("end.jammed", "jammed");
    internal static readonly TextKey EndSeekerFailed = new TextKey("end.seeker_failed", "seeker failed");
    internal static readonly TextKey EndGuidanceLost = new TextKey("end.guidance_lost", "guidance lost");
    internal static readonly TextKey EndGuidanceLostWhy = new TextKey("end.guidance_lost_why", "guidance lost: {0}");
    internal static readonly TextKey EndCiwsWreck = new TextKey("end.ciws_wreck", "wrecked by CIWS");
    internal static readonly TextKey EndCiwsWreckAnd = new TextKey("end.ciws_wreck_and", "wrecked by CIWS, {0}", "{0} = what else happened");
    internal static readonly TextKey EndHitLand = new TextKey("end.hit_land", "hit land");
    internal static readonly TextKey EndBurstOn = new TextKey("end.burst_on", "burst on {0}, no kill");
    internal static readonly TextKey EndBurstNoHit = new TextKey("end.burst_no_hit", "burst, no hit");
    internal static readonly TextKey EndHitSea = new TextKey("end.hit_sea", "hit the sea");
    internal static readonly TextKey EndOfRun = new TextKey("end.end_of_run", "end of run");
    internal static readonly TextKey EndOutOfFuel = new TextKey("end.out_of_fuel", "out of fuel");
    internal static readonly TextKey EndMaxTime = new TextKey("end.max_time", "max flight time");
    internal static readonly TextKey EndSelfDestructed = new TextKey("end.self_destructed", "self-destructed");
    internal static readonly TextKey EndSelfDestructedOrder = new TextKey("end.self_destructed_order", "self-destructed by order");
    internal static readonly TextKey EndTooDeep = new TextKey("end.too_deep", "too deep");
    internal static readonly TextKey EndEnded = new TextKey("end.ended", "ended");
    internal static readonly TextKey EndWhyHow = new TextKey("end.why_how", "{0}, {1}", "{0} = what happened before, {1} = how it ended");
    internal static readonly TextKey EndTrackLost = new TextKey("end.track_lost", "track lost: {0}", "ExtendedGuidance's cause: notch, clutter, jamming ...");
    internal static readonly TextKey EndWhyCause = new TextKey("end.why_cause", "{0} ({1})", "{0} = what happened (missed ...), {1} = ExtendedGuidance's track loss cause");

    // ---- notes in the 3D view ----
    internal static readonly TextKey NoteSeabed = new TextKey("note.seabed", "{0}ft to seabed");
    internal static readonly TextKey NoteRadar = new TextKey("note.radar", "radar", "radar ring: a radar with no name");
    internal static readonly TextKey NoteSurf = new TextKey("note.surf", "SURF", "radar ring: surface search");
    internal static readonly TextKey NoteAir = new TextKey("note.air", "AIR", "radar ring: air search");
    internal static readonly TextKey NoteRadarRing = new TextKey("note.radar_ring", "{0} {1} {2:F0} nm", "{0} = radar, {1} = SURF / AIR, {2} = range");
    internal static readonly TextKey NoteRingNm = new TextKey("note.ring_nm", "{0} nm", "range rings; {0} = distance");
    internal static readonly TextKey NoteLayer = new TextKey("note.layer", "LAYER {0:F0} ft", "the sonar layer's depth");
    internal static readonly TextKey NoteTurn = new TextKey("note.turn", "turn");
    internal static readonly TextKey NoteRelease = new TextKey("note.release", "release", "ASROC torpedo release");
    internal static readonly TextKey NoteSplash = new TextKey("note.splash", "splash");
    internal static readonly TextKey NoteNamedSplash = new TextKey("note.named_splash", "{0} splash", "{0} = weapon name");
    internal static readonly TextKey NoteTowedDecoy = new TextKey("note.towed_decoy", "TOWED DECOY");
    internal static readonly TextKey NoteVds = new TextKey("note.vds", "VDS");
    internal static readonly TextKey NoteDippingSonar = new TextKey("note.dipping_sonar", "DIPPING SONAR");
    internal static readonly TextKey NoteMad = new TextKey("note.mad", "MAD");
    internal static readonly TextKey NoteTowedArray = new TextKey("note.towed_array", "TOWED ARRAY");
    internal static readonly TextKey NoteBelowLayer = new TextKey("note.below_layer", "  below layer");
    internal static readonly TextKey NoteAboveLayer = new TextKey("note.above_layer", "  above layer");
    internal static readonly TextKey NoteSnakeSearch = new TextKey("note.snake_search", "snake search");
    internal static readonly TextKey NoteCircleSearch = new TextKey("note.circle_search", "circle search");
    internal static readonly TextKey NoteScanWide = new TextKey("note.scan_wide", "scan area {0:F1} nm wide");
    internal static readonly TextKey NoteScanAcross = new TextKey("note.scan_across", "scan area {0:F1} nm across");
    internal static readonly TextKey NoteScanArea = new TextKey("note.scan_area", "scan area");
    internal static readonly TextKey NoteTorpedoSnake = new TextKey("note.torpedo_snake", "torpedo snake search");
    internal static readonly TextKey NoteTorpedoCircle = new TextKey("note.torpedo_circle", "torpedo circle search");
    internal static readonly TextKey NoteTorpedoReach = new TextKey("note.torpedo_reach", "torpedo seeker reach");
    internal static readonly TextKey NoteSeekerEnable = new TextKey("note.seeker_enable", "seeker enable {0:F1} nm");
    internal static readonly TextKey NoteDecoyRun = new TextKey("note.decoy_run", "decoy run, straight on");
    internal static readonly TextKey NoteReattackStraight = new TextKey("note.reattack_straight", "re-attack: straight on");
    internal static readonly TextKey NoteReattackCircle = new TextKey("note.reattack_circle", "re-attack circle");
    internal static readonly TextKey NoteSpiralCircle = new TextKey("note.spiral_circle", "spiral search circle");
    internal static readonly TextKey NoteSearchDepth = new TextKey("note.search_depth", "search depth {0:F0}-{1:F0}ft");
    internal static readonly TextKey NoteEndOfRun = new TextKey("note.end_of_run", "end of run");
    internal static readonly TextKey NoteImpact = new TextKey("note.impact", "impact {0:F0}s");
    internal static readonly TextKey NoteFuze = new TextKey("note.fuze", "fuze {0:F0}ft");
    internal static readonly TextKey NoteLaserRange = new TextKey("note.laser_range", "laser out of range {0:F1}/{1:F1} nm");
    internal static readonly TextKey NoteLaserOff = new TextKey("note.laser_off", "laser not on target");
    internal static readonly TextKey NoteFan = new TextKey("note.fan", "{0}  brg {1:000}", "bearing-only fan; {0} = track, {1} = bearing");

    // ---- the small button ----
    internal static readonly TextKey Button = new TextKey("button.main", "Sensor view: {0}   key {1}", "{0} = ON / OFF, {1} = the key");
    internal static readonly TextKey ButtonOn = new TextKey("button.on", "ON");
    internal static readonly TextKey ButtonOff = new TextKey("button.off", "OFF");
    internal static readonly TextKey ButtonHybrid = new TextKey("button.hybrid", "HYBRID");

    // ---- the options menu's own words (tabs, groups and rows have keys menu.tab.* / menu.group.* / menu.row.*) ----
    internal static readonly TextKey MenuTitle = new TextKey("menu.title", "SENSOR VIEW OPTIONS");
    internal static readonly TextKey MenuBack = new TextKey("menu.back", "Back");
    internal static readonly TextKey MenuResetTab = new TextKey("menu.reset_tab", "Reset {0} tab");
    internal static readonly TextKey MenuTabReset = new TextKey("menu.tab_reset", "{0} reset to default");
    internal static readonly TextKey MenuReset = new TextKey("menu.reset", "Reset");
    internal static readonly TextKey MenuAllOn = new TextKey("menu.all_on", "All on", "turns on every switch of a section");
    internal static readonly TextKey MenuAllOff = new TextKey("menu.all_off", "All off");
    internal static readonly TextKey MenuClickAgain = new TextKey("menu.click_again", "Click again: {0}");
    internal static readonly TextKey MenuSearch = new TextKey("menu.search", "Search all settings");
    internal static readonly TextKey MenuClear = new TextKey("menu.clear", "Clear");
    internal static readonly TextKey MenuNoMatch = new TextKey("menu.no_match", "Nothing matches.");
    internal static readonly TextKey MenuFound = new TextKey("menu.found", "{0} found:");
    internal static readonly TextKey MenuEverything = new TextKey("menu.everything", "Everything");
    internal static readonly TextKey MenuAllDefault = new TextKey("menu.all_default", "Every setting and colour on every tab back to its default.");
    internal static readonly TextKey MenuResetAll = new TextKey("menu.reset_all", "Reset everything");
    internal static readonly TextKey MenuAllReset = new TextKey("menu.all_reset", "Everything reset to default");
    internal static readonly TextKey MenuPressKey = new TextKey("menu.press_key", "Press a key (Esc cancel, Backspace none)");
    internal static readonly TextKey MenuNoKey = new TextKey("menu.no_key", "none");
    internal static readonly TextKey MenuNotColour = new TextKey("menu.not_colour", " not a colour");
    internal static readonly TextKey MenuPresets = new TextKey("menu.presets", "Presets");
    internal static readonly TextKey MenuLoad = new TextKey("menu.load", "Load");
    internal static readonly TextKey MenuDelete = new TextKey("menu.delete", "Delete");
    internal static readonly TextKey MenuNoPresets = new TextKey("menu.no_presets", "No presets yet.");
    internal static readonly TextKey MenuSaveAs = new TextKey("menu.save_as", "Save the current settings (not colours) as");
    internal static readonly TextKey MenuSave = new TextKey("menu.save", "Save");
    internal static readonly TextKey MenuOverwrite = new TextKey("menu.overwrite", "Overwrite");
    internal static readonly TextKey MenuPresetSaved = new TextKey("menu.preset_saved", "Preset saved: {0}");
    internal static readonly TextKey MenuPresetLoaded = new TextKey("menu.preset_loaded", "Preset loaded: {0} ({1} settings)");
    internal static readonly TextKey PresetCycled = new TextKey("preset.cycled", "Preset: {0}", "note under the main button after the preset key; {0} = preset name");
    internal static readonly TextKey PresetNone = new TextKey("preset.none", "No presets to cycle (save one in the options menu, General)", "note under the main button");
    internal static readonly TextKey MenuPresetDeleted = new TextKey("menu.preset_deleted", "Preset deleted: {0}");
    internal static readonly TextKey MenuColourPresets = new TextKey("menu.colour_presets", "Colour presets");
    internal static readonly TextKey MenuSaveColoursAs = new TextKey("menu.save_colours_as", "Save the current colours as");
    internal static readonly TextKey MenuColourPresetLoaded = new TextKey("menu.colour_preset_loaded", "Colours loaded: {0} ({1} changed)");
    internal static readonly TextKey MenuBuiltIn = new TextKey("menu.built_in", "(built in)");
    internal static readonly TextKey MenuColoursDefault = new TextKey("menu.colours_default", "Sensor View default colours");
    internal static readonly TextKey MenuCouldNot = new TextKey("menu.could_not", "Could not do it: {0}");
    internal static readonly TextKey MenuFiles = new TextKey("menu.files", "Files");
    internal static readonly TextKey MenuExceptionsIntro = new TextKey("menu.exceptions_intro",
        "Per-radar, per-weapon and per-unit switches, and [Rule:] labels, from {0} files. Edit a file, then read it again here (or start a mission).");
    internal static readonly TextKey MenuNoFile = new TextKey("menu.no_file", "No file read yet.");
    internal static readonly TextKey MenuReadAgain = new TextKey("menu.read_again", "Read the files again");
    internal static readonly TextKey MenuReadDone = new TextKey("menu.read_done", "Files read again: {0} exceptions, {1} text, {2} layout file(s)");
    internal static readonly TextKey MenuEntries = new TextKey("menu.entries", "Entries ({0})");
    internal static readonly TextKey MenuNone = new TextKey("menu.none", "None.");
    internal static readonly TextKey MenuSetByCode = new TextKey("menu.set_by_code", "   (set by a code mod)");
    internal static readonly TextKey MenuExtensions = new TextKey("menu.extensions", "Registered extensions ({0})");
    internal static readonly TextKey MenuNoExtensions = new TextKey("menu.no_extensions", "No mod has registered an extension (SensorViewApi.RegisterExtension).");
    internal static readonly TextKey MenuExtensionFailed = new TextKey("menu.extension_failed", "{0}  (switched off after an error)");
    internal static readonly TextKey MenuExtensionInfo = new TextKey("menu.extension_info", "{0} - {1} - {2} ms a frame",
        "{0} its id, {1} module / extension, {2} average time");
    internal static readonly TextKey MenuExtensionModule = new TextKey("menu.extension_module", "module");
    internal static readonly TextKey MenuExtensionV1 = new TextKey("menu.extension_v1", "extension (API 1)");
    internal static readonly TextKey MenuExtensionError = new TextKey("menu.extension_error", "Off until the game restarts: {0}", "{0} the error");
    internal static readonly TextKey MenuExtensionReplaces = new TextKey("menu.extension_replaces", "draws instead of Sensor View: {0}", "{0} the features");
    internal static readonly TextKey MenuExtensionAnswers = new TextKey("menu.extension_answers", "answers guidance questions (what is lit, guided, tracked)");
    internal static readonly TextKey MenuExtensionFilters = new TextKey("menu.extension_filters", "changes how beams, cones and links look (cosmetic)");
    internal static readonly TextKey MenuHandledBy = new TextKey("menu.handled_by", "handled by {0}", "a setting of a feature a mod draws now; {0} the mod");
    internal static readonly TextKey MenuFeatures = new TextKey("menu.features", "Features drawn by mods");
    internal static readonly TextKey MenuFeaturesIntro = new TextKey("menu.features_intro",
        "These mods draw a Sensor View feature their own way. Pick who draws each one: Sensor View's own, or one of the mods (Sensor View's settings for it are greyed out while a mod draws it).");
    internal static readonly TextKey MenuFeatureOurs = new TextKey("menu.feature_ours", "Sensor View");
    internal static readonly TextKey MenuLabelOrder = new TextKey("menu.label_order", "Labels are changed in this order, after Sensor View's own layout: {0}", "{0} the extensions");
    internal static readonly TextKey MenuExtensionTabs = new TextKey("menu.extension_tabs", "Its settings are in: {0}", "{0} the tabs");
    internal static readonly TextKey MenuOffered = new TextKey("menu.offered", "Presets offered by mods");
    internal static readonly TextKey MenuOfferedRow = new TextKey("menu.offered_row", "{0}  (from {1})", "{0} the preset, {1} the mod");
    internal static readonly TextKey MenuSaveOffered = new TextKey("menu.save_offered", "Save to my presets");
    internal static readonly TextKey MenuOfferedSaved = new TextKey("menu.offered_saved", "Saved as preset '{0}' - load it in the General tab", "{0} the preset");
    internal static readonly TextKey MenuExtensionApi = new TextKey("menu.extension_api", "Not loaded: needs Sensor View API {0}, this one has {1}");
    internal static readonly TextKey MenuModFiles = new TextKey("menu.mod_files", "Mods with their own {0} ({1})");
    internal static readonly TextKey MenuNoModFiles = new TextKey("menu.no_mod_files", "None.");
    internal static readonly TextKey MenuTextLayout = new TextKey("menu.text_layout", "Text and label layouts");
    internal static readonly TextKey MenuTextIntro = new TextKey("menu.text_intro",
        "Every word and every label's layout can be changed by a {0} / {1} file here or in any mod. The templates list them all.");
    internal static readonly TextKey MenuWriteTemplates = new TextKey("menu.write_templates", "Write the templates");
    internal static readonly TextKey MenuTemplatesWritten = new TextKey("menu.templates_written", "Written: {0} and {1}");
    internal static readonly TextKey MenuModeCheat = new TextKey("menu.mode.cheat", "See units and weapons at their true positions, including undetected contacts.");
    internal static readonly TextKey MenuModeFair = new TextKey("menu.mode.fair", "Use your side's map tracks. Incoming weapons can appear before your sensors detect them.");
    internal static readonly TextKey MenuModeStrict = new TextKey("menu.mode.strict", "Use the game's map and 3D visibility. Unidentified units stay hidden in 3D.");
    internal static readonly TextKey MenuLayerOff = new TextKey("menu.layer_off", "layer off", "after a setting whose layer (Tactical view, Layers) is off");
    internal static readonly TextKey MenuNotInHybrid = new TextKey("menu.not_in_hybrid", "Not used in Hybrid view. Turn Hybrid view off to change it.");
    internal static readonly TextKey MenuSearchCone = new TextKey("menu.seeker.search", "Search", "column over the seeker types' switches");
    internal static readonly TextKey MenuTrackingCone = new TextKey("menu.seeker.tracking", "Tracking");
    internal static readonly TextKey MenuUse = new TextKey("menu.use", "Use {0}", "an extension's switch; {0} its name");
    internal static readonly TextKey MenuHide = new TextKey("menu.hide", "Hide");
    internal static readonly TextKey MenuShowCount = new TextKey("menu.show_count", "Show {0}", "{0} = how many problems");
    internal static readonly TextKey MenuChanged = new TextKey("menu.changed", "{0} changed", "next to a section's name: how many of its settings are not the default");
    internal static readonly TextKey MenuHelpHint = new TextKey("menu.help_hint", "Point at a setting to see what it does. Shift + {0} opens and closes this menu.", "{0} = the key");
    internal static readonly TextKey MenuPressKeyShort = new TextKey("menu.press_key_short", "Press a key", "on the key button while it waits");
    internal static readonly TextKey MenuClickAgainShort = new TextKey("menu.click_again_short", "Click again to reset");
    internal static readonly TextKey MenuFromMods = new TextKey("menu.from_mods", "Files from mods");
    internal static readonly TextKey PreviewBack = new TextKey("preview.back", "Back to the settings");
    internal static readonly TextKey PreviewHint = new TextKey("preview.hint", "Drag to turn, scroll to zoom. Heights shown x{0}; the faint uncut cone round the strip only (it goes on far higher).", "{0} = the height exaggeration");
    internal static readonly TextKey PreviewHintTrue = new TextKey("preview.hint_true", "Drag to turn, scroll to zoom. True size (heights are stretched only while the strip is shown).");
    internal static readonly TextKey PreviewHintPlain = new TextKey("preview.hint_plain", "Drag to turn, scroll to zoom. True size.");
    internal static readonly TextKey PreviewCeilingMark = new TextKey("preview.ceiling_mark", "ceiling {0} deg: {1} ft above the seeker", "{0} = angle, {1} = height at the seeker range");
    internal static readonly TextKey FanTitle = new TextKey("preview.fan.title", "Surface search fan ceiling");
    internal static readonly TextKey FanText = new TextKey("preview.fan.text",
        "A missile shot at a ship or a land target only searches along the surface, so its search cone is drawn as a fan: cut flat under a " +
        "ceiling that rises from the seeker at this angle (never more than the cone's own half angle), and at the sea while \"Cut beams " +
        "and cones at the sea surface\" is on. Orange: the ceiling's start at the seeker and its height at the seeker range. Air shots and " +
        "anti-air missiles keep the whole cone; sea-skimmers get their strip instead while that setting is on.");
    internal static readonly TextKey PreviewSetting = new TextKey("preview.setting", "The setting (changes it in the game too)");
    internal static readonly TextKey PreviewOnly = new TextKey("preview.only", "This preview only");
    internal static readonly TextKey PreviewAltitude = new TextKey("preview.altitude", "Missile altitude (ft)");
    internal static readonly TextKey PreviewRange = new TextKey("preview.range", "Seeker range (nm)");
    internal static readonly TextKey PreviewFov = new TextKey("preview.fov", "Seeker field of view, half (deg)");
    internal static readonly TextKey PreviewFiredAt = new TextKey("preview.fired_at", "Fired at");
    internal static readonly TextKey PreviewFiredAtTarget = new TextKey("preview.fired_at.target", "A target ({0} deg)");
    internal static readonly TextKey PreviewFiredAtPosition = new TextKey("preview.fired_at.position", "A position ({0} deg)");
    internal static readonly TextKey PreviewHeights = new TextKey("preview.heights", "Heights x");
    internal static readonly TextKey PreviewGhost = new TextKey("preview.ghost", "Show the uncut cone, faint");
    internal static readonly TextKey PreviewReset = new TextKey("preview.reset", "Reset the view");
    internal static readonly TextKey PreviewMissile = new TextKey("preview.missile", "Missile");
    internal static readonly TextKey PreviewAuto = new TextKey("preview.auto", "Auto", "height factor chosen to fit the strip");
    internal static readonly TextKey PreviewSeaMark = new TextKey("preview.sea_mark", "lower edge reaches the sea ({0} %)");
    internal static readonly TextKey PreviewEndMark = new TextKey("preview.end_mark", "end height {0} ft");
    internal static readonly TextKey PreviewTomahawk = new TextKey("preview.tomahawk", "Tomahawk");
    internal static readonly TextKey PreviewHarpoon = new TextKey("preview.harpoon", "Harpoon");
    internal static readonly TextKey PreviewSandbox = new TextKey("preview.sandbox", "SS-N-12 (sandbox)");
    internal static readonly TextKey PreviewFromGame = new TextKey("preview.from_game", "(starts from the game's own values for this missile - change them freely; the SS-N-12 at its group leader's 2000 ft)");
    internal static readonly TextKey PreviewTorpedo = new TextKey("preview.torpedo", "Torpedo");
    internal static readonly TextKey PreviewTorpedoDepth = new TextKey("preview.torpedo.depth", "Torpedo depth (ft)");
    internal static readonly TextKey PreviewTorpedoRun = new TextKey("preview.torpedo.run", "Run to the enable point (nm)");
    internal static readonly TextKey PreviewPattern = new TextKey("preview.torpedo.pattern", "Search pattern");
    internal static readonly TextKey PreviewPatternNone = new TextKey("preview.torpedo.none", "None");
    internal static readonly TextKey PreviewPatternSnake = new TextKey("preview.torpedo.snake", "Snake");
    internal static readonly TextKey PreviewPatternCircle = new TextKey("preview.torpedo.circle", "Circle");
    internal static readonly TextKey PreviewPatternSpiral = new TextKey("preview.torpedo.spiral", "Spiral");
    internal static readonly TextKey PreviewPatternLadder = new TextKey("preview.torpedo.ladder", "Ladder");
    internal static readonly TextKey PreviewFromGameTorpedo = new TextKey("preview.from_game_torpedo", "(starts from the game's own values for this torpedo - change them freely)");
    internal static readonly TextKey PreviewMk48 = new TextKey("preview.mk48", "Mk 48");
    internal static readonly TextKey PreviewSet65 = new TextKey("preview.set65", "SET-65");
    internal static readonly TextKey PreviewUset80 = new TextKey("preview.uset80", "USET-80");
    internal static readonly TextKey TorpedoEnableMark = new TextKey("preview.torpedo.enable_mark", "enable point  {0:F1} nm", "{0} = the run to it");
    internal static readonly TextKey TorpedoDepthMark = new TextKey("preview.torpedo.depth_mark", "depth {0:F0} ft", "{0} = the torpedo's depth");
    internal static readonly TextKey TorpedoSearchMark = new TextKey("preview.torpedo.search_mark", "{0}  {1:F0} kts", "{0} = the pattern, {1} = its search speed");
    internal static readonly TextKey TorpedoTitle = new TextKey("preview.torpedo.title", "Submarine torpedo route");
    internal static readonly TextKey TorpedoText = new TextKey("preview.torpedo.text",
        "A submarine torpedo runs out at its depth to the enable point, where its seeker switches on and it starts the search " +
        "pattern its data gives: a snake lane, a circle search, or none. The preview starts from the chosen torpedo's own depth, " +
        "range and pattern and lets you change the run, the depth and the pattern. The route, the enable mark and the scan area " +
        "are drawn as the view draws a live torpedo's plan.");
    internal static readonly TextKey SkimTitle = new TextKey("preview.skim.title", "Sea-skimmer search cone");
    internal static readonly TextKey SkimText = new TextKey("preview.skim.text",
        "A sea-skimmer's radar looks along the sea, so most of its cone is empty sky. With the cut on, the cone is kept only where it can " +
        "see the water: under a line from the seeker to the end height at its range, above a line from the seeker down to the sea at " +
        "the sea %, and above the sea; the cut faces are filled. Orange marks: where the lower edge meets the sea, and the end height. " +
        "Off: the whole cone - cut at the sea surface only while \"Cut beams and cones at the sea surface\" is on (switch both off for the whole cone).");
}
