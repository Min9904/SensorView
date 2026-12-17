using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// [Rule:name] sections of SensorViewExceptions.ini (any ticked mod's file, ours, or SensorViewApi.SetException("Rule", ...)): new
/// label lines and shapes without code, run as a built-in extension. Keys:
///   Weapon = ammunition file name, * and ? allowed        (or)   Unit = unit ini name        - which things the rule is for
///   When   = condition (optional; see below)
///   Label  = text added to the label; {path} puts a value in
///   Draw   = ring R | cone L H | line PATH | dashed PATH    - a shape at the thing (R, L in nm, H half-angle in degrees;
///            PATH = something with a position: target, a Vector3 / GeoPosition / unit field)
///   Color  = white, red, orange, yellow, green, cyan, blue, purple, grey, radar, sonar, seeker, datalink, warning, or r,g,b (0-1 or 0-255)
///   Opacity = 0..1 (lines and cones)
///   FairMode = true   also for things of other sides in fair mode (default: only your own side, or with Show all units on)
/// Paths: self.field.field (the weapon or unit; private fields too), target.field (its commanded target), or a static member of any
/// loaded type, Namespace.Type.Member.field... A table keyed by the thing on the way (a mod's ConditionalWeakTable / Dictionary of
/// missiles, e.g. ResoluteUpgrade.Combat.PikeAfterburner71.States) is looked up for it automatically. Conditions: PATH (true / non-zero
/// / non-empty), !PATH, or PATH == / != / &gt; / &lt; / &gt;= / &lt;= value (numbers, enum names, text). A path that does not resolve
/// gives nothing (the rule just does not apply); a rule that throws is switched off with a log line.
/// </summary>
internal sealed class Rules : ISensorViewExtension
{
    private sealed class Rule
    {
        internal string Name;
        internal Regex Weapon, Unit;
        internal Cond When;
        internal string Label;
        internal List<(string literal, PathExpr path)> LabelParts;
        internal Color Col;
        internal float Opacity = 0.6f;
        internal string DrawKind;   // ring / cone / line / dashed
        internal float A, B;
        internal PathExpr DrawPath;
        internal bool Fair, Off;
        // label changes (2026-11-03): Rename, Replace.<kind>, Hide, LabelColor, Color.<kind>, Position
        internal List<(string literal, PathExpr path)> RenameParts;
        internal List<(string kind, List<(string literal, PathExpr path)> parts)> Replaces;
        internal string[] Hides;
        internal Color? LabelColor;
        internal List<(string kind, Color col)> KindColors;
        internal string After;      // Position: null = bottom, "name" = top (after the name row), else after that kind's row
        internal bool EditsLabel => Label != null || RenameParts != null || Replaces != null || Hides != null || LabelColor != null || KindColors != null;
    }

    internal sealed class Cond
    {
        internal PathExpr Path;
        internal bool Not;
        internal string Op;
        internal string Value;
    }

    internal sealed class PathExpr
    {
        internal string Text;
        internal int Root;           // 0 self, 1 target, 2 static
        internal MemberInfo Static;
        internal string[] Steps;
    }

    private static readonly List<Rule> _rules = new List<Rule>();
    private static int _version = -1;
    private static readonly Dictionary<(Type, string), MemberInfo> _members = new Dictionary<(Type, string), MemberInfo>();

    internal static bool Any { get { Ensure(); return _rules.Count > 0; } }

    public void Label(SensorViewLabel label)
    {
        Ensure();
        foreach (Rule r in _rules)
        {
            if (r.Off || !r.EditsLabel || !(label.Insider || r.Fair) || !Matches(r, label.Object)) continue;
            Guard(r, () =>
            {
                ObjectBase o = label.Object;
                if (!Holds(r.When, o)) return;
                if (r.Hides != null) foreach (string k in r.Hides) label.Hide(k);
                if (r.RenameParts != null) label.Rename(Format(r.RenameParts, o));
                if (r.Replaces != null) foreach (var (k, parts) in r.Replaces) label.Replace(k, Format(parts, o));
                if (r.LabelColor is Color all) label.ColorAll(all);
                if (r.KindColors != null) foreach (var (k, c) in r.KindColors) label.SetColor(k, c);
                if (r.Label == null) return;
                string text = Format(r.LabelParts, o);
                if (string.IsNullOrEmpty(text)) return;
                int at = r.After == null ? -1 : label.Find(r.After);
                if (at < 0) label.Add(text, r.Col);
                else label.Insert(at + 1, text, r.Col);   // Insert moves past the rest of that row
            });
        }
    }

    public void Draw(SensorViewCanvas canvas)
    {
        Ensure();
        if (_rules.Count == 0) return;
        for (int i = 0; i < canvas.Count; i++)
        {
            ObjectBase obj = canvas.ObjectAt(i);
            if (obj == null || canvas.DeadAt(i)) continue;
            Vector3 at = canvas.PositionAt(i);
            bool insider = canvas.InsiderAt(i);
            foreach (Rule r in _rules)
            {
                if (r.Off || r.DrawKind == null || !(insider || r.Fair) || !Matches(r, obj)) continue;
                Guard(r, () =>
                {
                    if (!Holds(r.When, obj)) return;
                    Color col = r.Col == default ? Style.Seeker : r.Col;
                    switch (r.DrawKind)
                    {
                        case "ring":
                            canvas.Ring(at, r.A, col, r.Opacity);
                            break;
                        case "cone":
                            Vector3 fwd = obj.transform.forward;
                            float len = r.A * canvas.UnitsPerNm;
                            canvas.Cone(at, 0f, at + fwd * len, r.A * Mathf.Tan(Mathf.Clamp(r.B, 0.1f, 89f) * Mathf.Deg2Rad), col, r.Opacity);
                            break;
                        case "line":
                        case "dashed":
                            if (!PositionOf(Eval(r.DrawPath, obj), out Vector3 to)) return;
                            if (r.DrawKind == "line") canvas.Line(at, to, col, r.Opacity);
                            else canvas.Dashed(at, to, col, r.Opacity);
                            break;
                    }
                });
            }
        }
    }

    private static void Guard(Rule r, Action a)
    {
        try { a(); }
        catch (Exception e)
        {
            r.Off = true;
            Plugin.Log.LogWarning($"Rule '{r.Name}' switched off after an error: {e.Message}");
        }
    }

    // ---- reading the rules -------------------------------------------------------------------------------------------------------

    private static void Ensure()
    {
        if (_version == Exceptions.Version) return;
        _version = Exceptions.Version;
        _rules.Clear();
        foreach (var (name, keys) in Exceptions.Sections("Rule"))
        {
            try
            {
                Rule r = Parse(name, keys);
                if (r != null) _rules.Add(r);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Rule '{name}' not used: {e.Message}"); }
        }
        if (_rules.Count > 0) Plugin.Log.LogInfo($"Rules: {_rules.Count} ({string.Join(", ", _rules.ConvertAll(r => r.Name))})");
    }

    private static Rule Parse(string name, IReadOnlyDictionary<string, string> k)
    {
        string Get(string key) => k.TryGetValue(key, out string v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        var r = new Rule { Name = name };
        if (Get("weapon") is string w) r.Weapon = Wildcard(w);
        if (Get("unit") is string u) r.Unit = Wildcard(u);
        if (r.Weapon == null && r.Unit == null) throw new Exception("needs Weapon = or Unit =");
        if (Get("when") is string when) r.When = ParseCond(when);
        if (Get("label") is string label)
        {
            r.Label = label;
            r.LabelParts = Template(label);
        }
        if (Get("rename") is string rename) r.RenameParts = Template(rename);
        if (Get("hide") is string hide)
            r.Hides = hide.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (Get("labelcolor") is string lc) r.LabelColor = ParseColor(lc);
        if (Get("position") is string position)
        {
            string ps = position.Trim().ToLowerInvariant();
            if (ps == "top") r.After = "name";
            else if (ps.StartsWith("after ")) r.After = ps.Substring(6).Trim();
            else if (ps != "bottom") throw new Exception("Position must be top, bottom or after <kind>");
        }
        foreach (var kv in k)
        {
            if (string.IsNullOrWhiteSpace(kv.Value)) continue;
            if (kv.Key.StartsWith("replace.", StringComparison.Ordinal))
                (r.Replaces ??= new List<(string, List<(string, PathExpr)>)>()).Add((kv.Key.Substring(8), Template(kv.Value.Trim())));
            else if (kv.Key.StartsWith("color.", StringComparison.Ordinal))
                (r.KindColors ??= new List<(string, Color)>()).Add((kv.Key.Substring(6), ParseColor(kv.Value)));
        }
        if (Get("color") is string c) r.Col = ParseColor(c);
        if (Get("opacity") is string o && float.TryParse(o, NumberStyles.Float, CultureInfo.InvariantCulture, out float op)) r.Opacity = Mathf.Clamp01(op);
        if (Get("fairmode") is string f) r.Fair = f.Equals("true", StringComparison.OrdinalIgnoreCase) || f == "1" || f.Equals("yes", StringComparison.OrdinalIgnoreCase);
        if (Get("draw") is string d)
        {
            string[] parts = d.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            r.DrawKind = parts[0].ToLowerInvariant();
            float Num(int i) => parts.Length > i && float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : throw new Exception($"Draw {r.DrawKind}: number {i} missing");
            switch (r.DrawKind)
            {
                case "ring": r.A = Num(1); break;
                case "cone": r.A = Num(1); r.B = Num(2); break;
                case "line":
                case "dashed":
                    if (parts.Length < 2) throw new Exception($"Draw {r.DrawKind}: where to? (e.g. target)");
                    r.DrawPath = ParsePath(parts[1]);
                    break;
                default: throw new Exception("Draw must be ring, cone, line or dashed");
            }
        }
        if (!r.EditsLabel && r.DrawKind == null) throw new Exception("needs Label, Rename, Replace.<kind>, Hide, LabelColor, Color.<kind> or Draw");
        return r;
    }

    internal static Regex Wildcard(string pattern) =>
        new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Cond ParseCond(string s)
    {
        var c = new Cond();
        Match m = Regex.Match(s, @"^\s*(!?)\s*([^=!<>\s]+)\s*(==|!=|>=|<=|>|<)?\s*(.*?)\s*$");
        if (!m.Success) throw new Exception("When: cannot read " + s);
        c.Not = m.Groups[1].Value == "!";
        c.Path = ParsePath(m.Groups[2].Value);
        if (m.Groups[3].Success && m.Groups[3].Value.Length > 0) { c.Op = m.Groups[3].Value; c.Value = m.Groups[4].Value; }
        return c;
    }

    private static PathExpr ParsePath(string text)
    {
        string[] parts = text.Split('.');
        var p = new PathExpr { Text = text };
        string head = parts[0].ToLowerInvariant();
        if (head == "self" || head == "weapon" || head == "unit") { p.Root = 0; p.Steps = parts[1..]; return p; }
        if (head == "target") { p.Root = 1; p.Steps = parts[1..]; return p; }
        // a static member: the longest leading name that is a loaded type, then its member
        for (int n = parts.Length - 1; n >= 1; n--)
        {
            Type t = AccessTools.TypeByName(string.Join(".", parts, 0, n));
            if (t == null) continue;
            MemberInfo mi = (MemberInfo)AccessTools.Field(t, parts[n]) ?? AccessTools.Property(t, parts[n]);
            if (mi == null) throw new Exception($"{t.FullName} has no member {parts[n]}");
            p.Root = 2;
            p.Static = mi;
            p.Steps = parts[(n + 1)..];
            return p;
        }
        // not loaded (that mod is not ticked, or it renamed the type): the rule simply never applies
        p.Root = -1;
        Plugin.Log.LogInfo($"Rules: '{text}' names no loaded type - its rule will not apply");
        return p;
    }

    internal static Color ParseColor(string s)
    {
        switch (s.Trim().ToLowerInvariant())
        {
            case "white": return Color.white;
            case "red": return new Color(1f, 0.3f, 0.3f);
            case "orange": return new Color(1f, 0.6f, 0.15f);
            case "yellow": return new Color(1f, 0.92f, 0.3f);
            case "green": return new Color(0.35f, 0.95f, 0.45f);
            case "cyan": return new Color(0.35f, 0.9f, 1f);
            case "blue": return new Color(0.4f, 0.6f, 1f);
            case "purple": return new Color(0.8f, 0.45f, 1f);
            case "grey": case "gray": return new Color(0.65f, 0.68f, 0.7f);
            case "radar": return Style.Radar;
            case "sonar": return Style.Sonar;
            case "seeker": return Style.Seeker;
            case "datalink": return Style.Datalink;
            case "radiocommand": case "radio": return Style.RadioCommand;
            case "warning": return Style.Warning;
        }
        string[] n = s.Split(',');
        if (n.Length >= 3)
        {
            float[] v = new float[4] { 0f, 0f, 0f, 1f };
            for (int i = 0; i < Math.Min(4, n.Length); i++) v[i] = float.Parse(n[i].Trim(), CultureInfo.InvariantCulture);
            bool bytes = v[0] > 1f || v[1] > 1f || v[2] > 1f;
            return bytes ? new Color(v[0] / 255f, v[1] / 255f, v[2] / 255f, v.Length > 3 && n.Length > 3 ? v[3] / 255f : 1f) : new Color(v[0], v[1], v[2], v[3]);
        }
        throw new Exception("Color: unknown " + s);
    }

    // ---- evaluating ----------------------------------------------------------------------------------------------------------------

    private static bool Matches(Rule r, ObjectBase obj)
    {
        if (obj == null) return false;
        if (r.Weapon != null && obj is WeaponBase wb && wb._ap != null && wb._ap._ammunitionFileName != null && r.Weapon.IsMatch(wb._ap._ammunitionFileName)) return true;
        if (r.Unit != null && !(obj is WeaponBase) && obj._obp?._objectIniName != null && r.Unit.IsMatch(obj._obp._objectIniName)) return true;
        return false;
    }

    internal static bool Holds(Cond c, ObjectBase self)
    {
        if (c == null) return true;
        object v = Eval(c.Path, self);
        bool result;
        if (c.Op == null) result = Truthy(v);
        else if (v == null)
        {
            // a path that does not resolve (no target, a mod not loaded): the rule does not apply - only "PATH == null" written out
            // holds then (code read 2026-12-15 D2: it was compared as the text "null", so "> 5" and "!= 5" came out true)
            result = c.Op == "==" && string.Equals(c.Value, "null", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            int cmp;
            if (v != null && double.TryParse(c.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double want) && TryNumber(v, out double have))
                cmp = have.CompareTo(want);
            else cmp = string.Compare(v?.ToString() ?? "null", c.Value, StringComparison.OrdinalIgnoreCase);
            switch (c.Op)
            {
                case "==": result = cmp == 0; break;
                case "!=": result = cmp != 0; break;
                case ">": result = cmp > 0; break;
                case "<": result = cmp < 0; break;
                case ">=": result = cmp >= 0; break;
                default: result = cmp <= 0; break;
            }
        }
        return c.Not ? !result : result;
    }

    private static readonly Dictionary<string, PathExpr> _paths = new Dictionary<string, PathExpr>(StringComparer.Ordinal);

    /// <summary>
    /// A game value as label text for a layout's {self.path} / {target.path} / {Type.Member.path} field: null when it does not
    /// resolve (the field is then just empty). A path that cannot be read at all is remembered as empty, with one log line.
    /// </summary>
    internal static string PathText(string path, ObjectBase self)
    {
        if (!_paths.TryGetValue(path, out PathExpr p))
        {
            try { p = ParsePath(path); }
            catch (Exception e) { Plugin.LogOnce("layout-path-" + path, e); p = null; }
            if (_paths.Count > 500) _paths.Clear();
            _paths[path] = p;
        }
        if (p == null) return null;
        object v;
        try { v = Eval(p, self); }
        catch (Exception e) { Plugin.LogOnce("layout-eval-" + path, e); return null; }
        switch (v)
        {
            case null: return null;
            case bool b: return b ? "yes" : "no";
            case float f: return f.ToString("0.#", CultureInfo.InvariantCulture);
            case double d: return d.ToString("0.#", CultureInfo.InvariantCulture);
            case ObjectBase o: return o.ClassNameShort;
            default: return v.ToString();
        }
    }

    /// <summary>"stage {self._flightStage}" -> literal and {path} parts.</summary>
    internal static List<(string literal, PathExpr path)> Template(string text)
    {
        var parts = new List<(string, PathExpr)>();
        int pos = 0;
        foreach (Match m in Regex.Matches(text, @"\{([^{}]+)\}"))
        {
            parts.Add((text.Substring(pos, m.Index - pos), null));
            parts.Add((null, ParsePath(m.Groups[1].Value.Trim())));
            pos = m.Index + m.Length;
        }
        parts.Add((text.Substring(pos), null));
        return parts;
    }

    internal static string Format(List<(string literal, PathExpr path)> parts, ObjectBase self)
    {
        if (parts.Count == 1) return parts[0].literal;
        var sb = new System.Text.StringBuilder();
        foreach (var (literal, path) in parts)
        {
            if (literal != null) { sb.Append(literal); continue; }
            object v = Eval(path, self);
            switch (v)
            {
                case null: sb.Append("-"); break;
                case bool b: sb.Append(b ? "yes" : "no"); break;
                case float f: sb.Append(f.ToString("0.#", CultureInfo.InvariantCulture)); break;
                case double d: sb.Append(d.ToString("0.#", CultureInfo.InvariantCulture)); break;
                case ObjectBase o: sb.Append(o.ClassNameShort); break;
                default: sb.Append(v); break;
            }
        }
        return sb.ToString();
    }

    private static bool Truthy(object v)
    {
        switch (v)
        {
            case null: return false;
            case bool b: return b;
            case string s: return s.Length > 0;
            case UnityEngine.Object u: return u != null;
        }
        if (TryNumber(v, out double d)) return d != 0.0;
        return true;
    }

    private static bool TryNumber(object v, out double d)
    {
        switch (v)
        {
            case float f: d = f; return true;
            case double x: d = x; return true;
            case int i: d = i; return true;
            case long l: d = l; return true;
            case uint ui: d = ui; return true;
            case short sh: d = sh; return true;
            case byte by: d = by; return true;
        }
        d = 0;
        return false;
    }

    private static bool PositionOf(object v, out Vector3 pos)
    {
        switch (v)
        {
            case Vector3 p: pos = p; return true;
            case GeoPosition g when !double.IsNaN(g._latitude): pos = g.ToUnity(); return true;
            case ObjectBase o when o != null && o.transform != null: pos = o.transform.position; return true;
            case Component c when c != null: pos = c.transform.position; return true;
            case GameObject go when go != null: pos = go.transform.position; return true;
        }
        pos = default;
        return false;
    }

    private static object Eval(PathExpr p, ObjectBase self)
    {
        if (p == null || p.Root < 0) return null;
        object cur;
        switch (p.Root)
        {
            case 0: cur = self; break;
            case 1: cur = (self as WeaponBase)?.CurrentIntendedTargetObject; break;
            default: cur = Read(p.Static, null); break;
        }
        foreach (string step in p.Steps)
        {
            cur = Lookup(cur, self);
            if (cur == null) return null;
            cur = Member(cur, step);
        }
        return Lookup(cur, self);
    }

    /// <summary>A table keyed by the thing (ConditionalWeakTable or a dictionary): its entry for the thing, else the value itself.</summary>
    private static object Lookup(object v, ObjectBase self)
    {
        if (v == null || self == null) return v;
        Type t = v.GetType();
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ConditionalWeakTable<,>))
        {
            Type key = t.GetGenericArguments()[0];
            if (!key.IsInstanceOfType(self)) return null;
            var args = new object[] { self, null };
            return (bool)t.GetMethod("TryGetValue").Invoke(v, args) ? args[1] : null;
        }
        if (v is IDictionary d && t.IsGenericType && t.GetGenericArguments()[0].IsInstanceOfType(self))
            return d.Contains(self) ? d[self] : null;
        return v;
    }

    private static object Member(object obj, string name)
    {
        Type t = obj.GetType();
        if (!_members.TryGetValue((t, name), out MemberInfo mi))
        {
            mi = (MemberInfo)AccessTools.Field(t, name) ?? AccessTools.Property(t, name);
            _members[(t, name)] = mi;
        }
        if (mi == null) return null;
        object v = Read(mi, obj);
        // the game's reactive properties (IsOn, ConnectionLost ...): their value
        if (v != null && v.GetType().Name.StartsWith("ReactiveProperty", StringComparison.Ordinal))
            v = v.GetType().GetProperty("Value")?.GetValue(v);
        return v;
    }

    private static object Read(MemberInfo mi, object obj)
    {
        switch (mi)
        {
            case FieldInfo f: return f.GetValue(obj);
            case PropertyInfo p: return p.GetIndexParameters().Length == 0 ? p.GetValue(obj) : null;
        }
        return null;
    }
}
