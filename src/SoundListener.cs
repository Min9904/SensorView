using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Keeps the game's sound when the follow camera is zoomed far out (to-do 28). The game's AudioListener (ListenerManager) is a child
/// of the main camera at its origin, so a far camera puts every 3D sound beyond its range - the base game does the same. With
/// [Sound] KeepSoundZoomedOut, once the camera is further than SoundListenerDistanceM from its pivot (the unit it orbits), the
/// listener moves onto the line from the pivot to the camera, that far from the pivot. It stays a child of the camera with
/// the camera's rotation, so sounds still pan as the view turns. Any other camera, a listener the game has moved off the camera
/// (menus), or the option off: back at the camera's origin, as the game has it.
/// </summary>
internal static class SoundListener
{
    private static AudioListener _listener;
    private static bool _moved;

    /// <summary>Where the listener goes for a follow camera at cam round pivot: true (and at) when the camera is further out than
    /// SoundListenerDistanceM. Split out 2026-11-10 for the menu's "?" picture.</summary>
    internal static bool ListenerPoint(Vector3 pivot, Vector3 cam, out Vector3 at)
    {
        at = cam;
        float keep = Mathf.Max(1f, Plugin.SoundListenerDistanceM.Value) / Runner.MetersPerUnit;
        Vector3 off = cam - pivot;
        if (off.magnitude <= keep) return false;
        at = pivot + off.normalized * keep;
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
        bool far = false;
        Vector3 at = default;
        if (onCamera && Plugin.KeepSoundZoomedOut.Value && main.transform.parent != null && Singleton<CameraManager>.InstanceExists()
            && Singleton<CameraManager>.Instance.getCurrentCamera() is FollowCamera)
        {
            // the follow camera sits at (0, 0, -distance) under its rotator, so the rotator is the pivot (free look turns the camera,
            // not its place, so the view line is not always the way to the pivot)
            far = ListenerPoint(main.transform.parent.position, main.transform.position, out at);
        }
        if (far)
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
