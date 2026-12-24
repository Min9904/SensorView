using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Terrain "As in the game" for the view in the world (to-do 155, user 2026-12-23): the game's own ground chunks, lit and coloured by the game, let through to the main camera while
/// everything else of its world stays hidden. The sea is a dark, flat sheet over the game's bright sea bed (its water is not drawn); under water the view keeps its own sea bed. The chunks the other looks leave out - those the game loads round units your side has not found (Shown) - are kept from being drawn.
/// </summary>
internal static partial class Terrain
{
    internal const int GameLayer = GameNumbers.GroundLayer;

    internal static bool GameGround => M.TerrainLook.Value == M.TerrainMode.Game && Plugin.ShowTerrain.Value && !Plugin.HybridView.Value && Features.Ours(Feature.Terrain);

    internal static bool GameGroundFor(Camera cam) => GameGround && cam.transform.position.y >= 0f;

    private static bool _fogOff;

    private static readonly List<Renderer> _heldBack = new List<Renderer>();

    /// <summary>Before the main camera draws.</summary>
    internal static void PrepareGame(Camera cam)
    {
        LeaveGame();
        // (its haze is pale blue: against the dark sky the far land would glow)
        if (RenderSettings.fog) { RenderSettings.fog = false; _fogOff = true; }
        if (!Singleton<TerrainManager>.InstanceExists()) return;
        try
        {
            List<TerrainChunk> chunks = Singleton<TerrainManager>.Instance.GetVisibleTerrainChunks();
            if (chunks == null) return;
            UpdateConnected(chunks, cam);
            foreach (TerrainChunk c in chunks)
            {
                if (c?._meshObject == null || Shown(c)) continue;
                Renderer r = c._meshObject.GetComponent<MeshRenderer>();
                if (r == null || r.forceRenderingOff) continue;
                r.forceRenderingOff = true;
                _heldBack.Add(r);
            }
        }
        catch (Exception e) { Plugin.LogOnce("game-ground", e); }
    }

    private static readonly List<Rect> _gameRects = new List<Rect>();

    /// <summary>Where the game has ground a map may show (after PrepareGame): x / z in the world. The fair modes: only what is loaded round the camera. Ground loaded round a detected contact
    /// lies at its true place, the map has only an estimate of it (seen as white patches beside the ellipses, user 2026-12-24).</summary>
    internal static List<Rect> GameRects()
    {
        _gameRects.Clear();
        if (!Singleton<TerrainManager>.InstanceExists()) return _gameRects;
        List<TerrainChunk> chunks = Singleton<TerrainManager>.Instance.GetVisibleTerrainChunks();
        if (chunks != null) foreach (TerrainChunk c in chunks) if (Usable(c) && (Plugin.AllUnits ? Shown(c) : _connected.Contains(c))) _gameRects.Add(RectOf(c));
        return _gameRects;
    }

    /// <summary>The game has all of its ground and its haze back: after the main camera has drawn.</summary>
    internal static void LeaveGame()
    {
        if (_fogOff) { RenderSettings.fog = true; _fogOff = false; }
        if (_heldBack.Count == 0) return;
        foreach (Renderer r in _heldBack) if (r != null) r.forceRenderingOff = false;
        _heldBack.Clear();
    }

    /// <summary>The sea: at its level, tested against the land the camera has drawn, fading into the background far out. It leaves its depth, so the grid lies on it.</summary>
    private static void DrawSea(Camera cam)
    {
        const int round = 64;
        Vector3 c = cam.transform.position;
        float near = 40f * Runner.UnitsPerNm, far = Mathf.Min(cam.farClipPlane * 0.9f, 160f * Runner.UnitsPerNm);
        if (far < near * 1.5f) near = far / 1.5f;
        Color sea = new Color(0.085f, 0.125f, 0.17f), back = Style.Background;
        back.a = 1f;
        _material.SetPass(0);
        GL.Begin(GL.TRIANGLES);
        for (int i = 0; i < round; i++)
        {
            float a = i * Mathf.PI * 2f / round, b = (i + 1) * Mathf.PI * 2f / round;
            var da = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var db = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
            var m = new Vector3(c.x, 0f, c.z);
            GL.Color(sea); GL.Vertex(m); GL.Vertex(m + da * near); GL.Vertex(m + db * near);
            GL.Vertex(m + da * near); GL.Color(back); GL.Vertex(m + da * far); GL.Vertex(m + db * far);
            GL.Vertex(m + db * far); GL.Color(sea); GL.Vertex(m + db * near); GL.Vertex(m + da * near);
        }
        GL.End();
    }
}
