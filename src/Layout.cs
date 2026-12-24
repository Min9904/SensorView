using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The values one label can show, by name ("speed" = "12", "depth" = "120" ...), each with the colour the view gives it (orange
/// emission, red warnings ...). Filled by Runner for every label, then laid out by a <see cref="Layout"/>. A name not set here is
/// asked from code mods (SensorViewApi.RegisterField), and a name with a dot (self._flightStage, target.ClassNameShort, a static
/// path) is read from the game like a [Rule:] path.
/// </summary>
internal sealed class LabelFields
{
    private readonly Dictionary<string, (string v, Color c)> _f = new Dictionary<string, (string, Color)>(StringComparer.OrdinalIgnoreCase);
    internal ObjectBase Obj;
    internal bool Insider;

    internal void Begin(ObjectBase obj, bool insider)
    {
        _f.Clear();
        Obj = obj;
        Insider = insider;
    }

    internal void Set(string name, string value, Color col = default)
    {
        if (!ViewRules.Details && StrictHidden.Contains(name)) return;
        if (!string.IsNullOrEmpty(value)) _f[name] = (value, col);
    }

    /// <summary>
    /// Strict fair: values on your own labels that only the truth knows - time to impact on the target's real position, decoyed,
    /// jammed, target lost, shot to a wreck by a CIWS, an enemy seeker notching you (to-do 120).
    /// </summary>
    private static readonly HashSet<string> StrictHidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "impact", "spoofed", "jammed", "targetlost", "wrecked", "notching" };

    /// <summary>A word field: there (with its text) only while on.</summary>
    internal void Flag(string name, bool on, TextKey text, Color col = default)
    {
        if (on) Set(name, text.T, col);
    }

    internal void Remove(string name) => _f.Remove(name);

    internal bool Has(string name) => _f.ContainsKey(name);

    internal bool TryGet(string name, out string value, out Color col)
    {
        if (_f.TryGetValue(name, out var e)) { value = e.v; col = e.c; return true; }
        col = default;
        value = Layouts.Provided(name, Obj, Insider);
        // a game path ({self.x}, {target.x}, a static table keyed by the thing): only on an insider's label - another side's inner
        // state stays hidden in fair mode, as a [Rule:] keeps it without FairMode = true (code read 2026-12-15 D3)
        if (value == null && Insider && name.IndexOf('.') > 0) value = Rules.PathText(name, Obj);
        return !string.IsNullOrEmpty(value);
    }
}

/// <summary>
/// How one kind of label is laid out (user 2026-11-03: "what if someone don't like the text and they decide to change it's
/// layout"). Rows top to bottom; a row is segments split by '|' (drawn apart by Separator, each in its own colour), a segment is
/// parts split by '+' (glued by Join), a part is text with {field} names in it. A part shows only when all its fields have a value
/// ({field?} = optional, never hides its part); a segment with fields shows only when one of them does; an empty row is left out.
/// </summary>
internal sealed class Layout
{
    internal sealed class Piece
    {
        internal string Text;      // literal, or null for a field
        internal string Field;
        internal bool Optional;
    }

    internal sealed class Part
    {
        internal readonly List<Piece> Pieces = new List<Piece>();
        internal bool HasFields;
    }

    internal sealed class Segment
    {
        internal readonly List<Part> Parts = new List<Part>();
        internal bool HasFields;
    }

    internal string Name, Source;
    internal readonly List<List<Segment>> Rows = new List<List<Segment>>();
    internal string Separator = "   ", Join = " ";
    internal float OffsetX, OffsetY, LineSpacing = 13f;
    internal readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
    internal readonly List<string> RowTexts = new List<string>();

    internal void AddRow(string text)
    {
        RowTexts.Add(text);
        var row = new List<Segment>();
        foreach (string segText in Split(text, '|'))
        {
            var seg = new Segment();
            foreach (string partText in Split(segText, '+'))
            {
                Part p = ParsePart(partText.Trim());
                if (p.Pieces.Count == 0) continue;
                seg.Parts.Add(p);
                seg.HasFields |= p.HasFields;
            }
            if (seg.Parts.Count > 0) row.Add(seg);
        }
        Rows.Add(row);
    }

    /// <summary>Splits on a separator not escaped with '\' and not inside {braces}.</summary>
    private static List<string> Split(string s, char sep)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        int depth = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length && (s[i + 1] == '|' || s[i + 1] == '+'))
            {
                if (s[i + 1] == sep) { sb.Append(sep); i++; continue; }
                sb.Append(c).Append(s[i + 1]); i++; continue;   // the other separator's escape, for the next split
            }
            // an escaped brace is text (ParsePart takes the '\' off), not the start or end of a field
            if (c == '\\' && i + 1 < s.Length && (s[i + 1] == '{' || s[i + 1] == '}')) { sb.Append(c).Append(s[i + 1]); i++; continue; }
            if (c == '{') depth++;
            else if (c == '}' && depth > 0) depth--;
            if (c == sep && depth == 0) { list.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(c);
        }
        list.Add(sb.ToString());
        return list;
    }

    private static Part ParsePart(string s)
    {
        var p = new Part();
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length && (s[i + 1] == '{' || s[i + 1] == '}' || s[i + 1] == '\\' || s[i + 1] == '|' || s[i + 1] == '+'))
            {
                sb.Append(s[i + 1]); i++; continue;
            }
            if (c == '{')
            {
                int close = s.IndexOf('}', i + 1);
                if (close > i)
                {
                    if (sb.Length > 0) { p.Pieces.Add(new Piece { Text = sb.ToString() }); sb.Clear(); }
                    string name = s.Substring(i + 1, close - i - 1).Trim();
                    bool opt = name.EndsWith("?");
                    if (opt) name = name.Substring(0, name.Length - 1).Trim();
                    if (name.Length > 0) { p.Pieces.Add(new Piece { Field = name, Optional = opt }); p.HasFields = true; }
                    i = close;
                    continue;
                }
            }
            sb.Append(c);
        }
        if (sb.Length > 0) p.Pieces.Add(new Piece { Text = sb.ToString() });
        return p;
    }

    private static readonly StringBuilder _seg = new StringBuilder(), _part = new StringBuilder();

    /// <summary>Writes the label's lines (kind = the segment's first field with a value) into the view's line list.</summary>
    internal void Render(LabelFields f, LabelLines lines)
    {
        foreach (List<Segment> row in Rows)
        {
            bool rowStarted = false;
            foreach (Segment seg in row)
            {
                _seg.Clear();
                string kind = null;
                Color col = default;
                bool anyField = false;
                foreach (Part part in seg.Parts)
                {
                    _part.Clear();
                    bool ok = true;
                    string partKind = null;
                    Color partCol = default;
                    foreach (Piece pc in part.Pieces)
                    {
                        if (pc.Field == null) { _part.Append(pc.Text); continue; }
                        if (f.TryGet(pc.Field, out string v, out Color c))
                        {
                            _part.Append(v);
                            if (partKind == null) { partKind = pc.Field; partCol = Colors.TryGetValue(pc.Field, out Color lc) ? lc : c; }
                        }
                        else if (!pc.Optional) { ok = false; break; }
                    }
                    if (!ok || (part.HasFields && partKind == null && !AllOptional(part))) continue;
                    if (part.HasFields && partKind != null) anyField = true;
                    string text = _part.ToString().Trim();
                    if (text.Length == 0) continue;
                    if (kind == null && partKind != null) { kind = partKind; col = partCol; }
                    if (_seg.Length > 0) _seg.Append(Join);
                    _seg.Append(text);
                }
                if (_seg.Length == 0 || (seg.HasFields && !anyField)) continue;
                string segText = _seg.ToString();
                if (!rowStarted) { lines.Add(kind ?? "text", (segText, col)); rowStarted = true; }
                else lines.Add(kind ?? "text", (Runner.Inline + Separator + segText, col));
            }
        }
    }

    private static bool AllOptional(Part p)
    {
        foreach (Piece pc in p.Pieces) if (pc.Field != null && !pc.Optional) return false;
        return true;
    }
}

/// <summary>
/// The label layouts: ours (<see cref="Defaults"/>), then SensorViewLayout.ini in Sensor View's folder and every ticked mod (first
/// in the load order wins; a section replaces the whole layout of that name), then code mods (SensorViewApi.SetLayout). A label
/// uses the layout named after its unit or weapon file ([Layout:wp_rkr_slava], * and ? allowed) if there is one, else its type's,
/// else the type it falls back to (ship / submarine / aircraft / ground -> unit, bomb / rocket -> missile).
/// </summary>
internal static class Layouts
{
    internal const string FileName = "SensorViewLayout.ini";

    private static readonly Dictionary<string, Layout> _byName = new Dictionary<string, Layout>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<(Regex match, Layout layout)> _wild = new List<(Regex, Layout)>();
    private static readonly Dictionary<string, string> _fromCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Func<ObjectBase, bool, string>> _providers = new Dictionary<string, Func<ObjectBase, bool, string>>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Layout> _forName = new Dictionary<string, Layout>(StringComparer.OrdinalIgnoreCase);
    private static bool _loaded;

    internal static readonly List<string> Files = new List<string>();

    private static readonly Dictionary<string, string> Parent = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ship"] = "unit", ["submarine"] = "unit", ["aircraft"] = "unit", ["helicopter"] = "aircraft", ["ground"] = "unit",
        ["bomb"] = "missile", ["rocket"] = "missile",
    };

    /// <summary>The layout for a label of this type ("unit", "missile" ...) on this object.</summary>
    internal static Layout For(string type, ObjectBase obj)
    {
        if (!_loaded) Load();
        string own = null;
        try
        {
            if (obj is WeaponBase w) own = w._ap?._ammunitionFileName;
            else if (!ReferenceEquals(obj, null) && obj != null) own = obj._obp?._objectIniName;
        }
        catch (Exception e) { Plugin.NoteOnce("layout-for", e); own = null; }
        if (own != null && (_byName.Count > 0 || _wild.Count > 0))
        {
            if (!_forName.TryGetValue(own, out Layout specific))
            {
                _byName.TryGetValue(own, out specific);
                if (specific == null) foreach (var (m, l) in _wild) if (m.IsMatch(own)) { specific = l; break; }
                if (_forName.Count > 2000) _forName.Clear();
                _forName[own] = specific;
            }
            if (specific != null) return specific;
        }
        for (string t = type; t != null; t = Parent.TryGetValue(t, out string p) ? p : null)
            if (_byName.TryGetValue(t, out Layout l)) return l;
        return _byName.TryGetValue("unit", out Layout u) ? u : null;
    }

    /// <summary>The layout of this name and no other (null: there is none).</summary>
    internal static Layout Named(string name)
    {
        if (!_loaded) Load();
        return _byName.TryGetValue(name, out Layout l) ? l : null;
    }

    internal static string Provided(string name, ObjectBase obj, bool insider)
    {
        if (_providers.Count == 0 || !_providers.TryGetValue(name, out var f)) return null;
        try { return f(obj, insider); }
        catch (Exception e)
        {
            _providers.Remove(name);
            Plugin.Log.LogError($"Sensor View label field '{name}' switched off after an error: {e}");
            return null;
        }
    }

    // ---- code mods ----

    internal static void RegisterField(string name, Func<ObjectBase, bool, string> value)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (value == null) _providers.Remove(name); else _providers[name] = value;
    }

    /// <summary>A whole layout from code: the section's lines ("Row = ..." ...), or null to take it back.</summary>
    internal static void SetLayout(string name, string body)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (body == null) _fromCode.Remove(name); else _fromCode[name] = body;
        Load();
    }

    // ---- reading ----

    internal static void Load()
    {
        _loaded = true;
        _byName.Clear();
        _wild.Clear();
        _forName.Clear();
        Read(Defaults, "Sensor View");
        Files.Clear();
        Files.AddRange(Exceptions.ModFiles(FileName));
        foreach (string f in Files)
        {
            try { Read(File.ReadAllText(f), f); }
            catch (Exception e) { Plugin.Log.LogWarning($"Could not read {f}: {e.Message}"); }
        }
        foreach (var kv in _fromCode)
        {
            try { Read("[Layout:" + kv.Key + "]\n" + kv.Value, "code"); }
            catch (Exception e) { Plugin.Log.LogWarning($"Layout '{kv.Key}' from a code mod not used: {e.Message}"); }
        }
        if (Files.Count > 0 || _fromCode.Count > 0)
            Plugin.Log.LogInfo($"Layouts: {_byName.Count + _wild.Count} ({string.Join(", ", Files)}{(_fromCode.Count > 0 ? ", code" : "")})");
    }

    private static void Read(string text, string source)
    {
        Layout cur = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[' && line.EndsWith("]"))
            {
                string head = line.Substring(1, line.Length - 2).Trim();
                cur = null;
                if (!head.StartsWith("Layout:", StringComparison.OrdinalIgnoreCase)) continue;
                cur = new Layout { Name = head.Substring(7).Trim(), Source = source };
                Store(cur);
                continue;
            }
            if (cur == null) continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
            try
            {
                if (key.Equals("Row", StringComparison.OrdinalIgnoreCase)) cur.AddRow(Tx.Unquote(value));
                else if (key.Equals("Separator", StringComparison.OrdinalIgnoreCase)) cur.Separator = Tx.Unquote(value);
                else if (key.Equals("Join", StringComparison.OrdinalIgnoreCase)) cur.Join = Tx.Unquote(value);
                else if (key.Equals("OffsetX", StringComparison.OrdinalIgnoreCase)) cur.OffsetX = Num(value);
                else if (key.Equals("OffsetY", StringComparison.OrdinalIgnoreCase)) cur.OffsetY = Num(value);
                else if (key.Equals("LineSpacing", StringComparison.OrdinalIgnoreCase)) cur.LineSpacing = Mathf.Clamp(Num(value), 6f, 60f);
                else if (key.StartsWith("Color.", StringComparison.OrdinalIgnoreCase)) cur.Colors[key.Substring(6).Trim()] = Rules.ParseColor(value);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Layout '{cur.Name}' ({source}): '{line}' not used: {e.Message}"); }
        }
    }

    private static float Num(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static void Store(Layout l)
    {
        if (l.Name.IndexOf('*') >= 0 || l.Name.IndexOf('?') >= 0)
        {
            _wild.RemoveAll(w => string.Equals(w.layout.Name, l.Name, StringComparison.OrdinalIgnoreCase));
            var re = new Regex("^" + Regex.Escape(l.Name).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            _wild.Insert(0, (re, l));   // the last read (the winning mod) is tried first
        }
        else _byName[l.Name] = l;
    }

    /// <summary>SensorViewLayout.template.ini: the format, every field per label type, and our own layouts as a starting point.</summary>
    internal static string WriteTemplate()
    {
        string path = Path.Combine(Plugin.ModDirectory, "SensorViewLayout.template.ini");
        File.WriteAllText(path, Defaults);
        return path;
    }

    /// <summary>Our own layouts - the same format a mod's SensorViewLayout.ini uses. Also written out as the template.</summary>
    internal const string Defaults = @"; Sensor View label layouts. Copy a section into a file named SensorViewLayout.ini (in Sensor View's folder, or in your mod's
; folder next to its _info.ini) and change it; a section there replaces ours of the same name. The first mod in the load order wins.
;
; Row = one row of the label, top to bottom (as many as you like; a row with nothing to show is left out)
;   |   splits a row into segments, drawn apart by Separator, each in its own colour
;   +   splits a segment into parts, glued by Join
;   {field}   a value; a part with a field that has no value right now is left out ({field?} = optional, never hides its part)
;   a segment with fields shows only if one of its fields does; plain text alone in a part always shows
;   \| \+ \{ \}   a literal | + { }
;   {self.path} / {target.path} / {Namespace.Type.Member.path}   any game value, as in [Rule:] sections (see SensorViewExceptions.ini)
; Separator = ""   ""   between segments (default three spaces)        Join = "" ""   between parts (default one space)
; OffsetX / OffsetY = pixels the label moves from its usual place (right of the symbol; + = right / down)
; LineSpacing = pixels from one row to the next (default 13)
; Color.<field> = colour of the segment that starts with that field (white red orange yellow green cyan blue purple grey radar
;   sonar seeker datalink warning, or r,g,b); default: the view's own (orange alerts, red warnings, the side's colour)
;
; Which layout a label uses: [Layout:<unit ini or ammunition file name>] if there is one (* and ? allowed, e.g. [Layout:wp_ss-n-*]),
; else its type: ship, submarine, aircraft (helicopter falls back to aircraft), ground - all falling back to unit; missile (bomb,
; rocket fall back to it), torpedo, failed (a weapon whose seeker or launch failed), compact (units and weapons with Etc / ""One stat
; per label line"" off), unguided, survivors, sonobuoy, mine, countermeasure, paratrooper, marker (end markers), towed (towed gear).
; Code mods can add fields (SensorViewApi.RegisterField) and layouts (SensorViewApi.SetLayout); words: SensorViewText.ini.
;
; Fields (each only while it has a value):
;   every label     name reaction (how far the selected unit's crew has got with a contact: a tick, seconds, wait)
;   unit            lost detected destroyed speed speed_kmh relspeed relspeed_kmh noise emission visible depth depth_m surfaced
;                   altitude altitude_m damage activesonar cavitating notching
;   missile         name lost detected speed speed_kmh relspeed relspeed_kmh altitude altitude_m impact phase seekeron guidance
;                   unknownguidance
;                   destroyed spoofed failure jammed wrecked damage targetlost flighttime flightdist
;   torpedo         name lost detected speed speed_kmh relspeed relspeed_kmh altitude altitude_m depth depth_m fuel fuel_km impact
;                   wire phase seekeron destroyed spoofed nolink failure jammed targetlost flighttime flightdist
;   failed          name speed speed_kmh relspeed relspeed_kmh failure
;   compact         name phase lost detected altitude altitude_m depth depth_m speed speed_kmh relspeed relspeed_kmh flighttime
;                   flightdist destroyed spoofed nolink runleft setdepth wrecked damage failure jammed onwire targetlost
;   unguided        name relspeed relspeed_kmh
;   survivors       name lost detected altitude depth speed destroyed
;   sonobuoy        name falling layer passive active life
;   mine            name depth depth_m
;   countermeasure / paratrooper   name
;   marker          count name reason
;   towed           name activesonar

[Layout:unit]
Row = {name} + ({lost}) + ({detected}) + {reaction}
Row = {destroyed}
Row = SPD: {speed}kts | RTS: {relspeed}kts
Row = Noise: {noise} dB | Emission: {emission} | {visible}
Row = Depth: {depth}ft + {surfaced}
Row = Alt: {altitude}ft
Row = Damage {damage}%
Row = {activesonar}
Row = {cavitating}
Row = {notching}

; the one-line labels of a map that shows every label (the whole ones above are for the selected unit, the one under the mouse, and where told to)
[Layout:short]
Row = {name} + {reaction} | {altitude}ft + {depth}ft
Separator = ""  ""

[Layout:shortweapon]
Row = {name} + {reaction} | {impact}
Separator = ""  ""

[Layout:missile]
Row = {name} + ({lost}) + ({detected}) + {reaction}
Row = SPD: {speed}kts | RTS: {relspeed}kts
Row = Alt: {altitude}ft
Row = Impact in {impact}
Row = {phase} + {seekeron}
Row = {guidance}
Row = {unknownguidance}
Row = t{flighttime}s + d{flightdist}nm
Row = {destroyed} + {spoofed} + {failure} + {jammed} + {wrecked} + Damage {damage}% + {targetlost}
Join = ""  ""

[Layout:torpedo]
Row = {name} + ({lost}) + ({detected}) + {reaction}
Row = SPD: {speed}kts | RTS: {relspeed}kts
Row = Alt: {altitude}ft | {depth}ft
Row = Fuel: {fuel}nm
Row = Impact in {impact}
Row = t{flighttime}s + d{flightdist}nm
Row = {wire} | {phase} + {seekeron} + {destroyed} + {spoofed} + {nolink} + {failure} + {jammed} + {targetlost}
Separator = "" ""

[Layout:failed]
Row = {name}
Row = SPD: {speed}kts | RTS: {relspeed}kts
Row = {failure}

[Layout:compact]
Row = {name} + {reaction} + {phase}
Row = {altitude}ft + {depth}ft deep + {speed}kt + t{flighttime}s + d{flightdist}nm + {destroyed} + {spoofed} + {nolink} + run {runleft}nm + set {setdepth}ft + {wrecked} + Damage {damage}% + {failure} + {jammed} + {onwire} + {targetlost} + ({lost}) + ({detected}) | RTS: {relspeed}kts

[Layout:unguided]
Row = {name}

[Layout:survivors]
Row = {name}
Row = {altitude}ft + {depth}ft deep + {speed}kt + {destroyed} + ({lost}) + ({detected})

[Layout:sonobuoy]
Row = {name}
Row = {falling} + {layer}
Row = Passive: {passive} nm | Active: {active} nm
Row = {life}
Separator = ""    ""

[Layout:mine]
Row = {name}
Row = {depth}ft deep

[Layout:countermeasure]
Row = {name}

[Layout:paratrooper]
Row = {name}

[Layout:marker]
Row = {count}x + {name}: + {reason}

[Layout:towed]
Row = {name}
Row = {activesonar}
";
}
