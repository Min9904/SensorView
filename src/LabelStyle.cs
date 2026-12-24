using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The label styles of 2026-12-23, worked out with the user in tools/LabelViewer (page.html draws the same labels; keep the two alike):
///  - Labels: words; Symbols: LabelSymbols and units; SymbolsOnly: symbols, no units. The state (Terminal, Loft ...) is a word in all three, so one the
///    game adds later still shows.
///  - 4 rows: name / speeds / other numbers / State | Status; 3 rows: name / numbers / State | Status; 2 rows: name State | Status / numbers.
///  - Status is a stack: what guides it (DL, RC, Wire; IOG only while there is no link), its seeker by kind, TRK once that has found something, then what is
///    wrong, in red. Every word has one symbol; what has none stands there as its word.
///  - Out of action (failed, wrecked, destroyed): X name, the reason under the name, nothing else. Unguided weapons: the name. A lost track: "name ()".
/// Classic (its own switch in Developer cut since 2026-12-24, for the view and the map) is the layouts of Layout.cs; a layout of a mod or of the user's own file goes before any style. The values come from LabelFields, so
/// what fair and strict fair hide stays hidden.
/// </summary>
internal static class LabelStyle
{
    internal enum Mode { Classic, Labels, Symbols, SymbolsOnly }
    internal enum RowCount { Two, Three, Four }
    internal enum SpeedKind { Speed, Relative, Both }

    internal struct Of
    {
        internal ObjectBase Obj;
        internal WeaponBase Weapon;         // null: a unit
        internal string Type;               // Runner's label type
        internal bool Live, Dead, Insider, Failed, States;
        internal Color Colour;              // the label's own
    }

    internal static Mode Now => M.ClassicLabels == null || M.ClassicLabels.Value ? Mode.Classic : Over ?? (Mode)((int)M.LabelStyle.Value + 1);
    /// <summary>While a map's labels are written: its own style (SensorViewCameraView.LabelStyle).</summary>
    internal static Mode? Over;
    // (while a map's labels are written: the rows and speed it has of its own)
    private static SpeedKind Speeds => Over != null && Views.StyleSpeed >= 0 && Views.StyleSpeed <= 2 ? (SpeedKind)Views.StyleSpeed : M.LabelSpeed.Value;
    private static RowCount Rows => Over != null && Views.StyleRows >= 2 && Views.StyleRows <= 4 ? (RowCount)(Views.StyleRows - 2) : M.LabelRows.Value;
    internal static bool Relative => Now != Mode.Classic && Speeds != SpeedKind.Speed;

    /// <summary>Rows a pixel further apart than letters need: symbols are taller.</summary>
    internal static readonly Layout Spacing = new Layout { Name = "style", Source = "Sensor View", LineSpacing = 14f };

    /// <summary>This label is drawn in a style, not by its layout.</summary>
    internal static bool Takes(string type, Layout layout)
    {
        if (Now == Mode.Classic || layout != null && layout.Source != "Sensor View") return false;
        switch (type)
        {
            case "ship": case "submarine": case "aircraft": case "helicopter": case "ground": case "unit":
            case "missile": case "bomb": case "rocket": case "torpedo": case "failed": case "unguided": return true;
            default: return false;          // compact, survivors, buoys, mines, decoys ...: as they were
        }
    }

    // ---- the pieces ----

    private struct Bit { internal string Kind, Text; internal Color Col; internal bool Guide; }

    private static readonly List<Bit> _numbers = new List<Bit>(), _status = new List<Bit>();
    private static bool _words, _bare;

    private static string Sym(char symbol, string number) => symbol + number;

    private static void Number(string kind, char symbol, string withUnit, string bare, string word, Color col) =>
        _numbers.Add(new Bit { Kind = kind, Text = _words ? word + withUnit : Sym(symbol, _bare ? bare : withUnit), Col = col });

    private static void Say(string kind, char symbol, string word, Color col = default, bool guide = false) =>
        _status.Add(new Bit { Kind = kind, Text = _words ? word : symbol.ToString(), Col = col, Guide = guide });

    /// <summary>A number of the game's units with no unit beside it: turned into the shown units here (Units.Convert goes by the unit's word).</summary>
    private static string Bare(string value, Units.Q q)
    {
        float f = Units.Factor(q);
        return f == 1f || !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? value : (v * f).ToString("F0", CultureInfo.InvariantCulture);
    }

    private static string Clock(float seconds)
    {
        int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }

    private static readonly Regex _watts = new Regex(@"\s*([pnuµμmkMG]?)W$", RegexOptions.CultureInvariant);

    /// <summary>Returns how many numbers stand in the second of four rows.</summary>
    private static int Numbers(LabelFields f)
    {
        _numbers.Clear();
        SpeedKind kind = Speeds;
        bool speed = f.TryGet("speed", out string v, out Color c), rel = f.TryGet("relspeed", out string r, out Color rc) && kind != SpeedKind.Speed;
        // (the selected unit has no speed relative to itself: its own then)
        bool own = speed && (kind != SpeedKind.Relative || !rel);
        if (own) Number("speed", LabelSymbols.Speed, v + "kts", Bare(v, Units.Q.Speed), "SPD: ", c);
        if (rel) Number("relspeed", LabelSymbols.Relspeed, r + "kts", Bare(r, Units.Q.Speed), "RTS: ", rc);
        int cut = own && rel ? 2 : -1;
        if (f.TryGet("altitude", out v, out c)) Number("altitude", LabelSymbols.Altitude, v + "ft", Bare(v, Units.Q.Height), "", c);
        if (!f.Has("surfaced") && f.TryGet("depth", out v, out c)) Number("depth", LabelSymbols.Depth, v + "ft", Bare(v, Units.Q.Height), "", c);
        if (f.TryGet("impact", out v, out c) && v != S.EtaUnsure.T) { v = Clock(Runner.LastEta); Number("impact", LabelSymbols.Impact, v, v, "", c); }
        if (cut < 0) cut = _numbers.Count;
        bool ping = f.Has("activesonar");
        if (f.TryGet("noise", out v, out c))
        {
            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float db)) v = db.ToString("F0", CultureInfo.InvariantCulture);
            Number("noise", ping ? LabelSymbols.Activesonar : LabelSymbols.Noise, v + " dB", v, "", ping ? Style.Alert : c);
        }
        else if (ping) _numbers.Add(new Bit { Kind = "activesonar", Text = LabelSymbols.Activesonar.ToString(), Col = Style.Alert });   // (heard pinging, no noise level)
        if (f.TryGet("emission", out v, out c)) Number("emission", LabelSymbols.Emission, v, _watts.Replace(v, "$1"), "", c);
        return cut;
    }

    // ---- state ----

    private static (string text, Color col) State(LabelFields f, in Of o)
    {
        if (f.Has("surfaced")) return ("surfaced", Style.Surfaced);
        if (o.Weapon == null || !o.States || !o.Insider) return (null, default);
        // (a paler shade of the label's colour, so it stands apart from the name)
        Color pale = Color.Lerp(o.Colour, Color.white, 0.5f);
        pale.a = 1f;
        var stage = o.Weapon._flightStage;
        if (o.Weapon is Torpedo t && f.Has("targetlost") && stage == WeaponBase.FlightStage.TerminalApproach) return (null, default);
        string text = f.TryGet("phase", out string p, out _) ? p : null;
        if (o.Weapon is Torpedo blind && NoSeeker(blind) && !Scene.IsDecoyTorpedo(blind) && Searches(stage)) text = S.PhaseCruise.T;   // (the game takes it through the stages; it runs straight)
        else if (text == S.PhaseCruising.T) text = S.PhaseCruise.T;
        else if (text == S.PhaseReattackStraight.T) text = S.PhaseReattack.T;
        if (text == null && stage != WeaponBase.FlightStage.None && stage != WeaponBase.FlightStage.Terminated && stage != WeaponBase.FlightStage.Deployed)
            text = Words(stage.ToString());                // a stage this version does not know: the game's own name for it
        return (text, pale);
    }

    private static bool NoSeeker(WeaponBase w) => w._ap == null || w._ap._guidanceType == AmmunitionParameters.GuidanceType.None;

    private static bool Searches(WeaponBase.FlightStage s) =>
        s == WeaponBase.FlightStage.EnterSearchMode || s == WeaponBase.FlightStage.TerminalApproach || s == WeaponBase.FlightStage.Reattack || s == WeaponBase.FlightStage.ReattackCircle;

    private static readonly Dictionary<string, string> _split = new Dictionary<string, string>();

    private static string Words(string name)
    {
        if (_split.TryGetValue(name, out string s)) return s;
        return _split[name] = Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();
    }

    // ---- status ----

    private static void Status(LabelFields f, in Of o)
    {
        _status.Clear();
        WeaponBase w = o.Weapon;
        if (w != null && o.Insider && o.States)
        {
            if (w is Torpedo t) Torpedo(t);
            else Missile(f, w);
        }
        if (w != null)
        {
            if (f.TryGet("spoofed", out string v, out _)) Say("spoofed", LabelSymbols.Targetlost, S.StyleSpoofed.T, Style.Warning);
            if (f.Has("jammed")) Say("jammed", LabelSymbols.Jammed, S.StyleJammed.T, Style.Warning);
            if (f.Has("targetlost") && !f.Has("spoofed") || _words && f.Has("targetlost")) Say("targetlost", LabelSymbols.Targetlost, S.TargetLost.T, Style.Warning);
        }
        if (f.Has("visible")) Say("visible", LabelSymbols.Visible, S.Visible.T, Style.Alert);
        // (no symbol of its own yet, to-do 146: the word)
        if (f.TryGet("notching", out string n, out Color nc)) _status.Add(new Bit { Kind = "notching", Text = n, Col = nc });
        if (f.TryGet("damage", out string d, out _))
            _status.Add(new Bit { Kind = "damage", Text = _words ? S.StyleDamage.F(d) : LabelSymbols.Damage + d + "%", Col = Style.Warning });
        if (f.TryGet("unknownguidance", out n, out nc)) _status.Add(new Bit { Kind = "unknownguidance", Text = n, Col = nc });
    }

    private static void Missile(LabelFields f, WeaponBase m)
    {
        AmmunitionParameters ap = m._ap;
        if (ap == null) return;
        bool linked = false;
        // an addon knows better (ExtendedGuidance's states, SATCOM): its own words
        if (ViewRules.Details && Truth.GuidanceState(m) is string told)
        {
            char symbol = Truth.GuidanceSymbol(m, told);
            _status.Add(new Bit { Kind = "guidance", Text = _words || symbol == '\0' ? told : symbol.ToString(), Col = Truth.GuidanceColour(m, told), Guide = symbol != '\0' });
            if (symbol == '\0') return;
            linked = true;             // (a way of being guided, not a whole state: the seeker follows)
        }
        var mcc = ap._midCourseCorrection;
        bool wire = mcc != null && mcc.IsWireGuided, link = mcc != null && (mcc.IsDatalink || mcc.IsRadioCommand), lost = Runner.NoLinkShown(m);
        var kind = m._seeker != null ? m._seeker._guidanceType : AmmunitionParameters.GuidanceType.None;
        bool on = m._seeker != null && m._seeker.isActive() && kind != AmmunitionParameters.GuidanceType.None;
        bool jam = HomeOnJam.Active(m, out _);
        bool tracks = on && !jam && !lost && (m._seeker._lockedOnTarget != null || m.CurrentStrongestTargetEcho != null) && !Truth.NotTracking(m);

        if (linked) lost = false;
        else if (m is Missile g && g.GroupWingman.Value) Say("guidance", LabelSymbols.Datalink, S.StyleWingman.T, default, true);
        else if (wire)
        {
            if (m._onWire) Say("wire", LabelSymbols.Datalink, S.StyleWire.T, default, true);
            else Say("wire", LabelSymbols.Nolink, S.StyleWireOut.T, Style.Warning);
        }
        else if (link && !lost && Scene.GuidedFromLauncher(m))
        {
            if (!(tracks && ap._localTerminalOnly))
                Say("guidance", LabelSymbols.Datalink, mcc.IsRadioCommand && !(m._guidingRadarSystem?._baseObject != null && m._guidingRadarSystem._baseObject.IsAirUnit) ? "RC" : "DL", default, true);
        }
        else if (link || !on && !lost) { if (!tracks && !jam) Say("guidance", LabelSymbols.Inertial, "IOG", default, true); }
        if (lost && !wire) Say("nolink", LabelSymbols.Nolink, S.StyleLinkLost.T, Style.Warning);

        if (jam) Say("seekeron", LabelSymbols.Antiradiation, "HOJ", default, true);
        else if (on && !(lost && (kind == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming || kind == AmmunitionParameters.GuidanceType.LaserHoming)))
        {
            Seeker(kind, m);
            if (tracks) Say("tracking", LabelSymbols.Tracking, "TRK");
        }
    }

    private static void Torpedo(Torpedo t)
    {
        var mcc = t._ap?._midCourseCorrection;
        bool wire = mcc != null && mcc.IsWireGuided;
        bool on = t._seeker != null && t._seeker.isActive() && t._seeker._guidanceType != AmmunitionParameters.GuidanceType.None;
        if (wire)
        {
            if (t._onWire) Say("wire", LabelSymbols.Datalink, S.StyleWire.T, default, true);
            else Say("wire", LabelSymbols.Nolink, S.StyleWireOut.T, Style.Warning);
        }
        else if (!on) Say("guidance", LabelSymbols.Inertial, "IOG", default, true);
        if (on) Seeker(t._seeker._guidanceType, t);
    }

    /// <summary>The seeker by its kind. Kinds that find the target the same way share a symbol.</summary>
    private static void Seeker(AmmunitionParameters.GuidanceType kind, WeaponBase w)
    {
        switch (kind)
        {
            case AmmunitionParameters.GuidanceType.SemiActiveRadarHoming: Say("seekeron", LabelSymbols.Illuminated, "SARH", default, true); break;
            case AmmunitionParameters.GuidanceType.LaserHoming: Say("seekeron", LabelSymbols.Illuminated, S.StyleLaser.T, default, true); break;
            case AmmunitionParameters.GuidanceType.ActiveRadarHoming: Say("seekeron", LabelSymbols.Activeradar, "ARH", default, true); break;
            case AmmunitionParameters.GuidanceType.IRHoming: Say("seekeron", LabelSymbols.Infrared, "IR", default, true); break;
            case AmmunitionParameters.GuidanceType.TVHoming: Say("seekeron", LabelSymbols.Infrared, "TV", default, true); break;
            case AmmunitionParameters.GuidanceType.AntiRadiationHoming: Say("seekeron", LabelSymbols.Antiradiation, "ARM", default, true); break;
            case AmmunitionParameters.GuidanceType.WakeHoming: Say("seekeron", LabelSymbols.Wakehoming, "WH", default, true); break;
            // both kinds of sonar: it listens until it has locked on to a submerged submarine, then it pings (ActivePassiveSonarSeeker)
            case AmmunitionParameters.GuidanceType.ActiveSonarHoming: Ping(true); break;
            case AmmunitionParameters.GuidanceType.PassiveSonarHoming: Ping(false); break;
            case AmmunitionParameters.GuidanceType.ActivePassiveSonarHoming: Ping(w._seeker.ActiveMode.Value); break;
            default: _status.Add(new Bit { Kind = "seekeron", Text = Words(kind.ToString()), Guide = true }); break;   // one this version does not know
        }
    }

    private static void Ping(bool active) =>
        Say("seekeron", active ? LabelSymbols.Activesonarhoming : LabelSymbols.Antiradiation, active ? "ASH" : "PSH", default, true);

    // ---- putting it together ----

    private static readonly LabelLines _row = new LabelLines();
    private static bool _begun;                     // something stands in this row already

    private static void NewRow() => _begun = false;

    private static void Put(LabelLines lines, string kind, string text, Color col, string gap)
    {
        if (string.IsNullOrEmpty(text)) return;
        lines.Add(kind, (_begun ? Runner.Inline + gap + text : text, col));
        _begun = true;
    }

    private static string Name(LabelFields f, in Of o)
    {
        f.TryGet("name", out string name, out _);
        if (!o.Live) return name + " ()";           // held by nothing any more
        return f.TryGet("detected", out string by, out _) ? name + " (" + by + ")" : name;
    }

    /// <summary>How far the selected unit's crew has got with the contact (Reaction.cs), right behind its name.</summary>
    private static void PutReaction(LabelFields f, LabelLines lines) { if (f.TryGet("reaction", out string r, out _)) Put(lines, "reaction", r, default, " "); }

    private static void PutNumbers(LabelLines lines, int from, int to)
    {
        for (int i = from; i < to; i++) Put(lines, _numbers[i].Kind, _numbers[i].Text, _numbers[i].Col, "  ");
    }

    private static void PutStatus(LabelLines lines, string state, Color stateCol, string gap)
    {
        Put(lines, "phase", state, stateCol, gap);
        for (int i = 0; i < _status.Count; i++)
        {
            Bit b = _status[i];
            if (i == 0 && state != null) Put(lines, "text", "|", default, " ");
            Put(lines, b.Kind, _words && i > 0 && b.Guide && _status[i - 1].Guide ? "+" + b.Text : b.Text, b.Col,
                i == 0 ? state != null ? " " : gap : _words && b.Guide && _status[i - 1].Guide ? "" : " ");
        }
    }

    private static void Begin()
    {
        _words = Now == Mode.Labels;
        _bare = Now == Mode.SymbolsOnly;
        NewRow();
    }

    /// <summary>The whole label.</summary>
    internal static void Build(LabelFields f, LabelLines lines, in Of o)
    {
        Begin();
        string why = o.Failed ? o.Weapon._launchMalfunction.Value ? S.EndLaunchFailed.T : S.EndSeekerFailed.T
                   : f.Has("wrecked") ? S.EndCiwsWreck.T : o.Dead ? S.EndDestroyed.T : null;
        if (why != null)
        {
            Color col = o.Dead ? default : Style.Warning;   // (a destroyed one has its gray already)
            f.TryGet("name", out string name, out _);
            Put(lines, "name", LabelSymbols.Destroyed + name, col, "");
            NewRow();
            Put(lines, "destroyed", LabelSymbols.Blank + why, col, "");
            return;
        }
        Put(lines, "name", Name(f, o), default, "");
        PutReaction(f, lines);
        if (o.Type == "unguided") return;
        int cut = Numbers(f);
        (string state, Color stateCol) = State(f, o);
        Status(f, o);
        switch (Rows)
        {
            case RowCount.Two:
                PutStatus(lines, state, stateCol, "  ");
                NewRow();
                PutNumbers(lines, 0, _numbers.Count);
                break;
            case RowCount.Four:
                NewRow();
                PutNumbers(lines, 0, cut);
                NewRow();
                PutNumbers(lines, cut, _numbers.Count);
                NewRow();
                PutStatus(lines, state, stateCol, "");
                break;
            default:
                NewRow();
                PutNumbers(lines, 0, _numbers.Count);
                NewRow();
                PutStatus(lines, state, stateCol, "");
                break;
        }
    }

    /// <summary>A sonobuoy (user 2026-12-23: "I don't think we have revamped buoy labels"): how far it listens and pings, the time it has left; which side of the layer its hydrophone hangs.</summary>
    internal static void Buoy(LabelFields f, LabelLines lines)
    {
        Begin();
        f.TryGet("name", out string name, out Color c);
        Put(lines, "name", name, c, "");
        NewRow();
        _numbers.Clear();
        if (f.TryGet("passive", out string v, out c)) Number("passive", LabelSymbols.Noise, v + "nm", v, "Hears ", c);
        if (f.TryGet("active", out v, out c)) Number("active", LabelSymbols.Activesonar, v + "nm", v, "Pings ", c);
        if (f.TryGet("life", out v, out c)) Number("life", LabelSymbols.Impact, v, v, "", c);
        PutNumbers(lines, 0, _numbers.Count);
        NewRow();
        string where = f.TryGet("falling", out string falls, out _) ? falls : f.TryGet("layer", out string side, out _) ? side : null;
        Put(lines, "layer", where, default, "");
    }

    /// <summary>The one line a map gives everybody: the name and the figure that counts.</summary>
    internal static void Short(LabelFields f, LabelLines lines, in Of o)
    {
        Begin();
        f.TryGet("name", out string name, out _);
        if (o.Failed || o.Dead || f.Has("wrecked")) { Put(lines, "name", LabelSymbols.Destroyed + name, o.Dead ? default : Style.Warning, ""); return; }
        Put(lines, "name", name, default, "");
        PutReaction(f, lines);
        if (o.Type == "unguided") return;
        Numbers(f);
        foreach (Bit b in _numbers)
            if (o.Weapon != null ? b.Kind == "impact" : b.Kind == "altitude" || b.Kind == "depth") Put(lines, b.Kind, b.Text, b.Col, "  ");
    }
}
