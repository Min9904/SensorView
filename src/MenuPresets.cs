using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The two preset boxes at the bottom of the menu's side list, on every tab and in no category (user 2026-12-24: "they are always there at the menu bottom"): settings, and colours. Each: a name with arrows,
/// Load, Save, Delete. What the user saves goes to BepInEx/config/SensorViewPresets (colours: its folder "colours"), which no update of the mod touches; those that come with the mod are in its own folder.
/// A file holds lines "file|section|key = value" (file: General, Colours, Values); lines nobody knows any more are skipped.
/// </summary>
internal static partial class OptionsMenu
{
    private sealed class PresetKind
    {
        internal string Id;
        internal TextKey Title;
        internal string Folder;                  // under both preset folders
        internal bool Colours;
        internal readonly List<(string name, bool own, Action load)> List = new List<(string, bool, Action)>();
        internal string Pick;                    // the name shown
        internal bool Naming;                    // Save was pressed: a text box in place of the name
        internal string Name = "";
        internal float ReadAt = -100f;
    }

    private static readonly PresetKind _sets = new PresetKind { Id = "sets", Title = S.MenuPresets, Folder = "" }, _colourSets = new PresetKind { Id = "colours", Title = S.MenuColourPresets, Folder = "colours", Colours = true };

    private const float PresetH = 72f;           // one box

    private static string PresetDirOwn => Path.Combine(BepInEx.Paths.ConfigPath, "SensorViewPresets");
    private static string PresetDirMod => Path.Combine(Plugin.ModDirectory, "presets");

    /// <summary>Both boxes; bottom: where they end.</summary>
    private static void PresetBoxes(float bottom)
    {
        PresetBox(_sets, bottom - 2f * PresetH);
        PresetBox(_colourSets, bottom - PresetH);
    }

    private static void PresetBox(PresetKind k, float y)
    {
        const float x = 10f, w = SideW - 20f, gap = 4f, arrow = 20f;
        if (Event.current.type == EventType.Layout && Time.unscaledTime - k.ReadAt > 2f) ReadPresets(k);
        if (Repaint) GUI.DrawTexture(new Rect(x, y, w, 1f), _linesTex);
        GUI.Label(new Rect(x + 2f, y + 3f, w, 18f), k.Title.T, _dim);
        y += 22f;
        float bw = (w - 2f * gap) / 3f;
        Rect B(int i) => new Rect(x + i * (bw + gap), y + 23f, bw, 20f);
        int at = Mathf.Max(0, k.List.FindIndex(p => string.Equals(p.name, k.Pick, StringComparison.OrdinalIgnoreCase)));
        bool was = GUI.enabled;
        if (k.Naming)
        {
            k.Name = GUI.TextField(new Rect(x, y, w, 20f), k.Name ?? "", 40, _field);
            string clean = CleanName(k.Name);
            bool there = k.List.Any(p => p.own && string.Equals(p.name, clean, StringComparison.OrdinalIgnoreCase));
            GUI.enabled = was && clean.Length > 0 && !k.List.Any(p => !p.own && string.Equals(p.name, clean, StringComparison.OrdinalIgnoreCase));   // (not under the name of one that is not yours)
            Rect save = B(0);
            save.width += bw * 0.5f;
            Rect cancel = B(1);
            cancel.x += bw * 0.5f; cancel.width += bw * 0.5f;
            if (GUI.Button(save, there ? S.MenuOverwrite.T : S.MenuSave.T, _sbtn)) Defer(() => SavePreset(k, clean));
            GUI.enabled = was;
            if (GUI.Button(cancel, S.MenuCancel.T, _sbtn)) Defer(() => { k.Naming = false; GUIUtility.keyboardControl = 0; });
            return;
        }
        int n = k.List.Count;
        GUI.enabled = was && n > 1;
        if (GUI.Button(new Rect(x, y, arrow, 20f), "<", _sbtn)) { string to = k.List[(at + n - 1) % n].name; Defer(() => k.Pick = to); }
        if (GUI.Button(new Rect(x + w - arrow, y, arrow, 20f), ">", _sbtn)) { string to = k.List[(at + 1) % n].name; Defer(() => k.Pick = to); }
        GUI.enabled = was;
        GUI.Label(new Rect(x + arrow + gap, y, w - 2f * (arrow + gap), 20f), n == 0 ? S.MenuNoPresets.T : k.List[at].name, _dimCentre);
        GUI.enabled = was && n > 0;
        if (Sure(B(0), S.MenuLoad.T, k.Id + "-load:" + (n > 0 ? k.List[at].name : ""))) Defer(k.List[at].load);
        GUI.enabled = was;
        if (GUI.Button(B(1), S.MenuSave.T, _sbtn)) { string own = n > 0 && k.List[at].own ? k.List[at].name : ""; Defer(() => { k.Naming = true; k.Name = own; }); }
        GUI.enabled = was && n > 0 && k.List[at].own;   // (those of the mod and of addons stay)
        if (Sure(B(2), S.MenuDelete.T, k.Id + "-delete:" + (n > 0 ? k.List[at].name : ""))) { string name = k.List[at].name; Defer(() => DeletePreset(k, name)); }
        GUI.enabled = was;
    }

    /// <summary>ConfirmAt for a button with little room.</summary>
    private static bool Sure(Rect r, string text, string key)
    {
        bool waiting = _confirm == key && Time.unscaledTime < _confirmUntil;
        return ConfirmAt(r, waiting ? S.MenuSure.T : text, key, _sbtn, plain: true);
    }

    // ---- the lists ----

    /// <summary>Only in a Layout event, so the buttons stay the same through the event.</summary>
    private static void ReadPresets(PresetKind k)
    {
        k.ReadAt = Time.unscaledTime;
        k.List.Clear();
        if (k.Colours)
        {
            k.List.Add((S.MenuStandard.T, false, () => LoadPalette(S.MenuStandard.T, null)));
            foreach (var (_, name, colours) in Extensions.ColourOffers) { string n = name; var c = colours; Offer(k, n, false, () => LoadPalette(n, c)); }
        }
        foreach (bool own in new[] { true, false })
            foreach (string file in PresetFiles(k, own)) { string f = file, n = Path.GetFileNameWithoutExtension(file); Offer(k, n, own, () => LoadPreset(k, n, f)); }
    }

    private static void Offer(PresetKind k, string name, bool own, Action load)
    {
        if (!k.List.Any(p => string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase))) k.List.Add((name, own, load));
    }

    private static string[] PresetFiles(PresetKind k, bool own)
    {
        try
        {
            string dir = Path.Combine(own ? PresetDirOwn : PresetDirMod, k.Folder);
            return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.ini").OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0];
        }
        catch (Exception e) { Plugin.LogOnce("presets-list", e); return new string[0]; }
    }

    private static string CleanName(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in (s ?? "").Trim())
            if (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-' || ch == '_') sb.Append(ch);
        return sb.ToString().Trim();
    }

    // ---- save, load, delete ----

    /// <summary>What a preset of this kind holds: every row of the menu, less the colours (they have their own) and the keys.</summary>
    private static Dictionary<string, ConfigEntryBase> PresetEntries(PresetKind k)
    {
        SettingsCatalog.Build();
        var by = new Dictionary<string, ConfigEntryBase>(StringComparer.OrdinalIgnoreCase);
        foreach (MenuItem it in SettingsCatalog.All)
        {
            if (it.Colour != k.Colours) continue;
            foreach (ConfigEntryBase e in it.Entries)
            {
                if (e == null || !k.Colours && (e.SettingType == typeof(KeyCode) || Style.Owns(e))) continue;
                by[(Style.Owns(e) ? "Colours|" : Values.Owns(e) ? "Values|" : "General|") + e.Definition.Section + "|" + e.Definition.Key] = e;
            }
        }
        if (!k.Colours) by["General|Visibility|Mode"] = Plugin.Visibility;
        return by;
    }

    private static void SavePreset(PresetKind k, string name)
    {
        try
        {
            string dir = Path.Combine(PresetDirOwn, k.Folder);
            Directory.CreateDirectory(dir);
            var lines = new List<string> { k.Colours ? "# Sensor View colour preset: every colour of the options menu" : "# Sensor View preset: every setting of the options menu but colours, keys and other mods' settings. Lines may be taken out: what is not here stays as it is." };
            foreach (var kv in PresetEntries(k)) lines.Add(kv.Key + " = " + kv.Value.GetSerializedValue());
            File.WriteAllLines(Path.Combine(dir, name + ".ini"), lines);
            Status(S.MenuPresetSaved.F(name));
            k.Naming = false;
            k.Pick = name;
            k.ReadAt = -100f;
            GUIUtility.keyboardControl = 0;
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    private static void DeletePreset(PresetKind k, string name)
    {
        try { File.Delete(Path.Combine(PresetDirOwn, k.Folder, name + ".ini")); Status(S.MenuPresetDeleted.F(name)); }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
        k.ReadAt = -100f;
    }

    private static void LoadPreset(PresetKind k, string name, string file)
    {
        try
        {
            Dictionary<string, ConfigEntryBase> by = PresetEntries(k);
            int n = 0;
            foreach (string line in File.ReadAllLines(file))
            {
                if (line.StartsWith("#")) continue;
                int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                if (eq < 0 || !by.TryGetValue(line.Substring(0, eq).Trim(), out ConfigEntryBase e)) continue;
                try { e.SetSerializedValue(line.Substring(eq + 3).Trim()); n++; } catch (Exception ex) { Plugin.LogOnce("preset-value", ex); }
            }
            AfterPreset();
            Status((k.Colours ? S.MenuColourPresetLoaded : S.MenuPresetLoaded).F(name, n));
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    /// <summary>Every colour back to its default, then the palette's colours (by SensorViewColors.cfg key, "RRGGBB") over it.</summary>
    private static void LoadPalette(string name, IDictionary<string, string> colours)
    {
        var map = colours != null ? new Dictionary<string, string>(colours, StringComparer.OrdinalIgnoreCase) : null;
        int n = 0;
        foreach (ConfigEntryBase b in PresetEntries(_colourSets).Values)
        {
            if (!(b is ConfigEntry<string> e)) continue;
            string v = map != null && map.TryGetValue(e.Definition.Key, out string c) ? c : (string)e.DefaultValue;
            if (e.Value != v) { e.Value = v; n++; }
        }
        AfterPreset();
        Status(S.MenuColourPresetLoaded.F(name, n));
    }

    private static void AfterPreset()
    {
        _edit.Clear();
        _dirty = true;
        Style.Apply();
    }

    private static string _lastCycled;

    /// <summary>
    /// The preset key (to-do 73): loads the preset after the one it loaded last (as listed, or PresetCycle's order), and returns the
    /// note to show. Works with the menu closed: the cfg is written once at the end instead of on every value.
    /// </summary>
    internal static string CyclePreset()
    {
        try
        {
            ReadPresets(_sets);
            List<(string name, bool own, Action load)> cycle = _sets.List;
            string wanted = Plugin.PresetCycle.Value ?? "";
            if (wanted.Trim().Length > 0)
                cycle = wanted.Split(',').Select(n => _sets.List.FirstOrDefault(p => string.Equals(p.name, n.Trim(), StringComparison.OrdinalIgnoreCase))).Where(p => p.name != null).Distinct().ToList();
            if (cycle.Count == 0) return S.PresetNone.T;
            int at = _lastCycled == null ? -1 : cycle.FindIndex(p => string.Equals(p.name, _lastCycled, StringComparison.OrdinalIgnoreCase));
            var next = cycle[(at + 1) % cycle.Count];
            bool save = Plugin.Cfg != null && Plugin.Cfg.SaveOnConfigSet;
            if (Plugin.Cfg != null) Plugin.Cfg.SaveOnConfigSet = false;
            try { next.load(); }
            finally { if (Plugin.Cfg != null) Plugin.Cfg.SaveOnConfigSet = save; }
            if (!Open) Flush(false);   // the menu writes the files itself while open
            _lastCycled = _sets.Pick = next.name;
            return S.PresetCycled.F(next.name);
        }
        catch (Exception e) { Plugin.LogOnce("preset-cycle", e); return S.MenuCouldNot.F(e.Message); }
    }
}
