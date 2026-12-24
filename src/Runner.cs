using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using SeaPower;
using SeapowerUI;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>One thing the player's side knows about, copied once per frame from the plotting table.</summary>
internal struct Contact
{
    internal Vector3 Pos;
    internal Vector3 Vel;      // Unity units per second
    internal RelationsState Rel; // side as the player sees it (own = Friendly): picks the NTDS outline
    internal Color Color;
    internal int Domain;       // 0 surface, 1 air, 2 subsurface
    internal bool Own, Live, Selected, Identified, IsWeapon, IsCountermeasure, Dead, IsBuoy, HasAux, IsMine, IsSurvivor;
    internal Vector3 Aux;   // buoys: where the hydrophone hangs
    internal string Line1;
    /// <summary>The layout its label was drawn with (offset and row spacing when placed).</summary>
    internal Layout Layout;
    internal ObjectBase Obj;
    /// <summary>Label lines in Runner.Lines (one stat per line); colour alpha 0 = the contact's colour.</summary>
    internal int LineStart, LineCount;
    /// <summary>The one-line label (Layout "short"), only while a view shows every label.</summary>
    internal int ShortStart, ShortCount;
    /// <summary>The same for the maps, while they write in a style of their own (Views.OwnStyle): the whole label, and after it the one-line one.</summary>
    internal int MapStart, MapCount, MapShort;
    internal Layout MapLayout;
    /// <summary>Cavitating, and your side knows it (bubble rings at the propellers).</summary>
    internal bool Cavitating;
    /// <summary>Everything mode or own unit: all of its state may be shown; else only what Heard says your side detects.</summary>
    internal bool Knows;
    internal SensorSystem.SensorTypeSet Heard;
    /// <summary>Velocity relative to the selected unit (world units per second), for the relative-speed icon line.</summary>
    internal Vector3 RelVel;
    internal bool HasRel;
    /// <summary>Fair mode, how well the position is known: 0 precise (true position), 1 ellipse (the game's estimate, its error
    /// ellipse drawn), 2 frozen (the ellipse is too large to mean anything: held still, dimmed, no ellipse).</summary>
    internal int Place;
    /// <summary>0 = full strength, 1 = gone: a lost track fading out at its last known position.</summary>
    internal float Dim;
    /// <summary>Error ellipse in world units around Pos: semi-axes and the major axis's compass heading (radians).</summary>
    /// <summary>Made-up contacts only (no game object): the NTDS type ("Submarine", "Missile" ...) and letter.</summary>
    /// <summary>Its name as the label would write it, also when it has no label (Bare): a map writes it (Views).</summary>
    internal string Name;
    /// <summary>
    /// Fair mode, a missile your side does not track, drawn because it is aimed (commanded or locked) at the unit you follow: its model
    /// and its seeker guidance (cones, the guiding radar's beam on the target) only - no label, symbol, heading needle, velocity vector,
    /// drop line, trail, end X, datalink line or radio-command beam to the missile; those come back once your side detects it
    /// (user 2026-12-07).
    /// </summary>
    internal bool Bare;
    /// <summary>
    /// Strict fair, a contact that is not yours and not an identified ally or neutral (Runner.StrictOutsider): its name label at the
    /// map's position and nothing else - no model, symbol, needle, vector, drop line, trail, beams, cones, routes or end X (to-do 120).
    /// </summary>
    internal bool LabelOnly;
    /// <summary>Fair and Strict, a track whose position is estimated (bearing / ESM only, or a contact ellipse): a thin yellow ring
    /// round its symbol (Looks.UncertainRing, user 2026-12-17).</summary>
    internal bool Ring;
    /// <summary>A track whose drawn spot hops (a visual-only fix): no trail.</summary>
    internal bool NoTrail;
}

/// <summary>Where a fair-mode track is drawn and how sure that is (see Contact.Place).</summary>
internal struct TrackPlace
{
    /// <summary>0 a sure place; 3 estimated - the map's position, dashed symbol.</summary>
    internal int State;
    internal float Dim;
}

/// <summary>Per-frame driver: a hidden object that survives scene changes. Owns the switch, the camera swap, the drawing and the labels.</summary>
[DefaultExecutionOrder(10000)]
internal sealed class Runner : MonoBehaviour
{
    internal const float MetersPerUnit = GameNumbers.MetresPerUnit;
    internal const float UnitsPerNm = 1852f / MetersPerUnit;

    private static GameObject _go;
    private static Runner _instance;
    private static bool _hooked, _inMissionBefore;
    /// <summary>Sensor View has run its mission start (view state, exceptions, texts, layouts) - QA waits for it before its first step.</summary>
    internal static bool MissionStarted => _inMissionBefore;

    internal static bool On;

    private static Camera _camera;
    private static bool _applied;
    private static int _ourMask;   // the culling mask the view last gave the camera (anything else there was written by the game)
    private static readonly List<Behaviour> _effectsBackOn = new List<Behaviour>();
    private static bool _terrainLoadedOnce;
    internal static int TerrainReloadFrames;
    private static CameraClearFlags _clearFlags;
    private static Color _background;
    private static int _cullingMask;
    private static float _farClip;
    private static readonly Dictionary<Behaviour, bool> _effects = new Dictionary<Behaviour, bool>();
    private static int _gameEffectLayers, _gameEffectLayersLogged;
    private static float _gameEffectNext;

    private static readonly List<Contact> _contacts = new List<Contact>();
    /// <summary>The contacts for addons' cameras (Views): also those too far from the main camera for the main view.</summary>
    private static readonly List<Contact> _viewContacts = new List<Contact>();
    private static readonly Predicate<Contact> _beyondMain = c => BeyondMain(c.Pos) || HideOurs && !c.IsWeapon && !c.IsCountermeasure && OursOrAlly(c.Obj);
    /// <summary>The main view or an addon's camera is drawing: things that happen now are worth noting.</summary>
    internal static bool Drawing => On || Views.Any;
    private static Vector3 _ringCenter;
    private static bool _haveRingCenter;
    private static Material _material;

    /// <summary>Back to the line material after a draw that set its own pass (game particle meshes, shock cones): GL lines use
    /// whatever pass was set last (bug list 2026-11-12 #16).</summary>
    internal static void LinePass() { if (_material != null) _material.SetPass(0); }

    private static readonly string[] EffectNames = { "Amplify", "UnderWater", "UD_Camera", "SunShafts", "SSMS", "FullscreenShader", "Bloom", "FlareLayer" };

    internal static void Ensure()
    {
        if (_go != null) return;
        try
        {
            _go = new GameObject("SensorView") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(_go);
            _instance = _go.AddComponent<Runner>();
            if (!_hooked)
            {
                _hooked = true;
                Camera.onPreCull += OnPreCull;
                Camera.onPostRender += OnPostRender;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("runner-create", e);
        }
    }

    // ---- per frame ------------------------------------------------------------------------------------------

    private static bool InMission()
    {
        return Singleton<CameraManager>.InstanceExists() && Singleton<GameMain>.InstanceExists() && CameraManager.Main != null
               && Globals._playerTaskforce != null;
    }

    private void Update()
    {
        try
        {
            Values.Watch();
            bool inMission = InMission();
            if (!inMission)
            {
                OptionsMenu.Close();
                SetOverUi(false);
                _hits.Clear();
                _dragging = false;
                _pressOurs = _clickArmed = _clickPending = false;
                _terrainLoadedOnce = false;
                SalvoGroups.Main.Clear();
                SymbolStacks.Main.Clear();
                if (_inMissionBefore) { On = false; Restore(); Views.Forget(); _contacts.Clear(); _viewContacts.Clear(); Markers.Clear(); _seenWeapons.Clear(); _measured.Clear(); _madeUp.Clear(); Wakes.Clear(); _wakeLog.Clear(); Models.Forget(); Explosions.Forget(); Rounds.Forget(); Trails.Forget(); Modules.Forget(); WireBays.Forget(); _deadSince.Clear(); _held.Clear(); Scene.ForgetUnits(); Scene.ForgetPuffs(true); Scene.ForgetIlluminators();  Cats.Forget(); Arrays.Forget(); MeshReader.Forget(); Scene.ForgetCiws(); Scene.ForgetScans(); Terrain.Forget(); ForgetGameEffects(); _etas.Clear(); HomeOnJam.Forget(); _noLinkSince.Clear(); DrawLog.Forget(); _lastErp.Clear(); _lastNoise.Clear(); _lostSince.Clear(); _lostAt.Clear(); _glides.Clear(); _preciseUntil.Clear(); _rangedUntil.Clear(); _nextFixCleanup = 0; Extensions.MissionEnd(); }
                _inMissionBefore = false;
                return;
            }
            if (!_inMissionBefore)
            {
                _inMissionBefore = true;
                Reflect.CheckOnce();   // once: is every game / mod part read by name still there
                Style.Reload();
                Exceptions.Load();   // SensorViewExceptions.ini of Sensor View and of every ticked mod
                Tx.Load();           // SensorViewText.ini (words)
                Layouts.Load();      // SensorViewLayout.ini (label layouts)
                On = Plugin.Active && Plugin.StartOn.Value;
                Plugin.Log.LogInfo($"Mission start: active={Plugin.Active}, sensor view {(On ? "ON" : "OFF")}");
                try { Extensions.MissionStart(); }
                catch (Exception e) { Plugin.LogOnce("extensions-start", e); }
                Problems.MissionStart();   // one short note under the main button when anything is off (to-do 78)
            }
            Relocation.Ensure();   // joins the game's world-move event of each mission (bug list 2026-11-12 #1)
            try { FollowHideOption(); }   // strict fair turns the game's Hide Unidentified In 3D on, and back when left (to-do 120)
            catch (Exception e) { Plugin.LogOnce("strict-follow", e); }
            if (Plugin.DebugCommands.Value) PollDebugCommands();   // only when asked for (bug list 2026-11-12 #34: ran in every game)
            if (!Plugin.Active)
            {
                if (On) On = false;
            }
            else if (Plugin.ToggleKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.ToggleKey.Value) && !OptionsMenu.Typing)
            {
                // Shift + the key: the options menu; the key alone: the view
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) OptionsMenu.Toggle();
                else if (!Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl)) Toggle();   // (Ctrl + the key is left to addons)
            }
            else if (M.LabelStyleKey.Value != KeyCode.None && Input.GetKeyDown(M.LabelStyleKey.Value) && !OptionsMenu.Typing)
            {
                M.LabelStyle.Value = (M.LabelLook)(((int)M.LabelStyle.Value + 1) % 3);
                OptionsMenu.MarkDirty();
            }
            else if (M.HybridKey.Value != KeyCode.None && Input.GetKeyDown(M.HybridKey.Value) && !OptionsMenu.Typing)
            {
                Plugin.HybridView.Value = !Plugin.HybridView.Value;
                OptionsMenu.MarkDirty();
            }
            else if (Plugin.PresetKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.PresetKey.Value) && !OptionsMenu.Typing)
                Flash(OptionsMenu.CyclePreset());
            if (!On) { SalvoGroups.Main.Clear(); SymbolStacks.Main.Clear(); }
            if (!On && _applied) Restore();
            if (!On && !_applied) _camera = null;
            // an addon's camera view alone kept game particles simulating (cavitation, cones ...): their own culling back once it closes
            if (!On && !_applied && !Views.Any && _simCulling.Count > 0)
            {
                try { RestoreSimulating(); } catch (Exception e) { Plugin.LogOnce("restore-culling", e); }
            }
            if (Plugin.Active) UpdateMouse();
            else SetOverUi(false);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("runner-update", e);
        }
    }

    private static float _lastCommandCheck;

    /// <summary>
    /// Once a real second, run the lines of debug-command.txt (one QA action each, '#' starts a comment) and delete the file. Each
    /// command and its result go to debug/commands.log and LogOutput.log, so a test can drive a running game without restarting it.
    /// </summary>
    private static void PollDebugCommands()
    {
        if (Time.realtimeSinceStartup - _lastCommandCheck < 1f) return;
        _lastCommandCheck = Time.realtimeSinceStartup;
        DebugState.CheckTimeouts();
        string path = Path.Combine(Plugin.ModDirectory, "debug-command.txt");
        string[] lines;
        try
        {
            if (!File.Exists(path)) return;
            lines = File.ReadAllLines(path);
            File.Delete(path);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-command", e);
            return;
        }
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string result;
            try { result = QA.RunCommand(line); }
            catch (Exception e) { result = "failed: " + e.Message; }
            DebugState.LogCommand(line, result);
        }
    }

    /// <summary>The options menu (IMGUI: on top of the game's windows, unlike the TextGL HUD).</summary>
    private void OnGUI()
    {
        if (!_inMissionBefore || !Plugin.Active) { if (OptionsMenu.Open) OptionsMenu.Close(); return; }
        GUI.depth = -10000;   // (see below: before the game's interface)
        GUI.matrix = Matrix4x4.identity;
        if (!OptionsMenu.Open) return;
        // to-do 87 (menu buttons dead while paused): the game's interface (NoesisView.OnGUI) runs at GUI.depth = -camera depth, so it
        // got every mouse event first and Used it whenever one of its elements was under the pointer (NoesisView.ProcessEvent) - our
        // buttons then saw a used event. Lowest depth = first to get input (and drawn on top): the menu takes its own clicks first,
        // and a click it takes is no longer passed on to the game's interface under it
        GUI.depth = -10000;
        OptionsMenu.Draw();
    }

    private void LateUpdate()
    {
        try
        {
            _collectWatch.Restart();
            StayLast();
            PlaceLate();
            if (_clickPending)
            {
                _clickPending = false;
                // (before Collect: against the contacts as they were drawn when the click was made)
                try { if (On && InMission()) ClickPick(); }
                catch (Exception e) { Plugin.LogOnce("click-pick", e); }
            }
            Layers.Read();
            // (also with the view off while an addon's camera shows the contacts: Views)
            bool views = Views.Any;
            if ((On || views) && InMission())
            {
                _onlyMaps.Clear();
                Collect();
                Radome.Service();
                // an addon's camera shows every contact; the main view leaves out what is beyond its own horizon / draw distance (Collect
                // kept those only for the others)
                _viewContacts.Clear();
                if (views)
                {
                    _viewContacts.AddRange(_contacts);
                    _contacts.RemoveAll(_beyondMain);
                    if (_onlyMaps.Count > 0) _contacts.RemoveAll(_isOnlyMaps);
                }
                try { Trails.Note(views ? _viewContacts : _contacts); }
                catch (Exception e) { Plugin.LogOnce("trails-note", e); }
                Perf.Collected(_collectWatch.Elapsed.TotalMilliseconds);
            }
            else if (_contacts.Count > 0 || _viewContacts.Count > 0) { _contacts.Clear(); _viewContacts.Clear(); }
            if (InMission()) Views.Collected();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("runner-collect", e);
        }
        // extension modules: last frame's times, contacts in / out events, their Frame call (each module guards itself)
        if (On && InMission())
        {
            try { Extensions.AfterCollect(_contacts); }
            catch (Exception e) { Plugin.LogOnce("extensions-frame", e); }
        }
        // the master switch stops these too (bug list 2026-11-12 #32): off = treated as out of a mission, so the listener goes back
        try { Perf.Frame(InMission() && Plugin.Active); }
        catch (Exception e) { Plugin.LogOnce("perf-log", e); }
        try { SoundListener.Service(InMission() && Plugin.Active); }
        catch (Exception e) { Plugin.LogOnce("sound-listener", e); }
    }

    private static string _flash;
    private static float _flashUntil;

    /// <summary>A short note under the main button for 3 s (e.g. the preset the preset key loaded).</summary>
    internal static void Flash(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        _flash = text;
        _flashUntil = Time.unscaledTime + 3f;
        Plugin.Log.LogInfo(text);
    }

    internal static void Toggle()
    {
        On = !On;
        Plugin.Log.LogInfo("Sensor view " + (On ? "ON" : "OFF"));
    }

    // ---- camera swap ----------------------------------------------------------------------------------------

    // ---- what other mods draw with the main camera (2026-12-23: a sky mod put its sky and clouds into the view: it turns the camera back to the sky before each frame, with passes of its own) ----

    private static Camera.CameraCallback _lastPreCull;

    /// <summary>Keeps OnPreCull the last one called: what another mod sets on the camera before it would stand otherwise.</summary>
    private static void StayLast()
    {
        if (!On || ReferenceEquals(Camera.onPreCull, _lastPreCull)) return;
        Camera.onPreCull -= OnPreCull;
        Camera.onPreCull += OnPreCull;
        _lastPreCull = Camera.onPreCull;
    }

    private static readonly CameraEvent[] _events = (CameraEvent[])Enum.GetValues(typeof(CameraEvent));
    private static readonly List<(CameraEvent at, CommandBuffer pass)> _passes = new List<(CameraEvent, CommandBuffer)>();
    private static Camera _passesOf;

    /// <summary>Extra passes of the camera are off while the view is drawn; GivePasses puts them back right after, so whoever added them finds them as they were.</summary>
    private static void TakePasses(Camera cam)
    {
        GivePasses();
        if (cam.commandBufferCount == 0) return;
        _passesOf = cam;
        foreach (CameraEvent at in _events)
            foreach (CommandBuffer pass in cam.GetCommandBuffers(at)) _passes.Add((at, pass));
        cam.RemoveAllCommandBuffers();
    }

    private static void GivePasses()
    {
        if (_passesOf != null) foreach (var (at, pass) in _passes) _passesOf.AddCommandBuffer(at, pass);
        _passes.Clear();
        _passesOf = null;
    }

    private static void OnPreCull(Camera cam)
    {
        if (!On || cam == null) return;
        try
        {
            if (cam != CameraManager.Main) return;
            // hybrid view: the game's own 3D picture stays (camera, models, terrain, water, effects untouched); the overlay is drawn
            // on top in OnPostRender. Keep _applied false so switching hybrid off applies the normal sensor view again next frame.
            if (Plugin.HybridView.Value)
            {
                if (_applied) Restore();
                _camera = cam;
                return;
            }
            // the game's loading screen waits for the initial terrain chunks, which need the normal camera: take over only after that.
            // Only the first load of a mission counts - the flag drops again whenever new chunks are queued (jumping the camera to a
            // far unit), and handing the camera back then flashed the normal view.
            if (!_terrainLoadedOnce)
            {
                if (Singleton<TerrainManager>.InstanceExists())
                {
                    if (!Singleton<TerrainManager>.Instance.IsInitialLoadingDone)
                    {
                        if (_applied) Restore();
                        return;
                    }
                    _terrainLoadedOnce = true;
                }
            }
            else if (Singleton<TerrainManager>.InstanceExists() && !Singleton<TerrainManager>.Instance.IsInitialLoadingDone)
                TerrainReloadFrames++;   // for QA: frames that used to flash the normal view
            if (!_applied || _camera != cam) Apply(cam);
            // the game rewrites the mask itself now and then (camera diving under / coming out of the sea): what it wrote is the mask
            // to hand back later, not the one saved when the view was switched on (to-do 88: effects missing after a switch)
            else if (cam.cullingMask != _ourMask) _cullingMask = cam.cullingMask;
            // (off before their passes are taken: AmplifyOcclusionEffect takes its own away then. Taken first, they came back as leftovers and the game's own picture was darker with every switch, 2026-12-24)
            _effectsBackOn.Clear();
            foreach (var kv in _effects)
            {
                if (kv.Key == null || !kv.Key.enabled) continue;
                kv.Key.enabled = false;
                if (!kv.Value) _effectsBackOn.Add(kv.Key);   // off when the view came on, switched on by the game since: on again afterwards
            }
            for (int i = 0; i < _effectsBackOn.Count; i++) _effects[_effectsBackOn[i]] = true;
            TakePasses(cam);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Style.Background;
            cam.cullingMask = Plugin.GameEffectsOverlay.Value ? GameEffectLayers() : 0;
            if (Terrain.GameGroundFor(cam)) { cam.cullingMask |= 1 << Terrain.GameLayer; Terrain.PrepareGame(cam); }   // (the ground as the game draws it, to-do 155)
            else Terrain.LeaveGame();
            // game lighting: our models join the camera's own render pass on a free layer, lit by the game's sun and sky
            if (ModelShade.On && Plugin.ShadeGameLighting.Value && Models.LitLayer(_cullingMask) >= 0 && Models.GameLit)
            {
                cam.cullingMask |= 1 << Models.LitLayer(_cullingMask);
                Layers.DrawingMain = true;
                try { Models.Submit(cam, Shown(_contacts, null)); }
                finally { Layers.DrawingMain = false; }
            }
            // far contacts: their symbols and models are 3D geometry and would be clipped at the game camera's far plane while their
            // labels (screen space) still show - push the far plane out past the farthest contact, only when one is beyond it
            float far = FarPlaneFor(cam);
            if (!Mathf.Approximately(cam.farClipPlane, far)) cam.farClipPlane = far;
            _ourMask = cam.cullingMask;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("precull", e);
        }
    }

    /// <summary>
    /// The far plane the view needs: the game camera's own, or just past the farthest contact in front of the camera when one lies beyond
    /// it (so the near-range depth precision of the terrain pass stays as it was in the usual case). At most ~7000 nm.
    /// </summary>
    private static float FarPlaneFor(Camera cam)
    {
        float far = _farClip > 0f ? _farClip : cam.farClipPlane;
        Vector3 p = cam.transform.position, f = cam.transform.forward;
        float deepest = 0f;
        for (int i = 0; i < _contacts.Count; i++)
        {
            float d = Vector3.Dot(_contacts[i].Pos - p, f);
            if (d > deepest) deepest = d;
        }
        for (int i = 0; i < Markers.Count; i++)
        {
            float d = Vector3.Dot(Markers[i].Pos - p, f);
            if (d > deepest) deepest = d;
        }
        if (deepest * 1.05f <= far) return far;
        return Mathf.Min(deepest * 1.25f + 50f, 200000f);
    }

    /// <summary>What the game's own camera shows, also while the view has it.</summary>
    internal static int GameMask(Camera main) => _applied && _camera == main ? _cullingMask : main.cullingMask;

    private static void Apply(Camera cam)
    {
        if (_applied) Restore();
        _camera = cam;
        _clearFlags = cam.clearFlags;
        _background = cam.backgroundColor;
        _cullingMask = cam.cullingMask;
        _ourMask = _cullingMask;
        _farClip = cam.farClipPlane;
        _effects.Clear();
        var names = new List<string>();
        foreach (Behaviour b in cam.GetComponents<Behaviour>())
        {
            if (b == null || b is Camera) continue;
            string n = b.GetType().Name;
            if (Plugin.GlowBloom.Value && n.IndexOf("Bloom", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            foreach (string part in EffectNames)
            {
                if (n.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _effects[b] = b.enabled;
                names.Add(n + (b.enabled ? "" : "(off)"));
                break;
            }
        }
        _applied = true;
        Plugin.Log.LogInfo($"Camera swapped: mask {_cullingMask:X} flags {_clearFlags}, far plane {_farClip:F0} units ({_farClip / UnitsPerNm:F0} nm); effects switched off: {string.Join(", ", names)}");
    }

    private static readonly Dictionary<ParticleSystem, ParticleSystemCullingMode> _simCulling = new Dictionary<ParticleSystem, ParticleSystemCullingMode>();

    /// <summary>No camera sees the scene in the sensor view and Unity may pause a system nobody sees: keep it simulating, and
    /// remember its own culling mode so Restore can hand it back (bug list 2026-11-12 #17: it was never switched back).</summary>
    internal static void KeepSimulating(ParticleSystem s)
    {
        if (s == null) return;
        ParticleSystem.MainModule m = s.main;
        if (m.cullingMode == ParticleSystemCullingMode.AlwaysSimulate) return;
        if (_simCulling.Count < 4000) _simCulling[s] = m.cullingMode;
        m.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
    }

    private static void RestoreSimulating()
    {
        foreach (var kv in _simCulling)
            if (kv.Key != null) { ParticleSystem.MainModule m = kv.Key.main; m.cullingMode = kv.Value; }
        _simCulling.Clear();
    }

    private static void Restore()
    {
        Terrain.LeaveGame();
        if (!_applied) return;
        _applied = false;
        try { RestoreSimulating(); } catch (System.Exception e) { Plugin.LogOnce("restore-culling", e); }
        try
        {
            if (_camera != null)
            {
                _camera.clearFlags = _clearFlags;
                _camera.backgroundColor = _background;
                _camera.cullingMask = _cullingMask;
                if (_farClip > 0f) _camera.farClipPlane = _farClip;
            }
            foreach (var kv in _effects)
                if (kv.Key != null && kv.Value) kv.Key.enabled = true;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("restore", e);
        }
        _effects.Clear();
        _camera = null;
    }

    /// <summary>
    /// Layers the game's own effects render on, for the raw testing overlay. Collected from the active particle / trail / line
    /// renderers at most every two real seconds; a layer that also carries a unit's mesh is never let through (that would draw the
    /// unit models). Logged once whenever the set changes.
    /// </summary>
    private static int GameEffectLayers()
    {
        float now = Time.realtimeSinceStartup;
        if (now < _gameEffectNext) return _gameEffectLayers;
        _gameEffectNext = now + 2f;
        int mask = 0;
        int unitLayers = UnitMeshLayers();
        AddRendererLayers<ParticleSystemRenderer>(unitLayers, ref mask);
        AddRendererLayers<TrailRenderer>(unitLayers, ref mask);
        AddRendererLayers<LineRenderer>(unitLayers, ref mask);
        _gameEffectLayers = mask;
        if (mask == _gameEffectLayersLogged) return mask;
        _gameEffectLayersLogged = mask;
        var names = new List<string>();
        for (int i = 0; i < 32; i++)
            if ((mask & (1 << i)) != 0) names.Add(i + ":" + (LayerMask.LayerToName(i) ?? ""));
        Plugin.Log.LogInfo("Game effects overlay: letting layers through: " + (names.Count == 0 ? "none" : string.Join(", ", names)));
        return mask;
    }

    private static int UnitMeshLayers()
    {
        int mask = 0;
        foreach (ObjectBase o in UnityEngine.Object.FindObjectsOfType<ObjectBase>())
        {
            if (o == null) continue;
            foreach (MeshRenderer r in o.GetComponentsInChildren<MeshRenderer>(true))
                if (r != null) mask |= 1 << r.gameObject.layer;
        }
        return mask;
    }

    private static void AddRendererLayers<T>(int exclude, ref int mask) where T : Renderer
    {
        foreach (T r in UnityEngine.Object.FindObjectsOfType<T>())
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            int layer = r.gameObject.layer;
            if ((exclude & (1 << layer)) != 0) continue;
            mask |= 1 << layer;
        }
    }

    /// <summary>The raw game-effects switch changed: drop the cached layer set and put the camera mask right immediately.</summary>
    internal static void GameEffectsChanged()
    {
        _gameEffectNext = 0f;
        _gameEffectLayers = 0;
        _gameEffectLayersLogged = 0;
        if (!_applied || _camera == null || Plugin.HybridView.Value) return;
        _camera.cullingMask = Plugin.GameEffectsOverlay.Value ? GameEffectLayers() : 0;
        _ourMask = _camera.cullingMask;
    }

    private static void ForgetGameEffects()
    {
        _gameEffectNext = 0f;
        _gameEffectLayers = 0;
        _gameEffectLayersLogged = 0;
    }

    // ---- what the player's side knows -----------------------------------------------------------------------

    private static double _lastCollectTime = -1.0;

    private static void Collect()
    {
        _contacts.Clear();
        Lines.Clear();
        DropLooserMode();
        Imprecise.Clear();
        Bare.Clear();
        LabelOnly.Clear();
        Collected.Clear();
        DrawnShift.Clear();
        _seenGroups.Clear();
        ModelOnly.Clear();
        PlaceMapTrue = PlaceMapEstimated = PlaceMapLost = 0;
        PlaceLog.Clear();
        DetectedTowedDecoys.Clear();
        Fans.Clear();
        foreach (var list in Wakes.Values) list.Clear();
        _haveRingCenter = false;
        if (Time.frameCount - _lastCollectFrame > 5)
        {
            _seenWeapons.Clear();
            Markers.Clear();
        }
        _prevCollectFrame = _lastCollectFrame;
        _lastCollectFrame = Time.frameCount;
        CollectFrame++;
        ActiveObject = null;
        Taskforce us = Globals._playerTaskforce;
        if (us == null) return;
        ObjectBase active = Singleton<ObjectsManager>.InstanceExists() ? Singleton<ObjectsManager>.Instance.getActiveObject() : null;
        ActiveObject = active;
        // what the camera follows (RenderPosition.SelectedObject - can be a weapon), else the selected unit
        Spectated = Singleton<RenderPosition>.InstanceExists() ? Singleton<RenderPosition>.Instance.getSelectedObject() : null;
        if (Spectated == null || Spectated.IsDestroyed && !(Spectated is WeaponBase)) Spectated = active;
        // strict fair, the camera on an outsider (enemy / unidentified): it sits at that unit's true spot, so your own and allied
        // units around it would give the spot away - they are not drawn meanwhile (user 2026-12-17)
        ObjectBase camTarget = Singleton<RenderPosition>.InstanceExists() ? Singleton<RenderPosition>.Instance.getSelectedObject() : null;
        HideOurs = ViewRules.NamesOnly && camTarget != null && StrictOutsider(camTarget);
        try { FindWakeTargets(us); }
        catch (Exception e) { Plugin.LogOnce("wake-targets", e); }
        if (active != null && !HideOurs)   // (rings round your unit would show where it is too)
        {
            _ringCenter = active.transform.position;
            _haveRingCenter = true;
        }
        double now = GameTime.missionElapsedTime;
        float dt = _lastCollectTime < 0.0 ? 0f : Mathf.Clamp((float)(now - _lastCollectTime), 0f, 5f);
        if (now < _lastCollectTime)   // a save reload can rewind the clock without a mission exit
        {
            _preciseUntil.Clear();
            _rangedUntil.Clear();
            _nextFixCleanup = 0;
        }
        _lastCollectTime = now;
        if (now >= _nextFixCleanup)
        {
            PruneFixes(_preciseUntil, now);
            PruneFixes(_rangedUntil, now);
            _nextFixCleanup = now + 1.0;
        }

        if (Plugin.AllUnits)
        {
            if (!Singleton<ObjectsManager>.InstanceExists()) return;
            List<ObjectBase> all = Singleton<ObjectsManager>.Instance._listOfAllObjects;
            for (int i = 0; i < all.Count; i++)
            {
                ObjectBase obj = all[i];
                if (obj == null || !Wanted(obj._type) || !obj.gameObject.activeInHierarchy) continue;
                if (obj.IsDestroyed && (obj is WeaponBase || obj is WakeBubble || !Plugin.ShowDestroyed.Value)) continue;
                if (obj is WakeBubble) continue;   // wakes come from WakeBubbleRegistry below (each bubble once)
                bool own = obj._taskforce == us;
                RelationsState rel = own ? RelationsState.Friendly : us.RelationshipTo(obj._taskforce);
                Add(obj, obj.transform.position, true, true, own, rel, obj.UnityVelocityVector, active, dt);
            }
            // every ship's wake bubbles (0.9.1 keeps them in WakeBubbleRegistry, not in _listOfAllObjects - 2026-12-15)
            if (Plugin.ShowWakeBubbles.Value) WakesOf(us, false);
        }
        else
        {
            var table = us.PlottingTable;
            if (table == null) return;
            var vehicles = table.Vehicles;
            try { FindSeenGroups(vehicles, us); }
            catch (Exception e) { Plugin.LogOnce("seen-groups", e); }
            bool allPlaced = true;
            for (int i = 0; i < vehicles.Count; i++)
            {
                // (one contact that fails is left out, the others stay)
                try { CollectVehicle(vehicles[i], us, active, now, dt); }
                catch (Exception e)
                {
                    Plugin.LogOnce("collect-vehicle", e);
                    _lastFanAt = -1; _lastFanObj = null; NoAddMarks();
                    try { NotPlaced(vehicles[i]); }
                    catch (Exception x) { Plugin.LogOnce("not-placed", x); allPlaced = false; }
                }
            }
            try { CollectAimed(table, us, active, dt); }
            catch (Exception e) { Plugin.LogOnce("collect-aimed", e); NoAddMarks(); }
            try { CollectCountermeasures(table, us, active, dt); }
            catch (Exception e) { Plugin.LogOnce("collect-cm", e); }
            // wakes of own ships and of ships your side is tracking
            if (Plugin.ShowWakeBubbles.Value && allPlaced) WakesOf(us, true);
        }

        try { Reap(); }
        catch (Exception e) { Plugin.LogOnce("reap", e); }
    }

    /// <summary>What an Add was told about the contact (_addBare ...) is over.</summary>
    private static void NoAddMarks() => _addMapHeight = _addRing = _addBare = _addNoTrail = false;

    // The parts of Collect. Each is a method of its own on purpose: when a game update takes a member away, Mono refuses the whole method that names it. Here that costs the part, not the
    // view (2026-12-24). A part that fails may only leave something out, never show what the side does not know.

    /// <summary>The missile groups your table holds a member of; true: identified.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FindSeenGroups(ObservableCollection<Vehicle> vehicles, Taskforce us)
    {
        // missile groups (SS-N-12 / SS-N-19 salvos on one datalink): one member held by your table shows the whole group
        for (int i = 0; i < vehicles.Count; i++)
        {
            if (!(vehicles[i]?.Object is Missile gm) || gm._missileGroup == null || gm.IsDestroyed || gm._taskforce == us) continue;
            _seenGroups.TryGetValue(gm._missileGroup, out bool known);
            _seenGroups[gm._missileGroup] = known || vehicles[i].Identified.Value;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MissileGroup GroupNow(Missile m) => m._missileGroup;

    /// <summary>The salvo group a missile flies in (null: none, or the game has none any more).</summary>
    private static MissileGroup GroupOf(WeaponBase w)
    {
        if (!(w is Missile m)) return null;
        try { return GroupNow(m); }
        catch (Exception e) { Plugin.LogOnce("missile-group", e); return null; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool FloatingNow(Bomb b) =>
        b._ap != null && (b._ap._subType == Ammunition.Type.Sonobuoy || b._ap._subType == Ammunition.Type.Paratrooper);

    /// <summary>Sonobuoys and parachuting crew: Bombs to the game, on the sea for its map.</summary>
    private static bool FloatingBomb(ObjectBase o)
    {
        if (!(o is Bomb b)) return false;
        try { return FloatingNow(b); }
        catch (Exception e) { Plugin.LogOnce("bomb-kind", e); return false; }
    }

    private static void WakesOf(Taskforce us, bool fair)
    {
        try { CollectRegistryWakes(us, fair); }
        catch (Exception e) { Plugin.LogOnce("wakes", e); }
    }

    /// <summary>A contact that failed counts as one whose place is not known: its wake is not laid where it really is (Codex review 2026-12-24).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void NotPlaced(Vehicle v)
    {
        ObjectBase o = v?.Object;
        if (!ReferenceEquals(o, null)) Imprecise.Add(o);
    }

    /// <summary>One entry of your plotting table.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CollectVehicle(Vehicle v, Taskforce us, ObjectBase active, double now, float dt)
    {
        ObjectBase obj = v?.Object;
        if (obj == null) return;
        if (obj.IsDestroyed && (obj is WeaponBase || !Plugin.ShowDestroyed.Value)) return;
        bool own = obj._taskforce == us;
        Vector3 pos, speed = v.UnityVelocityVector;
        bool live, estimated = false;
        SensorSystem.SensorTypeSet heardNow = AllSensors;
        TrackPlace place = default;
        // a wreck is a full track (user 2026-12-23: "dead is full track"): the game loses its track and shows it all the same, while it drifts on - its label, symbol and fires stayed behind where the
        // track was lost. And the contact you follow is in one place, where its model is
        bool atModel = !own && !ViewRules.NamesOnly && !(obj is WeaponBase) && (obj.IsDestroyed || obj == Spectated && v.Identified.Value);
        if (own || atModel)
        {
            pos = obj.transform.position;
            live = true;
            if (atModel) { speed = obj.UnityVelocityVector; if (!obj.IsDestroyed) heardNow = FreshSensors(v, out _, out _); _addMapHeight = !obj.IsDestroyed && ViewRules.Heights != ViewRules.HeightRule.True && !Views.KnownHeight(obj, out _); }
        }
        else
        {
            // only a bearing (passive sonar / ESM without a fix): the game's map shows a bearing fan, so do we
            live = !v.IsDormant.Value;
            bool truth = ViewRules.TruePlaces && live;   // (Custom only; a lost one stays where it was lost)
            var fan = truth ? null : v.BearingFan;
            bool outsider = StrictOutsider(obj);
            // KnownUnityPosition projects this estimate. Keep its geographic source for relocation.
            var estimate = v.PositionEstimate;
            // to-do 128 (user 2026-12-20: the plotted contact moves, its label stays put - "the label should follow the contact's
            // estimate"): the fan's own label sat 35 % along the wedge while the game's map moved the estimate. With an estimate
            // the track is also drawn there (dashed, yellow ring, its own label) and the fan carries no label; only a bearing
            // with no estimate at all is a fan with its label, as before
            // (a weapon on a bearing only stays a fan: its estimate is no position to draw it, mark its end or start its route)
            int fanAt = -1;
            if (fan != null && !outsider)
            {
                fanAt = AddFan(v, fan, us, label: !estimate.HasValue || obj is WeaponBase);
                if (!estimate.HasValue || obj is WeaponBase) return;
            }
            // (strict fair: a bearing-only outsider is its dashed symbol in the yellow ring at the map's estimate, when the map
            // has one - no fan, user 2026-12-17)
            if (!estimate.HasValue && !truth) return;
            // where it is drawn depends on how well the position is known (Placement): precise = where it really is, every
            // frame; else the game's estimate with its error ellipse, or held still when the ellipse is too large to mean anything
            heardNow = FreshSensors(v, out bool precise, out bool freshRanged);
            // a bearing only (fan): never a fix, and no held fix either - the old fix's spot and glide would stand in for the
            // estimate (to-do 128)
            if (fan != null) { precise = freshRanged = false; _preciseUntil.Remove(obj); _rangedUntil.Remove(obj); }
            // a fix stays a fix for PreciseHoldSeconds: between radar sweeps / visual looks the track would flip to the
            // estimate and back - the symbol twitched (user 2026-12-17: "E and V makes the target twitch")
            if (precise) _preciseUntil[obj] = now + PreciseHoldSeconds;
            else if (_preciseUntil.TryGetValue(obj, out double until) && now < until && v.DetectedPosition.HasValue) precise = true;
            else _preciseUntil.Remove(obj);
            // (a ranged fix - radar - is held the same way, for the trail rule below)
            if (freshRanged) _rangedUntil[obj] = now + PreciseHoldSeconds;
            bool ranged = freshRanged || (_rangedUntil.TryGetValue(obj, out double rUntil) && now < rUntil);
            // a bearing only (fan): the map's estimate whatever the settings - Placement (contact ellipses) found no ellipse once
            // the game made the fan and took the true spot, as did MapContacts off (to-do 128, Codex review 2026-12-21)
            if (fan != null) pos = MapPlace(estimate.Value.Item1, obj, false, !v.IsDormant.Value, out place);
            else pos = obj.transform.position;
            if (truth) speed = obj.UnityVelocityVector;
            // lost = the game's own "contact faded" (dormant); a passive / motion-analysis solution without a fresh fix is
            // still held, only estimated
            estimated = live && !v.HasLiveTrack && !truth;
            if (!truth && fan == null)
            {
                // Between sweeps a held fix uses the last detection. SmoothMap supplies the motion.
                GeoPosition fix = live && precise && v.DetectedPosition.HasValue
                    ? v.DetectedPosition.Value.Item1 : estimate.Value.Item1;
                pos = MapPlace(fix, obj, precise, live, out place);
                if (place.Dim >= 1f) return;   // a lost track that has faded out
                // a contact with a fix is drawn where it is, every frame, not from one of the map's ticks to the next (user 2026-12-22:
                // "treat everything as constant rather than per tick of map's, except for non fixed location (esm, and stuff) units");
                // an estimate still jumps to each new one the game makes - its jitter shows the guess (user 2026-12-17)
                if (live && precise)
                {
                    if (Plugin.SteadyContacts.Value) { pos = obj.transform.position; speed = obj.UnityVelocityVector; speed.y = 0f; }
                    else pos = SmoothMap(obj, pos, v.UnityVelocityVector, fix);
                }
            }
            if (fan != null) { precise = false; place.State = 3; }
            if (fan != null && place.Dim >= 1f) { if (fanAt >= 0) FanLabelBack(fanAt, v, fan); return; }   // a lost track faded out
            // the map gives no height (user 2026-12-17, fair and strict): ships, land and submarines on the sea, anything in the
            // air at a fixed 5,000 ft; no altitude / depth on the label (_addMapHeight)
            // (sonobuoys and parachuting crew are Bombs to the game: on the sea)
            bool inAir = DomainOf(obj._type) == 1 && !FloatingBomb(obj);
            // (since 2026-12-23 at the height the game's map prints for it, once a sensor of yours has measured it: DrawnHeight)
            bool measured = false;
            pos.y = inAir ? DrawnHeight(obj, precise && live, out measured) : 0f;
            // (and a submarine or torpedo at the depth your sonar has worked out, once it holds it closely; user 2026-12-23: "at some point sonar should be pinpoint")
            if (!inAir && ViewRules.Heights != ViewRules.HeightRule.Fixed && DomainOf(obj._type) == 2)
            {
                bool real = ViewRules.Heights == ViewRules.HeightRule.True;
                measured = Views.KnownHeight(obj, out float deep) || real;
                if (real) pos.y = Mathf.Min(0f, obj.transform.position.y);
                else if (measured) pos.y = precise && live && Plugin.SteadyContacts.Value ? Mathf.Min(0f, obj.transform.position.y) : deep;
                if (_madeUp.TryGetValue(obj, out bool was) && was == measured) Trails.Level(obj, pos.y);
                _madeUp[obj] = !measured;
            }
            // (a chaff cloud the table holds is a surface track to the game: its puffs were drawn on the sea, not where they hang; one it does not hold is at its place anyway, below)
            if (obj._type == ObjectBase.ObjectType.Chaff && ViewRules.Heights != ViewRules.HeightRule.Fixed) pos.y = obj.transform.position.y;
            _addMapHeight = !measured;
            // an estimated position (bearing / ESM only, or with a contact ellipse) gets the yellow ring - Fair and Strict
            // (user 2026-12-17)
            _addRing = !precise && !truth;
            // a visual-only fix: solid and gliding, but its map spot still hops - no trail (user screenshot, Alvand)
            _addNoTrail = precise && !ranged && !truth;
            // strict fair: an ally is its model only - no label, symbol, vector, drop line, trail or end X (Contact.Bare;
            // user 2026-12-17)
            // (and what the game's own map has no sign for - bombs that only fall, rockets - is its model only in Fair too, user 2026-12-23)
            _addBare = ViewRules.NamesOnly ? OursOrAlly(obj) : NoSign(obj);
        }
        bool identified = own || v.Identified.Value;
        string name = null;
        if (identified && !own && v.Class.HasValue) name = ClassDisplayName(obj, v.Class.Value.Value);
        int before = _contacts.Count;
        Add(obj, pos, live, identified, own, own ? RelationsState.Friendly : v.CurrentRelationship(), speed, active, dt, name, estimated,
            heardNow, place);
        // a bearing track the view did not take (draw distance, filters): its fan keeps its own label after all
        if (!own && _contacts.Count == before && v.BearingFan != null && _lastFanAt >= 0 && _lastFanObj == obj) FanLabelBack(_lastFanAt, v, v.BearingFan);
        _lastFanAt = -1; _lastFanObj = null;
        NoAddMarks();
        if (place.State != 0) Imprecise.Add(obj);
        // where its stand-in is drawn (the map's spot), so beams from its radars start there too (Scene.SensorBeam)
        if (!own && _contacts.Count > before) DrawnShift[obj] = _contacts[_contacts.Count - 1].Pos - obj.transform.position;
    }

    /// <summary>Weapons your table does not hold: those at your aircraft, anti-air missiles, the rest of a salvo, and the bare models near the camera.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CollectAimed(PlottingTable table, Taskforce us, ObjectBase active, float dt)
    {
        // weapons going for one of your aircraft: the crew sees them coming even when the side has no track on them
        // (not in strict fair: only tracked weapons, as the game's map shows them)
        if (ViewRules.Undetected && (Plugin.ShowOtherWeapons.Value || Plugin.ShowWeaponsAtUs.Value) && Singleton<ObjectsManager>.InstanceExists())
        {
            Vector3 eye = _camera != null ? _camera.transform.position : (CameraManager.Main != null ? CameraManager.Main.transform.position : Vector3.zero);
            foreach (WeaponBase w in Singleton<ObjectsManager>.Instance._listOfAllWeapons)
            {
                if (w == null || w.IsDestroyed || w._launchTime <= 0.0 || w._taskforce == us) continue;
                if (table.VehicleForObject(w) != null) continue;
                // and every anti-air missile (air-to-air, surface-to-air at an aircraft or missile - not one in ground-attack mode), and
                // every missile of a group your table holds one member of (named if that one is identified)
                MissileGroup group = GroupOf(w);
                bool groupKnown = false, inGroup = group != null && _seenGroups.TryGetValue(group, out groupKnown);
                // (and a missile at the unit you follow - e.g. an anti-ship missile at your spectated ship: bare, below)
                if (AtOwnAircraft(w, us) || AntiAirShown(w) || inGroup || (w is Missile && AtSpectated(w)))
                {
                    bool named = !inGroup || AtOwnAircraft(w, us) || AntiAirShown(w) || groupKnown;
                    // a missile your side does not see, aimed at the unit you follow: model and guidance only (Contact.Bare,
                    // user 2026-12-07: missiles only, only those at the spectated unit)
                    // (every munition your side does not hold, since 2026-12-23, user: "should have model only when not detected, at least for munitions except torpedo" - before, those at your aircraft, anti-air
                    // missiles and the rest of a salvo had symbol, label and trail; a torpedo nobody hears is not shown at all)
                    _addBare = !(w is Torpedo);
                    // the map's fixed heights as for tracks (user 2026-12-17: a missile whose track came and went flipped between
                    // 5,000 ft and its real height, its trail zigzagging); the bare one keeps its real place (model + seeker)
                    Vector3 wpos = w.transform.position;
                    if (!_addBare)
                    {
                        bool measured = false;
                        wpos.y = DomainOf(w._type) == 1 && wpos.y > 0.02f ? DrawnHeight(w, false, out measured) : 0f;
                        _addMapHeight = !measured;
                    }
                    int had = _contacts.Count;
                    Add(w, wpos, true, named, false, us.RelationshipTo(w._taskforce), w.UnityVelocityVector, active, dt);
                    // (lines and beams end where it is drawn: the salvo's links ran to its real place, a point in the empty sea under its symbol, user 2026-12-23)
                    if (!_addBare && _contacts.Count > had) DrawnShift[w] = _contacts[_contacts.Count - 1].Pos - w.transform.position;
                    _addBare = _addMapHeight = false;
                    continue;
                }
                // an anti-ship / land-attack missile nobody tracks, close to the camera: its model only - no symbol, label, cones or end X
                // (not while the game hides unidentified things in 3D: then only what your side tracks is drawn)
                if (!HideActive && w is Missile && WeaponShown(w, false, us) && (w.transform.position - eye).sqrMagnitude <= NearbyModelUnits * NearbyModelUnits)
                    ModelOnly.Add((w, RelationColor(us.RelationshipTo(w._taskforce))));
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CollectCountermeasures(PlottingTable table, Taskforce us, ObjectBase active, float dt)
    {
        // countermeasures: chaff and noisemakers are not plotting-table tracks, so draw your own and those dropped by a unit your side
        // tracks (an enemy towed decoy only when the table holds it - added above)
        if (Layers.On(SensorViewLayers.Decoys) && Plugin.CountermeasuresBy.Any && Singleton<ObjectsManager>.InstanceExists())
        {
            List<ObjectBase> objs = Singleton<ObjectsManager>.Instance._listOfAllObjects;
            for (int i = 0; i < objs.Count; i++)
            {
                ObjectBase o = objs[i];
                if (!IsCountermeasureType(o) || o.IsDestroyed || !o.gameObject.activeInHierarchy) continue;
                if (table.VehicleForObject(o) != null) continue;
                bool mine = o._taskforce == us;
                if (!mine)
                {
                    if (o is Noisemaker nm && nm._isTowedDecoy) continue;
                    ObjectBase from = (o as WeaponBase)?._launchPlatform;
                    if (from == null || !Visible(from)) continue;
                }
                Add(o, o.transform.position, true, true, mine, mine ? RelationsState.Friendly : us.RelationshipTo(o._taskforce),
                    o.UnityVelocityVector, active, dt);
            }
        }
    }

    private static bool Wanted(ObjectBase.ObjectType t)
    {
        switch (t)
        {
            case ObjectBase.ObjectType.Chaff:
            case ObjectBase.ObjectType.Noisemaker:
            case ObjectBase.ObjectType.Decoy:
                return Layers.On(SensorViewLayers.Decoys) && Plugin.CountermeasuresBy.Any;
            case ObjectBase.ObjectType.Wakebubble:
                return Plugin.ShowWakeBubbles.Value;
            case ObjectBase.ObjectType.Other:
            case ObjectBase.ObjectType.Projectile:
            case ObjectBase.ObjectType.AI_Marker:
            case ObjectBase.ObjectType.Any:
                return false;
            default:
                return true;
        }
    }

    private const SensorSystem.SensorTypeSet AllSensors = (SensorSystem.SensorTypeSet)0x7FF;

    /// <summary>Label lines of this frame's contacts (Contact.LineStart / LineCount); colour alpha 0 = the contact's colour.</summary>
    internal static readonly LabelLines Lines = new LabelLines();

    /// <summary>When each unit was first seen destroyed (game seconds), so it can disappear DestroyedSeconds later.</summary>
    private static readonly Dictionary<ObjectBase, double> _deadSince = new Dictionary<ObjectBase, double>();

    private static bool GoneLongDead(ObjectBase obj)
    {
        if (Plugin.KeepDestroyed.Value) return false;   // (was Full mode) destroyed units stay until the game removes them
        float keep = Plugin.DestroyedHideSeconds.Value;
        double now = GameTime.missionElapsedTime;
        if (!_deadSince.TryGetValue(obj, out double since))
        {
            _deadSince[obj] = now;
            if (_deadSince.Count > 400) PruneDead();
            return false;
        }
        return keep > 0f && now - since > keep;
    }

    private static void PruneDead()
    {
        var gone = new List<ObjectBase>();
        foreach (var kv in _deadSince) if (kv.Key == null) gone.Add(kv.Key);
        foreach (ObjectBase k in gone) _deadSince.Remove(k);
    }

    /// <summary>A contact with a plain label (countermeasures, survivors, sonobuoys, mines): Line1 to Line4, each when set.</summary>
    /// <summary>A plain label (countermeasures, survivors, sonobuoys, mines): the values already in LF, laid out by its type's layout.</summary>
    /// <summary>Set around an Add: the contact is Bare (model and guidance only, no label lines).</summary>
    private static bool _addBare;
    /// <summary>Set around an Add of another side's track: its height is the map's fixed one (MapAirFeet / sea level), not a measured
    /// one - no altitude or depth on its label.</summary>
    private static bool _addMapHeight;
    /// <summary>Set around an Add: strict fair, an estimated position - the yellow ring round its symbol (Contact.Ring).</summary>
    private static bool _addRing;
    /// <summary>Set around an Add: no trail for this contact (Contact.NoTrail).</summary>
    private static bool _addNoTrail;
    /// <summary>The map gives no height: another side's track in the air is drawn this high (user 2026-12-17).</summary>
    internal static float MapAirFeet = 5000f;
    private static float MadeUp => MapAirFeet * 0.3048f / MetersPerUnit;

    /// <summary>The setting was changed: the trails of what is drawn at that height go up or down with it.</summary>
    internal static void SetUnknownHeight(float feet)
    {
        MapAirFeet = feet;
        foreach (var kv in _madeUp) if (kv.Value && kv.Key != null && DomainOf(kv.Key._type) == 1) Trails.Level(kv.Key, MadeUp);   // (a submarine's is on the surface)
    }

    private static readonly Dictionary<ObjectBase, float> _measured = new Dictionary<ObjectBase, float>();

    /// <summary>
    /// How high another side's aircraft or missile is drawn in the fair modes (user 2026-12-23: "seems like fake position is an issue"): at the height the game's own map prints for it, once a
    /// sensor of yours has measured it - with a fix moving along with it, as its place does -, or that of another missile of its salvo; the one you follow where its model is, at its real
    /// place; else MapAirFeet. Strict: always that. measured: not made up, its label may say it.
    /// </summary>
    private static float DrawnHeight(ObjectBase o, bool fix, out bool measured)
    {
        float h = HeightNow(o, fix, out measured);
        bool made = h == MadeUp;
        if (_madeUp.TryGetValue(o, out bool was) && was != made) Trails.Level(o, h);
        _madeUp[o] = made;
        return h;
    }

    private static readonly Dictionary<ObjectBase, bool> _madeUp = new Dictionary<ObjectBase, bool>();

    private static float HeightNow(ObjectBase o, bool fix, out bool measured)
    {
        measured = false;
        float madeUp = MadeUp;
        if (ViewRules.Heights == ViewRules.HeightRule.Fixed) return madeUp;
        if (ViewRules.Heights == ViewRules.HeightRule.True) { measured = true; return Mathf.Max(0.02f, o.transform.position.y); }
        if (Views.KnownHeight(o, out float h))
        {
            measured = true;
            if (fix && Plugin.SteadyContacts.Value) h = Mathf.Max(0.02f, o.transform.position.y);
            return _measured[o] = h;
        }
        if (o == Spectated && (Globals._playerTaskforce?.PlottingTable?.VehicleForObject(o)?.Identified.Value ?? false)) return Mathf.Max(0.02f, o.transform.position.y);
        if (_measured.TryGetValue(o, out h)) return h;   // (its track has gone: not back up to the made-up height)
        try { if (o is Missile m && SalvoHeight(m, out h)) return h; }
        catch (Exception e) { Plugin.LogOnce("salvo-height", e); }
        return madeUp;
    }

    /// <summary>The height known of another missile of its salvo.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool SalvoHeight(Missile m, out float h)
    {
        h = 0f;
        if (m._missileGroup != null)
            foreach (Missile other in m._missileGroup._members)
                if (other != null && other != m && !other.IsDestroyed && Views.KnownHeight(other, out h)) return true;
        return false;
    }

    /// <summary>A munition the game's map never shows, detected or not (MapUnitViewModel: MapVisualType.Invisible).</summary>
    private static bool NoSign(ObjectBase o)
    {
        if (o._type == ObjectBase.ObjectType.RBU || o._type == ObjectBase.ObjectType.AerialRocket) return true;
        return o is Bomb b && b._ap != null && b._ap._subType != Ammunition.Type.Sonobuoy && b._ap._subType != Ammunition.Type.Paratrooper
               && (b._seeker == null || b._seeker._guidanceType == AmmunitionParameters.GuidanceType.None);
    }

    /// <summary>This frame's Bare weapons (Contact.Bare): Scene draws no datalink line and no radio-command beam to them.</summary>
    internal static readonly HashSet<ObjectBase> Bare = new HashSet<ObjectBase>();

    private static void AddPlain(Contact c, string type)
    {
        c.LineStart = Lines.Count;
        c.Layout = Layouts.For(type, c.Obj);
        if (c.IsBuoy && LabelStyle.Now != LabelStyle.Mode.Classic && c.Layout?.Source == "Sensor View") { c.Layout = LabelStyle.Spacing; LabelStyle.Buoy(LF, Lines); }
        else c.Layout?.Render(LF, Lines);
        if (Lines.Count > c.LineStart) Extensions.Label(c.Obj, c.Obj is WeaponBase, c.Own || ViewRules.Systems, false, Lines, c.LineStart);
        if (!c.Own && StrictOutsider(c.Obj))
        {
            // strict fair: an outsider's sonobuoy, mine, survivors: the name only, nothing else (Contact.LabelOnly)
            bool hadLabel = Lines.Count > c.LineStart;
            if (hadLabel) Lines.RemoveRange(c.LineStart, Lines.Count - c.LineStart);
            if (hadLabel && !string.IsNullOrEmpty(c.Line1)) Lines.Add("name", (c.Line1, default));
            c.LabelOnly = true;
            c.HasAux = false;
            LabelOnly.Add(c.Obj);
        }
        c.LineCount = Lines.Count - c.LineStart;
        if (c.IsBuoy && !c.LabelOnly && Views.OwnStyle && Views.Style != LabelStyle.Mode.Classic)
        {
            c.MapStart = Lines.Count;
            c.MapLayout = LabelStyle.Spacing;
            LabelStyle.Over = Views.Style;
            try { LabelStyle.Buoy(LF, Lines); }
            finally { LabelStyle.Over = null; }
            c.MapCount = Lines.Count - c.MapStart;
        }
        _contacts.Add(c);
        if (c.Obj != null) Collected.Add(c.Obj);
    }

    /// <summary>One contact; an exception in one object only drops that object (bug list 2026-11-12 #4: it used to end Collect
    /// for every object after it, every frame).</summary>
    private static void Add(ObjectBase obj, Vector3 pos, bool live, bool identified, bool own, RelationsState rel, Vector3 vel,
                            ObjectBase active, float dt, string knownName = null, bool estimated = false,
                            SensorSystem.SensorTypeSet heard = AllSensors, TrackPlace place = default)
    {
        try { AddOne(obj, pos, live, identified, own, rel, vel, active, dt, knownName, estimated, heard, place); }
        catch (System.Exception e) { Plugin.LogOnce("collect-add", e); }
    }

    private static void AddOne(ObjectBase obj, Vector3 pos, bool live, bool identified, bool own, RelationsState rel, Vector3 vel,
                               ObjectBase active, float dt, string knownName, bool estimated,
                               SensorSystem.SensorTypeSet heard, TrackPlace place)
    {
        // launch transients (the game's short-lived marker for a heard / seen launch) are not drawn (user 2026-10-28)
        if (obj is LaunchTransient) return;
        WeaponBase weapon = obj as WeaponBase;
        bool isWeapon = weapon != null;
        // strict fair: not yours, not an identified ally or neutral - its name at the map's position, nothing else (Contact.LabelOnly)
        bool labelOnly = StrictOutsider(obj);
        if (IsCountermeasureType(obj))
        {
            if (labelOnly) return;   // another side's chaff, flares, decoys: the game's own effect only
            AddCountermeasure(obj, pos, live, own);
            return;
        }
        if (isWeapon && weapon._launchTime <= 0.0) return;
        if (weapon is Bomb bomb)
        {
            Ammunition.Type kind = BombKind(bomb);
            // drop tanks (Bomb subtype Fueltank) are not weapons for this view
            if (kind == Ammunition.Type.Fueltank) return;
            // ejected aircrew come down as a Bomb of subtype Paratrooper (all_pilot, usn_pilot_* ...): gray like the raft they become
            if (kind == Ammunition.Type.Paratrooper) { AddCrew(bomb, pos, vel, live, own, rel, place); return; }
            // the game models a sonobuoy as a Bomb with ammunition subtype Sonobuoy
            if (kind == Ammunition.Type.Sonobuoy) { AddBuoy(bomb, pos, live, identified, own, active, place); return; }
        }
        bool selected = obj == active;
        if (own && !isWeapon && !Plugin.ShowOwnUnits.Value && !selected)
        {
            if (!Views.Any) return;
            _onlyMaps.Add(obj);
        }
        // strict fair, spectating an outsider: no own or allied unit (their weapons stay)
        // (an addon's map is not centred on the outsider: it keeps them, the main view drops them after Collect)
        if (HideOurs && !Views.Any && !isWeapon && (own || Globals._playerTaskforce.RelationshipTo(obj._taskforce) == RelationsState.Friendly)) return;
        if (IsMineUnit(obj))
        {
            if (!Plugin.ShowMines.Value || obj.IsDestroyed || OutOfView(pos)) return;
            LF.Begin(obj, own || ViewRules.Systems);
            LF.Set("name", S.Mine.T);
            if (pos.y < -0.01f) Height(2, pos, false);
            AddPlain(new Contact
            {
                Pos = pos, Color = Style.Mine, Live = live, IsMine = true, Dim = place.Dim, Obj = obj, Own = own, Identified = identified,
                Domain = pos.y < -0.02f ? 2 : 0, Line1 = S.Mine.T,
            }, "mine");
            return;
        }

        int domain = DomainOf(obj._type);   // the game's own track kind (Track.FromObjectType), shown on its map for every track
        // a torpedo still in the air (dropped by an aircraft, under its parachute, off an ASROC) is drawn where it falls, not on the sea
        if (isWeapon && domain == 2 && pos.y > 0.02f) domain = 1;
        // other sides' surface tracks sit on the sea; a land unit sits on the ground (sea level put a hill-top site's symbol, label and model
        // under the hill): its own height where it is drawn at its real spot, else the ground height at the estimated spot
        if (!own && domain == 0)
        {
            // (fair modes: ground units too - the map gives no height, user 2026-12-17)
            if (!(obj is LandUnit) || Plugin.Fair) pos.y = 0f;
            else
            {
                Vector3 real = obj.transform.position;
                if (new Vector2(pos.x - real.x, pos.z - real.z).sqrMagnitude < 1e-6f) pos.y = real.y;
                else
                {
                    try { pos.y = Mathf.Max(0f, Terrain.HeightAt(pos)); }
                    catch (Exception e) { Plugin.LogOnce("land-height", e); pos.y = 0f; }
                }
            }
        }
        else if (!own && domain == 2 && pos.y > 0f) pos.y = 0f;
        bool dead = obj.IsDestroyed;
        if (dead && !isWeapon && GoneLongDead(obj)) return;

        Color color;
        bool raft = IsRaftUnit(obj);
        if (dead) color = Style.Destroyed;
        else if (raft) color = Style.Survivors;
        else if (own) color = Style.Own;
        else
        {
            switch (rel)
            {
                case RelationsState.Hostile: color = Style.Hostile; break;
                case RelationsState.Friendly: color = Style.Friendly; break;
                case RelationsState.Neutral: color = Style.Neutral; break;
                default: color = Style.Unknown; break;
            }
        }

        if (isWeapon)
        {
            try { Remember(weapon, pos, vel, color, own || place.State == 0); }
            catch (Exception e) { Plugin.LogOnce("remember", e); }
        }
        if (!selected)
        {
            if (isWeapon) { if (!WeaponShown(weapon, own, Globals._playerTaskforce)) return; }
            else if (!KindShown(obj, domain) || (!own && !SideShown(rel)))
            {
                if (!Views.Any) return;
                _onlyMaps.Add(obj);
            }
            if (OutOfView(pos)) return;
        }

        float knots = vel.magnitude * MetersPerUnit * 1.9438445f;
        string name = knownName;
        if (identified && string.IsNullOrEmpty(name))
        {
            name = obj.ClassNameShort;
            if (string.IsNullOrEmpty(name)) name = FallbackName(obj);
        }
        string line1 = identified ? name : UnidentifiedName(obj, domain);
        string plainName = line1;
        if (raft)
        {
            // the game puts downed aircrew in a single-seat raft (all_life_raft_single) and sailors in the larger ones
            string ini = obj._obp._objectIniName ?? "";
            line1 = ini.IndexOf("single", StringComparison.OrdinalIgnoreCase) >= 0 ? S.DownedPilot.T : S.Survivors.T;
        }
        bool insider = own || ViewRules.Systems;
        bool knows = insider || rel == RelationsState.Friendly;
        // relative speed (RTS): relative to the munition you follow when it is one (a missile, torpedo ...), else to the selected unit
        ObjectBase relRef = Spectated is WeaponBase followed && !followed.IsDestroyed ? Spectated : active;
        bool canRel = relRef != null && obj != relRef && !dead && obj != Spectated, hasRel = Plugin.ShowRadial.Value && canRel;
        Vector3 relVel = canRel ? vel - relRef.UnityVelocityVector : Vector3.zero;
        // closing on the reference = positive (no sign), opening = minus
        float opening = canRel && Vector3.Dot(relVel, pos - relRef.transform.position) > 0f ? -1f : 1f;
        // a munition whose seeker or launch failed (owner's knowledge): only its name (red, with the X below) and the speed row
        bool failed = isWeapon && insider && !dead && Malfunction(weapon);
        bool dumb = isWeapon && Scene.IsDumb(weapon) && !Scene.IsInertialMissile(weapon);
        bool cavitating = false;
        bool bare = _addBare;
        if (bare) Bare.Add(obj);
        if (labelOnly)
        {
            LabelOnly.Add(obj);
            // whatever of yours ends on it ends where its label is (Scene.LinkEnd)
            DrawnShift[obj] = pos - obj.transform.position;
        }

        // the label's lines, for the view in the world and - when a map writes in a style of its own - once more for the maps
        void Write(M.LabelMode detail, bool map, out int start, out int whole, out int shorter, out Layout layout)
        {
            // how much the label says (Unit labels / Weapon labels); Full without its statistics is the name
            bool namesOnly = !map && (detail == M.LabelMode.NamesOnly || (detail == M.LabelMode.Full && (isWeapon ? !M.FlightData.Value && !M.WeaponStatus.Value : !M.UnitStatus.Value)));
            const bool full = true;   // (the one-line form "Compact" went 2026-12-24)
            bool data = isWeapon && (map || !full || M.FlightData.Value), states = isWeapon && (map || !full || M.WeaponStatus.Value);
            bool relShown = LabelStyle.Now == LabelStyle.Mode.Classic ? hasRel : canRel && LabelStyle.Relative;   // (on the label; HasRel is for the picture)
            float relSign = relShown ? opening : 1f;

            // ---- the label's values by name (LabelFields); the layout (Layout.cs, user 2026-11-03) decides what shows where ----
            LF.Begin(obj, insider);
            LF.Set("name", raft ? line1 : plainName);
            bool rooted = obj is LandUnit && knots < 0.5f;   // (a site that stands still: "0 kts" and your own speed again as RTS say nothing)
            if (!rooted && (!isWeapon || data))   // ("Weapon data in labels" off: no speed either)
            {
                LF.Set("speed", $"{knots:F0}");
                LF.Set("speed_kmh", $"{knots * 1.852f:F0}");
            }
            if (relShown && !raft && !rooted)
            {
                float relKts = relVel.magnitude * MetersPerUnit * 1.9438445f;
                int relKn = Mathf.RoundToInt(relKts);
                string sign = relSign < 0f && relKn > 0 ? "-" : "";
                LF.Set("relspeed", sign + relKn);
                LF.Set("relspeed_kmh", sign + Mathf.RoundToInt(relKts * 1.852f));
            }
            if (!live) LF.Set("lost", S.Lost.T);
            else
            {
                try { if (DetectedBy(obj) is string by) LF.Set("detected", by); }
                catch (Exception e) { Plugin.LogOnce("label-detected", e); }
            }
            try { if (!own && live && !dead) LF.Set("reaction", Reaction.Of(obj, LabelStyle.Now == LabelStyle.Mode.Classic || LabelStyle.Now == LabelStyle.Mode.Labels)); }
            catch (Exception e) { Plugin.LogOnce("label-reaction", e); }
            LF.Flag("destroyed", dead, S.Destroyed);
            try { if (states && PhaseText(weapon) is string phase) LF.Set("phase", phase); }
            catch (Exception e) { Plugin.LogOnce("label-phase", e); }

            if (data)
            {
                try { FlightData(weapon); }
                catch (Exception e) { Plugin.LogOnce("label-flight", e); }
            }

            start = Lines.Count;
            string type;
            if (failed)
            {
                type = "failed";
                // which part failed, and the game's only cause for it (FailText) - the label used to say only "X name" while in flight
                LF.Set("failure", FailText(weapon).Trim());
            }
            else if (!isWeapon && !raft && full)
            {
                type = obj.IsAirUnit ? (obj is Helicopter ? "helicopter" : "aircraft") : obj is Submarine ? "submarine" : obj is Vessel ? "ship" : obj is LandUnit ? "ground" : "unit";
                // one stat per line: name, speed, noise, depth / altitude, then what your side detects it doing, in orange
                bool ship = obj._type == ObjectBase.ObjectType.Vessel || obj._type == ObjectBase.ObjectType.Submarine;
                bool onSonar = (heard & (SensorSystem.SensorTypeSet.ActiveIntercept | SensorSystem.SensorTypeSet.PassiveSonar)) != 0;
                // held over flicker; worked out first so the noise line can turn orange with it
                // (a radar, an eye or an ESM set tells nothing about sound: to-do 153, user 2026-12-23 "aircraft that detected ship is not supposed to know its noise")
                cavitating = !dead && Held(obj, 2, ship && CavitatesNow(obj) && (knows || (heard & SensorSystem.SensorTypeSet.PassiveSonar) != 0));
                bool pinging = !dead && Held(obj, 1, HullPinging(obj) && (knows || onSonar));
                // what it radiates, as the game puts it (SI units, DevModeUtils.LocalizedNumberConversion): your own units their full
                // transmit power while they radiate; anything else the signal your side's ESM receives from it, only while one does.
                // Held over flicker with its last value.
                double watts = 0.0;
                try { watts = obj._taskforce == Globals._playerTaskforce ? EmissionWatts(obj) : EsmSignal(obj); }
                catch (Exception e) { Plugin.LogOnce("label-emission", e); }
                bool emitting = watts > 0.0;
                if (emitting) _lastErp[obj] = watts;
                if (!dead && Held(obj, 0, emitting) && _lastErp.TryGetValue(obj, out double shownW)) LF.Set("emission", WattsText(shownW), Style.Alert);
                // noise, measured the way emission is: your own units the noise they make (getNoise, dB); anything else the level your
                // side's passive sonar hears from it (the map's "Noise: x db" on its fresh passive sonar track), only while one does.
                // Held over flicker with its last value.
                string noise = null;
                if (ship && !dead)
                {
                    bool heardNoise = false;
                    double db = 0.0;
                    if (obj._taskforce == Globals._playerTaskforce)
                    {
                        try { heardNoise = OwnNoise(obj, ref db); }
                        catch (Exception e) { Plugin.LogOnce("noise", e); }
                    }
                    else heardNoise = TrackSignal(obj, SensorSystem.SensorType.PassiveSonar, out db, 30f);
                    if (heardNoise) _lastNoise[obj] = db;
                    // (a quiet contact drifts in and out of sonar detection: its last level stays for the half minute TrackSignal allows a track, no longer - it did
                    // while anything held the contact, so a ship on radar alone kept telling its noise; to-do 153)
                    bool shown = Held(obj, 3, heardNoise);
                    if (!shown) _lastNoise.Remove(obj);
                    if (shown && _lastNoise.TryGetValue(obj, out double shownDb)) noise = $"{shownDb:F1}";
                }
                // a submarine with a mast up (periscope, radar, ESM or snorkel) can be seen: "Visible" after the emission; while
                // snorkelling its diesels run, so the noise turns orange too. Enemies in fair mode: only while your side sees it
                // (visual or radar) - a mast is what it sees then
                bool seenAbove = knows || (heard & (SensorSystem.SensorTypeSet.Visual | SensorSystem.SensorTypeSet.SearchRadar | SensorSystem.SensorTypeSet.FCR)) != 0;
                Submarine masted = !dead ? obj as Submarine : null;
                bool visible = false, snorkel = false;
                try { if (masted != null) Masts(masted, seenAbove, knows || onSonar || seenAbove, out visible, out snorkel); }
                catch (Exception e) { Plugin.LogOnce("label-masts", e); }
                LF.Set("noise", noise, cavitating || pinging || snorkel ? Style.Alert : default);
                LF.Flag("visible", visible, S.Visible, Style.Alert);
                if (domain == 2 && !_addMapHeight)   // (not at the map's made-up sea level: it would read "surfaced")
                {
                    float depthFt = -pos.y * MetersPerUnit * 3.28084f;
                    // a submarine (not a whale) on the surface: the game's own state, else within 5 ft of the surface - in red
                    bool surfaced = !dead && obj is Submarine sub && (SurfacedNow(sub) || depthFt <= 5f);
                    Color dc = surfaced ? Style.Surfaced : default;
                    LF.Set("depth", $"{(surfaced ? Mathf.Max(0f, depthFt) : depthFt):F0}", dc);
                    LF.Set("depth_m", $"{(surfaced ? Mathf.Max(0f, -pos.y * MetersPerUnit) : -pos.y * MetersPerUnit):F0}", dc);
                    LF.Flag("surfaced", surfaced, S.Surfaced, Style.Surfaced);
                }
                else if (domain == 1) Height(1, pos, false);
                // gun / CIWS damage an aircraft has taken (the game's GunDamageFraction, as for missiles): for whoever knows it
                if (insider && !dead && obj.IsAirUnit)
                {
                    float gunDamage = GunDamage(obj);
                    if (gunDamage > 0.01f) LF.Set("damage", $"{gunDamage * 100f:F0}", Style.Warning);
                }
                LF.Flag("activesonar", !dead && pinging, S.ActiveSonar, Style.Alert);
                LF.Flag("cavitating", !dead && cavitating, S.Cavitating, Style.Alert);
                // ExtendedGuidance: a missile seeker has this unit in its Doppler notch (your missile, or Show all units on)
                LF.Flag("notching", !dead && Truth.NotchingNow(obj), S.Notching, Style.Alert);
            }
            else if (weapon is Torpedo torp && full)
            {
                type = "torpedo";
                try { TorpedoFields(torp, pos, vel, insider, dead); }
                catch (Exception e) { Plugin.LogOnce("label-torpedo", e); }
            }
            // guided missiles, bombs and rockets (unguided munitions keep just their name)
            else if (weapon != null && full && (!Scene.IsDumb(weapon) || Scene.IsInertialMissile(weapon)) && !Explosions.NotAMunition(weapon)
                     && (weapon is Missile || ((weapon is Bomb || weapon is UnguidedRocket) && weapon._ap != null
                                               && weapon._ap._guidanceType != AmmunitionParameters.GuidanceType.None)))
            {
                type = weapon is Bomb ? "bomb" : weapon is UnguidedRocket ? "rocket" : "missile";
                try { MissileFields(weapon, pos, vel, insider, dead); }
                catch (Exception e) { Plugin.LogOnce("label-missile", e); }
            }
            else if (raft)
            {
                type = "survivors";
                Height(domain, pos, false);
            }
            else if (dumb)
            {
                // unguided munitions: just the name (their line on the view says the rest)
                type = "unguided";
            }
            else
            {
                // one stat per line off: name (with the flight stage) and one summary row
                type = "compact";
                Height(domain, pos, false);
                if (isWeapon)
                {
                    if (IsSpoofed(weapon)) LF.Set("spoofed", S.Spoofed.T);
                    else if (NoLinkShown(weapon)) LF.Set("nolink", NoLinkText(weapon));
                    if (insider && states) FlagFields(weapon);
                }
            }

            layout = Layouts.For(type, obj);
            bool styled = LabelStyle.Takes(type, layout);
            var of = new LabelStyle.Of { Obj = obj, Weapon = weapon, Type = type, Live = live, Dead = dead, Insider = insider, Failed = failed, States = states, Colour = color };
            if (styled) { layout = LabelStyle.Spacing; LabelStyle.Build(LF, Lines, of); }
            else layout?.Render(LF, Lines);

            // lines added or changed by mod extensions and [Rule:...] sections (Extensions.cs, Rules.cs) - on every label
            if (Lines.Count > start) Extensions.Label(obj, isWeapon, insider, failed, Lines, start);

            // a weapon whose seeker or launch failed (owner's knowledge): an X before its name and the whole label red
            if (failed && !styled && Lines.Count > start)
            {
                for (int k = start; k < Lines.Count; k++) Lines[k] = (k == start ? S.FailedMark.F(Lines[k].text) : Lines[k].text, Style.Warning);
            }

            if (namesOnly && Lines.Count > start)
            {
                Lines.RemoveRange(start, Lines.Count - start);
                if (!string.IsNullOrEmpty(line1)) Lines.Add("name", failed ? (S.FailedMark.F(line1), Style.Warning) : (line1, default(Color)));
            }
            if (bare && Lines.Count > start) Lines.RemoveRange(start, Lines.Count - start);   // no label at all
            if (labelOnly)
            {
                // strict fair: the name only (identified class, else the track number - as the map writes it), whatever the layout
                bool hadLabel = Lines.Count > start;
                if (hadLabel) Lines.RemoveRange(start, Lines.Count - start);
                if (hadLabel && !string.IsNullOrEmpty(line1)) Lines.Add("name", (line1, default));
            }
            whole = Lines.Count - start;
            if (whole > 0 && !labelOnly && (map || Views.Every || Plugin.EveryLabel.Value))
            {
                if (styled) LabelStyle.Short(LF, Lines, of);
                else Layouts.Named(isWeapon ? "shortweapon" : "short")?.Render(LF, Lines);
                for (int k = start + whole; k < Lines.Count && failed; k++) Lines[k] = (Lines[k].text, Style.Warning);
            }
            shorter = Lines.Count - start - whole;
        }

        // (a label that cannot be worked out is the name alone: the contact itself stays)
        void Label(M.LabelMode detail, bool map, out int start, out int whole, out int shorter, out Layout layout)
        {
            int at = Lines.Count;
            try { Write(detail, map, out start, out whole, out shorter, out layout); }
            catch (Exception e)
            {
                Plugin.LogOnce("label", e);
                if (Lines.Count > at) Lines.RemoveRange(at, Lines.Count - at);
                if (!bare && !string.IsNullOrEmpty(line1)) Lines.Add("name", (line1, default(Color)));
                start = at; whole = Lines.Count - at; shorter = 0; layout = null;
            }
        }

        int lineStart = Lines.Count, lineCount = 0, shortCount = 0, mapStart = 0, mapCount = 0, mapShort = 0;
        Layout lineLayout = null, mapLayout = null;
        // (only maps up: nobody reads the other one)
        if (On || !Views.OwnStyle || Views.Every) Label(isWeapon ? M.WeaponLabels.Value : M.UnitLabels.Value, false, out lineStart, out lineCount, out shortCount, out lineLayout);
        if (Views.OwnStyle)
        {
            LabelStyle.Over = Views.Style;
            try { Label(M.LabelMode.Full, true, out mapStart, out mapCount, out mapShort, out mapLayout); }
            finally { LabelStyle.Over = null; }
        }
        _contacts.Add(new Contact
        {
            ShortStart = lineStart + lineCount, ShortCount = shortCount,
            MapStart = mapStart, MapCount = mapCount, MapShort = mapShort, MapLayout = mapLayout,
            Pos = pos, Vel = vel, Color = color, Domain = domain, Own = own, Live = live, Identified = identified, Bare = bare, LabelOnly = labelOnly, Ring = _addRing, NoTrail = _addNoTrail,
            Selected = selected, IsWeapon = isWeapon, Line1 = bare ? null : line1, Name = line1, Obj = obj, Dead = dead, IsSurvivor = raft,
            Rel = own ? RelationsState.Friendly : rel,
            LineStart = lineStart, LineCount = lineCount, Cavitating = cavitating, Knows = knows, Heard = heard,
            RelVel = relVel, HasRel = hasRel, Layout = lineLayout,
            Place = place.State, Dim = place.Dim, 
        });
        Collected.Add(obj);
    }

    // The parts of AddOne, on their own for the same reason as Collect's (above CollectVehicle): a member the game no longer has costs its detail, not every contact.

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddCountermeasure(ObjectBase obj, Vector3 pos, bool live, bool own)
    {
        if (!Plugin.CountermeasuresBy.On(Cats.Of(obj)) || !(own ? Plugin.ShowOwnWeapons.Value : Plugin.ShowOtherWeapons.Value)) return;
        if (obj is Noisemaker towed && towed._isTowedDecoy)
        {
            if (!TowedDecoyOut(towed)) return;
            // drawn with its tow cable (an open pyramid at the cable end, labelled) wherever cables are drawn
            // the owner's own Beams switch, the one Scene uses for the cable (bug list 2026-11-12 #9 / #28: Ship-or-Sub dropped a
            // ship's decoy with Ship beams off and Sub beams on, and its cable was not drawn either)
            // (a ship's: its own Towed decoys switch, Scene.TowShown)
            if (towed._launchPlatform != null && Scene.TowShown(towed._launchPlatform, Scene.TowKind.Decoy))
            {
                if (ViewRules.Systems || own) return;
                // fair mode: an enemy towed decoy your side has detected is drawn with its cable too
                DetectedTowedDecoys.Add(towed);
                return;
            }
        }
        if (OutOfView(pos)) return;
        // chaff and flares: no label (to-do 123) - the contact stays, for the game's own effect (GameFx) and capture lines
        if (Scene.ChaffAsIs && Scene.KindOfCm(obj) == Scene.CmKind.Chaff)
        {
            _contacts.Add(new Contact
            {
                Pos = pos, Color = Style.Countermeasure, Live = live, IsCountermeasure = true, Obj = obj, Own = own,
                LineStart = Lines.Count, LineCount = 0, Domain = pos.y > 0.3f ? 1 : pos.y < -0.02f ? 2 : 0,
            });
            Collected.Add(obj);
            return;
        }
        string cmName = CountermeasureName(obj);
        try { cmName += CountermeasureState(obj, pos); }
        catch (Exception e) { Plugin.LogOnce("cm-state", e); }
        LF.Begin(obj, own || ViewRules.Systems);
        LF.Set("name", cmName);
        AddPlain(new Contact
        {
            Pos = pos, Color = Style.Countermeasure, Live = live, IsCountermeasure = true, Line1 = LookSettings.CountermeasureLabels.Of(Cats.Of(obj)) ? cmName : null, Obj = obj,
            Domain = pos.y > 0.3f ? 1 : pos.y < -0.02f ? 2 : 0,
        }, "countermeasure");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Ammunition.Type BombKindNow(Bomb b) => b._ap != null ? b._ap._subType : Ammunition.Type.Unknown;

    private static Ammunition.Type BombKind(Bomb b)
    {
        try { return BombKindNow(b); }
        catch (Exception e) { Plugin.LogOnce("bomb-kind", e); return Ammunition.Type.Unknown; }
    }

    /// <summary>Ejected aircrew and paratroopers under their parachutes.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddCrew(Bomb carried, Vector3 pos, Vector3 vel, bool live, bool own, RelationsState rel, TrackPlace place)
    {
        ObjectBase obj = carried;
        if (!Plugin.ShowSurvivors.Value || OutOfView(pos)) return;
        string file = carried._ap._ammunitionFileName ?? "";
        string who = (file.IndexOf("pilot", StringComparison.OrdinalIgnoreCase) >= 0 ? S.EjectedPilot : S.Paratrooper).T;
        LF.Begin(obj, own || ViewRules.Systems);
        LF.Set("name", who);
        AddPlain(new Contact
        {
            Pos = pos, Vel = vel, Color = Style.Survivors, Live = live, Obj = obj, Own = own, Identified = true, IsSurvivor = true, Dim = place.Dim,
            Rel = own ? RelationsState.Friendly : rel,
            Domain = pos.y > 0.02f ? 1 : 0, Line1 = who,
        }, "paratrooper");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float BuoyLife(Bomb buoy) => buoy.Deployed.Value ? buoy.RemainingLife.Value : buoy._ap._lifeTime;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddBuoy(Bomb buoy, Vector3 pos, bool live, bool identified, bool own, ObjectBase active, TrackPlace place)
    {
        ObjectBase obj = buoy;
        if (OutOfView(pos)) return;
        if (M.Sonobuoys.Value == M.BuoyMode.Off) { if (!Views.Any) return; _onlyMaps.Add(obj); }
        bool hasPhone = false;
        float passiveKm = 0f, activeKm = 0f;
        Vector3 phone = pos;
        foreach (SensorSystem s in buoy._sensors)
        {
            if (!(s is SensorSystemSonar)) continue;
            SonarParameters bsp = (s as SensorSystemSonar)._sonar?._sp;
            if (bsp != null)
            {
                passiveKm = Mathf.Max(passiveKm, bsp._passiveRangeInKm);
                activeKm = Mathf.Max(activeKm, bsp._activeRangeInKm);
            }
            phone = s.SensorPosition;
            hasPhone = true;
        }
        if (!own && !ViewRules.Systems) hasPhone = false;   // (another side's: its hydrophone is not known - no cable, user 2026-12-23, to-do 141: "just remove")
        bool falling = pos.y > 0.3f;
        string bname = buoy.ClassNameShort;
        // range (passive and active on one line, nm) and the time left (HH:MM) of your own buoys, or any in Everything mode
        string rangeLine = null, activeLine = null, lifeLine = null;
        if (own || ViewRules.Systems)
        {
            const float nmPerKm = 1f / 1.852f;
            rangeLine = passiveKm > 0f ? $"{passiveKm * nmPerKm:F1}" : null;
            activeLine = activeKm > 0f ? $"{activeKm * nmPerKm:F1}" : null;
            try
            {
                int lifeMin = Mathf.Max(0, (int)(BuoyLife(buoy) / 60f));
                lifeLine = $"{lifeMin / 60:00}:{lifeMin % 60:00}";
            }
            catch (Exception e) { Plugin.LogOnce("buoy-life", e); }
        }
        string layerSide = hasPhone && !falling && phone.y < 0f ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Scene.LayerSide(phone).Trim()) : "";
        string buoyName = string.IsNullOrEmpty(bname) ? S.Sonobuoy.T : bname;
        LF.Begin(obj, own || ViewRules.Systems);
        LF.Set("name", buoyName);
        LF.Flag("falling", falling, S.Falling);
        if (!falling) LF.Set("layer", layerSide);   // the hydrophone's side of the layer, nothing when there is no layer
        LF.Set("passive", rangeLine);
        LF.Set("active", activeLine);
        LF.Set("life", lifeLine);
        AddPlain(new Contact
        {
            Selected = obj == active,
            Pos = pos, Color = own ? Style.Own : Style.Buoy, Live = live, IsBuoy = true, Dim = place.Dim, Obj = obj, Own = own,
            Domain = falling ? 1 : 0, Identified = identified, HasAux = hasPhone && !falling && phone.y < pos.y - 0.01f, Aux = phone,
            Line1 = buoyName,
        }, "sonobuoy");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool RoleNow(ObjectBase o, ObjectBaseParameters.UnitRoles role) => o._obp != null && o._obp._unitRoles.Contains(role);

    private static bool IsMineUnit(ObjectBase o)
    {
        try { return RoleNow(o, ObjectBaseParameters.UnitRoles.SeaMine); }
        catch (Exception e) { Plugin.LogOnce("unit-role", e); return false; }
    }

    private static bool IsRaftUnit(ObjectBase o)
    {
        try { return RoleNow(o, ObjectBaseParameters.UnitRoles.LifeRaft); }
        catch (Exception e) { Plugin.LogOnce("unit-role", e); return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool MalfunctionNow(WeaponBase w) => w._seekerMalfunction.Value || w._launchMalfunction.Value;

    /// <summary>Its seeker or its launch failed.</summary>
    private static bool Malfunction(WeaponBase w)
    {
        try { return MalfunctionNow(w); }
        catch (Exception e) { Plugin.LogOnce("malfunction", e); return false; }
    }

    /// <summary>The label's time and distance flown.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FlightData(WeaponBase weapon)
    {
        // the game's own count since the launch; it keeps none for bombs: straight from where they were dropped (2026-12-22: it was added up here from
        // the first frame the view drew the weapon, with every jump of a fair-mode track - 0.9 nm shown for 1.4)
        float flown = weapon._traveledDistance;
        GeoPosition from = weapon._launchPosition;
        if (weapon is Bomb && (from._latitude != 0.0 || from._longitude != 0.0))   // (not in a saved game: a bomb loaded in the air has none)
            flown = Vector3.Distance(weapon.transform.position, from.ToUnity());
        float life = (float)(GameTime.missionElapsedTime - weapon._launchTime);
        LF.Set("flighttime", $"{life:F0}");
        LF.Set("flightdist", $"{flown / UnitsPerNm:F1}");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CavitatesGame(ObjectBase o) => o._isCavitating;

    private static bool CavitatesNow(ObjectBase o)
    {
        try { return CavitatesGame(o); }
        catch (Exception e) { Plugin.LogOnce("label-cavitation", e); return false; }
    }

    /// <summary>The noise a unit of yours makes (dB); false: none.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool OwnNoise(ObjectBase o, ref double db)
    {
        if (o._sensorData == null || !(o._sensorData._baseNoise >= 0f)) return false;
        db = o.getNoise();
        return db > 0.0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Masts(Submarine sub, bool seen, bool known, out bool visible, out bool snorkel)
    {
        visible = seen && sub.getRaisedMastsCount() > 0;
        snorkel = sub.isSnorkelMastOut() && known;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool SurfacedGame(Submarine s) => s.IsFullySurfaced;

    private static bool SurfacedNow(Submarine s)
    {
        try { return SurfacedGame(s); }
        catch (Exception e) { Plugin.LogOnce("label-surfaced", e); return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float GunDamageGame(ObjectBase o) => o.GunDamageFraction();

    private static float GunDamage(ObjectBase o)
    {
        try { return GunDamageGame(o); }
        catch (Exception e) { Plugin.LogOnce("label-damage", e); return 0f; }
    }


    /// <summary>The label values every label can show by name (Layout.cs).</summary>
    private static readonly LabelFields LF = new LabelFields();

    /// <summary>Altitude (domain 1, never below 0 when clampAir) or depth (domain 2) fields, in feet and metres.</summary>
    private static void Height(int domain, Vector3 pos, bool clampAir)
    {
        if (_addMapHeight) return;   // a made-up height (the map's fixed one): nothing to tell
        float m = pos.y * MetersPerUnit;
        if (domain == 1)
        {
            if (clampAir) m = Mathf.Max(0f, m);
            LF.Set("altitude", $"{m * 3.28084f:F0}");
            LF.Set("altitude_m", $"{m:F0}");
        }
        else if (domain == 2)
        {
            LF.Set("depth", $"{-m * 3.28084f:F0}");
            LF.Set("depth_m", $"{-m:F0}");
        }
    }

    private static string NoLinkText(WeaponBase w)
    {
        string why = Ends.LinkLossReason(w);
        return why == null ? S.NoLink.T : S.NoLinkWhy.F(why);
    }

    /// <summary>What only the owner knows (the compact label's flags): run left, set depth, damage, malfunctions, jamming, wire.</summary>
    private static void FlagFields(WeaponBase w)
    {
        if (w is Missile || w is Torpedo)
        {
            float run = Scene.RunLeft(w);
            if (run > 0f && w._remainingRangePercent < 100f) LF.Set("runleft", $"{run / UnitsPerNm:F1}");
        }
        if (w is Torpedo t && t.SearchDepth < 0f) LF.Set("setdepth", $"{-t.SearchDepth * MetersPerUnit * 3.28084f:F0}");
        if (w._isCiwsWreck) LF.Set("wrecked", S.Wrecked.T);
        else
        {
            float ciws = w.CiwsDamageFraction();
            if (ciws > 0.01f) LF.Set("damage", $"{ciws * 100f:F0}");
        }
        string fail = FailText(w).Trim();
        LF.Set("failure", fail);
        LF.Flag("jammed", w._jammed, S.Jammed);
        LF.Flag("onwire", w._onWire, S.GuideOnWire);
        LF.Flag("targetlost", w._targetLost, S.TargetLost);
    }

    /// <summary>Marks a label line drawn on after the previous one, on the same row (a second colour on one line).</summary>
    internal const char Inline = '\u0001';

    /// <summary>
    /// A torpedo's label, one stat per line: name, speed, depth, then for your own (or in Everything mode) the fuel left as run
    /// distance and the time to impact, and a line with the wire state (On Wire, or WIRE OUT in red) followed by the stage it is in
    /// and its flags.
    /// </summary>
    /// <summary>
    /// Missile label values: altitude; for your own missiles (or Everything mode) the time to impact, the flight stage with "seeker
    /// on", and how it is guided right now; problems in red (SPOOFED / DESTROYED for anyone who sees it, the rest owner's knowledge).
    /// </summary>
    private static void MissileFields(WeaponBase m, Vector3 pos, Vector3 vel, bool insider, bool dead)
    {
        Height(1, pos, true);
        if (insider && !dead)
        {
            float speed = vel.magnitude;
            // (no time to impact once the point is behind the missile - it has missed)
            if (speed > 1e-4f && StageReference(m, out Vector3 goal) && Vector3.Dot(goal - pos, vel) > 0f)
            {
                _lastEtaSeconds = (goal - pos).magnitude / speed;
                string eta = EtaText(_lastEtaSeconds);
                if (eta != null) LF.Set("impact", EtaReliable(m, _lastEtaSeconds) ? eta : S.EtaUnsure.T);
            }
            if (M.WeaponStatus.Value)
            {
                LF.Flag("seekeron", m._seeker != null && m._seeker.isActive() && m._ap._guidanceType != AmmunitionParameters.GuidanceType.None, S.SeekerOn);
                // with ExtendedGuidance: its own state (SARH track, ARH coast / notch (4s), Chaff track ...) - it decides the guidance
                if (ViewRules.Details && Truth.GuidanceState(m) is string eg) LF.Set("guidance", eg, Truth.GuidanceColour(m, eg));   // an addon's (e.g. ExtendedGuidance's)
                else if (NoLinkShown(m)) LF.Set("guidance", NoLinkText(m), Style.Warning);
                else if (GuidanceText(m, out bool wireOut) is string guide) LF.Set("guidance", guide, wireOut ? Style.Warning : default);
                LF.Flag("unknownguidance", Unknown.Of(m), S.GuideUnknown);   // to-do 76: the line below the status
            }
        }
        else LF.Remove("phase");   // the stage is the owner's knowledge here, as before
        LF.Flag("destroyed", dead, S.Destroyed, Style.Warning);
        LF.Flag("spoofed", IsSpoofed(m), S.Spoofed, Style.Warning);
        if (insider)
        {
            LF.Set("failure", FailText(m).Trim(), Style.Warning);
            LF.Flag("jammed", m._jammed, S.Jammed, Style.Warning);
            if (m._isCiwsWreck) LF.Set("wrecked", S.Wrecked.T, Style.Warning);
            else
            {
                float ciws = m.CiwsDamageFraction();
                if (ciws > 0.01f) LF.Set("damage", $"{ciws * 100f:F0}", Style.Warning);
            }
            LF.Flag("targetlost", m._targetLost, S.TargetLost, Style.Warning);
        }
    }

    /// <summary>
    /// The point the game measures a missile's stages to (Missile states): its intercept position, or for a semi-active missile at an
    /// air target the target itself; else its aim point.
    /// </summary>
    internal static bool StageReference(WeaponBase w, out Vector3 at)
    {
        ObjectBase target = w.CurrentIntendedTargetObject;
        // a guided bomb or rocket: its target, else its aim point
        if (!(w is Missile m))
        {
            if (target != null && !target.IsDestroyed)
            {
                at = target.transform.position;
                return true;
            }
            return Scene.AimPoint(w, out at);
        }
        if (target != null && !target.IsDestroyed && m._isTargetAirborne && m._seeker != null
            && m._seeker._guidanceType == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming)
        {
            at = target.transform.position;
            return true;
        }
        GeoPosition ip = m._targetInterceptPosition;
        if (!double.IsNaN(ip._latitude) && !(ip._latitude == 0.0 && ip._longitude == 0.0))
        {
            at = ip.ToUnity();
            return true;
        }
        return Scene.AimPoint(m, out at);
    }

    /// <summary>
    /// How the missile is guided now: once its seeker is on, by the seeker (semi-active radar = "illuminated", so the SA-N-6 with its
    /// datalink mid-course reads "illuminated" once its seeker is on); a wingman of a missile group "wingman"; before, by its mid-course
    /// link (datalink, radar command - the radar tracks the missile -, wire, or none = inertial).
    /// </summary>
    private static string GuidanceText(WeaponBase m, out bool wireOut)
    {
        wireOut = false;
        AmmunitionParameters ap = m._ap;
        if (ap == null) return null;
        // its own radar lock gone, homing on a jammer's (or emitter's) noise with its passive back-up
        if (HomeOnJam.Active(m, out _)) return ap._secondaryPassiveRadarGuidanceType == AmmunitionParameters.SecondaryPassiveRadarGuidanceType.Full ? S.GuideHomeOnEmitter.T : S.GuideHomeOnJam.T;
        if (m._seeker != null && m._seeker.isActive())
        {
            switch (m._seeker._guidanceType)
            {
                case AmmunitionParameters.GuidanceType.SemiActiveRadarHoming: return S.GuideIlluminated.T;
                case AmmunitionParameters.GuidanceType.ActiveRadarHoming: return S.GuideActiveRadar.T;
                case AmmunitionParameters.GuidanceType.IRHoming: return S.GuideInfrared.T;
                case AmmunitionParameters.GuidanceType.AntiRadiationHoming: return S.GuideAntiRadiation.T;
                case AmmunitionParameters.GuidanceType.LaserHoming: return S.GuideLaser.T;
                case AmmunitionParameters.GuidanceType.TVHoming: return S.GuideTv.T;
            }
        }
        // a wingman of a missile group flies off its leader, not off the launcher
        if (m is Missile mw && mw.GroupWingman.Value) return S.GuideWingman.T;
        var mcc = ap._midCourseCorrection;
        if (mcc == null || mcc.IsNone) return S.GuideInertial.T;
        if (mcc.IsWireGuided) { wireOut = !m._onWire; return m._onWire ? S.GuideOnWire.T : S.GuideWireOut.T; }
        // datalink / radar command, but the game is not guiding it from the launcher (yet): in the launch and first turn no guidance
        // line at all (the link starts after); out of a split group, or taking no outside guidance, it is inertial
        if ((mcc.IsDatalink || mcc.IsRadioCommand) && !Scene.GuidedFromLauncher(m))
        {
            var st = m._flightStage;
            bool launching = st == WeaponBase.FlightStage.Launch || st == WeaponBase.FlightStage.DropFromAircraft || st == WeaponBase.FlightStage.ToBearing;
            return launching && m._requiresExternalGuidance ? null : S.GuideInertial.T;
        }
        // radio command from an aircraft (Walleye II) is drawn and named as the datalink it really was
        if (mcc.IsRadioCommand) return m._guidingRadarSystem?._baseObject != null && m._guidingRadarSystem._baseObject.IsAirUnit ? S.GuideDatalink.T : S.GuideRadarCommand.T;
        if (mcc.IsDatalink) return S.GuideDatalink.T;
        // a mid-course type another mod added (to-do 76; e.g. Euromod's SATCOM without the Satellite addon): no text here, the
        // "unknownguidance" line below the status says so
        return null;
    }

    /// <summary>
    /// Torpedo label values: altitude (in the air) or depth, then for your own (or in Everything mode) the fuel left as run distance
    /// and the time to impact, the wire state (On Wire, or WIRE OUT in red), the stage it is in and its flags.
    /// </summary>
    private static void TorpedoFields(Torpedo t, Vector3 pos, Vector3 vel, bool insider, bool dead)
    {
        float ft = pos.y * MetersPerUnit * 3.28084f;
        if (ft > 1f) Height(1, pos, false);
        else Height(2, pos, false);
        if (!insider) LF.Remove("phase");   // the run stage (homing, reattack ...) is the owner's knowledge (2026-11-10: fair mode showed it)
        if (insider)
        {
            LF.Set("fuel", $"{Scene.RunLeft(t) / UnitsPerNm:F2}");
            LF.Set("fuel_km", $"{Scene.RunLeft(t) / UnitsPerNm * 1.852f:F2}");
            string eta = TimeToImpact(t, pos, vel);
            if (eta != null) LF.Set("impact", EtaReliable(t, _lastEtaSeconds) ? eta : S.EtaUnsure.T);
        }
        // its seeker already on while it still runs out to the aim point (a wire-guided torpedo switches it on near the aim point)
        bool runningOut = t._flightStage == WeaponBase.FlightStage.UnderwaterToBearing || t._flightStage == WeaponBase.FlightStage.UnderwaterToPosition
                          || t._flightStage == WeaponBase.FlightStage.UnderwaterToDepth || t._flightStage == WeaponBase.FlightStage.UnderwaterMovement;
        LF.Flag("seekeron", insider && runningOut && t._seeker != null && t._seeker.isActive() && t._ap._guidanceType != AmmunitionParameters.GuidanceType.None, S.SeekerOn);
        bool wired = t._ap?._midCourseCorrection != null && t._ap._midCourseCorrection.IsWireGuided;
        if (IsSpoofed(t)) LF.Set("spoofed", S.Spoofed.T);
        else if (!wired && NoLinkShown(t)) LF.Set("nolink", NoLinkText(t));
        if (insider)
        {
            LF.Set("failure", FailText(t).Trim());
            LF.Flag("jammed", t._jammed, S.Jammed);
            LF.Flag("targetlost", t._targetLost, S.TargetLost);
            if (wired) LF.Set("wire", t._onWire ? S.OnWire.T : S.WireOut.T, t._onWire ? default : Style.Warning);
        }
    }

    /// <summary>Time to reach the target (its commanded target, else the aim point) at the present speed, as "1h 2m 3s" without zero parts; null if none.</summary>
    private static float _lastEtaSeconds;
    /// <summary>The seconds behind the "impact" value set last (LabelStyle writes them as a clock).</summary>
    internal static float LastEta => _lastEtaSeconds;

    private sealed class EtaTrack
    {
        internal double LastTime;
        internal float Reference, Last, FallingFor;
    }

    private static readonly Dictionary<WeaponBase, EtaTrack> _etas = new Dictionary<WeaponBase, EtaTrack>();

    /// <summary>
    /// Whether the time to impact can be trusted: it should count down with the game clock. A reference counts down from the best
    /// value seen; while the estimate is more than max(10 s, 15 %) above it (the target turned away, the torpedo is chasing, a
    /// search leg), the label shows "-". Once the estimate has been counting down again for 10 game seconds, it is trusted from there.
    /// </summary>
    private static bool EtaReliable(WeaponBase t, float eta)
    {
        double now = GameTime.missionElapsedTime;
        if (!_etas.TryGetValue(t, out EtaTrack e))
        {
            _etas[t] = new EtaTrack { LastTime = now, Reference = eta, Last = eta };
            if (_etas.Count > 200) PruneEtas();
            return true;
        }
        float dt = (float)(now - e.LastTime);
        if (dt <= 0f) return eta <= e.Reference + Mathf.Max(10f, e.Reference * 0.15f);
        e.LastTime = now;
        e.Reference = Mathf.Max(0f, e.Reference - dt);
        // counting down (or holding within a fraction of a second) keeps the run going; rising resets it
        e.FallingFor = eta <= e.Last + 0.25f * dt + 0.01f ? e.FallingFor + dt : 0f;
        e.Last = eta;
        if (eta < e.Reference || e.FallingFor >= 10f) e.Reference = eta;
        return eta <= e.Reference + Mathf.Max(10f, e.Reference * 0.15f);
    }

    private static void PruneEtas()
    {
        var gone = new List<WeaponBase>();
        foreach (var kv in _etas) if (kv.Key == null || kv.Key.IsDestroyed) gone.Add(kv.Key);
        foreach (WeaponBase t in gone) _etas.Remove(t);
    }

    private static string TimeToImpact(Torpedo t, Vector3 pos, Vector3 vel)
    {
        float speed = vel.magnitude;
        if (speed < 1e-4f) return null;
        ObjectBase target = t.CurrentIntendedTargetObject;
        if (target is WakeBubble bubble) target = bubble._launchPlatform;
        Vector3 goal;
        if (target != null && !target.IsDestroyed) goal = target.transform.position;
        else if (!Scene.AimPoint(t, out goal)) return null;
        _lastEtaSeconds = (goal - pos).magnitude / speed;
        return EtaText(_lastEtaSeconds);
    }

    private static string EtaText(float seconds)
    {
        int secs = Mathf.RoundToInt(seconds);
        if (secs < 1) return null;
        int h = secs / 3600, m = secs / 60 % 60, s = secs % 60;
        string text = "";
        if (h > 0) text += S.EtaHours.F(h) + " ";
        if (m > 0) text += S.EtaMinutes.F(m) + " ";
        if (s > 0) text += S.EtaSeconds.F(s);
        return text.Trim();
    }

    /// <summary>
    /// The sensor kinds that have a fresh track on this unit right now (the vehicle's track buffer, each track within its MaxAge, as
    /// Vehicle.HasFreshPrecisePositionTrack checks). The game's Vehicle.DetectingSensors is only overwritten when something detects
    /// the unit, so it keeps an old ESM or sonar contact after it ended. precise = a fresh range and bearing from a sensor other than
    /// passive sonar, sonar intercept or ESM (the game's own test for "no error ellipse needed").
    /// </summary>
    private static SensorSystem.SensorTypeSet FreshSensors(Vehicle v, out bool precise, out bool ranged)
    {
        // Aggregate sensor names are safe to display on failure, but cannot establish a fresh fix.
        precise = ranged = false;
        try
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return v.DetectingSensors;
            Unity.Entities.EntityManager em = world.EntityManager;
            bool preciseFix = false, rangedFix = false;
            if (v.Entity == Unity.Entities.Entity.Null || !em.Exists(v.Entity) || !em.HasBuffer<TrackBufferElement>(v.Entity)) return 0;
            SensorSystem.SensorTypeSet set = 0;
            float now = (float)GameTime.missionSessionTime;
            foreach (TrackBufferElement item in em.GetBuffer<TrackBufferElement>(v.Entity))
            {
                Unity.Entities.Entity track = item.Track;
                if (track == Unity.Entities.Entity.Null || !em.HasComponent<TrackComponent>(track)) continue;
                TrackComponent tc = em.GetComponentData<TrackComponent>(track);
                if (now - tc.Epoch.ToLive() > tc.MaxAge) continue;
                set |= SensorSystem.SensorSetForSensor(tc.SensorType);
                // seen with the eye: as good as a fix, though the track carries no range (user 2026-12-17: "V should be precise")
                if (tc.SensorType == SensorSystem.SensorType.Visual) preciseFix = true;
                else if (tc.SensorType != SensorSystem.SensorType.PassiveSonar && tc.SensorType != SensorSystem.SensorType.ActiveIntercept
                         && tc.SensorType != SensorSystem.SensorType.ESM && em.HasComponent<TrackRangeInMeters>(track)) rangedFix = true;
                if (tc.SensorType != SensorSystem.SensorType.PassiveSonar && tc.SensorType != SensorSystem.SensorType.ActiveIntercept
                    && tc.SensorType != SensorSystem.SensorType.ESM && em.HasComponent<TrackBearing>(track) && em.HasComponent<TrackRangeInMeters>(track))
                    preciseFix = true;
            }
            precise = preciseFix;
            ranged = rangedFix;
            return set;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("fresh-sensors", e);
            return v.DetectingSensors;
        }
    }

    /// <summary>
    /// The unit radiates what ESM picks up, by the game's own rule (RadarCalculator.getSignalStrength): a radar that can work and is
    /// transmitting (_radar._isActive, or guiding a missile; a fire-control radar only while guiding), or a jammer jamming (offensive
    /// jamming switched on, or self-screening against a weapon it is working on). A radar merely powered (IsOn) does not count.
    /// </summary>
    /// <summary>
    /// The strongest signal your side's ESM receives from the unit right now (IncomingSignalData._incomingSignalValue, watts, on its
    /// fresh ESM tracks in your plotting table - what the map shows as the contact's second line); 0 when no ESM hears it.
    /// </summary>
    private static double EsmSignal(ObjectBase obj) => TrackSignal(obj, SensorSystem.SensorType.ESM, out double w) ? w : 0.0;

    /// <summary>
    /// The strongest IncomingSignalData._incomingSignalValue on the unit's fresh tracks of one sensor type in your plotting table
    /// (what the map shows as the contact's second line): ESM in watts, passive sonar in dB ("Noise: x db"). False when no fresh
    /// track of that type holds it.
    /// </summary>
    private static readonly HarmonyLib.AccessTools.FieldRef<Vehicle, Unity.Entities.Entity> _bestTrackOf = Reflect.Field<Vehicle, Unity.Entities.Entity>("_bestTrack");

    private static bool TrackSignal(ObjectBase obj, SensorSystem.SensorType type, out double value, float minAge = 0f)
    {
        value = 0.0;
        Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(obj);
        if (v == null) return false;
        try
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;
            Unity.Entities.EntityManager em = world.EntityManager;
            if (v.Entity == Unity.Entities.Entity.Null || !em.Exists(v.Entity) || !em.HasBuffer<TrackBufferElement>(v.Entity)) return false;
            bool found = false;
            double best = double.MinValue;
            float now = (float)GameTime.missionSessionTime;
            foreach (TrackBufferElement item in em.GetBuffer<TrackBufferElement>(v.Entity))
            {
                Unity.Entities.Entity track = item.Track;
                if (track == Unity.Entities.Entity.Null || !em.HasComponent<TrackComponent>(track) || !em.HasComponent<IncomingSignalData>(track)) continue;
                TrackComponent tc = em.GetComponentData<TrackComponent>(track);
                if (tc.SensorType != type || now - tc.Epoch.ToLive() > Mathf.Max(tc.MaxAge, minAge)) continue;
                double w = em.GetComponentData<IncomingSignalData>(track)._incomingSignalValue;
                if (!found || w > best) best = w;
                found = true;
            }
            // a quiet contact's sonar track goes stale between sonar updates: the map keeps showing the level of the vehicle's best
            // track, so use that while the contact is still held
            if (!found && minAge > 0f && !v.IsDormant.Value && _bestTrackOf != null)
            {
                Unity.Entities.Entity bt = _bestTrackOf(v);
                if (bt != Unity.Entities.Entity.Null && em.Exists(bt) && em.HasComponent<IncomingSignalData>(bt))
                {
                    IncomingSignalData d = em.GetComponentData<IncomingSignalData>(bt);
                    if (d._sensorType == type) { best = d._incomingSignalValue; found = true; }
                }
            }
            if (found) value = best;
            return found;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("track-signal-" + type, e);
            return false;
        }
    }

    /// <summary>Watts with the game's SI prefixes and its own unit text (pW ... TW).</summary>
    private static string WattsText(double w)
    {
        try
        {
            string unit = Singleton<LanguageResourceHandler>.Instance.getText("MeasurmentUnits", "Watts");
            return DevModeUtils.LocalizedNumberConversion(w, string.IsNullOrEmpty(unit) || unit.Contains("MISSING") ? "W" : unit);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("watts", e);
            return $"{w:G3} W";
        }
    }

    private static readonly Dictionary<ObjectBase, double> _lastErp = new Dictionary<ObjectBase, double>();
    private static readonly Dictionary<ObjectBase, double> _lastNoise = new Dictionary<ObjectBase, double>();

    /// <summary>
    /// The full power the unit transmits by the rule below: the strongest transmitting radar's or jamming jammer's PeakPower (kW, as
    /// watts); 0 when nothing radiates (a radiating system without a power figure counts as 1 W).
    /// </summary>
    internal static double EmissionWatts(ObjectBase obj)
    {
        var obp = obj._obp;
        if (obp == null) return 0.0;
        double best = 0.0;
        bool any = false;
        foreach (SensorSystem s in obp._sensorSystems)
        {
            if (s == null || !s.CanProduceContacts) continue;
            if (s is SensorSystemRadar r && r._radar != null)
            {
                bool targeting = r._type == SensorSystemRadar.RadarType.Targeting;
                if (!(targeting ? r._isGuiding : (r._radar._isActive || r._isGuiding))) continue;
                any = true;
                var rp = r._radar._rp;
                if (rp != null) best = Math.Max(best, rp._peakPower * 1000.0);
            }
            else if (s is SensorSystemECM e && e._ecm?._ep != null)
            {
                var ep = e._ecm._ep;
                bool offensive = (ep._type == ECMParameters.ECMType.Offensive || ep._type == ECMParameters.ECMType.Universal) && e.Jams.Value;
                if (!(offensive || (e._ecm._jammedWeapons != null && e._ecm._jammedWeapons.Count > 0))) continue;
                any = true;
                best = Math.Max(best, Math.Max(ep._peakPower, ep._noiseJamPower) * 1000.0);
            }
        }
        if (!any) return 0.0;
        if (_lastErp.Count > 2000) _lastErp.Clear();
        if (_lastNoise.Count > 2000) _lastNoise.Clear();
        return Math.Max(best, 1.0);
    }

    /// <summary>
    /// Orange lines are held for a moment after they were last true, so a state that flickers (speed hovering at the cavitation
    /// onset, a sonar contact coming and going between updates) does not blink: 3 real seconds or 6 game seconds, whichever is longer.
    /// </summary>
    private static readonly Dictionary<(ObjectBase, int), (float real, double game)> _held = new Dictionary<(ObjectBase, int), (float, double)>();

    private static bool Held(ObjectBase obj, int kind, bool now)
    {
        var key = (obj, kind);
        if (now)
        {
            _held[key] = (Time.unscaledTime, GameTime.missionElapsedTime);
            if (_held.Count > 2000) _held.Clear();
            return true;
        }
        if (!_held.TryGetValue(key, out var t)) return false;
        if (Time.unscaledTime - t.real < 3f || GameTime.missionElapsedTime - t.game < 6.0) return true;
        _held.Remove(key);
        return false;
    }

    /// <summary>
    /// The unit's own active sonar is pinging, as the game counts it (Sonar.ActivePingNoiseSL): a hull sonar, or a helicopter's
    /// dipping sonar (a towed sonar). A ship's VDS has its own line at the VDS.
    /// </summary>
    internal static bool HullPinging(ObjectBase obj)
    {
        var obp = obj._obp;
        if (obp == null || !obj.IsActiveSonarsOn.Value) return false;
        foreach (SensorSystemSonar s in obp._activeSonarSystems)
            if (s != null && s._sonar != null && s._sonar.IsActive.Value && s.CanProduceContacts) return true;
        foreach (SensorSystemSonar s in obp._towedSonarSystems)
            if (s?._sonar?._sp != null && s._sonar._sp._type == SonarParameters.SonarType.DippingSonar && TowedPinging(s, obj)) return true;
        return false;
    }

    /// <summary>A towed sonar (VDS, towed array that can transmit) of this unit is pinging.</summary>
    internal static bool TowedPinging(SensorSystemSonar s, ObjectBase owner)
    {
        return s != null && owner != null && owner.IsActiveSonarsOn.Value && s.IsActiveSensor && s._sonar != null && s._sonar.IsActive.Value
               && s.CanProduceContacts;
    }

    /// <summary>The flight stage the game has the weapon in (WeaponBase.FlightStage), in a few words.</summary>
    internal static string PhaseText(WeaponBase w)
    {
        if (Scene.IsDecoyTorpedo(w))
        {
            switch (w._flightStage)
            {
                case WeaponBase.FlightStage.EnterSearchMode:
                case WeaponBase.FlightStage.TerminalApproach:
                case WeaponBase.FlightStage.Reattack:
                case WeaponBase.FlightStage.ReattackCircle: return S.PhaseDecoyRun.T;
            }
        }
        if (w is Torpedo && w._ap != null && w._ap._reattackMode != AmmunitionParameters.ReattackMode.Circle
            && (w._flightStage == WeaponBase.FlightStage.Reattack || w._flightStage == WeaponBase.FlightStage.ReattackCircle))
            return S.PhaseReattackStraight.T;
        switch (w._flightStage)
        {
            case WeaponBase.FlightStage.DropFromAircraft: return S.PhaseDrop.T;
            case WeaponBase.FlightStage.Launch:
            case WeaponBase.FlightStage.UnderwaterLaunch:
            case WeaponBase.FlightStage.AboveWaterLaunch:
            case WeaponBase.FlightStage.AircraftDropLaunch: return S.PhaseLaunch.T;
            case WeaponBase.FlightStage.SurfaceWaterEntry:
            case WeaponBase.FlightStage.TorpedoWaterEntry: return S.PhaseWaterEntry.T;
            case WeaponBase.FlightStage.GoToSurface: return S.PhaseSurfacing.T;
            case WeaponBase.FlightStage.ToBearing: return S.PhaseTurning.T;
            case WeaponBase.FlightStage.MaintainHeight: return S.PhaseCruise.T;
            case WeaponBase.FlightStage.MoveToLoftAlt:
            case WeaponBase.FlightStage.MaintainLoftAlt: return S.PhaseLoft.T;
            case WeaponBase.FlightStage.MoveToSeaSkimming:
            case WeaponBase.FlightStage.MaintainSeaSkimming:
                // (the game's "sea-skim" leg is a plain cruise height for some: SS-N-3 12,000 ft, AS-2 3,000 ft)
                return Scene.HighSkimLeg(w._ap) ? S.PhaseCruise.T : S.PhaseSeaSkim.T;
            case WeaponBase.FlightStage.MoveToFinalFlightAlt:
            case WeaponBase.FlightStage.MaintainFinalFlightAlt: return S.PhaseFinalAlt.T;
            case WeaponBase.FlightStage.AlignSensorToTarget: return S.PhaseAligning.T;
            case WeaponBase.FlightStage.TerminalApproach:
                if (w is Missile m && m._poppingUp) return S.PhasePopUp.T;
                // a torpedo in terminal approach without an echo (search mode None) runs straight on looking: not homing yet
                if (w is Torpedo tt && !IsWakeHomer(tt) && tt.CurrentStrongestTargetEcho == null) return S.PhaseSearching.T;
                return w is Torpedo ? S.PhaseHoming.T : S.PhaseTerminal.T;
            case WeaponBase.FlightStage.SelfDestruct: return S.PhaseSelfDestruct.T;
            case WeaponBase.FlightStage.Debris: return S.PhaseDebris.T;
            case WeaponBase.FlightStage.TorpedoAboveWaterPhase: return S.PhaseAirPhase.T;
            case WeaponBase.FlightStage.ASROCFlight: return S.PhaseFlight.T;
            case WeaponBase.FlightStage.ASROCSeparation: return S.PhaseSeparation.T;
            case WeaponBase.FlightStage.TorpedoDropping:
            case WeaponBase.FlightStage.TorpedoParachuteEject:
            case WeaponBase.FlightStage.TorpedoParachuteDropping: return S.PhaseParachute.T;
            case WeaponBase.FlightStage.UnderwaterToBearing:
            case WeaponBase.FlightStage.UnderwaterToPosition:
            case WeaponBase.FlightStage.UnderwaterToDepth:
            case WeaponBase.FlightStage.UnderwaterMovement: return S.PhaseCruising.T;
            case WeaponBase.FlightStage.EnterSearchMode: return S.PhaseEnable.T;
            case WeaponBase.FlightStage.EnterSpiralSearch:
            case WeaponBase.FlightStage.SpiralSearchDown:
            case WeaponBase.FlightStage.SpiralSearchUp: return S.PhaseSpiral.T;
            case WeaponBase.FlightStage.EnterSnakeSearch:
            case WeaponBase.FlightStage.PerformSnakeSearch: return S.PhaseSnake.T;
            case WeaponBase.FlightStage.EnterCircleSearch:
            case WeaponBase.FlightStage.PerformCircleSearch: return S.PhaseCircle.T;
            case WeaponBase.FlightStage.EnterLadderSearch:
            case WeaponBase.FlightStage.PerformLadderSearch: return S.PhaseLadder.T;
            case WeaponBase.FlightStage.Reattack:
            case WeaponBase.FlightStage.ReattackCircle: return S.PhaseReattack.T;
            case WeaponBase.FlightStage.GuidedByWire: return S.PhaseWireGuided.T;
            default: return null;
        }
    }

    /// <summary>
    /// The weapon has lost a link it still needs. The game raises ConnectionLost in many cases that are not a lost link: a failed
    /// seeker, a missile-group wingman (it follows the leader), a weapon that never takes guidance from outside, a missile handed
    /// over to its own active seeker (LocalTerminalOnly, radio command finishing on its own radar / infra-red). Same order as the
    /// game's own weapon panel (ObjectMissileControlViewModel.GetState): malfunction, needs guidance, wingman, connection.
    /// </summary>

    // NO LINK on a label only once the link has been lost for a moment: the game drops and restores it for a frame or two (radar
    // checks, channel hand-overs), which made the red NO LINK flash
    internal static double NoLinkGraceSeconds = 2.0;
    private static readonly Dictionary<WeaponBase, double> _noLinkSince = new Dictionary<WeaponBase, double>();

    internal static bool NoLinkShown(WeaponBase w)
    {
        if (!NoLink(w)) { _noLinkSince.Remove(w); return false; }
        double now = GameTime.missionElapsedTime;
        if (!_noLinkSince.TryGetValue(w, out double since))
        {
            if (_noLinkSince.Count > 400)
            {
                // drop the gone weapons first; clearing all restarted every live weapon's grace (bug list 2026-11-12 #10)
                var gone = new List<WeaponBase>();
                foreach (WeaponBase k in _noLinkSince.Keys) if (k == null || k.IsDestroyed) gone.Add(k);
                foreach (WeaponBase k in gone) _noLinkSince.Remove(k);
                if (_noLinkSince.Count > 400) _noLinkSince.Clear();
            }
            _noLinkSince[w] = since = now;
        }
        return now - since >= NoLinkGraceSeconds;
    }

    /// <summary>The game's Weapon failures option: its own missile panel shows a malfunction only with it on (GetState).</summary>
    private static bool FailuresOn
    {
        get
        {
            try { return Singleton<OptionsManager>.Instance.WeaponFailuresEnabled; }
            catch (System.Exception e) { Plugin.NoteOnce("weapon-failures", e); return true; }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool FollowsNow(Missile m) => m._inMissileGroup && m._missileGroup != null && m._missileGroup._leader != m;

    /// <summary>In a salvo group, and not its leader.</summary>
    private static bool Follows(Missile m)
    {
        try { return FollowsNow(m); }
        catch (Exception e) { Plugin.LogOnce("missile-group", e); return false; }
    }

    internal static bool NoLink(WeaponBase w)
    {
        if (w == null || !w.ConnectionLost.Value) return false;
        if (FailuresOn && (w._launchMalfunction.Value || w._seekerMalfunction.Value)) return false;
        AmmunitionParameters ap = w._ap;
        if (ap == null || !ap._requiresGuidance) return false;
        if (w is Missile m && (m.GroupWingman.Value || Follows(m))) return false;
        SeekerBase sk = w._seeker;
        if (sk != null && sk.isActive())
        {
            var g = sk._guidanceType;
            if (g != AmmunitionParameters.GuidanceType.None && g != AmmunitionParameters.GuidanceType.SemiActiveRadarHoming
                && g != AmmunitionParameters.GuidanceType.LaserHoming) return false;
        }
        return true;
    }

    /// <summary>
    /// Which of your side's sensor kinds hold the contact, as the game's map writes it (SensorSystem.MakeSourceDescription of
    /// Vehicle.DetectingSensors: V visual, R radar, S sonar, E ESM, M MAD, Ars, Tvs, joined by "/"); null for your own units and
    /// for anything your plotting table does not hold.
    /// </summary>
    internal static string DetectedBy(ObjectBase obj)
    {
        if (obj == null || obj._taskforce == Globals._playerTaskforce) return null;
        try
        {
            Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(obj);
            if (v == null) return null;
            string d = SensorSystem.MakeSourceDescription(v.DetectingSensors);
            return string.IsNullOrEmpty(d) ? null : d;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("detected-by", e);
            return null;
        }
    }

    /// <summary>
    /// A munition's malfunction (the game's only cause is a random roll against the reliability in its data - not shown, user
    /// 2026-11-01; notes 201). Every label uses this one text (2026-11-01, user: some showed the failure, some only a red X).
    /// </summary>
    internal static string FailText(WeaponBase w)
    {
        if (ReferenceEquals(w, null) || !FailuresOn) return "";
        string s = "";
        if (w._launchMalfunction.Value) s += "  " + S.LaunchFail.T;
        if (w._seekerMalfunction.Value) s += "  " + S.SeekerFail.T;
        return s;
    }

    /// <summary>
    /// A name for an object with no class name. A launch transient (the game's marker for a heard / seen launch, named
    /// "[id=47] SS-N-22 Launch Transient" by LaunchTransient.Init) is "SS-N-22 launch transient"; anything else is its object name
    /// without the game's leading "[id=N]" / "[N]" tag.
    /// </summary>
    private static string FallbackName(ObjectBase obj)
    {
        if (obj is LaunchTransient lt && lt._masterObject != null && !string.IsNullOrEmpty(lt._masterObject.ClassNameShort))
            return S.LaunchTransient.F(lt._masterObject.ClassNameShort);
        string n = obj.gameObject.name ?? "";
        if (n.StartsWith("[", StringComparison.Ordinal))
        {
            int close = n.IndexOf(']');
            if (close > 0 && close + 1 < n.Length) n = n.Substring(close + 1).TrimStart();
        }
        return n;
    }

    private static string CountermeasureName(ObjectBase o)
    {
        if (o is Noisemaker n && n._isTowedDecoy)
        {
            string name = o.ClassNameShort;
            return S.TowedDecoy.T + (string.IsNullOrEmpty(name) ? "" : " " + name);
        }
        switch (o._type)
        {
            case ObjectBase.ObjectType.Chaff: return Scene.KindOfCm(o) == Scene.CmKind.PoweredDecoy ? S.PoweredDecoy.T : S.Chaff.T;
            case ObjectBase.ObjectType.Decoy: return S.Decoy.T;
            default: return S.Noisemaker.T;
        }
    }

    /// <summary>
    /// After a countermeasure's name (to-do 65): chaff "  34 s" (life left: ExtendedGuidance's model or the game's
    /// DefensiveEffectTime), a noisemaker / sea decoy under water its depth.
    /// </summary>
    private static string CountermeasureState(ObjectBase obj, Vector3 pos)
    {
        switch (Scene.KindOfCm(obj))
        {
            case Scene.CmKind.Chaff:
                if (!(obj is WeaponBase w)) return "";
                Scene.ChaffLife(w, 0f, out _, out _, out float left, out _);
                return left >= 0f ? "  " + S.CmSecondsLeft.F(Mathf.CeilToInt(left)) : "";
            case Scene.CmKind.Noisemaker:
            case Scene.CmKind.SeaDecoy:
                return pos.y < -0.02f ? "  " + S.CmDepth.F(Mathf.RoundToInt(-pos.y * (float)MetersPerUnit * 3.28084f)) : "";
            default:
                return "";
        }
    }

    // ---- wakes ----------------------------------------------------------------------------------------------

    /// <summary>Wake bubbles of this frame, per ship that dropped them.</summary>
    internal static readonly Dictionary<ObjectBase, List<Vector3>> Wakes = new Dictionary<ObjectBase, List<Vector3>>();

    /// <summary>The unit or weapon the camera follows this frame.</summary>
    internal static ObjectBase Spectated;

    /// <summary>
    /// The class name for what your side classified a contact as (the plotting table holds the class's ini name, e.g. wp_bpk_udaloy):
    /// the unit's own short class name when the class is right (as in the cheat view), else the game's class name for that ini.
    /// </summary>
    private static string ClassDisplayName(ObjectBase obj, string ini)
    {
        if (string.IsNullOrEmpty(ini)) return null;
        // weapons: the plotting table holds the ammunition file name (e.g. wp_ss-n-19); show the weapon's own name
        if (obj is WeaponBase) return obj.ClassNameShort;
        if (obj._obp != null && string.Equals(ini, obj._obp._objectIniName, StringComparison.OrdinalIgnoreCase)) return obj.ClassNameShort;
        try
        {
            if (obj._obp != null && Singleton<UnitMetadataProvider>.InstanceExists()
                && Singleton<UnitMetadataProvider>.Instance.UnitData.TryGetValue((obj._obp._objectIniFolder, ini), out var data)
                && data.Item2?._variants != null && data.Item2._variants.TryGetValue("Default", out VariantInfo info)
                && !string.IsNullOrEmpty(info.ClassName))
                return info.ClassName;
        }
        catch (Exception e) { Plugin.LogOnce("class-name", e); }
        return ini;
    }

    /// <summary>Ships a wake-homing torpedo is running at this frame: only their wakes are drawn.</summary>
    private static readonly HashSet<ObjectBase> _wakeTargets = new HashSet<ObjectBase>();
    private static readonly Dictionary<WeaponBase, ObjectBase> _homerTargets = new Dictionary<WeaponBase, ObjectBase>();
    private static readonly HashSet<WeaponBase> _homersSeen = new HashSet<WeaponBase>();
    private static readonly List<WeaponBase> _staleHomers = new List<WeaponBase>();

    internal static bool IsWakeHomer(WeaponBase w) =>
        w is Torpedo t && t._ap != null && (t._ap._guidanceType == AmmunitionParameters.GuidanceType.WakeHoming
                                            || t._seeker != null && t._seeker._guidanceType == AmmunitionParameters.GuidanceType.WakeHoming);

    private static void FindWakeTargets(Taskforce us)
    {
        _wakeTargets.Clear();
        if (!Plugin.ShowWakeBubbles.Value || !Singleton<ObjectsManager>.InstanceExists()) return;
        bool fair = Plugin.Fair;
        _homersSeen.Clear();
        foreach (WeaponBase w in Singleton<ObjectsManager>.Instance._listOfAllWeapons)
        {
            if (w == null || w.IsDestroyed || w._launchTime <= 0.0 || !IsWakeHomer(w)) continue;
            _homersSeen.Add(w);   // (alive: its remembered target is kept while its track is lost, 2026-11-10)
            if (fair && !Visible(w)) continue;
            // the ship it is after: its commanded target, or the ship whose wake bubble the seeker holds. Kept once known, so the
            // wake does not blink while the torpedo's target flips between the ship, a bubble and nothing
            ObjectBase target = w.CurrentIntendedTargetObject;
            if (target is WakeBubble b) target = b._launchPlatform;
            if (target == null && w._seeker?._lockedOnTarget is WakeBubble lb) target = lb._launchPlatform;
            if (target != null && !target.IsDestroyed && !(target is WeaponBase)) _homerTargets[w] = target;
            if (_homerTargets.TryGetValue(w, out ObjectBase kept) && kept != null && !kept.IsDestroyed)
            {
                _wakeTargets.Add(kept);
            }
        }
        if (_homerTargets.Count > _homersSeen.Count)
        {
            _staleHomers.Clear();
            foreach (var kv in _homerTargets) if (!_homersSeen.Contains(kv.Key)) _staleHomers.Add(kv.Key);
            foreach (WeaponBase w in _staleHomers) _homerTargets.Remove(w);
        }
    }

    /// <summary>
    /// The wake bubbles of this frame. Game 0.9.1 keeps them in WakeBubbleRegistry and no longer adds them to
    /// ObjectsManager._listOfAllObjects, where the view used to find them - so no wake was drawn at all (attended test 2026-12-15).
    /// fair: only own ships and ships your side tracks.
    /// </summary>
    private static void CollectRegistryWakes(Taskforce us, bool fair)
    {
        IReadOnlyList<WakeBubble> all = WakeBubbleRegistry.All;
        if (all == null) return;
        // (on = every ship since 2026-12-24: your own and allied ships' whole wake, others' where they sailed while your side had a fix on them)
        const bool every = true;
        if (!every) _wakeLog.Clear();
        // (just turned on, or the view was off for a while: what lies there already is not in the log)
        bool begins = every && (_wakeLog.Count == 0 || Time.unscaledTime - _wakeLogAt > 1f);
        _wakeLogAt = Time.unscaledTime;
        if (_wakeLog.Count > 2000 && _wakeLog.Count > 2 * all.Count) PruneWakeLog();
        var table = fair ? us.PlottingTable : null;
        if (fair && table == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            WakeBubble bubble = all[i];
            if (bubble == null || bubble.IsDestroyed || bubble._launchPlatform == null || !bubble.gameObject.activeInHierarchy) continue;
            ObjectBase ship = bubble._launchPlatform;
            if (fair && ship._taskforce != us && table.VehicleForObject(ship) == null) continue;
            if (StrictOutsider(ship)) continue;   // strict fair: an enemy's wake is the game's own, not ours
            if (HideOurs && (ship._taskforce == us || us.RelationshipTo(ship._taskforce) == RelationsState.Friendly)) continue;
            bool logged = false;
            if (every && !_wakeLog.TryGetValue(bubble, out logged))
                _wakeLog[bubble] = logged = OursOrAlly(ship) || !begins && (!fair || table.VehicleForObject(ship) is Vehicle v && !v.IsDormant.Value && v.BearingFan == null && !Imprecise.Contains(ship));
            CollectWake(bubble, logged);
        }
    }

    /// <summary>Wakes of every ship (user 2026-12-23: "an option to enable all wakes or not, works for detected enemy as well, but only log from the period it was turned on"): each bubble, looked at
    /// once, when it is laid - true: laid while this was on and, for another side's, while your side had a fix on the ship.</summary>
    private static readonly Dictionary<WakeBubble, bool> _wakeLog = new Dictionary<WakeBubble, bool>();
    private static float _wakeLogAt;

    private static void PruneWakeLog()
    {
        var gone = new List<WakeBubble>();
        foreach (WakeBubble b in _wakeLog.Keys) if (b == null || b.IsDestroyed) gone.Add(b);
        foreach (WakeBubble b in gone) _wakeLog.Remove(b);
    }

    private static void CollectWake(WakeBubble bubble, bool logged)
    {
        if (!Plugin.ShowWakeBubbles.Value || bubble._isPermamentTailWakeBubble) return;
        ObjectBase ship = bubble._launchPlatform;
        if (ship == null || ship.IsDestroyed) return;
        if (!logged && !_wakeTargets.Contains(ship)) return;   // (always: the wakes a wake-homing torpedo goes for)
        if (!Wakes.TryGetValue(ship, out List<Vector3> list))
        {
            list = new List<Vector3>();
            Wakes[ship] = list;
        }
        Vector3 p = bubble.transform.position;
        p.y = 0f;
        list.Add(p);
    }

    /// <summary>Enemy towed decoys your side detects this frame (fair mode), drawn with their tow cable.</summary>
    internal static readonly List<Noisemaker> DetectedTowedDecoys = new List<Noisemaker>();

    /// <summary>A towed decoy counts as out only while its towed system is not retracted.</summary>
    private static bool TowedDecoyOut(Noisemaker n)
    {
        ObjectBase ship = n._launchPlatform;
        if (ship == null || ship._obp == null) return true;
        foreach (TowedSystem ts in ship._obp._towedSystems)
        {
            if (ts == null || !ts._isDecoySystem || ts._towedDecoy == null || ts._towedDecoy._decoyObject != n) continue;
            return ts.TowedSystemState != TowedSystem.SystemState.SystemRetracted;
        }
        return true;
    }

    internal struct Fan
    {
        internal Vector3 Origin;
        internal float HeadingDeg, WidthDeg, Range;
        internal Color Color;
        internal string Label;
    }

    /// <summary>Bearing-only tracks of this frame (fair mode).</summary>
    internal static readonly List<Fan> Fans = new List<Fan>();

    // Utils.TrueHeadingToUnityYaw(float, GeoPosition): only in game builds with the LCC / globe map (beta 261026 and later)
    private static readonly System.Reflection.MethodInfo _trueToYaw = FindTrueToYaw();
    private static readonly object[] _yawArgs = new object[2];

    private static System.Reflection.MethodInfo FindTrueToYaw()
    {
        try
        {
            return typeof(Utils).GetMethod("TrueHeadingToUnityYaw", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static, null, new[] { typeof(float), typeof(GeoPosition) }, null);
        }
        catch (Exception e) { Plugin.NoteOnce("true-to-yaw", e); return null; }
    }

    /// <summary>
    /// A true heading the game gives (bearing fans, error ellipses: true since the LCC map) as the yaw to draw it with. On the new
    /// map Unity +z is grid north, not true north: off by the grid convergence, 0 at the map centre and several degrees far east or
    /// west at high latitude. The game's own conversion; on 0.8.7 (no such method) headings are already yaw.
    /// </summary>
    internal static float GridYaw(float trueHeadingDeg, GeoPosition at)
    {
        if (_trueToYaw == null) return trueHeadingDeg;
        try
        {
            _yawArgs[0] = trueHeadingDeg;
            _yawArgs[1] = at;
            return (float)_trueToYaw.Invoke(null, _yawArgs);
        }
        catch (Exception e) { Plugin.LogOnce("grid-yaw", e); return trueHeadingDeg; }
    }

    /// <summary>The fan AddFan added last without its label (index into Fans), for FanLabelBack.</summary>
    private static int _lastFanAt = -1;
    private static ObjectBase _lastFanObj;

    /// <summary>Gives fan i its label back (its track was not drawn after all).</summary>
    private static void FanLabelBack(int i, Vehicle v, BearingFanViewModel fan)
    {
        if (i < 0 || i >= Fans.Count) return;
        Fan f = Fans[i];
        f.Label = FanText(v, fan);
        Fans[i] = f;
    }

    private static string FanText(Vehicle v, BearingFanViewModel fan)
    {
        int domain = DomainOf(v.Object._type);
        string name = v.Identified.Value && v.Class.HasValue ? ClassDisplayName(v.Object, v.Class.Value.Value) : TrackText(v.Id, domain);
        return S.NoteFan.F(name, Mathf.Repeat(fan.Heading, 360f));
    }

    /// <summary>A bearing fan; its index in Fans, or -1 when none was added. label false: the track is drawn at its estimate with
    /// its own label (to-do 128).</summary>
    private static int AddFan(Vehicle v, BearingFanViewModel fan, Taskforce us, bool label = true)
    {
        _lastFanAt = -1; _lastFanObj = null;
        if (!Plugin.ShowBearingFans.Value || fan.Range <= 0f) return -1;
        ObjectBase obj = v.Object;
        int domain = DomainOf(obj._type);
        if (!KindShown(obj, domain) || !SideShown(v.CurrentRelationship())) return -1;
        Color color;
        switch (v.CurrentRelationship())
        {
            case RelationsState.Hostile: color = Style.Hostile; break;
            case RelationsState.Friendly: color = Style.Friendly; break;
            case RelationsState.Neutral: color = Style.Neutral; break;
            default: color = Style.Unknown; break;
        }
        Vector3 origin = Utils.longLatToLocalV3(fan.Center, Globals._currentCenterTile);
        origin.y = 0f;
        Fans.Add(new Fan
        {
            Origin = origin, HeadingDeg = GridYaw(fan.Heading, fan.Center), WidthDeg = Mathf.Max(fan.Width, 0.5f), Range = fan.Range, Color = color,
            Label = label ? FanText(v, fan) : null,
        });
        if (!label) { _lastFanAt = Fans.Count - 1; _lastFanObj = obj; }
        return Fans.Count - 1;
    }

    /// <summary>The name of what a weapon hit, as far as the player may know it in fair mode.</summary>
    private static string HitName(ObjectBase hit)
    {
        Taskforce us = Globals._playerTaskforce;
        bool known = Plugin.AllUnits || hit._taskforce == us
                     || (us?.PlottingTable?.VehicleForObject(hit)?.Identified.Value ?? false);
        string name = known ? hit.ClassNameShort : null;
        return string.IsNullOrEmpty(name) ? S.EndTarget.T : name;
    }

    /// <summary>Own side, or something the player's side has on its plotting table.</summary>
    /// <summary>Fair-mode tracks drawn from the estimate (ellipse) or held still (frozen) this frame: nothing may point at their true position.</summary>
    internal static readonly HashSet<ObjectBase> Imprecise = new HashSet<ObjectBase>();
    internal static int PlaceMapTrue, PlaceMapEstimated, PlaceMapLost;
    /// <summary>For the QA log: name, state, ellipse semi-major (nm), drawn-to-true distance (nm).</summary>
    internal static readonly List<string> PlaceLog = new List<string>();

    /// <summary>How far a lost track has faded after ageS game seconds (0 full, 1 gone).</summary>
    internal static float LostDim(float ageS) => Mathf.Clamp01(ageS / Mathf.Max(1f, Plugin.LostFadeSeconds.Value));

    private static readonly Dictionary<ObjectBase, double> _lostSince = new Dictionary<ObjectBase, double>();
    /// <summary>Game time until which a track that had a fix still counts as precise.</summary>
    private static readonly Dictionary<ObjectBase, double> _preciseUntil = new Dictionary<ObjectBase, double>();
    internal static double PreciseHoldSeconds = 10.0;
    private static readonly Dictionary<ObjectBase, double> _rangedUntil = new Dictionary<ObjectBase, double>();
    private static double _nextFixCleanup;
    private static readonly List<ObjectBase> _expiredFixes = new List<ObjectBase>();

    // Tracks can leave the plotting table before their holds expire. Sweep both clocks independently.
    private static void PruneFixes(Dictionary<ObjectBase, double> holds, double now)
    {
        foreach (var kv in holds)
            if (kv.Value <= now || kv.Key == null) _expiredFixes.Add(kv.Key);
        foreach (ObjectBase obj in _expiredFixes) holds.Remove(obj);
        _expiredFixes.Clear();
    }

    /// <summary>Where each lost track was when it was lost: it is drawn there until it fades out.</summary>
    private static readonly Dictionary<ObjectBase, Vector3> _lostAt = new Dictionary<ObjectBase, Vector3>();

    private sealed class MapGlide
    {
        internal Vector3 Map, Shown, Offset;
        internal double Latitude, Longitude;
        internal bool Rebased;
        internal double At;          // game time the map spot was last seen to change
        internal float GlideStart, LastReal;
        internal float LastCarry;    // game seconds of extrapolation already included in Shown
        internal int Frame;
    }

    private static readonly Dictionary<ObjectBase, MapGlide> _glides = new Dictionary<ObjectBase, MapGlide>();
    /// <summary>Longest the map spot is carried on along the track's course without a new update (game seconds).</summary>
    internal static double GlideMaxSeconds = 30.0;
    /// <summary>Real seconds a new map spot takes to take over from the carried-on one.</summary>
    internal static float GlideSeconds = 1f;

    /// <summary>
    /// The map's spot moves only when the game updates the track (a radar sweep, a plot tick) - drawn as it is, a contact jumps
    /// (user 2026-12-17: "choppy"). Between updates it is carried on along the track's own course and speed (the map's velocity,
    /// nothing the map does not show), and a new spot is glided to over GlideSeconds instead of jumped to. Only x / z; the height is
    /// set after (map heights).
    /// </summary>
    private static Vector3 SmoothMap(ObjectBase obj, Vector3 map, Vector3 vel, GeoPosition fix)
    {
        double now = GameTime.missionElapsedTime;
        float real = Time.unscaledTime;
        vel.y = 0f;
        if (!_glides.TryGetValue(obj, out MapGlide g) || Time.frameCount - g.Frame > 30)
        {
            g = new MapGlide { Map = map, Shown = map, At = now, GlideStart = -10f, LastReal = real };
            _glides[obj] = g;
            if (_glides.Count > 600) PruneGlides();
        }
        // The game projects the same fix again after moving the origin. The camera delta can
        // differ from that projection enough to restart the glide and pull the trail backward.
        if (g.Rebased && g.Latitude == fix._latitude && g.Longitude == fix._longitude)
            g.Map = map;
        g.Rebased = false;
        g.Latitude = fix._latitude;
        g.Longitude = fix._longitude;
        float carry = (float)System.Math.Min(System.Math.Max(now - g.At, 0.0), GlideMaxSeconds);
        if ((new Vector2(map.x - g.Map.x, map.z - g.Map.z)).sqrMagnitude > 1e-8f)
        {
            // Advance one step along the course and ease only the correction. Starting at the
            // previous draw lets even consecutive updates make progress with zero reported speed.
            bool consecutive = Time.frameCount == g.Frame + 1;
            g.Offset = g.Shown - map;
            if (consecutive) g.Offset += vel * Mathf.Max(0f, carry - g.LastCarry);
            g.Offset.y = 0f;
            g.Map = map;
            g.At = now;
            g.GlideStart = consecutive ? g.LastReal : real;
            carry = 0f;
        }
        float left = Mathf.Clamp01(1f - (real - g.GlideStart) / GlideSeconds);
        left *= left;   // ease out with nonzero initial speed when fixes arrive every frame
        g.LastCarry = carry;
        g.LastReal = real;
        Vector3 shown = g.Map + vel * carry + g.Offset * left;
        shown.y = map.y;
        g.Shown = shown;
        g.Frame = Time.frameCount;
        return shown;
    }

    private static void PruneGlides()
    {
        var gone = new List<ObjectBase>();
        foreach (var kv in _glides) if (kv.Key == null || kv.Key.IsDestroyed || Time.frameCount - kv.Value.Frame > 600) gone.Add(kv.Key);
        foreach (ObjectBase k in gone) _glides.Remove(k);
    }
    private static readonly List<ObjectBase> _lostGone = new List<ObjectBase>();

    /// <summary>
    /// Always the map's position (user 2026-12-17); held on a precise fix (radar / visual range and bearing) -> drawn
    /// solid (State 0). Otherwise the map's position for the track (Vehicle.Position = the centre of
    /// its position estimate, what the minimap draws; it moves on the plot tick) with a dashed symbol. Lost (dormant) -> the map's
    /// last position, dashed, fading out over LostFadeSeconds.
    /// </summary>
    private static Vector3 MapPlace(GeoPosition fix, ObjectBase obj, bool precise, bool live, out TrackPlace place)
    {
        place = default;
        Vector3 truth = obj.transform.position;
        Vector3 map = Utils.longLatToLocalV3(fix, Globals._currentCenterTile);
        if (!live)
        {
            double now = GameTime.missionElapsedTime;
            if (!_lostSince.TryGetValue(obj, out double t0)) { t0 = now; _lostSince[obj] = t0; _lostAt[obj] = map; }
            // held still where it was lost (the map's extrapolation would carry it on; user 2026-12-17: "must be fixed, no moving")
            if (_lostAt.TryGetValue(obj, out Vector3 held)) map = held;
            place.State = 3;
            place.Dim = LostDim((float)(now - t0));
            PlaceMapLost++;
            if (QA.Active) PlaceLog.Add($"{obj.ClassNameShort}:lost dim {place.Dim:F2} off {Vector3.Distance(new Vector3(map.x, 0f, map.z), new Vector3(truth.x, 0f, truth.z)) / UnitsPerNm:F2}nm");
            return map;
        }
        _lostSince.Remove(obj);
        _lostAt.Remove(obj);
        if (_lostSince.Count > 500)
        {
            // (only the ones that are gone: clearing all of it restarted every lost track's fade, 2026-11-10)
            _lostGone.Clear();
            foreach (var kv in _lostSince) if (kv.Key == null || kv.Key.IsDestroyed) _lostGone.Add(kv.Key);
            foreach (ObjectBase k in _lostGone) { _lostSince.Remove(k); _lostAt.Remove(k); }
            if (_lostSince.Count > 2000) { _lostSince.Clear(); _lostAt.Clear(); }
        }
        // position is the map's only (user 2026-12-17, fair and strict): a precise fix is drawn solid there, anything else dashed -
        // identified or not (identified used to mean the true position)
        if (precise)
        {
            PlaceMapTrue++;
            if (QA.Active) PlaceLog.Add($"{obj.ClassNameShort}:map (fix) off {Vector3.Distance(new Vector3(map.x, 0f, map.z), new Vector3(truth.x, 0f, truth.z)) / UnitsPerNm:F2}nm");
            return map;
        }
        place.State = 3;
        PlaceMapEstimated++;
        if (QA.Active) PlaceLog.Add($"{obj.ClassNameShort}:estimated off {Vector3.Distance(new Vector3(map.x, 0f, map.z), new Vector3(truth.x, 0f, truth.z)) / UnitsPerNm:F2}nm");
        return map;
    }

    internal static bool Visible(ObjectBase o)
    {
        Taskforce us = Globals._playerTaskforce;
        if (o == null || us == null) return false;
        if (StrictOutsider(o)) return false;   // strict fair: its own contact is a bare label, nothing of it is drawn
        return o._taskforce == us || us.PlottingTable?.VehicleForObject(o) != null || o is WeaponBase w && (AtOwnAircraft(w, us) || AntiAirShown(w))
               || o is Missile gm && GroupOf(gm) is MissileGroup g && _seenGroups.ContainsKey(g);
    }

    /// <summary>Fair mode, the game's "Hide Unidentified In 3D" off: every anti-air missile; on: only what your side tracks.</summary>
    private static bool AntiAirShown(WeaponBase w) => !HideActive && AntiAir(w);

    /// <summary>The game's Gameplay option "Hide Unidentified In 3D" (OptionsManager.HideUnidentifiedIn3D).</summary>
    internal static bool HideOption => Singleton<OptionsManager>.InstanceExists() && Singleton<OptionsManager>.Instance.HideUnidentifiedIn3D;

    /// <summary>Fair mode with the game hiding unidentified things in 3D.</summary>
    internal static bool HideActive => Plugin.Fair && HideOption || ViewRules.NamesOnly;

    /// <summary>
    /// A unit the game hides in 3D right now (ObjectsManager's rule: a unit of another side, not destroyed, that your side has not
    /// identified), while fair mode follows that option.
    /// </summary>
    internal static bool HiddenUnit(ObjectBase o)
    {
        if (StrictOutsider(o)) return true;   // strict fair: nothing of it but its label (Contact.LabelOnly)
        if (!HideActive || o == null || !o.isUnit() || o.IsDestroyed) return false;
        Taskforce us = Globals._playerTaskforce;
        if (us == null || o._taskforce == us) return false;
        return !(us.PlottingTable?.VehicleForObject(o)?.Identified.Value ?? false);
    }

    /// <summary>
    /// Strict fair (to-do 120): not yours and not an identified ally or neutral - by the game's real side, only once identified, never
    /// the player's manual mark. Such a contact is a name label only (Contact.LabelOnly); nothing else of it or aimed at it is drawn
    /// past where its track is drawn.
    /// </summary>
    internal static bool StrictOutsider(ObjectBase o)
    {
        if (!ViewRules.NamesOnly || o == null) return false;
        Taskforce us = Globals._playerTaskforce;
        if (us == null || o._taskforce == us) return false;
        if (!(us.PlottingTable?.VehicleForObject(o)?.Identified.Value ?? false)) return true;
        RelationsState r = us.RelationshipTo(o._taskforce);
        return r != RelationsState.Friendly && r != RelationsState.Neutral;
    }

    /// <summary>Strict fair with the camera on an outsider: own and allied units are not drawn this frame (Collect).</summary>
    internal static bool HideOurs;

    /// <summary>Your own or an allied (the game's real side) object.</summary>
    internal static bool OursOrAlly(ObjectBase o)
    {
        Taskforce us = Globals._playerTaskforce;
        return o != null && us != null && (o._taskforce == us || us.RelationshipTo(o._taskforce) == RelationsState.Friendly);
    }

    /// <summary>This frame's strict-fair label-only contacts (Contact.LabelOnly).</summary>
    internal static readonly HashSet<ObjectBase> LabelOnly = new HashSet<ObjectBase>();

    private static Plugin.VisibilityMode? _lastMode;

    /// <summary>
    /// Strict fair selected (menu, preset, cfg): the game's Hide Unidentified In 3D is switched on, and whether it was on before is kept in
    /// [Visibility] StrictReturn; Strict left: the option goes back to that. Only on a change of mode, so the option is never forced -
    /// it can be turned off by hand while in Strict (user 2026-12-17). The first look counts as a change only when nothing is kept yet.
    /// </summary>
    internal static void FollowHideOption()
    {
        if (!Singleton<OptionsManager>.InstanceExists()) return;
        Plugin.VisibilityMode mode = Plugin.Visibility.Value;
        if (_lastMode == mode) return;
        bool first = _lastMode == null;
        Plugin.VisibilityMode? before = _lastMode;
        _lastMode = mode;
        string kept = Plugin.StrictReturn.Value;
        if (mode == Plugin.VisibilityMode.Strict)
        {
            if (first && (kept == "on" || kept == "off")) return;   // Strict carried over from last time: the option is as it was left
            Plugin.StrictReturn.Value = HideOption ? "on" : "off";
            if (!HideOption) SetHideOption(true);
            Plugin.Log.LogInfo("Strict fair: Hide Unidentified In 3D on (was " + Plugin.StrictReturn.Value + ")");
        }
        else if (before == Plugin.VisibilityMode.Strict || first && (kept == "on" || kept == "off"))
        {
            // (first look outside Strict with a value kept: Strict was left while no mission ran)
            if (kept == "off" && HideOption) SetHideOption(false);
            else if (kept == "on" && !HideOption) SetHideOption(true);
            Plugin.StrictReturn.Value = "";
            Plugin.Log.LogInfo("Strict fair off: Hide Unidentified In 3D back " + (kept == "on" ? "on" : "off"));
        }
    }

    /// <summary>Objects drawn as contacts this frame (a hidden unit's stand-in exists only then).</summary>
    internal static readonly HashSet<ObjectBase> Collected = new HashSet<ObjectBase>();

    /// <summary>
    /// Switches the game's own option the way its options menu applies it (OptionsMenuViewModel.ApplyOptions): reload usersettings.ini from
    /// disk (OptionsManager.ReadOptions - so nothing else in that file, the mod list included, is written back stale), write the entry, set
    /// the live value and save the file (OptionsManager.WriteOptions). The menu, the saved settings and the button then agree.
    /// </summary>
    internal static void SetHideOption(bool on)
    {
        try
        {
            if (!Singleton<OptionsManager>.InstanceExists()) return;
            OptionsManager om = Singleton<OptionsManager>.Instance;
            om.ReadOptions();
            om.OptionsIni.writeValue("Gameplay", "HideUnidentifiedIn3D", on);
            om.HideUnidentifiedIn3D = on;
            om.WriteOptions();
            Plugin.Log.LogInfo("Hide Unidentified In 3D " + (on ? "on" : "off") + " (saved to usersettings.ini)");
        }
        catch (Exception e) { Plugin.LogOnce("hide-option", e); }
    }

    /// <summary>An unidentified contact's name: just its track number (the game's Vehicle.Id, e.g. 7003), else the old "AIR ?" form.</summary>
    private static string UnidentifiedName(ObjectBase obj, int domain)
    {
        Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(obj);
        return v != null ? TrackText(v.Id, domain) : UnknownTrack(domain);
    }

    private static string TrackText(int id, int domain) => id > 0 ? id.ToString() : UnknownTrack(domain);

    private static string UnknownTrack(int domain) => (domain == 1 ? S.UnknownAir : domain == 2 ? S.UnknownSub : S.UnknownSurface).T;

    /// <summary>Fair mode: the missile groups your table holds at least one member of (value: that member is identified).</summary>
    private static readonly Dictionary<MissileGroup, bool> _seenGroups = new Dictionary<MissileGroup, bool>();

    /// <summary>Fair mode: units drawn at an estimated spot -> offset from where they really are (their radars' beams start there too).</summary>
    internal static readonly Dictionary<ObjectBase, Vector3> DrawnShift = new Dictionary<ObjectBase, Vector3>();

    /// <summary>Fair mode: untracked anti-ship / land-attack missiles near the camera, drawn as a model only (Models.Draw).</summary>
    internal static readonly List<(ObjectBase obj, Color col)> ModelOnly = new List<(ObjectBase, Color)>();
    internal static float NearbyModelUnits = 5f * UnitsPerNm;

    /// <summary>
    /// Strict fair, within NearbyModelUnits (5 nm) of the camera: close enough that the game's own 3D view shows it too (another
    /// side's gun rounds and blasts are drawn there whoever fired, user 2026-12-17). Always false outside Strict.
    /// </summary>
    internal static bool NearCamera(Vector3 p)
    {
        if (!ViewRules.NamesOnly) return false;
        Camera c = _camera != null ? _camera : CameraManager.Main;
        return c != null && (p - c.transform.position).sqrMagnitude <= NearbyModelUnits * NearbyModelUnits;
    }

    private static Color RelationColor(RelationsState rel)
    {
        switch (rel)
        {
            case RelationsState.Hostile: return Style.Hostile;
            case RelationsState.Friendly: return Style.Friendly;
            case RelationsState.Neutral: return Style.Neutral;
            default: return Style.Unknown;
        }
    }

    /// <summary>Fair mode shows every anti-air missile in flight: fired at something airborne (Scene.IsAirShot), so not a dual-mode SAM fired at a ship or land.</summary>
    private static bool AntiAir(WeaponBase w) => w is Missile m && m._launchTime > 0.0 && !m.IsDestroyed && Scene.IsAirShot(m);

    /// <summary>The weapon's target (commanded or locked) is one of your aircraft or helicopters.</summary>
    /// <summary>The weapon's commanded or locked target is the unit you follow (Spectated).</summary>
    private static bool AtSpectated(WeaponBase w)
    {
        ObjectBase spec = Spectated;
        if (spec == null || spec._taskforce != Globals._playerTaskforce) return false;   // one of your own units
        return w.CurrentIntendedTargetObject == spec || w._seeker?._lockedOnTarget == spec;
    }

    private static bool AtOwnAircraft(WeaponBase w, Taskforce us)
    {
        ObjectBase t = w.CurrentIntendedTargetObject;
        if (t == null || t._taskforce != us) t = w._seeker?._lockedOnTarget;
        return t != null && t._taskforce == us && t.IsAirUnit && !t.IsDestroyed;
    }

    internal static bool IsCountermeasureType(ObjectBase o)
    {
        return o != null && (o._type == ObjectBase.ObjectType.Chaff || o._type == ObjectBase.ObjectType.Noisemaker || o._type == ObjectBase.ObjectType.Decoy);
    }

    /// <summary>The weapon's seeker is locked on a countermeasure (or its commanded target has become one).</summary>
    internal static bool IsSpoofed(WeaponBase w)
    {
        SeekerBase sk = w._seeker;
        return IsCountermeasureType(sk?.getLockedOnCountermeasure()) || IsCountermeasureType(sk?._lockedOnTarget)
               || IsCountermeasureType(w.CurrentIntendedTargetObject);
    }

    // ---- where weapons ended ---------------------------------------------------------------------------------

    private static int _markerId;
    internal struct Marker
    {
        internal int Id;
        internal Vector3 Pos;
        internal string Text;
        internal string Reason;   // name + reason, for merging a salvo that ended the same way
        internal string Name, Why;   // the weapon's name and why it ended (the "marker" layout's name / reason)
        internal int Count;
        internal Color Color;
        internal float Until;
        internal float Life;   // seconds it stays: its weapon section's "End markers stay for" (LookSettings)
    }

    internal static readonly List<Marker> Markers = new List<Marker>();

    private static Plugin.VisibilityMode? _drawnMode;
    private static int _drawnRules;

    /// <summary>A stricter Balance mode was picked: end X and last-seen weapons noted under the old one go (they hold true positions the new mode does
    /// not show). Other sides' trails go with every change of mode: each mode draws them elsewhere.</summary>
    private static void DropLooserMode()
    {
        Plugin.VisibilityMode mode = Plugin.Visibility.Value;
        int rules = ViewRules.Stamp;
        // (Custom may be stricter or looser than what was before: as if it were stricter)
        if (_drawnMode.HasValue && rules != _drawnRules && (mode > _drawnMode.Value || mode == Plugin.VisibilityMode.Custom || _drawnMode.Value == Plugin.VisibilityMode.Custom))
        {
            Markers.Clear();
            _seenWeapons.Clear();
        }
        // to a looser one too: noted at the map's height, a trail would jump up to the real one in a tall line (2026-12-22)
        if (_drawnMode.HasValue && rules != _drawnRules) Trails.ForgetOthers();
        _drawnMode = mode;
        _drawnRules = rules;
    }

    /// <summary>Move saved world positions with the game when it changes the origin.</summary>
    internal static void Shift(Vector3 delta)
    {
        SalvoGroups.Main.Shift(delta);
        Views.Shift(delta);
        for (int i = 0; i < Markers.Count; i++) { Marker m = Markers[i]; m.Pos += delta; Markers[i] = m; }
        foreach (LastSeen s in _seenWeapons.Values) { s.Pos += delta; s.TargetPos += delta; }
        foreach (MapGlide g in _glides.Values)
        {
            g.Map += delta;
            g.Shown += delta;   // Offset is relative
            g.Rebased = true;
        }
        // Snapshot keys before replacing struct values. Unity invalidates a dictionary enumerator on writes.
        _lostGone.Clear();
        _lostGone.AddRange(_lostAt.Keys);
        foreach (ObjectBase obj in _lostGone) _lostAt[obj] += delta;
        _lostGone.Clear();
    }

    private sealed class LastSeen
    {
        internal Vector3 Pos, TargetPos;
        internal float Speed;
        internal bool HasTarget, Lost, Spoofed, CiwsWreck, SeekerFail, LaunchFail, Precise;   // Precise: drawn where it really is, so its end can be too
        internal bool Spent;      // an empty carrier: its warheads are weapons of their own now (SensorViewModule.SpentCarrier)
        internal string EgCause;   // ExtendedGuidance's track loss cause on the last collect (notch, clutter ...), null while tracking
        internal bool Own, AtUs;   // your side's; another side's aimed at your side (for the weapon filters)
        internal bool Bare;        // last collected as a Bare contact (fair mode, untracked missile at the spectated unit): no end X
        internal bool LabelOnly;   // last collected as a strict-fair outsider (Contact.LabelOnly): no end X, no module event
        internal float Fuel, FuelBurn;   // percent left, and percent used per collect (a weapon is destroyed the frame its fuel goes below 0)
        internal WeaponBase.FlightStage Stage;
        internal string Name;
        internal Color Color;
        internal int Frame;
    }

    private static readonly Dictionary<ObjectBase, LastSeen> _seenWeapons = new Dictionary<ObjectBase, LastSeen>();
    private static int _lastCollectFrame = -1000, _prevCollectFrame = -1000;

    // ---- the Show filters (panel tab Show) ----------------------------------------------------------------------------------

    /// <summary>Kind filters: Air, Subsurface, Ground (land units), Surface (ships and anything else on the surface).</summary>
    internal static bool KindShown(ObjectBase obj, int domain)
    {
        // life rafts are Vessels in the game: their own switch (user 2026-11-03), not Surface ships
        if (obj._obp != null && obj._obp._unitRoles.Contains(ObjectBaseParameters.UnitRoles.LifeRaft)) return Plugin.ShowSurvivors.Value;
        if (domain == 1) return Plugin.ShowAir.Value;
        if (domain == 2) return Plugin.ShowSub.Value;
        return obj is LandUnit ? Plugin.ShowGround.Value : Plugin.ShowSurface.Value;
    }

    /// <summary>Side filters for units of other sides (your own units have Own units).</summary>
    internal static bool SideShown(RelationsState rel)
    {
        switch (rel)
        {
            case RelationsState.Friendly: return true;
            case RelationsState.Neutral: return Plugin.ShowNeutral.Value;
            case RelationsState.Hostile: return Plugin.ShowHostile.Value;
            default: return Plugin.ShowUnknown.Value;
        }
    }

    /// <summary>Weapon filters: Own weapons; other sides' weapons aimed at your side; the rest (Other weapons).</summary>
    internal static bool WeaponShown(WeaponBase w, bool own, Taskforce us)
    {
        if (own) return Plugin.ShowOwnWeapons.Value;
        return AimedAtUs(w, us) ? Plugin.ShowWeaponsAtUs.Value : Plugin.ShowOtherWeapons.Value;
    }

    /// <summary>The weapon's commanded or locked target is one of your side's units or weapons.</summary>
    internal static bool AimedAtUs(WeaponBase w, Taskforce us)
    {
        if (w == null || us == null) return false;
        ObjectBase t = w.CurrentIntendedTargetObject;
        if (t != null && t._taskforce == us) return true;
        ObjectBase locked = w._seeker?._lockedOnTarget;
        return locked != null && locked._taskforce == us;
    }

    private static void Remember(WeaponBase w, Vector3 pos, Vector3 vel, Color color, bool precise)
    {
        WireBays.Note(w);
        if (!_seenWeapons.TryGetValue(w, out LastSeen s))
        {
            s = new LastSeen();
            _seenWeapons[w] = s;
        }
        ObjectBase target = w.CurrentIntendedTargetObject;
        s.HasTarget = target != null && !target.IsDestroyed;
        s.TargetPos = s.HasTarget ? target.transform.position : pos;
        s.Pos = pos;
        s.Precise = precise;
        s.Speed = vel.magnitude;
        s.Lost = NoLink(w);
        s.SeekerFail = w._seekerMalfunction.Value;
        s.LaunchFail = w._launchMalfunction.Value;
        s.Spoofed = IsSpoofed(w);
        s.CiwsWreck = w._isCiwsWreck;
        s.EgCause = Truth.LossCause(w);
        s.Spent = s.Spent || Truth.SpentCarrier(w);
        // the target's "Notching" line: recorded here for every collected missile, not only those whose beams are drawn (2026-11-04)
        Truth.Notched(w, out _);
        float fuel = w._remainingRangePercent;
        if (s.Frame > 0 && fuel < s.Fuel) s.FuelBurn = Mathf.Max(s.FuelBurn * 0.9f, s.Fuel - fuel);
        s.Fuel = fuel;
        s.Stage = w._flightStage;
        s.Name = w.ClassNameShort;
        Taskforce us = Globals._playerTaskforce;
        s.Own = w._taskforce == us;
        s.AtUs = !s.Own && AimedAtUs(w, us);
        s.Bare = _addBare;
        s.LabelOnly = StrictOutsider(w);
        s.Color = color;
        s.Frame = Time.frameCount;
    }

    /// <summary>A weapon seen on an earlier frame that no longer exists left a marker where it was last seen, with a guess at why it ended.</summary>
    private static void Reap()
    {
        Markers.RemoveAll(m => m.Until < Time.unscaledTime);
        if (_seenWeapons.Count == 0) return;
        List<ObjectBase> done = null;
        foreach (var kv in _seenWeapons)
        {
            LastSeen s = kv.Value;
            if (s.Frame == Time.frameCount) continue;
            if (kv.Key == null || kv.Key.IsDestroyed)
            {
                if (done == null) done = new List<ObjectBase>();
                done.Add(kv.Key);
                AddMarker(kv.Key, kv.Key as WeaponBase, s, s.Frame >= _prevCollectFrame);
            }
            else if (Time.frameCount - s.Frame > 600)
            {
                if (done == null) done = new List<ObjectBase>();
                done.Add(kv.Key);
            }
        }
        if (done != null) foreach (ObjectBase k in done) _seenWeapons.Remove(k);
    }

    /// <summary>
    /// A marker where a weapon ended, with why (see <see cref="EndReason"/>). seenAtEnd: it was collected on the last collect before
    /// it ended. In fair mode a weapon of another side whose track your side had lost before it ended leaves no marker (you did not
    /// see it end), unless it hit one of your units.
    /// </summary>
    private static void AddMarker(ObjectBase key, WeaponBase weapon, LastSeen s, bool seenAtEnd)
    {
        Ends.Outcome o = Ends.Take(key);
        string end = Ends.TakeEnd(weapon);
        Vector3 endPos = default;
        bool haveEnd = !ReferenceEquals(key, null) && Explosions.EndPos.TryGetValue(key, out endPos);
        if (!ReferenceEquals(key, null)) Explosions.EndPos.Remove(key);
        if (s.LabelOnly) return;   // strict fair: another side's weapon ends unseen - the game's own effects show it
        bool markerOn = !s.Bare && !s.Spent && Features.Ours(Feature.EndMarkers) && Plugin.EndMarkersBy.On(Cats.Of(weapon)) &&
                        (s.Own ? Plugin.ShowOwnWeapons.Value : s.AtUs ? Plugin.ShowWeaponsAtUs.Value : Plugin.ShowOtherWeapons.Value);
        bool tell = Extensions.WantsEvents;   // modules hear of every end the player may know of, with or without a marker
        if (!markerOn && !tell) return;
        Taskforce us = Globals._playerTaskforce;
        // (a destroyed weapon's Unity object already compares equal to null: test the reference)
        if (Plugin.Fair && !seenAtEnd && !ReferenceEquals(weapon, null) && weapon._taskforce != us)
        {
            bool hitOurs = false;
            if (o != null) foreach (ObjectBase h in o.Hits) if (!ReferenceEquals(h, null) && h._taskforce == us) { hitOurs = true; break; }
            if (!hitOurs) return;
        }
        bool blasted = o != null && o.Blasted;
        // the exact spot the game destroyed it at; a track drawn from an estimate keeps the position the view showed
        // (to-do 50: also the game's spot when the last drawn one is stale - not collected at the end - or when it was shot down: a
        // kill is seen where it happens, while a frozen or estimated plot can sit miles from the missile)
        bool trueSpot = haveEnd && (s.Precise || !seenAtEnd || (o != null && o.Killed));
        Vector3 where = blasted ? o.BlastPos : trueSpot ? endPos : s.Pos;
        bool outOfView = OutOfView(where);
        if (outOfView && !tell) return;
        string reason = EndReason(weapon, s, o, end);
        if (tell)
        {
            try { Extensions.WeaponEnded(key, where, string.IsNullOrEmpty(s.Name) ? S.EndWeapon.T : s.Name, reason, s.Own || ViewRules.Systems); }
            catch (Exception e) { Plugin.LogOnce("extensions-ended", e); }
        }
        if (!markerOn || outOfView) return;
        // to-do 50 (an end X far from where the missile died): which position the marker took and how far apart the candidates were
        if (DrawLog.On)
        {
            const float nm = MetersPerUnit / 1852f;
            Plugin.Log.LogInfo($"End marker {s.Name}: {reason}; placed at the {(blasted ? "blast" : trueSpot ? "game's end spot" : "last drawn spot")}" +
                               $" (blast {(blasted ? "yes" : "no")}, end spot {(haveEnd ? $"{(endPos - where).magnitude * nm:0.00} nm off" : "none")}, last drawn " +
                               $"{(s.Pos - where).magnitude * nm:0.00} nm off, precise {s.Precise}, seen at end {seenAtEnd}, compression {Time.timeScale:0.#})");
        }
        string weaponName = string.IsNullOrEmpty(s.Name) ? S.EndWeapon.T : s.Name;
        string reasonKey = weaponName + ": " + reason;
        // (each its own X, also of a salvo that ended the same way in the same place, user 2026-12-23: "end X should not be compressed at all")
        Markers.Add(new Marker
        {
            Id = ++_markerId, Pos = where,
            Reason = reasonKey,
            Name = weaponName,
            Why = reason,
            Count = 1,
            Text = reasonKey,
            Color = _decoyedEnd ? Style.Spoofed : s.Color,
            Until = Time.unscaledTime + Mathf.Max(1f, LookSettings.DeathMarkerSeconds.Of(Cats.Of(weapon))),
            Life = Mathf.Max(1f, LookSettings.DeathMarkerSeconds.Of(Cats.Of(weapon))),
        });
    }

    /// <summary>
    /// Why a weapon ended, from the game's own records (<see cref="Ends"/>): a failed warhead, the units its blast hit, the weapons it
    /// shot down, what shot it down; else what happened before the end (missed its target on the game's hit roll, decoyed, jammed,
    /// seeker failed, guidance lost and why) joined to how it ended (hit the sea or land, out of fuel / end of run, max flight time,
    /// self-destructed, too deep, a burst that hit nothing). Only when the game gave no reason does it fall back to the last frame's
    /// guesses (fuel nearly gone, the self-destruct stage).
    /// </summary>
    /// <summary>The last EndReason was "decoyed" (the marker goes orange).</summary>
    private static bool _decoyedEnd;

    private static string EndReason(WeaponBase w, LastSeen s, Ends.Outcome o, string end)
    {
        _decoyedEnd = false;
        bool underwater = w is Torpedo;
        if (o != null)
        {
            if (o.Blasted && o.Dud) return S.EndDud.T;
            if (o.Hits.Count > 0 && !ReferenceEquals(o.Hits[0], null)) return More(S.EndHit.F(HitName(o.Hits[0])), o.Hits.Count);
            if (o.Kills > 0 && !ReferenceEquals(o.Downed, null))
                return More((o.Downed is Torpedo ? S.EndDestroyedWeapon : S.EndShotDownWeapon).F(HitName(o.Downed)), o.Kills);
            if (o.Killed)
                return string.IsNullOrEmpty(o.KillerName) || !ViewRules.Details ? (underwater ? S.EndDestroyed : S.EndShotDown).T
                                                          : (underwater ? S.EndDestroyedBy : S.EndShotDownBy).F(o.KillerName);
        }
        if (end == "external") return (underwater ? S.EndDestroyed : S.EndShotDown).T;

        // what happened before the end
        string why = null;
        bool egCauseUsed = false;
        if (s.LaunchFail) why = S.EndLaunchFailed.T;
        else if (Ends.Missed(w, out ObjectBase missedTarget, out bool jammedMiss))
        {
            // (ExtendedGuidance zeroes the game's jamming deviation that Ends.Missed reads: its own cause says it instead)
            if (s.EgCause == "jamming") { jammedMiss = true; egCauseUsed = true; }
            why = (jammedMiss ? S.EndMissedJammed : S.EndMissed).F(HitName(missedTarget));
        }
        else if ((o != null && o.Decoyed) || s.Spoofed || (w is Missile m && m._wasSpoofed)) { why = S.EndDecoyed.T; _decoyedEnd = true; }
        else if (o != null && o.Jammed) why = S.EndJammed.T;
        else if (s.SeekerFail) why = S.EndSeekerFailed.T;
        else if (s.Lost)
        {
            string link = Ends.LinkLossReason(w);
            why = link == null ? S.EndGuidanceLost.T : S.EndGuidanceLostWhy.F(link);
        }
        // strict fair: none of the above but your own weapon's failures - why it missed, decoys and jamming are not shown by the game
        if (!ViewRules.Details)
        {
            _decoyedEnd = false;
            why = s.LaunchFail ? S.EndLaunchFailed.T : s.SeekerFail ? S.EndSeekerFailed.T : s.Lost ? S.EndGuidanceLost.T : null;
        }
        // ExtendedGuidance had lost the track when it ended: why (notch, clutter, jamming ...)
        if (s.EgCause != null && !egCauseUsed && ViewRules.Details && !s.LaunchFail && !s.SeekerFail) why = why == null ? S.EndTrackLost.F(s.EgCause) : S.EndWhyCause.F(why, s.EgCause);
        if ((!ReferenceEquals(w, null) && w._isCiwsWreck) || s.CiwsWreck) why = why == null ? S.EndCiwsWreck.T : S.EndCiwsWreckAnd.F(why);

        // how it ended
        string how;
        if (o != null && o.Blasted)
        {
            if (end == "land") how = S.EndHitLand.T;
            else if (o.DirectHit is WeaponBase dw && dw._type != ObjectBase.ObjectType.Chaff) how = S.EndBurstOn.F(HitName(dw));
            else how = S.EndBurstNoHit.T;
        }
        else
        {
            switch (end)
            {
                case "water": how = S.EndHitSea.T; break;
                case "land": how = S.EndHitLand.T; break;
                case "range": how = (underwater ? S.EndOfRun : S.EndOutOfFuel).T; break;
                case "lifetime": how = S.EndMaxTime.T; break;
                case "selfdestruct": case "targetlost": how = S.EndSelfDestructed.T; break;
                case "order": how = S.EndSelfDestructedOrder.T; break;
                case "depth": how = (underwater ? S.EndTooDeep : S.EndEnded).T; break;
                default: how = null; break;
            }
        }
        if (how == null)
        {
            bool ranOut = (w is Missile || w is Torpedo) && s.Fuel <= Mathf.Max(0.5f, 3f * s.FuelBurn);
            if (s.Stage == WeaponBase.FlightStage.SelfDestruct) how = S.EndSelfDestructed.T;
            else if (ranOut) how = (underwater ? S.EndOfRun : S.EndOutOfFuel).T;
        }
        if (why == null) return how ?? S.EndEnded.T;
        return how == null ? why : S.EndWhyHow.F(why, how);
    }

    private static string More(string reason, int count) => count > 1 ? S.EndMore.F(reason, count - 1) : reason;

    /// <summary>
    /// Not drawn: beyond the camera's horizon (Horizon limit, Show all units only) or beyond the draw distance ([Visibility]
    /// DrawDistanceNm, both modes; 0 = no limit), counted from the camera.
    /// </summary>
    internal static bool OutOfView(Vector3 pos) => !Views.Any && BeyondMain(pos);   // (an addon's camera may look anywhere)

    /// <summary>Beyond the main camera's horizon (when that limit is on) or the draw distance.</summary>
    private static bool BeyondMain(Vector3 pos)
    {
        if (Plugin.Horizon && !WithinHorizon(pos)) return true;
        return _camera != null && BeyondDrawDistance(pos, _camera.transform.position);
    }

    /// <summary>[General] DrawDistanceNm: pos is further from the camera than that (0 = no limit). Split out 2026-11-10.</summary>
    internal static bool BeyondDrawDistance(Vector3 pos, Vector3 camPos)
    {
        float nm = Plugin.DrawDistanceNm.Value;
        if (nm <= 0f) return false;
        float lim = nm * 1852f / MetersPerUnit;
        return (pos - camPos).sqrMagnitude > lim * lim;
    }

    /// <summary>The contact is inside the geometric horizon of the camera plus the horizon of its own height (a floor of 3 nm, so a low camera does not blank the view).</summary>
    internal static bool WithinHorizon(Vector3 pos)
    {
        if (_camera == null) return true;
        Vector3 cp = _camera.transform.position;
        // a camera under the sea is the sonar's world: no eye horizon
        if (cp.y < 0f) return true;
        float dx = pos.x - cp.x, dz = pos.z - cp.z;
        float distM = Mathf.Sqrt(dx * dx + dz * dz) * MetersPerUnit;
        return distM <= HorizonMeters(cp.y * MetersPerUnit, Mathf.Max(0f, pos.y) * MetersPerUnit + 10f, 3.57f);
    }

    /// <summary>Distance in metres to the horizon for an eye at heightA and a target at heightB (k = 3.57 geometric, 4.12 radar).</summary>
    internal static float HorizonMeters(float heightA, float heightB, float k)
    {
        float meters = 1000f * k * (Mathf.Sqrt(Mathf.Max(heightA, 2f)) + Mathf.Sqrt(Mathf.Max(heightB, 2f)));
        return Mathf.Max(meters, 5556f);
    }

    internal static int DomainOf(ObjectBase.ObjectType t)
    {
        switch (t)
        {
            case ObjectBase.ObjectType.Aircraft:
            case ObjectBase.ObjectType.Helicopter:
            case ObjectBase.ObjectType.Missile:
            case ObjectBase.ObjectType.ASROC:
            case ObjectBase.ObjectType.RBU:
            case ObjectBase.ObjectType.Bomb:
            case ObjectBase.ObjectType.AerialRocket:
                return 1;
            case ObjectBase.ObjectType.Submarine:
            case ObjectBase.ObjectType.Torpedo:
            case ObjectBase.ObjectType.Biologic:
                return 2;
            default:
                return 0;
        }
    }

    // ---- drawing --------------------------------------------------------------------------------------------

    /// <summary>For the QA log: what was collected and how long the view's own drawing took (average over recent frames).</summary>
    internal static int ContactCount => _contacts.Count;
    /// <summary>This frame's contacts, for the extension API (SensorViewInfo / SensorViewCanvas).</summary>
    internal static List<Contact> Contacts => _contacts;
    /// <summary>
    /// One of your units, or anything your side has detected (as the view shows it, at the place it shows it), is on this patch of the world or
    /// within a patch's width of it (x / z). For terrain the game loaded for a unit: Terrain.UpdateConnected.
    /// </summary>
    internal static bool ContactNear(Rect patch)
    {
        float m = Mathf.Max(patch.width, patch.height);
        var r = new Rect(patch.x - m, patch.y - m, patch.width + 2f * m, patch.height + 2f * m);
        List<Contact> list = _viewContacts.Count > 0 ? _viewContacts : _contacts;
        foreach (Contact c in list)
            if (!c.IsWeapon && !c.IsCountermeasure && !(c.Bare && !OursOrAlly(c.Obj)) && r.Contains(new Vector2(c.Pos.x, c.Pos.z))) return true;
        return false;
    }

    /// <summary>Counts Collect runs: the extension API's per-frame caches key on it.</summary>
    internal static int CollectFrame;
    /// <summary>The game's selected unit at the last Collect.</summary>
    internal static ObjectBase ActiveObject;
    /// <summary>The camera the view draws in (screen drawing for extensions).</summary>
    internal static Camera ViewCamera => _camera;
    /// <summary>Lowest pixel row (from the top) of the main button when it sits in the top-right corner, else 0.</summary>
    internal static float ControlsBottom;
    internal static int WeaponContactCount => _contacts.Count(c => c.IsWeapon);
    internal static double DrawMsAverage;
    private static readonly System.Diagnostics.Stopwatch _drawWatch = new System.Diagnostics.Stopwatch();
    private static readonly System.Diagnostics.Stopwatch _collectWatch = new System.Diagnostics.Stopwatch();

    /// <summary>
    /// Near and under the water the game's particle camera draws after the main one and lays its haze over the whole picture, the button with it (user 2026-12-23: nearly invisible under
    /// water). While it is on, the button is drawn by this camera, which shows nothing itself: after that one, before the game's interface.
    /// </summary>
    private static Camera _late;
    private static bool LateOn => _late != null && _late.enabled;

    private static void PlaceLate()
    {
        Camera game = _inMissionBefore && Plugin.Active && Plugin.ShowButton.Value ? Scene.GameParticleCamera() : null;
        if (game == null) { if (LateOn) _late.enabled = false; return; }
        if (_late == null)
        {
            _late = new GameObject("SensorView button") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
            UnityEngine.Object.DontDestroyOnLoad(_late.gameObject);
            _late.clearFlags = CameraClearFlags.Nothing;
            _late.cullingMask = 0;
            _late.allowHDR = _late.allowMSAA = _late.useOcclusionCulling = false;
            foreach (Camera c in Camera.allCameras) Plugin.Log.LogInfo($"Camera {c.name}: depth {c.depth}, clear {c.clearFlags}");
        }
        _late.depth = game.depth + 0.01f;
        _late.rect = game.rect;
        _late.targetDisplay = game.targetDisplay;
        _late.targetTexture = game.targetTexture;
        _late.enabled = true;
    }

    private static void DrawControlsLate(Camera cam)
    {
        try
        {
            if (_material == null) _material = MakeMaterial();
            if (_material == null) return;
            TextGL.Begin(cam);
            TextGL.Size = TextGL.Standard;
            BuildControls();
            TextGL.Flush(_material);
        }
        catch (Exception e) { Plugin.LogOnce("controls-late", e); }
    }

    private static void OnPostRender(Camera cam)
    {
        if (cam == null) return;
        if (Views.Now != null) { if (cam == Views.Now.Camera) DrawView(Views.Now, cam); return; }
        if (cam == _late) { DrawControlsLate(cam); return; }
        if (cam == _passesOf) GivePasses();
        if (cam == _camera) Terrain.LeaveGame();
        bool drawWorld = On && cam == _camera;
        bool overlay = _inMissionBefore && Plugin.Active && (drawWorld || (!On && cam == CameraManager.Main));
        if (!overlay) return;
        _drawWatch.Restart();
        try
        {
            if (_material == null) _material = MakeMaterial();
            if (_material == null) return;
            TextGL.Begin(cam);
            if (drawWorld)
            {
                DebugState.BeginFrame();
                Layers.DrawingMain = true;
                List<Contact> contacts = Shown(_contacts, null);
                DrawWorld(cam, SalvoGroups.Main, contacts);
                BuildLabels(cam, SalvoGroups.Main, contacts);
            }
            TextGL.Size = TextGL.Standard;   // (the button and the addons' panels keep their size)
            if (!LateOn) BuildControls();
            if (drawWorld)
            {
                try { Extensions.DrawScreen(); }
                catch (Exception e) { Plugin.LogOnce("extensions-screen", e); }
            }
            TextGL.Flush(_material);
            if (drawWorld) DebugState.EndFrame(cam);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("postrender", e);
        }
        finally { Layers.DrawingMain = false; }
        DrawMsAverage = DrawMsAverage * 0.95 + _drawWatch.Elapsed.TotalMilliseconds * 0.05;
        Perf.Drew(_drawWatch.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// What a map may be centred on: what the camera follows, else the selected unit. Fair and Strict: only your own units (and your own
    /// weapons) - another side's track would centre the picture on its true spot (Codex review 2026-12-21), so it falls back to your
    /// selected unit, else to your first unit; null: nothing to show.
    /// </summary>
    internal static ObjectBase SafeFocus()
    {
        ObjectBase active = Singleton<ObjectsManager>.InstanceExists() ? Singleton<ObjectsManager>.Instance.getActiveObject() : null;
        if (Plugin.AllUnits) return Spectated ?? active;
        Taskforce us = Globals._playerTaskforce;
        if (Spectated != null && Spectated._taskforce == us && !Spectated.IsDestroyed) return Spectated;
        if (active != null && active._taskforce == us && !active.IsDestroyed) return active;
        List<Contact> list = _viewContacts.Count > 0 ? _viewContacts : _contacts;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Own && list[i].Obj != null && !list[i].IsWeapon && !list[i].Dead) return list[i].Obj;
        return null;
    }

    private static readonly List<Contact> _shown = new List<Contact>();

    /// <summary>The contacts of the picture being drawn: without decoys when that layer is off, and without those a camera view hides (SensorViewCameraView.Hidden).</summary>
    private static List<Contact> Shown(List<Contact> all, Func<ObjectBase, bool> hidden)
    {
        bool decoys = Layers.On(SensorViewLayers.Decoys);
        if (decoys && hidden == null && (Views.Now == null || Views.Now.Buoys)) return all;
        _shown.Clear();
        for (int i = 0; i < all.Count; i++)
        {
            Contact c = all[i];
            if (!decoys && c.IsCountermeasure || c.IsBuoy && Views.Now != null && !Views.Now.Buoys || hidden != null && c.Obj != null && !c.Selected && hidden(c.Obj)) continue;
            _shown.Add(c);
        }
        return _shown;
    }

    /// <summary>An addon's camera (Views, API 9): the world and its labels as in the main view, less what the view switches off.</summary>
    private static void DrawView(SensorViewCameraView view, Camera cam)
    {
        if (!_inMissionBefore || !Plugin.Active) return;
        List<Contact> contacts = _viewContacts;
        try
        {
            if (_material == null) _material = MakeMaterial();
            if (_material == null) return;
            if (Views.Flat) contacts = LayFlat();
            contacts = Shown(contacts, view.Hidden);
            TextGL.Begin(cam);
            if (ViewWorld.On) ViewWorld.Expose();
            if (view.BeforeWorld != null)
            {
                Hook(view.BeforeWorld, cam);
                GL.Clear(true, false, Color.black);
            }
            view.Stacks.Build(cam, contacts, view.GroupOf, view.SymbolPixels > 0f ? view.SymbolPixels : Plugin.IconPixels.Value);
            DrawWorld(cam, view.Salvos, contacts);
            // where everything is in this picture, for clicks on it (the picture may be older than the contacts when clicked)
            view.Drawn.Clear();
            foreach (Contact c in contacts)
            {
                if (c.Obj == null || c.Dead || c.Bare || c.IsCountermeasure || c.IsSurvivor) continue;
                Vector3 sp = cam.WorldToScreenPoint(c.Pos);
                if (sp.z > 0f) view.Drawn.Add((c.Obj, sp, c.Pos));
            }
            Hook(view.AfterWorld, cam);
            if (view.Labels != SensorViewLabels.None) BuildLabels(cam, view.Salvos, contacts);
            TextGL.Flush(_material);
            Opaque();
        }
        catch (Exception e) { Plugin.LogOnce("camera-view-draw", e); }
        finally { RaiseAgain(); }
    }

    /// <summary>A name that speaks for others of its formation too (SymbolStacks): "Ticonderoga +3".</summary>
    private static string AndOthers(string name, int stands) => stands > 1 ? name + " +" + (stands - 1).ToString(CultureInfo.InvariantCulture) : name;

    private static Material _alphaMat;

    /// <summary>Blending wrote see-through spots into the picture's alpha: whoever shows the texture would see its background there.</summary>
    private static void Opaque()
    {
        if (_alphaMat == null)
        {
            Shader ui = Shader.Find("UI/Default");
            if (ui == null) return;
            _alphaMat = new Material(ui) { hideFlags = HideFlags.HideAndDontSave };
            _alphaMat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            _alphaMat.SetInt("_ColorMask", (int)UnityEngine.Rendering.ColorWriteMask.Alpha);
        }
        GL.PushMatrix();
        GL.LoadOrtho();
        try
        {
            if (!_alphaMat.SetPass(0)) return;
            GL.Begin(GL.QUADS);
            GL.Color(Color.white);
            GL.Vertex3(0f, 0f, 0f); GL.Vertex3(0f, 1f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(1f, 0f, 0f);
            GL.End();
        }
        finally { GL.PopMatrix(); }
    }

    private static readonly List<Contact> _flat = new List<Contact>();
    private static readonly List<(ObjectBase obj, bool had, Vector3 shift)> _lowered = new List<(ObjectBase, bool, Vector3)>();

    /// <summary>
    /// The contacts for a map (SensorViewCameraView.FlatContacts): another side's at the height the game's map prints, else on the sea; those drawn at their true place
    /// for the crew alone (Contact.Bare) left out. DrawnShift goes along, so beams and cones start and end there; RaiseAgain puts it back.
    /// </summary>
    private static List<Contact> LayFlat()
    {
        _flat.Clear();
        _lowered.Clear();
        foreach (Contact c in _viewContacts)
        {
            Contact d = c;
            if (c.Bare)
            {
                // strict fair draws yours and your allies' as bare models (the 3D view has them anyway): a map needs their names and symbols. Any
                // other bare one is a missile only its target's crew would see
                if (!OursOrAlly(c.Obj)) continue;
                d.Bare = false;
                d.Line1 = c.Name;
            }
            if (c.Own || c.Obj == null) { _flat.Add(d); continue; }
            // (a height once measured goes on with the contact while it has a fix, as its place does)
            d.Pos.y = ViewRules.Heights == ViewRules.HeightRule.True && !c.LabelOnly ? c.Pos.y : !Views.KnownHeight(c.Obj, out float known) ? 0f : !Plugin.SteadyContacts.Value || !c.Live || c.Ring || c.LabelOnly ? known
                    : known < 0f ? Mathf.Min(0f, c.Obj.transform.position.y) : Mathf.Max(0f, c.Obj.transform.position.y);
            d.Vel.y = 0f;
            bool had = DrawnShift.TryGetValue(c.Obj, out Vector3 was);
            _lowered.Add((c.Obj, had, was));
            DrawnShift[c.Obj] = d.Pos - c.Obj.transform.position;
            _flat.Add(d);
        }
        return _flat;
    }

    private static void RaiseAgain()
    {
        foreach (var (obj, had, shift) in _lowered)
            if (had) DrawnShift[obj] = shift; else DrawnShift.Remove(obj);
        _lowered.Clear();
    }

    private static void Hook(Action<Camera> draw, Camera cam)
    {
        if (draw == null) return;
        _material.SetPass(0);
        GL.PushMatrix();
        try { draw(cam); }
        catch (Exception e) { Plugin.LogOnce("camera-view-hook", e); }
        finally { GL.PopMatrix(); }
    }

    private static ObjectBase PickContact(Camera cam, Vector2 screen, float radius, SalvoGroups salvos, out bool group)
    {
        float best = radius * radius;
        ObjectBase pick = null;
        group = false;
        bool samePicture = salvos.Matches(cam);
        for (int i = 0; i < _contacts.Count; i++)
        {
            Contact c = _contacts[i];
            if (c.Obj == null || c.Dead || c.Bare || c.IsCountermeasure || c.IsBuoy || c.IsMine || c.IsSurvivor) continue;
            if (!(Plugin.AllUnits || c.Own || c.Place == 0)) continue;
            // Respect current contact eligibility and use the symbol position from the picture the player clicked.
            SalvoGroups.Plot p = default;
            bool hasPlot = samePicture && salvos.TryGet(c.Obj, out p);
            if (hasPlot && c.Obj.IsDestroyed) continue;
            Vector3 sp = hasPlot ? p.Screen : cam.WorldToScreenPoint(c.Pos);
            if (sp.z <= 0f) continue;
            float d = ((Vector2)sp - screen).sqrMagnitude;
            if (d < best || (d == best && pick != null && (c.Selected || c.Obj == Spectated)))
            {
                best = d;
                pick = c.Obj;
                group = hasPlot && p.Count != 1;
            }
        }
        return pick;
    }

    // Units the switches for the view in the world leave out (Air, Surface, Neutral ...): an addon's map keeps them, it has layers of its own. With Neutral off every contact marked neutral, or
    // that had said it was, vanished from the map, only its ellipse stayed (user 2026-12-23)
    private static readonly HashSet<ObjectBase> _onlyMaps = new HashSet<ObjectBase>();
    private static readonly Predicate<Contact> _isOnlyMaps = c => c.Obj != null && _onlyMaps.Contains(c.Obj);

    private static void DrawWorld(Camera cam, SalvoGroups salvos, List<Contact> contacts)
    {
        GL.PushMatrix();
        bool lines = false;
        // (try / finally, 2026-11-10: an error part-way used to leave the matrix pushed and a GL.Begin open for the game's own drawing)
        try
        {
            // hybrid view: the game draws the world (terrain, grid, models) itself, so only the overlay passes run here; clear the
            // drawn-model set so symbols are not hidden under models the game drew
            SensorViewCameraView view = Views.Now;
            Models.AtRealPlace = null;   // (set again by Models.Draw, which hybrid view may skip)
            if (view == null && Plugin.HybridView.Value)   // (an addon's camera sees nothing of the game's world: never hybrid)
            {
                Models.Drawn.Clear();
                // our own world layers on top of the game's picture, each by its own setting (to-do 104); the game's depth is cleared
                // first so ours are not cut by its terrain and sea
                bool tOn = Plugin.HybridTerrain.Value, gOn = Plugin.HybridGrid.Value, mOn = Plugin.HybridModels.Value;
                if (tOn || gOn || mOn) GL.Clear(true, false, Color.black);
                bool terrain = tOn && Terrain.Draw(cam);
                if (gOn)
                {
                    if (_depthMaterial == null) _depthMaterial = MakeMaterial(depthTest: true);
                    if (_depthMaterial != null) _depthMaterial.SetPass(0);
                    Scene.DrawGridPass(cam, _ringCenter, _haveRingCenter);
                }
                else Scene.DrawGridPass(cam, _ringCenter, _haveRingCenter, spacingOnly: true);   // nothing drawn: the sonar layer's size
                if (terrain) GL.Clear(true, false, Color.black);
                if (mOn) Models.Draw(cam, contacts);
            }
            else
            {
                // terrain first (depth-tested), then the sea grid tested against it so land hides the grid under it, then the depth is
                // cleared so everything else draws over the terrain as before
                bool world = ViewWorld.On;
                if (world)
                {
                    ViewWorld.DrawSea(view, cam);
                    // (the game's own picture is there with its depth: the grid is hidden by its land; then the land it has not loaded)
                    if (_depthMaterial == null) _depthMaterial = MakeMaterial(depthTest: true);
                    if (_depthMaterial != null) _depthMaterial.SetPass(0);
                    Scene.DrawGridPass(cam, _ringCenter, _haveRingCenter, spacingOnly: !view.Grid);
                    if (view.Ground != null && !ViewWorld.Up && Layers.On(SensorViewLayers.Terrain)) view.Ground.DrawRound(() => ViewWorld.Cover(view, cam));
                    ViewWorld.Step(view.WorldBrightness);
                    GL.Clear(true, false, Color.black);
                }
                bool terrain = !world && (view?.Ground != null ? Layers.On(SensorViewLayers.Terrain) && view.Ground.Draw() : (view == null || view.Terrain) && Terrain.Draw(cam));
                if (terrain && view?.Ground != null && cam.transform.forward.y > 0f) GL.Clear(true, false, Color.black);   // (a map seen from below: the sea bed hides nothing)
                if (_depthMaterial == null) _depthMaterial = MakeMaterial(depthTest: true);
                if (_depthMaterial != null) _depthMaterial.SetPass(0);
                if (!world) Scene.DrawGridPass(cam, _ringCenter, _haveRingCenter, spacingOnly: view != null && !view.Grid);
                if (terrain) GL.Clear(true, false, Color.black);
                if (view == null || view.Models) Models.Draw(cam, contacts);
                else Models.Drawn.Clear();
            }
            if (view == null) SymbolStacks.BuildMain(cam, contacts);
            bool effects = view == null || view.Effects;
            if (effects) Explosions.DrawSolids(cam);
            _material.SetPass(0);
            Scene.Draw(cam, contacts, _ringCenter, _haveRingCenter, salvos);
            _material.SetPass(0);
            if (effects)
            {
                GL.Begin(GL.LINES);
                lines = true;
                Rounds.Draw(cam);
                Explosions.DrawSplashes(cam);
                GL.End();
                lines = false;
                Rounds.DrawTracers();
            }
        }
        finally
        {
            if (lines) GL.End();
            GL.PopMatrix();
        }
    }

    private static Material _depthMaterial;

    private static Material MakeMaterial(bool depthTest = false)
    {
        Shader shader = Shader.Find("Hidden/Internal-Colored");
        if (shader == null)
        {
            Plugin.Log.LogError("Shader Hidden/Internal-Colored not found: the sensor view cannot draw.");
            return null;
        }
        var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        m.SetInt("_ZWrite", 0);
        m.SetInt("_ZTest", (int)(depthTest ? UnityEngine.Rendering.CompareFunction.LessEqual : UnityEngine.Rendering.CompareFunction.Always));
        // depth-tested lines (the grid on the terrain) are pulled a little towards the camera so they sit on the ground, not in it
        if (depthTest && m.HasProperty("_ZBias")) m.SetFloat("_ZBias", -4f);
        return m;
    }

    // ---- labels and the button ------------------------------------------------------------------------------

    // ---- overlay: labels, the button and the filter row, drawn into the main camera's image --------------------

    /// <summary>
    /// Labels are queued here from Camera.onPostRender and drawn by TextGL into the 3D image, so the game's interface (drawn
    /// afterwards by its own UI camera) covers them instead of the other way round.
    /// </summary>
    private static void BuildLabels(Camera cam, SalvoGroups salvos, List<Contact> contacts)
    {
        if (!Layers.On(SensorViewLayers.Labels))   // no text at all
        {
            _placed.Clear();
            Views.Now?.LabelAt.Clear();
            return;
        }
        if (Plugin.LabelsBy.Any || Views.Map) DrawLabels(cam, salvos, contacts);
        else _placed.Clear();
        if (Views.Now != null && Views.Now.Labels != SensorViewLabels.Full) return;   // names only: no ring, layer or note texts
        Scene.DrawRadarRingLabels(cam);
        if (Scene.LayerLabel.HasValue)
        {
            Vector3 lp = cam.WorldToScreenPoint(Scene.LayerLabel.Value.pos);
            if (lp.z > 0f) Shadowed(new Rect(lp.x + 4f, TextGL.Height - lp.y - 8f * TextGL.Scale, 160f, 16f), Scene.LayerLabel.Value.text, Style.Sonar);
        }
        // the same note from several weapons on one course (e.g. "dive") is written once, and a note never covers a label
        _placedNotes.Clear();
        foreach (var note in Scene.Notes)
        {
            Vector3 np = cam.WorldToScreenPoint(note.pos);
            if (np.z <= 0f) continue;
            bool dup = false;
            foreach (var placed in _placedNotes)
                if (placed.text == note.text && (placed.at - (Vector2)np).sqrMagnitude < 24f * 24f) { dup = true; break; }
            if (dup) continue;
            var nr = new Rect(np.x + 4f, TextGL.Height - np.y - 8f * TextGL.Scale, TextGL.Measure(Title(note.text)) + 4f, TextGL.Row);
            bool covers = false;
            if (Plugin.HideOverlappingLabels.Value)
                foreach (Rect p in _placed)
                    if (p.Overlaps(nr)) { covers = true; break; }
            if (covers) continue;
            _placed.Add(nr);
            _placedNotes.Add((note.text, np));
            Shadowed(new Rect(np.x + 6f, TextGL.Height - np.y - 8f * TextGL.Scale, 200f, 16f), note.text, note.col);
        }
        foreach (var fl in Scene.FanLabels)
        {
            Vector3 fp = cam.WorldToScreenPoint(fl.pos);
            if (fp.z > 0f) Shadowed(new Rect(fp.x + 6f, TextGL.Height - fp.y - 8f * TextGL.Scale, 220f, 16f), fl.text, fl.col);
        }
        foreach (var tl in Scene.TurnLabels)
        {
            Vector3 tp = cam.WorldToScreenPoint(tl.pos);
            if (tp.z > 0f) Shadowed(new Rect(tp.x + 8f, TextGL.Height - tp.y - 8f * TextGL.Scale, 60f, 16f), tl.text, Style.Sonar);
        }
        // (a camera view draws no rings, so no distances either)
        if (Views.Now == null && (!Plugin.HybridView.Value || Plugin.HybridGrid.Value) && _haveRingCenter) Scene.DrawRingLabels(cam, _ringCenter, null);
    }

    private static readonly List<(string text, Vector2 at)> _placedNotes = new List<(string, Vector2)>();

    private struct HitRect
    {
        internal Rect R;
        internal Action Act;
        internal bool Drag;   // pressing here and moving drags the panel; a press without moving still runs Act
    }

    // dragging the panel (title bar or main button): offsets live here while the mouse is held, saved to the cfg on release
    private static bool _dragging, _dragMoved;
    private static Vector2 _dragStart;
    private static float _dragOrigX, _dragOrigY, _dragX, _dragY;
    private static Action _dragAct;
    private static float OffX => _dragging ? _dragX : Plugin.ButtonOffsetX.Value;
    private static float OffY => _dragging ? _dragY : Plugin.ButtonOffsetY.Value;

    /// <summary>A panel background colour made see-through by PanelOpacity.</summary>
    private static Color Bg(Color c)
    {
        c.a *= Mathf.Clamp(Plugin.PanelOpacity.Value, 0.15f, 1f);
        return c;
    }

    /// <summary>Text on a see-through panel gets a shadow so it stays readable over the scene.</summary>
    private static bool TextShadow => Plugin.PanelOpacity.Value < 0.9f;

    /// <summary>The clickable rectangles drawn last frame (main-camera pixels, origin top left).</summary>
    private static readonly List<HitRect> _hits = new List<HitRect>();
    private static float _hitW = 1920f, _hitH = 1080f;
    private static Vector2 _mouseCam = new Vector2(-1f, -1f);
    private static bool _mouseOverGameUi, _weSetOverUi;
    private static bool _pressOurs;   // a mouse press that began on the menu or a button: ours until every button is up (to-do 90)
    private static bool _clickArmed, _clickPending;   // to-do 105: a short left click in the open view (see ClickPick)
    private static float _clickAt;
    private static Vector3 _clickPos;
    private static ObjectBase _clickSelBefore;
    private static AccessTools.FieldRef<MouseControlState, bool> _overNoesis, _overContextMenu;
    private static bool _mouseFieldsBound;

    // ---- the main button and the gear (the options menu replaced the old switch panel, user 2026-11-02) --------------------------

    internal static Color ButtonOn = new Color(0.10f, 0.40f, 0.33f, 0.92f), ButtonOff = new Color(0.05f, 0.08f, 0.10f, 0.85f), ButtonTextOn = Color.white, ButtonTextOff = new Color(0.75f, 0.8f, 0.82f, 1f),
        ButtonSigns = new Color(0.72f, 0.78f, 0.80f, 1f), ButtonHint = new Color(0.84f, 0.66f, 0.46f, 1f), ButtonFault = new Color(0.75f, 0.29f, 0.24f, 1f);   // (Values)

    private const float ButtonW = 196f, ButtonH = 24f, GearW = 26f, ArrowW = 16f;

    /// <summary>
    /// The main button (view on / off; drag it to move both) and a gear beside it that opens / closes the options menu
    /// (OptionsMenu). Shift + the toggle key does the same as the gear.
    /// </summary>
    private static void BuildControls()
    {
        _hits.Clear();
        ControlsBottom = 0f;
        if (!Plugin.ShowButton.Value || !SeapowerUI.ViewModels.MainGameViewModel.GetHudVisible()) return;
        _hitW = TextGL.Width;
        _hitH = TextGL.Height;
        float right = _hitW - 8f - OffX, top = 4f + OffY;
        if (right > _hitW - 420f && top < 200f) ControlsBottom = top + ButtonH;   // extension panels in that corner start below it
        // the fold arrow sits at the right end and stays put: folded, it is all that is left (user 2026-11-03)
        bool folded = Plugin.ButtonCollapsed.Value;
        ArrowGL(new Rect(right - ArrowW, top, ArrowW, ButtonH), folded, ToggleFold);
        string note = Time.unscaledTime < _flashUntil ? _flash : Problems.Note;
        if (note != null)
        {
            float nw = TextGL.Measure(note);
            TextGL.Add(right - nw, top + ButtonH + 4f, note, ButtonHint, shadow: true);
        }
        if (folded) return;
        string main = S.Button.F((On ? (Plugin.HybridView.Value ? S.ButtonHybrid : S.ButtonOn) : S.ButtonOff).T, OptionsMenu.KeyName(Plugin.ToggleKey.Value));
        float gx = right - ArrowW - 2f - GearW;
        GearGL(new Rect(gx, top, GearW, ButtonH), OptionsMenu.Open, OptionsMenu.Toggle);
        ButtonGL(new Rect(gx - 2f - ButtonW, top, ButtonW, ButtonH), main, On, Toggle, drag: true);
    }

    /// <summary>A plain gear (user 2026-11-03: "make it simple looking"): a thick ring with six short square teeth, lit while the menu is open.</summary>
    private static void GearGL(Rect r, bool lit, Action act)
    {
        bool hover = !_dragging && !_mouseOverGameUi && r.Contains(_mouseCam);
        CellGL(r, lit, hover);
        Color c = lit || hover ? Color.white : ButtonSigns;
        float x = r.center.x, y = r.center.y;
        const int n = 24;
        foreach (float rad in new[] { 3.2f, 3.8f, 4.4f, 5.0f })
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * i / n, a1 = Mathf.PI * 2f * (i + 1) / n;
                TextGL.Line(x + rad * Mathf.Cos(a0), y + rad * Mathf.Sin(a0), x + rad * Mathf.Cos(a1), y + rad * Mathf.Sin(a1), c);
            }
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.PI * 2f * i / 6f, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            for (float o = -1.2f; o <= 1.21f; o += 0.6f)   // a tooth: parallel strokes 2.4 px wide
                TextGL.Line(x + 4.6f * ca - o * sa, y + 4.6f * sa + o * ca, x + 7f * ca - o * sa, y + 7f * sa + o * ca, c);
        }
        // "!" when anything is off (to-do 68): orange = a hint (e.g. ExtendedGuidance not running), red = something broken
        if (Problems.Any)
        {
            Color bc = Problems.AnyWarning ? ButtonFault : ButtonHint;
            float bw = TextGL.Measure("!") + 5f, bh = TextGL.Size + 2f;
            Rect b = new Rect(r.xMax - bw + 3f, r.y - 4f, bw, bh);
            TextGL.Box(b, Bg(bc));
            TextGL.Add(b.x + (b.width - TextGL.Measure("!")) * 0.5f, b.y + (b.height - TextGL.Size) * 0.5f - 1f, "!", Color.black, shadow: false);
        }
        _hits.Add(new HitRect { R = r, Act = act });
    }

    private static void ToggleFold() { M.MainButton.Value = Plugin.ButtonCollapsed.Value ? M.ButtonMode.Shown : M.ButtonMode.Folded; OptionsMenu.MarkDirty(); }

    /// <summary>The fold arrow: points to the edge (fold away) when open, back out when folded; drag it to move the button.</summary>
    private static void ArrowGL(Rect r, bool folded, Action act)
    {
        bool hover = (_dragging && _dragAct == act) || (!_dragging && !_mouseOverGameUi && r.Contains(_mouseCam));
        CellGL(r, false, hover);
        Color c = hover ? Color.white : ButtonSigns;
        float x = r.center.x, y = r.center.y, d = folded ? -1f : 1f;   // tip to the right when open, to the left when folded
        for (float o = -0.5f; o <= 0.51f; o += 0.5f)
        {
            TextGL.Line(x - 2.5f * d + o, y - 5f, x + 2.5f * d + o, y, c);
            TextGL.Line(x + 2.5f * d + o, y, x - 2.5f * d + o, y + 5f, c);
        }
        _hits.Add(new HitRect { R = r, Act = act, Drag = true });
    }

    /// <summary>A small cell's dark outline and background (green while lit, lighter under the mouse).</summary>
    private static void CellGL(Rect r, bool lit, bool hover)
    {
        Color bg = lit ? ButtonOn : ButtonOff;
        if (hover) bg = new Color(bg.r + 0.08f, bg.g + 0.08f, bg.b + 0.08f, 0.95f);
        TextGL.Box(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), Bg(new Color(0f, 0f, 0f, 0.9f)));
        TextGL.Box(r, Bg(bg));
    }

    private static void ButtonGL(Rect r, string text, bool lit, Action act, bool drag = false)
    {
        bool hover = (_dragging && drag) || (!_dragging && !_mouseOverGameUi && r.Contains(_mouseCam));
        Color bg = lit ? ButtonOn : ButtonOff;
        if (hover) bg = new Color(bg.r + 0.08f, bg.g + 0.08f, bg.b + 0.08f, 0.95f);
        TextGL.Box(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), Bg(new Color(0f, 0f, 0f, 0.9f)));
        TextGL.Box(r, Bg(bg));
        float tw = TextGL.Measure(text);
        TextGL.Add(r.x + Mathf.Max(2f, (r.width - tw) * 0.5f), r.y + (r.height - TextGL.Size) * 0.5f - 1f, text,
            lit ? ButtonTextOn : ButtonTextOff, shadow: TextShadow);
        _hits.Add(new HitRect { R = r, Act = act, Drag = drag });
    }

    /// <summary>The game's own idea of the mouse being over its interface (Noesis hit test, context menu, the bottom bar band).</summary>
    private static bool GameUiUnderMouse()
    {
        if (!Singleton<MouseControlState>.InstanceExists()) return false;
        if (!_mouseFieldsBound)
        {
            _mouseFieldsBound = true;
            try
            {
                _overNoesis = AccessTools.FieldRefAccess<MouseControlState, bool>("_isMouseOverNoesis");
                _overContextMenu = AccessTools.FieldRefAccess<MouseControlState, bool>("_isMouseOverContextMenu");
            }
            catch (Exception e) { Plugin.LogOnce("mouse-fields", e); }
        }
        MouseControlState m = Singleton<MouseControlState>.Instance;
        bool over = (_overNoesis != null && _overNoesis(m)) || (_overContextMenu != null && _overContextMenu(m));
        float scale = Screen.height / 1080f;
        if (Input.mousePosition.y / Mathf.Max(scale, 0.01f) < 35f) over = true;   // MouseControlState treats the bottom band as interface
        return over;
    }

    /// <summary>
    /// Hover and click on the drawn controls. While the mouse is over one (and not over the game's interface) the game is told the
    /// mouse is over a window, so the click does not also go to the 3D world (selecting, waypoints).
    /// </summary>
    private static void UpdateMouse()
    {
        bool overUi = GameUiUnderMouse();
        Vector3 m = Input.mousePosition;
        _mouseCam = new Vector2(m.x * _hitW / Mathf.Max(1, Screen.width), _hitH - m.y * _hitH / Mathf.Max(1, Screen.height));
        _mouseOverGameUi = overUi;
        if (_dragging)
        {
            SetOverUi(true);   // the held mouse stays ours, even over the 3D world
            Vector2 d = _mouseCam - _dragStart;
            if (!_dragMoved && d.sqrMagnitude > 16f) _dragMoved = true;   // 4 px before a press becomes a drag
            if (_dragMoved)
            {
                _dragX = Mathf.Clamp(_dragOrigX - d.x, -4f, Mathf.Max(0f, _hitW - 300f));
                _dragY = Mathf.Clamp(_dragOrigY + d.y, -4f, Mathf.Max(0f, _hitH - 80f));
            }
            if (!Input.GetMouseButton(0))
            {
                _dragging = false;
                if (_dragMoved)
                {
                    Plugin.ButtonOffsetX.Value = Mathf.Round(_dragX);
                    Plugin.ButtonOffsetY.Value = Mathf.Round(_dragY);
                    OptionsMenu.MarkDirty();
                }
                else _dragAct?.Invoke();
            }
            return;
        }
        bool pressed = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
        if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2)) _pressOurs = false;
        // over the options menu: the mouse is ours, IMGUI handles it (no symbol pick, no world click)
        if (OptionsMenu.ContainsMouse())
        {
            if (pressed) _pressOurs = true;
            _clickArmed = false;
            SetOverUi(true);
            return;
        }
        // a press that began on the menu (a slider or the window dragged off its edge) stays ours until it is let go
        if (_pressOurs) { SetOverUi(true); return; }
        int hit = -1;
        if (!overUi)
            for (int i = 0; i < _hits.Count; i++)
                if (_hits[i].R.Contains(_mouseCam)) { hit = i; break; }
        SetOverUi(hit >= 0);
        if (hit >= 0 && pressed) _pressOurs = true;   // the release must not land on the world if the button moves away
        // to-do 105: a short left click on the open view, for ClickPick (LateUpdate, after the game's own pick)
        if (hit < 0 && !overUi && On)
        {
            if (Input.GetMouseButtonDown(0))
            {
                // a click that carries an order (attack, identify, a waypoint / patrol zone being placed, a map tool: the game's
                // interaction state is not the plain one) is not a pick: no ClickPick for it (to-do 124 C1)
                _clickArmed = !OrderPending();
                _clickAt = Time.realtimeSinceStartup;
                _clickPos = m;
                _clickSelBefore = Singleton<RenderPosition>.InstanceExists() ? Singleton<RenderPosition>.Instance.getSelectedObject() : null;
            }
            else if (_clickArmed && Input.GetMouseButtonUp(0))
            {
                _clickArmed = false;
                if (Time.realtimeSinceStartup - _clickAt < 0.2f && (m - _clickPos).sqrMagnitude < 36f) _clickPending = true;
            }
        }
        else if (!Input.GetMouseButton(0)) _clickArmed = false;
        if (hit >= 0 && Input.GetMouseButtonDown(0))
        {
            if (_hits[hit].Drag)
            {
                _dragging = true;
                _dragMoved = false;
                _dragStart = _mouseCam;
                _dragOrigX = _dragX = Plugin.ButtonOffsetX.Value;
                _dragOrigY = _dragY = Plugin.ButtonOffsetY.Value;
                _dragAct = _hits[hit].Act;
            }
            else _hits[hit].Act?.Invoke();
        }
    }

    /// <summary>
    /// The mouse belongs to Sensor View right now (over the menu or a button, or a press that began there). Asked by
    /// <see cref="MouseStatePatch"/> straight after the game worked out its own mouse state, so it holds on the very frame of the
    /// click, with the game's interface hidden too, and whichever of the two Updates ran first (to-do 90).
    /// </summary>
    internal static bool MouseOurs()
    {
        if (!_inMissionBefore || !Plugin.Active) return false;
        if (_dragging || _pressOurs || OptionsMenu.ContainsMouse()) return true;
        if (_mouseOverGameUi) return false;
        Vector3 m = Input.mousePosition;
        var mc = new Vector2(m.x * _hitW / Mathf.Max(1, Screen.width), _hitH - m.y * _hitH / Mathf.Max(1, Screen.height));
        for (int i = 0; i < _hits.Count; i++)
            if (_hits[i].R.Contains(mc)) return true;
        return false;
    }

    /// <summary>
    /// To-do 105 (a target under a beam could not be clicked): the game picks a unit by a ray against its collider, which is tiny for
    /// a far aircraft or missile while the view draws a symbol many times that size. So when a short left click selected nothing new
    /// in the game, the nearest drawn symbol within 18 px of the click is selected instead. Only contacts drawn at their true
    /// position (show-everything mode, own units, precise tracks), so a click never reveals more than the view shows.
    /// </summary>
    /// <summary>
    /// The game waits for a click to place an order: its interaction state (MainGameViewModel.StateManager) is anything but the
    /// plain one (DefaultInteractionState / UnitSelectedState) - attacking, identifying, a waypoint or patrol zone being placed, a map
    /// tool. (Not MouseControlState's action: the game sets it but never reads it, and EngageWith stays set after the order.)
    /// </summary>
    private static bool OrderPending()
    {
        try
        {
            SeapowerUI.ViewModels.MainGameViewModel vm = Globals._mainGameViewModel;   // (the game sets and clears it per mission)
            object state = vm != null ? vm.StateManager?.CurrentState?.Value : null;
            if (state == null) return false;
            string n = state.GetType().Name;
            return n != "DefaultInteractionState" && n != "UnitSelectedState";
        }
        catch (System.Exception e) { Plugin.LogOnce("order-pending", e); return false; }
    }

    private static void ClickPick()
    {
        Camera cam = _camera != null ? _camera : CameraManager.Main;
        if (cam == null || !Singleton<RenderPosition>.InstanceExists()) return;
        if (Singleton<CameraManager>.InstanceExists() && Singleton<CameraManager>.Instance.IsOpticalViewActive) return;
        RenderPosition rp = Singleton<RenderPosition>.Instance;
        ObjectBase now = rp.getSelectedObject();
        Vector2 click = SeapowerUI.Pip3DView.RemapMouse(_clickPos);
        ObjectBase pick = PickContact(cam, click, 18f * Screen.height / 1080f, SalvoGroups.Main, out bool group);
        // In hybrid view the game's pick can hit a model under the group symbol. The visible group gets the click.
        if (!group && !ReferenceEquals(now, _clickSelBefore)) return;
        if (pick == null || ReferenceEquals(pick, now)) return;
        rp.switchToObject(pick, performSmoothMove: false);
    }

    private static void SetOverUi(bool over)
    {
        if (over == _weSetOverUi) return;
        _weSetOverUi = over;
        try
        {
            if (Singleton<MouseControlState>.InstanceExists()) Singleton<MouseControlState>.Instance.setMouseIsOverUIWindow(over);
        }
        catch (Exception e) { Plugin.LogOnce("mouse-over-ui", e); }
    }

    private struct LabelCandidate
    {
        internal float X, Y, W, H, Priority;
        internal int Start, Count;   // lines in _labelLines
        internal ObjectBase SalvoLeader;
        internal Color Col;
        internal float Step;         // pixels from row to row (the layout's LineSpacing)
    }

    private static readonly List<LabelCandidate> _candidates = new List<LabelCandidate>();
    private static readonly List<Rect> _placed = new List<Rect>();
    private static readonly List<(string text, Color col)> _labelLines = new List<(string, Color)>();
    private const float LineStep = 13f;   // (at the standard text size, as a layout's LineSpacing)
    internal static float JoinPixels = 60f;
    private static readonly LabelLines _scratch = new LabelLines();

    private static void Candidate(float x, float y, float priority, Color col, int start, Layout layout,
                                  ObjectBase salvoLeader = null)
    {
        float step = (layout != null ? layout.LineSpacing : LineStep) * TextGL.Scale;
        if (layout != null) { x += layout.OffsetX; y += layout.OffsetY; }
        int count = _labelLines.Count - start;
        if (count <= 0) return;
        float w = 0f, row = 0f;
        int rows = 0;
        for (int i = start; i < _labelLines.Count; i++)
        {
            string text = _labelLines[i].text;
            bool inline = text.Length > 0 && text[0] == Inline;
            string bare = inline ? text.Substring(1) : text;
            float tw = TextGL.Measure(Title(bare));
            if (inline && rows > 0) row += tw;
            else { row = tw; rows++; }
            w = Mathf.Max(w, row);
        }
        _candidates.Add(new LabelCandidate
        {
            X = x, Y = y, W = w, H = TextGL.Row + (rows - 1) * step, Priority = priority, Start = start, Count = count, Col = col,
            Step = step, SalvoLeader = salvoLeader,
        });
    }

    /// <summary>
    /// Contact labels and weapon-end markers, decluttered: labels are placed most important first and a label that would overlap one
    /// already placed is left out (its symbol stays). Order: the spectated unit, own units and weapons heading for the spectated unit,
    /// end markers, then everything else nearest first. Each label is a stack of lines, one stat per line, each with its own colour.
    /// </summary>
    private static void DrawLabels(Camera cam, SalvoGroups salvos, List<Contact> contacts)
    {
        _candidates.Clear();
        _labelLines.Clear();
        ObjectBase spec = Spectated;
        SensorViewCameraView view = Views.Now;
        if (view != null ? view.EveryLabel : Plugin.EveryLabel.Value) { EveryLabel(cam, view, salvos, contacts); return; }
        bool names = view != null && view.Labels == SensorViewLabels.Names;
        for (int i = 0; i < Markers.Count && !names; i++)
        {
            Marker m = Markers[i];
            Vector3 mp = cam.WorldToScreenPoint(m.Pos);
            if (mp.z <= 0f) continue;
            float fade = Mathf.Clamp01((m.Until - Time.unscaledTime) / Mathf.Max(1f, m.Life));
            Color mc = m.Color;
            mc.a = Mathf.Max(0.2f, fade);
            int st = _labelLines.Count;
            Layout ml = Layouts.For("marker", null);
            LF.Begin(null, true);
            if (m.Count > 1) LF.Set("count", m.Count.ToString(CultureInfo.InvariantCulture));
            LF.Set("name", m.Name);
            LF.Set("reason", m.Why);
            _scratch.Clear();
            ml?.Render(LF, _scratch);
            if (_scratch.Count > 0) Extensions.Label(null, true, true, false, _scratch, 0, marker: true);
            _labelLines.AddRange(_scratch);
            Candidate(mp.x + Scene.SymbolPixelsAt(cam, mp.z) + 4f, TextGL.Height - mp.y - 8f * TextGL.Scale, 2000f + mp.z, mc, st, ml);
        }
        foreach (var tl in Scene.TowLabels)
        {
            if (names) break;
            // (only drawn tows add labels: each kind is checked where it is drawn, Scene.DrawTow / FixedMad)
            Vector3 tp = cam.WorldToScreenPoint(tl.pos);
            if (tp.z <= 0f) continue;
            int st = _labelLines.Count;
            Layout tw = Layouts.For("towed", null);
            LF.Begin(null, true);
            LF.Set("name", tl.text);
            LF.Set("activesonar", tl.text2, Style.Alert);
            _scratch.Clear();
            tw?.Render(LF, _scratch);
            _labelLines.AddRange(_scratch);
            Candidate(tp.x + Scene.SymbolPixelsAt(cam, tp.z) * 0.6f + 4f, TextGL.Height - tp.y - 8f * TextGL.Scale, 1500f + tp.z, tl.col, st, tw);
        }
        bool labels = Features.Ours(Feature.Labels);
        for (int i = 0; i < contacts.Count && labels; i++)
        {
            Contact c = contacts[i];
            if (string.IsNullOrEmpty(c.Line1) || c.LineCount <= 0 && !names) continue;
            if (!names && !Labelled(c)) continue;
            bool hasPlot = salvos.TryGet(c.Obj, out SalvoGroups.Plot p);
            if (hasPlot && p.Count == 0) continue;
            int stands = SymbolStacks.Now.Of(c.Obj);
            if (stands == 0) continue;   // (its formation has one label there)
            Vector3 sp = hasPlot ? salvos.LabelPlace(p) : cam.WorldToScreenPoint(c.Pos);
            if (sp.z <= 0f) continue;
            Color col = c.Color;
            if (!c.Live) col.a = 0.55f;
            col.a *= 1f - c.Dim;
            float priority = 3000f + sp.z;
            if (c.Obj != null && c.Obj == spec) priority = 0f;
            else if (c.Selected) priority = 1f;
            else if (c.Own || (c.Obj is WeaponBase w && spec != null && w.CurrentIntendedTargetObject == spec)) priority = 1000f + sp.z;
            int st = _labelLines.Count;
            float beside = Scene.SymbolPixelsAt(cam, sp.z);
            if (Views.Map && Models.Drawn.Contains(c.Obj))
                beside = Views.Miniature(c.Obj) > 0f ? Views.Miniature(c.Obj) * 0.5f   // (else clear of the brackets round a model at true size)
                       : Mathf.Max(beside, Models.RadiusOf(c.Obj) * 1.1f * cam.pixelHeight / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * sp.z));
            if (names && !(c.LineCount > 0 && view.Detailed != null && view.Detailed(c.Obj)))
            {
                // a map's short label: the name; single weapons, buoys and decoys none (their symbols say enough), a salvo its count
                if (p.Count > 1) _labelLines.Add((p.CountedLine, default));
                else if (c.IsWeapon || c.IsCountermeasure || c.IsBuoy || c.IsMine) continue;
                else _labelLines.Add((AndOthers(c.Line1, stands), default));
                Candidate(sp.x + beside + 4f, TextGL.Height - sp.y - 8f * TextGL.Scale, priority, col, st, null, salvoLeader: p.Count > 1 ? c.Obj : null);
                continue;
            }
            for (int k = c.LineStart; k < c.LineStart + c.LineCount; k++)
            {
                var line = Lines[k];
                if (p.Count > 1 && k == p.LabelLine) line.text = p.CountedLine;
                _labelLines.Add(stands > 1 ? Called(line, Lines.Kinds[k], c.Line1, AndOthers(c.Line1, stands)) : line);
            }
            // (the heading needle is drawn with the symbol, Scene.Symbol)
            Candidate(sp.x + beside + 4f, TextGL.Height - sp.y - 8f * TextGL.Scale, priority, col, st, c.Layout,
                salvoLeader: p.Count > 1 ? c.Obj : null);
        }
        _candidates.Sort((a, b) => a.Priority.CompareTo(b.Priority));
        _placed.Clear();
        foreach (LabelCandidate l in _candidates)
        {
            var r = new Rect(l.X - 2f, l.Y, l.W + 4f, l.H);
            bool overlaps = false;
            if (Plugin.HideOverlappingLabels.Value)
                foreach (Rect p in _placed)
                    if (p.Overlaps(r)) { overlaps = true; break; }
            if (overlaps) continue;
            _placed.Add(r);
            if (l.SalvoLeader != null) salvos.PlaceLabel(l.SalvoLeader);
            Rows(l.Start, l.Count, l.X, l.Y, l.Step, l.Col);
        }
    }

    /// <summary>Writes lines of _labelLines, one below the other (those marked Inline go on in the row).</summary>
    private static void Rows(int start, int count, float left, float top, float step, Color col)
    {
        int row = -1;
        float x = left;
        for (int k = 0; k < count; k++)
        {
            var line = _labelLines[start + k];
            Color lc = line.col.a > 0f ? new Color(line.col.r, line.col.g, line.col.b, line.col.a * col.a) : col;
            string text = line.text;
            bool inline = text.Length > 0 && text[0] == Inline && row >= 0;
            if (text.Length > 0 && text[0] == Inline) text = text.Substring(1);
            if (!inline) { row++; x = left; }
            Shadowed(new Rect(x, top + row * step, 0f, 16f), text, lc);
            x += TextGL.Measure(Title(text));
        }
    }

    // ---- every label (LabelField) ----

    private struct EveryItem
    {
        internal object Key;
        internal string Name, Group;
        internal Vector2 At;
        internal float Beside, Low, Priority, Step;
        internal Color Col;
        internal bool Now, Fixed;                    // Fixed: one text whatever the room (end marks, towed gear)
        internal int Short, ShortCount, Full, FullCount;   // in _labelLines
        internal ObjectBase SalvoLeader;
    }

    private static readonly List<EveryItem> _every = new List<EveryItem>();
    private static readonly List<LabelField.Want> _wants = new List<LabelField.Want>();
    private static readonly LabelField _mainField = new LabelField();
    private static float _mainSolveAt;

    /// <summary>The room lines take.</summary>
    private static Vector2 Extent(int start, int count, float step)
    {
        float w = 0f, row = 0f;
        int rows = 0;
        for (int i = start; i < start + count; i++)
        {
            string text = _labelLines[i].text;
            bool inline = text.Length > 0 && text[0] == Inline;
            if (inline) text = text.Substring(1);
            float tw = TextGL.Measure(Title(text));
            if (inline && rows > 0) row += tw;
            else { row = tw; rows++; }
            w = Mathf.Max(w, row);
        }
        return rows == 0 ? default : new Vector2(w + 2f, TextGL.Row + (rows - 1) * step);
    }

    /// <summary>
    /// Labels for every contact in the picture, none left out (user 2026-12-22): what they say and where they stand by LabelField, worked out five times a
    /// second (at once for somebody new); in between they go along with their symbols.
    /// </summary>
    private static void EveryLabel(Camera cam, SensorViewCameraView view, SalvoGroups salvos, List<Contact> contacts)
    {
        LabelField field = view != null ? view.Field : _mainField;
        ObjectBase spec = Spectated;
        _every.Clear();
        _placed.Clear();
        float width = TextGL.Width, height = TextGL.Height;
        bool labels = Features.Ours(Feature.Labels);
        for (int i = 0; i < contacts.Count && labels; i++)
        {
            Contact c = contacts[i];
            if (c.Obj == null || string.IsNullOrEmpty(c.Line1) || !Labelled(c)) continue;
            int stands = SymbolStacks.Now.Of(c.Obj);
            if (stands == 0) continue;   // (its formation has one label there)
            bool hasPlot = salvos.TryGet(c.Obj, out SalvoGroups.Plot p);
            if (hasPlot && p.Count == 0) continue;   // (one symbol and one label stand for the salvo)
            Vector3 sp = hasPlot ? salvos.LabelPlace(p) : cam.WorldToScreenPoint(c.Pos);
            if (sp.z <= 0f || sp.x < 0f || sp.y < 0f || sp.x > width || sp.y > height) continue;
            Color col = c.Color;
            if (!c.Live) col.a = 0.55f;
            col.a *= 1f - c.Dim;
            if (col.a < 0.02f) continue;
            float beside = Scene.SymbolPixelsAt(cam, sp.z);
            if (Views.Map && Models.Drawn.Contains(c.Obj))
                beside = Mathf.Max(beside, Views.Miniature(c.Obj) > 0f ? Views.Miniature(c.Obj) * 0.5f
                       : Models.RadiusOf(c.Obj) * 1.1f * cam.pixelHeight / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * sp.z));
            bool now = c.Selected || c.Obj == spec || view?.Detailed != null && view.Detailed(c.Obj);
            // (a map with a style of its own has lines of its own; what has none - decoys, mines, survivors - the usual ones)
            bool styled = view != null && view.OwnStyle && c.MapCount > 0;
            Layout layout = styled ? c.MapLayout : c.Layout;
            int first = styled ? c.MapStart : c.LineStart, lines = styled ? c.MapCount : c.LineCount;
            string called = view?.NameOf?.Invoke(c.Obj);
            if (string.IsNullOrEmpty(called) || called == c.Line1) called = null;
            if (stands > 1 && view?.NameOf == null) called = AndOthers(c.Line1, stands);   // (a map that has names of its own says it in them)
            var it = new EveryItem
            {
                Key = c.Obj, Name = p.Count > 1 ? p.CountedLine : called ?? c.Line1, Group = p.Count > 1 || !(view != null ? view.GroupWeaponLabels : Plugin.GroupSalvos.Value) || !c.IsWeapon ? null : (c.Own ? "own " : c.Rel + " ") + c.Line1, At = new Vector2(sp.x, height - sp.y), Beside = beside, Col = col,
                Now = now, Step = (layout != null ? layout.LineSpacing : LineStep) * TextGL.Scale, SalvoLeader = p.Count > 1 ? c.Obj : null,
                // who matters most is placed first: it stands nearest to its symbol and says most
                Priority = (c.Selected || c.Obj == spec ? 0f : now ? 1f : c.Obj is WeaponBase w && spec != null && w.CurrentIntendedTargetObject == spec ? 500f : c.Own ? 1000f : c.Dead ? 4000f
                    : c.IsCountermeasure || c.IsBuoy || c.IsMine || c.IsSurvivor ? 3000f : c.IsWeapon ? 2500f : c.Obj is LandUnit ? 2600f : c.Domain == 1 ? 2000f : 2100f) + (c.Obj.GetInstanceID() & 1023) * 0.0005f,
            };
            it.Short = _labelLines.Count;
            int shortFrom = styled ? c.MapStart + c.MapCount : c.ShortStart, shortTo = shortFrom + (styled ? c.MapShort : c.ShortCount);
            if (p.Count <= 1) for (int k = shortFrom; k < shortTo; k++) _labelLines.Add(Called(Lines[k], Lines.Kinds[k], c.Line1, called));
            it.ShortCount = _labelLines.Count - it.Short;
            it.Full = _labelLines.Count;
            Aside(view?.Head, c, col);
            for (int k = first; k < first + lines; k++)
            {
                var line = Lines[k];
                if (p.Count > 1 && k == p.LabelLine) line.text = p.CountedLine;
                _labelLines.Add(Called(line, Lines.Kinds[k], c.Line1, called));
            }
            if (lines > 0) Aside(view?.Foot, c, col);
            it.FullCount = _labelLines.Count - it.Full;
            _every.Add(it);
        }
        for (int i = 0; i < Markers.Count; i++)
        {
            Marker m = Markers[i];
            Vector3 mp = cam.WorldToScreenPoint(m.Pos);
            if (mp.z <= 0f || mp.x < 0f || mp.y < 0f || mp.x > width || mp.y > height) continue;
            Color mc = m.Color;
            mc.a = Mathf.Max(0.2f, Mathf.Clamp01((m.Until - Time.unscaledTime) / Mathf.Max(1f, m.Life)));
            LF.Begin(null, true);
            if (m.Count > 1) LF.Set("count", m.Count.ToString(CultureInfo.InvariantCulture));
            LF.Set("name", m.Name);
            LF.Set("reason", m.Why);
            Layout ml = Layouts.For("marker", null);
            _scratch.Clear();
            ml?.Render(LF, _scratch);
            if (_scratch.Count > 0) Extensions.Label(null, true, true, false, _scratch, 0, marker: true);
            Fixed((m.Name, m.Id), new Vector2(mp.x, height - mp.y), Scene.SymbolPixelsAt(cam, mp.z), 3500f + i * 0.001f, mc, ml);
        }
        for (int i = 0; i < Scene.TowLabels.Count; i++)
        {
            var tl = Scene.TowLabels[i];
            Vector3 tp = cam.WorldToScreenPoint(tl.pos);
            if (tp.z <= 0f || tp.x < 0f || tp.y < 0f || tp.x > width || tp.y > height) continue;
            LF.Begin(null, true);
            LF.Set("name", tl.text);
            LF.Set("activesonar", tl.text2, Style.Alert);
            Layout tw = Layouts.For("towed", null);
            _scratch.Clear();
            tw?.Render(LF, _scratch);
            Fixed((tl.text, (float)i), new Vector2(tp.x, height - tp.y), Scene.SymbolPixelsAt(cam, tp.z) * 0.6f, 2800f + i * 0.001f, tl.col, tw);
        }

        float time = Time.unscaledTime;
        bool solve = time >= (view != null ? view.SolveAt : _mainSolveAt);
        for (int i = 0; i < _every.Count && !solve; i++) solve = !field.TryGet(_every[i].Key, out _);
        if (solve)
        {
            _wants.Clear();
            // (a map's camera looks at everything from one distance: so many pixels a mile)
            float link = view == null || view.GroupWeaponsWithinNm <= 0f ? 0f : Mathf.Min(200f, view.GroupWeaponsWithinNm * UnitsPerNm * height / Mathf.Max(1e-3f, cam.orthographic ? 2f * cam.orthographicSize : 1e9f));
            foreach (EveryItem it in _every)
            {
                Vector2 name = it.Fixed ? Extent(it.Full, it.FullCount, it.Step) : new Vector2(TextGL.Measure(Title(it.Name)) + 2f, TextGL.Row);
                Vector2 one = it.ShortCount > 0 ? Extent(it.Short, it.ShortCount, it.Step) : default;
                if (one.x < name.x + 4f) one = default;   // (nothing to add to the name)
                _wants.Add(new LabelField.Want
                {
                    Key = it.Key, Group = it.Group, Link = link, At = it.At, Beside = it.Beside, Priority = it.Priority, Name = name, Short = one, Now = it.Now,
                    Full = it.Fixed || it.FullCount == 0 ? default : Extent(it.Full, it.FullCount, it.Step), Most = it.Fixed ? 0 : it.Now || view == null || view.WholeLabels ? 2 : 1,
                });
            }
            field.Together = view != null ? view.GroupWeaponsWithinPixels : JoinPixels;
            field.Scale = TextGL.Scale;
            field.Solve(_wants, width, height, time);
            if (view != null) view.SolveAt = time + 0.2f; else _mainSolveAt = time + 0.2f;
        }

        view?.LabelAt.Clear();
        // those that lie over others first and fainter, the free ones over them
        for (int pass = 0; pass < 2; pass++)
        foreach (EveryItem it in _every)
        {
            if (!field.TryGet(it.Key, out LabelField.Spot s) || s.With != null || s.Forced != (pass == 0)) continue;
            Color ink = it.Col;
            if (s.Forced) ink.a *= it.Now ? 1f : Mathf.Lerp(0.75f, 0.3f, s.Under / 4f);
            var r = new Rect(it.At + s.Off, s.Size);
            _placed.Add(r);
            if (it.SalvoLeader != null) salvos.PlaceLabel(it.SalvoLeader);
            if (!it.Fixed && it.Key is ObjectBase whose) view?.LabelAt.Add((whose, r, !s.Forced));
            if (it.Fixed || s.Level == 2 && it.FullCount > 0) Rows(it.Full, it.FullCount, r.x, r.y, it.Step, ink);
            else if (s.Level == 1 && it.ShortCount > 0 && Counted(it.Short, s.Count)) Rows(it.Short, it.ShortCount, r.x, r.y, it.Step, ink);
            else Shadowed(new Rect(r.x, r.y, r.width, 16f), s.Count > 1 ? s.Count.ToString(CultureInfo.InvariantCulture) + "x " + it.Name : it.Name, ink);
        }
    }

    /// <summary>The unit's or weapon's own Labels switch - the view in the world's; a map has one for all (its layer), only decoys keep theirs.</summary>
    private static bool Labelled(Contact c) => c.IsBuoy && !c.Selected && c.Obj != Spectated && !(Views.Map ? Views.Now.BuoyLabels : M.Sonobuoys.Value == M.BuoyMode.Labels) ? false : Views.Map && !c.IsCountermeasure || Plugin.LabelsBy.On(Cats.Of(c.Obj));

    /// <summary>A label line with the name a map has for the unit (SensorViewCameraView.NameOf) in place of the view's.</summary>
    private static (string text, Color col) Called((string text, Color col) line, string kind, string name, string called)
    {
        if (called == null || kind != "name" || string.IsNullOrEmpty(name)) return line;
        int at = line.text.IndexOf(name, StringComparison.Ordinal);
        if (at >= 0) line.text = line.text.Substring(0, at) + called + line.text.Substring(at + name.Length);
        return line;
    }

    /// <summary>A map's own rows above or below a whole label, paler than the rest of it.</summary>
    private static void Aside(Func<ObjectBase, string> text, Contact c, Color col)
    {
        string t = text?.Invoke(c.Obj);
        if (string.IsNullOrEmpty(t)) return;
        Color pale = Color.Lerp(col, new Color(0.82f, 0.88f, 0.9f), 0.65f);
        pale.a = 0.92f;
        int cut;
        for (; (cut = t.IndexOf('\n')) >= 0; t = t.Substring(cut + 1)) _labelLines.Add((t.Substring(0, cut), pale));
        _labelLines.Add((t, pale));
    }

    /// <summary>"3x " before a line that stands for several.</summary>
    private static bool Counted(int line, int count)
    {
        if (count > 1) { var l = _labelLines[line]; l.text = count.ToString(CultureInfo.InvariantCulture) + "x " + l.text; _labelLines[line] = l; }
        return true;
    }

    /// <summary>A text of its own among them: what _scratch holds.</summary>
    private static void Fixed(object key, Vector2 at, float beside, float priority, Color col, Layout layout)
    {
        if (_scratch.Count == 0) return;
        int start = _labelLines.Count;
        _labelLines.AddRange(_scratch);
        _every.Add(new EveryItem { Key = key, At = at, Beside = beside, Priority = priority, Col = col, Fixed = true, Full = start, FullCount = _labelLines.Count - start, Step = (layout != null ? layout.LineSpacing : LineStep) * TextGL.Scale });
    }

    /// <summary>Queues a label with a drop shadow; r is in main-camera pixels with the origin top left.</summary>
    internal static void Shadowed(Rect r, string text, Color col)
    {
        TextGL.Add(r.x, r.y, Title(text), col);
    }

    private static readonly Dictionary<string, string> _titles = new Dictionary<string, string>();
    private static int _titlesVersion = -1;
    private static readonly HashSet<string> _keepLower = new HashSet<string>
    {
        "kts", "kt", "ft", "nm", "km", "m", "s", "h", "x", "deg", "db", "in", "on", "of", "to", "at", "by", "from", "and", "or", "the", "a", "an", "per",
    };

    /// <summary>
    /// Label text with each word capitalised ("snake search" -> "Snake Search"); units and small words stay lower case (except as
    /// the first word), words that already have capitals and numbers are left as they are.
    /// </summary>
    internal static string Title(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (_titlesVersion != Tx.Version) { _titles.Clear(); _titlesVersion = Tx.Version; }
        if (_titles.TryGetValue(text, out string done)) return done;
        // the text table's [Replace] pairs (game names, words), then each word capitalised unless [Options] TitleCase = false
        string source = text;
        text = Tx.Replace(text);
        if (!Tx.TitleCase)
        {
            if (_titles.Count > 4000) _titles.Clear();
            _titles[source] = text;
            return text;
        }
        var sb = new System.Text.StringBuilder(text.Length);
        int i = 0;
        bool firstWord = true;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i])) { sb.Append(text[i++]); continue; }
            int j = i;
            while (j < text.Length && !char.IsWhiteSpace(text[j])) j++;
            string word = text.Substring(i, j - i);
            int letter = 0;
            while (letter < word.Length && !char.IsLetterOrDigit(word[letter])) letter++;
            bool plain = letter < word.Length && char.IsLower(word[letter]);
            for (int k = letter; k < word.Length && plain; k++) if (char.IsUpper(word[k])) plain = false;
            string core = word.Substring(letter).TrimEnd(')', ',', ':', '.');
            if (plain && (firstWord || !_keepLower.Contains(core.ToLowerInvariant())))
                word = word.Substring(0, letter) + char.ToUpperInvariant(word[letter]) + word.Substring(letter + 1);
            sb.Append(word);
            firstWord = false;
            i = j;
        }
        string result = sb.ToString();
        if (_titles.Count > 4000) _titles.Clear();
        _titles[source] = result;
        return result;
    }
}

/// <summary>Every colour the sensor view uses, read from SensorViewColors.cfg (hex RRGGBB or RRGGBBAA) and re-read at each mission start.</summary>
internal static class Style
{
    internal static Color Background, Grid, Ring;
    internal static Color Own, Friendly, Hostile, Neutral, Unknown;
    internal static Color TowedArray, DippingSonar, Vds, TowedCable, TowedDecoy, RadioCommand;
    internal static Color Radar, Sonar, Seeker, Receive, Datalink, Countermeasure, Spoofed, Explosion, Dud, Shell, GuidedShell, Ciws, Destroyed, Swarm, Buoy, Laser, Splash, Mine, Jamming, Survivors, Mad, Fire, Alert, Surfaced, Warning;

    private static ConfigFile _file;
    private static readonly List<(ConfigEntry<string> entry, string name, string fallback, int slot)> _entries =
        new List<(ConfigEntry<string>, string, string, int)>();
    private static readonly HashSet<string> _warned = new HashSet<string>();

    internal static void Init()
    {
        _file = new ConfigFile(Plugin.SettingsFile(Entry.Guid + ".colors.cfg", "SensorViewColors.cfg"), true);
        _file.SaveOnConfigSet = false;   // one write at the end, not one per colour (see Plugin.Init)
        Bind("Scene", "Background", "040A0C", "Background behind everything.", 0);
        Bind("Scene", "Grid", "1A7361", "Sea grid lines.", 1);
        Bind("Scene", "RangeRings", "2EB38C", "Range rings, bearing ticks and their labels.", 2);
        Bind("Contacts", "Own", "59CCFF", "Your own side's units (the force you command) and your allies'.", 3);
        Bind("Contacts", "Hostile", "FF4738", "Hostile units.", 5);
        Bind("Contacts", "Neutral", "73FF99", "Neutral units.", 6);
        Bind("Contacts", "Unknown", "FFD933", "Units whose side is not known.", 7);
        Bind("Sensors", "Radar", "59FF8C", "Everything radar: fire-control and illuminator cones, radar seeker cones, radar range rings.", 8);
        Bind("Sensors", "Sonar", "4DA6FF", "Active sonar rings and sonar seeker cones.", 9);
        Bind("Sensors", "InfraredSeeker", "FFBF33", "Infra-red, TV and laser seeker cones.", 10);
        Bind("Sensors", "SemiActiveReceiveLink", "FFE14D", "Receive cones of illuminated seekers (semi-active radar / laser): from the target into the seeker head (yellow).", 11);
        Bind("Sensors", "Datalink", "BFE6FF", "Dashed datalink link and solid wire from the missile tail.", 12);
        Bind("Sensors", "RadioCommand", "59FF8C", "Dashed radio-command link from the guiding unit to its missile (SS-N-14, SA-N-1/3/4, SA-2, Walleye II ...).", 41);
        Bind("Contacts", "Countermeasure", "FFF000", "Chaff, decoys and noisemakers: circle and label.", 14);
        Bind("Sensors", "Spoofed", "FF8C1A", "End marker of a weapon that was decoyed.", 15);
        Bind("Sensors", "Explosion", "FF2A1F", "The expanding blast sphere.", 16);
        Bind("Sensors", "DudExplosion", "8C8C8C", "The small sphere of a warhead that malfunctioned.", 17);
        Bind("Sensors", "Laser", "FF3B5C", "Laser designator beams and their spot.", 24);
        Bind("Sensors", "ShellSplash", "D6F2FF", "Rounds and weapons that hit the sea instead of something: a splash ring and a water column.", 25);
        Bind("Contacts", "Survivors", "A6A6A6", "Life rafts: downed aircrew and ships' survivors (symbol, model glow, label).", 28);
        Bind("Sensors", "Jamming", "FF66FF", "Offensive jamming wedge on the sea, and the zigzag of defensive jamming to a weapon.", 27);
        Bind("Contacts", "SeaMine", "FFB0B0", "Sea mines (symbol and label).", 26);
        Bind("Contacts", "Sonobuoy", "7FE0D0", "Other sides' sonobuoys (your own use the Own colour).", 23);
        Bind("Contacts", "Destroyed", "9A9A9A", "Destroyed / sinking units: model glow, symbol and label.", 21);
        Bind("Sensors", "SwarmLink", "C58CFF", "Dashed links between the leader of a missile group (SS-N-12, SS-N-19 ...) and its members.", 22);
        Bind("Sensors", "GunShell", "FFD84D", "Gun shells: streak and hot head.", 19);
        Bind("Sensors", "GuidedShell", "FF3030", "Guided gun shells (laser-guided, and radio-command with the Guided Shells mod): streak, head and aim cross.", 36);
        Bind("Contacts", "Fire", "FF5A1F", "Fires on board: the rising boxes over each burning compartment (they start yellow-white and turn red as they rise).", 30);
        Bind("Sensors", "MadBird", "FF9F1A", "Towed magnetic anomaly detector (MAD bird) cable and its end.", 29);
        Bind("Sensors", "CiwsRound", "FF8C33", "CIWS rounds: streaks and the faint line along the stream.", 20);
        Bind("Contacts", "Alert", "FF9A1F", "Orange label lines: Emission, Active Sonar, Cavitating (and the cavitation bubble rings, the VDS Active Sonar line).", 31);
        Bind("Contacts", "Surfaced", "FF3B30", "Red depth line of a submarine on the surface: \"Depth: 0ft SURFACED\".", 32);
        Bind("Sensors", "TowedArray", "4DA6FF", "Towed sonar arrays: the end mark and label (it was the Sonar colour).", 37);
        Bind("Sensors", "DippingSonar", "4DA6FF", "A helicopter's lowered sonar: its glowing model and label (it was the Sonar colour).", 42);
        Bind("Sensors", "Vds", "4DA6FF", "Variable depth sonar bodies: the end mark and label (its Active Sonar line stays Alert orange).", 38);
        Bind("Sensors", "TowedDecoy", "FFF000", "Towed torpedo decoys (Nixie-type): the end mark, pulse and label (it was the Countermeasure colour).", 40);
        Bind("Sensors", "TowedCable", "4DA6FF", "Tow cables of arrays, VDS, dipping sonars and towed decoys (the MAD bird's cable stays MadBird).", 39);
        Bind("Contacts", "Warning", "FF3B30", "Red label text: a torpedo's WIRE OUT.", 33);
        // (as on the game's map: green is neutral, an ally has your colour; user 2026-12-23: "there is no friendly, green is neutral")
        var palette = _file.Bind("Contacts", "Palette", 1, "(which standard colours this file began with; leave it)");
        if (palette.Value < 2)
        {
            if (EntryNamed("Neutral") is ConfigEntry<string> neutral && neutral.Value.Trim().ToUpperInvariant() == "D9D9D9") neutral.Value = "73FF99";
            palette.Value = 2;
        }
        _file.SaveOnConfigSet = true;
        try { _file.Save(); } catch (Exception e) { Plugin.LogOnce("colours-save", e); }
        Load();
    }

    private static void Bind(string section, string key, string fallback, string description, int slot)
    {
        var entry = _file.Bind(section, key, fallback, description + " Hex RRGGBB or RRGGBBAA.");
        _entries.Add((entry, section + "." + key, fallback, slot));
    }

    internal static bool Owns(ConfigEntryBase e) => e != null && ReferenceEquals(e.ConfigFile, _file);

    /// <summary>Every colour entry with its section (Scene / Contacts / Sensors), for the options menu.</summary>
    internal static IEnumerable<(ConfigEntry<string> entry, string section)> Entries
    {
        get { foreach (var e in _entries) yield return (e.entry, e.entry.Definition.Section); }
    }

    /// <summary>The colour entry with this key ("Radar", "WakeBubble" ...), for a menu row's colour box; null if none.</summary>
    internal static ConfigEntry<string> EntryNamed(string key)
    {
        foreach (var e in _entries) if (e.entry.Definition.Key == key) return e.entry;
        return null;
    }

    /// <summary>Re-read the colour fields from the entries (after the menu changed one).</summary>
    internal static void Apply() => Load();

    internal static void Save() => _file?.Save();

    internal static void SetSaveOnSet(bool on)
    {
        if (_file != null) _file.SaveOnConfigSet = on;
    }

    internal static void Reload()
    {
        if (_file == null) return;
        try { _file.Reload(); } catch (Exception e) { Plugin.Log.LogWarning("Could not re-read SensorViewColors.cfg: " + e.Message); }
        Load();
    }

    private static void Load()
    {
        foreach (var item in _entries)
        {
            Color c = Parse(item.entry.Value, item.fallback, item.name);
            switch (item.slot)
            {
                case 0: Background = c; break;
                case 1: Grid = c; break;
                case 2: Ring = c; break;
                case 3: Own = Friendly = c; break;
                case 5: Hostile = c; break;
                case 6: Neutral = c; break;
                case 7: Unknown = c; break;
                case 8: Radar = c; break;
                case 9: Sonar = c; break;
                case 10: Seeker = c; break;
                case 11: Receive = c; break;
                case 12: Datalink = c; break;
                case 14: Countermeasure = c; break;
                case 15: Spoofed = c; break;
                case 16: Explosion = c; break;
                case 17: Dud = c; break;
                case 19: Shell = c; break;
                case 20: Ciws = c; break;
                case 21: Destroyed = c; break;
                case 22: Swarm = c; break;
                case 23: Buoy = c; break;
                case 24: Laser = c; break;
                case 25: Splash = c; break;
                case 26: Mine = c; break;
                case 27: Jamming = c; break;
                case 28: Survivors = c; break;
                case 29: Mad = c; break;
                case 30: Fire = c; break;
                case 31: Alert = c; break;
                case 32: Surfaced = c; break;
                case 33: Warning = c; break;
                case 36: GuidedShell = c; break;
                case 37: TowedArray = c; break;
                case 38: Vds = c; break;
                case 39: TowedCable = c; break;
                case 40: TowedDecoy = c; break;
                case 41: RadioCommand = c; break;
                case 42: DippingSonar = c; break;
            }
        }
        Background.a = 1f;
    }

    private static Color Parse(string text, string fallback, string name)
    {
        string t = (text ?? "").Trim().TrimStart('#');
        if (ColorUtility.TryParseHtmlString("#" + t, out Color c)) return c;
        if (_warned.Add(name)) Plugin.Log.LogWarning($"SensorViewColors.cfg: '{text}' for {name} is not a hex colour, using {fallback}");
        ColorUtility.TryParseHtmlString("#" + fallback, out c);
        return c;
    }
}

/// <summary>
/// To-do 90 (a click on the Sensor View menu or buttons also moved the game's camera / selected in the world). The game decides once
/// a frame whether the mouse is on its interface (MouseControlState.OnUpdate); Sensor View's own flag (setMouseIsOverUIWindow) only
/// counts there while the game's HUD is shown and is a frame late when the game's Update runs first. So right after the game's
/// decision: if the mouse is Sensor View's, the state is "interface" and the camera takes no mouse. OnUpdate has no try / foreach
/// (the HarmonyX leave bug does not apply).
/// </summary>
/// <summary>
/// To-do 87 (menu buttons dead while paused): the game's interface (Noesis.NoesisView.OnGUI -> ProcessEvent) Uses every mouse down /
/// up that lands on one of its elements, and it gets events before the menu (its GUI.depth). While the mouse is Sensor View's
/// (Runner.MouseOurs: over the menu or a button, or a press that began there) it gets the event with mouse input off, so the menu
/// keeps the click; keyboard events pass as before. ProcessEvent has no try / foreach (the HarmonyX leave bug does not apply).
/// Patched by hand in Plugin.Init (the Noesis assembly is not referenced).
/// </summary>
internal static class NoesisMousePatch
{
    internal static void Prefix(Event ev, ref bool enableMouse)
    {
        try
        {
            if (!enableMouse || ev == null || !ev.isMouse && ev.type != EventType.ScrollWheel) return;
            if (Runner.MouseOurs()) enableMouse = false;
        }
        catch (Exception e) { Plugin.LogOnce("noesis-mouse", e); }
    }
}

[HarmonyPatch(typeof(MouseControlState), nameof(MouseControlState.OnUpdate))]
internal static class MouseStatePatch
{
    private static AccessTools.FieldRef<MouseControlState, MouseControlState.State> _state;
    private static bool _bound;

    private static void Postfix(MouseControlState __instance)
    {
        try
        {
            if (!Runner.MouseOurs()) return;
            if (!_bound)
            {
                _bound = true;
                _state = AccessTools.FieldRefAccess<MouseControlState, MouseControlState.State>("_currentState");
            }
            if (_state != null) _state(__instance) = MouseControlState.State.UI;
            if (Singleton<CameraManager>.InstanceExists()) Singleton<CameraManager>.Instance.setMouseInteractionFlag(isMouseInteractionPossible: false);
        }
        catch (Exception e) { Plugin.LogOnce("mouse-state", e); }
    }
}
