using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Unattended QA, inert unless qa-request.txt is in the mod folder. Then it loads the mission named there from the main menu, closes
/// the briefing (its own Play command), switches the sensor view on and runs timed actions - follow a unit or the newest weapon, set
/// the camera, change settings, time compression, screenshots - logging what the view drew, its own draw time and every error to
/// qa/&lt;label&gt;/qa.log. The request is renamed .done / .failed so it runs once; with quit = true the game closes itself at the end.
///
/// Request:
///   label = r1-missiles
///   mission = missions/Sensor View tests/01 Missile defence.ini
///   compression = 2              (held: put back once a second if the game changes it; leave the line out in an attended test and the
///                                 compression is never touched after the clock is started)
///   quit = true
///   end = 300                    (seconds after the mission starts)
///   at 5 = view on ; follow unit ticonderoga ; camera 40 150 30 ; shot overview
///   at 60 = follow weapon missile enemy ; camera 6 160 15 ; shot missile
///   at 90 = expect contacts >= 1 ; expect label ticonderoga contains speed ; expect contact missile == 0
/// Actions: view on|off, set &lt;Plugin field&gt; &lt;value&gt;, follow unit &lt;ini or class substring&gt;, follow weapon
/// &lt;missile|torpedo|bomb|rocket|asroc|rbu|any|name&gt; [own|enemy], camera &lt;distance&gt; &lt;yaw from heading&gt; &lt;pitch down&gt;,
/// compression &lt;n&gt;, shot &lt;name&gt;, state, note &lt;text&gt;, attack ..., dump &lt;name&gt; (writes a DebugState file at the next frame),
/// expect &lt;metric&gt; &lt;op&gt; &lt;value&gt; / expect label &lt;name part&gt; contains &lt;text&gt; / expect contact &lt;name part&gt; &lt;op&gt; &lt;number&gt;
/// (ops == != &gt; &lt; &gt;= &lt;= and contains for text; a check is evaluated against the next drawn frame and logged PASS / FAIL, then
/// summarised in qa/&lt;label&gt;/result.json at the end of the run).
/// cammode follow|flyby|free|behind (2026-12-07): the game's F1-F4 camera modes (flyby = the unit flies past a waiting camera).
/// hud off|on (2026-12-07): the game's HUD hidden for clean pictures, back on at the end of the run.
/// Triggers (2026-12-07): wait &lt;check as in expect&gt; [for &lt;seconds&gt;] holds the rest of its step and later steps until the drawn picture
/// meets it, e.g. "at 5 = view on ; follow unit perry ; wait drawn.tow >= 1 for 240 ; camera 300 180 20 ; shot towed". Metrics
/// drawn.&lt;kind&gt; count drawn looks per frame (DebugState.Drawn). Also: wait contact kilo >= 1, wait label perry contains Sonar.
/// Chaining (2026-12-07): with quit = false the game stays open after the run; a new qa-request.txt dropped in then leaves the mission
/// (exit to the main menu through the debrief) and runs the new request in the same game.
/// The same actions run without a request through RunCommand (Runner.Update polls debug-command.txt once a real second and logs to
/// debug/commands.log); QA.Log writes there too when no run is going.
/// </summary>
internal sealed class QA : MonoBehaviour
{
    private enum Stage { WaitMenu, WaitMission, Run, Finished, Leave }

    private sealed class Request
    {
        internal string Label = "qa", Mission;
        internal float Compression = float.NaN, End = 300f;   // NaN: no compression line = the test is attended, the player's own setting is left alone
        internal bool Quit = true;
        internal readonly List<(float at, string[] actions)> Steps = new List<(float, string[])>();
    }

    internal static bool Active;
    private static Request _req;
    private static string _dir, _requestPath;
    private static int _shots, _errors;
    private Stage _stage = Stage.WaitMenu;
    private float _stageStart, _menuSeen = -1f, _readyAt = -1f, _lastHold;
    private int _nextStep;
    private float _lastPoll, _lastLeave;
    private bool _leaveAsked;
    private static ObjectBase _followed;

    // ---- start ------------------------------------------------------------------------------------------------

    internal static void Init()
    {
        _requestPath = Path.Combine(Plugin.ModDirectory, "qa-request.txt");
        if (!File.Exists(_requestPath)) return;
        try
        {
            _req = Parse(File.ReadAllLines(_requestPath));
            _dir = Path.Combine(Plugin.ModDirectory, "qa", _req.Label);
            Directory.CreateDirectory(_dir);
            DebugState.BeginRun();
            Active = true;
            Application.runInBackground = true;
            var go = new GameObject("SensorView.QA") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<QA>();
            Log($"===== {Stamp()} QA {_req.Label}: mission {_req.Mission}, compression {_req.Compression}, end {_req.End} s, {_req.Steps.Count} steps");
            Status("waiting for the main menu");
        }
        catch (Exception e)
        {
            Plugin.Log.LogError("QA request could not be read: " + e);
            Retire(".failed");
        }
    }

    private static Request Parse(string[] lines)
    {
        var r = new Request();
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line.Substring(0, hash).Trim();
            if (line.Length == 0) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
            if (key.StartsWith("at ", StringComparison.OrdinalIgnoreCase))
            {
                float at = float.Parse(key.Substring(3).Trim(), CultureInfo.InvariantCulture);
                r.Steps.Add((at, value.Split(';').Select(a => a.Trim()).Where(a => a.Length > 0).ToArray()));
                continue;
            }
            switch (key.ToLowerInvariant())
            {
                case "label": r.Label = value; break;
                case "mission": r.Mission = value; break;
                case "compression": r.Compression = float.Parse(value, CultureInfo.InvariantCulture); break;
                case "end": r.End = float.Parse(value, CultureInfo.InvariantCulture); break;
                case "quit": r.Quit = value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
            }
        }
        r.Steps.Sort((a, b) => a.at.CompareTo(b.at));
        if (string.IsNullOrEmpty(r.Mission)) throw new Exception("no mission in the request");
        return r;
    }

    private void Awake() => _stageStart = Time.realtimeSinceStartup;

    private float Since => Time.realtimeSinceStartup - _stageStart;

    private void Go(Stage s)
    {
        _stage = s;
        _stageStart = Time.realtimeSinceStartup;
    }

    // ---- the run ----------------------------------------------------------------------------------------------

    private void Update()
    {
        try
        {
            Tick();
        }
        catch (Exception e)
        {
            Fail("exception: " + e);
        }
    }

    private void Tick()
    {
        DismissMessages();
        DebugState.CheckTimeouts();
        switch (_stage)
        {
            case Stage.Finished:
                // chaining (2026-12-07): a run with quit = false keeps the game open and waits for the next qa-request.txt
                if (_req != null && !_req.Quit && Time.realtimeSinceStartup - _lastPoll > 2f)
                {
                    _lastPoll = Time.realtimeSinceStartup;
                    if (File.Exists(_requestPath)) Chain();
                }
                return;
            case Stage.Leave:
                Leave();
                return;
            case Stage.WaitMenu:
            {
                if (!Singleton<MenuSystemViewModel>.InstanceExists() || !Singleton<FileManager>.InstanceExists())
                {
                    if (Since > 900f) Fail("main menu did not appear in 900 s");
                    return;
                }
                if (IsMenu(WindowName()) && _menuSeen < 0f) _menuSeen = Time.realtimeSinceStartup;
                bool ready = _menuSeen >= 0f ? Time.realtimeSinceStartup - _menuSeen > 5f : Since > 600f;
                if (!ready) return;
                string path = QaGetFile(_req.Mission);
                if (path == null && File.Exists(_req.Mission)) path = _req.Mission;
                if (path == null)
                {
                    Fail("mission file not found: " + _req.Mission);
                    return;
                }
                Log($"{Stamp()} loading {path}");
                Status("loading mission");
                QaSetMission(path);
                MissionManager.DoLoad();
                Go(Stage.WaitMission);
                return;
            }
            case Stage.WaitMission:
            {
                bool loaded = Singleton<GameMain>.InstanceExists() && Singleton<GameMain>.Instance._initialized
                              && Singleton<SceneCreator>.InstanceExists() && Singleton<SceneCreator>.Instance.IsLoadingDone;
                if (!loaded)
                {
                    if (Since > 900f) Fail("mission did not load in 900 s");
                    return;
                }
                // and Sensor View's own mission start has run: it sets the view to StartOn, so a QA "view on" before it was undone
                // (2026-11-05 suite run: "view == 1 (got 0)" at t=3)
                if (!Runner.MissionStarted) { if (Since > 900f) Fail("Sensor View never saw the mission start"); return; }
                // and the terrain's first load is done (2026-12-07): before it the loading screen still covers the picture, so the
                // step times start from a usable view (a smoke test's shots at 10 s and 20 s were loading screens)
                if (Singleton<TerrainManager>.InstanceExists() && !Singleton<TerrainManager>.Instance.IsInitialLoadingDone)
                { if (Since > 900f) Fail("terrain never finished loading"); return; }
                if (_readyAt < 0f) _readyAt = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - _readyAt < 3f) return;
                Log($"{Stamp()} mission loaded in {Since:F0} s, window '{WindowName()}'");
                StartPlaying();
                Status("running");
                Go(Stage.Run);
                return;
            }
            case Stage.Run:
            {
                if (Since < 90f) CloseGameMessages();
                Hold();
                TakeDueShots();
                // a "follow weapon" with nothing to follow yet waits up to WeaponWait seconds; later steps move back by the wait
                if (_pending != null)
                {
                    bool found = Follow(_pending[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), quiet: true);
                    if (!found && Since < _pendingStart + WeaponWait) return;
                    _shift += Since - _pendingStart;
                    Log($"{Stamp()} t={Since,5:F0}s waited {Since - _pendingStart:F0} s for '{_pending[0]}'{(found ? "" : ": nothing came" + WeaponsInFlight())}");
                    var rest = _pending;
                    _pending = null;
                    RunActions(rest, 1);
                    return;
                }
                // checks still waiting for a drawn frame hold the next step (the first frame after "view on" can take ~15 s; the steps run
                // on real time, so "view off" used to come before the view-on checks were looked at - 2026-11-05); later steps move back
                if (DebugState.PendingChecks > 0) { if (_checkWaitFrom < 0f) _checkWaitFrom = Since; return; }
                if (_checkWaitFrom >= 0f) { _shift += Since - _checkWaitFrom; _checkWaitFrom = -1f; }
                if (_afterWait != null)
                {
                    var rest = _afterWait;
                    _afterWait = null;
                    Log($"{Stamp()} t={Since,5:F0}s after wait");
                    RunActions(rest, 0);
                    return;
                }
                while (_pending == null && _nextStep < _req.Steps.Count && _req.Steps[_nextStep].at + _shift <= Since)
                {
                    var step = _req.Steps[_nextStep++];
                    Log($"{Stamp()} t={Since,5:F0}s step at {step.at:F0}");
                    RunActions(step.actions, 0);
                }
                if (_pending == null && _shotQueue.Count == 0 && Since >= _req.End + _shift)
                {
                    Act("state");
                    Finish();
                }
                return;
            }
        }
    }

    /// <summary>Close the briefing the way its Play button does, then set the compression.</summary>
    private float _lastDismiss;

    /// <summary>
    /// The loading screen's message boxes (2026-10-31): the game shows load errors in one and keeps the loading screen up until every
    /// window there is closed (LoadScreen: while WindowHost.Windows.Count > 0) - the mission runs underneath, screenshots show the
    /// loading screen. Once a second each box is closed and its text logged: with Cancel when it has one (the incompatible-mod warning:
    /// Cancel = Ignore; its OK would DISABLE the mods), else OK.
    /// </summary>
    private void DismissMessages()
    {
        if (Time.realtimeSinceStartup - _lastDismiss < 1f) return;
        _lastDismiss = Time.realtimeSinceStartup;
        try
        {
            if (!Singleton<LoadScreen>.InstanceExists()) return;
            WindowHost host = Singleton<LoadScreen>.Instance.WindowHost;
            if (host == null || host.Windows.Count == 0) return;
            foreach (object w in host.Windows.ToList())
            {
                if (w == null || w.GetType().Name != "MessageBoxViewModel") continue;
                Traverse t = Traverse.Create(w);
                string msg = t.Property("Message").GetValue<string>();
                object cancel = t.Property("CancelCommand").GetValue(), ack = t.Property("AcknowledgeCommand").GetValue();
                object cmd = cancel ?? ack;
                Log($"{Stamp()} game message box closed with {(cancel != null ? "Cancel / Ignore" : "OK")}: {msg?.Replace("\n", " | ")}");
                cmd?.GetType().GetMethod("Execute", new[] { typeof(object) })?.Invoke(cmd, new object[] { null });
            }
        }
        catch (Exception e) { Log("game message box: could not close - " + e.Message); }
    }

    private float _lastGameMsg;
    private static readonly HashSet<string> _seenGameWindows = new HashSet<string>();

    /// <summary>
    /// The first 90 s of a run (2026-12-07): message boxes in the game's own window host (WindowHostManager.CurrentHost; a chained
    /// load showed the mission description in a box over the middle of every shot) are closed like the load-screen ones; every other
    /// window type there is logged once, so a new kind of popup can be found in qa.log.
    /// </summary>
    private void CloseGameMessages()
    {
        if (Time.realtimeSinceStartup - _lastGameMsg < 1f) return;
        _lastGameMsg = Time.realtimeSinceStartup;
        try
        {
            if (!Singleton<SeapowerUI.WindowHostManager>.InstanceExists()) return;
            WindowHost host = Singleton<SeapowerUI.WindowHostManager>.Instance.CurrentHost;
            if (host == null || host.Windows.Count == 0) return;
            foreach (object w in host.Windows.ToList())
            {
                if (w == null) continue;
                string type = w.GetType().Name;
                if (type == "Modal")
                {
                    // the mission description box after a chained load: its Close button is the ActionCommand
                    var close = Traverse.Create(w).Property("ActionCommand").GetValue() as System.Windows.Input.ICommand;
                    if (close != null) close.Execute(null); else host.Windows.Remove(w);
                    Log($"{Stamp()} game popup (Modal) closed{(close != null ? " with its button" : " (removed)")}");
                    continue;
                }
                if (type != "MessageBoxViewModel")
                {
                    if (_seenGameWindows.Add(type)) Log($"      game window open: {type}");
                    continue;
                }
                Traverse t = Traverse.Create(w);
                string msg = t.Property("Message").GetValue<string>();
                object cancel = t.Property("CancelCommand").GetValue(), ack = t.Property("AcknowledgeCommand").GetValue();
                object cmd = ack ?? cancel;
                Log($"{Stamp()} game message box closed: {msg?.Replace("\n", " | ")}");
                cmd?.GetType().GetMethod("Execute", new[] { typeof(object) })?.Invoke(cmd, new object[] { null });
            }
        }
        catch (Exception e) { Log("game window: could not close - " + e.Message); }
    }

    private void StartPlaying()
    {
        try
        {
            object window = Singleton<MenuSystemViewModel>.Instance.CurrentWindow;
            if (window != null && window.GetType().Name == "MissionBriefView")
            {
                object vm = window.GetType().GetProperty("DataContext")?.GetValue(window);
                var cmd = vm?.GetType().GetProperty("PlayCommand")?.GetValue(vm) as System.Windows.Input.ICommand;
                if (cmd != null)
                {
                    cmd.Execute(null);
                    Log("      briefing closed with its Play command");
                }
            }
        }
        catch (Exception e)
        {
            Log("      could not close the briefing: " + e.Message);
        }
        if (float.IsNaN(_req.Compression)) { if (GameTime.TimeCompression < 0.5f) SetCompression(1f); }   // just start the clock
        else SetCompression(_req.Compression);
    }

    private static void SetCompression(float tc)
    {
        var input = Singleton<InputHandler>.Instance;
        input.IsInMessagePauseMode = false;
        input.IsInPauseMode.Value = false;
        GameTime.SetTimeCompression(tc);
    }

    /// <summary>Once a second: put the compression back if the game changed it (launch limits, message pauses).</summary>
    private void Hold()
    {
        if (Time.realtimeSinceStartup - _lastHold < 1f) return;
        _lastHold = Time.realtimeSinceStartup;
        if (float.IsNaN(_req.Compression) || Mathf.Abs(GameTime.TimeCompression - _req.Compression) < 0.01f) return;
        SetCompression(_req.Compression);
    }

    /// <summary>A new request after a finished quit = false run: reset the run state, leave the mission, then load the next one.</summary>
    private void Chain()
    {
        Request r;
        try { r = Parse(File.ReadAllLines(_requestPath)); }
        catch (Exception e)
        {
            Plugin.Log.LogError("QA request could not be read: " + e);
            Retire(".failed");
            return;
        }
        _req = r;
        _dir = Path.Combine(Plugin.ModDirectory, "qa", r.Label);
        Directory.CreateDirectory(_dir);
        _shots = _errors = 0;
        _nextStep = 0;
        _menuSeen = _readyAt = -1f;
        _pending = null;
        _afterWait = null;
        _shift = 0f;
        _checkWaitFrom = -1f;
        _shotQueue.Clear();
        _followed = null;
        _leaveAsked = false;
        _lastLeave = 0f;
        DebugState.BeginRun();
        Active = true;
        Log($"===== {Stamp()} QA {r.Label} (chained, same game): mission {r.Mission}, compression {r.Compression}, end {r.End} s, {r.Steps.Count} steps");
        Status("leaving the mission");
        Go(Stage.Leave);
    }

    /// <summary>
    /// Back to the main menu the way a player does it: MissionManager.ExitToMainMenu (opens the debrief), then the debrief's ConfirmExit
    /// (ButtonExit_Click: unloads the mission, main menu). Tried every 3 s until the main menu shows; then the normal WaitMenu stage loads.
    /// </summary>
    private void Leave()
    {
        string window = WindowName();
        if (IsMenu(window))
        {
            Log($"{Stamp()} back at the menu ({window}) after {Since:F0} s");
            Status("waiting for the main menu");
            _menuSeen = -1f;
            Go(Stage.WaitMenu);
            return;
        }
        if (Since > 300f) { Fail("could not get back to the main menu in 300 s (window '" + window + "')"); return; }
        if (Time.realtimeSinceStartup - _lastLeave < 3f) return;
        _lastLeave = Time.realtimeSinceStartup;
        object current = Singleton<MenuSystemViewModel>.Instance.CurrentWindow;
        if (current != null && current.GetType().Name == "MissionDebriefView")
        {
            object vm = current.GetType().GetProperty("DataContext")?.GetValue(current);
            var exit = vm?.GetType().GetProperty("ConfirmExit")?.GetValue(vm) as System.Windows.Input.ICommand;
            if (exit != null) { exit.Execute(null); Log("      debrief closed with its exit command"); }
            else Log("      debrief has no exit command");
            return;
        }
        if (!_leaveAsked && Singleton<MissionManager>.InstanceExists())
        {
            _leaveAsked = true;
            Singleton<MissionManager>.Instance.ExitToMainMenu();
            Log($"      leaving the mission (window '{window}')");
        }
    }

    /// <summary>A menu a mission can be loaded from: the main menu, or the mission list a mission's exit returns to.</summary>
    private static bool IsMenu(string window) => window == "MainMenuView" || window == "ScenarioMenuView";

    private static bool _hudHidden;

    private static void RestoreHud()
    {
        if (!_hudHidden) return;
        _hudHidden = false;
        try { SeapowerUI.ViewModels.MainGameViewModel.SetHudVisible(visible: true); } catch { }
    }

    private void Finish()
    {
        RestoreHud();
        RestoreSettings();
        DebugState.EndRun(_dir, _req.Label, _shots, out int passed, out int failed);
        Log($"{Stamp()} DONE: {_shots} screenshots, {_errors} errors, {passed} checks passed, {failed} failed");
        Status($"DONE: {passed} passed, {failed} failed");
        Retire(".done");
        Go(Stage.Finished);
        Active = false;
        if (_req.Quit) Invoke(nameof(QuitGame), 3f);
    }

    private void QuitGame() => Application.Quit();

    // The two game members the mission load uses changed with the LCC / globe map (beta 261026): FileManager.GetFile's second
    // parameter (string -> LayerKind) and Globals.currentMissionFilePath (field -> property with a private setter, set through
    // Globals.OpenMission, which also mounts the mission). Both by name, so one dll runs on either game.
    private static string QaGetFile(string mission)
    {
        object fm = Singleton<FileManager>.Instance;
        foreach (System.Reflection.MethodInfo m in typeof(FileManager).GetMethods())
        {
            if (m.Name != "GetFile") continue;
            System.Reflection.ParameterInfo[] ps = m.GetParameters();
            if (ps.Length == 0 || ps[0].ParameterType != typeof(string)) continue;
            object[] args = new object[ps.Length];
            args[0] = mission;
            for (int i = 1; i < ps.Length; i++) args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
            return m.Invoke(fm, args) as string;
        }
        return null;
    }

    private static void QaSetMission(string path)
    {
        const System.Reflection.BindingFlags st = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        System.Reflection.MethodInfo open = typeof(Globals).GetMethod("OpenMission", st, null, new[] { typeof(string) }, null);
        if (open != null) { open.Invoke(null, new object[] { path }); return; }
        System.Reflection.FieldInfo f = typeof(Globals).GetField("currentMissionFilePath", st);
        if (f != null) { f.SetValue(null, path); return; }
        typeof(Globals).GetProperty("currentMissionFilePath", st)?.SetValue(null, path);
    }

    private void Fail(string why)
    {
        if (_stage == Stage.Finished) return;
        RestoreHud();
        RestoreSettings();
        DebugState.EndRun(_dir, _req?.Label ?? "qa", _shots, out int passed, out int failed);
        Log($"{Stamp()} FAILED: {why} ({passed} checks passed, {failed} failed)");
        Status($"FAILED: {why}; {passed} passed, {failed} failed");
        Retire(".failed");
        Go(Stage.Finished);
        Active = false;
        if (_req.Quit) Invoke(nameof(QuitGame), 3f);
    }

    // ---- actions ----------------------------------------------------------------------------------------------

    private const float WeaponWait = 40f;
    private List<string> _pending, _afterWait;
    private float _pendingStart, _shift, _checkWaitFrom = -1f;

    private void RunActions(IList<string> actions, int from)
    {
        for (int i = from; i < actions.Count; i++)
        {
            string[] w = actions[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length >= 2 && w[0].Equals("wait", StringComparison.OrdinalIgnoreCase))
            {
                // a trigger: the rest of this step runs once the drawn picture meets the check (or its time ran out)
                DebugState.Wait(actions[i].Trim().Substring(4));
                _afterWait = actions.Skip(i + 1).ToList();
                return;
            }
            bool weapon = w.Length >= 3 && w[0].Equals("follow", StringComparison.OrdinalIgnoreCase)
                                        && w[1].Equals("weapon", StringComparison.OrdinalIgnoreCase);
            if (weapon && !Follow(w, quiet: true))
            {
                _pending = actions.Skip(i).ToList();
                _pendingStart = Since;
                return;
            }
            if (!weapon) Act(actions[i]);
        }
    }

    private static void Act(string action)
    {
        string[] w = action.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (w.Length == 0) return;
        try
        {
            switch (w[0].ToLowerInvariant())
            {
                case "view":
                    Runner.On = w.Length > 1 && w[1].Equals("on", StringComparison.OrdinalIgnoreCase);
                    Log($"      view {(Runner.On ? "ON" : "OFF")}");
                    break;
                case "set":
                    SetConfig(w[1], string.Join(" ", w.Skip(2)));
                    break;
                case "follow":
                    Follow(w);
                    break;
                case "camera":
                    Camera(float.Parse(w[1], CultureInfo.InvariantCulture), float.Parse(w[2], CultureInfo.InvariantCulture),
                        float.Parse(w[3], CultureInfo.InvariantCulture));
                    break;
                case "cammode":
                {
                    // the game's camera modes (the F1-F4 keys, 2026-12-07): follow, flyby (the camera waits ahead and the unit flies
                    // past; again = a new pass), free, behind; QA's "camera" action only works in follow mode
                    string m = w.Length > 1 ? w[1].ToLowerInvariant() : "follow";
                    CameraManager.Mode mode = m == "flyby" ? CameraManager.Mode.Flyby : m == "free" ? CameraManager.Mode.Free
                                            : m == "behind" ? CameraManager.Mode.FollowBehind : CameraManager.Mode.Follow;
                    Singleton<CameraManager>.Instance.setCurrentMode(mode, followObjectAlreadySelected: true);
                    Log($"      camera mode {Singleton<CameraManager>.Instance.CurrentMode}");
                    break;
                }
                case "hud":
                    // the game's HUD (panels, bars, map) on / off for clean pictures (2026-12-07); back on at the end of the run
                    bool hud = !(w.Length > 1 && w[1].Equals("off", StringComparison.OrdinalIgnoreCase));
                    SeapowerUI.ViewModels.MainGameViewModel.SetHudVisible(visible: hud);
                    _hudHidden = !hud;
                    Log($"      game HUD {(hud ? "on" : "off")}");
                    break;
                case "compression":
                    float tc = float.Parse(w[1], CultureInfo.InvariantCulture);
                    if (_req != null) _req.Compression = tc;
                    SetCompression(tc);
                    Log($"      compression {tc}");
                    break;
                case "menu":
                {
                    // the options menu: "menu off", or "menu <tab> [| block [| gear [| page]]]" ("*" = every gear of the tab)
                    string rest = action.Substring(4).Trim();
                    if (rest.Equals("off", StringComparison.OrdinalIgnoreCase)) { OptionsMenu.Close(); Log("      menu closed"); break; }
                    string[] m = rest.Split('|').Select(x => x.Trim()).ToArray();
                    Log("      menu: " + OptionsMenu.ShowFor(m[0], m.Length > 1 ? m[1] : null, m.Length > 2 ? m[2] : null, m.Length > 3 ? m[3] : null));
                    break;
                }
                case "tow":
                    // every ship of yours streams its towed gear; what each has at the cable's end (to-do 147)
                    foreach (ObjectBase o in UnityEngine.Object.FindObjectsOfType<ObjectBase>())
                    {
                        if (o == null || o._taskforce != Globals._playerTaskforce || o._obp?._towedSystems == null) continue;
                        foreach (TowedSystem ts in o._obp._towedSystems)
                        {
                            if (ts == null) continue;
                            if (ts._isDecoySystem) { ts._towedDecoy._wasSetOn = true; ts._towedDecoy.IsOn.Value = true; }
                            string body = "none";
                            if (ts._attachedObject != null)
                            {
                                body = ts._attachedObject.name;
                                foreach (MeshRenderer r in ts._attachedObject.GetComponentsInChildren<MeshRenderer>(true))
                                    body += $" [{r.name} {(r.enabled && r.gameObject.activeInHierarchy ? "on" : "off")} {r.bounds.size.magnitude * Runner.MetersPerUnit:F1} m]";
                            }
                            Plugin.Log.LogInfo($"Tow: {o.ClassNameShort} '{ts._systemName}' {(ts._isDecoySystem ? "decoy" : "sensor")} {ts.TowedSystemState}: {body}");
                        }
                        o.DeployTowedSonars(false, true);
                    }
                    break;
                case "shot":
                    Shot(w.Length > 1 ? w[1] : "shot");
                    break;
                case "state":
                    Log("      " + State());
                    break;
                case "note":
                    Log("      note: " + action.Substring(4).Trim());
                    break;
                case "dump":
                    DebugState.RequestDump(w.Length > 1 ? string.Join("-", w.Skip(1)) : "dump");
                    Log("      dump requested");
                    break;
                case "expect":
                    DebugState.Expect(action.Substring(6).Trim());
                    break;
                case "attack":
                    Attack(action.Substring(6).Trim());
                    break;
                case "wreck":
                    // "wreck <type>": the first ship of that type burns and sinks now (2026-12-23: missiles kept being shot down in the tests)
                    Wreck(w.Length > 1 ? w[1] : "");
                    break;
                default:
                    Log("      unknown action: " + action);
                    break;
            }
        }
        catch (Exception e)
        {
            Log($"      action '{action}' failed: {e.Message}");
        }
    }

    /// <summary>
    /// Run one action outside a QA request (debug-command.txt): the same set Act runs, including dump &lt;name&gt; and expect .... Returns a
    /// result line - the view's state after the action - for debug/commands.log and LogOutput.log.
    /// </summary>
    internal static string RunCommand(string action)
    {
        if (string.IsNullOrEmpty(action)) return "empty command";
        try
        {
            Act(action.Trim());
            return State();
        }
        catch (Exception e)
        {
            return "failed: " + e.Message;
        }
    }

    /// <summary>Settings a run changed, with their values from before, put back when the run ends.</summary>
    private static readonly Dictionary<ConfigEntryBase, object> _original = new Dictionary<ConfigEntryBase, object>();

    private static void RestoreSettings()
    {
        foreach (var kv in _original)
        {
            try { kv.Key.BoxedValue = kv.Value; } catch { }
        }
        if (_original.Count > 0) Log($"      {_original.Count} changed settings put back");
        _original.Clear();
    }

    private static void SetConfig(string field, string value)
    {
        // a Plugin setting, a menu setting (M: "M.Links"), or any other as Section.Key ("Seekers.ActiveTracking")
        var entry = (field.StartsWith("M.") ? typeof(M).GetField(field.Substring(2), AccessTools.all) : typeof(Plugin).GetField(field, AccessTools.all))?.GetValue(null) as ConfigEntryBase;
        if (entry == null && field.IndexOf('.') > 0 && Plugin.Cfg != null)
            foreach (var kv in Plugin.Cfg)
                if ((kv.Key.Section + "." + kv.Key.Key).Equals(field, StringComparison.OrdinalIgnoreCase)) entry = kv.Value;
        if (entry == null)
        {
            Log($"      set: no config entry '{field}'");
            return;
        }
        if (!_original.ContainsKey(entry)) _original[entry] = entry.BoxedValue;
        entry.BoxedValue = TomlTypeConverter.ConvertToValue(value, entry.SettingType);
        Log($"      set {field} = {entry.BoxedValue}");
    }

    private static bool Follow(string[] w, bool quiet = false)
    {
        ObjectBase pick = null;
        if (w.Length >= 3 && w[1].Equals("unit", StringComparison.OrdinalIgnoreCase))
        {
            string what = w[2];
            foreach (ObjectBase u in Singleton<ObjectsManager>.Instance._listOfAllUnits)
            {
                if (u == null || u.IsDestroyed) continue;
                string ini = u._obp?._objectIniName ?? "", cls = u.ClassNameShort ?? "";
                if (ini.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0 || cls.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pick = u;
                    break;
                }
            }
        }
        else if (w.Length >= 3 && w[1].Equals("weapon", StringComparison.OrdinalIgnoreCase))
        {
            string kind = w[2].ToLowerInvariant();
            string side = w.Length > 3 ? w[3].ToLowerInvariant() : "any";
            Taskforce us = Globals._playerTaskforce;
            double newest = double.MinValue;
            foreach (WeaponBase wb in Singleton<ObjectsManager>.Instance._listOfAllWeapons)
            {
                if (wb == null || wb.IsDestroyed || wb._launchTime <= 0.0 || Explosions.NotAMunition(wb)) continue;
                if (!KindMatches(wb, kind)) continue;
                bool own = wb._taskforce == us;
                if (side == "own" && !own || side == "enemy" && own) continue;
                if (wb._launchTime > newest)
                {
                    newest = wb._launchTime;
                    pick = wb;
                }
            }
        }
        if (pick == null)
        {
            if (!quiet) Log($"      follow {string.Join(" ", w.Skip(1))}: nothing found");
            return false;
        }
        Singleton<RenderPosition>.Instance.switchToObject(pick, performSmoothMove: false);
        _followed = pick;
        string extra = pick is WeaponBase pw
            ? $" guidance {pw._ap?._guidanceType}, mid-course {pw._ap?._midCourseCorrection}, stage {pw._flightStage}, target {pw.CurrentIntendedTargetObject?.ClassNameShort}"
            : "";
        Log($"      following {pick.ClassNameShort} ({pick._type}, {pick._obp?._objectIniName ?? (pick as WeaponBase)?._ap?._ammunitionFileName}){extra}");
        return true;
    }

    private static readonly AccessTools.FieldRef<ObjectBase, Dictionary<string, List<WeaponSystem>>> AmmoToSystems =
        Reflect.Field<ObjectBase, Dictionary<string, List<WeaponSystem>>>("_ammunitionToWeaponSystemsDictionary");

    private static void Wreck(string type)
    {
        ObjectBase u = Singleton<ObjectsManager>.Instance._listOfAllUnits.Where(x => x != null && !x.IsDestroyed).Cast<ObjectBase>().FirstOrDefault(x => IsType(x, type));
        Compartments c = u != null ? u.Compartments : null;
        if (c == null) { Log($"      wreck FAILED: no ship '{type}'"); return; }
        foreach (SystemCompartment s in c._systemCompartments) if (s != null) s.FireSeverity = 100f;
        c.CheckFire();
        c.Sink(Compartments.SinkFocus.Center);
        Log($"      wreck: {u.getUIDAndName()} burns and sinks");
    }

    /// <summary>
    /// attack &lt;attacker ini&gt; , &lt;ammo name part | default&gt; , &lt;target ini&gt;[/n] , &lt;shots&gt; - every living unit of the attacker type
    /// is ordered to fire (Bench's order code). /n = the n-th living unit of that target type (1 = first). An attacker on Hold is set to
    /// Tight for the order (test missions keep units on Hold until told). Commas, as ';' separates actions ('#' starts a comment in a request).
    /// </summary>
    private static void Attack(string spec)
    {
        string[] p = spec.Split(',').Select(x => x.Trim()).ToArray();
        if (p.Length < 3) { Log("      attack: need 'attacker , ammo , target[/n] , shots'"); return; }
        int shots = p.Length > 3 ? int.Parse(p[3], CultureInfo.InvariantCulture) : 1;
        string targetType = p[2];
        int nth = 1;
        int slash = targetType.IndexOf('/');
        if (slash > 0) { nth = int.Parse(targetType.Substring(slash + 1), CultureInfo.InvariantCulture); targetType = targetType.Substring(0, slash); }
        List<ObjectBase> units = Singleton<ObjectsManager>.Instance._listOfAllUnits.Where(u => u != null && !u.IsDestroyed).Cast<ObjectBase>().ToList();
        ObjectBase target = units.Where(u => IsType(u, targetType)).Skip(nth - 1).FirstOrDefault();
        if (target == null) { Log($"      attack FAILED '{spec}': no target {targetType} /{nth}"); return; }
        foreach (ObjectBase a in units.Where(u => IsType(u, p[0])))
        {
            List<string> names = AmmoToSystems != null ? AmmoToSystems(a).Keys.ToList() : new List<string>();
            string ammo = string.Equals(p[1], "default", StringComparison.OrdinalIgnoreCase)
                ? a.GetDefaultAmmunitionForEngage(target)
                : names.FirstOrDefault(n => n.IndexOf(p[1], StringComparison.OrdinalIgnoreCase) >= 0);
            if (ammo == null) { Log($"      attack FAILED: {a.getUIDAndName()} has no '{p[1]}' (weapon ammunition: {string.Join(", ", names)})"); continue; }
            if (a._weaponStatus == ObjectBase.WeaponStatus.Hold) a._weaponStatus = ObjectBase.WeaponStatus.Tight;
            a.AddEngageTask(new EngageTask(ammo, target, a, shots));
            Log($"      attack: {a.getUIDAndName()} fires {shots} x {ammo} at {target.getUIDAndName()} " +
                $"(distance {a._geoPosition.GetDistance(target._geoPosition):F0})");
        }
    }

    /// <summary>The unit's ini name, compared without folder and extension.</summary>
    private static bool IsType(ObjectBase u, string type)
    {
        string n = u.getObjectIniName() ?? "";
        n = Path.GetFileNameWithoutExtension(n.Replace('\\', '/'));
        return string.Equals(n, type, StringComparison.OrdinalIgnoreCase);
    }

    private static bool KindMatches(WeaponBase wb, string kind)
    {
        switch (kind)
        {
            case "missile": return wb is Missile;
            case "torpedo": return wb is Torpedo;
            case "bomb": return wb is Bomb;
            case "rocket": return wb is UnguidedRocket;
            case "asroc": return wb is ASROC;
            case "rbu": return wb is RBU;
            case "any": return true;
            default:   // a name: class or ammunition file substring (shrike, skipper, kh-58)
                return (wb.ClassNameShort ?? "").IndexOf(kind, StringComparison.OrdinalIgnoreCase) >= 0
                    || (wb._ap?._ammunitionFileName ?? "").IndexOf(kind, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    private static AccessTools.FieldRef<CameraBase, float> _pitch, _yaw;

    /// <summary>Follow camera at a distance (world units), a yaw relative to the followed object's heading and a pitch (down positive).</summary>
    private static void Camera(float distance, float yawFromHeading, float pitch)
    {
        CameraBase cam = Singleton<CameraManager>.Instance.getCurrentCamera();
        if (!(cam is FollowCamera follow))
        {
            Log($"      camera: current camera is {cam?.GetType().Name ?? "none"}, not a follow camera");
            return;
        }
        if (_pitch == null)
        {
            _pitch = AccessTools.FieldRefAccess<CameraBase, float>("_pivotPitchAngle");
            _yaw = AccessTools.FieldRefAccess<CameraBase, float>("_pivotYawAngle");
        }
        float heading = _followed != null ? _followed.transform.eulerAngles.y : 0f;
        float wantYaw = heading + yawFromHeading;
        follow.rotateXY(pitch - _pitch(cam), Mathf.DeltaAngle(_yaw(cam), wantYaw));
        // QA only: allow a wider view than the game's zoom limit (to see contacts miles away)
        var maxField = AccessTools.FieldRefAccess<FollowCamera, float>("_maxDistanceFromPivot");
        if (distance > maxField(follow)) maxField(follow) = distance;
        follow.setDistanceToPivot(distance);
        Log($"      camera distance {follow.getDistanceToPivot():F1} yaw {wantYaw:F0} pitch {pitch:F0}");
    }

    /// <summary>Shots wait a second, so the camera has moved to a newly followed object and the view has drawn it.</summary>
    private static readonly List<(float due, string name)> _shotQueue = new List<(float, string)>();

    private static void Shot(string name)
    {
        _shotQueue.Add((Time.realtimeSinceStartup + 1f, name));
    }

    private static void TakeDueShots()
    {
        while (_shotQueue.Count > 0 && _shotQueue[0].due <= Time.realtimeSinceStartup)
        {
            string name = _shotQueue[0].name;
            _shotQueue.RemoveAt(0);
            _shots++;
            string file = Path.Combine(_dir, $"{_shots:00}-{name}.png");
            ScreenCapture.CaptureScreenshot(file);
            Log($"      shot {Path.GetFileName(file)} | {State()}");
        }
    }

    // ---- what the view drew -----------------------------------------------------------------------------------

    private static string State()
    {
        var sb = new StringBuilder();
        sb.Append($"view {(Runner.On ? "on" : "off")}, mode {Plugin.Visibility.Value}{(Plugin.Full ? " full mode" : "")}, TC {GameTime.TimeCompression:F0}");
        sb.Append($", window {WindowName()}, terrain loaded {(Singleton<TerrainManager>.InstanceExists() ? Singleton<TerrainManager>.Instance.IsInitialLoadingDone.ToString() : "?")}");
        ObjectBase s = Runner.Spectated;
        sb.Append($", spectated {(s == null ? "none" : $"{s.ClassNameShort} ({s._type})")}");
        sb.Append($", contacts {Runner.ContactCount} (weapons {Runner.WeaponContactCount})");
        sb.Append($", cones {Scene.ConeCount}, routes {Scene.RouteCount}, notes {Scene.Notes.Count}, fans {Runner.Fans.Count}");
        sb.Append($", wakes {Runner.Wakes.Count(kv => kv.Value.Count > 0)}, markers {Runner.Markers.Count}, blasts {Explosions.Count}");
        sb.Append($", ellipses drawn {Scene.EllipseCount}/{Scene.EllipseSeen}, map true {Runner.PlaceMapTrue} estimated {Runner.PlaceMapEstimated} lost {Runner.PlaceMapLost}");
        sb.Append($", placed precise {Runner.PlacePrecise} ellipse {Runner.PlaceEllipse} frozen {Runner.PlaceFrozen} [{string.Join("; ", Runner.PlaceLog)}]");
        sb.Append($", models {Models.Drawn.Count}, text items {TextGL.LastItems}, font {TextGL.FontName}");
        sb.Append($", draw {Runner.DrawMsAverage:F2} ms, frame {Time.smoothDeltaTime * 1000f:F1} ms, errors {_errors}, terrain reload frames {Runner.TerrainReloadFrames}");
        sb.Append(WeaponsInFlight());
        return sb.ToString();
    }

    /// <summary>Errors from the view (Plugin.LogOnce) also go to the QA log while a run is going.</summary>
    internal static void Error(string key, Exception e)
    {
        if (!Active && _dir == null) return;
        _errors++;
        Log($"      ERROR [{key}] {e}");
    }

    private static string WindowName()
    {
        try { return Singleton<MenuSystemViewModel>.Instance.CurrentWindow?.GetType().Name ?? "none"; }
        catch { return "?"; }
    }

    private static string Stamp() => DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    internal static void Log(string line)
    {
        try
        {
            string path = _dir != null ? Path.Combine(_dir, "qa.log") : Path.Combine(Plugin.ModDirectory, "debug", "commands.log");
            if (_dir == null) Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.AppendAllText(path, line + System.Environment.NewLine);
        }
        catch { }
    }

    private static void Status(string s)
    {
        try { File.WriteAllText(Path.Combine(Plugin.ModDirectory, "qa-status.txt"), $"{Stamp()} {s}{System.Environment.NewLine}"); } catch { }
    }

    /// <summary>Renames the request so it runs once; an older one with the same name is replaced, and if the rename fails the request is deleted.</summary>
    private static void Retire(string ext)
    {
        string to = _requestPath + ext;
        try { if (File.Exists(to)) File.Delete(to); File.Move(_requestPath, to); }
        catch (Exception e)
        {
            Plugin.Log.LogWarning("QA: could not rename the request (" + e.Message + "), deleting it.");
            try { File.Delete(_requestPath); } catch { }
        }
    }

    /// <summary>Weapons in flight by name and side, e.g. " | in flight: RGM-84C x6 (enemy), SA-N-1 x2 (own)".</summary>
    private static string WeaponsInFlight()
    {
        if (!Singleton<ObjectsManager>.InstanceExists()) return "";
        Taskforce us = Globals._playerTaskforce;
        var counts = new SortedDictionary<string, int>();
        foreach (WeaponBase wb in Singleton<ObjectsManager>.Instance._listOfAllWeapons)
        {
            if (wb == null || wb.IsDestroyed || wb._launchTime <= 0.0 || Explosions.NotAMunition(wb)) continue;
            string key = $"{wb.ClassNameShort} [{wb._type}] ({(wb._taskforce == us ? "own" : "enemy")})";
            counts.TryGetValue(key, out int n);
            counts[key] = n + 1;
        }
        if (counts.Count == 0) return "";
        return " | in flight: " + string.Join(", ", counts.Select(kv => kv.Value > 1 ? kv.Key.Replace(" [", $" x{kv.Value} [") : kv.Key));
    }
}
