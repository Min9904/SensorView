using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>Who: the unit kind a setting belongs to (options menu tabs Ship / Submarine / Air / Etc).</summary>
internal enum Kind { Ship, Sub, Air, Other, Misc }

/// <summary>
/// What: the unit itself, or one of its weapon groups by weapon class (user 2026-11-24: by the weapon's hardware, not by its target).
/// Sam / Ssm = guided missiles by their DESIGNED target (ammunition AAW = Sam, else Ssm; aircraft: AAM / ASM; menu layout editor v4);
/// Gun = gun shells and CIWS rounds (guided shells too) and the gun mounts; Bomb = bombs and unguided rockets (aircraft only);
/// Asw = torpedoes and ASW weapons (ASROC, RBU, depth charges, sonobuoys).
/// </summary>
internal enum Role { Unit, Sam, Ssm, Gun, Bomb, Asw, Countermeasure }

/// <summary>
/// A settings slot: a unit kind and a role (user 2026-11-02: tabs per unit - Ship, Submarine, Air, Etc - each grouped into the unit
/// itself and its weapon groups, covering both the mounted systems and the munitions they fire; 2026-11-24: the weapon groups are by
/// weapon class - ships missiles / guns and CIWS / torpedoes and ASW, ground units missiles / guns, submarines missiles / torpedoes,
/// aircraft missiles / guns / bombs and rockets / torpedoes and ASW).
/// </summary>
internal readonly struct Cat
{
    internal readonly Kind K;
    internal readonly Role R;
    internal Cat(Kind k, Role r) { K = k; R = r; }
    internal const int Roles = 7;
    internal const int Kinds = 5;
    internal const int Count = Kinds * Roles;
    internal int Index => (int)K * Roles + (int)R;

    private static readonly string[] KindSections = { "Ship", "Submarine", "Air", "Etc", "Misc" };
    // torpedoes and ASW keep the old ".ASW" sections (same weapons as before); the anti-air / anti-surface sections were replaced
    // (user 2026-11-24, dev phase: no migration, the new sections start from their defaults)
    private static readonly string[] RoleSuffix = { "", ".SAM", ".SSM", ".Guns", ".Bombs", ".ASW", ".Countermeasures" };

    /// <summary>The cfg section: [Ship], [Ship.SAM], [Air.AAM], [Air.ASM], [Air.Bombs], [Submarine.ASW], [Etc.Guns] ...</summary>
    internal string Section => KindSections[(int)K] + (K == Kind.Air && R == Role.Sam ? ".AAM" : K == Kind.Air && R == Role.Ssm ? ".ASM" : RoleSuffix[(int)R]);

    /// <summary>The weapon groups each unit kind has (the options menu's weapon sections); Misc has none.</summary>
    internal static bool Has(Kind k, Role r)
    {
        switch (k)
        {
            case Kind.Ship: return r == Role.Sam || r == Role.Ssm || r == Role.Gun || r == Role.Asw;
            case Kind.Sub: return r == Role.Sam || r == Role.Ssm || r == Role.Asw;
            case Kind.Air: return r == Role.Sam || r == Role.Ssm || r == Role.Gun || r == Role.Bomb || r == Role.Asw;
            case Kind.Other: return r == Role.Sam || r == Role.Ssm || r == Role.Gun;
            default: return false;
        }
    }
}

/// <summary>
/// Which slot a unit, weapon, gun round or radar beam belongs to.
/// Kind: Vessel = Ship, Submarine = Sub, Aircraft / Helicopter = Air, the rest (land units, buoys, mines ...) = Other; a weapon takes
/// its launching unit's kind.
/// Role of a weapon (2026-11-24): its class - Torpedo, ASROC, RBU, depth charge and sonobuoy = Asw; Bomb and UnguidedRocket = Bomb
/// (aircraft; from a ship or sub a Bomb is a depth charge = Asw, other rockets go with the SSMs); any other weapon is a missile: Sam
/// when its ammunition is AAW, else Ssm; a gun shell = Gun. A class the launching kind has no section for goes to its SSMs (Cat.Has). Cached ~30
/// frames per object, so a destroyed weapon (its end marker) keeps the slot it had.
/// </summary>
internal static class Cats
{
    private static readonly Dictionary<ObjectBase, (Cat cat, int frame)> _cache = new Dictionary<ObjectBase, (Cat, int)>();
    private static readonly Dictionary<SensorSystem, bool> _gunRadar = new Dictionary<SensorSystem, bool>();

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
            else if (o is WeaponBase w) { Kind k = KindOf(w._launchPlatform); cat = new Cat(k, RoleOf(w, k)); }
            else cat = new Cat(KindOf(o), Role.Unit);
        }
        catch (Exception e) { Plugin.LogOnce("cats", e); }
        if (_cache.Count > 4000) _cache.Clear();
        _cache[o] = (cat, now);
        return cat;
    }

    /// <summary>A weapon's group by its class (user 2026-11-24: by the weapon's hardware, not by what it goes for).</summary>
    private static Role RoleOf(WeaponBase w, Kind k)
    {
        // chaff, decoys and noisemakers: the launcher's countermeasures (user 2026-11-03: a Countermeasures section per unit)
        if (Runner.IsCountermeasureType(w)) return Role.Countermeasure;
        Role r;
        Ammunition.Type sub = w._ap != null ? w._ap._subType : Ammunition.Type.Unknown;
        // torpedoes and the weapons that carry or replace them: ASROC / SUBROC (the flying part), ASW rockets, depth charges, sonobuoys
        if (w is Torpedo || w is ASROC || w is RBU) r = Role.Asw;
        else if (w is Bomb && (sub == Ammunition.Type.AirDepthCharge || sub == Ammunition.Type.Sonobuoy)) r = Role.Asw;
        // a bomb dropped by a ship or a submarine is a depth charge; rockets of ships and ground units go with their missiles
        else if (w is Bomb) r = k == Kind.Air ? Role.Bomb : k == Kind.Ship || k == Kind.Sub ? Role.Asw : Role.Ssm;
        else if (w is UnguidedRocket) r = Role.Bomb;
        // a missile by what it was designed for (its ammunition's target type), so a round keeps one section for its whole flight;
        // dual-role missiles (SM-2, SA-N-6: AAW first) count as SAM even fired at a ship (user 2026-11-24)
        else r = w._ap != null && w._ap._targetType == Ammunition.Target.AAW ? Role.Sam : Role.Ssm;
        return Cat.Has(k, r) || k == Kind.Misc ? r : Role.Ssm;
    }

    /// <summary>A gun round (shells, CIWS rounds, guided shells): its gun's unit kind, the guns group.</summary>
    internal static Cat Of(Projectile p)
    {
        if (p == null) return new Cat(Kind.Other, Role.Gun);
        return new Cat(KindOf(p._launchPlatform), Role.Gun);
    }

    /// <summary>
    /// A radar's beam on a target: the radar's unit kind; the guns group when the radar only directs guns / CIWS (the game's
    /// WeaponParameters._associatedSensors), torpedoes and ASW when it is on a submarine, else the SAM group when it is on an air target
    /// (illuminators), else the SSM group (guidance radars).
    /// </summary>
    internal static Cat OnTarget(SensorSystem radar, ObjectBase target)
    {
        Kind k = KindOf(radar?._baseObject);
        if (!ReferenceEquals(target, null) && target.isSubTarget() && Cat.Has(k, Role.Asw)) return new Cat(k, Role.Asw);
        if (GunRadar(radar) && Cat.Has(k, Role.Gun)) return new Cat(k, Role.Gun);
        return new Cat(k, !ReferenceEquals(target, null) && target.isAirTarget() ? Role.Sam : Role.Ssm);
    }

    /// <summary>This radar is listed by the unit's gun / CIWS systems only (none of its launchers or hardpoints use it).</summary>
    private static bool GunRadar(SensorSystem radar)
    {
        if (radar == null) return false;
        if (_gunRadar.TryGetValue(radar, out bool known)) return known;
        bool gun = false, other = false;
        try
        {
            var systems = radar._baseObject?._obp?._weaponSystems;
            if (systems != null)
                foreach (WeaponSystem ws in systems)
                {
                    var sensors = ws?._vwp?._associatedSensors;
                    if (sensors == null || !sensors.Contains(radar)) continue;
                    if (ws is WeaponSystemGun || ws is WeaponSystemCIWS) gun = true; else other = true;
                }
        }
        catch (Exception e) { Plugin.LogOnce("cats-gun-radar", e); }
        bool only = gun && !other;
        if (_gunRadar.Count > 2000) _gunRadar.Clear();
        _gunRadar[radar] = only;
        return only;
    }

    /// <summary>A munition still on its carrier (pylon, launcher): the carrier's kind and the munition's own group.</summary>
    internal static Cat Carried(ObjectBase carrier, WeaponBase w)
    {
        Kind k = KindOf(carrier);
        try { return new Cat(k, RoleOf(w, k)); }
        catch (Exception e) { Plugin.NoteOnce("carried-role", e); return new Cat(k, Role.Ssm); }
    }

    /// <summary>A mounted system (CIWS, gun) of this unit, in the given role.</summary>
    internal static Cat Mount(ObjectBase owner, Role r) => new Cat(KindOf(owner), r);

    internal static void Forget() { _cache.Clear(); _gunRadar.Clear(); }
}

/// <summary>
/// One setting with a copy per slot ([Ship], [Ship.Missiles], [Air.ASW] ... sections of SensorView.cfg, same key). Only the slots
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
