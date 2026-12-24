using System;
using System.Collections.Generic;
using System.IO;
using SeaPower;

namespace SensorView;

/// <summary>
/// Exceptions: per-thing switches that change how Sensor View treats one radar, weapon or unit, so we - or any other mod - can tap in
/// without a code change. Read at every mission start from a file named SensorViewExceptions.ini in Sensor View's own folder and in
/// every active mod folder of the game's load order (FileManager.Directories, ticked ones only), plus anything a code mod sets through
/// <see cref="SensorViewApi"/>. Precedence: code > mods (the first one listed in the load order wins, as the game does) > our own file.
///
/// File format (one section per thing, "Kind:Name"; the name as the game's data has it; case does not matter):
///   [Radar:Top_Dome]          ; Radar = the sensors.ini section name (the unit's SystemName)
///   TrackViaMissile = true    ; key = value; ';', '#' or '//' at the line start or after a space start a comment; "quotes" keep all
/// Kinds: Radar, Weapon (ammunition file name), Unit (unit ini name). Keys in use are listed in our own SensorViewExceptions.ini.
/// </summary>
internal static class Exceptions
{
    internal const string FileName = "SensorViewExceptions.ini";

    // (kind:name lower case) -> key (lower case) -> value; files and code kept apart so a reload keeps what code mods set
    private static readonly Dictionary<string, Dictionary<string, string>> _fromFiles = new Dictionary<string, Dictionary<string, string>>();
    private static readonly Dictionary<string, Dictionary<string, string>> _fromCode = new Dictionary<string, Dictionary<string, string>>();
    private static bool _loaded;

    /// <summary>The files read at the last load (ours first), for the options menu's Exceptions tab.</summary>
    internal static readonly List<string> Files = new List<string>();

    /// <summary>Every section as "Kind:name" with its keys, from files and from code mods (options menu, read only).</summary>
    internal static List<(string section, IReadOnlyDictionary<string, string> keys, bool fromCode)> Everything()
    {
        if (!_loaded) Load();
        var list = new List<(string, IReadOnlyDictionary<string, string>, bool)>();
        foreach (var kv in _fromFiles) list.Add((kv.Key, kv.Value, false));
        foreach (var kv in _fromCode) if (kv.Value.Count > 0) list.Add((kv.Key, kv.Value, true));
        list.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
        return list;
    }

    /// <summary>Bumped on every change, so callers can keep a cache.</summary>
    internal static int Version { get; private set; }

    private static string Key(string kind, string name) => (kind ?? "").Trim().ToLowerInvariant() + ":" + (name ?? "").Trim().ToLowerInvariant();

    internal static string Get(string kind, string name, string key)
    {
        if (!_loaded) Load();
        string k = Key(kind, name), field = (key ?? "").Trim().ToLowerInvariant();
        if (_fromCode.TryGetValue(k, out var c) && c.TryGetValue(field, out string v)) return v;
        if (_fromFiles.TryGetValue(k, out var f) && f.TryGetValue(field, out v)) return v;
        return null;
    }

    /// <summary>Every section of a kind ("Rule" ...), name lower case, code settings over file settings.</summary>
    internal static List<(string name, IReadOnlyDictionary<string, string> keys)> Sections(string kind)
    {
        if (!_loaded) Load();
        string prefix = (kind ?? "").Trim().ToLowerInvariant() + ":";
        var merged = new Dictionary<string, Dictionary<string, string>>();
        foreach (var src in new[] { _fromFiles, _fromCode })
            foreach (var kv in src)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (!merged.TryGetValue(kv.Key, out var d)) merged[kv.Key] = d = new Dictionary<string, string>();
                foreach (var e in kv.Value) d[e.Key] = e.Value;
            }
        var list = new List<(string, IReadOnlyDictionary<string, string>)>();
        foreach (var kv in merged) list.Add((kv.Key.Substring(prefix.Length), kv.Value));
        return list;
    }

    internal static bool Flag(string kind, string name, string key)
    {
        string v = Get(kind, name, key);
        return v != null && (v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    internal static void Set(string kind, string name, string key, string value)
    {
        string k = Key(kind, name);
        if (!_fromCode.TryGetValue(k, out var d)) _fromCode[k] = d = new Dictionary<string, string>();
        string field = (key ?? "").Trim().ToLowerInvariant();
        if (value == null) d.Remove(field);
        else d[field] = value.Trim();
        Version++;
    }

    /// <summary>(Re-)reads every SensorViewExceptions.ini: ours first, then the mods in reverse load order, so the first listed is applied last and wins.</summary>
    internal static void Load()
    {
        _loaded = true;
        _fromFiles.Clear();
        var files = ModFiles(FileName);
        Files.Clear();
        Files.AddRange(files);
        int entries = 0;
        foreach (string f in files)
        {
            try { entries += ReadFile(f); }
            catch (Exception e) { Plugin.Log.LogWarning($"Could not read {f}: {e.Message}"); }
        }
        Version++;
        Plugin.Log.LogInfo($"Exceptions: {entries} setting(s) from {files.Count} file(s)" + (files.Count > 0 ? ": " + string.Join(", ", files) : ""));
    }

    /// <summary>
    /// Every copy of a file Sensor View reads from mods: ours first, then each ticked mod's in reverse load order (so applying them
    /// in this order lets the first-listed mod win, as the game does). Used for exceptions, text and layouts.
    /// </summary>
    internal static List<string> ModFiles(string fileName)
    {
        var files = new List<string>();
        string own = Path.Combine(Plugin.ModDirectory, fileName);
        try
        {
            var mods = new List<string>();
            if (Singleton<FileManager>.InstanceExists())
                foreach (SearchDirectory d in Singleton<FileManager>.Instance.Directories)
                {
                    if (d == null || !d.IsChecked || d.DirectoryInfo == null) continue;
                    string f = Path.Combine(d.DirectoryInfo.FullName, fileName);
                    if (File.Exists(f) && !SamePath(f, own)) mods.Add(f);
                }
            mods.Reverse();
            if (File.Exists(own)) files.Add(own);
            files.AddRange(mods);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("mod-files-" + fileName, e);
            if (File.Exists(own) && files.Count == 0) files.Add(own);
        }
        return files;
    }

    private static bool SamePath(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static int ReadFile(string path)
    {
        int n = 0;
        Dictionary<string, string> section = null;
        foreach (string raw in File.ReadAllLines(path))
        {
            string line = StripComment(raw).Trim();
            if (line.Length == 0) continue;
            if (line[0] == '[' && line[line.Length - 1] == ']')
            {
                string head = line.Substring(1, line.Length - 2);
                int colon = head.IndexOf(':');
                if (colon <= 0) { section = null; continue; }
                string k = Key(head.Substring(0, colon), head.Substring(colon + 1));
                if (!_fromFiles.TryGetValue(k, out section)) _fromFiles[k] = section = new Dictionary<string, string>();
                continue;
            }
            int eq = line.IndexOf('=');
            if (section == null || eq <= 0) continue;
            section[line.Substring(0, eq).Trim().ToLowerInvariant()] = Tx.Unquote(line.Substring(eq + 1).Trim());
            n++;
        }
        return n;
    }

    /// <summary>
    /// The line without its comment: ';', '#' or '//' at the start of the line or after a space or tab (so "http://", "#1" and
    /// "a;b" stay); nothing inside "double quotes" counts (a value in quotes keeps every character - Tx.Unquote takes them off).
    /// Before 2026-11-04 any ';' '#' '//' cut the line, so a rule's Label could not contain them.
    /// </summary>
    private static string StripComment(string s)
    {
        bool quoted = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') { quoted = !quoted; continue; }
            if (quoted) continue;
            bool start = i == 0 || s[i - 1] == ' ' || s[i - 1] == '\t';
            if (!start) continue;
            if (c == ';' || c == '#' || (c == '/' && i + 1 < s.Length && s[i + 1] == '/')) return s.Substring(0, i);
        }
        return s;
    }
}

/// <summary>
/// For other mods' code: set or read a Sensor View exception (see SensorViewExceptions.ini for the kinds and keys). Code settings win
/// over every file and last until the game closes. Call it any time; with no reference to SensorView.dll, by reflection:
/// <c>Type.GetType("SensorView.SensorViewApi, SensorView")?.GetMethod("SetException")?.Invoke(null, new object[] { "Radar", "Top_Dome", "TrackViaMissile", "true" });</c>
/// </summary>
public static class SensorViewApi
{
    /// <summary>kind: Radar / Weapon / Unit; name: as in the game's data; value null removes the setting.</summary>
    public static void SetException(string kind, string name, string key, string value) => Exceptions.Set(kind, name, key, value);

    public static string GetException(string kind, string name, string key) => Exceptions.Get(kind, name, key);

    /// <summary>
    /// Adds new logic to the view: <paramref name="extension"/>'s Label and Draw are called every frame (see ISensorViewExtension).
    /// The id names it in the log; registering the same id again replaces it. Needs a reference to SensorView.dll.
    /// </summary>
    public static void RegisterExtension(string id, ISensorViewExtension extension) => Extensions.Register(id, extension);

    public static void UnregisterExtension(string id) => Extensions.Unregister(id);

    // ---- extension API v2 (2026-11-04): modules ----

    /// <summary>
    /// The extension API's version. 1 = ISensorViewExtension, labels, canvas, rules, text, layouts. 2 = SensorViewModule (Frame, DrawScreen,
    /// OnEvent, Settings), SensorViewInfo, SensorViewScreen. Only grows; nothing a version gave is taken away.
    /// </summary>
    public const int ApiVersion = 18;   // 18 (2026-12-24): SensorViewGround.Look.Softer. 17 (2026-12-24): a camera view's World, WorldUnits, WorldBrightness. 16 (2026-12-24): SensorViewGround.Over. 15 (2026-12-24): settings that can follow Sensor View's, cards, gears, button rows and text lines in the options menu, ValueOf, a camera view's label rows, seeker cones, guidance lines and wake dots; 14 (2026-12-24): LogError, MembersLike, a camera view's TextSize and GroupWeaponsWithinPixels; modules: FlyingDecoy, LaserRounds, SpentCarrier, LaunchControl
    // 13 (2026-12-23): camera views' Buoys / BuoyLabels, ground colours finer than its heights. 12: FormationOf, PlannedSeeker
    // 11 (2026-12-23): GuidanceSymbol - an addon's own label symbol for a guidance state; SensorViewCameraView.GroupWeaponLabels
    // 10 (2026-12-23): layers of a picture (SensorViewLayers), painted ground, a camera view's own symbol size, label style, names and rows; Button and When for menu rows; OpenMenu
    // 9 (2026-12-22): AddCameraView (Sensor View's picture in an addon's camera), SafeFocus
    // 8 (2026-11-09): mod support moved to addons - GuidanceColour, Notching, SeekerLook, LossCause,
    //   ChaffState, ReportProblem / ClearProblems, TrustEngagePatch; SensorViewInfo.HasExtendedGuidance deprecated
    // 7 (2026-11-09): OfferColourPreset (palettes from addons)
    // 6 (2026-11-05): "cables" split into cables.towed / .vds / .dipping / .mad / .decoys

    private static readonly HashSet<string> _capabilities = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "labels", "canvas", "rules", "text", "layouts", "fields",          // 1
        "modules", "info", "screen", "events", "settings", "timing",       // 2
        "features", "tabrows", "presets",                                  // 3
        "truth", "filters",                                                // 4
        "crosssections", "guidance", "canvas2",                            // 5
        "cablekinds",                                                      // 6
        "colourpresets",                                                   // 7
        "notching", "seekerlook", "losscause", "chaffstate", "problems",   // 8
        "cameraviews",                                                     // 9
        "layers", "paintedground", "viewlabels", "buttons",                // 10
    };

    /// <summary>True when this Sensor View has a feature (names above), for a module that can do without one.</summary>
    public static bool Has(string capability) => capability != null && _capabilities.Contains(capability);

    /// <summary>
    /// Registers a module (one brick of the view, see SensorViewModule): its Settings are declared now, its calls run from the next
    /// frame. The same id again replaces it. Ids name its switch, its [ext.&lt;id&gt;] settings section and its text keys: keep them
    /// short and fixed, e.g. "mymod.threats".
    /// </summary>
    public static void RegisterModule(string id, SensorViewModule module) => Extensions.Register(id, module);

    /// <summary>What the view knows this frame (fair-mode safe, cached per frame); the same object modules get in their calls.</summary>
    public static SensorViewInfo Info => Extensions.Info;

    // ---- API 9 (2026-12-22): cameras ----

    /// <summary>Sensor View's picture in a camera of yours (see SensorViewCameraView). Add it once; Active switches it.</summary>
    public static void AddCameraView(SensorViewCameraView view) => Views.Add(view);
    public static void RemoveCameraView(SensorViewCameraView view) => Views.Remove(view);

    /// <summary>
    /// A unit a picture may be centred on without giving a true place away: what the camera follows, else the selected unit; in the
    /// fair modes only your own (else your first unit). null: nothing.
    /// </summary>
    public static SeaPower.ObjectBase SafeFocus => Runner.SafeFocus();

    // ---- API 12 (2026-12-23): rules an addon would else have to write a second time ----

    /// <summary>What a unit belongs to as far as you may know it: its formation, yours and your allies' only; null: none, or not to be told.</summary>
    public static object FormationOf(SeaPower.ObjectBase o) => SymbolStacks.FormationOf(o);

    /// <summary>How the search cone of a weapon that is not fired yet is to look: the user's own cone settings, as they hold once it flies. target: what it is planned for (null: a place).
    /// ceilingDeg: no higher above the horizon than this (a missile at ships or land), -1: no limit. False: such cones are switched off.</summary>
    public static bool PlannedSeeker(SeaPower.AmmunitionParameters ap, SeaPower.ObjectBase target, out UnityEngine.Color colour, out float opacity, out float ceilingDeg)
        => Seekers.Planned(ap, target, out colour, out opacity, out ceilingDeg);

    /// <summary>API 14: how a mod steers this missile's first seconds after its launch from a ship or from land (SensorViewModule.LaunchControl); null: as the game does.</summary>
    public static SensorViewLaunch LaunchOf(SeaPower.AmmunitionParameters ap) => Truth.LaunchControl(ap);

    /// <summary>API 15: what one of Sensor View's own settings is now, by "Section|Key" of its file ("values|Section|Key" for the values file): bool, float, string, or a choice as its number.
    /// null: no such setting. Read it, never keep it.</summary>
    public static object ValueOf(string setting) => SettingsCatalog.ValueOf(setting);

    /// <summary>API 15: every unit is shown at its true place (Cheat, or Custom with undetected units on).</summary>
    public static bool ShowsEverything => Plugin.AllUnits;

    /// <summary>API 13: the search area of a missile at ships as Sensor View draws it (SearchSlice), as triangles to be drawn as they are, three corners each. wallDeg: PlannedSeeker's ceilingDeg.
    /// False: the user has another shape for them, or there is none for this place - a cone of your own then.</summary>
    public static bool SearchSliceOf(System.Collections.Generic.List<(UnityEngine.Vector3 at, UnityEngine.Color colour)> into, UnityEngine.Vector3 eye, UnityEngine.Vector3 look, float halfDeg, float reach,
                                     float wallDeg, UnityEngine.Color colour, float opacity)
        => M.SurfaceSearch.Value == M.SurfaceSearchMode.Slice && wallDeg > 0f && SearchSlice.Build(into, eye, reach * 0.0005f, look, halfDeg, reach, wallDeg, default, colour, opacity);

    // ---- API 10 (2026-12-23) ----

    /// <summary>
    /// What the picture being drawn shows (in Draw); outside of one: what any picture shows. A module that draws a feature in Sensor View's place leaves it out when its layer
    /// is off - the user's switches for the view in the world, or a camera view's own list.
    /// </summary>
    public static SensorViewLayers Layers => SensorView.Layers.Now;

    /// <summary>Opens the options menu at one of its tabs, at the block that begins with this text (null: the top) - "Mods" and your module's name for its own card.</summary>
    public static void OpenMenu(string tab, string block = null) => OptionsMenu.ShowFor(tab, block, null, null);

    // ---- API 3 (2026-11-04): taking over built-in features, offering presets ----

    /// <summary>The ids of Sensor View's features a module can take over (SensorViewModule.Replaces).</summary>
    public static string[] FeatureIds
    {
        get
        {
            var ids = new string[Features.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = Features.IdOf(i);
            return ids;
        }
    }

    /// <summary>Who draws a feature now: a module's id, "sensorview" (Sensor View's own), or null for an unknown id.</summary>
    public static string FeatureOwner(string feature)
    {
        int i = Features.IndexOf(feature);
        if (i < 0) return null;
        return Features.Owner(i)?.Id ?? Features.BuiltIn;
    }

    /// <summary>
    /// A preset the module suggests (the same text a saved preset file has: "General|Section|Key = value" lines). It shows in the
    /// Mods tab with a button that saves it to Sensor View's presets; the user loads it from the General tab if they want. Nothing is
    /// changed without them. The same module and name again replaces it; null text takes it back.
    /// </summary>
    public static void OfferPreset(string moduleId, string name, string presetText) => Extensions.Offer(moduleId, name, presetText);

    /// <summary>API 8: a line in the options menu's Problems box (Etc tab; the "!" on the gear). warning = red, else a hint. The same
    /// module and title again replaces it; <see cref="ClearProblems"/> takes the module's lines back.</summary>
    public static void ReportProblem(string moduleId, string title, string detail, bool warning = false) => Problems.Report(moduleId, title, detail, warning);

    public static void ClearProblems(string moduleId) => Problems.Report(moduleId, null, null, false);

    /// <summary>API 14: an addon's error in the log the way Sensor View writes its own: in full once for each kind of error under this key, then counted (100, 1,000 ... times), with what was going
    /// on, the versions, and for a member the game no longer has what is like it now. log: the addon's own log source. True the first time.</summary>
    public static bool LogError(BepInEx.Logging.ManualLogSource log, string key, Exception e) => ErrorLog.Tell(log, key, e);

    /// <summary>API 14: "Like it there: ..." - the members of a class whose names are like the one looked for, for a message about a missing one.</summary>
    public static string MembersLike(Type type, string name) => type == null ? "" : ErrorLog.Alike(type, name);

    /// <summary>API 8: this Harmony owner id or assembly name patches ObjectBase.HandleEngageTasks safely - Sensor View's Problems box
    /// will not warn about it (it warns about every other mod patching that method: HarmonyX can break it).</summary>
    public static void TrustEngagePatch(string ownerOrAssembly) => Problems.Trust(ownerOrAssembly);

    /// <summary>
    /// API 7: a colour palette the module offers. Keys are SensorViewColors.cfg names ("Own", "Hostile", "Radar" ...), values "RRGGBB"
    /// (or "RRGGBBAA"). It shows in the menu's Colour presets with a Load button: every colour back to its default, then these
    /// over it. Nothing changes until the user loads it. The same module and name again replaces it; null takes it back.
    /// </summary>
    public static void OfferColourPreset(string moduleId, string name, System.Collections.Generic.IDictionary<string, string> colours) =>
        Extensions.OfferColours(moduleId, name, colours);

    /// <summary>API 5: a rectangle cross-section (corners at +-halfX, +-halfY in cone radii), for SensorViewModule.CrossSection.</summary>
    public static UnityEngine.Vector2[] Rectangle(float halfX, float halfY) => new[]
    {
        new UnityEngine.Vector2(halfX, halfY), new UnityEngine.Vector2(-halfX, halfY), new UnityEngine.Vector2(-halfX, -halfY), new UnityEngine.Vector2(halfX, -halfY),
    };

    // ---- text and label layouts (2026-11-03) ----

    /// <summary>Replaces one piece of Sensor View's text (keys: SensorViewText.template.ini, written from the options menu's Mods tab); null = back to the default.</summary>
    public static void SetText(string key, string text) => Tx.Set(key, text);

    /// <summary>The text Sensor View uses now for a key (yours, a file's, or the default; the key itself if unknown).</summary>
    public static string GetText(string key) => Tx.Get(key, key);

    /// <summary>Find-and-replace on every label, note and end marker as drawn (e.g. game unit names); replace null = remove.</summary>
    public static void AddTextReplace(string find, string replace) => Tx.AddReplace(find, replace);

    /// <summary>Labels' automatic "Each Word Capitalised": true / false, or null to leave it to the files.</summary>
    public static void SetTitleCase(bool? on) => Tx.SetTitleCase(on);

    /// <summary>
    /// A label layout, as the lines of a [Layout:name] section ("Row = {name} + ({detected})" and "Row = SPD: {speed}kts", one per line); name = a label
    /// type (unit, ship, missile, torpedo, marker ...) or a unit / ammunition file name (* ? allowed). null takes it back.
    /// </summary>
    public static void SetLayout(string name, string sectionLines) => Layouts.SetLayout(name, sectionLines);

    /// <summary>
    /// A new label field any layout can use as {name}: value(object, insider) returns its text, or null when it has none now.
    /// insider = own side or Show all units (keep an enemy's internals hidden when false). null value removes the field.
    /// </summary>
    public static void RegisterField(string name, Func<ObjectBase, bool, string> value) => Layouts.RegisterField(name, value);
}
