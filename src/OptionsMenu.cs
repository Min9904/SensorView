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
/// The options menu (the simple menu, user 2026-12-22; drawn from SettingsCatalog): one solid window.
///   - a side list: search (every tab), the tabs, and under the open tab its blocks - a click scrolls there (and unfolds it); a dot
///     marks blocks with changed settings; the tab's reset at the bottom;
///   - the page: foldable blocks ("n changed"), each with cards in two columns or full width;
///   - one row: [colour square][colour hex] where the setting draws in a colour, its text (wraps), a reset arrow while it is not the
///     default, a gear when it has finer settings (they open in a dark box under it, some with page buttons), its control at the right
///     edge (check box; slider and number box; key; choices). What hybrid view rules out stays under a black tint;
///   - the help line at the bottom: what the row under the mouse does (also status messages and "press a key").
/// Opened with the gear next to the main button or Shift + the toggle key. Drawn with Unity IMGUI (OnGUI) - on top of the game's
/// windows, which a window the user opens should be (the HUD stays TextGL, under them). While the mouse is over it the game is told
/// the mouse is over a window, and while one of its text boxes has focus the game's own typing flag (InputHandler.typingActive) keeps
/// the game's hotkeys quiet. Every change a control makes is applied at the end of the event (Defer), so rows that appear or go
/// with it never change the layout halfway through an event. Settings are written to the cfg when a change is done (mouse released).
/// </summary>
internal static partial class OptionsMenu
{
    internal static bool Open;
    internal static readonly string[] Tabs = { SettingsCatalog.Tactical, SettingsCatalog.Weapons, SettingsCatalog.Appearance, SettingsCatalog.General,
        SettingsCatalog.Mods, SettingsCatalog.Developer };

    // ---- sizes (1080-line units) ----
    private const float W = 1160f, H = 760f, TitleH = 22f, SideW = 200f, HelpH = 40f;
    private const float PadL = 16f, PadR = 10f, BarW = 10f, BarGap = 4f, ColGap = 12f;
    private const float CardPadX = 10f, CardPadTop = 6f, CardPadBottom = 8f;
    private const float ContentW = W - SideW - BarW - BarGap - PadL - PadR;   // 920
    private const float ColW = (ContentW - ColGap) * 0.5f;                     // 454
    private const float SwatchW = 16f, HexW = 74f, LeadW = SwatchW + 5f + HexW + 8f;
    private const float CheckW = 20f, ResetW = 18f, GearW = 20f, KeyW = 100f, RowGap = 2f, ThumbW = 16f;
    private const float PickW = 220f, PickH = 250f, PickPad = 20f, WheelD = 180f;
    private const int WindowId = 0x5E5501;
    private const string SearchName = "sv-menu-search";

    private static Rect _win;            // in 1080-line units
    private static bool _winPlaced;
    private static Rect _screenRect;     // screen pixels, top-left origin
    private static float _scale = 1f;
    private static Vector2 _scroll;
    private static string _search = "";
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
    private static string _status = "";
    private static float _statusUntil;

    private static readonly List<Action> _deferred = new List<Action>();
    private static MenuItem _hover;                  // the row under the mouse (this event)
    private static string _hoverText;                // ... or a line of its own instead of the row's help
    private static bool _pageHot;                    // the mouse is over the page (not the side list / help line)
    private static string _jump;                     // a section to scroll to once laid out
    private static string _currentGroup;             // the section at the top of the page (side list)
    private static readonly Dictionary<string, float> _secY = new Dictionary<string, float>(), _secYNext = new Dictionary<string, float>();
    private static readonly Dictionary<string, int> _changed = new Dictionary<string, int>();
    private static readonly Dictionary<string, float> _heights = new Dictionary<string, float>();
    private static readonly Dictionary<string, MenuItem> _extItems = new Dictionary<string, MenuItem>();

    private static GUIStyle _winStyle, _title, _dim, _dimMid, _accent, _accentMid, _button, _sbtn, _sbtnOn, _field, _searchField,
        _value, _toggle, _hint, _sideOn, _sideOff, _navBtn, _navOn, _navOff, _page, _card, _cardTitle, _detail, _gearBtn, _gearOn, _dimCentre, _bandTitle, _bandBtn,
        _rowLabel, _wrap, _resetBtn, _closeBtn, _clearBtn, _help, _helpAccent, _helpDim;
    private static Texture2D _white, _headerTex, _bgTex, _contrastTex, _linesTex, _hoverTex, _trackTex, _fillTex, _barTex, _triDown, _triRight;
    private static GUISkin _skin;

    internal static bool ContainsMouse()
    {
        if (!Open) return false;
        Vector3 m = Input.mousePosition;
        return _screenRect.Contains(new Vector2(m.x, Screen.height - m.y));
    }

    /// <summary>For the automated runs (QA "menu ..."): open a tab at a block, with a row's gear open (part of its label) and its page.</summary>
    internal static string ShowFor(string tab, string block, string gear, string page)
    {
        SettingsCatalog.Build();
        if (!Open) Toggle();
        string t = Tabs.FirstOrDefault(x => x.StartsWith(tab ?? "", StringComparison.OrdinalIgnoreCase));
        if (t == null) return "no tab " + tab;
        Plugin.MenuTab.Value = t;
        _search = "";
        _scroll = Vector2.zero;
        _openGears.Clear();
        MenuItem at = SettingsCatalog.All.FirstOrDefault(x => x.Tab == t && !string.IsNullOrEmpty(block) && x.Group.StartsWith(block, StringComparison.OrdinalIgnoreCase));
        if (at != null) JumpTo(at.GroupKey);
        if (!string.IsNullOrEmpty(gear))
            foreach (MenuItem x in SettingsCatalog.All)
                if (x.Tab == t && x.Children.Count > 0 && (gear == "*" || x.Label.IndexOf(gear, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    _openGears.Add(x);
                    if (!string.IsNullOrEmpty(page)) _gearPage[x] = page;
                }
        return t + (at != null ? " / " + at.Group : "") + ", " + _openGears.Count + " gears open";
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
            // (not while something in it is dragged or typed in: the Menu size slider moved away under the mouse, 50 % <-> 200 %)
            // (and never wider than the screen: the slider that makes it smaller again would be out of reach)
            if (GUIUtility.hotControl == 0 && !_textFocus)
                _scale = Mathf.Max(0.4f, Mathf.Min(Screen.width / W, Screen.height / 1080f * Mathf.Clamp(Plugin.MenuScale.Value, 0.5f, 2f)));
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
            // and so does Enter
            if (ev.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter) && GUIUtility.keyboardControl != 0)
            {
                GUIUtility.keyboardControl = 0;
                ev.Use();
            }
            _bodyOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
            _bodyUnit = Mathf.Max(0.01f, (GUIUtility.GUIToScreenPoint(new Vector2(100f, 0f)).x - _bodyOrigin.x) / 100f);
            // the problems list changes at most once a second; keep one copy per layout pass so Layout and Repaint agree
            if (ev.type == EventType.Layout || _probs == null) _probs = new List<Problems.Item>(Problems.All);
            KeyCapture();
            pickGuard = PickGuard();
            bool wasEnabled = GUI.enabled;
            if (pickGuard) GUI.enabled = false;
            try
            {
                _hover = null;
                _hoverText = null;
                CountChanged();
                int tab = Math.Max(0, Array.IndexOf(Tabs, Plugin.MenuTab.Value));
                TitleBar();
                Sidebar(tab);
                Page(tab);
            }
            finally { GUI.enabled = wasEnabled; }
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
            if (Changed(it))
                _changed[it.GroupKey] = (_changed.TryGetValue(it.GroupKey, out int n) ? n : 0) + 1;
    }

    private static bool Changed(MenuItem it)
    {
        if (it.Entry != null && !IsDefault(it.Entry)) return true;
        if (it.Cells != null) foreach (var c in it.Cells) if (c != null && !IsDefault(c)) return true;
        return it.SharedHex != null && !IsDefault(it.ColourEntry);
    }

    private static int ChangedIn(string groupKey) => _changed.TryGetValue(groupKey, out int n) ? n : 0;

    // ---- the side list ------------------------------------------------------------------------------------------------------------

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
        if (s != cur) { string v = s; Defer(() => { _search = v; _scroll = Vector2.zero; }); }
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

        // the tab's reset, at the bottom
        string tabName = Tabs[tab];
        if (!searching && SettingsCatalog.All.Any(it => it.Tab == tabName))
        {
            Rect rr = new Rect(10f, bottom - 38f, SideW - 20f, 28f);
            if (ConfirmAt(rr, S.MenuResetTab.F(SettingsCatalog.TabText(tabName)), "tab" + tab, _button, true))
                Defer(() =>
                {
                    Reset(SettingsCatalog.All.Where(it => it.Tab == tabName).ToList());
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
            string text = first.GroupText;
            Rect r = new Rect(0f, y, SideW, 20f);
            if (GUI.Button(r, GUIContent.none, _navBtn)) { string k = first.GroupKey; Defer(() => JumpTo(k)); }
            float x = 22f;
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

    /// <summary>Pieces the menu draws itself (MenuItem.Part).</summary>
    internal enum Part { None, ModeText, Problems, ResetAll, ResetColours, ColourPresets, Exceptions, Files, DebugStatus, WhoDraws, Extensions }

    private static void Page(int tab)
    {
        Event ev = Event.current;
        Rect view = new Rect(SideW, TitleH, W - SideW, _win.height - TitleH - HelpH);
        _pageHot = view.Contains(ev.mousePosition) && !PickerHot(ev.mousePosition);
        GUILayout.BeginArea(view);
        _scroll = GUILayout.BeginScrollView(_scroll, false, true, GUIStyle.none, _skin.verticalScrollbar, GUIStyle.none);
        GUILayout.BeginVertical(_page, GUILayout.Width(ContentW + PadL + PadR));
        string tabName = Tabs[tab];
        ReadExtensions();
        if (Searching) SearchResults();
        else
        {
            if (tabName != SettingsCatalog.General) ProblemsBanner();
            Blocks(tabName);
        }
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
            // the block being read: the last one that starts above the top of the view (+ a little)
            _currentGroup = null;
            float best = float.MinValue;
            foreach (var kv in _secY)
                if (kv.Value <= _scroll.y + 40f && kv.Value > best) { best = kv.Value; _currentGroup = kv.Key; }
        }
    }

    private sealed class Card
    {
        internal string Title;
        internal int Side = -1;                          // 0 left, 1 right, 2 full width, -1 = the next free place
        internal readonly List<MenuItem> Items = new List<MenuItem>();
    }

    private static bool Hybrid(MenuItem it) => it.Blocked != null && it.Blocked();

    /// <summary>The row is on the page: its condition holds (a row only hybrid view rules out stays, under a black tint).</summary>
    private static bool Shown(MenuItem it) =>
        (it.Visible == null || it.Visible()) && (it.Part != Part.WhoDraws || _claimed.Count > 0);

    /// <summary>A tab's blocks, each a foldable band with its cards; then the cards other mods put into the tab.</summary>
    private static void Blocks(string tabName)
    {
        List<MenuItem> items = SettingsCatalog.All.Where(it => it.Tab == tabName && it.Parent == null).ToList();
        bool first = true;
        for (int i = 0; i < items.Count;)
        {
            int j = i;
            string key = items[i].GroupKey;
            var cards = new List<Card>();
            string sub = null;
            for (; j < items.Count && items[j].GroupKey == key; j++)
            {
                MenuItem it = items[j];
                if (cards.Count == 0 || it.SubKey != sub) { cards.Add(new Card { Title = it.SubText, Side = it.Side }); sub = it.SubKey; }
                if (Shown(it)) cards[cards.Count - 1].Items.Add(it);
            }
            cards.RemoveAll(c => c.Items.Count == 0);
            if (Band(items[i], first)) Cards(cards);
            first = false;
            i = j;
        }
        // (the Mods tab shows each extension's own rows in its card already)
        List<Card> more = tabName == SettingsCatalog.Mods ? _noCards : ModuleCards(tabName);
        if (more.Count > 0) { GUILayout.Space(16f); Cards(more); }
    }

    /// <summary>A block's title line: a fold arrow and its name, "n changed", a line. False = folded away.</summary>
    private static bool Band(MenuItem head, bool first)
    {
        string key = head.GroupKey;
        bool open = IsOpen(key);
        GUILayout.Space(first ? 6f : 16f);
        Rect r = GUILayoutUtility.GetRect(ContentW, 26f, GUILayout.Width(ContentW), GUILayout.Height(26f));
        if (Repaint) _secYNext[key] = r.y;
        string title = head.GroupText;
        float tw = _bandTitle.CalcSize(new GUIContent(title)).x;
        float titleEnd = Mathf.Min(r.x + 22f + tw + 8f, r.xMax);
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
        if (Repaint && r.xMax - lx > 8f) GUI.DrawTexture(new Rect(lx, r.y + 13f, r.xMax - lx, 1f), _linesTex);
        GUILayout.Space(8f);
        return open;
    }

    /// <summary>Cards in two columns, each in its own (Side); a full-width card ends the columns above it.</summary>
    private static void Cards(List<Card> cards)
    {
        var left = new List<Card>();
        var right = new List<Card>();
        bool gap = false;
        void Flush()
        {
            if (left.Count + right.Count == 0) return;
            if (gap) GUILayout.Space(ColGap);
            gap = true;
            GUILayout.BeginHorizontal();
            Column(left);
            GUILayout.Space(ColGap);
            Column(right);
            GUILayout.EndHorizontal();
            left.Clear();
            right.Clear();
        }
        foreach (Card c in cards)
        {
            if (c.Side == 2)
            {
                Flush();
                if (gap) GUILayout.Space(ColGap);
                gap = true;
                bool ext = c.Items.RemoveAll(it => it.Part == Part.Extensions) > 0;
                DrawCard(c, ContentW - 2f * CardPadX);
                if (ext) ExtensionCards();
            }
            else if (c.Side == 1 || (c.Side < 0 && left.Count > right.Count)) right.Add(c);
            else left.Add(c);
        }
        Flush();
    }

    private static void Column(List<Card> cards)
    {
        GUILayout.BeginVertical(GUILayout.Width(ColW));
        for (int i = 0; i < cards.Count; i++)
        {
            if (i > 0) GUILayout.Space(ColGap);
            DrawCard(cards[i], ColW - 2f * CardPadX);
        }
        GUILayout.EndVertical();
    }

    /// <summary>The card keeps the colour boxes' space on every row: only when at least half of them have one.</summary>
    private static bool ColourColumn(List<MenuItem> items)
    {
        int n = 0;
        foreach (MenuItem it in items) if (it.ColourEntry != null) n++;
        return n > 0 && n * 2 >= items.Count;
    }

    private static void DrawCard(Card c, float inner)
    {
        GUILayout.BeginVertical(_card, GUILayout.Width(inner + 2f * CardPadX));
        if (c.Title != null) CardTitle(c.Title, inner);
        bool col = ColourColumn(c.Items);
        foreach (MenuItem it in c.Items) Item(it, col, inner);
        GUILayout.EndVertical();
    }

    private static void CardTitle(string title, float inner)
    {
        GUI.Label(GUILayoutUtility.GetRect(inner, 20f, GUILayout.Width(inner), GUILayout.Height(20f)), title, _cardTitle);
        Rect rule = GUILayoutUtility.GetRect(inner, 1f, GUILayout.Width(inner), GUILayout.Height(1f));
        if (Repaint) GUI.DrawTexture(rule, _linesTex);
        GUILayout.Space(5f);
    }

    /// <summary>One entry of a card: a row with what is open behind its gear, a heading, a note, or a piece the menu draws itself.</summary>
    private static void Item(MenuItem it, bool colourColumn, float inner, bool gear = true)
    {
        switch (it.Kind)
        {
            case MenuItem.Shape.Heading: Heading(it.LabelText, inner); return;
            case MenuItem.Shape.Info: Note(it.LabelText, inner); return;
            case MenuItem.Shape.Content: Piece(it, inner); return;
        }
        gear = gear && HasDetails(it);
        Row(it, colourColumn, inner, gear);
        if (it.Says != null && it.SaysWhen()) Note(it.Says, inner);
        if (gear && _openGears.Contains(it)) Details(it, inner);
    }

    private static void Heading(string text, float inner)
    {
        GUILayout.Space(3f);
        GUI.Label(GUILayoutUtility.GetRect(inner, 20f, GUILayout.Width(inner), GUILayout.Height(20f)), text, _cardTitle);
    }

    /// <summary>A dark box with a grey bar at its left: what a choice means, a warning.</summary>
    private static void Note(string text, float inner)
    {
        float h = _wrap.CalcHeight(new GUIContent(text), inner - 20f) + 10f;
        Rect r = GUILayoutUtility.GetRect(inner, h, GUILayout.Width(inner), GUILayout.Height(h));
        if (Repaint)
        {
            GUI.DrawTexture(r, _headerTex);
            GUI.DrawTexture(new Rect(r.x, r.y, 2f, r.height), _trackTex);
        }
        GUI.Label(new Rect(r.x + 10f, r.y + 5f, r.width - 20f, h - 10f), text, _wrap);
        GUILayout.Space(RowGap + 2f);
    }

    // ---- behind a row's gear ---------------------------------------------------------------------------------------------------------

    private static readonly HashSet<MenuItem> _openGears = new HashSet<MenuItem>();
    private static readonly Dictionary<MenuItem, string> _gearPage = new Dictionary<MenuItem, string>();

    /// <summary>The row is on something (a switch on, a choice other than Off / Hide): its finer settings mean something.</summary>
    private static bool Active(MenuItem it)
    {
        if (it.Entry == null) return it.Get == null || it.Get();
        object v = it.Entry.BoxedValue;
        return !(v is bool b && !b) && !(v is Enum && v.ToString() == "Off");
    }

    private static bool HasDetails(MenuItem it) => it.Children.Count > 0 && !Hybrid(it) && Active(it) && it.Children.Any(Shown);

    private static void Details(MenuItem parent, float inner)
    {
        const float pad = 10f;
        GUILayout.BeginVertical(_detail, GUILayout.Width(inner));
        float w = inner - 2f * pad;
        List<MenuItem> rows = parent.Children.Where(Shown).ToList();
        List<string> pages = rows.Where(x => x.Page != null).Select(x => x.Page).Distinct().ToList();
        if (pages.Count > 0)
        {
            if (!_gearPage.TryGetValue(parent, out string page) || !pages.Contains(page)) page = pages[0];
            // the page buttons, on as many lines as they need
            float x = 0f;
            int lines = 1;
            foreach (string p in pages) { float bw = SmallW(p); if (x > 0f && x + bw > w) { x = 0f; lines++; } x += bw + 4f; }
            Rect r = GUILayoutUtility.GetRect(w, lines * 24f + 4f, GUILayout.Width(w), GUILayout.Height(lines * 24f + 4f));
            x = 0f;
            float y = r.y;
            foreach (string p in pages)
            {
                float bw = SmallW(p);
                if (x > 0f && x + bw > w) { x = 0f; y += 24f; }
                string to = p;
                if (GUI.Button(new Rect(r.x + x, y, bw, 20f), p, p == page ? _sbtnOn : _sbtn)) Defer(() => _gearPage[parent] = to);
                x += bw + 4f;
            }
            rows.RemoveAll(q => q.Page != null && q.Page != page);
        }
        CellHeads(rows, w);
        bool col = ColourColumn(rows);
        foreach (MenuItem it in rows) Item(it, col, w);
        GUILayout.EndVertical();
        Rect box = GUILayoutUtility.GetLastRect();
        if (Repaint) GUI.DrawTexture(new Rect(box.x, box.y, 2f, box.height), _barTex);
        GUILayout.Space(RowGap + 2f);
    }

    /// <summary>"Search" and "Tracking" over the two switches of each seeker type, where there are any.</summary>
    private static void CellHeads(List<MenuItem> rows, float w)
    {
        if (!rows.Any(q => q.Kind == MenuItem.Shape.Cells)) return;
        Rect r = GUILayoutUtility.GetRect(w, 18f, GUILayout.Width(w), GUILayout.Height(18f));
        GUI.Label(new Rect(r.xMax - 2f * CellW, r.y, CellW, 18f), S.MenuSearchCone.T, _dimCentre);
        GUI.Label(new Rect(r.xMax - CellW, r.y, CellW, 18f), S.MenuTrackingCone.T, _dimCentre);
    }

    // ---- one row ------------------------------------------------------------------------------------------------------------------

    private const float CellW = 62f, SliderW = 104f, NumberW = 60f;

    private struct RowLay { internal float LabelX, LabelW, ResetX, GearX, ControlW; }

    private static RowLay Lay(MenuItem it, bool colourColumn, float inner, bool gear)
    {
        float cw = ControlW(it);
        var l = new RowLay { ControlW = cw, LabelX = colourColumn || it.ColourEntry != null ? LeadW : 0f };
        float x = inner - cw - (cw > 0f ? 6f : 0f);
        // a row that can have a gear keeps its place free, or the reset arrow would jump under the mouse when the gear goes
        bool place = gear || it.Children.Count > 0;
        l.GearX = x - (place ? GearW : 0f);
        l.ResetX = l.GearX - (place ? 4f : 0f) - ResetW;
        l.LabelW = Mathf.Max(40f, l.ResetX - 6f - l.LabelX);
        return l;
    }

    private static bool IsNumber(MenuItem it) => it.Entry != null && !it.Colour && it.Entry.SettingType == typeof(float);

    private static float ControlW(MenuItem it)
    {
        if (it.Cells != null) return it.Cells.Length * CellW;
        if (it.Press != null) return SmallW(PressText(it)) + 8f;
        if (it.Entry == null) return CheckW;
        if (it.Colour) return 0f;
        Type t = it.Entry.SettingType;
        if (t == typeof(bool)) return CheckW;
        if (t == typeof(float)) return SliderW + 8f + NumberW;
        if (t == typeof(KeyCode)) return KeyW;
        if (t.IsEnum)
        {
            float w = 0f;
            if (Many(t)) { foreach (object v in Enum.GetValues(t)) w = Mathf.Max(w, SmallW(EnumText(v))); return w + 2f * (StepW + 3f); }
            foreach (object v in Enum.GetValues(t)) w += SmallW(EnumText(v)) + 3f;
            return w - 3f;
        }
        return 80f;
    }

    private static string RowText(MenuItem it)
    {
        string text = it.Note == null ? it.LabelText : it.LabelText + "  <color=#6B7077>(" + it.NoteText + ")</color>";
        string by = Features.HandledBy(it);
        // (its layer is off in the view in the world: the setting still counts for maps, so it stays open to change)
        if (by == null && it.Layer != SensorViewLayers.None && (Layers.Main & it.Layer) == 0) return text + "  <color=#6B7077>(" + S.MenuLayerOff.T + ")</color>";
        return by == null ? text : text + "  <color=#D5A876>(" + S.MenuHandledBy.F(by) + ")</color>";
    }

    private static string PressText(MenuItem it) => Tx.Get(it.Key + ".button", it.PressText);

    private static float LabelHeight(string text, float w)
    {
        string k = ((int)w).ToString(CultureInfo.InvariantCulture) + "|" + text;
        if (!_heights.TryGetValue(k, out float h)) { h = _rowLabel.CalcHeight(new GUIContent(text), w); _heights[k] = h; }
        return h;
    }

    /// <summary>
    /// One setting: [colour preview][colour hex] where it draws in a colour, its text, a reset arrow while it is not the default, a gear
    /// when it has finer settings, its control on the right edge. What hybrid view rules out is shown under a black tint; a setting of
    /// a feature a mod draws now (Features) greyed, "handled by".
    /// </summary>
    private static void Row(MenuItem it, bool colourColumn, float inner, bool gear = false)
    {
        bool blocked = Hybrid(it), was = GUI.enabled;
        if (blocked || Features.HandledBy(it) != null) GUI.enabled = false;
        Rect r;
        try { r = RowBody(it, colourColumn, inner, gear, blocked); }
        finally { GUI.enabled = was; }
        if (blocked && Repaint)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.3f);   // (the disabled controls are half faded already)
            GUI.DrawTexture(new Rect(r.x - 6f, r.y - 1f, r.width + 12f, r.height + RowGap), _white);
            GUI.color = Color.white;
        }
    }

    private static Rect RowBody(MenuItem it, bool colourColumn, float inner, bool gear, bool blocked)
    {
        RowLay l = Lay(it, colourColumn, inner, gear);
        string text = RowText(it);
        float h = Mathf.Max(27f, LabelHeight(text, l.LabelW) + 4f);
        Rect r = GUILayoutUtility.GetRect(inner, h, GUILayout.Width(inner), GUILayout.Height(h));
        GUILayout.Space(RowGap);
        if (_pageHot && r.Contains(Event.current.mousePosition))
        {
            _hover = it;
            if (blocked) _hoverText = S.MenuNotInHybrid.T;
            else if (Repaint) GUI.DrawTexture(new Rect(r.x - 6f, r.y - 1f, r.width + 12f, r.height + 2f), _hoverTex);
        }
        if (it.ColourEntry != null)
        {
            if (it.SharedHex != null) _sharedHex[it.ColourEntry] = it.SharedHex;
            ColourBox(it.ColourEntry, r.x, r.y, h);
        }
        Rect lr = new Rect(r.x + l.LabelX, r.y, l.LabelW, h);
        GUI.Label(lr, text, _rowLabel);
        if (gear)
        {
            bool open = _openGears.Contains(it);
            if (GUI.Button(new Rect(r.x + l.GearX, r.y + (h - GearW) * 0.5f, GearW, GearW), GUIContent.none, open ? _gearOn : _gearBtn))
                Defer(() => { if (!_openGears.Remove(it)) _openGears.Add(it); });
        }
        float cx = r.x + inner - l.ControlW;
        Rect check = new Rect(cx, r.y + (h - CheckW) * 0.5f, CheckW, CheckW);
        Rect resetAt = new Rect(r.x + l.ResetX, r.y + (h - ResetW) * 0.5f, ResetW, ResetW);

        if (it.Cells != null)
        {
            for (int i = 0; i < it.Cells.Length; i++)
            {
                ConfigEntry<bool> c = it.Cells[i];
                Rect cell = new Rect(cx + i * CellW + (CellW - CheckW) * 0.5f, check.y, CheckW, CheckW);
                if (c == null) { GUI.Label(cell, "-", _dimCentre); continue; }
                bool now = GUI.Toggle(cell, c.Value, GUIContent.none, _toggle);
                if (now != c.Value) SetValue(c, now);
            }
            return r;
        }
        if (it.Press != null)
        {
            if (GUI.Button(new Rect(cx, r.y + (h - 20f) * 0.5f, l.ControlW, 20f), PressText(it), _sbtn)) Defer(it.Press);
            return r;
        }
        if (it.Entry == null)
        {
            bool on = it.Get();
            bool v = GUI.Toggle(check, on, GUIContent.none, _toggle);
            if (GUI.Button(lr, GUIContent.none, GUIStyle.none)) v = !on;
            if (v != on) { Defer(() => it.Set(v)); _dirty = true; }
            return r;
        }
        ConfigEntryBase e = it.Entry;
        bool own = it.SharedHex != null && !IsDefault(it.ColourEntry);   // (a seeker's own colour and opacity share the arrow)
        // the arrow is always asked for, unseen and of no size at the default: Unity numbers the controls in the order they are asked for, and one that
        // came and went with the default took the drag, or the typing, away from the slider and the number box after it (2026-12-22)
        bool changed = own || !IsDefault(e);
        if (GUI.Button(changed ? resetAt : default, GUIContent.none, changed ? _resetBtn : GUIStyle.none) && changed)
        {
            ResetEntry(e);
            if (own) ResetEntry(it.ColourEntry);
        }
        Type t = e.SettingType;
        if (it.Colour) { }   // a colour row: the colour boxes before the text are its control
        else if (t == typeof(bool))
        {
            bool on = (bool)e.BoxedValue;
            bool v = GUI.Toggle(check, on, GUIContent.none, _toggle);
            if (GUI.Button(lr, GUIContent.none, GUIStyle.none)) v = !on;   // a switch's text flips it too
            if (v != on) SetValue(e, v);
        }
        else if (IsNumber(it)) Slider(it, (ConfigEntry<float>)e, new Rect(r.xMax - NumberW, r.y + (h - 20f) * 0.5f, NumberW, 20f), new Rect(cx, r.y + (h - ThumbW) * 0.5f, SliderW, ThumbW));
        else if (t == typeof(KeyCode)) KeyButton(e, new Rect(cx, r.y + (h - 22f) * 0.5f, KeyW, 22f));
        else if (t.IsEnum) EnumButtons(e, cx, r.y + (h - 20f) * 0.5f);
        else GUI.Label(new Rect(cx, r.y, l.ControlW, h), e.GetSerializedValue(), _dimMid);
        return r;
    }

    /// <summary>The game's slider: a 2 px track, red up to the round red thumb (white under the mouse); the value box after it.</summary>
    private static void Slider(MenuItem it, ConfigEntry<float> e, Rect vr, Rect sr)
    {
        // shown units (Min / Max / Step are in them); a row in nm / ft / kts follows the Units setting (to-do 69)
        float uf = Units.Factor(it.Unit);
        float sc = (it.Scale > 0f ? it.Scale : 1f) * uf;
        float step = uf == 1f ? it.Step : NiceStep(it.Step * uf);
        float cur = (it.Shared != null && e.Value < 0f ? it.Shared() : e.Value) * sc;
        float max = Mathf.Max(it.Max * uf, cur), min = Mathf.Min(it.Min * uf, cur);
        if (Repaint) SliderTrack(sr, cur, min, max);
        float v = GUI.HorizontalSlider(sr, cur, min, max, _skin.horizontalSlider, _skin.horizontalSliderThumb);
        if (step > 0f && Mathf.Abs(v - cur) > 1e-6f) v = Mathf.Round(v / step) * step;   // only a dragged value snaps
        string suffix = it.Unit != Units.Q.None ? " " + Units.Unit(it.Unit) : it.Suffix ?? "";
        string shown = it.ZeroText != null && Mathf.Abs(cur) < 1e-4f ? it.ZeroText : Fmt(cur, step) + suffix;
        if (!_edit.TryGetValue(e, out string text)) text = shown;
        string typed = GUI.TextField(vr, text, 14, _value);
        if (typed != text)
        {
            _edit[e] = typed;
            var m = System.Text.RegularExpressions.Regex.Match(typed, @"-?\d+(\.\d+)?");   // (the unit after it does not matter)
            if (m.Success && float.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) v = f;
        }
        else if (!_textFocus) _edit.Remove(e);
        if (Mathf.Abs(v - cur) > 1e-4f * Mathf.Max(1f, Mathf.Abs(cur))) SetValue(e, (it.Shared != null ? Mathf.Max(0f, v) : v) / sc);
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

    private const float StepW = 22f;

    /// <summary>More choices than fit side by side: one at a time, with a button to either side.</summary>
    private static bool Many(Type t) => Enum.GetValues(t).Length > 8;

    private static void EnumButtons(ConfigEntryBase e, float x, float y)
    {
        if (Many(e.SettingType))
        {
            Array all = Enum.GetValues(e.SettingType);
            int at = Mathf.Max(0, Array.IndexOf(all, e.BoxedValue));
            float wide = 0f;
            foreach (object v in all) wide = Mathf.Max(wide, SmallW(EnumText(v)));
            if (GUI.Button(new Rect(x, y, StepW, 20f), "<", _sbtn)) SetValue(e, all.GetValue((at + all.Length - 1) % all.Length));
            if (GUI.Button(new Rect(x + StepW + 3f, y, wide, 20f), EnumText(all.GetValue(at)), _sbtnOn)) SetValue(e, all.GetValue((at + 1) % all.Length));
            if (GUI.Button(new Rect(x + StepW + wide + 6f, y, StepW, 20f), ">", _sbtn)) SetValue(e, all.GetValue((at + 1) % all.Length));
            return;
        }
        foreach (object value in Enum.GetValues(e.SettingType))
        {
            string text = EnumText(value);
            float w = SmallW(text);
            bool on = Equals(value, e.BoxedValue);
            if (GUI.Button(new Rect(x, y, w, 20f), text, on ? _sbtnOn : _sbtn) && !on) SetValue(e, value);
            x += w + 3f;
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
        Swatch(r, HexOf(e));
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

    private static readonly Dictionary<ConfigEntry<string>, Func<string>> _sharedHex = new Dictionary<ConfigEntry<string>, Func<string>>();

    /// <summary>A colour's hex; an empty one follows its shared colour (a seeker's own colour, Seekers).</summary>
    private static string HexOf(ConfigEntry<string> e) => string.IsNullOrEmpty(e.Value) && _sharedHex.TryGetValue(e, out var shared) ? shared() ?? "" : e.Value;

    /// <summary>The hex box of a colour (row and picker share the half-typed text).</summary>
    private static void HexField(ConfigEntry<string> e, Rect r)
    {
        if (!_edit.TryGetValue(e, out string text)) text = HexOf(e);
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
        string hex = (HexOf(_pick) ?? "").Trim().TrimStart('#');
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
            if (_pickDrag == 0 && !string.Equals(PickHex(), (HexOf(e) ?? "").Trim().TrimStart('#'), StringComparison.OrdinalIgnoreCase)) ReadPick();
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
            Swatch(new Rect(_pickRect.x + PickPad, rowY + 2f, SwatchW, SwatchW), HexOf(e));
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
        if (!string.Equals(hex, (HexOf(e) ?? "").Trim().TrimStart('#'), StringComparison.OrdinalIgnoreCase)) SetValue(e, hex);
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

    // ---- search, and the pieces the menu draws itself ---------------------------------------------------------------------------------

    private static bool Matches(MenuItem it, string q)
    {
        var ci = CultureInfo.InvariantCulture.CompareInfo;
        bool In(string s) => s != null && ci.IndexOf(s, q, CompareOptions.IgnoreCase) >= 0;
        if (it.Kind == MenuItem.Shape.Heading || it.Kind == MenuItem.Shape.Info || it.Part == Part.ModeText || it.Part == Part.Extensions) return false;
        return In(it.Label) || In(it.Help) || In(it.Group) || In(it.Sub) || In(it.Tab) || In(it.LabelText) || In(it.GroupText) || In(it.SubText)
               || In(SettingsCatalog.TabText(it.Tab)) || In(it.Page) || (it.Parent != null && In(it.Parent.LabelText)) || (it.Entry != null && In(it.Entry.Definition.Key));
    }

    /// <summary>Every row that matches, in cards by tab and card (folds and gears do not matter).</summary>
    private static void SearchResults()
    {
        string q = (_search ?? "").Trim();
        var hits = SettingsCatalog.All.Where(it => Matches(it, q) && Shown(it)).ToList();
        GUILayout.Space(8f);
        GUILayout.Label(hits.Count == 0 ? S.MenuNoMatch.T : S.MenuFound.F(hits.Count), _dim);
        GUILayout.Space(6f);
        var cards = new List<Card>();
        string at = null;
        foreach (MenuItem it in hits)
        {
            string path = SettingsCatalog.TabText(it.Tab) + "  /  " + it.SubText + (it.Parent != null ? "  /  " + it.Parent.LabelText + (it.Page != null ? "  /  " + it.Page : "") : "");
            if (path != at) { cards.Add(new Card { Title = path }); at = path; }
            cards[cards.Count - 1].Items.Add(it);
        }
        foreach (Card c in cards)
        {
            GUILayout.BeginVertical(_card, GUILayout.Width(ContentW));
            CardTitle(c.Title, ContentW - 2f * CardPadX);
            CellHeads(c.Items, ContentW - 2f * CardPadX);
            bool col = ColourColumn(c.Items);
            foreach (MenuItem it in c.Items) Item(it, col, ContentW - 2f * CardPadX, gear: false);
            GUILayout.EndVertical();
            GUILayout.Space(ColGap);
        }
    }

    private static bool _problemsOpen;

    private static void Piece(MenuItem it, float inner)
    {
        switch (it.Part)
        {
            case Part.ModeText:
                Note((Plugin.AllUnits ? S.MenuModeCheat : Plugin.Strict ? S.MenuModeStrict : S.MenuModeFair).T, inner);
                break;
            case Part.Problems: ProblemsPiece(it, inner); break;
            case Part.ResetAll:
                Wrap(S.MenuAllDefault.T, inner);
                GUILayout.Space(4f);
                ConfirmRow(S.MenuResetAll.T, "all", () => { Reset(SettingsCatalog.All, true); Status(S.MenuAllReset.T); });
                break;
            case Part.ResetColours:
                ConfirmRow(it.Label, "colours", () => Reset(SettingsCatalog.All.Where(x => x.ColourEntry != null).ToList(), true, true));
                break;
            case Part.ColourPresets: ColourPresetsContent(inner); break;
            case Part.Exceptions: ExceptionsPiece(inner); break;
            case Part.Files: FilesPiece(inner); break;
            case Part.DebugStatus: DebugContent(inner); break;
            case Part.WhoDraws:
                foreach (var (f, claim) in _claimed) FeatureRow(f, claim, inner);
                break;
        }
    }

    private static void ConfirmRow(string text, string key, Action action)
    {
        float w = ConfirmW(text);
        Rect r = GUILayoutUtility.GetRect(w, 24f, GUILayout.Width(w), GUILayout.Height(24f));
        if (ConfirmAt(new Rect(r.x, r.y + 2f, w, 20f), text, key, _sbtn)) Defer(action);
        GUILayout.Space(RowGap);
    }

    // ---- problems (to-do 68 + 78): a banner on every tab, the full list in General ------------------------------------------------

    private static List<Problems.Item> _probs;

    private static string ProbSummary()
    {
        if (_probs == null || _probs.Count == 0) return null;
        return _probs.Count == 1 ? S.ProblemsOne.F(_probs[0].Title) : S.ProblemsMany.F(_probs.Count);
    }

    /// <summary>One line at the top of the page when anything is off, with a button to the list.</summary>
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
        if (GUI.Button(new Rect(r.xMax - bw - 8f, r.y + 3f, bw, 20f), S.ProblemsShow.T, _sbtn)) Defer(ShowProblems);
    }

    private static void ShowProblems()
    {
        ClosePicker();
        Plugin.MenuTab.Value = SettingsCatalog.General;
        _dirty = true;
        _search = "";
        _problemsOpen = true;
        GUIUtility.keyboardControl = 0;
        foreach (MenuItem it in SettingsCatalog.All) if (it.Part == Part.Problems) { JumpTo(it.GroupKey); break; }
    }

    /// <summary>"Missing mods and errors": how many, and the list behind a button - what each means and how to fix it.</summary>
    private static void ProblemsPiece(MenuItem it, float inner)
    {
        var list = _probs ?? new List<Problems.Item>();
        Rect r = GUILayoutUtility.GetRect(inner, 27f, GUILayout.Width(inner), GUILayout.Height(27f));
        GUILayout.Space(RowGap);
        string text = list.Count == 0 ? S.ProblemsNone.T : (_problemsOpen ? S.MenuHide.T : S.MenuShowCount.F(list.Count));
        float bw = list.Count == 0 ? _dimMid.CalcSize(new GUIContent(text)).x : SmallW(text);
        GUI.Label(new Rect(r.x, r.y, inner - bw - 8f, r.height), it.LabelText, _rowLabel);
        Rect b = new Rect(r.xMax - bw, r.y + 3f, bw, 20f);
        if (list.Count == 0) { GUI.Label(b, text, _dimMid); return; }
        if (GUI.Button(b, text, _problemsOpen ? _sbtnOn : _sbtn)) Defer(() => _problemsOpen = !_problemsOpen);
        if (!_problemsOpen) return;
        foreach (Problems.Item p in list)
        {
            Wrap((p.Level == Problems.Level.Warning ? "! " : "i ") + p.Title, inner, _accent);
            if (!string.IsNullOrEmpty(p.Detail)) Wrap(p.Detail, inner);
            GUILayout.Space(4f);
        }
    }

    private static void Wrap(string text, float inner, GUIStyle style = null)
    {
        style ??= _wrap;
        float h = style.wordWrap ? style.CalcHeight(new GUIContent(text), inner) : 18f;
        GUI.Label(GUILayoutUtility.GetRect(inner, h, GUILayout.Width(inner), GUILayout.Height(h)), text, style);   // (a layout label would add its margin)
        GUILayout.Space(RowGap);
    }

    /// <summary>Every section of the exceptions files and what code mods set, read only.</summary>
    private static void ExceptionsPiece(float inner)
    {
        Wrap(S.MenuExceptionsIntro.F(Exceptions.FileName), inner);
        GUILayout.Space(4f);
        var all = Exceptions.Everything();
        if (all.Count == 0) Wrap(S.MenuNone.T, inner, _dim);
        foreach (var (section, keys, fromCode) in all)
        {
            Wrap("[" + section + "]" + (fromCode ? S.MenuSetByCode.T : ""), inner, _accent);
            foreach (var kv in keys) Wrap(kv.Key + " = " + kv.Value, inner);
            GUILayout.Space(4f);
        }
    }

    /// <summary>The exceptions, text and layout files read (ours, then every ticked mod's), and the buttons for them.</summary>
    private static void FilesPiece(float inner)
    {
        foreach (string name in new[] { Exceptions.FileName, Tx.FileName, Layouts.FileName })
        {
            List<string> files = name == Exceptions.FileName ? Exceptions.Files : name == Tx.FileName ? Tx.Files : Layouts.Files;
            Wrap(name, inner, _accent);
            if (files.Count == 0) Wrap(S.MenuNoModFiles.T, inner, _dim);
            foreach (string f in files) Wrap(Shorten(f), inner);
            GUILayout.Space(4f);
        }
        Buttons((S.MenuReadAgain.T, ReadAgain), (S.MenuWriteTemplates.T, () =>
        {
            try { Status(S.MenuTemplatesWritten.F(Shorten(Tx.WriteTemplate()), Shorten(Layouts.WriteTemplate()))); }
            catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
        }));
    }

    // ---- other mods --------------------------------------------------------------------------------------------------------------------

    private static readonly List<(Extensions.Entry e, bool rows, string line)> _extShown = new List<(Extensions.Entry, bool, string)>();
    private static readonly List<(int feature, List<Extensions.Entry> claim)> _claimed = new List<(int, List<Extensions.Entry>)>();

    /// <summary>What each extension shows is fixed at the Layout event, so an extension switched off by an error mid-event cannot
    /// change the control count between Layout and Repaint.</summary>
    private static void ReadExtensions()
    {
        if (Event.current.type != EventType.Layout && _extShown.Count == Extensions.All.Count) return;
        _extShown.Clear();
        foreach (Extensions.Entry e in Extensions.All)
            if (!e.Id.StartsWith("SensorView.", StringComparison.Ordinal)) _extShown.Add((e, e.Runs && e.Settings != null, ExtLine(e)));   // (not Sensor View's own rules)
        _claimed.Clear();
        for (int f = 0; f < Features.Count; f++)
        {
            List<Extensions.Entry> c = Features.Claimants(f);
            if (c.Count > 0) _claimed.Add((f, c));
        }
    }

    /// <summary>One full-width card per extension another mod registered: its switch on top, its own settings under it.</summary>
    private static void ExtensionCards()
    {
        if (!Plugin.ShowExtensions.Value) return;
        float inner = ContentW - 2f * CardPadX;
        foreach (var (e, rowsOn, line) in _extShown)
        {
            GUILayout.Space(ColGap);
            GUILayout.BeginVertical(_card, GUILayout.Width(ContentW));
            CardTitle(e.Name, inner);
            Row(ExtItem(e), false, inner);
            if (!string.IsNullOrEmpty(e.Description)) Note(Tx.Get("menu.ext." + e.Id + ".description", e.Description), inner);
            if (rowsOn)
            {
                List<MenuItem> rows = e.Settings.Rows.Where(r => r.Tab == SettingsCatalog.Mods && Shown(r)).ToList();
                var elsewhere = e.Settings.Rows.Where(r => r.Tab != SettingsCatalog.Mods).Select(r => SettingsCatalog.TabText(r.Tab)).Distinct().ToList();
                if (elsewhere.Count > 0) Wrap(S.MenuExtensionTabs.F(string.Join(", ", elsewhere)), inner, _dim);
                bool col = ColourColumn(rows);
                string sub = null;
                foreach (MenuItem it in rows)
                {
                    if (it.Sub != sub)
                    {
                        sub = it.Sub;
                        if (sub != null) Heading(Tx.Get("menu.ext." + e.Id + ".sub." + SettingsCatalog.Slug(sub), sub), inner);
                    }
                    Item(it, col, inner);
                }
            }
            Wrap(line, inner, _dim);
            GUILayout.EndVertical();
        }
    }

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
                    if (it.Tab != tab || !Shown(it)) continue;
                    string title = (it.Group ?? e.Name) + (it.Group != null ? "  (" + e.Name + ")" : "");
                    if (cur == null || cur.Title != title) { cur = new Card { Title = title }; cards.Add(cur); }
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

    /// <summary>A registered extension's switch, as a row (kept, so its text key and hover stay put).</summary>
    private static MenuItem ExtItem(Extensions.Entry e)
    {
        bool failed = e.Off || e.Refused != null;
        string id = e.Id, k = (failed ? "1|" : "0|") + id;
        if (!_extItems.TryGetValue(k, out MenuItem it))
        {
            it = new MenuItem
            {
                Tab = SettingsCatalog.Mods, Group = "Extensions", Label = failed ? S.MenuExtensionFailed.F(e.Name) : S.MenuUse.F(e.Name),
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

    // ---- debug status ----

    private static readonly string[] _dbgLines = new string[5];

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
        if (GUI.Button(new Rect(r.x, r.y + 2f, w1, 20f), S.DbgShowProblems.T, _sbtn)) Defer(ShowProblems);
        if (GUI.Button(new Rect(r.x + w1 + 8f, r.y + 2f, w2, 20f), S.DbgResetWorst.T, _sbtn)) Defer(Extensions.ResetWorst);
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

    // ---- values, reset, saving ----------------------------------------------------------------------------------------------------

    /// <summary>A control's new value, applied at the end of the event.</summary>
    private static void SetValue(ConfigEntryBase e, object v) => Defer(() => ApplyValue(e, v));

    private static void ApplyValue(ConfigEntryBase e, object v)
    {
        e.BoxedValue = v;
        _dirty = true;
        if (e is ConfigEntry<string> s && IsColourEntry(s)) Style.Apply();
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

    /// <summary>Back to the defaults: a tab's settings with the colours on their rows, everything, or the colours alone.</summary>
    private static void Reset(IEnumerable<MenuItem> items, bool closeGears = false, bool coloursOnly = false)
    {
        var done = new HashSet<ConfigEntryBase>();
        foreach (MenuItem it in items)
            foreach (ConfigEntryBase e in it.Entries)
                if (!(coloursOnly && e != it.ColourEntry) && done.Add(e) && !IsDefault(e)) ResetEntry(e);
        if (closeGears && !coloursOnly) _openGears.Clear();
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

    // ---- presets (files of the older menu; only the preset key, off by default, still loads them) ----

    private static string PresetDir => Path.Combine(Plugin.ModDirectory, "presets");

    // ---- colour presets (to-do 79; back in the menu 2026-12-23 under Appearance, user: "it should work again"): presets/colours/*.ini hold only "Colours|section|key = hex" lines ----

    private static string ColourPresetDir => Path.Combine(PresetDir, "colours");
    private static string[] _colourPresets = new string[0];
    private static string _colourPresetName = "";
    private static float _coloursRead = -100f;

    private static string ColourKey(MenuItem it) => "Colours|" + it.Entry.Definition.Section + "|" + it.Entry.Definition.Key;

    private static IEnumerable<MenuItem> ColourItems => SettingsCatalog.All.Where(it => it.Colour && it.Entry != null);

    private static void SaveColourPreset(string name)
    {
        try
        {
            Directory.CreateDirectory(ColourPresetDir);
            var lines = new List<string> { "# Sensor View colour preset - every colour of the options menu. Load it under Appearance, Colour presets." };
            foreach (MenuItem it in ColourItems) lines.Add(ColourKey(it) + " = " + it.Entry.GetSerializedValue());
            File.WriteAllLines(Path.Combine(ColourPresetDir, name + ".ini"), lines);
            Status(S.MenuPresetSaved.F(name));
            _colourPresetName = "";
            GUIUtility.keyboardControl = 0;
            _coloursRead = -100f;
        }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
    }

    private static void DeleteColourPreset(string name)
    {
        try { File.Delete(Path.Combine(ColourPresetDir, name + ".ini")); Status(S.MenuPresetDeleted.F(name)); }
        catch (Exception e) { Status(S.MenuCouldNot.F(e.Message)); }
        _coloursRead = -100f;
    }

    /// <summary>A saved colour preset: only colour lines are applied (any other line in the file is ignored).</summary>
    private static void LoadColourPreset(string name)
    {
        try
        {
            var byKey = new Dictionary<string, ConfigEntryBase>(StringComparer.OrdinalIgnoreCase);
            foreach (MenuItem it in ColourItems) byKey[ColourKey(it)] = it.Entry;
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

    /// <summary>Palettes addons offer (API 7, SensorViewApi.OfferColourPreset), copied at the Layout event with the preset list.</summary>
    private static readonly List<(string module, string name, IDictionary<string, string> colours)> _colourOffers =
        new List<(string, string, IDictionary<string, string>)>();

    private static void ColourPresetsContent(float inner)
    {
        float w1 = ConfirmW(S.MenuLoad.T), w2 = ConfirmW(S.MenuDelete.T);
        RefreshColourPresets();
        Rect d = GUILayoutUtility.GetRect(inner, 24f, GUILayout.Width(inner), GUILayout.Height(24f));
        GUILayout.Space(2f);
        GUI.Label(new Rect(d.x, d.y, inner - w1 - w2 - 16f, 24f), S.MenuColoursDefault.T + "  " + S.MenuBuiltIn.T, _rowLabel);
        if (ConfirmAt(new Rect(d.xMax - w2 - 6f - w1, d.y + 2f, w1, 20f), S.MenuLoad.T, "cload-standard", _sbtn)) Defer(() => LoadPalette(S.MenuColoursDefault.T, null));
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

    /// <summary>The saved ones and the addons', read again every 2 s - only in a Layout event, so the rows stay the same through the event.</summary>
    private static void RefreshColourPresets()
    {
        if (Event.current.type != EventType.Layout || Time.unscaledTime - _coloursRead <= 2f) return;
        _coloursRead = Time.unscaledTime;
        _colourOffers.Clear();
        _colourOffers.AddRange(Extensions.ColourOffers);
        try
        {
            _colourPresets = Directory.Exists(ColourPresetDir)
                ? Directory.GetFiles(ColourPresetDir, "*.ini").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0];
        }
        catch (Exception e) { Plugin.LogOnce("colour-presets-list", e); _colourPresets = new string[0]; }
    }

    private static string CleanName(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in (s ?? "").Trim())
            if (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-' || ch == '_') sb.Append(ch);
        return sb.ToString().Trim();
    }

    private static void LoadPreset(string name)
    {
        try
        {
            var byKey = new Dictionary<string, ConfigEntryBase>(StringComparer.OrdinalIgnoreCase);
            foreach (MenuItem it in SettingsCatalog.All) if (it.Entry != null) byKey[(it.Colour ? "Colours|" : "General|") + it.Entry.Definition.Section + "|" + it.Entry.Definition.Key] = it.Entry;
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

    /// <summary>An enum value's button text: the balance modes by their menu names, anything else split into words.</summary>
    private static string EnumText(object v)
    {
        string s = v.ToString();
        return Tx.Get("menu.value." + SettingsCatalog.Slug(v.GetType().Name) + "." + SettingsCatalog.Slug(s), M.Names.TryGetValue(v, out string named) ? named : s == "CPU" ? s : Words(s));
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
        // what is behind a gear: a darker box, an accent bar at its left (drawn by Details)
        _detail = new GUIStyle { padding = new RectOffset(10, 10, 6, 4), margin = new RectOffset(0, 0, 0, 0) };
        _detail.normal.background = _headerTex;
        _barTex = Tex(new Color(Orange.r * 0.6f, Orange.g * 0.6f, Orange.b * 0.6f, 1f));
        _dimCentre = Plain(12, Dim);
        _dimCentre.alignment = TextAnchor.MiddleCenter;
        _bandTitle = Plain(14, Highlight);
        _bandTitle.alignment = TextAnchor.MiddleLeft;
        _bandBtn = Flat(null, Hover, Highlight, Highlight, 14, new RectOffset(0, 0, 0, 0));

        // buttons: flat grey, red with light text under the mouse or pressed; _sbtnOn = the "on" / armed state (red)
        _button = Btn(ButtonGrey, Red, Text, Highlight, 12, new RectOffset(8, 8, 7, 7));
        _sbtn = Btn(ButtonGrey, Red, Text, Highlight, 12, new RectOffset(7, 7, 3, 3));
        _sbtnOn = Btn(Red, Red, Highlight, Highlight, 12, new RectOffset(7, 7, 3, 3));
        _gearBtn = new GUIStyle();
        _gearBtn.normal.background = GearIcon(Contrast, Text);
        _gearBtn.hover.background = _gearBtn.active.background = GearIcon(ButtonGrey, Highlight);
        _gearOn = new GUIStyle();
        _gearOn.normal.background = _gearOn.hover.background = _gearOn.active.background = GearIcon(ButtonGrey, Orange);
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
    /// <summary>A small gear: a wheel with eight teeth and a hole.</summary>
    private static Texture2D GearIcon(Color bg, Color fg)
    {
        const int n = 40;
        return Paint(n, p =>
        {
            Vector2 v = p - new Vector2(n * 0.5f, n * 0.5f);
            float d = v.magnitude, a = Mathf.Atan2(v.y, v.x) * 8f;
            float outer = 12.5f + 2f * Mathf.Clamp(Mathf.Cos(a) * 2.5f, -1f, 1f);   // a solid wheel, teeth at its edge, a hole in the middle
            return Over(bg, fg, Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - 5f + 0.5f));
        });
    }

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
