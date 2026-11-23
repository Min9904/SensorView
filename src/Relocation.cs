using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The game keeps the followed unit near the world origin: when the camera's unit is further out than [World] RebaseToOrigin, it
/// moves every object, effect and terrain chunk by one delta (RelocationHandler.relocate, from RenderPosition
/// .checkAndPerformRelocation). Positions Sensor View has stored from earlier frames must move by the same delta, or they stay
/// behind (to-do 112, user 2026-11-10: trail lines jump when the spectated unit crosses the game's border). Shifted here: trails,
/// end markers, where weapons were last seen / ended, flight logs, place memory, explosions, chaff puffs, flare tracks, search
/// loops, and the terrain shadow grid is built again. Positions read fresh from the game each frame need nothing.
///
/// Bug list 2026-11-12 #1: this was a Harmony Postfix on relocate that was never registered. It is now a listener on the game's
/// own event list (RelocationHandler.addToEventsList, which the flyby camera and towed systems use): relocate has two foreach
/// loops (try / finally in IL), the shape the HarmonyX leave bug breaks, so it is not patched. The handler is a mission
/// singleton: Ensure (every frame, one reference compare) joins each new one.
/// </summary>
internal static class Relocation
{
    private static Vector3Event _event;
    private static RelocationHandler _joined;

    internal static void Ensure()
    {
        try
        {
            if (!Singleton<RelocationHandler>.InstanceExists()) { _joined = null; return; }
            RelocationHandler h = Singleton<RelocationHandler>.Instance;
            if (h == null || ReferenceEquals(h, _joined)) return;
            if (_event == null)
            {
                _event = new Vector3Event();
                _event.AddListener(Moved);
            }
            h.addToEventsList(_event);
            _joined = h;
        }
        catch (System.Exception e) { Plugin.LogOnce("relocation-join", e); }
    }

    private static void Moved(Vector3 deltaPos)
    {
        try
        {
            Trails.Shift(deltaPos);
            Runner.Shift(deltaPos);
            Explosions.Shift(deltaPos);
            Scene.ShiftStored(deltaPos);
            Terrain.Shift();
            if (Plugin.Log != null) Plugin.Log.LogInfo($"World moved by the game ({deltaPos.x:0.#}, {deltaPos.z:0.#}): stored trails, end markers and explosions moved with it");
        }
        catch (System.Exception e) { Plugin.LogOnce("relocation-shift", e); }
    }
}
