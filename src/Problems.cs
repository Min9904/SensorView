using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Everything that is off or wrong, in one list (to-do 68 + 78): mods Sensor View needs or recommends, game / mod parts missing after
/// an update (Reflect.MissingFeatures), patches that failed (Reflect.FailedPatches), extensions switched off after an error or not
/// loaded, addons calling deprecated API, errors logged once (Plugin.Errors). Read by the gear's "!" (Runner.GearGL), the banner at
/// the top of the options menu, the Problems card in the Etc tab and the note at mission start. Rebuilt at most once a second.
/// </summary>
internal static class Problems
{
    internal enum Level { Hint, Warning }

    internal sealed class Item
    {
        internal Level Level;
        internal string Title, Detail;
    }

    private const string AnchorChainWorkshopId = "3380210757";
    private const string KeelWorkshopId = "3835527459";
    private static readonly List<Item> _items = new List<Item>();
    private static float _builtAt = -100f;
    private static readonly Dictionary<string, HashSet<string>> _deprecated = new Dictionary<string, HashSet<string>>();
    private static float _noteUntil;
    private static string _note;

    /// <summary>The list now (rebuilt at most once a second).</summary>
    internal static IReadOnlyList<Item> All
    {
        get
        {
            if (Time.unscaledTime - _builtAt >= 1f || Time.unscaledTime < _builtAt) Build();
            return _items;
        }
    }

    internal static bool Any => All.Count > 0;
    internal static bool AnyWarning => All.Any(i => i.Level == Level.Warning);

    /// <summary>A short line for the menu banner and the mission-start note; null when there is nothing.</summary>
    internal static string Summary()
    {
        var all = All;
        if (all.Count == 0) return null;
        if (all.Count == 1) return S.ProblemsOne.F(all[0].Title);
        return S.ProblemsMany.F(all.Count);
    }

    /// <summary>
    /// An old API member was called (a thin wrapper kept for a couple of versions). Call from the wrapper with
    /// Assembly.GetCallingAssembly() (mark the wrapper [MethodImpl(MethodImplOptions.NoInlining)]). Logged once per caller and member.
    /// </summary>
    internal static void Deprecated(string member, Assembly caller)
    {
        try
        {
            string who = caller?.GetName().Name ?? "?";
            if (!_deprecated.TryGetValue(who, out var set)) _deprecated[who] = set = new HashSet<string>();
            if (set.Add(member))
            {
                Plugin.Log.LogWarning($"Sensor View API: '{who}' calls {member}, which is deprecated and will be removed - see EXTENSIONS.md / API changelog");
                _builtAt = -100f;
            }
        }
        catch (Exception e) { Plugin.LogOnce("api-deprecated", e); }
    }

    /// <summary>Mission start: one short note under the main button when anything is off (8 s).</summary>
    internal static void MissionStart()
    {
        try
        {
            _builtAt = -100f;
            string s = Summary();
            if (s == null) return;
            _note = S.ProblemsNote.F(s);
            _noteUntil = Time.unscaledTime + 8f;
            Plugin.Log.LogInfo(_note);
        }
        catch (Exception e) { Plugin.LogOnce("problems-note", e); }
    }

    /// <summary>The mission-start note while it shows, else null.</summary>
    internal static string Note => Time.unscaledTime < _noteUntil ? _note : null;

    // ---- the list ---------------------------------------------------------------------------------------------------------------

    private static void Build()
    {
        _builtAt = Time.unscaledTime;
        _items.Clear();
        try { Mods(); } catch (Exception e) { Plugin.LogOnce("problems-mods", e); }
        try { EngageLoop(); } catch (Exception e) { Plugin.LogOnce("problems-engage", e); }
        try
        {
            foreach (var (feature, members) in Reflect.MissingFeatures())
                Add(Level.Warning, S.ProblemsMissing.F(feature), S.ProblemsMissingDetail.F(members));
            foreach (string p in Reflect.FailedPatches)
                Add(Level.Warning, S.ProblemsPatch.F(p), S.ProblemsPatchDetail.T);
        }
        catch (Exception e) { Plugin.LogOnce("problems-game", e); }
        try
        {
            foreach (var x in Extensions.All)
            {
                if (x.Off) Add(Level.Warning, S.ProblemsExtOff.F(x.Name ?? x.Id), x.Error);
                else if (x.Refused != null) Add(Level.Warning, S.ProblemsExtRefused.F(x.Name ?? x.Id), x.Refused);
            }
        }
        catch (Exception e) { Plugin.LogOnce("problems-ext", e); }
        foreach (var kv in _deprecated)
            Add(Level.Hint, S.ProblemsDeprecated.F(kv.Key), string.Join(", ", kv.Value));
        int errors = Plugin.Errors.Count;
        if (errors > 0)
        {
            var keys = Plugin.Errors.Skip(Math.Max(0, errors - 5)).Select(e => { int c = e.IndexOf(':'); return c > 0 ? e.Substring(0, c) : e; });
            Add(Level.Warning, S.ProblemsErrors.F(errors), S.ProblemsErrorsDetail.F(string.Join(", ", keys)));
        }
    }

    private static void Add(Level l, string title, string detail) => _items.Add(new Item { Level = l, Title = title, Detail = detail });

    private static bool _modsLooked, _acLoaded;

    // ---- API 8: problems addons report, and patch owners they vouch for ----

    private static readonly Dictionary<(string module, string title), (bool warning, string detail)> _reported =
        new Dictionary<(string, string), (bool, string)>();
    private static readonly HashSet<string> _trusted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>An addon's line in the Problems box (null title: take all of that module's back).</summary>
    internal static void Report(string module, string title, string detail, bool warning)
    {
        if (string.IsNullOrEmpty(module)) return;
        if (title == null) { foreach (var k in _reported.Keys.Where(k => k.module == module).ToList()) _reported.Remove(k); }
        else _reported[(module, title)] = (warning, detail);
        _builtAt = -100f;
    }

    /// <summary>An addon vouches that this Harmony owner / assembly patches ObjectBase.HandleEngageTasks safely (not reported).</summary>
    internal static void Trust(string owner)
    {
        if (!string.IsNullOrEmpty(owner) && _trusted.Add(owner)) _engageLooked = -100f;
    }

    /// <summary>A mod loader (Keel, or the older Anchor Chain - needed), unknown guidance types, and what addons report.</summary>
    private static void Mods()
    {
        if (!_modsLooked)
        {
            _modsLooked = true;
            var names = new HashSet<string>(AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name), StringComparer.OrdinalIgnoreCase);
            _acLoaded = names.Contains("AnchorChain") || names.Contains("SeaPowerKeel")
                        || Directory.Exists(WorkshopDir(KeelWorkshopId)) || Directory.Exists(WorkshopDir(AnchorChainWorkshopId));
        }
        if (!_acLoaded) Add(Level.Warning, S.ProblemsNoAnchorChain.T, S.ProblemsNoAnchorChainDetail.T);
        foreach (var kv in _reported) Add(kv.Value.warning ? Level.Warning : Level.Hint, kv.Key.title, kv.Value.detail);
        foreach (string u in Unknown.List)
            Add(Level.Hint, S.UnknownGuidance.F(u), S.UnknownGuidanceDetail.T);
    }

    private static float _engageLooked = -100f;
    private static readonly List<string> _engagePatchers = new List<string>();

    /// <summary>
    /// Any mod patching ObjectBase.HandleEngageTasks (looked at every 30 s): HarmonyX can drop a leave in that method's IL when it is
    /// patched at all - ships then stop engaging (notes ROUND 40, UnguidedBombSalvo 2026-10-20). Seen 2026-11-05 in Alternative
    /// Weapons Control and Seapower Multiplayer. Named by the assembly of each patch method.
    /// </summary>
    private static void EngageLoop()
    {
        if (Time.unscaledTime - _engageLooked > 30f || Time.unscaledTime < _engageLooked)
        {
            _engageLooked = Time.unscaledTime;
            _engagePatchers.Clear();
            MethodBase m = HarmonyLib.AccessTools.Method(typeof(SeaPower.ObjectBase), "HandleEngageTasks");
            HarmonyLib.Patches info = m != null ? HarmonyLib.Harmony.GetPatchInfo(m) : null;
            if (info != null)
            {
                var all = new List<HarmonyLib.Patch>();
                all.AddRange(info.Prefixes); all.AddRange(info.Postfixes); all.AddRange(info.Transpilers); all.AddRange(info.Finalizers);
                foreach (HarmonyLib.Patch p in all)
                {
                    string who = p.PatchMethod?.DeclaringType?.Assembly.GetName().Name ?? p.owner;
                    if (who == typeof(Problems).Assembly.GetName().Name) continue;   // (Sensor View never patches it)
                    // an addon vouched for it (SensorViewApi.TrustEngagePatch: the ExtendedGuidance addon for ExtendedGuidance)
                    if (_trusted.Contains(who) || (p.owner != null && _trusted.Contains(p.owner))) continue;
                    if (!_engagePatchers.Contains(who)) _engagePatchers.Add(who);
                }
            }
        }
        foreach (string who in _engagePatchers)
            Add(Level.Warning, S.ProblemsEngage.F(who), S.ProblemsEngageDetail.T);
    }

    /// <summary>steamapps/workshop/content/1286220/&lt;id&gt; from the game's data folder (common/Sea Power/Sea Power_Data).</summary>
    private static string WorkshopDir(string id)
    {
        try
        {
            DirectoryInfo steamapps = Directory.GetParent(Application.dataPath)?.Parent?.Parent;
            return steamapps == null ? "" : Path.Combine(steamapps.FullName, "workshop", "content", "1286220", id);
        }
        catch { return ""; }
    }
}

internal static partial class S
{
    internal static readonly TextKey ProblemsTitle = new TextKey("problems.title", "Problems");
    internal static readonly TextKey ProblemsNone = new TextKey("problems.none", "No problems.");
    internal static readonly TextKey ProblemsOne = new TextKey("problems.one", "{0}", "{0} = the one problem");
    internal static readonly TextKey ProblemsMany = new TextKey("problems.many", "{0} things are off", "{0} = how many problems");
    internal static readonly TextKey ProblemsNote = new TextKey("problems.note", "Sensor View: {0} - Etc / Problems", "mission-start note; {0} = the summary");
    internal static readonly TextKey ProblemsBanner = new TextKey("problems.banner", "! {0}", "options menu banner; {0} = the summary");
    internal static readonly TextKey ProblemsShow = new TextKey("problems.show", "Show");
    internal static readonly TextKey ProblemsMissing = new TextKey("problems.missing", "Off after a game / mod update: {0}", "{0} = the feature");
    internal static readonly TextKey ProblemsMissingDetail = new TextKey("problems.missing.detail", "Not found by name: {0}. A game or mod update renamed it; Sensor View needs an update.");
    internal static readonly TextKey ProblemsPatch = new TextKey("problems.patch", "Patch failed: {0}");
    internal static readonly TextKey ProblemsPatchDetail = new TextKey("problems.patch.detail", "The feature it serves is off. Details in BepInEx/LogOutput.log.");
    internal static readonly TextKey ProblemsExtOff = new TextKey("problems.ext.off", "Extension switched off after an error: {0}", "{0} = the extension");
    internal static readonly TextKey ProblemsExtRefused = new TextKey("problems.ext.refused", "Extension not loaded: {0}", "{0} = the extension");
    internal static readonly TextKey ProblemsDeprecated = new TextKey("problems.deprecated", "{0} uses old Sensor View API", "{0} = the addon's assembly");
    internal static readonly TextKey ProblemsErrors = new TextKey("problems.errors", "{0} error(s) logged", "{0} = how many");
    internal static readonly TextKey ProblemsErrorsDetail = new TextKey("problems.errors.detail", "Latest: {0}. Full text in BepInEx/LogOutput.log.");
    internal static readonly TextKey ProblemsNoAnchorChain = new TextKey("problems.ac", "Mod loader not found (Keel)");
    internal static readonly TextKey ProblemsNoAnchorChainDetail = new TextKey("problems.ac.detail", "Sensor View is loaded by Keel (Workshop 3835527459, the mod loader that replaces Anchor Chain; Anchor Chain still works): subscribe to Keel, set it up once with KeelSetup.exe from its folder and restart the game.");
    internal static readonly TextKey ProblemsEngage = new TextKey("problems.engage", "{0} patches the game's engagement loop", "{0} = the mod's assembly");
    internal static readonly TextKey ProblemsEngageDetail = new TextKey("problems.engage.detail", "Patching ObjectBase.HandleEngageTasks can break it (a HarmonyX bug): ships may stop firing at targets, \"No fire-control channel\", errors every update. Not caused by Sensor View - if ships stop engaging, test without that mod.");
}
