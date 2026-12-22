using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// What the view drew, as data, for automated tests: with [Debug] DebugRecord on (or while a QA run is going, a dump was asked for, or
/// an 'expect' check is pending) every shape Truth.Filter sees is kept for the frame, and BeginFrame / EndFrame gather the frame into
/// one snapshot - contacts with their drawn and true positions and label lines, markers, notes, extensions, feature owners, counts,
/// perf and the Plugin.LogOnce errors. The same snapshot is written to debug/state-&lt;yyyyMMdd-HHmmss&gt;-&lt;name&gt;.json (also
/// overwriting debug/state-latest.json) and checked by queued 'expect' actions. A dump happens every DebugDumpSeconds real seconds
/// (0 = only on request), or when QA 'dump &lt;name&gt;' or a line in debug-command.txt asks for one. Checks queued by 'expect' are
/// evaluated at the next drawn frame; one with no frame within 5 real seconds fails with "view not drawing".
/// </summary>
internal static class DebugState
{
    private struct DrawnShape
    {
        internal SensorViewShapeKind Kind;
        internal string From, Weapon, Target, Radar, Hex;
        internal float Opacity;
    }

    private sealed class LineSnap
    {
        internal string Kind, Text;
    }

    private sealed class ContactSnap
    {
        internal string Name, Type;
        internal bool Own, Live, Dead, IsWeapon;
        internal int Domain, Place;
        internal Vector3 Drawn, TruePos;
        internal float DistanceNm;
        internal readonly List<LineSnap> Lines = new List<LineSnap>();
    }

    private sealed class MarkerSnap
    {
        internal string Name, Why;
        internal int Count;
        internal Vector3 Pos;
    }

    private struct SalvoSnap
    {
        internal string Name, Label;
        internal int Count;
        internal Vector2 Screen;
        internal bool LabelPlaced;
    }

    private sealed class ExtensionSnap
    {
        internal string Id, Name, Error, Refused;
        internal bool Runs, Off, Core;
        internal double AvgMs;
    }

    private sealed class FeatureSnap
    {
        internal string Id, Owner;
    }

    private sealed class Snapshot
    {
        internal float Real;
        internal double Mission;
        internal bool ViewOn, Hybrid;
        internal string Mode, Spectated, Selected;
        internal Vector3 CamPos, CamForward;
        internal int Contacts, Weapons, Cones, Triangles, Markers, Notes;
        internal double DrawMs, Fps;
        internal readonly List<DrawnShape> ShapeList = new List<DrawnShape>();
        internal readonly List<ContactSnap> ContactList = new List<ContactSnap>();
        internal readonly List<MarkerSnap> MarkerList = new List<MarkerSnap>();
        internal readonly List<SalvoSnap> MainSalvos = new List<SalvoSnap>();
        internal readonly List<string> NoteList = new List<string>();
        internal readonly List<ExtensionSnap> ExtensionList = new List<ExtensionSnap>();
        internal readonly List<FeatureSnap> FeatureList = new List<FeatureSnap>();
        internal readonly List<string> ErrorList = new List<string>();
        internal readonly Dictionary<string, int> DrawnCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class ExpectCheck
    {
        internal string Text;        // the action as written, for PASS / FAIL lines
        internal string Mode;        // metric, label or contact
        internal string Metric;      // metric form
        internal string Op, Value;   // metric / contact comparison
        internal string NamePart;    // label / contact name substring
        internal string Needle;      // label text substring
        internal float QueuedAt;
        internal float WaitMax = -1f;  // > 0: a QA "wait" - stays queued until it passes or WaitMax real seconds go by, never counted
    }

    private static readonly List<DrawnShape> _shapes = new List<DrawnShape>();
    private static readonly Dictionary<string, int> _drawn = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, int> _drawnPrev = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Counts one drawn look of a kind this frame (2026-12-07), read by checks and waits as the metric drawn.&lt;kind&gt;: tow, tow.&lt;TowKind&gt;,
    /// towend.&lt;TowKind&gt;, buoy, mine, countermeasure, chaff, airbundle, noisemaker, towed-decoy, layer, wake, trail, symbol, dropline,
    /// ellipse, fan, grid, grid.rings. Only while recording (QA, dumps, checks) - nothing is kept otherwise.
    /// </summary>
    internal static void Drawn(string kind)
    {
        if (!Recording) return;
        _drawn.TryGetValue(kind, out int n);
        _drawn[kind] = n + 1;
    }
    private static readonly List<ExpectCheck> _checks = new List<ExpectCheck>();
    /// <summary>Checks queued and not answered yet (QA holds its next step while there are any).</summary>
    internal static int PendingChecks => _checks.Count;
    private static readonly List<string> _failures = new List<string>();
    private static string _dumpWanted;
    private static float _lastDump;
    private static int _passed, _failed;

    /// <summary>The view is recording this frame: the setting, a QA run, a requested dump, or a pending check.</summary>
    internal static bool Recording => (Plugin.DebugRecord?.Value ?? false) || QA.Active || _dumpWanted != null || _checks.Count > 0;

    /// <summary>Keep one shape for this frame; called first in Truth.Filter.</summary>
    internal static void Shape(SensorViewShapeKind kind, ObjectBase from, WeaponBase weapon, ObjectBase target, SensorSystem radar, Color col, float opacity)
    {
        try
        {
            _shapes.Add(new DrawnShape
            {
                Kind = kind,
                From = NameOf(from),
                Weapon = NameOf(weapon),
                Target = NameOf(target),
                Radar = radar != null ? radar._systemName ?? "" : "",
                Hex = "#" + ColorUtility.ToHtmlStringRGB(col),
                Opacity = opacity,
            });
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-state", e);
        }
    }

    internal static void BeginFrame()
    {
        try
        {
            _shapes.Clear();
            // looks drawn in a later pass of the frame (symbols, overlay) land after the capture: keep the last frame's counts too
            _drawnPrev.Clear();
            foreach (var kv in _drawn) _drawnPrev[kv.Key] = kv.Value;
            _drawn.Clear();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-state", e);
        }
    }

    /// <summary>After the frame is drawn: gather the snapshot when a dump or a pending check needs it, then write / evaluate it.</summary>
    internal static void EndFrame(Camera cam)
    {
        try
        {
            if (!Recording) return;
            float seconds = Plugin.DebugDumpSeconds?.Value ?? 0f;
            float now = Time.realtimeSinceStartup;
            bool due = _dumpWanted != null || (seconds > 0f && now - _lastDump >= seconds);
            bool checks = _checks.Count > 0;
            if (!due && !checks) return;
            Snapshot snap = Capture(cam);
            if (due)
            {
                _lastDump = now;
                string name = _dumpWanted ?? "auto";
                _dumpWanted = null;
                Write(snap, name);
            }
            if (checks) Evaluate(snap);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-state", e);
        }
    }

    /// <summary>The next EndFrame writes a state file with this name.</summary>
    internal static void RequestDump(string name)
    {
        _dumpWanted = string.IsNullOrEmpty(name) ? "dump" : name;
    }

    // ---- expect checks ---------------------------------------------------------------------------------------

    /// <summary>
    /// QA "wait &lt;check&gt; [for &lt;seconds&gt;]" (2026-12-07): the same check syntax as expect, asked on every drawn frame until it passes or
    /// the time (default 120 s) runs out; QA holds the rest of the step and later steps meanwhile. Logged as WAIT MET / WAIT TIMED OUT,
    /// not counted as a pass or fail.
    /// </summary>
    internal static void Wait(string action)
    {
        try
        {
            float max = 120f;
            string text = action.Trim();
            int at = text.LastIndexOf(" for ", StringComparison.OrdinalIgnoreCase);
            if (at > 0 && float.TryParse(text.Substring(at + 5).Trim().TrimEnd('s'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float f) && f > 0f)
            {
                max = f;
                text = text.Substring(0, at).Trim();
            }
            ExpectCheck c = ParseExpect(text);
            c.QueuedAt = Time.realtimeSinceStartup;
            c.WaitMax = max;
            _checks.Add(c);
            QA.Log($"      wait (up to {max:F0} s): {c.Text}");
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-expect", e);
            try { QA.Log("      wait failed: " + e.Message); } catch { }
        }
    }

    /// <summary>Queue an 'expect' action for the next drawn frame (see QA's summary for the syntax).</summary>
    internal static void Expect(string action)
    {
        try
        {
            ExpectCheck c = ParseExpect(action);
            c.QueuedAt = Time.realtimeSinceStartup;
            _checks.Add(c);
            QA.Log("      expect queued: " + c.Text);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-expect", e);
            try { QA.Log("      expect failed: " + e.Message); } catch { }
        }
    }

    /// <summary>
    /// Every Update: with the view off there is no sensor-view frame to wait for, so the checks are answered now (an "expect view ==
    /// 0" could never pass before); with it on, a check still waiting for a frame after 30 real seconds fails ("view not drawing" -
    /// was 5 s, but the first frame after turning the view on can take ~15 s while models and terrain load, 2026-11-05).
    /// </summary>
    internal static void CheckTimeouts()
    {
        try
        {
            if (_checks.Count == 0) return;
            if (!Runner.On) { Evaluate(Capture(null)); return; }
            float now = Time.realtimeSinceStartup;
            for (int i = _checks.Count - 1; i >= 0; i--)
            {
                ExpectCheck c = _checks[i];
                if (now - c.QueuedAt <= (c.WaitMax > 0f ? c.WaitMax + 5f : 30f)) continue;
                _checks.RemoveAt(i);
                Finish(c, false, "view not drawing");
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-expect", e);
        }
    }

    /// <summary>A QA run starts: forget the previous run's checks and counters.</summary>
    internal static void BeginRun()
    {
        _checks.Clear();
        _failures.Clear();
        _passed = _failed = 0;
    }

    /// <summary>A QA run ends: fail anything still waiting, write qa/&lt;label&gt;/result.json, and return the counts.</summary>
    internal static void EndRun(string dir, string label, int screenshots, out int passed, out int failed)
    {
        passed = _passed;
        failed = _failed;
        try
        {
            if (_checks.Count > 0)
            {
                var pending = new List<ExpectCheck>(_checks);
                _checks.Clear();
                foreach (ExpectCheck c in pending) Finish(c, false, "view not drawing");
            }
            passed = _passed;
            failed = _failed;
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"label\": ").Append(Q(label)).Append(",\n");
            sb.Append("  \"passed\": ").Append(passed).Append(",\n");
            sb.Append("  \"failed\": ").Append(failed).Append(",\n");
            sb.Append("  \"failures\": [");
            for (int i = 0; i < _failures.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(Q(_failures[i]));
            }
            sb.Append("],\n");
            sb.Append("  \"errors\": ").Append(Plugin.Errors.Count).Append(",\n");
            try { ModsJson(sb); } catch (Exception e) { Plugin.LogOnce("qa-mods", e); }
            sb.Append("  \"screenshots\": ").Append(screenshots).Append('\n');
            sb.Append("}\n");
            File.WriteAllText(Path.Combine(dir, "result.json"), sb.ToString());
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-result", e);
        }
    }

    private static ExpectCheck ParseExpect(string action)
    {
        List<string> t = Tokens(action ?? "");
        // QA passes the line without its leading "expect" (QA.RunActions strips the verb); debug-command.txt may keep it - take both
        // (2026-11-05: every check of the first suite run failed as "bad expect: view == 1")
        if (t.Count > 0 && !t[0].Equals("expect", StringComparison.OrdinalIgnoreCase)) t.Insert(0, "expect");
        if (t.Count < 4)
            throw new Exception("bad expect: " + action);
        string kind = t[1].ToLowerInvariant();
        if (kind == "label")
        {
            if (t.Count < 5 || !t[3].Equals("contains", StringComparison.OrdinalIgnoreCase))
                throw new Exception("bad expect label (need: expect label <name part> contains <text>): " + action);
            return new ExpectCheck { Text = action.Trim(), Mode = "label", NamePart = t[2], Needle = Join(t, 4) };
        }
        if (kind == "contact")
        {
            if (t.Count < 5)
                throw new Exception("bad expect contact (need: expect contact <name part> <op> <number>): " + action);
            return new ExpectCheck { Text = action.Trim(), Mode = "contact", NamePart = t[2], Op = t[3], Value = Join(t, 4) };
        }
        return new ExpectCheck { Text = action.Trim(), Mode = "metric", Metric = t[1], Op = t[2], Value = Join(t, 3) };
    }

    private static List<string> Tokens(string s)
    {
        var list = new List<string>();
        int i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            if (i >= s.Length) break;
            if (s[i] == '"')
            {
                i++;
                var sb = new StringBuilder();
                while (i < s.Length)
                {
                    char ch = s[i++];
                    if (ch == '"') break;
                    if (ch == '\\' && i < s.Length) { sb.Append(s[i++]); continue; }
                    sb.Append(ch);
                }
                list.Add(sb.ToString());
            }
            else
            {
                int start = i;
                while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
                list.Add(s.Substring(start, i - start));
            }
        }
        return list;
    }

    private static string Join(List<string> t, int from)
    {
        if (from >= t.Count) return "";
        return string.Join(" ", t.Skip(from));
    }

    private static void Evaluate(Snapshot snap)
    {
        var pending = new List<ExpectCheck>(_checks);
        _checks.Clear();
        foreach (ExpectCheck c in pending)
        {
            try
            {
                if (c.Mode == "label") EvaluateLabel(c, snap);
                else if (c.Mode == "contact") EvaluateContact(c, snap);
                else EvaluateMetric(c, snap);
            }
            catch (Exception e)
            {
                Plugin.LogOnce("debug-expect", e);
                Finish(c, false, "check failed: " + e.Message);
            }
        }
    }

    private static void EvaluateMetric(ExpectCheck c, Snapshot s)
    {
        string metric = c.Metric ?? "";
        string actual;
        bool pass;
        if (metric.Equals("contacts", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Contacts, c.Op, c.Value, out actual);
        else if (metric.Equals("weapons", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Weapons, c.Op, c.Value, out actual);
        else if (metric.Equals("markers", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Markers, c.Op, c.Value, out actual);
        else if (metric.Equals("notes", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Notes, c.Op, c.Value, out actual);
        else if (metric.Equals("cones", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Cones, c.Op, c.Value, out actual);
        else if (metric.Equals("triangles", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Triangles, c.Op, c.Value, out actual);
        else if (metric.Equals("shapes", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.ShapeList.Count, c.Op, c.Value, out actual);
        else if (metric.Equals("errors", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.ErrorList.Count, c.Op, c.Value, out actual);
        else if (metric.Equals("drawms", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.DrawMs, c.Op, c.Value, out actual);
        else if (metric.Equals("fps", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Fps, c.Op, c.Value, out actual);
        else if (metric.Equals("view", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.ViewOn ? 1 : 0, c.Op, c.Value, out actual);
        else if (metric.Equals("hybrid", StringComparison.OrdinalIgnoreCase)) pass = NumCompare(s.Hybrid ? 1 : 0, c.Op, c.Value, out actual);
        else if (metric.Equals("terrain", StringComparison.OrdinalIgnoreCase))
            pass = NumCompare(Singleton<TerrainManager>.InstanceExists() && Singleton<TerrainManager>.Instance.IsInitialLoadingDone ? 1 : 0, c.Op, c.Value, out actual);
        else if (metric.StartsWith("drawn.", StringComparison.OrdinalIgnoreCase))
        {
            s.DrawnCounts.TryGetValue(metric.Substring(6), out int n);
            pass = NumCompare(n, c.Op, c.Value, out actual);
        }
        else if (metric.StartsWith("shapes.", StringComparison.OrdinalIgnoreCase))
        {
            string kind = metric.Substring(7);
            int n = 0;
            foreach (DrawnShape sh in s.ShapeList)
                if (string.Equals(sh.Kind.ToString(), kind, StringComparison.OrdinalIgnoreCase)) n++;
            pass = NumCompare(n, c.Op, c.Value, out actual);
        }
        else if (metric.StartsWith("ext.", StringComparison.OrdinalIgnoreCase))
        {
            bool wantError = metric.EndsWith(".error", StringComparison.OrdinalIgnoreCase);
            bool wantRuns = metric.EndsWith(".runs", StringComparison.OrdinalIgnoreCase);
            if (!wantError && !wantRuns) { Finish(c, false, "unknown metric '" + metric + "'"); return; }
            string id = metric.Substring(4, metric.Length - 4 - (wantError ? 6 : 5));
            ExtensionSnap e = s.ExtensionList.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (e == null) { Finish(c, false, "no extension '" + id + "'"); return; }
            int value = wantError ? (string.IsNullOrEmpty(e.Error) ? 0 : 1) : (e.Runs ? 1 : 0);
            pass = NumCompare(value, c.Op, c.Value, out actual);
        }
        else if (metric.StartsWith("feature.", StringComparison.OrdinalIgnoreCase))
        {
            string id = metric.Substring(8);
            FeatureSnap f = s.FeatureList.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (f == null) { Finish(c, false, "no feature '" + id + "'"); return; }
            pass = TextCompare(f.Owner ?? "", c.Op, c.Value, out actual);
        }
        else
        {
            Finish(c, false, "unknown metric '" + metric + "'");
            return;
        }
        Finish(c, pass, actual);
    }

    private static void EvaluateContact(ExpectCheck c, Snapshot s)
    {
        int n = s.ContactList.Count(x => x.Name.IndexOf(c.NamePart ?? "", StringComparison.OrdinalIgnoreCase) >= 0);
        bool pass = NumCompare(n, c.Op, c.Value, out string actual);
        Finish(c, pass, actual);
    }

    private static void EvaluateLabel(ExpectCheck c, Snapshot s)
    {
        var matches = s.ContactList.Where(x => x.Name.IndexOf(c.NamePart ?? "", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        if (matches.Count == 0)
        {
            Finish(c, false, "no contact matching '" + c.NamePart + "'");
            return;
        }
        var all = new List<string>();
        foreach (ContactSnap m in matches)
            foreach (LineSnap line in m.Lines)
            {
                all.Add(line.Text ?? "");
                if ((line.Text ?? "").IndexOf(c.Needle ?? "", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Finish(c, true, "");
                    return;
                }
            }
        Finish(c, false, all.Count == 0 ? "no label lines" : "labels: " + string.Join(" | ", all));
    }

    private static bool NumCompare(double actual, string op, string raw, out string text)
    {
        text = actual.ToString("R", CultureInfo.InvariantCulture);
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double want))
        {
            text = "bad value '" + raw + "'";
            return false;
        }
        switch (op)
        {
            case "==": return actual == want;
            case "!=": return actual != want;
            case ">": return actual > want;
            case "<": return actual < want;
            case ">=": return actual >= want;
            case "<=": return actual <= want;
            default: text = "bad operator '" + op + "'"; return false;
        }
    }

    private static bool TextCompare(string actual, string op, string want, out string text)
    {
        text = actual;
        switch (op)
        {
            case "==": return string.Equals(actual, want, StringComparison.OrdinalIgnoreCase);
            case "!=": return !string.Equals(actual, want, StringComparison.OrdinalIgnoreCase);
            case "contains": return actual.IndexOf(want ?? "", StringComparison.OrdinalIgnoreCase) >= 0;
            default: text = "bad operator '" + op + "'"; return false;
        }
    }

    private static void Finish(ExpectCheck c, bool pass, string actual)
    {
        try
        {
            if (c.WaitMax > 0f)
            {
                float waited = Time.realtimeSinceStartup - c.QueuedAt;
                if (pass) Report($"WAIT MET after {waited:F0} s: {c.Text}");
                else if (waited < c.WaitMax) _checks.Add(c);   // not yet: asked again on the next drawn frame
                else Report($"WAIT TIMED OUT after {waited:F0} s: {c.Text} (got {actual})");
                return;
            }
            if (pass)
            {
                _passed++;
                Report("PASS " + c.Text);
            }
            else
            {
                _failed++;
                string failure = c.Text + " (got " + actual + ")";
                _failures.Add(failure);
                Report("FAIL " + failure);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-expect", e);
        }
    }

    private static void Report(string line)
    {
        try { QA.Log(line); } catch { }
        try { Plugin.Log.LogInfo(line); } catch (Exception e) { Plugin.LogOnce("debug-expect", e); }
    }

    // ---- the state file --------------------------------------------------------------------------------------

    private static Snapshot Capture(Camera cam)
    {
        var s = new Snapshot();
        Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
        Vector3 camForward = cam != null ? cam.transform.forward : Vector3.zero;
        s.CamPos = camPos;
        s.CamForward = camForward;
        s.Real = Time.realtimeSinceStartup;
        s.Mission = GameTime.missionElapsedTime;
        s.ViewOn = Runner.On;
        s.Hybrid = Plugin.HybridView != null && Plugin.HybridView.Value;
        s.Mode = Plugin.Visibility != null ? Plugin.Visibility.Value.ToString() : "";
        s.Spectated = NameOf(Runner.Spectated);
        s.Selected = NameOf(Runner.ActiveObject);
        s.Contacts = Runner.Contacts.Count;
        s.Weapons = Runner.WeaponContactCount;
        s.Cones = Scene.ConeCount;
        s.Triangles = Scene.TriCount;
        s.Markers = Runner.Markers.Count;
        s.Notes = Scene.Notes.Count;
        foreach (var kv in _drawnPrev) s.DrawnCounts[kv.Key] = kv.Value;
        foreach (var kv in _drawn) s.DrawnCounts[kv.Key] = Math.Max(kv.Value, s.DrawnCounts.TryGetValue(kv.Key, out int p) ? p : 0);
        s.DrawMs = Runner.DrawMsAverage;
        s.Fps = Time.smoothDeltaTime > 0f ? 1f / Time.smoothDeltaTime : 0f;

        foreach (DrawnShape shape in _shapes) s.ShapeList.Add(shape);

        foreach (Contact c in Runner.Contacts)
        {
            ObjectBase o = c.Obj;
            Vector3 truePos = o != null ? o.transform.position : c.Pos;
            string cname = NameOf(o);
            if (string.IsNullOrEmpty(cname)) cname = c.Line1 ?? "";
            var cs = new ContactSnap
            {
                Name = cname,
                Type = o != null ? o._type.ToString() : "",
                Own = c.Own,
                Live = c.Live,
                Dead = c.Dead,
                IsWeapon = c.IsWeapon,
                Domain = c.Domain,
                Place = c.Place,
                Drawn = c.Pos,
                TruePos = truePos,
                DistanceNm = Vector3.Distance(camPos, truePos) / Runner.UnitsPerNm,
            };
            for (int k = 0; k < c.LineCount; k++)
            {
                int idx = c.LineStart + k;
                if (idx < 0 || idx >= Runner.Lines.Count) continue;
                string text = Runner.Lines[idx].text ?? "";
                if (text.Length > 0 && text[0] == Runner.Inline) text = text.Substring(1);
                cs.Lines.Add(new LineSnap
                {
                    Kind = idx < Runner.Lines.Kinds.Count ? Runner.Lines.Kinds[idx] : "",
                    Text = text,
                });
            }
            s.ContactList.Add(cs);
        }

        foreach (Runner.Marker m in Runner.Markers)
            s.MarkerList.Add(new MarkerSnap { Name = m.Name, Why = m.Why, Count = m.Count, Pos = m.Pos });

        CaptureSalvos(SalvoGroups.Main, s.MainSalvos);

        foreach (var n in Scene.Notes) s.NoteList.Add(n.text);

        foreach (Extensions.Entry e in Extensions.All)
            s.ExtensionList.Add(new ExtensionSnap
            {
                Id = e.Id,
                Name = e.Name,
                Runs = e.Runs,
                Off = e.Off,
                Error = e.Error,
                Refused = e.Refused,
                AvgMs = e.AvgMs,
                Core = e.Core,
            });

        for (int i = 0; i < Features.Count; i++)
            s.FeatureList.Add(new FeatureSnap { Id = Features.IdOf(i), Owner = Features.Owner(i)?.Id ?? Features.BuiltIn });

        foreach (string e in Plugin.Errors) s.ErrorList.Add(e);
        return s;
    }

    private static void CaptureSalvos(SalvoGroups groups, List<SalvoSnap> dest)
    {
        foreach (SalvoGroups.Plot p in groups.Plots)
        {
            if (p.Count <= 1) continue;
            dest.Add(new SalvoSnap { Name = p.Name, Label = Runner.Title(p.CountedLine.TrimStart(Runner.Inline)),
                                    Count = p.Count, Screen = p.Screen, LabelPlaced = p.LabelPlaced });
        }
    }

    private static void WriteSalvos(StringBuilder sb, List<SalvoSnap> salvos)
    {
        sb.Append('[');
        for (int i = 0; i < salvos.Count; i++)
        {
            SalvoSnap s = salvos[i];
            if (i > 0) sb.Append(", ");
            sb.Append("{\"name\": ").Append(Q(s.Name)).Append(", \"count\": ").Append(s.Count)
              .Append(", \"screen\": [").Append(Num(s.Screen.x)).Append(", ").Append(Num(s.Screen.y)).Append(']')
              .Append(", \"label\": ").Append(Q(s.Label)).Append(", \"labelPlaced\": ").Append(B(s.LabelPlaced)).Append('}');
        }
        sb.Append(']');
    }

    private static void Write(Snapshot s, string name)
    {
        var sb = new StringBuilder(65536);
        sb.Append("{\n");
        sb.Append("  \"time\": {\"real\": ").Append(Num(s.Real))
          .Append(", \"mission\": ").Append(Num(s.Mission)).Append("},\n");

        sb.Append("  \"view\": {");
        sb.Append("\"on\": ").Append(B(s.ViewOn));
        sb.Append(", \"hybrid\": ").Append(B(s.Hybrid));
        sb.Append(", \"mode\": ").Append(Q(s.Mode));
        sb.Append(", \"camera\": {\"position\": ").Append(V(s.CamPos)).Append(", \"forward\": ").Append(V(s.CamForward)).Append('}');
        sb.Append(", \"spectated\": ").Append(Q(s.Spectated));
        sb.Append(", \"selected\": ").Append(Q(s.Selected));
        sb.Append("},\n");

        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (DrawnShape sh in s.ShapeList)
        {
            string k = sh.Kind.ToString();
            kinds.TryGetValue(k, out int n);
            kinds[k] = n + 1;
        }
        var kindParts = new List<string>();
        foreach (var kv in kinds) kindParts.Add(Q(kv.Key) + ": " + kv.Value);
        sb.Append("  \"counts\": {");
        sb.Append("\"contacts\": ").Append(s.Contacts);
        sb.Append(", \"weapons\": ").Append(s.Weapons);
        sb.Append(", \"cones\": ").Append(s.Cones);
        sb.Append(", \"triangles\": ").Append(s.Triangles);
        sb.Append(", \"markers\": ").Append(s.Markers);
        sb.Append(", \"notes\": ").Append(s.Notes);
        sb.Append(", \"shapesByKind\": {").Append(string.Join(", ", kindParts)).Append('}');
        sb.Append("},\n");

        sb.Append("  \"perf\": {\"drawMs\": ").Append(Num(s.DrawMs)).Append(", \"fps\": ").Append(Num(s.Fps)).Append("},\n");

        var contacts = new List<string>(s.ContactList.Count);
        foreach (ContactSnap c in s.ContactList)
        {
            var lines = new List<string>(c.Lines.Count);
            foreach (LineSnap line in c.Lines)
                lines.Add("{\"kind\": " + Q(line.Kind) + ", \"text\": " + Q(line.Text) + "}");
            contacts.Add("{\"name\": " + Q(c.Name)
                + ", \"type\": " + Q(c.Type)
                + ", \"own\": " + B(c.Own)
                + ", \"live\": " + B(c.Live)
                + ", \"dead\": " + B(c.Dead)
                + ", \"isWeapon\": " + B(c.IsWeapon)
                + ", \"domain\": " + c.Domain
                + ", \"place\": " + c.Place
                + ", \"drawn\": " + V(c.Drawn)
                + ", \"true\": " + V(c.TruePos)
                + ", \"distanceNm\": " + Num(c.DistanceNm)
                + ", \"lines\": [" + string.Join(", ", lines) + "]}");
        }
        sb.Append("  \"contacts\": [").Append(string.Join(",\n    ", contacts)).Append("],\n");

        sb.Append("  \"salvos\": {\"main\": ");
        WriteSalvos(sb, s.MainSalvos);
        sb.Append("},\n");

        var shapes = new List<string>(s.ShapeList.Count);
        foreach (DrawnShape sh in s.ShapeList)
            shapes.Add("{\"kind\": " + Q(sh.Kind.ToString())
                + ", \"from\": " + Q(sh.From)
                + ", \"weapon\": " + Q(sh.Weapon)
                + ", \"target\": " + Q(sh.Target)
                + ", \"radar\": " + Q(sh.Radar)
                + ", \"color\": " + Q(sh.Hex)
                + ", \"opacity\": " + Num(sh.Opacity) + "}");
        sb.Append("  \"shapes\": [").Append(string.Join(",\n    ", shapes)).Append("],\n");

        var markers = new List<string>(s.MarkerList.Count);
        foreach (MarkerSnap m in s.MarkerList)
            markers.Add("{\"name\": " + Q(m.Name)
                + ", \"reason\": " + Q(m.Why)
                + ", \"count\": " + m.Count
                + ", \"position\": " + V(m.Pos) + "}");
        sb.Append("  \"markers\": [").Append(string.Join(", ", markers)).Append("],\n");

        var notes = new List<string>(s.NoteList.Count);
        foreach (string n in s.NoteList) notes.Add(Q(n));
        sb.Append("  \"notes\": [").Append(string.Join(", ", notes)).Append("],\n");

        var extensions = new List<string>(s.ExtensionList.Count);
        foreach (ExtensionSnap e in s.ExtensionList)
            extensions.Add("{\"id\": " + Q(e.Id)
                + ", \"name\": " + Q(e.Name)
                + ", \"runs\": " + B(e.Runs)
                + ", \"off\": " + B(e.Off)
                + ", \"error\": " + Q(e.Error)
                + ", \"refused\": " + Q(e.Refused)
                + ", \"avgMs\": " + Num(e.AvgMs)
                + ", \"core\": " + B(e.Core) + "}");
        sb.Append("  \"extensions\": [").Append(string.Join(", ", extensions)).Append("],\n");

        var features = new List<string>(s.FeatureList.Count);
        foreach (FeatureSnap f in s.FeatureList)
            features.Add("{\"id\": " + Q(f.Id) + ", \"owner\": " + Q(f.Owner) + "}");
        sb.Append("  \"features\": [").Append(string.Join(", ", features)).Append("],\n");

        var errors = new List<string>(s.ErrorList.Count);
        foreach (string e in s.ErrorList) errors.Add(Q(e));
        sb.Append("  \"errors\": [").Append(string.Join(", ", errors)).Append("]\n");
        sb.Append("}\n");

        string dir = Path.Combine(Plugin.ModDirectory, "debug");
        Directory.CreateDirectory(dir);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string file = Path.Combine(dir, $"state-{stamp}-{Clean(name)}.json");
        string json = sb.ToString();
        File.WriteAllText(file, json);
        File.WriteAllText(Path.Combine(dir, "state-latest.json"), json);
    }

    /// <summary>One debug-command result line to debug/commands.log and LogOutput.log.</summary>
    internal static void LogCommand(string command, string result)
    {
        try
        {
            string dir = Path.Combine(Plugin.ModDirectory, "debug");
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            File.AppendAllText(Path.Combine(dir, "commands.log"), $"{stamp}  {command}  ->  {result}{System.Environment.NewLine}");
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-state", e);
        }
        try { Plugin.Log.LogInfo($"Debug command: {command} -> {result}"); }
        catch (Exception e) { Plugin.LogOnce("debug-state", e); }
    }

    // ---- small JSON helpers ----------------------------------------------------------------------------------

    private static string NameOf(ObjectBase o)
    {
        if (o == null) return "";
        string s = o.ClassNameShort;
        if (string.IsNullOrEmpty(s)) s = o.name;
        return s ?? "";
    }

    private static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "dump";
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
            if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_') sb.Append(ch);
        return sb.Length == 0 ? "dump" : sb.ToString();
    }

    private static string B(bool v) => v ? "true" : "false";

    private static string Num(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "null" : v.ToString("R", CultureInfo.InvariantCulture);

    private static string Num(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "null" : v.ToString("R", CultureInfo.InvariantCulture);

    private static string V(Vector3 v) => "[" + Num(v.x) + ", " + Num(v.y) + ", " + Num(v.z) + "]";

    private static string Q(string s) => Esc(s);

    /// <summary>
    /// The mods of this run, so a strange result can be traced to a mod (2026-11-05): "mods_ticked" (the game's Mods menu),
    /// "mods_code" (every mod dll loaded - Anchor Chain loads them ticked or not) and "data_overrides" (per ticked mod, how many
    /// base-game unit / weapon / systems files it replaces, e.g. SEAD Power's systems/sensors.ini and 76 aircraft).
    /// </summary>
    private static void ModsJson(StringBuilder sb)
    {
        var ticked = new List<string>();
        var overrides = new List<string>();
        string original = Path.Combine(UnityEngine.Application.streamingAssetsPath, "original");
        if (Singleton<FileManager>.InstanceExists())
            foreach (var d in Singleton<FileManager>.Instance.Directories)
            {
                if (d == null || !d.IsChecked || d.DirectoryInfo == null) continue;
                string full = d.DirectoryInfo.FullName;
                if (string.Equals(Path.GetFullPath(full).TrimEnd('/', '\\'), Path.GetFullPath(original).TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase)) continue;
                string name = d.Name + (d.DirectoryInfo.Name != d.Name ? " (" + d.DirectoryInfo.Name + ")" : "");
                ticked.Add(name);
                int n = 0;
                var which = new List<string>();
                foreach (string sub in new[] { "systems", "aircraft", "vessels", "submarines", "land_units", "ammunition" })
                {
                    string dir = Path.Combine(full, sub);
                    if (!Directory.Exists(dir)) continue;
                    int k = 0;
                    foreach (string f in Directory.GetFiles(dir, "*.ini"))
                        if (File.Exists(Path.Combine(original, sub, Path.GetFileName(f)))) k++;
                    if (k > 0) { n += k; which.Add(sub + " " + k); }
                }
                if (n > 0) overrides.Add(name + ": " + string.Join(", ", which));
            }
        var code = new List<string>();
        string ws = "workshop", sa = "StreamingAssets";
        foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            string loc;
            try { loc = a.Location; } catch { continue; }
            if (string.IsNullOrEmpty(loc) || (loc.IndexOf(ws, StringComparison.OrdinalIgnoreCase) < 0 && loc.IndexOf(sa, StringComparison.OrdinalIgnoreCase) < 0)) continue;
            string n = a.GetName().Name + " " + a.GetName().Version;
            if (!code.Contains(n)) code.Add(n);
        }
        void List(string key, List<string> l)
        {
            sb.Append("  ").Append(Q(key)).Append(": [");
            for (int i = 0; i < l.Count; i++) { if (i > 0) sb.Append(", "); sb.Append(Q(l[i])); }
            sb.Append("],\n");
        }
        List("mods_ticked", ticked);
        List("mods_code", code);
        List("data_overrides", overrides);
    }

    private static string Esc(string s)
    {
        if (s == null) return "\"\"";
        var sb = new StringBuilder(s.Length + 8);
        sb.Append('"');
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(ch);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
