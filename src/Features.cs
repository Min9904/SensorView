using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace SensorView;

/// <summary>Sensor View's own optional drawings a module can take over (extension API 3, to-do 74 stage 2).</summary>
internal enum Feature
{
    Terrain, Grid, Models, Symbols, Labels, Trails, Wakes, Fans, Layer, Fires, Cavitation, Pings, Beams, CiwsBeams, SeekerCones, Links,
    Routes, Cables, Jamming, Lasers, Rounds, Explosions, EndMarkers, RadarRings,
    // "cables" split by kind (to-do 86, 2026-11-05): each can be taken over alone; Replaces "cables" claims all five
    CablesTowed, CablesVds, CablesDipping, CablesMad, CablesDecoys,
}

/// <summary>
/// The feature registry (user 2026-11-03: "I draw illuminator beams, switch yours off"). Each built-in feature has an id, a name, the
/// menu rows that set it (greyed with "handled by &lt;mod&gt;" while a module draws it) and one test at its draw site,
/// <see cref="Ours"/>. A module claims features with SensorViewModule.Replaces; when several running modules claim one, the user picks
/// in the Mods tab ([Display] FeatureOwners, "id=module id" pairs, "sensorview" = ours); else the first claimant in load order draws it.
/// The owners are worked out again only when something they depend on changes (Extensions.Version, the master switch, the choices).
/// </summary>
internal static class Features
{
    internal const string BuiltIn = "sensorview";

    /// <summary>The sub-features of "cables" are "cables.towed", "cables.vds" ... (to-do 86).</summary>
    internal const string CablesPrefix = "cables.";

    /// <summary>The feature indexes a Replaces id stands for: "cables" = itself and its five kinds; anything else = itself.</summary>
    internal static IEnumerable<int> Expand(string id)
    {
        int i = IndexOf(id);
        if (i < 0) yield break;
        yield return i;
        if (i != (int)Feature.Cables) yield break;
        for (int k = 0; k < _defs.Length; k++)
            if (_defs[k].Id.StartsWith(CablesPrefix, StringComparison.OrdinalIgnoreCase)) yield return k;
    }

    private sealed class Def
    {
        internal string Id;
        internal TextKey Name;
        internal Func<IEnumerable<ConfigEntryBase>> Entries;
    }

    private static readonly Def[] _defs = new Def[Enum.GetValues(typeof(Feature)).Length];
    private static readonly Extensions.Entry[] _owner = new Extensions.Entry[_defs.Length];
    private static int _version = -1;
    private static bool _master;
    private static string _choicesRaw;
    private static readonly Dictionary<string, string> _choices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    static Features()
    {
        Add(Feature.Terrain, "terrain", "Terrain", () => E(M.TerrainLook, Plugin.ShowTerrain, Plugin.TerrainBands));
        Add(Feature.Grid, "grid", "Sea grid and range rings", () => E(Plugin.ShowGrid, Plugin.ShowRangeRings));
        Add(Feature.Models, "models", "Unit and weapon models", () => Join(P(Plugin.ModelsBy), P(Plugin.FrontOnlyBy), P(Plugin.ModelOpacityBy),
            P(Plugin.ModelGlowBy), P(Plugin.ModelMinPixelsBy), E(M.Models, M.FrontOnly, M.ModelOpacity, M.ModelGlow, M.ModelMinPixels, M.ModelStyle, Plugin.ForceModels, Plugin.MunitionsOpaque, Plugin.CarriedMunitions, Plugin.GlowBloom)));
        Add(Feature.Symbols, "symbols", "Track symbols", () => Join(P(Plugin.HideSymbolBy), E(M.Symbols, M.HideSymbol, M.SymbolSize, Plugin.IconPixels, Plugin.SymbolLineOpacity)));
        Add(Feature.Labels, "labels", "Unit and weapon labels", () => Join(P(Plugin.LabelsBy), E(M.UnitLabels, M.WeaponLabels, M.LabelStyle, M.LabelRows, M.LabelSpeed, Plugin.HideOverlappingLabels, Plugin.EveryLabel, Plugin.UnitStats, Plugin.ShowRadial)));
        Add(Feature.Trails, "trails", "Trails", () => Join(P(Plugin.TrailsBy), E(M.Trails, Plugin.TrailSeconds, Plugin.WeaponTrailSeconds)));
        Add(Feature.Wakes, "wakes", "Wakes", () => E(Plugin.ShowWakeBubbles));
        Add(Feature.Fans, "fans", "Bearing-only fans", () => E(Plugin.ShowBearingFans));
        Add(Feature.Layer, "layer", "Sonar layer", () => E(Plugin.ShowLayer));
        Add(Feature.Fires, "fires", "Fires", () => E(Plugin.ShowFires));
        Add(Feature.Cavitation, "cavitation", "Cavitation bubbles", () => E(M.Cavitation, Plugin.AllCavitation));
        Add(Feature.Pings, "pings", "Sonar pings", () => E(Plugin.ShowPings));
        Add(Feature.Beams, "beams", "Radar beams on targets (illuminators, fire control)", () => E(M.Beams, M.RadarOrigin, Plugin.BeamFromDish, Plugin.DishAimTolerance));
        Add(Feature.CiwsBeams, "ciwsbeams", "CIWS radar beams", () => E(Plugin.CiwsRadarBeams));
        Add(Feature.SeekerCones, "seekercones", "Seeker cones", () => Join(P(Plugin.SearchConesBy), P(Plugin.TrackingConesBy),
            E(M.Cones, M.SeekerStart, M.SurfaceSearch, Plugin.ConeOpacity, Plugin.ReceiveConeOpacity, Plugin.MunitionConeWidth, Plugin.SeekerFramePosition, Plugin.SeekerFromShape,
              Plugin.ObliqueCones, Plugin.RoundedConeEnds, Plugin.SeekerFovFill, Plugin.SurfaceSearchFanDeg, Plugin.SeaSkimmerCut,
              Plugin.SeaSkimmerStartPercent, Plugin.SeaSkimmerEndHeightM)));
        Add(Feature.Links, "links", "Datalink, command and wire lines", () => Join(P(Plugin.AllLinksBy), E(M.Links)));
        Add(Feature.Routes, "routes", "Weapon routes and search patterns", () => Join(P(Plugin.RoutesBy), P(Plugin.AllRoutesBy), E(M.Routes)));
        Add(Feature.Cables, "cables", "Towed gear and cables", () => E(M.TowCables));
        Add(Feature.Jamming, "jamming", "Jamming", () => E(Plugin.ShowJamming));
        Add(Feature.Lasers, "lasers", "Laser designators", () => E(Plugin.ShowLasers));
        Add(Feature.Rounds, "rounds", "Gun rounds and CIWS tracers", () => Join(P(Plugin.RoundsBy),
            E(M.GunRounds, M.Tracers, Plugin.CiwsGameTracers, Plugin.CiwsTracerBrightness, Plugin.CiwsTracerScale, Plugin.FastGunRpm)));
        Add(Feature.Explosions, "explosions", "Explosions and splashes", () => Join(P(Plugin.ExplosionsBy), P(Plugin.SplashesBy),
            E(M.Explosions, M.Splashes, Plugin.ExplosionSeconds, Plugin.ExplosionOpacity)));
        Add(Feature.EndMarkers, "endmarkers", "Weapon end markers", () => Join(P(Plugin.EndMarkersBy), E(M.EndMarkers, Plugin.DeathMarkerSeconds)));
        Add(Feature.RadarRings, "radarrings", "Radar range rings", () => E(M.RadarRings, M.RingType, Plugin.ShowRadarRings, Plugin.RingsFor, Plugin.RingsSurface,
            Plugin.RingsAir, Plugin.AirRingAltitudeMeters));
        // the towed-gear row (TowedBy) stays with "cables": it greys only when a module draws all of them
        Add(Feature.CablesTowed, CablesPrefix + "towed", "Towed sonar arrays", () => E(M.TowedArrays));
        Add(Feature.CablesVds, CablesPrefix + "vds", "Variable depth sonar (VDS)", () => E(M.Vds));
        Add(Feature.CablesDipping, CablesPrefix + "dipping", "Dipping sonar", () => E(M.DippingSonar));
        Add(Feature.CablesMad, CablesPrefix + "mad", "MAD (towed bird and fixed boom)", () => E(M.Mad));
        Add(Feature.CablesDecoys, CablesPrefix + "decoys", "Towed decoys", () => E(M.TowedDecoys));
    }

    private static void Add(Feature f, string id, string name, Func<IEnumerable<ConfigEntryBase>> entries) =>
        _defs[(int)f] = new Def { Id = id, Name = new TextKey("feature." + id, name, "a Sensor View feature a mod can take over"), Entries = entries };

    private static IEnumerable<ConfigEntryBase> E(params ConfigEntryBase[] e) => e;

    private static IEnumerable<ConfigEntryBase> P<T>(PerCat<T> p)
    {
        if (p == null) yield break;
        foreach (var (_, e) in p.Slots) yield return e;
    }

    private static IEnumerable<ConfigEntryBase> Join(params IEnumerable<ConfigEntryBase>[] parts)
    {
        foreach (var part in parts) foreach (ConfigEntryBase e in part) yield return e;
    }

    // ---- the test at each draw site ----

    /// <summary>Sensor View draws this feature itself (no running module has taken it over), and the picture being drawn has its layer (Layers).</summary>
    internal static bool Ours(Feature f)
    {
        if (!Layers.On(Layers.Of(f))) return false;
        Refresh();
        return _owner[(int)f] == null;
    }

    internal static int Count => _defs.Length;

    internal static string IdOf(int i) => _defs[i].Id;

    internal static string NameOf(int i) => _defs[i].Name.T;

    internal static int IndexOf(string id)
    {
        if (string.IsNullOrEmpty(id)) return -1;
        for (int i = 0; i < _defs.Length; i++) if (string.Equals(_defs[i].Id, id.Trim(), StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>The module drawing feature i now, or null (Sensor View's own).</summary>
    internal static Extensions.Entry Owner(int i)
    {
        Refresh();
        return i >= 0 && i < _owner.Length ? _owner[i] : null;
    }

    /// <summary>The running modules that claim feature i, in load order.</summary>
    internal static List<Extensions.Entry> Claimants(int i)
    {
        var l = new List<Extensions.Entry>();
        if (i < 0 || i >= _defs.Length) return l;
        foreach (Extensions.Entry e in Extensions.All)
            if (e.Runs && e.Replaces != null && Array.IndexOf(e.Replaces, i) >= 0) l.Add(e);
        return l;
    }

    // ---- the user's choice where several draw one ----

    internal static string Choice(int i)
    {
        ParseChoices();
        return _choices.TryGetValue(_defs[i].Id, out string v) ? v : null;
    }

    /// <summary>Who draws feature i: a module id, BuiltIn, or null = the default (the first claimant).</summary>
    internal static void SetChoice(int i, string owner)
    {
        ParseChoices();
        if (owner == null) _choices.Remove(_defs[i].Id); else _choices[_defs[i].Id] = owner;
        var parts = new List<string>();
        foreach (var kv in _choices) parts.Add(kv.Key + "=" + kv.Value);
        Plugin.FeatureOwners.Value = string.Join(",", parts);
        _version = -1;
    }

    private static void ParseChoices()
    {
        string raw = Plugin.FeatureOwners?.Value ?? "";
        if (raw == _choicesRaw) return;
        _choicesRaw = raw;
        _choices.Clear();
        foreach (string part in raw.Split(','))
        {
            int eq = part.IndexOf('=');
            if (eq > 0) _choices[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Trim();
        }
        _version = -1;
    }

    private static void Refresh()
    {
        bool master = Plugin.ShowExtensions != null && Plugin.ShowExtensions.Value;
        ParseChoices();
        if (_version == Extensions.Version && master == _master) return;
        _version = Extensions.Version;
        _master = master;
        for (int i = 0; i < _owner.Length; i++)
        {
            _owner[i] = null;
            if (!master) continue;
            List<Extensions.Entry> claim = Claimants(i);
            if (claim.Count == 0) continue;
            string choice = _choices.TryGetValue(_defs[i].Id, out string v) ? v : null;
            // a cables kind with no choice of its own follows the user's choice for "cables"
            if (choice == null && _defs[i].Id.StartsWith(CablesPrefix, StringComparison.OrdinalIgnoreCase)
                && _choices.TryGetValue(_defs[(int)Feature.Cables].Id, out string cv)) choice = cv;
            if (string.Equals(choice, BuiltIn, StringComparison.OrdinalIgnoreCase)) continue;
            Extensions.Entry pick = claim.Find(e => string.Equals(e.Id, choice, StringComparison.OrdinalIgnoreCase)) ?? claim[0];
            _owner[i] = pick;
        }
    }

    internal static IEnumerable<TextKey> TextKeys()
    {
        foreach (Def d in _defs) yield return d.Name;
    }

    // ---- the menu ----

    private static Dictionary<ConfigEntryBase, int> _rowFeature;

    /// <summary>The feature a menu row's setting belongs to, or -1 (built once, after the settings are bound).</summary>
    internal static int FeatureOfEntry(ConfigEntryBase e)
    {
        if (e == null) return -1;
        if (_rowFeature == null)
        {
            _rowFeature = new Dictionary<ConfigEntryBase, int>();
            for (int i = 0; i < _defs.Length; i++)
                foreach (ConfigEntryBase c in _defs[i].Entries())
                    if (c != null && !_rowFeature.ContainsKey(c)) _rowFeature[c] = i;
        }
        if (_rowFeature.TryGetValue(e, out int f)) return f;
        // a weapon section's own copy of a split look setting belongs to the old single setting's feature
        ConfigEntryBase g = LookSettings.GlobalOf(e);
        return g != null && _rowFeature.TryGetValue(g, out f) ? f : -1;
    }

    /// <summary>"handled by &lt;module&gt;" for a row whose feature a module draws now, else null.</summary>
    internal static string HandledBy(MenuItem it)
    {
        if (it?.Entry == null) return null;
        int f = FeatureOfEntry(it.Entry);
        Extensions.Entry owner = f >= 0 ? Owner(f) : null;
        return owner == null ? null : owner.Name;
    }
}
