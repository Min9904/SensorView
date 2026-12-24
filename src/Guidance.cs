using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// [Guidance:name] sections of SensorViewExceptions.ini (any ticked mod's, ours, or SensorViewApi.SetException("Guidance", ...)):
/// a guidance type described without code (to-do 74 stage 4, user 2026-11-03: "if I don't maintain the mod and someone makes a mod
/// that support the mod about new guidance type"). A built-in module (SensorView.Guidance): it answers the truth questions and
/// shapes / filters the cones and links of the weapons a section matches, before the built-in rules. Keys (all optional but one match):
///   Weapon     = ammunition file name, * ? allowed
///   MidCourse  = the mid-course type: none, datalink, radiocommand, wire, satcom, or its index number (SATCOM = 4)
///   Seeker     = the seeker's guidance type (SemiActiveRadarHoming, ActiveRadarHoming, IRHoming ... as the game names them)
///   When       = a [Rule:] condition on the weapon (self.field ...)
///   Label      = the guidance line of its label ({path} values allowed), e.g. "SATCOM"
///   Tracking   = true / false: its seeker is tracking (false: no cone onto the target, the search cone instead)
///   Illuminator = none: no radar illuminates it (no illuminator beam for it)
///   Link       = none: no datalink / command line or command beam for it
///   Cone       = round | rect W H: its seeker cones' cross-section (W, H in cone radii: rect 1 0.4 = a flat pyramid)
///   Color      = its cones' and links' colour (as [Rule:] colours)
/// The first matching section (by name) wins. Matches are cached per weapon until the exceptions change.
/// </summary>
internal sealed class GuidanceRules : SensorViewModule
{
    private sealed class Rule
    {
        internal string Name;
        internal Regex Weapon;
        internal string MidCourse;
        internal int MidCourseIndex = -1;
        internal string Seeker;
        internal Rules.Cond When;
        internal List<(string literal, Rules.PathExpr path)> Label;
        internal bool? Tracking;
        internal bool NoIlluminator, NoLink;
        internal Vector2[] Cone;
        internal Color? Col;
    }

    private static readonly List<Rule> _rules = new List<Rule>();
    private static int _version = -1;
    private static readonly Dictionary<WeaponBase, Rule> _match = new Dictionary<WeaponBase, Rule>();
    private static readonly Rule None = new Rule();

    public override string Name => "Sensor View guidance types ([Guidance:] sections)";
    public override string Description => "Guidance types described in SensorViewExceptions.ini [Guidance:name] sections.";

    private static void Ensure()
    {
        if (_version == Exceptions.Version) return;
        _version = Exceptions.Version;
        _rules.Clear();
        _match.Clear();
        var sections = Exceptions.Sections("Guidance");
        sections.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (var (name, keys) in sections)
        {
            try { _rules.Add(Parse(name, keys)); }
            catch (Exception e) { Plugin.Log.LogWarning($"Guidance '{name}' not used: {e.Message}"); }
        }
        if (_rules.Count > 0) Plugin.Log.LogInfo($"Guidance types: {_rules.Count} ({string.Join(", ", _rules.ConvertAll(r => r.Name))})");
    }

    private static Rule Parse(string name, IReadOnlyDictionary<string, string> k)
    {
        string Get(string key) => k.TryGetValue(key, out string v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        var r = new Rule { Name = name };
        if (Get("weapon") is string w) r.Weapon = Rules.Wildcard(w);
        if (Get("midcourse") is string mc)
        {
            if (int.TryParse(mc, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)) r.MidCourseIndex = idx;
            else r.MidCourse = mc.ToLowerInvariant();
        }
        if (Get("seeker") is string sk) r.Seeker = sk;
        if (Get("when") is string when) r.When = Rules.ParseCond(when);
        if (r.Weapon == null && r.MidCourse == null && r.MidCourseIndex < 0 && r.Seeker == null && r.When == null)
            throw new Exception("needs Weapon, MidCourse, Seeker or When");
        if (Get("label") is string label) r.Label = Rules.Template(label);
        if (Get("tracking") is string tr) r.Tracking = Tx.IsTrue(tr);
        r.NoIlluminator = string.Equals(Get("illuminator"), "none", StringComparison.OrdinalIgnoreCase);
        r.NoLink = string.Equals(Get("link"), "none", StringComparison.OrdinalIgnoreCase);
        if (Get("cone") is string cone)
        {
            string[] p = cone.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (p[0].Equals("rect", StringComparison.OrdinalIgnoreCase) && p.Length >= 3)
                r.Cone = SensorViewApi.Rectangle(float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
            else if (!p[0].Equals("round", StringComparison.OrdinalIgnoreCase)) throw new Exception("Cone must be round or rect W H");
        }
        if (Get("color") is string c) r.Col = Rules.ParseColor(c);
        return r;
    }

    /// <summary>The section that describes this weapon, or null.</summary>
    private static Rule For(WeaponBase w)
    {
        if (w == null || w._ap == null) return null;
        Ensure();
        if (_rules.Count == 0) return null;
        if (!_match.TryGetValue(w, out Rule hit))
        {
            hit = None;
            bool when = false;   // a rule with a When was tried: its answer can change in flight
            foreach (Rule r in _rules)
            {
                if (r.When != null) when = true;
                if (Matches(r, w)) { hit = r; break; }
            }
            if (_match.Count > 1000) _match.Clear();
            // cache only an answer no When condition took part in: a When that failed now may hold later in flight, and must be
            // asked again (bug list 2026-11-12 #30: "no rule" was cached after a When missed, so the rule never applied)
            if (!when) _match[w] = hit;
        }
        return hit == None ? null : hit;
    }

    private static bool Matches(Rule r, WeaponBase w)
    {
        AmmunitionParameters ap = w._ap;
        if (r.Weapon != null && (ap._ammunitionFileName == null || !r.Weapon.IsMatch(ap._ammunitionFileName))) return false;
        var mcc = ap._midCourseCorrection;
        if (r.MidCourseIndex >= 0 && (mcc == null || mcc.Index != r.MidCourseIndex)) return false;
        if (r.MidCourse != null)
        {
            bool ok;
            switch (r.MidCourse)
            {
                case "none": ok = mcc == null || mcc.IsNone; break;
                case "datalink": ok = mcc != null && mcc.IsDatalink; break;
                case "radiocommand": case "command": ok = mcc != null && mcc.IsRadioCommand; break;
                case "wire": ok = mcc != null && mcc.IsWireGuided; break;
                default: ok = mcc != null && mcc.GetType().Name.IndexOf(r.MidCourse, StringComparison.OrdinalIgnoreCase) >= 0; break;
            }
            if (!ok) return false;
        }
        if (r.Seeker != null && !string.Equals(ap._guidanceType.ToString(), r.Seeker, StringComparison.OrdinalIgnoreCase)) return false;
        if (r.When != null)
        {
            try { if (!Rules.Holds(r.When, w)) return false; }
            catch (Exception e) { Plugin.NoteOnce("guidance-when", e); return false; }
        }
        return true;
    }

    // ---- the answers ----

    public override string GuidanceState(WeaponBase weapon)
    {
        Rule r = For(weapon);
        return r?.Label == null ? null : Rules.Format(r.Label, weapon);
    }

    public override bool? SeekerTracking(WeaponBase weapon) => For(weapon)?.Tracking;

    public override bool? Illuminator(WeaponBase missile, out SensorSystemRadar radar, out ObjectBase target)
    {
        radar = null;
        target = null;
        return For(missile) is Rule r && r.NoIlluminator ? false : (bool?)null;
    }

    public override bool? IsLighting(SensorSystemRadar radar, ObjectBase target)
    {
        // a radar lights a target for a weapon of a "no illuminator" type only if another weapon needs it: answered only when every
        // missile it guides at that target is of such a type
        if (radar?._associatedWeapons == null || radar._associatedWeapons.Count == 0) return null;
        bool any = false;
        foreach (ObjectBase o in radar._associatedWeapons)
        {
            if (!(o is WeaponBase w) || w.CurrentIntendedTargetObject != target) continue;
            if (!(For(w) is Rule r) || !r.NoIlluminator) return null;
            any = true;
        }
        return any ? false : (bool?)null;
    }

    public override void FilterShape(SensorViewShape shape)
    {
        if (!(For(shape.Weapon) is Rule r)) return;
        if (r.NoLink && (shape.Kind == SensorViewShapeKind.Datalink || shape.Kind == SensorViewShapeKind.RadioCommand || shape.Kind == SensorViewShapeKind.Wire || shape.Kind == SensorViewShapeKind.CommandBeam))
        {
            shape.Hidden = true;
            return;
        }
        if (r.Col is Color c) shape.Color = c;
    }

    public override Vector2[] CrossSection(SensorViewShape shape)
    {
        if (shape.Kind != SensorViewShapeKind.TrackingCone && shape.Kind != SensorViewShapeKind.SearchCone && shape.Kind != SensorViewShapeKind.ReceiveCone)
            return null;
        return For(shape.Weapon)?.Cone;
    }

    public override void OnEvent(SensorViewEvent e)
    {
        if (e.Kind == SensorViewEventKind.MissionEnd) _match.Clear();
    }
}
