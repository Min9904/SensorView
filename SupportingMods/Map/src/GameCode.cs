using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// Numbers of a missile's flight that the game has only written out in its own code (no file, no field): read from that code once, so they follow a game update by themselves.
/// Is a method not as it was, the standard here is used and the log says so.
/// </summary>
internal static class GameCode
{
    /// <summary>Degrees a second the nose goes level by itself: while it falls from the aircraft, after that, and after a slightly ballistic start.</summary>
    internal static readonly float FallTurn = 4f, LevelTurn = 24f, BallisticTurn = 6f;
    /// <summary>From how many degrees off level on they do.</summary>
    internal static readonly float LevelFrom = 3f, BallisticFrom = 10f;
    /// <summary>Tons up to which a ship is too small for the climb at the end.</summary>
    internal static readonly float SmallShip = 420f;
    /// <summary>How many of the three methods could be read (tests).</summary>
    internal static readonly int Read;

    static GameCode()
    {
        try
        {
            var (turns, limits) = Pitch("DropFromAircraft");
            if (turns.Count < 2 || turns[0] != -turns[1]) throw new MissingMemberException("Missile.DropFromAircraft turns " + string.Join(" ", turns));
            FallTurn = Mathf.Abs(turns[0]); Read++;
        }
        catch (Exception e) { SensorView.SensorViewApi.LogError(Mod.Log, "gamecode-drop", e); }
        try
        {
            var (turns, limits) = Pitch("Launch");
            if (turns.Count != 3 || turns[0] != -turns[1] || limits.Count < 3 || limits[0] != -limits[1])
                throw new MissingMemberException("Missile.Launch turns " + string.Join(" ", turns) + " limits " + string.Join(" ", limits));
            LevelTurn = Mathf.Abs(turns[0]); BallisticTurn = Mathf.Abs(turns[2]);
            LevelFrom = Mathf.Abs(limits[0]); BallisticFrom = Mathf.Abs(limits[2]); Read++;
        }
        catch (Exception e) { SensorView.SensorViewApi.LogError(Mod.Log, "gamecode-launch", e); }
        try
        {
            List<float> tons = After(Body("TerminalApproach", "ApproachTarget"), "_displacement");
            if (tons.Count == 0) throw new MissingMemberException("Missile.TerminalApproach.ApproachTarget has no displacement");
            SmallShip = tons[0]; Read++;
        }
        catch (Exception e) { SensorView.SensorViewApi.LogError(Mod.Log, "gamecode-ship", e); }
    }

    private static List<KeyValuePair<OpCode, object>> Body(string state, string method) =>
        new List<KeyValuePair<OpCode, object>>(PatchProcessor.ReadMethodBody(AccessTools.Method(AccessTools.Inner(typeof(Missile), state) ?? throw new MissingMemberException("Missile." + state), method)
            ?? throw new MissingMemberException("Missile." + state + "." + method)));

    /// <summary>In the order of the code: what PitchNoseDown is called with (times the step), and what the pitch is compared with.</summary>
    private static (List<float> Turns, List<float> Limits) Pitch(string state)
    {
        List<KeyValuePair<OpCode, object>> body = Body(state, "takeAction");
        var turns = new List<float>();
        for (int i = 3; i < body.Count; i++)
            if (body[i].Value is System.Reflection.MethodBase m && m.Name == "PitchNoseDown" && body[i - 1].Key == OpCodes.Mul && body[i - 3].Value is float f) turns.Add(f);
        return (turns, After(body, "_currentPitch"));
    }

    private static List<float> After(List<KeyValuePair<OpCode, object>> body, string field)
    {
        var got = new List<float>();
        for (int i = 0; i + 1 < body.Count; i++)
            if (body[i].Value is System.Reflection.FieldInfo f && f.Name == field && body[i + 1].Value is float v) got.Add(v);
        return got;
    }

    internal static string Tell() => $"read {Read} of 3: fall {FallTurn}, level {LevelTurn} from {LevelFrom}, ballistic {BallisticTurn} from {BallisticFrom} deg, small ship {SmallShip} t";
}
