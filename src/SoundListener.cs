using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// How loud the unit the camera follows is (to-dos 28 and 160, user 2026-12-23: a minimum volume and a fixed volume). The game's AudioListener (ListenerManager) is a child of the main
/// camera at its origin, so zooming out makes every sound quieter. The engine, screw and flow sounds of all its ships and aircraft fall off alike: full up to one world unit (67 m), then
/// 1 / distance (EngineAudioDistance=1,20, logarithmic). So a volume is a distance, and nothing of the game's sounds is changed: the listener moves onto the line from the followed unit to
/// the camera, where that volume is heard. It stays a child of the camera with the camera's rotation, so sounds still pan as the view turns. [Sound] FixedVolume: always there;
/// MinimumVolume: only once the camera is further out. Any other camera, a listener the game has moved off the camera (menus), or both at 0: at the camera's origin, as the game has it.
/// </summary>
internal static class SoundListener
{
    private static AudioListener _listener;
    private static bool _moved;

    /// <summary>How far from a unit (world units) its sounds have this volume (percent of the loudest).</summary>
    internal static float DistanceFor(float percent) => 100f / Mathf.Clamp(percent, 1f, 100f);

    /// <summary>Where the listener goes for a follow camera at cam round pivot; false: it stays at the camera. Shared with the menu's "?" picture.</summary>
    internal static bool ListenerPoint(Vector3 pivot, Vector3 cam, out Vector3 at)
    {
        at = cam;
        Vector3 off = cam - pivot;
        float set = Plugin.FixedVolume.Value, least = Plugin.MinimumVolume.Value, far = off.magnitude;
        if (far < 1e-4f) return false;
        if (set > 0f) at = pivot + off / far * DistanceFor(set);
        else if (least > 0f && far > DistanceFor(least)) at = pivot + off / far * DistanceFor(least);
        else return false;
        return true;
    }

    internal static void Service(bool inMission)
    {
        Camera main = inMission ? CameraManager.Main : null;
        if (_listener == null)
        {
            if (main == null) { _moved = false; return; }
            _listener = Object.FindObjectOfType<AudioListener>();
            if (_listener == null) return;
        }
        Transform t = _listener.transform;
        bool onCamera = main != null && t.parent == main.transform;
        bool away = false;
        Vector3 at = default;
        if (onCamera && (Plugin.MinimumVolume.Value > 0f || Plugin.FixedVolume.Value > 0f) && main.transform.parent != null && Singleton<CameraManager>.InstanceExists()
            && Singleton<CameraManager>.Instance.getCurrentCamera() is FollowCamera)
        {
            // the follow camera sits at (0, 0, -distance) under its rotator, so the rotator is the pivot (free look turns the camera,
            // not its place, so the view line is not always the way to the pivot)
            away = ListenerPoint(main.transform.parent.position, main.transform.position, out at);
        }
        if (away)
        {
            t.position = at;   // still a child of the camera with its rotation: sounds pan with the view
            _moved = true;
        }
        else if (_moved)
        {
            if (onCamera) t.localPosition = Vector3.zero;
            _moved = false;
        }
    }
}
