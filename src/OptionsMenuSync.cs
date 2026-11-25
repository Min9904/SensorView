using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Menu syncs (menu layout editor v4, user 2026-11-24): a heading of one section linked with the same heading of other sections, so
/// the settings they share follow each other - a change in any of them is made in the others (whichever place is changed is the
/// source). Stored as edges "section|section|heading" in [General] MenuSyncs; links are followed through (A-B and B-C link A with C).
/// Two headings share the settings with the same id (the cfg key: a weapon section's own copy of a setting has the same key in every
/// section). Only the unit tabs (Surface, Subsurface, Air, Ground) sync.
/// </summary>
internal static class MenuSync
{
    internal static readonly string[] UnitTabs = { SettingsCatalog.Surface, SettingsCatalog.Subsurface, SettingsCatalog.Air, SettingsCatalog.Ground };

    private static HashSet<string> _edges = new HashSet<string>();
    private static string _raw;

    // ---- the catalogue index (built once; the catalogue does not change after Build) ----
    private static Dictionary<string, List<MenuItem>> _byHead;            // "group#head" -> rows
    private static Dictionary<string, List<string>> _heads;               // group -> its heads in order
    private static Dictionary<string, (string tab, string text)> _groups;  // group -> tab, name
    private static Dictionary<ConfigEntryBase, List<MenuItem>> _byEntry;
    private static List<string> _groupOrder;

    /// <summary>A heading's id: its sub-heading key; "On the ship / submarine / aircraft / unit" count as one heading.</summary>
    internal static string HeadId(MenuItem it) =>
        it?.Sub == null ? null : it.Sub.StartsWith("On the ", StringComparison.Ordinal) ? "on-launcher" : it.SubKey;

    /// <summary>A setting's id across sections: its cfg key (custom switches: their label).</summary>
    internal static string SettingId(MenuItem it) => it.Entry != null ? (it.Colour ? "c:" : "") + it.Entry.Definition.Key : "x:" + it.Label;

    private static void Index()
    {
        if (_byHead != null) return;
        _byHead = new Dictionary<string, List<MenuItem>>();
        _heads = new Dictionary<string, List<string>>();
        _groups = new Dictionary<string, (string, string)>();
        _byEntry = new Dictionary<ConfigEntryBase, List<MenuItem>>();
        _groupOrder = new List<string>();
        foreach (MenuItem it in SettingsCatalog.All)
        {
            if (Array.IndexOf(UnitTabs, it.Tab) < 0) continue;
            string g = it.GroupKey;
            if (!_groups.ContainsKey(g)) { _groups[g] = (it.Tab, it.GroupText); _groupOrder.Add(g); _heads[g] = new List<string>(); }
            if (it.Entry != null)
            {
                if (!_byEntry.TryGetValue(it.Entry, out var l)) _byEntry[it.Entry] = l = new List<MenuItem>();
                l.Add(it);
            }
            string h = HeadId(it);
            if (h == null) continue;
            string k = g + "#" + h;
            if (!_byHead.TryGetValue(k, out var rows)) { _byHead[k] = rows = new List<MenuItem>(); _heads[g].Add(h); }
            rows.Add(it);
        }
    }

    private static HashSet<string> Edges()
    {
        string raw = Plugin.MenuSyncs?.Value ?? "";
        if (raw == _raw) return _edges;
        _raw = raw;
        _edges = new HashSet<string>(raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Split('|').Length == 3));
        return _edges;
    }

    private static string Edge(string a, string b, string head) =>
        string.CompareOrdinal(a, b) < 0 ? a + "|" + b + "|" + head : b + "|" + a + "|" + head;

    internal static bool Has(string a, string b, string head) => Edges().Contains(Edge(a, b, head));

    internal static void Set(string a, string b, string head, bool on)
    {
        var e = new HashSet<string>(Edges());
        if (on) e.Add(Edge(a, b, head)); else e.Remove(Edge(a, b, head));
        Plugin.MenuSyncs.Value = string.Join(";", e.OrderBy(x => x, StringComparer.Ordinal));
    }

    /// <summary>The sections whose same heading is linked with this one (followed through), not this one.</summary>
    internal static List<string> Linked(string group, string head)
    {
        var seen = new HashSet<string> { group };
        var todo = new Queue<string>();
        todo.Enqueue(group);
        var edges = Edges();
        while (todo.Count > 0)
        {
            string g = todo.Dequeue();
            foreach (string e in edges)
            {
                string[] p = e.Split('|');
                if (p[2] != head) continue;
                string other = p[0] == g ? p[1] : p[1] == g ? p[0] : null;
                if (other != null && seen.Add(other)) todo.Enqueue(other);
            }
        }
        seen.Remove(group);
        return seen.ToList();
    }

    /// <summary>Every section a heading of this section is linked with (directly).</summary>
    internal static List<string> LinkedSections(string group)
    {
        var l = new List<string>();
        foreach (string e in Edges())
        {
            string[] p = e.Split('|');
            string other = p[0] == group ? p[1] : p[1] == group ? p[0] : null;
            if (other != null && !l.Contains(other)) l.Add(other);
        }
        return l;
    }

    internal static bool AnyIn(string group) => LinkedSections(group).Count > 0;

    internal static List<MenuItem> Rows(string group, string head)
    {
        Index();
        return _byHead.TryGetValue(group + "#" + head, out var l) ? l : new List<MenuItem>();
    }

    internal static MenuItem Match(string group, string head, string id)
    {
        foreach (MenuItem it in Rows(group, head)) if (SettingId(it) == id) return it;
        return null;
    }

    internal static string TabOf(string group) { Index(); return _groups.TryGetValue(group, out var t) ? t.tab : null; }
    internal static string NameOf(string group) { Index(); return _groups.TryGetValue(group, out var t) ? t.text : group; }
    internal static IEnumerable<string> GroupsIn(string tab) { Index(); return _groupOrder.Where(g => _groups[g].tab == tab); }
    internal static List<string> HeadsOf(string group) { Index(); return _heads.TryGetValue(group, out var h) ? h : new List<string>(); }
    internal static List<MenuItem> ItemsOf(ConfigEntryBase e) { Index(); return e != null && _byEntry.TryGetValue(e, out var l) ? l : null; }

    /// <summary>The other sections in a tab that have this heading.</summary>
    internal static List<string> Candidates(string group, string head, string tab) =>
        GroupsIn(tab).Where(g => g != group && HeadsOf(g).Contains(head)).ToList();

    /// <summary>How many of this heading's settings the other section's same heading has too.</summary>
    internal static int Shared(string group, string head, string other)
    {
        int n = 0;
        foreach (MenuItem it in Rows(group, head)) if (it.Entry != null && Match(other, head, SettingId(it)) != null) n++;
        return n;
    }

    internal static int Settings(string group, string head) => Rows(group, head).Count(it => it.Entry != null);

    /// <summary>Tab syncs pair sections of the same kind: units with units, SAM with SAM / AAM, guns with guns ... (SectionCat role).</summary>
    internal static List<(string a, string b)> Pairs(string tabA, string tabB)
    {
        var l = new List<(string, string)>();
        foreach (string a in GroupsIn(tabA))
        {
            if (!SettingsCatalog.SectionCat.TryGetValue(a, out Cat ca)) continue;
            foreach (string b in GroupsIn(tabB))
                if (SettingsCatalog.SectionCat.TryGetValue(b, out Cat cb) && cb.R == ca.R) l.Add((a, b));
        }
        return l;
    }

    internal static List<string> CommonHeads(string a, string b) => HeadsOf(a).Where(h => HeadsOf(b).Contains(h)).ToList();

    /// <summary>0 none, 1 some, 2 every common heading of the two sections linked.</summary>
    internal static int PairState(string a, string b)
    {
        var heads = CommonHeads(a, b);
        int n = heads.Count(h => Has(a, b, h));
        return n == 0 ? 0 : n == heads.Count ? 2 : 1;
    }
}

internal static partial class OptionsMenu
{
    private static bool _syncing;
    private static string _syncOpen;                         // the card (group#head) or tab ("tab:<name>") whose sync list is open
    private static readonly HashSet<string> _syncFolders = new HashSet<string>();
    private static string _hoverText;                        // help line over a SYNCED label
    private static SyncAsk _syncAsk;
    private static Texture2D _dimTex;
    private const float SyncRowH = 22f;

    private sealed class SyncAsk
    {
        internal string Text;
        internal Action Yes;
    }

    private static string CardHead(Card c) => c.Big || c.SubKey == null || c.Items.Count == 0 || Searching ? null : MenuSync.HeadId(c.Items[0]);
    private static bool InUnitTab(string group) => MenuSync.TabOf(group) != null;

    // ---- values follow each other ----

    /// <summary>After a menu change of e: the same setting of every linked heading takes its value (ApplyValue).</summary>
    private static void SyncFrom(ConfigEntryBase e)
    {
        if (_syncing) return;
        var items = MenuSync.ItemsOf(e);
        if (items == null) return;
        _syncing = true;
        try
        {
            foreach (MenuItem it in items)
            {
                string head = MenuSync.HeadId(it);
                if (head == null) continue;
                string id = MenuSync.SettingId(it);
                foreach (string g in MenuSync.Linked(it.GroupKey, head))
                {
                    MenuItem m = MenuSync.Match(g, head, id);
                    if (m?.Entry == null || m.Entry == e || m.Entry.SettingType != e.SettingType) continue;
                    if (!Equals(m.Entry.BoxedValue, e.BoxedValue)) ApplyValue(m.Entry, e.BoxedValue);
                }
            }
        }
        finally { _syncing = false; }
    }

    /// <summary>Every shared setting of the heading's linked sections takes this section's value (a new sync: this side is the source).</summary>
    private static void CopyHeading(string group, string head)
    {
        _syncing = true;
        try
        {
            foreach (MenuItem it in MenuSync.Rows(group, head))
            {
                if (it.Entry == null) continue;
                string id = MenuSync.SettingId(it);
                foreach (string g in MenuSync.Linked(group, head))
                {
                    MenuItem m = MenuSync.Match(g, head, id);
                    if (m?.Entry != null && m.Entry != it.Entry && m.Entry.SettingType == it.Entry.SettingType && !Equals(m.Entry.BoxedValue, it.Entry.BoxedValue))
                        ApplyValue(m.Entry, it.Entry.BoxedValue);
                }
            }
        }
        finally { _syncing = false; }
        _dirty = true;
    }

    /// <summary>Tick / untick links (heading, section pair or whole tab); a new link asks first, naming what will follow.</summary>
    private static void AskSync(string source, List<(string other, string head)> links, bool on)
    {
        if (links.Count == 0) return;
        if (!on)
        {
            Defer(() => { foreach (var (o, h) in links) MenuSync.Set(source, o, h, false); _dirty = true; });
            return;
        }
        var others = links.Select(l => l.other).Distinct().Select(MenuSync.NameOf).ToList();
        var names = new List<string>();
        foreach (var (o, h) in links)
            foreach (MenuItem it in MenuSync.Rows(source, h))
                if (it.Entry != null && MenuSync.Match(o, h, MenuSync.SettingId(it)) != null && !names.Contains(it.LabelText.Trim())) names.Add(it.LabelText.Trim());
        string list = names.Count == 0 ? S.MenuSyncNone.T : string.Join(", ", names.Take(14)) + (names.Count > 14 ? " ..." : "");
        string text = S.MenuSyncAskText.F(string.Join(", ", others), MenuSync.NameOf(source)) + "\n\n" + list;
        Defer(() => _syncAsk = new SyncAsk
        {
            Text = text,
            Yes = () =>
            {
                foreach (var (o, h) in links) MenuSync.Set(source, o, h, true);
                foreach (string h in links.Select(l => l.head).Distinct()) CopyHeading(source, h);
                _dirty = true;
            },
        });
    }

    // ---- drawing ----

    /// <summary>"SYNCED" after a title; over it the help line names the sections. Returns its width (0 when not synced).</summary>
    private static float SyncedLabel(float x, float y, float h, List<string> with)
    {
        if (with == null || with.Count == 0) return 0f;
        string t = S.MenuSynced.T;
        float w = _accentMid.CalcSize(new GUIContent(t)).x + 2f;
        Rect r = new Rect(x, y, w, h);
        GUI.Label(r, t, _accentMid);
        if (r.Contains(Event.current.mousePosition)) _hoverText = S.MenuSyncedWith.F(string.Join(", ", with.Select(MenuSync.NameOf)));
        return w + 8f;
    }

    /// <summary>The card title's sync button ("Sync settings with ▾") at the right; returns where it starts.</summary>
    private static float SyncButton(Card c, Rect r, float th)
    {
        string head = CardHead(c);
        if (head == null || !InUnitTab(c.GroupKey) || Scene.Preview.Topic != null) return r.xMax;
        if (!MenuSync.UnitTabs.Any(t => MenuSync.Candidates(c.GroupKey, head, t).Count > 0)) return r.xMax;
        string id = c.GroupKey + "#" + head;
        string t = S.MenuSyncWith.T + (_syncOpen == id ? "  ▴" : "  ▾");
        float w = SmallW(t);
        if (GUI.Button(new Rect(r.xMax - w, r.y + (th - 20f) * 0.5f, w, 20f), t, _syncOpen == id ? _sbtnOn : _sbtn))
            Defer(() => _syncOpen = _syncOpen == id ? null : id);
        return r.xMax - w - 8f;
    }

    private static bool SyncListOpen(Card c) { string h = CardHead(c); return h != null && _syncOpen == c.GroupKey + "#" + h; }

    private static float SyncListHeight(Card c)
    {
        if (!SyncListOpen(c)) return 0f;
        string head = CardHead(c);
        float h = 6f;
        foreach (string tab in MenuSync.UnitTabs)
        {
            var cands = MenuSync.Candidates(c.GroupKey, head, tab);
            if (cands.Count == 0) continue;
            h += SyncRowH;
            if (_syncFolders.Contains(c.GroupKey + "#" + head + "@" + tab)) h += SyncRowH * cands.Count;
        }
        return h + 4f;
    }

    /// <summary>The open sync list of a heading card: a folder per unit tab (its tick: every such section there), a tick per section.</summary>
    private static void SyncList(Card c, float inner)
    {
        if (!SyncListOpen(c)) return;
        string head = CardHead(c), g = c.GroupKey;
        GUILayout.Space(6f);
        int m = MenuSync.Settings(g, head);
        foreach (string tab in MenuSync.UnitTabs)
        {
            var cands = MenuSync.Candidates(g, head, tab);
            if (cands.Count == 0) continue;
            string fk = g + "#" + head + "@" + tab;
            bool open = _syncFolders.Contains(fk);
            int ticked = cands.Count(o => MenuSync.Has(g, o, head));
            string label = SettingsCatalog.TabText(tab) + (ticked > 0 && ticked < cands.Count ? "  <color=#6B7077>(" + ticked + " / " + cands.Count + ")</color>" : "");
            if (SyncFolderRow(inner, 0f, label, open, ticked == cands.Count, out bool flip, out bool tick))
                AskSync(g, cands.Select(o => (o, head)).ToList(), tick);
            if (flip) Defer(() => { if (!_syncFolders.Remove(fk)) _syncFolders.Add(fk); });
            if (!open) continue;
            foreach (string o in cands)
            {
                int n = MenuSync.Shared(g, head, o);
                string text = MenuSync.NameOf(o) + (n < m ? "  <color=#6B7077>(" + S.MenuSyncPartial.F(n, m) + ")</color>" : "");
                bool on = MenuSync.Has(g, o, head);
                if (SyncTickRow(inner, 22f, text, on)) { string other = o; AskSync(g, new List<(string, string)> { (other, head) }, !on); }
            }
        }
        GUILayout.Space(4f);
    }

    /// <summary>A folder row: fold arrow, name, a tick for everything inside. True when the tick was clicked (tick = its new state).</summary>
    private static bool SyncFolderRow(float inner, float indent, string label, bool open, bool all, out bool flip, out bool tick)
    {
        Rect r = GUILayoutUtility.GetRect(inner, SyncRowH, GUILayout.Width(inner), GUILayout.Height(SyncRowH));
        flip = false;
        tick = !all;
        Rect check = new Rect(r.xMax - CheckW, r.y + (SyncRowH - CheckW) * 0.5f, CheckW, CheckW);
        Rect name = new Rect(r.x + indent, r.y, check.x - 8f - r.x - indent, SyncRowH);
        if (GUI.Button(name, GUIContent.none, GUIStyle.none)) flip = true;
        if (Repaint) GUI.DrawTexture(new Rect(name.x + 3f, r.y + 6f, 10f, 10f), open ? _triDown : _triRight);
        GUI.Label(new Rect(name.x + 18f, r.y, name.width - 18f, SyncRowH), label, _rowLabel);
        bool v = GUI.Toggle(check, all, GUIContent.none, _toggle);
        return v != all;
    }

    private static bool SyncTickRow(float inner, float indent, string label, bool on)
    {
        Rect r = GUILayoutUtility.GetRect(inner, SyncRowH, GUILayout.Width(inner), GUILayout.Height(SyncRowH));
        Rect check = new Rect(r.xMax - CheckW, r.y + (SyncRowH - CheckW) * 0.5f, CheckW, CheckW);
        Rect name = new Rect(r.x + indent, r.y, check.x - 8f - r.x - indent, SyncRowH);
        GUI.Label(name, label, _rowLabel);
        bool v = GUI.Toggle(check, on, GUIContent.none, _toggle);
        if (GUI.Button(name, GUIContent.none, GUIStyle.none)) v = !on;
        return v != on;
    }

    /// <summary>
    /// A synced heading's rows: the settings every linked heading has first, under "Synced", the rest under "Only in &lt;section&gt;"
    /// (unless the heading starts with its own sub-heading). Sets the card's sub-heading per row.
    /// </summary>
    private static void SyncSubHeadings(Card c)
    {
        string head = CardHead(c);
        if (head == null || !InUnitTab(c.GroupKey) || c.Items[0].SubSub != null) return;
        var linked = MenuSync.Linked(c.GroupKey, head);
        if (linked.Count == 0) return;
        var shared = new List<MenuItem>();
        var own = new List<MenuItem>();
        foreach (MenuItem it in c.Items)
        {
            string id = MenuSync.SettingId(it);
            (it.Entry != null && linked.All(g => MenuSync.Match(g, head, id) != null) ? shared : own).Add(it);
        }
        if (shared.Count == 0) return;
        c.Items.Clear();
        c.Items.AddRange(shared);
        c.Items.AddRange(own);
        string only = S.MenuSyncOnlyIn.F(MenuSync.NameOf(c.GroupKey));
        foreach (MenuItem it in shared) c.SubSubs[it] = it.SubSub ?? S.MenuSyncHeading.T;
        if (own.Count > 0) foreach (MenuItem it in own) c.SubSubs[it] = it.SubSub ?? only;
    }

    private static string SubSubOf(Card c, MenuItem it) => c.SubSubs.TryGetValue(it, out string s) ? s : it.SubSubText;

    // ---- the tab bar: "Sync this tab with" ----

    private static void TabSyncBar(string tab)
    {
        if (Array.IndexOf(MenuSync.UnitTabs, tab) < 0) return;
        string id = "tab:" + tab;
        float inner = ContentW - 2f * CardPadX;
        GUILayout.Space(6f);
        GUILayout.BeginVertical(_card, GUILayout.Width(ContentW));
        Rect r = GUILayoutUtility.GetRect(inner, 22f, GUILayout.Width(inner), GUILayout.Height(22f));
        string t = S.MenuSyncTab.T + (_syncOpen == id ? "  ▴" : "  ▾");
        float w = SmallW(t);
        if (GUI.Button(new Rect(r.x, r.y + 1f, w, 20f), t, _syncOpen == id ? _sbtnOn : _sbtn)) Defer(() => _syncOpen = _syncOpen == id ? null : id);
        var with = new List<string>();
        foreach (string g in MenuSync.GroupsIn(tab))
            foreach (string o in MenuSync.LinkedSections(g)) if (!with.Contains(o)) with.Add(o);
        SyncedLabel(r.x + w + 10f, r.y, 22f, with);
        if (_syncOpen == id)
        {
            GUILayout.Space(6f);
            foreach (string other in MenuSync.UnitTabs)
            {
                if (other == tab) continue;
                var pairs = MenuSync.Pairs(tab, other).Where(p => MenuSync.CommonHeads(p.a, p.b).Count > 0).ToList();
                if (pairs.Count == 0) continue;
                string fk = id + "@" + other;
                bool open = _syncFolders.Contains(fk);
                bool all = pairs.All(p => MenuSync.PairState(p.a, p.b) == 2);
                if (SyncFolderRow(inner, 0f, SettingsCatalog.TabText(other), open, all, out bool flip, out bool tick))
                    AskPairs(pairs, tick);
                if (flip) Defer(() => { if (!_syncFolders.Remove(fk)) _syncFolders.Add(fk); });
                if (!open) continue;
                foreach (var p in pairs)
                {
                    int st = MenuSync.PairState(p.a, p.b);
                    var heads = MenuSync.CommonHeads(p.a, p.b);
                    string text = MenuSync.NameOf(p.a) + "  ↔  " + MenuSync.NameOf(p.b)
                                  + (st == 1 ? "  <color=#6B7077>(" + S.MenuSyncPartial.F(heads.Count(h => MenuSync.Has(p.a, p.b, h)), heads.Count) + ")</color>" : "");
                    if (SyncTickRow(inner, 22f, text, st == 2)) AskPairs(new List<(string, string)> { p }, st != 2);
                }
            }
            GUILayout.Space(4f);
        }
        GUILayout.EndVertical();
    }

    /// <summary>Section pairs: every common heading linked (this tab's section is the source).</summary>
    private static void AskPairs(List<(string a, string b)> pairs, bool on)
    {
        // one question per source section would be many dialogs: the pairs of a tab tick are asked together, each from its own source
        var all = new List<(string src, string other, string head)>();
        foreach (var p in pairs) foreach (string h in MenuSync.CommonHeads(p.a, p.b)) all.Add((p.a, p.b, h));
        if (all.Count == 0) return;
        if (!on)
        {
            Defer(() => { foreach (var (s, o, h) in all) MenuSync.Set(s, o, h, false); _dirty = true; });
            return;
        }
        var targets = all.Select(x => x.other).Distinct().Select(MenuSync.NameOf).ToList();
        var sources = all.Select(x => x.src).Distinct().Select(MenuSync.NameOf).ToList();
        string text = S.MenuSyncAskText.F(string.Join(", ", targets), string.Join(", ", sources)) + "\n\n"
                      + string.Join(", ", all.Select(x => MenuSync.Rows(x.src, x.head).FirstOrDefault()?.SubText).Where(s => s != null).Distinct());
        Defer(() => _syncAsk = new SyncAsk
        {
            Text = text,
            Yes = () =>
            {
                foreach (var (s, o, h) in all) MenuSync.Set(s, o, h, true);
                foreach (var (s, _, h) in all.Select(x => (x.src, x.other, x.head)).Distinct()) CopyHeading(s, h);
                _dirty = true;
            },
        });
    }

    // ---- the warning dialog ----

    /// <summary>The sync question over the whole window (the page under it is disabled while it is open).</summary>
    private static void SyncDialog()
    {
        if (_syncAsk == null) return;
        bool was = GUI.enabled;
        GUI.enabled = true;
        try
        {
            if (_dimTex == null) _dimTex = Tex(new Color(0f, 0f, 0f, 0.55f));
            if (Repaint) GUI.DrawTexture(new Rect(0f, TitleH, W, _win.height - TitleH), _dimTex);
            const float dw = 520f, pad = 16f;
            float th = _wrap.CalcHeight(new GUIContent(_syncAsk.Text), dw - 2f * pad);
            float dh = pad + 26f + 8f + th + 14f + 22f + pad;
            Rect d = new Rect((W - dw) * 0.5f, Mathf.Max(TitleH + 20f, (_win.height - dh) * 0.4f), dw, dh);
            GUI.Box(d, GUIContent.none, _card);
            GUI.Label(new Rect(d.x + pad, d.y + pad, dw - 2f * pad, 26f), S.MenuSyncAsk.T, _cardTitleBig);
            if (Repaint) GUI.DrawTexture(new Rect(d.x + pad, d.y + pad + 27f, dw - 2f * pad, 1f), _linesTex);
            GUI.Label(new Rect(d.x + pad, d.y + pad + 34f, dw - 2f * pad, th), _syncAsk.Text, _wrap);
            float by = d.yMax - pad - 22f;
            float wn = SmallW(S.MenuSyncNo.T), wy = SmallW(S.MenuSyncYes.T);
            if (GUI.Button(new Rect(d.xMax - pad - wn, by, wn, 22f), S.MenuSyncNo.T, _sbtn)) Defer(() => _syncAsk = null);
            if (GUI.Button(new Rect(d.xMax - pad - wn - 8f - wy, by, wy, 22f), S.MenuSyncYes.T, _sbtnOn))
            {
                SyncAsk a = _syncAsk;
                Defer(() => { _syncAsk = null; a.Yes(); });
            }
        }
        finally { GUI.enabled = was; }
    }
}
