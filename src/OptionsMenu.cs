using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The options menu (TODO 57; layout redesigned 2026-11-03, user: "I want settings to be grouped"): one solid window.
///   - a side list: search (every tab), the tabs (SettingsCatalog), and under the open tab its sections - a click scrolls there
///     (and unfolds it); a dot marks sections with changed settings; the tab's reset at the bottom;
///   - the page: a section with headings is a foldable band (All on / All off, "n changed") with one card per heading; a run of
///     sections without headings is a grid of cards (one per section). Cards sit in two columns, in order (the left column takes the
///     first ones, split where the columns come out most even);
///   - one row: [colour square][colour hex] where the setting draws in a colour, its text (wraps), then a reset arrow while it is not
///     the default, then its control on the card's right edge (check box; number box with its slider on the line under; key; choices).
///     A click on a switch's text flips it too; the row under the mouse is lit and its cfg description shows in the help line;
///   - the help line at the bottom (also status messages and "press a key").
/// Opened with the gear next to the main button or Shift + the toggle key. Drawn with Unity IMGUI (OnGUI) - on top of the game's
/// windows, which a window the user opens should be (the HUD stays TextGL, under them). While the mouse is over it the game is told
/// the mouse is over a window, and while one of its text boxes has focus the game's own typing flag (InputHandler.typingActive) keeps
/// the game's hotkeys quiet. Every change a control makes is applied at the end of the event (Defer), so rows that appear or go
/// with it never change the layout halfway through an event. Settings are written to the cfg when a change is done (mouse released).
/// </summary>
internal static partial class OptionsMenu
{
    internal static bool Open;
    internal static readonly string[] Tabs = { SettingsCatalog.Surface, SettingsCatalog.Subsurface, SettingsCatalog.Air, SettingsCatalog.Ground,
        SettingsCatalog.General, SettingsCatalog.Etc, SettingsCatalog.Exceptions, SettingsCatalog.Mods };

    // ---- sizes (1080-line units) ----
    private const float W = 1160f, H = 760f, TitleH = 22f, SideW = 200f, HelpH = 40f;
    private const float PadL = 16f, PadR = 10f, BarW = 10f, BarGap = 4f, ColGap = 12f;
    private const float CardPadX = 10f, CardPadTop = 6f, CardPadBottom = 8f;
    private const float ContentW = W - SideW - BarW - BarGap - PadL - PadR;   // 920
    private const float ColW = (ContentW - ColGap) * 0.5f;                     // 454
    private const float SwatchW = 16f, HexW = 66f, LeadW = SwatchW + 5f + HexW + 8f;
    private const float CheckW = 20f, ResetW = 18f, ValueW = 46f, KeyW = 100f, RowGap = 2f, ThumbW = 16f;
    private const float PickW = 220f, PickH = 250f, PickPad = 20f, WheelD = 180f;
    private const int WindowId = 0x5E5501;
    private const string SearchName = "sv-menu-search";

    private static Rect _win;            // in 1080-line units
    private static bool _winPlaced;
    private static Rect _screenRect;     // screen pixels, top-left origin
    private static float _scale = 1f;
    private static Vector2 _scroll;
    private static string _search = "", _presetName = "", _colourPresetName = "";
    private static string[] _colourPresets = new string[0];
    private static ConfigEntryBase _keyCapture;
    private static ConfigEntry<string> _pick;
    private static Vector2 _pickAnchor;
    private static Rect _pickSwatchScreen, _pickRect;   // window coords
    private static float _pickHue, _pickSat, _pickVal = 1f, _pickA = 1f;
    private static bool _pickAlpha, _pickBlocked;
    private static int _pickDrag;   // 0 none, 1 wheel, 2 brightness
    private static Texture2D _wheelTex, _valueTex, _ringTex, _knobTex;
    private static float _valueTexHue = -1f, _valueTexSat = -1f;
    private static readonly Dictionary<ConfigEntryBase, string> _edit = new Dictionary<ConfigEntryBase, string>();
    private static string _confirm;      // which button is waiting for its second click
    private static float _confirmUntil;
    private static bool _dirty, _weSetTyping, _textFocus;

    /// <summary>A setting was changed outside the menu while it is open (main button drag, fold arrow): saving is held back while the
    /// menu is open, so it is written with the menu's next save (bug list 2026-11-12 #35).</summary>
    internal static void MarkDirty() { if (Open) _dirty = true; }
    private static string[] _presets = new string[0];
    private static float _presetsRead = -100f;
    private static string _status = "";
    private static float _statusUntil;

    private static readonly List<Action> _deferred = new List<Action>();
    private static MenuItem _hover;                  // the row under the mouse (this event)
    private static bool _pageHot;                    // the mouse is over the page (not the side list / help line)
    private static string _jump;                     // a section to scroll to once laid out
    private static string _currentGroup;             // the section at the top of the page (side list)
    private static readonly Dictionary<string, float> _secY = new Dictionary<string, float>(), _secYNext = new Dictionary<string, float>();
    private static readonly Dictionary<string, int> _changed = new Dictionary<string, int>();
    private static readonly Dictionary<string, float> _heights = new Dictionary<string, float>();
    private static readonly Dictionary<string, MenuItem> _extItems = new Dictionary<string, MenuItem>();

    private static GUIStyle _winStyle, _title, _dim, _dimMid, _accent, _accentMid, _button, _sbtn, _sbtnOn, _field, _searchField,
        _value, _toggle, _hint, _sideOn, _sideOff, _navBtn, _navOn, _navOff, _page, _card, _cardTitle, _cardTitleBig, _cardSubTitle, _bandTitle, _bandBtn,
        _rowLabel, _wrap, _resetBtn, _closeBtn, _clearBtn, _help, _helpAccent, _helpDim, _helpBtn, _previewLabel;
    private static Texture2D _white, _headerTex, _bgTex, _contrastTex, _linesTex, _hoverTex, _trackTex, _fillTex, _triDown, _triRight;
    private static GUISkin _skin;

    internal static bool ContainsMouse()
    {
        if (!Open) return false;
        Vector3 m = Input.mousePosition;
        return _screenRect.Contains(new Vector2(m.x, Screen.height - m.y));
    }

    /// <summary>One of the menu's text boxes has the keyboard (the toggle key must not switch the view then).</summary>
    internal static bool Typing => Open && (_textFocus || _keyCapture != null);

    private static bool Searching => !string.IsNullOrEmpty((_search ?? "").Trim());

    internal static void Toggle()
    {
        if (Open) Close();
        else { Open = true; SettingsCatalog.Build(); }
    }

    internal static void Close()
    {
        if (!Open) return;
        Open = false;
        _keyCapture = null;
        _edit.Clear();
        ClosePicker();
        ClosePreview();
        GUIUtility.keyboardControl = 0;
        SetTyping(false);
        Flush(true);
    }

    /// <summary>From Runner.OnGUI, every IMGUI event.</summary>
    internal static void Draw()
    {
        if (!Open) return;
        try
        {
            SettingsCatalog.Build();
            Styles();
            // every change is saved once it is done, not on each frame of a slider drag
            if (Plugin.Cfg != null) Plugin.Cfg.SaveOnConfigSet = false;
            Style.SetSaveOnSet(false);
            ExtConfig.SetSaveOnSet(false);
            _scale = Mathf.Max(0.4f, Screen.height / 1080f * Mathf.Clamp(Plugin.MenuScale.Value, 0.5f, 2f));
            float sw = Screen.width / _scale, sh = Screen.height / _scale;
            if (!_winPlaced)
            {
                _winPlaced = true;
                float x = Plugin.MenuX.Value, y = Plugin.MenuY.Value;
                _win = new Rect(x < 0f ? (sw - W) * 0.5f : x, y < 0f ? (sh - H) * 0.5f : y, W, H);
            }
            _win.width = W;
            _win.height = Mathf.Min(H, sh - 8f);
            _win.x = Mathf.Clamp(_win.x, 0f, Mathf.Max(0f, sw - _win.width));
            _win.y = Mathf.Clamp(_win.y, 0f, Mathf.Max(0f, sh - _win.height));
            Matrix4x4 old = GUI.matrix;
            Rect before = _win;
            GUISkin prevSkin = GUI.skin;
            // (put back even if the window throws, so the game's own UI never keeps our scale or skin)
            try
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
                GUI.skin = _skin;   // the game's look for the scrollbar, slider and anything not given a style
                _win = GUI.Window(WindowId, _win, Body, "", _winStyle);
            }
            finally
            {
                GUI.skin = prevSkin;
                GUI.matrix = old;
            }
            if (_win.position != before.position) { Plugin.MenuX.Value = Mathf.Round(_win.x); Plugin.MenuY.Value = Mathf.Round(_win.y); _dirty = true; }
            _screenRect = new Rect(_win.x * _scale, _win.y * _scale, _win.width * _scale, _win.height * _scale);
            if (Event.current.type == EventType.Repaint)
            {
                _textFocus = GUIUtility.keyboardControl != 0;
                SetTyping(Typing);
                if (!Input.GetMouseButton(0)) Flush(false);
            }
        }
        catch (Exception e) { Plugin.LogOnce("options-menu", e); }
    }

    /// <summary>A change to make at the end of this event (after every control is laid out and drawn).</summary>
    private static void Defer(Action a) => _deferred.Add(a);

    private static void RunDeferred()
    {
        // (an action may add more - resetting a tab resets each row)
        for (int i = 0; i < _deferred.Count; i++)
        {
            try { _deferred[i](); }
            catch (Exception e) { Plugin.LogOnce("menu-action", e); }
        }
        _deferred.Clear();
    }

    // ---- window body --------------------------------------------------------------------------------------------------------------

    private static void Body(int id)
    {
        bool pickGuard = false;
        try
        {
            Event ev = Event.current;
            // a click anywhere takes the keyboard from a text box (a text box under the mouse takes it back)
            if (ev.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            _bodyOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
            _bodyUnit = Mathf.Max(0.01f, (GUIUtility.GUIToScreenPoint(new Vector2(100f, 0f)).x - _bodyOrigin.x) / 100f);
            // the problems list changes at most once a second; keep one copy per layout pass so Layout and Repaint agree
            if (ev.type == EventType.Layout || _probs == null) _probs = new List<Problems.Item>(Problems.All);
            KeyCapture();
            pickGuard = PickGuard();
            bool wasEnabled = GUI.enabled;
            if (pickGuard || _syncAsk != null) GUI.enabled = false;
            try
            {
                _hover = null;
                _hoverText = null;
                CountChanged();
                RefreshPresets();
                int tab = Math.Max(0, Array.IndexOf(Tabs, Plugin.MenuTab.Value));
                TitleBar();
                Sidebar(tab);
                if (Scene.Preview.Topic != null) PreviewPage();
                else Page(tab);
            }
            finally { GUI.enabled = wasEnabled; }
            SyncDialog();
            HelpBar();
            DrawPicker();
        }
        catch (ExitGUIException) { throw; }
        catch (Exception e) { Plugin.LogOnce("options-menu-body", e); }
        RunDeferred();
        if (!pickGuard) GUI.DragWindow(new Rect(0f, 0f, W - TitleH, TitleH));
    }

    private static bool Repaint => Event.current.type == EventType.Repaint;

    /// <summary>The game's in-mission window: a dark title strip, the title in small grey capitals, a close cross.</summary>
    private static void TitleBar()
    {
        if (Repaint) GUI.DrawTexture(new Rect(0f, 0f, W, TitleH), _headerTex);
        GUI.Label(new Rect(8f, 0f, W - 40f, TitleH), S.MenuTitle.T, _title);
        if (GUI.Button(new Rect(W - TitleH, 0f, TitleH, TitleH), GUIContent.none, _closeBtn)) Defer(Close);
    }

    /// <summary>How many settings of each section are not their default (side list dots, band headers).</summary>
    private static void CountChanged()
    {
        if (Event.current.type != EventType.Layout && Event.current.type != EventType.Repaint) return;
        _changed.Clear();
        foreach (MenuItem it in SettingsCatalog.All)
            if (it.Entry != null && !IsDefault(it.Entry))
                _changed[it.GroupKey] = (_changed.TryGetValue(it.GroupKey, out int n) ? n : 0) + 1;
    }

    private static int ChangedIn(string groupKey) => _changed.TryGetValue(groupKey, out int n) ? n : 0;

    // ---- the side list ------------------------------------------------------------------------------------------------------------

    private static int _quickPreset, _quickColour;

    /// <summary>Two compact pickers in the side list: settings presets, then colour presets (built-in, offered, saved).</summary>
    private static void QuickPresets(float y)
    {
        if (Repaint) GUI.DrawTexture(new Rect(10f, y - 6f, SideW - 20f, 1f), _linesTex);
        var colours = new List<(string name, Action load)>();
        for (int i = 0; i < BuiltInColours.Length; i++) { int k = i; colours.Add((BuiltInColours[i].name.T, () => LoadBuiltInColours(k))); }
        foreach (var (module, oname, cols) in _colourOffers) { string n = oname; var c = cols; colours.Add((oname, () => LoadPalette(n, c))); }
        foreach (string name in _colourPresets) { string n = name; colours.Add((name, () => LoadColourPreset(n))); }
        var sets = new List<(string name, Action load)>();
        foreach (string name in _presets) { string n = name; sets.Add((name, () => LoadPreset(n))); }
        Picker(ref y, S.MenuPresets.T, sets, ref _quickPreset, "qp");
        Picker(ref y, S.MenuColourPresets.T, colours, ref _quickColour, "qc");
    }

    private static void Picker(ref float y, string title, List<(string name, Action load)> list, ref int pick, string key)
    {
        GUI.Label(new Rect(12f, y, SideW - 24f, 18f), title, _dim);
        y += 20f;
        if (list.Count == 0) { GUI.Label(new Rect(12f, y, SideW - 24f, 22f), S.MenuNoPresets.T, _dimMid); y += 30f; return; }
        pick = ((pick % list.Count) + list.Count) % list.Count;
        float lw = ConfirmW(S.MenuLoad.T), x = 10f, aw = 20f;
        if (GUI.Button(new Rect(x, y + 1f, aw, 20f), "<", _sbtn)) { int p = pick - 1; Defer(() => SetPick(key, p)); }
        GUI.Label(new Rect(x + aw + 4f, y, SideW - 20f - 2f * aw - lw - 14f, 22f), list[pick].name, _rowLabel);
        if (GUI.Button(new Rect(SideW - 10f - lw - 4f - aw, y + 1f, aw, 20f), ">", _sbtn)) { int p = pick + 1; Defer(() => SetPick(key, p)); }
        Action load = list[pick].load;
        if (ConfirmAt(new Rect(SideW - 10f - lw, y + 1f, lw, 20f), S.MenuLoad.T, key + ":" + list[pick].name, _sbtn)) Defer(load);
        y += 30f;
    }

    private static void SetPick(string key, int v) { if (key == "qp") _quickPreset = v; else _quickColour = v; }

    private static void Sidebar(int tab)
    {
        float bottom = _win.height;
        if (Repaint) GUI.DrawTexture(new Rect(0f, TitleH, SideW, bottom - TitleH), _contrastTex);
        float y = TitleH + 10f;

        // search (every tab)
        Rect sr = new Rect(10f, y, SideW - 20f, 24f);
        if (Repaint) GUI.DrawTexture(sr, _headerTex);
        string cur = _search ?? "";
        GUI.SetNextControlName(SearchName);
        string s = GUI.TextField(new Rect(sr.x, sr.y, sr.width - 22f, sr.height), cur, 60, _searchField);
        if (s.Length == 0 && GUI.GetNameOfFocusedControl() != SearchName) GUI.Label(new Rect(sr.x + 6f, sr.y, sr.width - 12f, sr.height), S.MenuSearch.T, _hint);
        if (s != cur) { string v = s; Defer(() => { _search = v; _scroll = Vector2.zero; ClosePreview(); }); }
        if (s.Length > 0 && GUI.Button(new Rect(sr.xMax - 22f, sr.y + 2f, 20f, 20f), GUIContent.none, _clearBtn))
            Defer(() => { _search = ""; GUIUtility.keyboardControl = 0; });
        y += 34f;

        // the tabs, the open one with its sections
        bool searching = Searching;
        for (int i = 0; i < Tabs.Length; i++)
        {
            Rect r = new Rect(0f, y, SideW, 30f);
            bool on = i == tab && !searching;
            if (on && Repaint) { GUI.DrawTexture(r, _bgTex); GUI.DrawTexture(new Rect(0f, y, 3f, r.height), _fillTex); }
            if (GUI.Button(r, SettingsCatalog.TabText(Tabs[i]), on ? _sideOn : _sideOff))
            {
                int t = i;
                Defer(() =>
                {
                    ClosePicker();
                    ClosePreview();
                    if (t == tab && !Searching) return;
                    Plugin.MenuTab.Value = Tabs[t];
                    _dirty = true;
                    _scroll = Vector2.zero;
                    _search = "";
                    _jump = null;
                    GUIUtility.keyboardControl = 0;
                });
            }
            y += 30f;
            if (on) y = Nav(Tabs[i], y);
        }

        // presets and colour presets, on every tab (user 2026-11-10): pick with the arrows, Load (click twice); save / delete on General
        QuickPresets(bottom - 38f - 2f * 50f - 6f);

        // the tab's reset, at the bottom
        string tabName = Tabs[tab];
        if (!searching && SettingsCatalog.All.Any(it => it.Tab == tabName))
        {
            Rect rr = new Rect(10f, bottom - 38f, SideW - 20f, 28f);
            if (ConfirmAt(rr, S.MenuResetTab.F(SettingsCatalog.TabText(tabName)), "tab" + tab, _button, true))
                Defer(() =>
                {
                    Reset(SettingsCatalog.All.Where(it => it.Tab == tabName));
                    Status(S.MenuTabReset.F(SettingsCatalog.TabText(tabName)));
                });
        }
    }

    /// <summary>The open tab's sections under it: a click scrolls the page there (and unfolds it); a dot = settings changed.</summary>
    private static float Nav(string tab, float y)
    {
        List<MenuItem> sections = SettingsCatalog.Sections(tab);
        if (sections.Count < 2) return y;
        y += 2f;
        foreach (MenuItem first in sections)
        {
            var (text, level) = SettingsCatalog.NavOf(first);
            Rect r = new Rect(0f, y, SideW, 20f);
            if (GUI.Button(r, GUIContent.none, _navBtn)) { string k = first.GroupKey; Defer(() => JumpTo(k)); }
            float x = 26f + level * 14f;
            string shown = ChangedIn(first.GroupKey) > 0 ? text + "  <color=#D5A876>•</color>" : text;
            GUI.Label(new Rect(x, y, SideW - x - 6f, 20f), shown, first.GroupKey == _currentGroup ? _navOn : _navOff);
            y += 20f;
        }
        return y + 6f;
    }

    private static void JumpTo(string groupKey)
    {
        if (!IsOpen(groupKey)) SetOpen(groupKey, true);
        _jump = groupKey;
    }

    // ---- the page -----------------------------------------------------------------------------------------------------------------

    private static void Page(int tab)
    {
        Event ev = Event.current;
        Rect view = new Rect(SideW, TitleH, W - SideW, _win.height - TitleH - HelpH);
        _pageHot = view.Contains(ev.mousePosition) && !PickerHot(ev.mousePosition);
        GUILayout.BeginArea(view);
        _scroll = GUILayout.BeginScrollView(_scroll, false, true, GUIStyle.none, _skin.verticalScrollbar, GUIStyle.none);
        GUILayout.BeginVertical(_page, GUILayout.Width(ContentW + PadL + PadR));
        string tabName = Tabs[tab];
        if (!Searching && tabName != SettingsCatalog.Etc) ProblemsBanner();
        if (Searching) SearchResults();
        else if (tabName == SettingsCatalog.Etc) { ProblemsCard(); Blocks(tabName); }
        else if (tabName == SettingsCatalog.Exceptions) ExceptionsTab();
        else if (tabName == SettingsCatalog.Mods) ModsTab();
        else Blocks(tabName);
        GUILayout.EndVertical();
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        if (ev.type == EventType.Repaint)
        {
            _secY.Clear();
            foreach (var kv in _secYNext) _secY[kv.Key] = kv.Value;
            _secYNext.Clear();
            if (_jump != null)
            {
                if (_secY.TryGetValue(_jump, out float jy)) _scroll.y = Mathf.Max(0f, jy - 6f);
                _jump = null;
            }
            // the section being read: the last one that starts above the top of the view (+ a little)
            _currentGroup = null;
            float best = float.MinValue;
            foreach (var kv in _secY)
                if (kv.Value <= _scroll.y + 40f && kv.Value > best) { best = kv.Value; _currentGroup = kv.Key; }
        }
    }

    private sealed class Card
    {
        internal string Title, GroupKey, SubKey;
        internal bool Big;                               // a whole section as a card: its name in the big text, All on / All off
        internal readonly List<MenuItem> Items = new List<MenuItem>();
        internal readonly Dictionary<MenuItem, string> SubSubs = new Dictionary<MenuItem, string>();   // sync sub-headings (SyncSubHeadings)
        internal Func<float, float> Height;              // custom content (presets, reset all): its height for the inner width
        internal Action<float> Content;                  // ... and its drawing
    }

    private static bool Shown(MenuItem it) => it.Visible == null || it.Visible();

    /// <summary>A tab's sections: one with headings is a band with its cards; a run of sections without headings is a grid of cards.</summary>
    private static void Blocks(string tabName)
    {
        List<MenuItem> items = SettingsCatalog.All.Where(it => it.Tab == tabName).ToList();
        var run = new List<Card>();
        bool first = true;
        TabSyncBar(tabName);
        int i = 0;
        while (i < items.Count)
        {
            string g = items[i].GroupKey;
            int j = i;
            bool band = false;
            while (j < items.Count && items[j].GroupKey == g) { band |= items[j].Sub != null; j++; }
            if (band)
            {
                FlushRun(run, ref first);
                Band(items, i, j, first);
                first = false;
            }
            else
            {
                var c = new Card { Title = items[i].GroupText, GroupKey = g, Big = true };
                for (int k = i; k < j; k++) if (Shown(items[k])) c.Items.Add(items[k]);
                if (c.Items.Count > 0) run.Add(c);
                if (tabName == SettingsCatalog.Etc && g == DebugGroupKey) run.Add(DebugCard());
            }
            i = j;
        }
        if (tabName == SettingsCatalog.General) { run.Add(PresetsCard()); run.Add(ColourPresetsCard()); run.Add(EverythingCard()); }
        run.AddRange(ModuleCards(tabName));
        FlushRun(run, ref first);
    }

    private static void FlushRun(List<Card> run, ref bool first)
    {
        if (run.Count == 0) return;
        GUILayout.Space(first ? 6f : 16f);
        first = false;
        Columns(run);
        run.Clear();
    }

    /// <summary>A section with headings: a fold arrow and its name, "n changed", a line, All on / All off; then a card per heading.</summary>
    private static void Band(List<MenuItem> items, int from, int to, bool first)
    {
        MenuItem head = items[from];
        string key = head.GroupKey;
        bool open = IsOpen(key);
        GUILayout.Space(first ? 6f : 16f);
        Rect r = GUILayoutUtility.GetRect(ContentW, 26f, GUILayout.Width(ContentW), GUILayout.Height(26f));
        if (Repaint) _secYNext[key] = r.y;
        float bx = AllOnOff(Switches(items, from, to), r.xMax, r.y + 3f);
        string title = head.GroupText;
        float tw = _bandTitle.CalcSize(new GUIContent(title)).x;
        float titleEnd = Mathf.Min(r.x + 22f + tw + 8f, bx);
        if (GUI.Button(new Rect(r.x, r.y, titleEnd - r.x, r.height), GUIContent.none, _bandBtn)) Defer(() => SetOpen(key, !open));
        if (Repaint) GUI.DrawTexture(new Rect(r.x + 5f, r.y + 8f, 10f, 10f), open ? _triDown : _triRight);
        GUI.Label(new Rect(r.x + 22f, r.y, titleEnd - r.x - 22f, r.height), title, _bandTitle);
        float lx = titleEnd + 2f;
        int changed = ChangedIn(key);
        if (changed > 0)
        {
            string ch = S.MenuChanged.F(changed);
            float cw = _accentMid.CalcSize(new GUIContent(ch)).x;
            GUI.Label(new Rect(lx, r.y, cw + 2f, r.height), ch, _accentMid);
            lx += cw + 10f;
        }
        if (InUnitTab(key)) lx += SyncedLabel(lx, r.y, r.height, MenuSync.LinkedSections(key));
        if (Repaint && bx - lx > 8f) GUI.DrawTexture(new Rect(lx, r.y + 13f, bx - lx, 1f), _linesTex);
        GUILayout.Space(8f);
        if (!open) return;
        var cards = new List<Card>();
        Card cur = null;
        for (int k = from; k < to; k++)
        {
            MenuItem it = items[k];
            if (cur == null || it.SubKey != cur.SubKey) { cur = new Card { Title = it.SubText, GroupKey = key, SubKey = it.SubKey }; cards.Add(cur); }
            if (Shown(it)) cur.Items.Add(it);
        }
        cards.RemoveAll(c => c.Items.Count == 0);
        foreach (Card c in cards) SyncSubHeadings(c);
        Columns(cards);
    }

    /// <summary>A section's switches (only setting switches: Sensor view, Show all units and the game's option stay as they are).</summary>
    private static List<MenuItem> Switches(List<MenuItem> items, int from, int to)
    {
        var list = new List<MenuItem>();
        for (int i = from; i < to; i++)
            if (items[i].Entry != null && items[i].Entry.SettingType == typeof(bool) && Shown(items[i])) list.Add(items[i]);
        return list;
    }

    /// <summary>All on / All off right-aligned at x (when there are two switches or more); returns where they start.</summary>
    private static float AllOnOff(List<MenuItem> switches, float right, float y)
    {
        if (switches.Count < 2) return right;
        float wOff = SmallW(S.MenuAllOff.T), wOn = SmallW(S.MenuAllOn.T);
        float x = right - wOff;
        if (GUI.Button(new Rect(x, y, wOff, 20f), S.MenuAllOff.T, _sbtn)) Defer(() => SetAll(switches, false));
        x -= 6f + wOn;
        if (GUI.Button(new Rect(x, y, wOn, 20f), S.MenuAllOn.T, _sbtn)) Defer(() => SetAll(switches, true));
        return x - 10f;
    }

    /// <summary>Cards in two columns, in order: the left column takes the first cards, split where the columns come out most even.</summary>
    private static void Columns(List<Card> cards)
    {
        if (cards.Count == 0) return;
        float inner = ColW - 2f * CardPadX;
        var hs = new float[cards.Count];
        float total = 0f;
        for (int i = 0; i < cards.Count; i++) { hs[i] = CardHeight(cards[i], inner) + ColGap; total += hs[i]; }
        int split = 1;
        float best = float.MaxValue, acc = 0f;
        for (int k = 1; k <= cards.Count; k++)
        {
            acc += hs[k - 1];
            float m = Mathf.Max(acc, total - acc);
            if (m < best - 0.5f) { best = m; split = k; }
        }
        GUILayout.BeginHorizontal();
        Column(cards, 0, split, inner);
        GUILayout.Space(ColGap);
        Column(cards, split, cards.Count, inner);
        GUILayout.EndHorizontal();
    }

    private static void Column(List<Card> cards, int from, int to, float inner)
    {
        GUILayout.BeginVertical(GUILayout.Width(ColW));
        for (int i = from; i < to; i++)
        {
            if (i > from) GUILayout.Space(ColGap);
            DrawCard(cards[i], inner);
        }
        GUILayout.EndVertical();
    }

    private static bool HasColour(Card c)
    {
        foreach (MenuItem it in c.Items) if (it.ColourEntry != null) return true;
        return false;
    }

    private static float TitleH2(Card c) => c.Title == null ? 0f : (c.Big ? 24f : 20f) + 6f + SyncListHeight(c);

    private static float CardHeight(Card c, float inner)
    {
        float h = CardPadTop + CardPadBottom + TitleH2(c);
        if (c.Height != null) return h + c.Height(inner);
        bool col = HasColour(c);
        string subSub = null;
        foreach (MenuItem it in c.Items)
        {
            string ss = SubSubOf(c, it);
            if (ss != null && ss != subSub) h += SubSubH;
            subSub = ss;
            h += RowHeight(it, col, inner) + RowGap;
        }
        return h;
    }

    private static void DrawCard(Card c, float inner)
    {
        GUILayout.BeginVertical(_card, GUILayout.Width(inner + 2f * CardPadX));
        if (c.Title != null) CardTitle(c, inner);
        if (c.Content != null) c.Content(inner);
        else
        {
            bool col = HasColour(c);
            string subSub = null;
            foreach (MenuItem it in c.Items)
            {
                string ss = SubSubOf(c, it);
                if (ss != null && ss != subSub) SubSubTitle(ss, inner);
                subSub = ss;
                Row(it, col, inner);
            }
        }
        GUILayout.EndVertical();
    }

    private const float SubSubH = 22f;

    /// <summary>A sub-heading inside a card (menu layout editor "####"): a smaller title in the heading colour, a short rule after it.</summary>
    private static void SubSubTitle(string text, float inner)
    {
        Rect r = GUILayoutUtility.GetRect(inner, SubSubH, GUILayout.Width(inner), GUILayout.Height(SubSubH));
        float tw = Mathf.Min(_cardSubTitle.CalcSize(new GUIContent(text)).x, inner);
        GUI.Label(new Rect(r.x, r.y + 2f, tw + 2f, SubSubH - 2f), text, _cardSubTitle);
        if (Repaint && inner - tw - 8f > 8f) GUI.DrawTexture(new Rect(r.x + tw + 8f, r.y + SubSubH * 0.5f + 1f, inner - tw - 8f, 1f), _linesTex);
    }

    /// <summary>A card's title and the line under it: a heading in the accent colour, or a whole section's name with All on / All off.</summary>
    private static void CardTitle(Card c, float inner)
    {
        float th = c.Big ? 24f : 20f;
        Rect r = GUILayoutUtility.GetRect(inner, th, GUILayout.Width(inner), GUILayout.Height(th));
        if (Repaint && c.Big && c.GroupKey != null) _secYNext[c.GroupKey] = r.y;
        float bx = r.xMax;
        if (c.Big && c.Content == null) bx = AllOnOff(Switches(c.Items, 0, c.Items.Count), r.xMax, r.y + (th - 20f) * 0.5f);
        if (!c.Big) bx = SyncButton(c, r, th);
        GUIStyle ts = c.Big ? _cardTitleBig : _cardTitle;
        GUI.Label(new Rect(r.x, r.y, bx - r.x, th), c.Title, ts);
        string head = CardHead(c);
        if (head != null && InUnitTab(c.GroupKey))
        {
            float tw = Mathf.Min(ts.CalcSize(new GUIContent(c.Title)).x, bx - r.x);
            SyncedLabel(r.x + tw + 10f, r.y, th, MenuSync.Linked(c.GroupKey, head));
        }
        Rect rule = GUILayoutUtility.GetRect(inner, 1f, GUILayout.Width(inner), GUILayout.Height(1f));
        if (Repaint) GUI.DrawTexture(rule, _linesTex);
        SyncList(c, inner);
        GUILayout.Space(5f);
    }

    /// <summary>A card as wide as the page with any content (Exceptions, Mods).</summary>
    private static void WideCard(string title, Action<float> content)
    {
        float inner = ContentW - 2f * CardPadX;
        GUILayout.BeginVertical(_card, GUILayout.Width(ContentW));
        CardTitle(new Card { Title = title, Big = true, Content = content }, inner);
        content(inner);
        GUILayout.EndVertical();
        GUILayout.Space(ColGap);
    }

    // ---- one row ------------------------------------------------------------------------------------------------------------------

    private struct RowLay { internal float LabelX, LabelW, ResetX, ControlW, HelpX; }

    /// <summary>The row has a "?" that opens a 3D picture (not inside a preview): its HelpTopic, else its demo (not for self-explanatory rows).</summary>
    private static bool ShowHelp(MenuItem it) => Scene.Preview.Topic == null && (it.HelpTopic != null || (it.NeedsHelp && Scene.DemoTopic(it) != null));

    private static RowLay Lay(MenuItem it, bool colourColumn, float inner)
    {
        float cw = ControlW(it);
        float resetX = inner - cw - (cw > 0f ? 8f : 0f) - ResetW;
        float lx = colourColumn ? LeadW : 0f;
        float help = ShowHelp(it) ? ResetW + 6f : 0f;
        return new RowLay { LabelX = lx, ResetX = resetX, ControlW = cw, HelpX = resetX - help, LabelW = Mathf.Max(40f, resetX - 8f - lx - help) };
    }

    private static bool IsNumber(MenuItem it) => it.Entry != null && !it.Colour && it.Entry.SettingType == typeof(float);

    private static float ControlW(MenuItem it)
    {
        if (it.Entry == null) return CheckW;
        if (it.Colour) return 0f;
        Type t = it.Entry.SettingType;
        if (t == typeof(bool)) return CheckW;
        if (t == typeof(float)) return ValueW;
        if (t == typeof(KeyCode)) return KeyW;
        if (t.IsEnum)
        {
            float w = 0f;
            foreach (object v in Enum.GetValues(t)) w += SmallW(Words(v.ToString())) + 4f;
            return w - 4f;
        }
        return 80f;
    }

    private static string RowText(MenuItem it)
    {
        string text = it.Note == null ? it.LabelText : it.LabelText + "  <color=#6B7077>(" + it.NoteText + ")</color>";
        string by = Features.HandledBy(it);
        return by == null ? text : text + "  <color=#D5A876>(" + S.MenuHandledBy.F(by) + ")</color>";
    }

    private static float LabelHeight(string text, float w)
    {
        string k = ((int)w).ToString(CultureInfo.InvariantCulture) + "|" + text;
        if (!_heights.TryGetValue(k, out float h)) { h = _rowLabel.CalcHeight(new GUIContent(text), w); _heights[k] = h; }
        return h;
    }

    /// <summary>The first line's height (text, controls); a number row has its slider on a second line under it.</summary>
    private static float TopH(MenuItem it, float lh) => IsNumber(it) ? Mathf.Max(22f, lh + 2f) : Mathf.Max(24f, lh + 4f);

    private static float RowHeight(MenuItem it, bool colourColumn, float inner)
    {
        RowLay l = Lay(it, colourColumn, inner);
        float top = TopH(it, LabelHeight(RowText(it), l.LabelW));
        return IsNumber(it) ? top + 20f : top;
    }

    /// <summary>
    /// One setting (user 2026-11-03): [colour preview][colour hex] where the setting draws in a colour (rows of a card with colours
    /// keep the space, so the text lines up), its text, a reset arrow while it is not the default, its control on the right edge.
    /// </summary>
    private static void Row(MenuItem it, bool colourColumn, float inner)
    {
        // a setting of a feature a mod draws now (Features): shown, greyed, "handled by <mod>" (extension API 3)
        bool handled = Features.HandledBy(it) != null;
        bool was = GUI.enabled;
        if (handled) GUI.enabled = false;
        try { RowBody(it, colourColumn, inner); }
        finally { GUI.enabled = was; }
    }

    private static void RowBody(MenuItem it, bool colourColumn, float inner)
    {
        RowLay l = Lay(it, colourColumn, inner);
        string text = RowText(it);
        float top = TopH(it, LabelHeight(text, l.LabelW));
        bool num = IsNumber(it);
        float h = num ? top + 20f : top;
        Rect r = GUILayoutUtility.GetRect(inner, h, GUILayout.Width(inner), GUILayout.Height(h));
        GUILayout.Space(RowGap);
        if (_pageHot && r.Contains(Event.current.mousePosition))
        {
            _hover = it;
            if (Repaint) GUI.DrawTexture(new Rect(r.x - 6f, r.y - 1f, r.width + 12f, r.height + 2f), _hoverTex);
        }
        if (it.ColourEntry != null) ColourBox(it.ColourEntry, r.x, r.y, top);
        Rect lr = new Rect(r.x + l.LabelX, r.y, l.LabelW, top);
        GUI.Label(lr, text, _rowLabel);
        Rect hit = new Rect(lr.x, r.y, r.x + l.HelpX - lr.x, top);   // a switch's text flips it too
        if (ShowHelp(it) && GUI.Button(new Rect(r.x + l.HelpX, r.y + (top - ResetW) * 0.5f, ResetW, ResetW), "?", _helpBtn))
        {
            string topic = it.HelpTopic;
            topic ??= Scene.DemoTopic(it);
            if (topic != null) { MenuItem from = it; Defer(() => { _demoFrom = from; Scene.DemoFocus = (from.Label ?? "").Trim(); OpenPreview(topic); }); }
        }
        float cx = r.x + inner - l.ControlW;
        Rect check = new Rect(cx, r.y + (top - CheckW) * 0.5f, CheckW, CheckW);

        if (it.Entry == null)
        {
            bool on = it.Get();
            bool v = GUI.Toggle(check, on, GUIContent.none, _toggle);
            if (GUI.Button(hit, GUIContent.none, GUIStyle.none)) v = !on;
            if (v != on) { Defer(() => it.Set(v)); _dirty = true; }
            return;
        }
        ConfigEntryBase e = it.Entry;
        if (!IsDefault(e) && GUI.Button(new Rect(r.x + l.ResetX, r.y + (top - ResetW) * 0.5f, ResetW, ResetW), GUIContent.none, _resetBtn)) ResetEntry(e);
        Type t = e.SettingType;
        if (it.Colour) { }   // a colour row: the colour boxes before the text are its control
        else if (t == typeof(bool))
        {
            bool on = (bool)e.BoxedValue;
            bool v = GUI.Toggle(check, on, GUIContent.none, _toggle);
            if (GUI.Button(hit, GUIContent.none, GUIStyle.none)) v = !on;
            if (v != on) SetValue(e, v);
        }
        else if (num) Slider(it, (ConfigEntry<float>)e, new Rect(cx, r.y + (top - 20f) * 0.5f, ValueW, 20f), new Rect(lr.x, r.y + top + 2f, r.xMax - lr.x, ThumbW));
        else if (t == typeof(KeyCode)) KeyButton(e, new Rect(cx, r.y + (top - 22f) * 0.5f, KeyW, 22f));
        else if (t.IsEnum) EnumButtons(e, cx, r.y + (top - 20f) * 0.5f);
        else GUI.Label(new Rect(cx, r.y, l.ControlW, top), e.GetSerializedValue(), _dimMid);
    }

    /// <summary>The game's slider: a 2 px track, red up to the round red thumb (white under the mouse); the value box on the line above.</summary>
    private static void Slider(MenuItem it, ConfigEntry<float> e, Rect vr, Rect sr)
    {
        // shown units (Min / Max / Step are in them); a row in nm / ft / kts follows the Units setting (to-do 69)
        float uf = Units.Factor(it.Unit);
        float sc = (it.Scale > 0f ? it.Scale : 1f) * uf;
        float step = uf == 1f ? it.Step : NiceStep(it.Step * uf);
        float cur = e.Value * sc;
        float max = Mathf.Max(it.Max * uf, cur), min = Mathf.Min(it.Min * uf, cur);
        SliderTrack(sr, cur, min, max);
        float v = GUI.HorizontalSlider(sr, cur, min, max, _skin.horizontalSlider, _skin.horizontalSliderThumb);
        if (step > 0f && Mathf.Abs(v - cur) > 1e-6f) v = Mathf.Round(v / step) * step;   // only a dragged value snaps
        string shown = Fmt(cur, step);
        if (!_edit.TryGetValue(e, out string text)) text = shown;
        string typed = GUI.TextField(vr, text, 12, _value);
        if (typed != text)
        {
            _edit[e] = typed;
            if (float.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) v = f;
        }
        else if (!_textFocus) _edit.Remove(e);
        if (Mathf.Abs(v - cur) > 1e-4f * Mathf.Max(1f, Mathf.Abs(cur))) SetValue(e, v / sc);
    }

    /// <summary>A step turned into the nearest 1 / 2 / 5 x 10^n (a 5 nm step in km is 10, a 10 ft step in m is 2).</summary>
    private static float NiceStep(float s)
    {
        if (s <= 0f) return s;
        float p = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(s)));
        float m = s / p;
        return (m < 1.5f ? 1f : m < 3.5f ? 2f : m < 7.5f ? 5f : 10f) * p;
    }

    private static void SliderTrack(Rect sr, float cur, float min, float max)
    {
        if (!Repaint) return;
        GUI.DrawTexture(new Rect(sr.x, sr.center.y - 1f, sr.width, 2f), _trackTex);
        if (max > min)
        {
            float x = sr.x + ThumbW * 0.5f + (cur - min) / (max - min) * (sr.width - ThumbW);
            GUI.DrawTexture(new Rect(sr.x, sr.center.y - 1f, x - sr.x, 2f), _fillTex);
        }
    }

    private static string Fmt(float v, float step)
    {
        string f = step >= 1f ? "0" : step >= 0.1f ? "0.0" : step >= 0.01f ? "0.00" : "0.000";
        return v.ToString(f, CultureInfo.InvariantCulture);
    }

    private static float SmallW(string text) => Mathf.Ceil(_sbtn.CalcSize(new GUIContent(text)).x);

    private static void EnumButtons(ConfigEntryBase e, float x, float y)
    {
        foreach (object value in Enum.GetValues(e.SettingType))
        {
            string text = Words(value.ToString());
            float w = SmallW(text);
            bool on = Equals(value, e.BoxedValue);
            if (GUI.Button(new Rect(x, y, w, 20f), text, on ? _sbtnOn : _sbtn) && !on) SetValue(e, value);
            x += w + 4f;
        }
    }

    private static void KeyButton(ConfigEntryBase e, Rect r)
    {
        bool waiting = _keyCapture == e;
        string text = waiting ? S.MenuPressKeyShort.T : KeyName((KeyCode)e.BoxedValue);
        if (GUI.Button(r, text, waiting ? _sbtnOn : _sbtn)) _keyCapture = waiting ? null : e;
    }

    private static void KeyCapture()
    {
        Event ev = Event.current;
        if (_keyCapture == null || ev.type != EventType.KeyDown || ev.keyCode == KeyCode.None) return;
        if (ev.keyCode == KeyCode.Escape) { }
        else if (ev.keyCode == KeyCode.Backspace) SetValue(_keyCapture, KeyCode.None);
        else SetValue(_keyCapture, ev.keyCode);
        _keyCapture = null;
        ev.Use();
    }

    internal static string KeyName(KeyCode k)
    {
        switch (k)
        {
            case KeyCode.None: return S.MenuNoKey.T;
            case KeyCode.RightBracket: return "]";
            case KeyCode.LeftBracket: return "[";
            case KeyCode.Backslash: return "\\";
            case KeyCode.Semicolon: return ";";
            case KeyCode.Quote: return "'";
            default: return k.ToString();
        }
    }

    /// <summary>A colour: its preview square, then the hex code to type (RRGGBB or RRGGBBAA); a valid code applies at once.
    /// Clicking the square opens the colour wheel picker under it.</summary>
    private static void ColourBox(ConfigEntry<string> e, float x, float y, float h)
    {
        Rect r = new Rect(x, y + (h - SwatchW) * 0.5f, SwatchW, SwatchW);
        if (_pick == e)
        {
            Rect sr = ToScreen(r);
            _pickSwatchScreen = sr;
            _pickAnchor = new Vector2(sr.center.x, sr.yMax);
            PlacePicker();
        }
        Event ev = Event.current;
        if (ev.type == EventType.MouseDown && ev.button == 0 && !_pickBlocked && GUI.enabled && r.Contains(ev.mousePosition))
        {
            if (_pick == e) ClosePicker();
            else OpenPicker(e, r);
            GUIUtility.keyboardControl = 0;
            ev.Use();
        }
        Swatch(r, e.Value);
        HexField(e, new Rect(x + SwatchW + 5f, y + (h - 20f) * 0.5f, HexW, 20f));
    }

    /// <summary>The colour square: black edge, light / dark halves under it so opacity shows; magenta for a bad code.</summary>
    private static void Swatch(Rect r, string hex)
    {
        if (!Repaint) return;
        Color c = Parse(hex, out bool ok) ? Parse(hex) : Color.magenta;
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), _white);
        GUI.color = new Color(0.8f, 0.8f, 0.8f, 1f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width * 0.5f, r.height), _white);
        GUI.color = new Color(0.2f, 0.2f, 0.2f, 1f);
        GUI.DrawTexture(new Rect(r.x + r.width * 0.5f, r.y, r.width * 0.5f, r.height), _white);
        GUI.color = ok ? c : Color.magenta;
        GUI.DrawTexture(r, _white);
        GUI.color = Color.white;
    }

    /// <summary>The hex box of a colour (row and picker share the half-typed text).</summary>
    private static void HexField(ConfigEntry<string> e, Rect r)
    {
        if (!_edit.TryGetValue(e, out string text)) text = e.Value;
        string typed = GUI.TextField(r, text, 8, _field);
        if (typed != text)
        {
            _edit[e] = typed;
            string hex = typed.Trim().TrimStart('#').ToUpperInvariant();
            if ((hex.Length == 6 || hex.Length == 8) && Parse(hex, out _)) SetValue(e, hex);
        }
        else if (!_textFocus) _edit.Remove(e);
    }

    // ---- colour wheel picker (to-do 85) -----------------------------------------------------------------------------------------
    // A popup drawn last in the window (window coords): hue/saturation wheel, brightness slider, swatch + hex. Alpha of an RRGGBBAA
    // value is kept. Closes on a click outside, Esc, a tab change or the menu closing.

    private static Vector2 _bodyOrigin;
    private static float _bodyUnit = 1f;

    /// <summary>A rect in the current GUI clip (e.g. inside the page's scroll view) in window coords.</summary>
    private static Rect ToScreen(Rect r)
    {
        Vector2 p = (GUIUtility.GUIToScreenPoint(r.position) - _bodyOrigin) / _bodyUnit;
        return new Rect(p.x, p.y, r.width, r.height);
    }

    private static void OpenPicker(ConfigEntry<string> e, Rect r)
    {
        _pick = e;
        _pickDrag = 0;
        _edit.Remove(e);
        ReadPick();
        Rect sr = ToScreen(r);
        _pickSwatchScreen = sr;
        _pickAnchor = new Vector2(sr.center.x, sr.yMax);
        PlacePicker();
    }

    private static void ClosePicker()
    {
        if (_pickDrag != 0 && GUIUtility.hotControl != 0) GUIUtility.hotControl = 0;
        _pick = null;
        _pickDrag = 0;
        _pickBlocked = false;
    }

    /// <summary>Hue / saturation / brightness / alpha from the entry's value.</summary>
    private static void ReadPick()
    {
        if (_pick == null) return;
        string hex = (_pick.Value ?? "").Trim().TrimStart('#');
        Color c = Parse(hex, out bool ok) ? Parse(hex) : Color.white;
        Color.RGBToHSV(c, out _pickHue, out _pickSat, out _pickVal);
        _pickA = c.a;
        _pickAlpha = hex.Length == 8;
    }

    private static string PickHex()
    {
        Color c = Color.HSVToRGB(_pickHue, _pickSat, _pickVal);
        c.a = _pickA;
        return _pickAlpha ? ColorUtility.ToHtmlStringRGBA(c) : ColorUtility.ToHtmlStringRGB(c);
    }

    /// <summary>Under the swatch (above it when there is no room), kept inside the window.</summary>
    private static void PlacePicker()
    {
        float x = Mathf.Clamp(_pickAnchor.x - PickW * 0.5f, 4f, Mathf.Max(4f, W - PickW - 4f));
        float y = _pickAnchor.y + 4f;
        if (y + PickH > _win.height - 4f) y = _pickSwatchScreen.y - PickH - 4f;
        y = Mathf.Clamp(y, TitleH, Mathf.Max(TitleH, _win.height - PickH - 4f));
        _pickRect = new Rect(x, y, PickW, PickH);
    }

    /// <summary>The mouse is on the open picker (the page under it must not take hover or clicks).</summary>
    private static bool PickerHot(Vector2 p) => _pick != null && (_pickDrag != 0 || _pickRect.Contains(p));

    /// <summary>Start of each window event: Esc / a click outside closes the picker; true = this mouse event belongs to it.</summary>
    private static bool PickGuard()
    {
        _pickBlocked = false;
        if (_pick == null) return false;
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape)
        {
            ClosePicker();
            ev.Use();
            return false;
        }
        bool mouse = ev.isMouse || ev.type == EventType.ScrollWheel;
        if (!mouse) return false;
        if (_pickDrag == 0 && ev.type == EventType.MouseDown && !_pickRect.Contains(ev.mousePosition))
        {
            // the swatch's own click toggles it (ColourBox); anything else closes it and still does its job
            if (!_pickSwatchScreen.Contains(ev.mousePosition)) Defer(ClosePicker);
            return false;
        }
        _pickBlocked = PickerHot(ev.mousePosition);
        return _pickBlocked;
    }

    private static Rect WheelRect => new Rect(_pickRect.x + PickPad, _pickRect.y + PickPad, WheelD, WheelD);
    private static Rect ValueRect => new Rect(_pickRect.x + PickPad, _pickRect.y + PickPad + WheelD + 8f, WheelD, 10f);

    private static void DrawPicker()
    {
        if (_pick == null) return;
        ConfigEntry<string> e = _pick;
        int id = GUIUtility.GetControlID(0x5E5585, FocusType.Passive);
        Event ev = Event.current;
        bool wasEnabled = GUI.enabled;
        GUI.enabled = true;
        try
        {
            // typed or reset elsewhere: follow the value (a grey keeps its hue - same hex, no re-read)
            if (_pickDrag == 0 && !string.Equals(PickHex(), (e.Value ?? "").Trim().TrimStart('#'), StringComparison.OrdinalIgnoreCase)) ReadPick();
            PickerTextures();
            Rect wheel = WheelRect, val = ValueRect;
            Vector2 c = wheel.center;
            float rad = WheelD * 0.5f;

            switch (ev.type)
            {
                case EventType.MouseDown when ev.button == 0 && _pickRect.Contains(ev.mousePosition):
                    if (Vector2.Distance(ev.mousePosition, c) <= rad + 3f) _pickDrag = 1;
                    else if (new Rect(val.x - 6f, val.y - 6f, val.width + 12f, val.height + 12f).Contains(ev.mousePosition)) _pickDrag = 2;
                    if (_pickDrag != 0) { GUIUtility.hotControl = id; PickMove(ev.mousePosition, e); }
                    ev.Use();
                    break;
                case EventType.MouseDrag when _pickDrag != 0:
                    PickMove(ev.mousePosition, e);
                    ev.Use();
                    break;
                case EventType.MouseUp when _pickDrag != 0:
                    _pickDrag = 0;
                    if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                    ev.Use();
                    break;
            }

            if (Repaint)
            {
                // box: the header colour with a line edge, over the page
                GUI.DrawTexture(new Rect(_pickRect.x - 1f, _pickRect.y - 1f, _pickRect.width + 2f, _pickRect.height + 2f), _linesTex);
                GUI.DrawTexture(_pickRect, _headerTex);
                // wheel at this brightness
                GUI.color = new Color(_pickVal, _pickVal, _pickVal, 1f);
                GUI.DrawTexture(wheel, _wheelTex);
                GUI.color = Color.white;
                float ang = _pickHue * Mathf.PI * 2f;
                Vector2 m = c + new Vector2(Mathf.Cos(ang), -Mathf.Sin(ang)) * (_pickSat * rad);
                GUI.DrawTexture(new Rect(m.x - 7f, m.y - 7f, 14f, 14f), _ringTex);
                // brightness: dark -> full colour, round knob
                GUI.DrawTexture(new Rect(val.x - 1f, val.y - 1f, val.width + 2f, val.height + 2f), _linesTex);
                GUI.DrawTexture(val, _valueTex);
                float kx = val.x + _pickVal * val.width;
                GUI.DrawTexture(new Rect(kx - 7f, val.center.y - 7f, 14f, 14f), _knobTex);
            }
            float rowY = val.yMax + 10f;
            Swatch(new Rect(_pickRect.x + PickPad, rowY + 2f, SwatchW, SwatchW), e.Value);
            HexField(e, new Rect(_pickRect.x + PickPad + SwatchW + 5f, rowY, HexW, 20f));
            // any other click on the box is the picker's, not the page's
            if (ev.type == EventType.MouseDown && _pickRect.Contains(ev.mousePosition)) ev.Use();
        }
        finally { GUI.enabled = wasEnabled; }
    }

    private static void PickMove(Vector2 p, ConfigEntry<string> e)
    {
        if (_pickDrag == 1)
        {
            Vector2 v = p - WheelRect.center;
            float h = Mathf.Atan2(-v.y, v.x) / (Mathf.PI * 2f);
            _pickHue = h < 0f ? h + 1f : h;
            _pickSat = Mathf.Clamp01(v.magnitude / (WheelD * 0.5f));
        }
        else if (_pickDrag == 2)
        {
            Rect val = ValueRect;
            _pickVal = Mathf.Clamp01((p.x - val.x) / val.width);
        }
        string hex = PickHex();
        _edit.Remove(e);
        if (!string.Equals(hex, (e.Value ?? "").Trim().TrimStart('#'), StringComparison.OrdinalIgnoreCase)) SetValue(e, hex);
    }

    /// <summary>The wheel, ring and knob once; the brightness gradient again only when hue / saturation change.</summary>
    private static void PickerTextures()
    {
        if (_wheelTex == null)
        {
            int n = (int)WheelD;
            float h = n * 0.5f;
            _wheelTex = Paint(n, p =>
            {
                Vector2 v = p - new Vector2(h, h);
                float d = v.magnitude;
                float hue = Mathf.Atan2(-v.y, v.x) / (Mathf.PI * 2f);
                if (hue < 0f) hue += 1f;
                Color col = Color.HSVToRGB(hue, Mathf.Clamp01(d / h), 1f);
                col.a = Mathf.Clamp01(h - d);
                return col;
            });
        }
        if (_ringTex == null)
            _ringTex = Paint(14, p =>
            {
                float d = Vector2.Distance(p, new Vector2(7f, 7f));
                float white = Mathf.Clamp01(1.25f - Mathf.Abs(d - 4.5f));
                float black = Mathf.Clamp01(2.25f - Mathf.Abs(d - 4.5f));
                return Over(new Color(0f, 0f, 0f, black), Color.white, white);
            });
        if (_knobTex == null) _knobTex = Disc(Highlight, 14);
        if (_valueTex == null || Mathf.Abs(_valueTexHue - _pickHue) > 1e-4f || Mathf.Abs(_valueTexSat - _pickSat) > 1e-4f)
        {
            if (_valueTex == null) _valueTex = NewTex(64, 1);
            for (int x = 0; x < 64; x++) _valueTex.SetPixel(x, 0, Color.HSVToRGB(_pickHue, _pickSat, x / 63f));
            _valueTex.Apply();
            _valueTexHue = _pickHue;
            _valueTexSat = _pickSat;
        }
    }

    private static bool Parse(string hex, out bool ok)
    {
        ok = !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString("#" + hex.Trim().TrimStart('#'), out _);
        return ok;
    }

    private static Color Parse(string hex) => ColorUtility.TryParseHtmlString("#" + hex.Trim().TrimStart('#'), out Color c) ? c : Color.magenta;

    // ---- search, General's extra cards, Exceptions, Mods ----------------------------------------------------------------------------

    private static bool Matches(MenuItem it, string q)
    {
        var ci = CultureInfo.InvariantCulture.CompareInfo;
        bool In(string s) => s != null && ci.IndexOf(s, q, CompareOptions.IgnoreCase) >= 0;
        return In(it.Label) || In(it.Group) || In(it.Tab) || In(it.LabelText) || In(it.GroupText) || In(SettingsCatalog.TabText(it.Tab))
               || (it.Entry != null && In(it.Entry.Definition.Key));
    }

    /// <summary>Every row that matches, in cards by tab and section (folds and tabs do not matter).</summary>
    private static void SearchResults()
    {
        string q = (_search ?? "").Trim();
        var hits = SettingsCatalog.All.Where(it => Matches(it, q) && Shown(it)).ToList();
        GUILayout.Space(8f);
        GUILayout.Label(hits.Count == 0 ? S.MenuNoMatch.T : S.MenuFound.F(hits.Count), _dim);
        GUILayout.Space(6f);
        var cards = new List<Card>();
        Card cur = null;
        foreach (MenuItem it in hits)
        {
            if (cur == null || cur.GroupKey != it.GroupKey)
            {
                cur = new Card { Title = SettingsCatalog.TabText(it.Tab) + "  /  " + it.GroupText, GroupKey = it.GroupKey };
                cards.Add(cur);
            }
            cur.Items.Add(it);
        }
        Columns(cards);
    }

    // ---- Etc / Debug: every debug aid in one place (to-do 80) ----

    private static readonly string DebugGroupKey = "menu.group." + SettingsCatalog.Slug(SettingsCatalog.Etc) + "." + SettingsCatalog.Slug("Debug");
    private static readonly string[] _dbgLines = new string[5];

    private static Card DebugCard() => new Card { Title = S.DbgCardTitle.T, Big = true, Height = DebugHeight, Content = DebugContent };

    /// <summary>The status lines, refreshed at each Layout event so Layout and Repaint measure the same text.</summary>
    private static void DebugLines()
    {
        if (Event.current.type != EventType.Layout && _dbgLines[0] != null) return;
        int running = 0, off = 0;
        foreach (Extensions.Entry e in Extensions.All) { if (e.Runs) running++; else off++; }
        double ext = Extensions.TotalMs(out string slow, out _);
        int missing = Reflect.MissingFeatures().Count, failed = Reflect.FailedPatches.Count;
        _dbgLines[0] = S.DbgDraw.F(Runner.DrawMsAverage.ToString("F2"));
        _dbgLines[1] = S.DbgExt.F(ext.ToString("F2"), running, off, slow ?? "-");
        _dbgLines[2] = missing + failed == 0 ? S.DbgGameOk.T : S.DbgGameBad.F(missing, failed);
        _dbgLines[3] = S.DbgProblems.F(_probs?.Count ?? 0);
        _dbgLines[4] = S.DbgFiles.T;
    }

    private static float DebugHeight(float inner)
    {
        DebugLines();
        float h = 0f;
        foreach (string t in _dbgLines) h += _wrap.CalcHeight(new GUIContent(t), inner) + 2f;
        return h + 32f;
    }

    private static void DebugContent(float inner)
    {
        DebugLines();
        foreach (string t in _dbgLines)
        {
            float h = _wrap.CalcHeight(new GUIContent(t), inner);
            Rect lr = GUILayoutUtility.GetRect(inner, h, GUILayout.Width(inner), GUILayout.Height(h));
            GUI.Label(lr, t, _wrap);
            GUILayout.Space(2f);
        }
        GUILayout.Space(4f);
        Rect r = GUILayoutUtility.GetRect(inner, 24f, GUILayout.Width(inner), GUILayout.Height(24f));
        float w1 = SmallW(S.DbgShowProblems.T) + 12f, w2 = SmallW(S.DbgResetWorst.T) + 12f;
        if (GUI.Button(new Rect(r.x, r.y + 2f, w1, 20f), S.DbgShowProblems.T, _sbtn)) Defer(() => _scroll = Vector2.zero);
        if (GUI.Button(new Rect(r.x + w1 + 8f, r.y + 2f, w2, 20f), S.DbgResetWorst.T, _sbtn)) Defer(Extensions.ResetWorst);
    }

    private static Card PresetsCard() => new Card { Title = S.MenuPresets.T, Big = true, Height = PresetsHeight, Content = PresetsContent };

    private static float PresetsHeight(float inner) => Mathf.Max(1, _presets.Length) * 26f + 28f;

    private static void PresetsContent(float inner)
    {
        foreach (string name in _presets)
        {
            Rect r = GUILayoutUtility.GetRect(inner, 24f, GUILayout.Width(inner), GUILayout.Height(24f));
            GUILayout.Space(2f);
            float w1 = ConfirmW(S.MenuLoad.T), w2 = ConfirmW(S.MenuDelete.T);
            GUI.Label(new Rect(r.x, r.y, inner - w1 - w2 - 16f, 24f), name, _rowLabel);
            string n = name;
            if (ConfirmAt(new Rect(r.xMax - w2 - 6f - w1, r.y + 2f, w1, 20f), S.MenuLoad.T, "load:" + n, _sbtn)) Defer(() => LoadPreset(n));
            if (ConfirmAt(new Rect(r.xMax - w2, r.y + 2f, w2, 20f), S.MenuDelete.T, "del:" + n, _sbtn)) Defer(() => DeletePreset(n));
        }
        if (_presets.Length == 0)
        {
            Rect r = GUILayoutUtility.GetRect(inner, 24f, GUILayout.Width(inner), GUILayout.Height(24f));
            GUILayout.Space(2f);
            GUI.Label(r, S.MenuNoPresets.T, _dimMid);
        }
        Rect s = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
        string clean = CleanName(_presetName);
        string btn = _presets.Contains(clean, StringComparer.OrdinalIgnoreCase) ? S.MenuOverwrite.T : S.MenuSave.T;
        float bw = Mathf.Max(SmallW(S.MenuOverwrite.T), SmallW(S.MenuSave.T)), fw = 150f;
        GUI.Label(new Rect(s.x, s.y, inner - bw - fw - 16f, 26f), S.MenuSaveAs.T, _rowLabel);
        _presetName = GUI.TextField(new Rect(s.xMax - bw - 6f - fw, s.y + 3f, fw, 20f), _presetName ?? "", 40, _field);
        bool wasEnabled = GUI.enabled;   // put back what it was, not true (bug list 2026-11-12 #36)
        GUI.enabled = wasEnabled && clean.Length > 0;
        if (GUI.Button(new Rect(s.xMax - bw, s.y + 3f, bw, 20f), btn, _sbtn)) Defer(() => SavePreset(clean));
        GUI.enabled = wasEnabled;
    }

    private static Card EverythingCard() => new Card
    {
        Title = S.MenuEverything.T, Big = true, Height = _ => 26f,
        Content = inner =>
        {
            Rect r = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
            float w = ConfirmW(S.MenuResetAll.T);
            GUI.Label(new Rect(r.x, r.y, inner - w - 10f, 26f), S.MenuAllDefault.T, _rowLabel);
            if (ConfirmAt(new Rect(r.xMax - w, r.y + 3f, w, 20f), S.MenuResetAll.T, "all", _sbtn))
                Defer(() => { Reset(SettingsCatalog.All); Status(S.MenuAllReset.T); });
        },
    };

    // ---- problems (to-do 68 + 78): a banner on every tab, the full list in Etc --------------------------------------------------

    private static List<Problems.Item> _probs;

    private static string ProbSummary()
    {
        if (_probs == null || _probs.Count == 0) return null;
        return _probs.Count == 1 ? S.ProblemsOne.F(_probs[0].Title) : S.ProblemsMany.F(_probs.Count);
    }

    /// <summary>One line at the top of the page when anything is off, with a button to the Etc tab's Problems card.</summary>
    private static void ProblemsBanner()
    {
        string sum = ProbSummary();
        if (sum == null) return;
        GUILayout.Space(6f);
        Rect r = GUILayoutUtility.GetRect(ContentW, 26f, GUILayout.Width(ContentW), GUILayout.Height(26f));
        if (Repaint)
        {
            GUI.DrawTexture(r, _contrastTex);
            GUI.DrawTexture(new Rect(r.x, r.y, 3f, r.height), _fillTex);
        }
        float bw = SmallW(S.ProblemsShow.T);
        GUI.Label(new Rect(r.x + 12f, r.y, r.width - bw - 30f, r.height), S.ProblemsBanner.F(sum), _accentMid);
        if (GUI.Button(new Rect(r.xMax - bw - 8f, r.y + 3f, bw, 20f), S.ProblemsShow.T, _sbtn))
            Defer(() =>
            {
                ClosePicker();
                ClosePreview();
                Plugin.MenuTab.Value = SettingsCatalog.Etc;
                _dirty = true;
                _scroll = Vector2.zero;
                _search = "";
                _jump = null;
                GUIUtility.keyboardControl = 0;
            });
    }

    /// <summary>The Etc tab's Problems card: every item with what it means and how to fix it; empty = "No problems."</summary>
    private static void ProblemsCard()
    {
        GUILayout.Space(6f);
        var list = _probs ?? new List<Problems.Item>();
        WideCard(S.ProblemsTitle.T + (list.Count > 0 ? " (" + list.Count + ")" : ""), inner =>
        {
            if (list.Count == 0) { Wrap(S.ProblemsNone.T, inner, _dim); return; }
            foreach (Problems.Item it in list)
            {
                Wrap((it.Level == Problems.Level.Warning ? "! " : "i ") + it.Title, inner, _accent);
                if (!string.IsNullOrEmpty(it.Detail)) Wrap(it.Detail, inner);
                GUILayout.Space(4f);
            }
        });
    }

    private static void Wrap(string text, float inner, GUIStyle style = null) => GUILayout.Label(text, style ?? _wrap, GUILayout.Width(inner));

    /// <summary>
    /// The Exceptions tab: which SensorViewExceptions.ini files were read (ours, then every ticked mod's), every section in them and
    /// what code mods set, read only; a button reads the files again (else they are read at each mission start).
    /// </summary>
    private static void ExceptionsTab()
    {
        GUILayout.Space(6f);
        WideCard(S.MenuFiles.T, inner =>
        {
            Wrap(S.MenuExceptionsIntro.F(Exceptions.FileName), inner);
            GUILayout.Space(4f);
            if (Exceptions.Files.Count == 0) Wrap(S.MenuNoFile.T, inner, _dim);
            foreach (string f in Exceptions.Files) Wrap(Shorten(f), inner);
            GUILayout.Space(6f);
            Buttons((S.MenuReadAgain.T, ReadAgain));
        });
        var all = Exceptions.Everything();
        WideCard(S.MenuEntries.F(all.Count), inner =>
        {
            if (all.Count == 0) Wrap(S.MenuNone.T, inner, _dim);
            foreach (var (section, keys, fromCode) in all)
            {
                Wrap("[" + section + "]" + (fromCode ? S.MenuSetByCode.T : ""), inner, _accent);
                foreach (var kv in keys) Wrap("      " + kv.Key + " = " + kv.Value, inner);
                GUILayout.Space(4f);
            }
        });
    }

    /// <summary>The Mods tab: the master switch and every extension a code mod registered (each with its own switch), mod files, text.</summary>
    private static void ModsTab()
    {
        GUILayout.Space(6f);
        var rows = SettingsCatalog.All.Where(it => it.Tab == SettingsCatalog.Mods).ToList();
        // what each extension shows is fixed at the Layout event, so an extension switched off by an error mid-event cannot change
        // the control count between Layout and Repaint
        if (Event.current.type == EventType.Layout || _extShown.Count != Extensions.All.Count)
        {
            _extShown.Clear();
            foreach (Extensions.Entry e in Extensions.All) _extShown.Add((e, e.Runs && e.Settings != null, ExtLine(e)));
            _claimed.Clear();
            for (int f = 0; f < Features.Count; f++)
            {
                List<Extensions.Entry> c = Features.Claimants(f);
                if (c.Count > 0) _claimed.Add((f, c));
            }
            _labelOrder = string.Join(", ", Extensions.All.Where(e => e.Runs && e.WantsLabel).Select(e => e.Name));
            _offers.Clear();
            _offers.AddRange(Extensions.Offers);
        }
        WideCard(rows.Count > 0 ? rows[0].GroupText : S.MenuExtensions.F(_extShown.Count), inner =>
        {
            foreach (MenuItem it in rows) Row(it, false, inner);
            GUILayout.Space(6f);
            GUILayout.Label(S.MenuExtensions.F(_extShown.Count), _cardTitle);
            if (_extShown.Count == 0) Wrap(S.MenuNoExtensions.T, inner, _dim);
            foreach (var (e, rowsOn, line) in _extShown) ExtBlock(e, rowsOn, line, inner);
            if (_labelOrder.Length > 0) Wrap(S.MenuLabelOrder.F(_labelOrder), inner, _dim);
        });
        if (_claimed.Count > 0) WideCard(S.MenuFeatures.T, inner =>
        {
            Wrap(S.MenuFeaturesIntro.T, inner, _dim);
            GUILayout.Space(4f);
            foreach (var (f, claim) in _claimed) FeatureRow(f, claim, inner);
        });
        if (_offers.Count > 0) WideCard(S.MenuOffered.T, inner =>
        {
            foreach (var (module, name, text) in _offers)
            {
                Rect r = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
                GUILayout.Space(RowGap);
                float bw = SmallW(S.MenuSaveOffered.T);
                GUI.Label(new Rect(r.x, r.y, inner - bw - 10f, 26f), S.MenuOfferedRow.F(name, module), _rowLabel);
                string m = module, n = name, t = text;
                if (GUI.Button(new Rect(r.xMax - bw, r.y + 3f, bw, 20f), S.MenuSaveOffered.T, _sbtn)) Defer(() => SaveOffered(m, n, t));
            }
        });
        WideCard(S.MenuFromMods.T, inner =>
        {
            foreach (string name in new[] { Exceptions.FileName, Tx.FileName, Layouts.FileName })
            {
                List<string> files = name == Exceptions.FileName ? Exceptions.Files : name == Tx.FileName ? Tx.Files : Layouts.Files;
                var mods = files.Where(f => !f.StartsWith(Plugin.ModDirectory, StringComparison.OrdinalIgnoreCase)).ToList();
                GUILayout.Label(S.MenuModFiles.F(name, mods.Count), _cardTitle);
                if (mods.Count == 0) Wrap(S.MenuNoModFiles.T, inner, _dim);
                foreach (string f in mods) Wrap(Shorten(f), inner);
                GUILayout.Space(6f);
            }
        });
        WideCard(S.MenuTextLayout.T, inner =>
        {
            Wrap(S.MenuTextIntro.F(Tx.FileName, Layouts.FileName), inner);
            GUILayout.Space(6f);
            Buttons((S.MenuWriteTemplates.T, () =>
            {
                try { Status(S.MenuTemplatesWritten.F(Shorten(Tx.WriteTemplate()), Shorten(Layouts.WriteTemplate()))); }
                catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
            }), (S.MenuReadAgain.T, ReadAgain));
        });
    }

    private static readonly List<(Extensions.Entry e, bool rows, string line)> _extShown = new List<(Extensions.Entry, bool, string)>();
    private static readonly List<(int feature, List<Extensions.Entry> claim)> _claimed = new List<(int, List<Extensions.Entry>)>();
    private static readonly List<(string module, string name, string text)> _offers = new List<(string, string, string)>();
    private static string _labelOrder = "";

    /// <summary>A feature mods want to draw: its name, then a button for Sensor View and one per claiming module (the one drawing it lit).</summary>
    private static void FeatureRow(int f, List<Extensions.Entry> claim, float inner)
    {
        Rect r = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
        GUILayout.Space(RowGap);
        Extensions.Entry owner = Features.Owner(f);
        float x = r.xMax;
        for (int k = claim.Count; k >= 0; k--)
        {
            Extensions.Entry e = k == 0 ? null : claim[k - 1];
            string text = e == null ? S.MenuFeatureOurs.T : e.Name;
            float w = SmallW(text);
            x -= w;
            bool on = owner == e;
            string pick = e == null ? Features.BuiltIn : e.Id;
            if (GUI.Button(new Rect(x, r.y + 3f, w, 20f), text, on ? _sbtnOn : _sbtn) && !on) Defer(() => { Features.SetChoice(f, pick); _dirty = true; });
            x -= 4f;
        }
        GUI.Label(new Rect(r.x, r.y, Mathf.Max(40f, x - r.x - 6f), 26f), Features.NameOf(f), _rowLabel);
    }

    /// <summary>A module's offered preset saved into Sensor View's presets (loaded from the General tab like any other).</summary>
    private static void SaveOffered(string module, string name, string text)
    {
        try
        {
            string clean = CleanName(name);
            if (clean.Length == 0) return;
            Directory.CreateDirectory(PresetDir);
            File.WriteAllText(Path.Combine(PresetDir, clean + ".ini"),
                $"# Sensor View preset '{clean}', offered by {module} - load it from the options menu's General tab.{System.Environment.NewLine}{text}");
            _presetsRead = -100f;
            Status(S.MenuOfferedSaved.F(clean));
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    private static readonly Dictionary<string, List<Card>> _modCards = new Dictionary<string, List<Card>>();
    private static readonly List<Card> _noCards = new List<Card>();

    /// <summary>Running modules' rows placed in this tab (SensorViewSettings.InTab): a card per module section, at the end (fixed at the Layout event).</summary>
    private static List<Card> ModuleCards(string tab)
    {
        if (Event.current.type == EventType.Layout || !_modCards.ContainsKey(tab))
        {
            var cards = new List<Card>();
            foreach (Extensions.Entry e in Extensions.All)
            {
                if (!e.Runs || e.Settings == null) continue;
                Card cur = null;
                foreach (MenuItem it in e.Settings.Rows)
                {
                    if (it.Tab != tab) continue;
                    string title = (it.Group ?? e.Name) + (it.Group != null ? "  (" + e.Name + ")" : "");
                    if (cur == null || cur.Title != title) { cur = new Card { Title = title, Big = true, GroupKey = "ext." + e.Id + "." + it.Group }; cards.Add(cur); }
                    cur.Items.Add(it);
                }
            }
            _modCards[tab] = cards;
        }
        return _modCards.TryGetValue(tab, out var list) ? list : _noCards;
    }

    /// <summary>The dim line under an extension's switch: its id, API and time per frame, or why it is off.</summary>
    private static string ExtLine(Extensions.Entry e)
    {
        if (e.Refused != null) return e.Refused;
        if (e.Off) return S.MenuExtensionError.F(e.Error ?? "?");
        string kind = e.Module != null ? S.MenuExtensionModule.T : S.MenuExtensionV1.T;
        string line = S.MenuExtensionInfo.F(e.Id, kind, e.AvgMs.ToString("0.00", CultureInfo.InvariantCulture));
        if (e.Replaces != null) line += " - " + S.MenuExtensionReplaces.F(string.Join(", ", e.Replaces.Select(Features.NameOf)));
        if (e.Answers) line += " - " + S.MenuExtensionAnswers.T;
        if (e.WantsFilter) line += " - " + S.MenuExtensionFilters.T;
        return line;
    }

    /// <summary>One extension: its switch, description, status line and (while it runs) its own settings, under its name.</summary>
    private static void ExtBlock(Extensions.Entry e, bool rowsOn, string line, float inner)
    {
        Row(ExtItem(e), false, inner);
        if (!string.IsNullOrEmpty(e.Description)) Wrap(Tx.Get("menu.ext." + e.Id + ".description", e.Description), inner, _dim);
        Wrap(line, inner, _dim);
        if (rowsOn)
        {
            List<MenuItem> rows = e.Settings.Rows.Where(r => r.Tab == SettingsCatalog.Mods).ToList();
            var elsewhere = e.Settings.Rows.Where(r => r.Tab != SettingsCatalog.Mods).Select(r => SettingsCatalog.TabText(r.Tab)).Distinct().ToList();
            if (elsewhere.Count > 0) Wrap(S.MenuExtensionTabs.F(string.Join(", ", elsewhere)), inner, _dim);
            bool col = rows.Any(r => r.ColourEntry != null);
            string sub = null;
            foreach (MenuItem it in rows)
            {
                if (it.Sub != sub)
                {
                    sub = it.Sub;
                    if (sub != null) GUILayout.Label(Tx.Get("menu.ext." + e.Id + ".sub." + SettingsCatalog.Slug(sub), sub), _cardTitle);
                }
                Row(it, col, inner);
            }
        }
        GUILayout.Space(6f);
    }

    /// <summary>A registered extension's switch, as a row (kept, so its text key and hover stay put).</summary>
    private static MenuItem ExtItem(Extensions.Entry e)
    {
        bool failed = e.Off || e.Refused != null;
        string id = e.Id, k = (failed ? "1|" : "0|") + id;
        if (!_extItems.TryGetValue(k, out MenuItem it))
        {
            it = new MenuItem
            {
                Tab = SettingsCatalog.Mods, Group = "Extensions", Label = failed ? S.MenuExtensionFailed.F(e.Name) : e.Name,
                Get = () => Extensions.UserOn(id), Set = v => { Extensions.SetUserOn(id, v); _dirty = true; },
            };
            _extItems[k] = it;
        }
        return it;
    }

    private static void Buttons(params (string text, Action action)[] buttons)
    {
        GUILayout.BeginHorizontal();
        foreach (var (text, action) in buttons)
        {
            if (GUILayout.Button(text, _sbtn, GUILayout.Height(22f))) Defer(action);
            GUILayout.Space(6f);
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    /// <summary>Exceptions, text and layouts read again from every file (else at each mission start).</summary>
    private static void ReadAgain()
    {
        try
        {
            Exceptions.Load();
            Tx.Load();
            Layouts.Load();
            _heights.Clear();
            Status(S.MenuReadDone.F(Exceptions.Files.Count, Tx.Files.Count, Layouts.Files.Count));
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    /// <summary>A path from the game folder or the Workshop folder on, so it fits the window.</summary>
    private static string Shorten(string path)
    {
        string p = path.Replace('\\', '/');
        foreach (string mark in new[] { "/workshop/content/", "/Sea Power/" })
        {
            int i = p.IndexOf(mark, StringComparison.OrdinalIgnoreCase);
            if (i >= 0) return "..." + p.Substring(i);
        }
        return p;
    }

    // ---- the "?" previews (user 2026-11-03: "like that demo you show me, shown when clicking '?'") --------------------------------
    // A row with a HelpTopic has a "?"; it replaces the page with a live 3D picture (Scene.RenderPreview draws it into _previewRT from
    // the post-render hook) - drag to turn, scroll to zoom - the setting's own rows (they change the game too) and preview-only controls.

    private static RenderTexture _previewRT;

    /// <summary>The row whose "?" opened a demo picture (its help is the picture's text; its section picks the rows beside it).</summary>
    private static MenuItem _demoFrom;

    /// <summary>The preview page's scroll (the picture is tall: with many rows below it the page scrolls, user 2026-11-11).</summary>
    private static Vector2 _previewScroll;

    /// <summary>A picture with no munition presets (an addon's, or a demo): only a Reset button in the preview card.</summary>
    private static bool PlainPreview(string topic) => ModulePreviews.Is(topic) || Scene.IsDemo(topic);

    private static void OpenPreview(string topic)
    {
        Scene.Preview.Topic = topic;
        Scene.Preview.HasSection = LookSettings.SectionOf(_demoFrom, out Scene.Preview.Section);
        Scene.Preview.ResetView();
        _previewScroll = Vector2.zero;
        if (PlainPreview(topic)) { Scene.Preview.Pitch = 35f; return; }   // a module's picture: no munition presets
        Scene.SetPreset(0);
        // the torpedo route is best read from above, looking along it
        if (topic == "torpedoroute") { Scene.Preview.Yaw = 0f; Scene.Preview.Pitch = 55f; }
    }

    private static void ClosePreview()
    {
        Scene.Preview.Topic = null;
        Scene.Preview.Target = null;
        if (_previewRT != null)
        {
            _previewRT.Release();
            UnityEngine.Object.Destroy(_previewRT);
            _previewRT = null;
        }
    }

    private static string PreviewTitle(string topic) => Scene.IsDemo(topic) ? (string.IsNullOrWhiteSpace(_demoFrom?.LabelText) ? Scene.DemoTitle(topic) : _demoFrom.LabelText.Trim()) : ModulePreviews.Get(topic) is ModulePreviews.P mp ? mp.Title : topic == "seaskimmer" ? S.SkimTitle.T
        : topic == "surfacefan" ? S.FanTitle.T : topic == "torpedoroute" ? S.TorpedoTitle.T : topic;
    private static string PreviewText(string topic) => Scene.IsDemo(topic) ? (_demoFrom?.HelpText ?? "") : ModulePreviews.Get(topic) is ModulePreviews.P mp ? mp.Text : topic == "seaskimmer" ? S.SkimText.T
        : topic == "surfacefan" ? S.FanText.T : topic == "torpedoroute" ? S.TorpedoText.T : "";

    /// <summary>The settings a preview is about (their own rows, with the same controls as on the page).</summary>
    /// <summary>The preview's rows: the old single setting or its copy in the section the "?" was opened from.</summary>
    private static bool Same(MenuItem it, BepInEx.Configuration.ConfigEntryBase g) => LookSettings.Same(it, g, Scene.Preview.Section, Scene.Preview.HasSection);

    private static List<MenuItem> PreviewRows(string topic)
    {
        if (Scene.IsDemo(topic))
        {
            // each of the demo's labels once: the row in the section the "?" was clicked in, else the first one shown
            var rows = new List<MenuItem>();
            foreach (string label in Scene.DemoLabels(topic))
            {
                MenuItem pick = null;
                foreach (MenuItem it in SettingsCatalog.All)
                {
                    if (it.Colour || (it.Label ?? "").Trim() != label || !Shown(it)) continue;
                    if (_demoFrom != null && it.Group == _demoFrom.Group) { pick = it; break; }
                    pick ??= it;
                }
                if (pick != null) rows.Add(pick);
            }
            Scene.DemoRows = rows;
            return rows;
        }
        if (ModulePreviews.Get(topic) is ModulePreviews.P mp)
        {
            foreach (Extensions.Entry e in Extensions.All)
                if (e.Id == mp.Id && e.Settings != null) return e.Settings.Rows;
            return new List<MenuItem>();
        }
        if (topic == "surfacefan")
            return SettingsCatalog.All.Where(it => Shown(it) && (Same(it, Plugin.SurfaceSearchFanDeg) || Same(it, Plugin.ClipAtSea))).ToList();
        if (topic == "torpedoroute")
        {
            Cat subAsw = new Cat(Kind.Sub, Role.Asw);
            var routes = Plugin.RoutesBy[subAsw];
            var allRoutes = Plugin.AllRoutesBy[subAsw];
            return SettingsCatalog.All.Where(it => Shown(it) && (it.Entry == routes || it.Entry == allRoutes)).ToList();
        }
        if (topic != "seaskimmer") return new List<MenuItem>();
        return SettingsCatalog.All.Where(it => Shown(it) && (Same(it, Plugin.SeaSkimmerCut) || Same(it, Plugin.SeaSkimmerStartPercent)
                                                             || Same(it, Plugin.SeaSkimmerEndHeightM) || Same(it, Plugin.ClipAtSea))).ToList();
    }

    private static void PreviewPage()
    {
        Scene.PreviewSetup p = Scene.Preview;
        Rect view = new Rect(SideW, TitleH, W - SideW, _win.height - TitleH - HelpH);
        _pageHot = view.Contains(Event.current.mousePosition) && !PickerHot(Event.current.mousePosition);
        float x = view.x + PadL, w = ContentW, y = view.y + 10f;
        GUI.Label(new Rect(x, y, w - 220f, 24f), PreviewTitle(p.Topic), _cardTitleBig);
        float bw = SmallW(S.PreviewBack.T);
        if (GUI.Button(new Rect(x + w - bw, y + 2f, bw, 20f), S.PreviewBack.T, _sbtn)) Defer(ClosePreview);
        y += 30f;
        // the cards first: the picture takes what is left, but is never lower than 340 (it was a low strip, user 2026-11-11: "make
        // menu able to be scrolled down so the 3d box is bigger"): when the cards do not fit below it, the page scrolls
        var cards = new List<Card> { SettingCard(p.Topic), PreviewCard(p) };
        float innerW = ColW - 2f * CardPadX, cardsH = 0f;
        foreach (Card c in cards) cardsH = Mathf.Max(cardsH, CardHeight(c, innerW));
        cardsH += 16f;
        Rect port = new Rect(view.x, y, view.width, view.yMax - y);
        float ih = Mathf.Clamp(port.height - 4f - 22f - cardsH, 340f, 720f);
        float contentH = ih + 4f + 22f + cardsH;
        bool scroll = contentH > port.height + 0.5f;
        if (!scroll) _previewScroll = Vector2.zero;
        float barW = scroll ? BarW + BarGap : 0f;
        _previewScroll = GUI.BeginScrollView(port, _previewScroll, new Rect(0f, 0f, port.width - barW - 2f, contentH), false, scroll, GUIStyle.none, _skin.verticalScrollbar);
        float cy = 0f;
        PreviewImage(p, new Rect(PadL, cy, w, ih));
        cy += ih + 4f;
        GUI.Label(new Rect(PadL, cy, w, 18f), p.StripShown ? S.PreviewHint.F(Mathf.RoundToInt(p.ShownK)) : p.Topic == "seaskimmer" ? S.PreviewHintTrue.T : S.PreviewHintPlain.T, _dim);
        cy += 22f;
        GUILayout.BeginArea(new Rect(0f, cy, view.width, Mathf.Max(10f, cardsH)));
        GUILayout.BeginVertical(_page, GUILayout.Width(ContentW + PadL + PadR));
        Columns(cards);
        GUILayout.EndVertical();
        GUILayout.EndArea();
        GUI.EndScrollView();
    }

    /// <summary>The picture: orbit with the left button, zoom with the wheel; the texture is drawn by the post-render hook.</summary>
    private static void PreviewImage(Scene.PreviewSetup p, Rect img)
    {
        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        switch (e.type)
        {
            case EventType.MouseDown:
                if (e.button == 0 && img.Contains(e.mousePosition)) { GUIUtility.hotControl = id; e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id)
                {
                    p.Yaw += e.delta.x * 0.4f;
                    p.Pitch = Mathf.Clamp(p.Pitch + e.delta.y * 0.3f, 1f, 89f);
                    e.Use();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                break;
            case EventType.ScrollWheel:
                if (img.Contains(e.mousePosition)) { p.Distance = Mathf.Clamp(p.Distance * (1f + e.delta.y * 0.06f), 0.15f, 4f); e.Use(); }
                break;
            case EventType.Repaint:
                int pw = Mathf.Max(64, Mathf.RoundToInt(img.width * _scale)), ph = Mathf.Max(64, Mathf.RoundToInt(img.height * _scale));
                if (_previewRT == null || _previewRT.width != pw || _previewRT.height != ph)
                {
                    if (_previewRT != null) { _previewRT.Release(); UnityEngine.Object.Destroy(_previewRT); }
                    _previewRT = new RenderTexture(pw, ph, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
                    _previewRT.Create();
                }
                p.Target = _previewRT;
                GUI.DrawTexture(new Rect(img.x - 1f, img.y - 1f, img.width + 2f, img.height + 2f), _linesTex);
                GUI.DrawTexture(img, _previewRT, ScaleMode.StretchToFill, false);
                // the scene's labels (Scene.PreviewLabel: where the marks and the missile are, as fractions of the picture)
                foreach (var (at, px, text) in p.Labels)
                {
                    Vector2 pos = new Vector2(img.x + at.x * img.width + px.x, img.y + at.y * img.height + px.y);
                    if (pos.x > img.xMax - 40f || pos.y < img.y || pos.y > img.yMax - 18f) continue;
                    GUI.Label(new Rect(pos.x, pos.y, img.xMax - pos.x, 18f), text, _previewLabel);
                }
                break;
        }
    }

    /// <summary>What the setting does, and its own rows.</summary>
    private static Card SettingCard(string topic)
    {
        List<MenuItem> rows = PreviewRows(topic);
        string text = PreviewText(topic);
        bool col = rows.Any(it => it.ColourEntry != null);
        return new Card
        {
            Title = S.PreviewSetting.T,
            Height = inner => _wrap.CalcHeight(new GUIContent(text), inner) + 8f + rows.Sum(it => RowHeight(it, col, inner) + RowGap),
            Content = inner =>
            {
                GUILayout.Label(text, _wrap, GUILayout.Width(inner));
                GUILayout.Space(8f);
                foreach (MenuItem it in rows) Row(it, col, inner);
            },
        };
    }

    /// <summary>Preview-only controls (the scene, not the game): missile altitude / range / field of view / heights, or the torpedo's depth / run / pattern.</summary>
    private static Card PreviewCard(Scene.PreviewSetup p) => new Card
    {
        Title = S.PreviewOnly.T,
        Height = inner => PlainPreview(p.Topic) ? 26f + RowGap : (26f + RowGap) + 20f
            + (p.Topic == "torpedoroute"
                ? 2f * (42f + RowGap) + (p.TorpedoModes.Length > 1 ? 26f + RowGap : 0f) + (26f + RowGap)
                : 3f * (42f + RowGap) + (p.Topic == "seaskimmer" ? 2f : 1f) * (26f + RowGap) + (p.TwoFovs ? 26f + RowGap : 0f)),
        Content = inner =>
        {
            if (PlainPreview(p.Topic))
            {
                Rect mr = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
                GUILayout.Space(RowGap);
                float mw = SmallW(S.PreviewReset.T);
                if (GUI.Button(new Rect(mr.xMax - mw, mr.y + 3f, mw, 20f), S.PreviewReset.T, _sbtn)) { p.ResetView(); p.Pitch = 35f; }
                return;
            }
            // the munition: a preset with the game's own values, or the missile sandbox
            Rect m = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
            GUILayout.Space(RowGap);
            GUI.Label(new Rect(m.x, m.y, 90f, 26f), p.Topic == "torpedoroute" ? S.PreviewTorpedo.T : S.PreviewMissile.T, _rowLabel);
            float px = m.xMax;
            for (int i = Scene.Presets.Length - 1; i >= 0; i--)
            {
                string t = Scene.Presets[i].name.T;
                float bw = SmallW(t);
                px -= bw;
                if (GUI.Button(new Rect(px, m.y + 3f, bw, 20f), t, p.Preset == i ? _sbtnOn : _sbtn) && p.Preset != i)
                {
                    // deferred: a preset changes the card's rows (pattern buttons, the seeker-angle row) - not inside one GUI event
                    int pick = i;
                    Defer(() => Scene.SetPreset(pick));
                }
                px -= 4f;
            }
            Rect note = GUILayoutUtility.GetRect(inner, 20f, GUILayout.Width(inner), GUILayout.Height(20f));
            if (p.Topic == "torpedoroute") GUI.Label(note, S.PreviewFromGameTorpedo.T, _dimMid);
            else if (!p.Sandbox) GUI.Label(note, S.PreviewFromGame.T, _dimMid);
            if (p.Topic == "torpedoroute")
            {
                // the game's own depth and maximum range, in feet and nautical miles
                float ftPerUnit = Runner.MetersPerUnit * 3.28084f;
                float maxDepth = p.Ammo != null ? Mathf.Max(100f, p.Ammo._maxDepthUnity * ftPerUnit) : 2000f;
                float maxRun = p.Ammo != null ? Mathf.Max(2f, p.Ammo._launchRangesInUnity.y / Runner.UnitsPerNm) : 50f;
                p.TorpedoDepthFt = PreviewSlider(S.PreviewTorpedoDepth.T, p.TorpedoDepthFt, 5f, Mathf.Max(maxDepth, p.TorpedoDepthFt), 5f, inner, Units.Q.Height);
                p.TorpedoRunNm = PreviewSlider(S.PreviewTorpedoRun.T, p.TorpedoRunNm, 0.5f, Mathf.Max(maxRun, p.TorpedoRunNm), 0.5f, inner, Units.Q.Distance);
                if (p.TorpedoModes.Length > 1)
                {
                    Rect r = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
                    GUILayout.Space(RowGap);
                    GUI.Label(new Rect(r.x, r.y, 120f, 26f), S.PreviewPattern.T, _rowLabel);
                    float bx = r.xMax;
                    for (int i = p.TorpedoModes.Length - 1; i >= 0; i--)
                    {
                        AmmunitionParameters.SearchMode mode = p.TorpedoModes[i];
                        string t = Scene.PatternName(mode).T;
                        float bw = Mathf.Max(30f, SmallW(t));
                        bx -= bw;
                        if (GUI.Button(new Rect(bx, r.y + 3f, bw, 20f), t, p.TorpedoSearch == mode ? _sbtnOn : _sbtn)) Defer(() => p.TorpedoSearch = mode);
                        bx -= 4f;
                    }
                }
                Rect g = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
                GUILayout.Space(RowGap);
                float rw = SmallW(S.PreviewReset.T);
                if (GUI.Button(new Rect(g.xMax - rw, g.y + 3f, rw, 20f), S.PreviewReset.T, _sbtn))
                {
                    p.ResetView();
                    p.Yaw = 0f;      // the torpedo route starts looking along it from above
                    p.Pitch = 55f;
                }
            }
            else
            {
                // altitude in feet, as the game shows it: 5 ft (wave-top) to 2000 ft (an SS-N-19 / SS-N-12 group leader)
                if (p.TwoFovs)
                {
                    // SeekerFOV=wide,narrow: narrow when fired at a target, wide at a position (to-do 75)
                    Rect fr = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
                    GUILayout.Space(RowGap);
                    GUI.Label(new Rect(fr.x, fr.y, 120f, 26f), S.PreviewFiredAt.T, _rowLabel);
                    float fx = fr.xMax;
                    foreach (bool wide in new[] { true, false })
                    {
                        string t = (wide ? S.PreviewFiredAtPosition : S.PreviewFiredAtTarget).F(
                            (wide ? p.Ammo._wideSeekerFOV : p.Ammo._narrowSeekerFOV).ToString("0.#", CultureInfo.InvariantCulture));
                        float bw = SmallW(t);
                        fx -= bw;
                        bool w = wide;
                        if (GUI.Button(new Rect(fx, fr.y + 3f, bw, 20f), t, p.WideFov == wide ? _sbtnOn : _sbtn) && p.WideFov != wide)
                            Defer(() => Scene.SetPreviewFov(w));
                        fx -= 4f;
                    }
                }
                float altFt = PreviewSlider(S.PreviewAltitude.T, p.AltitudeM * 3.28084f, 5f, 2000f, 5f, inner, Units.Q.Height);
                float range = PreviewSlider(S.PreviewRange.T, p.RangeNm, 2f, 100f, 1f, inner, Units.Q.Distance);
                float fov = PreviewSlider(S.PreviewFov.T, p.HalfFovDeg, 3f, 45f, 1f, inner);
                p.AltitudeM = altFt / 3.28084f;
                p.RangeNm = range;
                p.HalfFovDeg = fov;
                if (p.Topic == "seaskimmer")
                {
                    Rect r = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
                    GUILayout.Space(RowGap);
                    GUI.Label(new Rect(r.x, r.y, 120f, 26f), S.PreviewHeights.T, _rowLabel);
                    float bx = r.xMax;
                    foreach (int k in new[] { 50, 25, 10, 1, 0 })
                    {
                        string t = k == 0 ? S.PreviewAuto.T : k.ToString(CultureInfo.InvariantCulture);
                        float bw = Mathf.Max(30f, SmallW(t));
                        bx -= bw;
                        bool on = Mathf.RoundToInt(p.Exaggerate) == k;
                        if (GUI.Button(new Rect(bx, r.y + 3f, bw, 20f), t, on ? _sbtnOn : _sbtn)) p.Exaggerate = k;
                        bx -= 4f;
                    }
                }
                Rect g = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
                GUILayout.Space(RowGap);
                float rw = SmallW(S.PreviewReset.T);
                GUI.Label(new Rect(g.x, g.y, inner - rw - CheckW - 24f, 26f), S.PreviewGhost.T, _rowLabel);
                p.Ghost = GUI.Toggle(new Rect(g.xMax - rw - 10f - CheckW, g.y + 3f, CheckW, CheckW), p.Ghost, GUIContent.none, _toggle);
                if (GUI.Button(new Rect(g.xMax - rw, g.y + 3f, rw, 20f), S.PreviewReset.T, _sbtn)) p.ResetView();
            }
        },
    };

    /// <summary>A preview-only number: its text and value on a line, the slider under it.</summary>
    /// <summary>A preview slider in game units (nm / ft / kts) shown in the Units setting's (to-do 69).</summary>
    private static float PreviewSlider(string label, float value, float min, float max, float step, float inner, Units.Q q)
    {
        float f = Units.Factor(q);
        if (f == 1f) return PreviewSlider(Units.Relabel(label), value, min, max, step, inner);
        return PreviewSlider(Units.Relabel(label), value * f, min * f, max * f, NiceStep(step * f), inner) / f;
    }

    private static float PreviewSlider(string label, float value, float min, float max, float step, float inner)
    {
        Rect r = GUILayoutUtility.GetRect(inner, 42f, GUILayout.Width(inner), GUILayout.Height(42f));
        GUILayout.Space(RowGap);
        GUI.Label(new Rect(r.x, r.y, inner - ValueW - 8f, 22f), label, _rowLabel);
        GUI.Label(new Rect(r.xMax - ValueW, r.y + 1f, ValueW, 20f), Fmt(value, step), _value);
        Rect sr = new Rect(r.x, r.y + 24f, inner, ThumbW);
        SliderTrack(sr, value, min, max);
        float v = GUI.HorizontalSlider(sr, value, min, max, _skin.horizontalSlider, _skin.horizontalSliderThumb);
        return step > 0f ? Mathf.Round(v / step) * step : v;
    }

    // ---- the help line ------------------------------------------------------------------------------------------------------------

    /// <summary>Under the page: "press a key", else a status message, else what the row under the mouse does, else a hint.</summary>
    private static void HelpBar()
    {
        Rect hb = new Rect(SideW, _win.height - HelpH, W - SideW, HelpH);
        if (Repaint)
        {
            GUI.DrawTexture(hb, _headerTex);
            GUI.DrawTexture(new Rect(hb.x, hb.y, hb.width, 1f), _linesTex);
        }
        Rect tr = new Rect(hb.x + PadL, hb.y + 4f, hb.width - PadL - 12f, hb.height - 6f);
        if (_keyCapture != null) GUI.Label(tr, S.MenuPressKey.T, _helpAccent);
        else if (Time.unscaledTime < _statusUntil) GUI.Label(tr, _status, _helpAccent);
        else if (_hoverText != null) GUI.Label(tr, _hoverText, _help);
        else if (_hover != null)
        {
            string d = _hover.HelpText;
            GUI.Label(tr, "<color=#D7D7D7>" + _hover.LabelText + "</color>     " + (d ?? ""), _help);
        }
        else GUI.Label(tr, S.MenuHelpHint.F(KeyName(Plugin.ToggleKey.Value)), _helpDim);
    }

    // ---- folding ----

    private static Dictionary<string, bool> _folds;
    private static string _foldsRaw;

    private static Dictionary<string, bool> Folds()
    {
        string raw = Plugin.MenuFolds.Value ?? "";
        if (_folds != null && raw == _foldsRaw) return _folds;
        _foldsRaw = raw;
        _folds = new Dictionary<string, bool>();
        foreach (string part in raw.Split(','))
        {
            int eq = part.IndexOf('=');
            if (eq > 0) _folds[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Trim() == "1";
        }
        return _folds;
    }

    private static bool IsOpen(string groupKey) =>
        Folds().TryGetValue(groupKey, out bool open) ? open : !SettingsCatalog.FoldedByDefault.Contains(groupKey);

    private static void SetOpen(string groupKey, bool open)
    {
        var f = new Dictionary<string, bool>(Folds()) { [groupKey] = open };
        Plugin.MenuFolds.Value = string.Join(",", f.Select(kv => kv.Key + "=" + (kv.Value ? "1" : "0")));
        _dirty = true;
    }

    private static void SetAll(List<MenuItem> switches, bool on)
    {
        foreach (MenuItem it in switches)
            if (it.Entry != null && (bool)it.Entry.BoxedValue != on) SetValue(it.Entry, on);
        _dirty = true;
    }

    // ---- values, reset, saving ----------------------------------------------------------------------------------------------------

    /// <summary>A control's new value, applied at the end of the event.</summary>
    private static void SetValue(ConfigEntryBase e, object v) => Defer(() => ApplyValue(e, v));

    private static void ApplyValue(ConfigEntryBase e, object v)
    {
        e.BoxedValue = v;
        _dirty = true;
        if (e is ConfigEntry<string> s && IsColourEntry(s)) Style.Apply();
        SyncFrom(e);   // linked headings follow (menu syncs)
    }

    private static bool IsColourEntry(ConfigEntryBase e) => SettingsCatalog.All.Any(it => it.Colour && it.Entry == e);

    private static bool IsDefault(ConfigEntryBase e)
    {
        if (e.BoxedValue is float f && e.DefaultValue is float d) return Mathf.Abs(f - d) < 1e-5f;
        if (e.BoxedValue is string s && e.DefaultValue is string ds) return string.Equals(s.Trim(), ds.Trim(), StringComparison.OrdinalIgnoreCase);
        return Equals(e.BoxedValue, e.DefaultValue);
    }

    private static void ResetEntry(ConfigEntryBase e)
    {
        SetValue(e, e.DefaultValue);
        _edit.Remove(e);
    }

    private static void Reset(IEnumerable<MenuItem> items)
    {
        foreach (MenuItem it in items.ToList())
        {
            if (it.Entry != null) { if (!IsDefault(it.Entry)) ResetEntry(it.Entry); }
        }
        // the two custom switches with a default: Show all units on (and with it the horizon limit), the view itself untouched
        if (items.Any(it => it.Tab == SettingsCatalog.General))
            Plugin.Visibility.Value = (Plugin.VisibilityMode)Plugin.Visibility.DefaultValue;
        GUIUtility.keyboardControl = 0;
        _dirty = true;
    }

    /// <summary>Write both cfg files once a change is done; on close also give the files back their save-on-set.</summary>
    private static void Flush(bool closing)
    {
        if (_dirty)
        {
            _dirty = false;
            try { Plugin.Cfg?.Save(); } catch (Exception e) { Plugin.LogOnce("menu-save", e); }
            try { Style.Save(); } catch (Exception e) { Plugin.LogOnce("menu-save-colours", e); }
            try { ExtConfig.Save(); } catch (Exception e) { Plugin.LogOnce("menu-save-extensions", e); }
        }
        if (closing)
        {
            if (Plugin.Cfg != null) Plugin.Cfg.SaveOnConfigSet = true;
            Style.SetSaveOnSet(true);
            ExtConfig.SetSaveOnSet(true);
        }
    }

    private static float ConfirmW(string text) => Mathf.Max(SmallW(text), SmallW(S.MenuClickAgain.F(text)));

    /// <summary>A button that needs a second click within 3 s (reset tab / all, delete / load preset).</summary>
    private static bool ConfirmAt(Rect r, string text, string key, GUIStyle style, bool shortWait = false)
    {
        bool waiting = _confirm == key && Time.unscaledTime < _confirmUntil;
        string shown = waiting ? (shortWait ? S.MenuClickAgainShort.T : S.MenuClickAgain.F(text)) : text;
        if (!GUI.Button(r, shown, waiting ? _sbtnOn : style)) return false;
        if (waiting) { _confirm = null; return true; }
        _confirm = key;
        _confirmUntil = Time.unscaledTime + 3f;
        return false;
    }

    private static void Status(string s)
    {
        _status = s;
        _statusUntil = Time.unscaledTime + 4f;
    }

    // ---- presets ------------------------------------------------------------------------------------------------------------------

    private static string PresetDir => Path.Combine(Plugin.ModDirectory, "presets");

    // ---- colour presets (to-do 79): presets/colours/*.ini hold only "Colours|section|key = hex" lines -----------------------------

    private static string ColourPresetDir => Path.Combine(PresetDir, "colours");

    /// <summary>
    /// Built in, cannot be deleted. Colour-blind: Paul Tol's "vibrant" scheme (made to stay apart for red-green colour blindness) on the
    /// colours that must not be confused - sides, radar / sonar / infra-red, jamming, laser; everything else keeps its default.
    /// </summary>
    private static readonly (TextKey name, Dictionary<string, string> colours)[] BuiltInColours =
    {
        (S.MenuColoursDefault, null),
        // (the colour-blind palette moved to the example addon examples/ColourBlindPalette, user 2026-11-09)
    };

    private static IEnumerable<MenuItem> ColourItems => SettingsCatalog.All.Where(it => it.Colour && it.Entry != null);

    private static void SaveColourPreset(string name)
    {
        try
        {
            Directory.CreateDirectory(ColourPresetDir);
            var lines = new List<string> { "# Sensor View colour preset - every colour of the options menu. Load it from the General tab's Colour presets." };
            foreach (MenuItem it in ColourItems) lines.Add(Key(it) + " = " + it.Entry.GetSerializedValue());
            File.WriteAllLines(Path.Combine(ColourPresetDir, name + ".ini"), lines);
            Status(S.MenuPresetSaved.F(name));
            _colourPresetName = "";
            GUIUtility.keyboardControl = 0;
            _presetsRead = -100f;
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    private static void DeleteColourPreset(string name)
    {
        try { File.Delete(Path.Combine(ColourPresetDir, name + ".ini")); Status(S.MenuPresetDeleted.F(name)); }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
        _presetsRead = -100f;
    }

    /// <summary>A saved colour preset: only colour lines are applied (any other line in the file is ignored).</summary>
    private static void LoadColourPreset(string name)
    {
        try
        {
            var byKey = new Dictionary<string, ConfigEntryBase>(StringComparer.OrdinalIgnoreCase);
            foreach (MenuItem it in ColourItems) byKey[Key(it)] = it.Entry;
            int n = 0;
            foreach (string line in File.ReadAllLines(Path.Combine(ColourPresetDir, name + ".ini")))
            {
                if (line.StartsWith("#")) continue;
                int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                if (eq < 0 || !byKey.TryGetValue(line.Substring(0, eq).Trim(), out ConfigEntryBase e)) continue;
                try { e.SetSerializedValue(line.Substring(eq + 3).Trim()); n++; } catch (Exception ex) { Plugin.LogOnce("colour-preset-value", ex); }
            }
            AfterColours(name, n);
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    /// <summary>A built-in palette: every colour back to its default, then the palette's own colours over it.</summary>
    private static void LoadBuiltInColours(int i)
    {
        var (name, colours) = BuiltInColours[i];
        LoadPalette(name.T, colours);
    }

    /// <summary>Every colour back to its default, then the palette's colours (by SensorViewColors.cfg key, "RRGGBB") over it.</summary>
    private static void LoadPalette(string name, IDictionary<string, string> colours)
    {
        var map = colours != null ? new Dictionary<string, string>(colours, StringComparer.OrdinalIgnoreCase) : null;
        int n = 0;
        foreach (MenuItem it in ColourItems)
        {
            if (!(it.Entry is ConfigEntry<string> e)) continue;
            string v = map != null && map.TryGetValue(e.Definition.Key, out string c) ? c : (string)e.DefaultValue;
            if (e.Value != v) { e.Value = v; n++; }
        }
        AfterColours(name, n);
    }

    private static void AfterColours(string name, int n)
    {
        _edit.Clear();
        _dirty = true;
        Style.Apply();
        Status(S.MenuColourPresetLoaded.F(name, n));
    }

    private static Card ColourPresetsCard() => new Card { Title = S.MenuColourPresets.T, Big = true, Height = ColourPresetsHeight, Content = ColourPresetsContent };

    private static float ColourPresetsHeight(float inner) => (BuiltInColours.Length + _colourOffers.Count + _colourPresets.Length) * 26f + 28f;

    /// <summary>Palettes addons offer (API 7, SensorViewApi.OfferColourPreset), copied at the Layout event with the preset list.</summary>
    private static readonly List<(string module, string name, IDictionary<string, string> colours)> _colourOffers =
        new List<(string, string, IDictionary<string, string>)>();

    private static void ColourPresetsContent(float inner)
    {
        float w1 = ConfirmW(S.MenuLoad.T), w2 = ConfirmW(S.MenuDelete.T);
        for (int i = 0; i < BuiltInColours.Length; i++)
        {
            Rect r = GUILayoutUtility.GetRect(inner, 24f, GUILayout.Width(inner), GUILayout.Height(24f));
            GUILayout.Space(2f);
            GUI.Label(new Rect(r.x, r.y, inner - w1 - w2 - 16f, 24f), BuiltInColours[i].name.T + "  " + S.MenuBuiltIn.T, _rowLabel);
            int k = i;
            if (ConfirmAt(new Rect(r.xMax - w2 - 6f - w1, r.y + 2f, w1, 20f), S.MenuLoad.T, "cload-builtin:" + k, _sbtn)) Defer(() => LoadBuiltInColours(k));
        }
        foreach (var (module, oname, colours) in _colourOffers)
        {
            Rect r = GUILayoutUtility.GetRect(inner, 24f, GUILayout.Width(inner), GUILayout.Height(24f));
            GUILayout.Space(2f);
            GUI.Label(new Rect(r.x, r.y, inner - w1 - w2 - 16f, 24f), S.MenuOfferedRow.F(oname, module), _rowLabel);
            string n = oname;
            var c = colours;
            if (ConfirmAt(new Rect(r.xMax - w2 - 6f - w1, r.y + 2f, w1, 20f), S.MenuLoad.T, "cload-offer:" + module + "/" + n, _sbtn)) Defer(() => LoadPalette(n, c));
        }
        foreach (string name in _colourPresets)
        {
            Rect r = GUILayoutUtility.GetRect(inner, 24f, GUILayout.Width(inner), GUILayout.Height(24f));
            GUILayout.Space(2f);
            GUI.Label(new Rect(r.x, r.y, inner - w1 - w2 - 16f, 24f), name, _rowLabel);
            string n = name;
            if (ConfirmAt(new Rect(r.xMax - w2 - 6f - w1, r.y + 2f, w1, 20f), S.MenuLoad.T, "cload:" + n, _sbtn)) Defer(() => LoadColourPreset(n));
            if (ConfirmAt(new Rect(r.xMax - w2, r.y + 2f, w2, 20f), S.MenuDelete.T, "cdel:" + n, _sbtn)) Defer(() => DeleteColourPreset(n));
        }
        Rect s = GUILayoutUtility.GetRect(inner, 26f, GUILayout.Width(inner), GUILayout.Height(26f));
        string clean = CleanName(_colourPresetName);
        string btn = _colourPresets.Contains(clean, StringComparer.OrdinalIgnoreCase) ? S.MenuOverwrite.T : S.MenuSave.T;
        float bw = Mathf.Max(SmallW(S.MenuOverwrite.T), SmallW(S.MenuSave.T)), fw = 150f;
        GUI.Label(new Rect(s.x, s.y, inner - bw - fw - 16f, 26f), S.MenuSaveColoursAs.T, _rowLabel);
        _colourPresetName = GUI.TextField(new Rect(s.xMax - bw - 6f - fw, s.y + 3f, fw, 20f), _colourPresetName ?? "", 40, _field);
        bool was = GUI.enabled;
        GUI.enabled = was && clean.Length > 0;
        if (GUI.Button(new Rect(s.xMax - bw, s.y + 3f, bw, 20f), btn, _sbtn)) Defer(() => SaveColourPreset(clean));
        GUI.enabled = was;
    }

    /// <summary>The preset list, read again every 2 s - only in a Layout event, so the rows stay the same through the event.</summary>
    private static void RefreshPresets()
    {
        if (Event.current.type != EventType.Layout) return;
        if (_colourOffers.Count != Extensions.ColourOffers.Count) { _colourOffers.Clear(); _colourOffers.AddRange(Extensions.ColourOffers); }
        if (Time.unscaledTime - _presetsRead <= 2f) return;
        _presetsRead = Time.unscaledTime;
        _colourOffers.Clear();
        _colourOffers.AddRange(Extensions.ColourOffers);
        try
        {
            _presets = Directory.Exists(PresetDir)
                ? Directory.GetFiles(PresetDir, "*.ini").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray()
                : new string[0];
            _colourPresets = Directory.Exists(ColourPresetDir)
                ? Directory.GetFiles(ColourPresetDir, "*.ini").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray()
                : new string[0];
        }
        catch (Exception e) { Plugin.LogOnce("presets-list", e); _presets = new string[0]; }
    }

    private static string CleanName(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in (s ?? "").Trim())
            if (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-' || ch == '_') sb.Append(ch);
        return sb.ToString().Trim();
    }

    /// <summary>Every menu setting (colours too) as "file|section|key = value" lines.</summary>
    private static void SavePreset(string name)
    {
        try
        {
            Directory.CreateDirectory(PresetDir);
            // colours have their own presets since 2026-11-05 (to-do 79): a setting preset leaves them alone
            var lines = new List<string> { "# Sensor View preset - every setting of the options menu (not the colours: see presets/colours), as saved values. Load it from the menu." };
            foreach (MenuItem it in SettingsCatalog.All)
                if (it.Entry != null && !it.Colour) lines.Add(Key(it) + " = " + it.Entry.GetSerializedValue());
            lines.Add("General|Visibility|Mode = " + Plugin.Visibility.GetSerializedValue());
            File.WriteAllLines(Path.Combine(PresetDir, name + ".ini"), lines);
            Status(S.MenuPresetSaved.F(name));
            _presetName = "";
            GUIUtility.keyboardControl = 0;
            _presetsRead = -100f;
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    private static void DeletePreset(string name)
    {
        try { File.Delete(Path.Combine(PresetDir, name + ".ini")); Status(S.MenuPresetDeleted.F(name)); }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
        _presetsRead = -100f;
    }

    private static void LoadPreset(string name)
    {
        try
        {
            var byKey = new Dictionary<string, ConfigEntryBase>(StringComparer.OrdinalIgnoreCase);
            foreach (MenuItem it in SettingsCatalog.All) if (it.Entry != null) byKey[Key(it)] = it.Entry;
            byKey["General|Visibility|Mode"] = Plugin.Visibility;
            int n = 0;
            foreach (string line in File.ReadAllLines(Path.Combine(PresetDir, name + ".ini")))
            {
                if (line.StartsWith("#")) continue;
                int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                if (eq < 0 || !byKey.TryGetValue(line.Substring(0, eq).Trim(), out ConfigEntryBase e)) continue;
                try { e.SetSerializedValue(line.Substring(eq + 3).Trim()); n++; } catch (Exception ex) { Plugin.LogOnce("preset-value", ex); }
            }
            _edit.Clear();
            _dirty = true;
            Style.Apply();
            Status(S.MenuPresetLoaded.F(name, n));
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    private static string _lastCycled;

    /// <summary>
    /// The preset key (to-do 73): loads the preset after the one it loaded last (name order, or PresetCycle's order), and returns the
    /// note to show. Works with the menu closed: the cfg is written once at the end instead of on every value.
    /// </summary>
    internal static string CyclePreset()
    {
        try
        {
            string[] all = Directory.Exists(PresetDir)
                ? Directory.GetFiles(PresetDir, "*.ini").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray()
                : new string[0];
            string[] cycle = all;
            string wanted = Plugin.PresetCycle.Value ?? "";
            if (wanted.Trim().Length > 0)
                cycle = wanted.Split(',').Select(n => n.Trim())
                    .Select(n => all.FirstOrDefault(a => string.Equals(a, n, StringComparison.OrdinalIgnoreCase)))
                    .Where(n => n != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (cycle.Length == 0) return S.PresetNone.T;
            int at = _lastCycled == null ? -1 : Array.FindIndex(cycle, n => string.Equals(n, _lastCycled, StringComparison.OrdinalIgnoreCase));
            string next = cycle[(at + 1) % cycle.Length];
            bool save = Plugin.Cfg != null && Plugin.Cfg.SaveOnConfigSet;
            if (Plugin.Cfg != null) Plugin.Cfg.SaveOnConfigSet = false;
            try { LoadPreset(next); }
            finally { if (Plugin.Cfg != null) Plugin.Cfg.SaveOnConfigSet = save; }
            if (!Open) Flush(false);   // the menu writes the files itself while open
            _lastCycled = next;
            return S.PresetCycled.F(next);
        }
        catch (Exception e) { Plugin.LogOnce("preset-cycle", e); return S.MenuCouldNot.F(e.Message); }
    }

    private static string Key(MenuItem it) => (it.Colour ? "Colours|" : "General|") + it.Entry.Definition.Section + "|" + it.Entry.Definition.Key;

    // ---- the game's typing flag, styles ---------------------------------------------------------------------------------------------

    /// <summary>The game's own "typing in a text box" flag: its hotkeys stay quiet while one of our text boxes has the keyboard.</summary>
    private static void SetTyping(bool typing)
    {
        try
        {
            if (!Singleton<InputHandler>.InstanceExists()) return;
            InputHandler ih = Singleton<InputHandler>.Instance;
            if (typing) { ih.typingActive = true; _weSetTyping = true; }
            else if (_weSetTyping) { _weSetTyping = false; if (ih.typingElement == null) ih.typingActive = false; }
        }
        catch (Exception e) { Plugin.LogOnce("menu-typing", e); }
    }

    private static string Words(string s)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) sb.Append(' ');
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    private static Texture2D Tex(Color c)
    {
        var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    // ---- the game's look (NoesisGUI theme, read 2026-11-02 from globalgamemanagers.assets: NoesisTheme.Brushes.DarkRed.xaml /
    // NoesisTheme.Styles.xaml / SeaPower.Theme.*, OptionsMenuView.xaml in sharedassets1, the in-mission Window in sharedassets0) ----
    private static readonly Color Background = Hex(0x2B2D31), Header = Hex(0x1E1F22), Contrast = Hex(0x242629), ButtonGrey = Hex(0x393D40),
        Lines = Hex(0x3F4147), Text = Hex(0x949AA1), Highlight = Hex(0xD7D7D7), Red = Hex(0xC04A3C), Orange = Hex(0xD5A876),
        Dim = Hex(0x6B7077), Hover = Hex(0x303237);

    private static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

    private static Font _font;
    private static bool _fontTried;

    /// <summary>
    /// The game's UI font is Roboto, but only as a Noesis font inside resources.assets (no font file on disk); a Unity Font of it is
    /// used if one loads, else the first of Roboto / Segoe UI / Arial ... the system has installed, else Unity's own. Logged once.
    /// </summary>
    private static Font GameFont()
    {
        if (_fontTried) return _font;
        _fontTried = true;
        foreach (string path in new[] { "ui/fonts/Roboto-Regular", "ui/fonts/Roboto", "Resources/ui/fonts/Roboto-Regular" })
        {
            try { _font = Resources.Load<Font>(path); } catch (Exception e) { Plugin.LogOnce("menu-font-" + path, e); }
            if (_font != null) break;
        }
        // only a family the system really has: a missing first name makes Unity fail (and log two lines) on every glyph request,
        // which froze the game with the menu open (2026-11-02, "Unable to find a font file with the specified Family Name [Roboto]")
        if (_font == null)
            try
            {
                var installed = new HashSet<string>(Font.GetOSInstalledFontNames() ?? new string[0], StringComparer.OrdinalIgnoreCase);
                foreach (string name in new[] { "Roboto", "Segoe UI", "Arial", "Liberation Sans", "DejaVu Sans" })
                    if (installed.Contains(name)) { _font = Font.CreateDynamicFontFromOSFont(name, 12); break; }
            }
            catch (Exception e) { Plugin.LogOnce("menu-font-os", e); }
        Plugin.Log.LogInfo("Options menu font: " + (_font != null ? _font.name + " (" + string.Join(", ", _font.fontNames ?? new string[0]) + ")" : "Unity default"));
        return _font;
    }

    private static void Styles()
    {
        if (_winStyle != null && _skin != null) return;
        if (_white == null) _white = Tex(Color.white);
        Font font = GameFont();
        _heights.Clear();

        _skin = UnityEngine.Object.Instantiate(GUI.skin);
        _skin.hideFlags = HideFlags.HideAndDontSave;
        if (font != null) _skin.font = font;

        _headerTex = Tex(Header);
        _bgTex = Tex(Background);
        _contrastTex = Tex(Contrast);
        _linesTex = Tex(Lines);
        _hoverTex = Tex(Hover);
        _trackTex = Tex(ButtonGrey);
        _fillTex = Tex(Red);
        _triDown = Triangle(Highlight, true);
        _triRight = Triangle(Highlight, false);

        // the window is solid (user 2026-11-03: "make menu not transparent anymore"); PanelOpacity is the small button's only
        _winStyle = new GUIStyle(GUI.skin.window) { padding = new RectOffset(0, 0, 0, 0), border = new RectOffset(0, 0, 0, 0), font = font };
        _winStyle.normal.background = _winStyle.onNormal.background = _bgTex;
        _title = Plain(12, Text);
        _title.alignment = TextAnchor.MiddleLeft;
        _dim = Plain(12, Dim);
        _dimMid = Plain(12, Dim);
        _dimMid.alignment = TextAnchor.MiddleLeft;
        _accent = Plain(12, Orange);
        _accent.wordWrap = true;
        _accentMid = Plain(12, Orange);
        _accentMid.alignment = TextAnchor.MiddleLeft;
        _wrap = Plain(12, Text);
        _wrap.wordWrap = true;
        _hint = Plain(12, Dim);
        _hint.alignment = TextAnchor.MiddleLeft;
        // a row's text: wraps, middle of its line; a note in the dim grey (rich text)
        _rowLabel = Plain(12, Text);
        _rowLabel.alignment = TextAnchor.MiddleLeft;
        _rowLabel.wordWrap = true;
        _rowLabel.richText = true;

        // the side list: tabs in the big text (the open one light, on the page colour with a red bar - drawn by Sidebar), sections under it
        _sideOff = Flat(null, Hover, Text, Highlight, 14, new RectOffset(17, 8, 0, 0));
        _sideOn = Flat(null, null, Highlight, Highlight, 14, new RectOffset(17, 8, 0, 0));
        _navBtn = Flat(null, Hover, Text, Highlight, 12, new RectOffset(0, 0, 0, 0));
        _navOff = Plain(12, Text);
        _navOff.alignment = TextAnchor.MiddleLeft;
        _navOff.richText = true;
        _navOff.clipping = TextClipping.Clip;
        _navOn = new GUIStyle(_navOff);
        _navOn.normal.textColor = _navOn.hover.textColor = Highlight;

        _page = new GUIStyle { padding = new RectOffset((int)PadL, (int)PadR, 0, 16), margin = new RectOffset(0, 0, 0, 0) };
        // a card: a darker panel with a 1 px line round it; its title in the accent colour, or a section's name in the big light text
        _card = new GUIStyle
        {
            border = new RectOffset(1, 1, 1, 1), margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset((int)CardPadX, (int)CardPadX, (int)CardPadTop, (int)CardPadBottom),
        };
        _card.normal.background = Box(Contrast, Lines);
        _cardTitle = Plain(12, Orange);
        _cardTitle.alignment = TextAnchor.MiddleLeft;
        _cardSubTitle = Plain(11, Orange);
        _cardSubTitle.alignment = TextAnchor.MiddleLeft;
        _cardSubTitle.fontStyle = FontStyle.Italic;
        _cardTitleBig = Plain(14, Highlight);
        _cardTitleBig.alignment = TextAnchor.MiddleLeft;
        _bandTitle = Plain(14, Highlight);
        _bandTitle.alignment = TextAnchor.MiddleLeft;
        _bandBtn = Flat(null, Hover, Highlight, Highlight, 14, new RectOffset(0, 0, 0, 0));

        // buttons: flat grey, red with light text under the mouse or pressed; _sbtnOn = the "on" / armed state (red)
        _button = Btn(ButtonGrey, Red, Text, Highlight, 12, new RectOffset(8, 8, 7, 7));
        _sbtn = Btn(ButtonGrey, Red, Text, Highlight, 12, new RectOffset(7, 7, 3, 3));
        _sbtnOn = Btn(Red, Red, Highlight, Highlight, 12, new RectOffset(7, 7, 3, 3));
        _helpBtn = Btn(ButtonGrey, Red, Orange, Highlight, 12, new RectOffset(0, 0, 0, 0));
        _previewLabel = Plain(12, Highlight);
        _previewLabel.alignment = TextAnchor.MiddleLeft;
        _previewLabel.clipping = TextClipping.Clip;
        _resetBtn = new GUIStyle();
        _resetBtn.normal.background = ResetIcon(ButtonGrey, Orange);
        _resetBtn.hover.background = _resetBtn.active.background = ResetIcon(Red, Highlight);
        _closeBtn = new GUIStyle();
        _closeBtn.normal.background = Cross(Header, Text, (int)TitleH);
        _closeBtn.hover.background = _closeBtn.active.background = Cross(Red, Highlight, (int)TitleH);
        _clearBtn = new GUIStyle();
        _clearBtn.normal.background = Cross(Header, Dim, 20);
        _clearBtn.hover.background = _clearBtn.active.background = Cross(ButtonGrey, Highlight, 20);

        // text boxes: dark, no border, grey text going light while typing
        _field = new GUIStyle(GUI.skin.textField) { fontSize = 12, font = font, padding = new RectOffset(5, 5, 3, 3), border = new RectOffset(0, 0, 0, 0) };
        _field.normal.background = _field.hover.background = _field.focused.background = _field.active.background = _headerTex;
        _field.normal.textColor = Text;
        _field.hover.textColor = _field.focused.textColor = _field.active.textColor = Highlight;
        _field.alignment = TextAnchor.MiddleLeft;
        _searchField = new GUIStyle(_field) { padding = new RectOffset(6, 4, 3, 3) };
        _searchField.normal.background = _searchField.hover.background = _searchField.focused.background = _searchField.active.background = null;
        // a number's value: a small box with a 1 px line, light centred text
        _value = new GUIStyle(_field) { alignment = TextAnchor.MiddleCenter, border = new RectOffset(1, 1, 1, 1) };
        _value.normal.background = _value.hover.background = _value.focused.background = _value.active.background = Box(ButtonGrey, Lines);
        _value.normal.textColor = Highlight;

        // the check box: 20 x 20 grey, red with a dark tick when on, a lighter grey under the mouse
        _toggle = new GUIStyle { fixedWidth = 20f, fixedHeight = 20f, margin = new RectOffset(0, 0, 0, 0), border = new RectOffset(0, 0, 0, 0) };
        _toggle.normal.background = _toggle.active.background = CheckTex(ButtonGrey, false);
        _toggle.hover.background = CheckTex(Lines, false);
        _toggle.onNormal.background = _toggle.onHover.background = _toggle.onActive.background = CheckTex(Red, true);

        // the help line
        _help = Plain(12, Text);
        _help.wordWrap = true;
        _help.richText = true;
        _help.clipping = TextClipping.Clip;
        _helpAccent = new GUIStyle(_help) { richText = false };
        _helpAccent.normal.textColor = Orange;
        _helpDim = new GUIStyle(_help) { richText = false };
        _helpDim.normal.textColor = Dim;

        // the slider (its track and the red part left of the thumb are drawn by Slider) and the scrollbar
        _skin.horizontalSlider = new GUIStyle { fixedHeight = ThumbW, margin = new RectOffset(0, 0, 0, 0) };
        _skin.horizontalSliderThumb = new GUIStyle { fixedWidth = ThumbW, fixedHeight = ThumbW };
        _skin.horizontalSliderThumb.normal.background = _skin.horizontalSliderThumb.active.background = Disc(Red, (int)ThumbW);
        _skin.horizontalSliderThumb.hover.background = _skin.horizontalSliderThumb.focused.background = Disc(Highlight, (int)ThumbW);
        _skin.verticalScrollbar = new GUIStyle { fixedWidth = BarW, margin = new RectOffset((int)BarGap, 0, 0, 0), border = new RectOffset(0, 0, 0, 0) };
        _skin.verticalScrollbar.normal.background = Tex(new Color(ButtonGrey.r, ButtonGrey.g, ButtonGrey.b, 0.35f));
        _skin.verticalScrollbarThumb = new GUIStyle { fixedWidth = BarW, border = new RectOffset(0, 0, 0, 0) };
        _skin.verticalScrollbarThumb.normal.background = Tex(Text);
        _skin.verticalScrollbarThumb.hover.background = _skin.verticalScrollbarThumb.active.background = Tex(Highlight);
        _skin.verticalScrollbarUpButton = new GUIStyle { fixedWidth = BarW, fixedHeight = 0f };
        _skin.verticalScrollbarDownButton = new GUIStyle { fixedWidth = BarW, fixedHeight = 0f };
        _skin.horizontalScrollbar = new GUIStyle { fixedHeight = 0f };
        _skin.scrollView = new GUIStyle();
    }

    private static GUIStyle Plain(int size, Color col)
    {
        var s = new GUIStyle(GUI.skin.label) { fontSize = size, font = _font, wordWrap = false };
        s.normal.textColor = s.hover.textColor = col;
        return s;
    }

    private static GUIStyle Btn(Color bg, Color hover, Color text, Color hoverText, int size, RectOffset pad)
    {
        var s = new GUIStyle(GUI.skin.button) { fontSize = size, font = _font, padding = pad, border = new RectOffset(0, 0, 0, 0), alignment = TextAnchor.MiddleCenter };
        s.normal.background = s.onNormal.background = Tex(bg);
        s.hover.background = s.active.background = s.onHover.background = s.onActive.background = Tex(hover);
        s.normal.textColor = s.onNormal.textColor = text;
        s.hover.textColor = s.active.textColor = s.onHover.textColor = s.onActive.textColor = hoverText;
        return s;
    }

    /// <summary>A text button without a box (null = see-through), lit under the mouse; text on the left.</summary>
    private static GUIStyle Flat(Color? bg, Color? hover, Color text, Color hoverText, int size, RectOffset pad)
    {
        var s = new GUIStyle { fontSize = size, font = _font, padding = pad, border = new RectOffset(0, 0, 0, 0), alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
        s.normal.background = bg.HasValue ? Tex(bg.Value) : null;
        s.hover.background = s.active.background = hover.HasValue ? Tex(hover.Value) : null;
        s.normal.textColor = text;
        s.hover.textColor = s.active.textColor = hoverText;
        return s;
    }

    private static Texture2D NewTex(int w, int h)
    {
        return new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
        };
    }

    /// <summary>An n x n texture painted per pixel; f gets the pixel centre with the origin top left.</summary>
    private static Texture2D Paint(int n, Func<Vector2, Color> f)
    {
        Texture2D t = NewTex(n, n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                t.SetPixel(x, y, f(new Vector2(x + 0.5f, n - y - 0.5f)));
        t.Apply();
        return t;
    }

    /// <summary>fg at coverage a over bg (a see-through bg takes fg's colour).</summary>
    private static Color Over(Color bg, Color fg, float a)
    {
        if (bg.a <= 0f) return new Color(fg.r, fg.g, fg.b, a);
        return new Color(Mathf.Lerp(bg.r, fg.r, a), Mathf.Lerp(bg.g, fg.g, a), Mathf.Lerp(bg.b, fg.b, a), bg.a);
    }

    /// <summary>Coverage of a square with corners rounded by rad (for the button backgrounds).</summary>
    private static float RoundedSquare(Vector2 p, int n, float rad)
    {
        float cx = Mathf.Clamp(p.x, rad, n - rad), cy = Mathf.Clamp(p.y, rad, n - rad);
        return Mathf.Clamp01(rad - Vector2.Distance(p, new Vector2(cx, cy)) + 0.5f);
    }

    /// <summary>A small fold arrow (10 x 10): pointing down (open) or right (folded).</summary>
    private static Texture2D Triangle(Color col, bool down)
    {
        Vector2 a, b, c;
        if (down) { a = new Vector2(1f, 2.5f); b = new Vector2(9f, 2.5f); c = new Vector2(5f, 7.5f); }
        else { a = new Vector2(2.5f, 1f); b = new Vector2(7.5f, 5f); c = new Vector2(2.5f, 9f); }
        return Paint(10, p => new Color(col.r, col.g, col.b, Mathf.Clamp01(InsideTri(p, a, b, c) + 0.5f)));
    }

    /// <summary>The signed distance into a triangle (positive inside), whichever way round its corners go.</summary>
    private static float InsideTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float s = Mathf.Sign((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
        float Edge(Vector2 u, Vector2 v)
        {
            Vector2 e = v - u;
            return s * (e.x * (p.y - u.y) - e.y * (p.x - u.x)) / Mathf.Max(1e-6f, e.magnitude);
        }
        return Mathf.Min(Edge(a, b), Mathf.Min(Edge(b, c), Edge(c, a)));
    }

    /// <summary>The reset button (18 x 18): a rounded square with a round arrow on it.</summary>
    private static Texture2D ResetIcon(Color bg, Color fg)
    {
        const int n = 18;
        Vector2 c = new Vector2(9f, 9.5f);
        const float rad = 4.6f, stroke = 1.5f;
        Vector2 top = new Vector2(c.x, c.y - rad);
        Vector2 tip = top + new Vector2(3.2f, 0f), b1 = top + new Vector2(-0.6f, -3f), b2 = top + new Vector2(-0.6f, 3f);
        return Paint(n, p =>
        {
            Color col = bg;
            col.a = RoundedSquare(p, n, 2f);
            Vector2 d = p - c;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;   // -90 = up (y down)
            float ring = ang > -90f && ang < -25f ? 0f : Mathf.Clamp01(stroke * 0.5f - Mathf.Abs(d.magnitude - rad) + 0.5f);
            float head = Mathf.Clamp01(InsideTri(p, tip, b1, b2) + 0.5f);
            return Over(col, fg, Mathf.Max(ring, head));
        });
    }

    /// <summary>A close cross on a square (the title bar's close, the search box's clear).</summary>
    private static Texture2D Cross(Color bg, Color fg, int n)
    {
        float h = n * 0.5f, k = n >= 22 ? 4f : 3.5f;
        Vector2 a = new Vector2(h - k, h - k), b = new Vector2(h + k, h + k), c = new Vector2(h + k, h - k), d = new Vector2(h - k, h + k);
        return Paint(n, p => Over(bg, fg, Mathf.Clamp01(0.75f - Mathf.Min(SegDist(p, a, b), SegDist(p, c, d)) + 0.5f)));
    }

    /// <summary>A fill with a 1 px line round it.</summary>
    private static Texture2D Box(Color fill, Color line)
    {
        Texture2D t = NewTex(3, 3);
        t.filterMode = FilterMode.Point;
        for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++) t.SetPixel(x, y, x == 1 && y == 1 ? fill : line);
        t.Apply();
        return t;
    }

    /// <summary>A round thumb, smooth edged.</summary>
    private static Texture2D Disc(Color col, int n)
    {
        float h = n * 0.5f;
        return Paint(n, p => new Color(col.r, col.g, col.b, Mathf.Clamp01(h - 0.5f - Vector2.Distance(p, new Vector2(h, h)) + 0.5f)));
    }

    /// <summary>The game's check box: 20 x 20, corners rounded 1.75 px; ticked = a dark tick (the game's #1E1F22) on it.</summary>
    private static Texture2D CheckTex(Color fill, bool tick)
    {
        const int n = 20;
        Vector2 a = new Vector2(5f, 10.5f), b = new Vector2(8.5f, 14f), c = new Vector2(15f, 6.5f);   // top-left origin
        return Paint(n, p =>
        {
            Color col = fill;
            col.a = RoundedSquare(p, n, 1.75f);
            if (tick)
            {
                float k = Mathf.Clamp01(1.6f - Mathf.Min(SegDist(p, a, b), SegDist(p, b, c)));
                col = new Color(Mathf.Lerp(col.r, Header.r, k), Mathf.Lerp(col.g, Header.g, k), Mathf.Lerp(col.b, Header.b, k), col.a);
            }
            return col;
        });
    }

    private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }
}
