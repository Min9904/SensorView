using System;
using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// How each weapon ended, from the game's own records instead of guesses from the last frame the view saw it:
/// - the units its blast hit (the game's weapon report, TaskforceWeaponReportExtensions.RecordWeaponHitUnit - this also counts a ship
///   reached by the blast's penetration line or splash, where the game passes no hit object);
/// - the weapons it destroyed and what destroyed it (ObjectBase.notifyOfExternalDestruction, the one call every blast, gun shell and
///   CIWS kill of a weapon goes through), with the killer taken from the blast, shell or CIWS that was running at that moment;
/// - decoyed / jammed (the game's report: RecordWeaponChaffed, RecordWeaponJammed);
/// - the game's own reason for the destruction (its event log, DM.Log with the Destruction filter: hit the sea, out of range,
///   self-destruct, max flight time, too deep, ...).
/// </summary>
internal static class Ends
{
    internal sealed class Outcome
    {
        internal bool Blasted, Dud;
        internal Vector3 BlastPos;
        internal ObjectBase DirectHit;                                  // what the blast was set off on (may be a weapon)
        internal readonly List<ObjectBase> Hits = new List<ObjectBase>(); // units the game scored as hit, in order
        internal WeaponBase Downed;                                     // first weapon this one's blast destroyed
        internal int Kills;
        internal bool Killed;                                           // destroyed by a blast, shell, CIWS or a script
        internal string KillerName;                                     // what did it, null when the game gave nothing (a mission script)
        internal bool Decoyed, Jammed;
        internal int Frame;
    }

    private static readonly Dictionary<ObjectBase, Outcome> _outcomes = new Dictionary<ObjectBase, Outcome>();
    private static readonly Dictionary<int, (string Key, int Frame)> _endByUid = new Dictionary<int, (string, int)>();

    private static Outcome Get(ObjectBase w)
    {
        if (!_outcomes.TryGetValue(w, out Outcome o))
        {
            if (_outcomes.Count > 2000) Purge();
            o = new Outcome();
            _outcomes[w] = o;
        }
        o.Frame = Time.frameCount;
        return o;
    }

    /// <summary>The weapon's outcome, removed from the table (null when nothing was recorded).</summary>
    internal static Outcome Take(ObjectBase w)
    {
        if (ReferenceEquals(w, null) || !_outcomes.TryGetValue(w, out Outcome o)) return null;
        _outcomes.Remove(w);
        return o;
    }

    /// <summary>The game's reason key for the weapon's destruction (see <see cref="Classify"/>), removed from the table.</summary>
    internal static string TakeEnd(ObjectBase w)
    {
        if (ReferenceEquals(w, null)) return null;   // a destroyed weapon's Unity object already compares equal to null
        int id = w.UniqueID;
        if (!_endByUid.TryGetValue(id, out var e)) return null;
        _endByUid.Remove(id);
        return e.Key;
    }

    /// <summary>Drops what belongs to weapons long gone (the view was off when they ended, so no marker took it).</summary>
    private static void Purge()
    {
        int now = Time.frameCount;
        var gone = new List<ObjectBase>();
        foreach (var kv in _outcomes)
            if (ReferenceEquals(kv.Key, null) || ((kv.Key == null || kv.Key.IsDestroyed) && now - kv.Value.Frame > 600)) gone.Add(kv.Key);
        foreach (ObjectBase k in gone) _outcomes.Remove(k);
        if (_outcomes.Count > 2000) _outcomes.Clear();
    }

    internal static void Forget()
    {
        _outcomes.Clear();
        _endByUid.Clear();
        _killers.Clear();
    }

    // ---- what was killing at the moment: a blast, a gun shell's collision, a CIWS intercept (innermost last) --------------------

    private struct Killer
    {
        internal string Name;
        internal AmmunitionParameters Shell;   // a gun shell: its name is made only when it kills something
        internal WeaponBase Weapon;            // the blast's own weapon, to credit it with the kill
        internal int Frame;
    }

    private static readonly List<Killer> _killers = new List<Killer>();

    internal static int Push(string name, WeaponBase weapon, AmmunitionParameters shell = null)
    {
        int depth = _killers.Count;
        // leftovers of an earlier frame (a patched method that threw before its postfix) are dropped
        if (depth > 0 && _killers[depth - 1].Frame != Time.frameCount)
        {
            _killers.Clear();
            depth = 0;
        }
        _killers.Add(new Killer { Name = name, Shell = shell, Weapon = weapon, Frame = Time.frameCount });
        return depth;
    }

    internal static void Pop(int depth)
    {
        if (depth >= 0 && _killers.Count > depth) _killers.RemoveRange(depth, _killers.Count - depth);
    }

    internal static string ShellName(AmmunitionParameters pp)
    {
        string n = pp?._displayedName;
        return string.IsNullOrEmpty(n) ? S.EndGunfire.T : S.EndGun.F(n);
    }

    // ---- records ---------------------------------------------------------------------------------------------------------

    internal static void Blast(WeaponBase weapon, ObjectBase hit, Vector3 pos)
    {
        if (weapon == null || Explosions.NotAMunition(weapon)) return;
        Outcome o = Get(weapon);
        o.Blasted = true;
        o.Dud = weapon._warheadMalfunction;
        o.BlastPos = pos;
        o.DirectHit = hit;
    }

    internal static void HitUnit(WeaponBase weapon, ObjectBase unit)
    {
        if (weapon == null || unit == null) return;
        Outcome o = Get(weapon);
        if (o.Hits.Contains(unit)) return;
        // the unit it was aimed at goes first
        if (unit == weapon.CurrentIntendedTargetObject) o.Hits.Insert(0, unit);
        else o.Hits.Add(unit);
    }

    internal static void Killed(WeaponBase victim)
    {
        Outcome o = Get(victim);
        o.Killed = true;
        int n = _killers.Count;
        if (n == 0 || _killers[n - 1].Frame != Time.frameCount) return;
        Killer k = _killers[n - 1];
        o.KillerName = k.Name ?? (k.Shell != null ? ShellName(k.Shell) : null);
        if (k.Weapon != null && k.Weapon != victim && !Explosions.NotAMunition(k.Weapon))
        {
            Outcome ko = Get(k.Weapon);
            ko.Kills++;
            if (ko.Downed == null) ko.Downed = victim;
        }
    }

    internal static void Decoyed(WeaponBase w)
    {
        if (w != null) Get(w).Decoyed = true;
    }

    internal static void Jammed(WeaponBase w)
    {
        if (w != null) Get(w).Jammed = true;
    }

    /// <summary>A line of the game's event log with the Destruction filter: "<c>[track] [id=N] Name is destroyed by ...</c>".</summary>
    internal static void Logged(string entry)
    {
        int at = entry.IndexOf("[id=", StringComparison.Ordinal);
        if (at < 0) return;
        int end = entry.IndexOf(']', at);
        if (end < 0 || !int.TryParse(entry.Substring(at + 4, end - at - 4), out int id)) return;
        string key = Classify(entry, end);
        if (key == null || _endByUid.ContainsKey(id)) return;   // the first reason the game gives is the one
        if (_endByUid.Count > 1000)
        {
            int now = Time.frameCount;
            var old = new List<int>();
            foreach (var kv in _endByUid) if (now - kv.Value.Frame > 1200) old.Add(kv.Key);
            foreach (int k in old) _endByUid.Remove(k);
            if (_endByUid.Count > 1000) _endByUid.Clear();
        }
        _endByUid[id] = (key, Time.frameCount);
    }

    /// <summary>
    /// The game's destruction log lines (Missile, Torpedo, WeaponBase, Bomb, RBU, ASROC), reduced to a key. Lines whose end is told by
    /// the blast or the kill records anyway (proximity fuze, smart fuse, collision with a unit) still give a key, so a later generic
    /// line ("Weapon object destroyed") does not take their place.
    /// </summary>
    private static string Classify(string entry, int from)
    {
        bool Has(string s) => entry.IndexOf(s, from, StringComparison.Ordinal) >= 0;
        if (Has(" is destroyed by external means")) return "external";
        if (Has(" is destroyed by collision with water")) return "water";
        if (Has(" is destroyed by collision with Terrain") || Has(" is destroyed by terrain check")) return "land";
        if (Has(" is destroyed by collision with")) return "collision";
        if (Has(" is destroyed by proximity")) return "proximity";
        if (Has(" maximum lifetime")) return "lifetime";
        if (Has(" is destroyed by max distance")) return "range";
        if (Has(" time limit of SelfDestruct state")) return "selfdestruct";
        if (Has(" self-destructed due to target lost")) return "targetlost";
        if (Has(" operator self-destruct command")) return "order";
        if (Has(" is destroyed by depth")) return "depth";
        if (Has(" is destroyed by suicide explosion")) return "suicide";
        if (Has(" is destroyed by smart fuse") || Has(" is destroyed by black magic") || Has(" is destroyed by collision trigger")) return "fuse";
        if (Has(" is destroyed by impact")) return "impact";
        return null;
    }

    // ---- the game's link-loss reason (Missile.LogConnectionLoss keeps the last one) -------------------------------------------

    private static readonly AccessTools.FieldRef<Missile, string> _linkLoss = TryFieldRef<Missile, string>("_lastConnectionLossReason");

    private static AccessTools.FieldRef<T, F> TryFieldRef<T, F>(string name)
    {
        try { return AccessTools.FieldRefAccess<T, F>(name); }
        catch (Exception e) { Plugin.Log.LogWarning($"Field {typeof(T).Name}.{name} not found: {e.Message}"); return null; }
    }

    /// <summary>Why the game cut the missile's guidance link, in a few words (null when it gave none).</summary>
    internal static string LinkLossReason(WeaponBase w)
    {
        if (!(w is Missile m) || _linkLoss == null) return null;
        string key;
        try { key = _linkLoss(m); }
        catch (Exception e) { Plugin.NoteOnce("link-loss", e); return null; }
        switch (key)
        {
            case null: case "": return null;
            case "no guiding radar": return S.LinkNoRadar.T;
            case "radar off": return S.LinkRadarOff.T;
            case "invalid target": return S.LinkTargetInvalid.T;
            case "radar mount gone": return S.LinkRadarDestroyed.T;
            case "target outside radar arcs": return S.LinkOutsideArc.T;
            case "no weapon channel": return S.LinkNoChannel.T;
            case "radar not aimed at target": return S.LinkRadarLost.T;
            case "no tracked object": return S.LinkNoTarget.T;
            case "beyond FCR range":
            {
                // the game's check is the fire-control radar's detection range, cut short by the horizon: say which
                ObjectBase t = m.CurrentIntendedTargetObject;
                SensorSystemRadar r = m._guidingRadarSystem;
                if (t != null && r != null && m._currentRadarHorizon > 0f)
                {
                    Vector3 a = r.SensorPosition, b = t.transform.position;
                    a.y = b.y;
                    if ((a - b).magnitude > m._currentRadarHorizon) return S.LinkBelowHorizon.T;
                }
                return S.LinkBeyondRange.T;
            }
            case "radar ray missed": return S.LinkCannotSee.T;
            case "target obscured": return S.LinkMasked.T;
            case "beyond control range": return S.LinkBeyondControl.T;
            default: return key;
        }
    }

    /// <summary>
    /// An anti-air missile's hit-or-miss roll, made about 0.75 nm from the target (Missile.TerminalApproach: a jammed missile or one
    /// without guidance always misses, else Utils.CalculateInterceptionChance). A miss cuts the link for good and the missile
    /// self-destructs, so without this it read "guidance lost".
    /// </summary>
    internal static bool Missed(WeaponBase w, out ObjectBase target, out bool jammed)
    {
        target = null;
        jammed = false;
        if (!(w is Missile m) || !m._isTargetAirborne || m._interceptionData == null) return false;
        foreach (var kv in m._interceptionData)
        {
            if (kv.Value || ReferenceEquals(kv.Key, null)) continue;
            target = kv.Key;
            jammed = m._deviationMagnitudeWithJam > 0.0001f;
            return true;
        }
        return false;
    }
}

// ---- patches ---------------------------------------------------------------------------------------------------------------
// None of the patched methods has a try/catch/finally or a foreach (the HarmonyX leave bug, notes ROUND 40).

/// <summary>Every kill of a weapon by a blast, a gun shell or a CIWS, and by mission scripts.</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.notifyOfExternalDestruction))]
internal static class KillPatch
{
    private static void Prefix(ObjectBase __instance, out bool __state)
    {
        __state = __instance is WeaponBase && !__instance.IsDestroyed && !__instance._externalDestructionNotified;
    }

    private static void Postfix(ObjectBase __instance, bool __state)
    {
        try { if (__state && __instance._externalDestructionNotified) Ends.Killed((WeaponBase)__instance); }
        catch (Exception e) { Plugin.LogOnce("kill", e); }
    }
}

/// <summary>A gun shell that hits or bursts near a weapon (Projectile.ProcessCollision) is the killer while it runs.</summary>
[HarmonyPatch(typeof(Projectile), "ProcessCollision")]
internal static class ShellHitPatch
{
    private static void Prefix(Projectile __instance, out int __state)
    {
        __state = -1;
        try { __state = Ends.Push(null, null, __instance._pp); }
        catch (Exception e) { Plugin.LogOnce("shellhit", e); }
    }

    private static void Postfix(int __state) => Ends.Pop(__state);
}

/// <summary>A CIWS shooting down an air target (WeaponSystemCIWS.InterceptAirTarget) is the killer while it runs.</summary>
[HarmonyPatch(typeof(WeaponSystemCIWS), nameof(WeaponSystemCIWS.InterceptAirTarget))]
internal static class CiwsKillPatch
{
    private static void Prefix(WeaponSystemCIWS __instance, ObjectBase target, out int __state)
    {
        __state = -1;
        try
        {
            if (target != null && !target.IsDestroyed && !target._externalDestructionNotified) Explosions.AddKill(target);
            string name = __instance.DisplayName?.Value;
            __state = Ends.Push(string.IsNullOrEmpty(name) ? S.EndCiws.T : S.EndNamedCiws.F(name), null);
        }
        catch (Exception e) { Plugin.LogOnce("ciwskill", e); }
    }

    private static void Postfix(int __state) => Ends.Pop(__state);
}

[HarmonyPatch(typeof(TaskforceWeaponReportExtensions), nameof(TaskforceWeaponReportExtensions.RecordWeaponHitUnit))]
internal static class HitUnitPatch
{
    private static void Prefix(WeaponBase weapon, ObjectBase hitObject)
    {
        try { Ends.HitUnit(weapon, hitObject); }
        catch (Exception e) { Plugin.LogOnce("hitunit", e); }
    }
}

[HarmonyPatch(typeof(TaskforceWeaponReportExtensions), nameof(TaskforceWeaponReportExtensions.RecordWeaponChaffed))]
internal static class DecoyedPatch
{
    private static void Prefix(WeaponBase weapon)
    {
        try { Ends.Decoyed(weapon); }
        catch (Exception e) { Plugin.LogOnce("decoyed", e); }
    }
}

[HarmonyPatch(typeof(TaskforceWeaponReportExtensions), nameof(TaskforceWeaponReportExtensions.RecordWeaponJammed))]
internal static class JammedPatch
{
    private static void Prefix(WeaponBase weapon)
    {
        try { Ends.Jammed(weapon); }
        catch (Exception e) { Plugin.LogOnce("jammed", e); }
    }
}

/// <summary>The game's event log: its Destruction lines say why each weapon ended.</summary>
[HarmonyPatch(typeof(DM), nameof(DM.Log), new[] { typeof(string), typeof(DM.EventLogFilters) })]
internal static class DestructionLogPatch
{
    private static void Prefix(string entry, DM.EventLogFilters filter)
    {
        if (filter != DM.EventLogFilters.Destruction || entry == null) return;
        try { Ends.Logged(entry); }
        catch (Exception e) { Plugin.LogOnce("endlog", e); }
    }
}
