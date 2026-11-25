using System.Collections.Generic;
using BepInEx.Configuration;

namespace SensorView;

/// <summary>
/// The look settings that were one value for every weapon in Etc and now have one copy per weapon / countermeasure section (user
/// 2026-11-24, menu layout editor v4: "SPLIT" rows). Each copy lives in its section's cfg section under the old key
/// ([Ship.SAM] SeekerConeOpacity ...); layout 6 seeds every copy from the old single value once (Plugin.MigrateMenuLayout4). The old
/// single entries stay bound and are the fallback for drawings with no section (other mods' extension cones, previews).
///
/// Reading: <c>LookSettings.ConeOpacity.Of(cat)</c> for a drawing that knows its weapon's section, or <c>.Now</c> inside the shared
/// cone / beam helpers, which read the section the caller set with <see cref="At"/> (Scene / SceneWeapons set it before each
/// weapon's or radar's shapes and clear it after).
/// </summary>
internal static class LookSettings
{
    /// <summary>One per-section copy set plus the old single entry as fallback.</summary>
    internal sealed class Look<T>
    {
        internal readonly PerCat<T> By;
        internal readonly ConfigEntry<T> Global;
        internal Look(PerCat<T> by, ConfigEntry<T> global) { By = by; Global = global; }
        /// <summary>The value for a section; the old single value where the section has no copy.</summary>
        internal T Of(Cat c) { var e = By[c]; return e != null ? e.Value : Global.Value; }
        /// <summary>The value for the section the current drawing is for (<see cref="At"/>), else the old single value.</summary>
        internal T Now => _has ? Of(_now) : Global.Value;
    }

    private static Cat _now;
    private static bool _has;

    /// <summary>The section the next shapes are drawn for (a weapon's, a radar's or a countermeasure's); returns the previous one to restore.</summary>
    internal static (Cat cat, bool has) At(Cat c) { var prev = (_now, _has); _now = c; _has = true; return prev; }
    /// <summary>Back to the section before (or none).</summary>
    internal static void Restore((Cat cat, bool has) prev) { _now = prev.cat; _has = prev.has; }
    /// <summary>No section (shapes that belong to no weapon section).</summary>
    internal static void Clear() => _has = false;

    internal static Look<float> ConeOpacity, MunitionConeWidth, SeekerFramePosition, SeekerFovFill, BeamGlowWidth, BeamGlowStrength,
        SurfaceSearchFanDeg, SeaSkimmerStartPercent, SeaSkimmerEndHeightM, FastGunRpm, WeaponTrailSeconds, DeathMarkerSeconds,
        ExplosionSeconds, ExplosionOpacity;
    internal static Look<bool> SeekerFromShape, ObliqueCones, RoundedConeEnds, SoftBeams, ClipAtSea, SeaSkimmerCut, GameLookJets,
        MunitionsOpaque, CarriedMunitions, CountermeasureLabels, ChaffPuffs, DecoyCaptureLines, TowedDecoyWash, GameLookCountermeasures;

    private static readonly List<System.Action> _seed = new List<System.Action>();
    private static readonly Dictionary<ConfigEntryBase, (ConfigEntryBase global, Cat cat)> _copy = new Dictionary<ConfigEntryBase, (ConfigEntryBase, Cat)>();

    /// <summary>No section (like <see cref="Clear"/>); returns the previous one to restore.</summary>
    internal static (Cat cat, bool has) None() { var prev = (_now, _has); _has = false; return prev; }

    /// <summary>The weapon / countermeasure section a menu row belongs to: its own copy's, else the first copy row in the same
    /// tab and section (a "?" opened from any row of a weapon section shows that section's values).</summary>
    internal static bool SectionOf(MenuItem it, out Cat cat)
    {
        cat = default;
        if (it == null) return false;
        if (it.Entry != null && _copy.TryGetValue(it.Entry, out var own)) { cat = own.cat; return true; }
        foreach (MenuItem o in SettingsCatalog.All)
            if (o.Tab == it.Tab && o.Group == it.Group && o.Entry != null && _copy.TryGetValue(o.Entry, out var c)) { cat = c.cat; return true; }
        return false;
    }

    /// <summary>The old single setting a per-section copy came from (null for any other entry).</summary>
    internal static ConfigEntryBase GlobalOf(ConfigEntryBase e) => e != null && _copy.TryGetValue(e, out var c) ? c.global : null;

    /// <summary>Is this row the old single setting, or its copy in the given section (any section when <paramref name="has"/> is false)?</summary>
    internal static bool Same(MenuItem it, ConfigEntryBase global, Cat section, bool has)
    {
        if (it.Entry == null) return false;
        if (it.Entry == global) return true;
        return _copy.TryGetValue(it.Entry, out var c) && c.global == global && (!has || c.cat.Equals(section));
    }

    private static Look<T> Make<T>(ConfigFile cfg, ConfigEntry<T> g, IEnumerable<Cat> slots)
    {
        var by = new PerCat<T>(cfg, g.Definition.Key, (T)g.DefaultValue, g.Description?.Description + " (this weapon / countermeasure section's own copy)", g, slots);
        _seed.Add(() => { foreach (var (_, e) in by.Slots) e.Value = g.Value; });
        foreach (var (cat, e) in by.Slots) _copy[e] = (g, cat);
        return new Look<T>(by, g);
    }

    /// <summary>Binds every per-section copy (Plugin.BindPerType, after the old single entries are bound).</summary>
    internal static void Bind(ConfigFile cfg, List<Cat> weapons)
    {
        // which sections have a copy: the editor's SPLIT rows ("in: ..." lists)
        var all = weapons;
        var seekers = weapons.FindAll(c => c.R == Role.Sam || c.R == Role.Ssm || c.R == Role.Bomb || c.R == Role.Asw);
        var beams = weapons.FindAll(c => c.R == Role.Sam || c.R == Role.Ssm || c.R == Role.Gun || c.R == Role.Bomb);
        var missiles = weapons.FindAll(c => c.R == Role.Sam || c.R == Role.Ssm);
        var ssm = weapons.FindAll(c => c.R == Role.Ssm);
        var guns = weapons.FindAll(c => c.R == Role.Gun);
        var cms = new List<Cat> { new Cat(Kind.Ship, Role.Countermeasure), new Cat(Kind.Sub, Role.Countermeasure), new Cat(Kind.Air, Role.Countermeasure) };
        var cmShipAir = new List<Cat> { new Cat(Kind.Ship, Role.Countermeasure), new Cat(Kind.Air, Role.Countermeasure) };
        var cmShipSub = new List<Cat> { new Cat(Kind.Ship, Role.Countermeasure), new Cat(Kind.Sub, Role.Countermeasure) };

        CarriedMunitions = Make(cfg, Plugin.CarriedMunitions, all);
        WeaponTrailSeconds = Make(cfg, Plugin.WeaponTrailSeconds, all);
        DeathMarkerSeconds = Make(cfg, Plugin.DeathMarkerSeconds, all);
        ExplosionSeconds = Make(cfg, Plugin.ExplosionSeconds, all);
        ExplosionOpacity = Make(cfg, Plugin.ExplosionOpacity, all);
        MunitionsOpaque = Make(cfg, Plugin.MunitionsOpaque, all);
        ConeOpacity = Make(cfg, Plugin.ConeOpacity, seekers);
        MunitionConeWidth = Make(cfg, Plugin.MunitionConeWidth, seekers);
        SeekerFramePosition = Make(cfg, Plugin.SeekerFramePosition, seekers);
        SeekerFromShape = Make(cfg, Plugin.SeekerFromShape, seekers);
        ObliqueCones = Make(cfg, Plugin.ObliqueCones, seekers);
        RoundedConeEnds = Make(cfg, Plugin.RoundedConeEnds, seekers);
        SeekerFovFill = Make(cfg, Plugin.SeekerFovFill, seekers);
        SoftBeams = Make(cfg, Plugin.SoftBeams, beams);
        BeamGlowWidth = Make(cfg, Plugin.BeamGlowWidth, beams);
        BeamGlowStrength = Make(cfg, Plugin.BeamGlowStrength, beams);
        ClipAtSea = Make(cfg, Plugin.ClipAtSea, beams);
        SurfaceSearchFanDeg = Make(cfg, Plugin.SurfaceSearchFanDeg, ssm);
        SeaSkimmerCut = Make(cfg, Plugin.SeaSkimmerCut, ssm);
        SeaSkimmerStartPercent = Make(cfg, Plugin.SeaSkimmerStartPercent, ssm);
        SeaSkimmerEndHeightM = Make(cfg, Plugin.SeaSkimmerEndHeightM, ssm);
        GameLookJets = Make(cfg, Plugin.GameLookJets, missiles);
        FastGunRpm = Make(cfg, Plugin.FastGunRpm, guns);
        CountermeasureLabels = Make(cfg, Plugin.CountermeasureLabels, cms);
        ChaffPuffs = Make(cfg, Plugin.ChaffPuffs, cmShipAir);
        DecoyCaptureLines = Make(cfg, Plugin.DecoyCaptureLines, cms);
        TowedDecoyWash = Make(cfg, Plugin.TowedDecoyWash, cmShipSub);
        GameLookCountermeasures = Make(cfg, Plugin.GameLookCountermeasures, cms);
    }

    /// <summary>Layout 6: every copy starts from the old single value (once).</summary>
    internal static void Seed() { foreach (var s in _seed) s(); }
}
