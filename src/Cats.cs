using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>Who: the unit kind a setting belongs to (options menu tabs Ship / Submarine / Air / Etc).</summary>
internal enum Kind { Ship, Sub, Air, Other, Misc }

/// <summary>What: the unit itself, or one of its weapon groups (Asw = torpedoes and other ASW weapons; options tab Torpedo).</summary>
internal enum Role { Unit, AntiAir, AntiSurface, Asw, Countermeasure }

/// <summary>
/// A settings slot: a unit kind and a role (user 2026-11-02: tabs per unit - Ship, Submarine, Air, Etc - each grouped into the unit
/// itself and its Anti-air, Anti-surface / ground and ASW weapons, covering both the mounted systems and the munitions they fire).
/// </summary>
internal readonly struct Cat
{
    internal readonly Kind K;
    internal readonly Role R;
    internal Cat(Kind k, Role r) { K = k; R = r; }
    internal const int Roles = 5;
    internal const int Kinds = 5;
    internal const int Count = Kinds * Roles;
    internal int Index => (int)K * Roles + (int)R;

    private static readonly string[] KindSections = { "Ship", "Submarine", "Air", "Etc", "Misc" };
    private static readonly string[] RoleSuffix = { "", ".AntiAir", ".AntiSurface", ".ASW", ".Countermeasures" };

    /// <summary>The cfg section: [Ship], [Ship.AntiAir], [Submarine.ASW], [Etc.AntiSurface] ...</summary>
    internal string Section => KindSections[(int)K] + RoleSuffix[(int)R];
}

/// <summary>
/// Which slot a unit, weapon, gun round or radar beam belongs to.
/// Kind: Vessel = Ship, Submarine = Sub, Aircraft / Helicopter = Air, the rest (land units, buoys, mines ...) = Other; a weapon takes
/// its launching unit's kind.
/// Role of a weapon: a torpedo is always ASW (the Torpedo tab). Else anti-air when what it goes for is an air target (the game's isAirTarget: aircraft, missiles, bombs, chaff) or it
/// was launched at one (_isTargetAirborne) or its ammunition is AAW with no target yet; ASW when it goes for a submarine (or a
/// torpedo / noisemaker: isSubTarget) or its ammunition is ASW with no target yet; else Anti-surface / ground. Cached ~30 frames per
/// object, so a destroyed weapon (its end marker) keeps the slot it had.
/// </summary>
internal static class Cats
{
    private static readonly Dictionary<ObjectBase, (Cat cat, int frame)> _cache = new Dictionary<ObjectBase, (Cat, int)>();

    internal static Kind KindOf(ObjectBase u)
    {
        if (u == null) return Kind.Other;
        // life rafts and sea mines are Vessels in the game, ejected aircrew a Bomb: none of them is a ship or a weapon here
        // (user 2026-11-03: their switches sat under Ships)
        var roles = u._obp?._unitRoles;
        if (roles != null && (roles.Contains(ObjectBaseParameters.UnitRoles.LifeRaft) || roles.Contains(ObjectBaseParameters.UnitRoles.SeaMine))) return Kind.Misc;
        if (u.IsAirUnit) return Kind.Air;
        if (u is Submarine) return Kind.Sub;
        if (u is Vessel) return Kind.Ship;
        return Kind.Other;
    }

    internal static Cat Of(ObjectBase o)
    {
        if (ReferenceEquals(o, null)) return new Cat(Kind.Other, Role.Unit);
        int now = Time.frameCount;
        if (_cache.TryGetValue(o, out var c) && (now - c.frame < 30 || o == null)) return c.cat;
        if (o == null) return new Cat(Kind.Other, Role.Unit);   // destroyed, never seen alive
        Cat cat = new Cat(Kind.Other, Role.Unit);
        try
        {
            if (o is Bomb para && para._ap != null && para._ap._subType == Ammunition.Type.Paratrooper) cat = new Cat(Kind.Misc, Role.Unit);
            else cat = o is WeaponBase w ? new Cat(KindOf(w._launchPlatform), RoleOf(w)) : new Cat(KindOf(o), Role.Unit);
        }
        catch (Exception e) { Plugin.LogOnce("cats", e); }
        if (_cache.Count > 4000) _cache.Clear();
        _cache[o] = (cat, now);
        return cat;
    }

    private static Role RoleOf(WeaponBase w)
    {
        // chaff, decoys and noisemakers: the launcher's countermeasures (user 2026-11-03: a Countermeasures section per unit)
        if (Runner.IsCountermeasureType(w)) return Role.Countermeasure;
        // a torpedo is always in the Torpedo group (options menu tab Torpedo, user 2026-11-03), whatever it runs at
        if (w is Torpedo) return Role.Asw;
        ObjectBase t = w.CurrentTarget;
        if (t == null) t = w.CurrentIntendedTargetObject;
        if (t == null && w._seeker != null) t = w._seeker._lockedOnTarget;
        if (w._isTargetAirborne || (t != null && t.isAirTarget())) return Role.AntiAir;
        if (t != null && t.isSubTarget()) return Role.Asw;
        if (t == null && w._ap != null)
        {
            if (w._ap._targetType == Ammunition.Target.AAW) return Role.AntiAir;
            if (w._ap._targetType == Ammunition.Target.ASW) return Role.Asw;
        }
        if (w is Missile m && Scene.IsAirShot(m)) return Role.AntiAir;
        return Role.AntiSurface;
    }

    /// <summary>A gun round: its gun's unit kind; Anti-air when fired at an air target, else Anti-surface.</summary>
    internal static Cat Of(Projectile p)
    {
        if (p == null) return new Cat(Kind.Other, Role.AntiSurface);
        bool air = p._isAirTarget || (p._targetObject != null && p._targetObject.isAirTarget())
                   || (p._pp != null && p._pp._targetType == Ammunition.Target.AAW);
        return new Cat(KindOf(p._launchPlatform), air ? Role.AntiAir : Role.AntiSurface);
    }

    /// <summary>A radar's beam on a target: the radar's unit kind; the role by what it is on.</summary>
    internal static Cat OnTarget(SensorSystem radar, ObjectBase target)
    {
        Kind k = KindOf(radar?._baseObject);
        if (ReferenceEquals(target, null)) return new Cat(k, Role.AntiSurface);
        if (target.isAirTarget()) return new Cat(k, Role.AntiAir);
        if (target.isSubTarget()) return new Cat(k, Role.Asw);
        return new Cat(k, Role.AntiSurface);
    }

    /// <summary>A munition still on its carrier (pylon, launcher): the carrier's kind and the munition's own group.</summary>
    internal static Cat Carried(ObjectBase carrier, WeaponBase w)
    {
        try { return new Cat(KindOf(carrier), RoleOf(w)); }
        catch { return new Cat(KindOf(carrier), Role.AntiSurface); }
    }

    /// <summary>A mounted system (CIWS, gun) of this unit, in the given role.</summary>
    internal static Cat Mount(ObjectBase owner, Role r) => new Cat(KindOf(owner), r);

    internal static void Forget() => _cache.Clear();
}

/// <summary>
/// One setting with a copy per slot ([Ship], [Ship.AntiAir], [Air.ASW] ... sections of SensorView.cfg, same key). Only the slots
/// listed get a copy; any other slot reads the fallback (the default).
/// </summary>
internal sealed class PerCat<T>
{
    private readonly ConfigEntry<T>[] _e = new ConfigEntry<T>[Cat.Count];
    private readonly T _fallback;
    internal readonly ConfigEntryBase Old;
    internal readonly string Key;

    internal PerCat(ConfigFile cfg, string key, T def, string description, ConfigEntryBase old, IEnumerable<Cat> slots)
    {
        Key = key;
        _fallback = def;
        Old = old;
        foreach (Cat c in slots)
            _e[c.Index] = cfg.Bind(c.Section, key, def, description);
    }

    internal T Get(Cat c) => _e[c.Index] != null ? _e[c.Index].Value : _fallback;

    internal ConfigEntry<T> this[Cat c] => _e[c.Index];

    internal IEnumerable<(Cat cat, ConfigEntry<T> entry)> Slots
    {
        get
        {
            for (int i = 0; i < Cat.Count; i++)
                if (_e[i] != null) yield return (new Cat((Kind)(i / Cat.Roles), (Role)(i % Cat.Roles)), _e[i]);
        }
    }

    /// <summary>Some copy is on (bool) - the cheap gate before a loop that then asks per object.</summary>
    internal bool Any
    {
        get
        {
            foreach (var e in _e) if (e != null && (!(e.Value is bool b) || b)) return true;
            return false;
        }
    }

    /// <summary>Some copy of this role is on (bool) - for what has no known unit (a CIWS hit on something).</summary>
    internal bool AnyRole(Role r)
    {
        for (int i = (int)r; i < Cat.Count; i += Cat.Roles)
            if (_e[i] != null && (!(_e[i].Value is bool b) || b)) return true;
        return false;
    }

    /// <summary>Every copy is on (bool).</summary>
    internal bool All
    {
        get
        {
            foreach (var e in _e) if (e != null && e.Value is bool b && !b) return false;
            return true;
        }
    }
}

internal static class PerCatBool
{
    internal static bool On(this PerCat<bool> p, Cat c) => p.Get(c);
}
