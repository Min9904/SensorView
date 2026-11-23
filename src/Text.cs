using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace SensorView;

/// <summary>
/// One piece of on-screen text: a key, the English default and what its {0} {1} ... stand for. Every key is declared in
/// <see cref="S"/> (or made by the options menu from its rows), so the template lists them all.
/// </summary>
internal sealed class TextKey
{
    internal readonly string Key, Default, Note;

    internal TextKey(string key, string def, string note = null)
    {
        Key = key;
        Default = def;
        Note = note;
    }

    /// <summary>The text now (a mod's or the user's override, else the default).</summary>
    internal string T => Tx.Get(Key, Default);

    /// <summary>The text with its {0} {1} ... filled in; a broken override falls back to the default.</summary>
    internal string F(params object[] args) => Tx.Format(Key, Default, args);

    public override string ToString() => T;
}

/// <summary>
/// The text table (user 2026-11-03: "make every text editable, modular"): every word Sensor View draws or writes in its menu can be
/// replaced by a SensorViewText.ini in Sensor View's folder or in any ticked mod (first in the load order wins), or by a code mod
/// (SensorViewApi.SetText). Sections:
///   [Text]     key = text                  (keys and defaults: SensorViewText.template.ini, written from the options menu)
///   [Replace]  find = replace              (applied to every label, note and end marker as drawn - e.g. game unit names)
///   [Options]  TitleCase = true / false    (labels' automatic "Each Word Capitalised"; off for languages where it is wrong)
/// A value in "quotes" keeps its leading / trailing spaces. Lines starting with ';' or '#' are comments.
/// </summary>
internal static class Tx
{
    internal const string FileName = "SensorViewText.ini";

    private static readonly Dictionary<string, string> _fromFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> _fromCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<(string find, string replace)> _replaceFiles = new List<(string, string)>();
    private static readonly List<(string find, string replace)> _replaceCode = new List<(string, string)>();
    private static bool? _titleFile, _titleCode;

    /// <summary>The files read at the last load.</summary>
    internal static readonly List<string> Files = new List<string>();

    /// <summary>Bumped on every change (label caches key on it).</summary>
    internal static int Version { get; private set; }

    internal static bool TitleCase => _titleCode ?? _titleFile ?? true;

    internal static bool HasReplace => _replaceFiles.Count > 0 || _replaceCode.Count > 0;

    internal static string Get(string key, string def)
    {
        if (_fromCode.Count > 0 && _fromCode.TryGetValue(key, out string v)) return v;
        if (_fromFiles.Count > 0 && _fromFiles.TryGetValue(key, out v)) return v;
        return def;
    }

    internal static string Format(string key, string def, object[] args)
    {
        string f = Get(key, def);
        try { return string.Format(CultureInfo.InvariantCulture, f, args); }
        catch (FormatException)
        {
            Plugin.LogOnce("text-format-" + key, new FormatException($"Text '{key}' = '{f}' has a bad {{n}}; using the default"));
            try { return string.Format(CultureInfo.InvariantCulture, def, args); } catch { return def; }
        }
    }

    /// <summary>Every [Replace] pair applied in order (code mods' after the files').</summary>
    internal static string Replace(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        foreach (var (find, rep) in _replaceFiles) if (s.IndexOf(find, StringComparison.Ordinal) >= 0) s = s.Replace(find, rep);
        foreach (var (find, rep) in _replaceCode) if (s.IndexOf(find, StringComparison.Ordinal) >= 0) s = s.Replace(find, rep);
        return s;
    }

    // ---- code mods ----

    internal static void Set(string key, string value)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (value == null) _fromCode.Remove(key); else _fromCode[key] = value;
        Version++;
    }

    internal static void AddReplace(string find, string replace)
    {
        if (string.IsNullOrEmpty(find)) return;
        _replaceCode.RemoveAll(r => r.find == find);
        if (replace != null) _replaceCode.Add((find, replace));
        Version++;
    }

    internal static void SetTitleCase(bool? on) { _titleCode = on; Version++; }

    // ---- files ----

    internal static void Load()
    {
        _fromFiles.Clear();
        _replaceFiles.Clear();
        _titleFile = null;
        Files.Clear();
        Files.AddRange(Exceptions.ModFiles(FileName));
        int n = 0;
        foreach (string f in Files)
        {
            try { n += ReadFile(f); }
            catch (Exception e) { Plugin.Log.LogWarning($"Could not read {f}: {e.Message}"); }
        }
        Version++;
        if (Files.Count > 0) Plugin.Log.LogInfo($"Text: {n} line(s) from {string.Join(", ", Files)}");
    }

    private static int ReadFile(string path)
    {
        int n = 0;
        string section = "text";
        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[' && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2).Trim().ToLowerInvariant(); continue; }
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = Unquote(line.Substring(0, eq).Trim()), value = Unquote(line.Substring(eq + 1).Trim());
            switch (section)
            {
                case "replace":
                    _replaceFiles.RemoveAll(r => r.find == key);
                    _replaceFiles.Add((key, value));
                    break;
                case "options":
                    if (key.Equals("TitleCase", StringComparison.OrdinalIgnoreCase)) _titleFile = IsTrue(value);
                    break;
                default:
                    _fromFiles[key] = value;
                    break;
            }
            n++;
        }
        return n;
    }

    internal static string Unquote(string s) => s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"' ? s.Substring(1, s.Length - 2) : s;

    internal static bool IsTrue(string v) => v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("yes", StringComparison.OrdinalIgnoreCase);

    // ---- template ----

    /// <summary>Every key in <see cref="S"/> plus the menu's own (tabs, groups, rows).</summary>
    internal static List<TextKey> AllKeys()
    {
        var list = new List<TextKey>();
        foreach (FieldInfo f in typeof(S).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            if (f.GetValue(null) is TextKey k) list.Add(k);
        list.AddRange(SettingsCatalog.TextKeys());
        list.AddRange(Features.TextKeys());
        return list;
    }

    /// <summary>SensorViewText.template.ini in Sensor View's folder: every key = its default, with what {0} ... stand for.</summary>
    internal static string WriteTemplate()
    {
        var sb = new StringBuilder();
        sb.AppendLine("; Sensor View text template - every piece of text Sensor View shows, with its English default.");
        sb.AppendLine("; Copy the lines you want to change into a file named " + FileName + " (in Sensor View's folder, or in your mod's");
        sb.AppendLine("; folder next to its _info.ini) under [Text]. {0} {1} ... are filled in by Sensor View; keep them (in any order).");
        sb.AppendLine("; A value in \"quotes\" keeps its leading / trailing spaces.");
        sb.AppendLine(";");
        sb.AppendLine("; [Replace] find = replace   is applied to every label, note and end marker as it is drawn (game names too).");
        sb.AppendLine("; [Options] TitleCase = false   stops labels from capitalising each word.");
        sb.AppendLine("; Label layouts (which values, in what order, on which row) are in SensorViewLayout.template.ini.");
        sb.AppendLine();
        sb.AppendLine("[Text]");
        string group = null;
        foreach (TextKey k in AllKeys())
        {
            int dot = k.Key.IndexOf('.');
            string g = dot > 0 ? k.Key.Substring(0, dot) : k.Key;
            if (g != group) { sb.AppendLine(); group = g; }
            if (!string.IsNullOrEmpty(k.Note)) sb.AppendLine("; " + k.Note);
            string v = k.Default ?? "";
            sb.AppendLine(k.Key + " = " + (v.Length > 0 && (v[0] == ' ' || v[v.Length - 1] == ' ') ? "\"" + v + "\"" : v));
        }
        string path = Path.Combine(Plugin.ModDirectory, "SensorViewText.template.ini");
        File.WriteAllText(path, sb.ToString());
        return path;
    }
}
