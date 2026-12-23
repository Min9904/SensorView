using System;
using System.Collections.Generic;
using System.Text;
using SeaPower;
using SeapowerUI;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// What the game's map says about a contact in its texts and layers, said by Sensor View's labels instead (user 2026-12-23: "some 2d stuff needs to be translated / kept / added in"):
/// ships by their own names; the track number and type and how far your crew has got with it; true bearing and range from the selected unit; which sensors hold it. Read from the
/// game's own map entry, so nothing is told that the flat map does not tell.
/// </summary>
internal static class Chart
{
    private static readonly Dictionary<ObjectBase, MapUnitViewModel> _entries = new Dictionary<ObjectBase, MapUnitViewModel>();
    private static int _frame = -1;

    /// <summary>The game's own map entry for an object: null when your side does not have it on the map.</summary>
    internal static MapUnitViewModel Of(ObjectBase o)
    {
        if (o == null) return null;
        if (_frame != Time.frameCount)
        {
            _frame = Time.frameCount;
            _entries.Clear();
            var known = Game.Map?.MapKnownUnits;
            if (known != null)
                foreach (MapUnitViewModel m in known.AllUnits)
                    if (m?.Unit?.BaseObject is ObjectBase b) _entries[b] = m;
        }
        return _entries.TryGetValue(o, out MapUnitViewModel e) ? e : null;
    }

    internal static bool LayerOn(string name) => Game.Map?.DisplayMap?.DisplayState?.IsLayerVisible(name) != false;

    /// <summary>Your own units, and a contact that has said who it is, by name; everybody else as Sensor View has it (class, or track number). Aircraft in full only with their whole
    /// label: "F1CG 334th Sqn-3" four times over is a wall of text.</summary>
    internal static string NameOf(ObjectBase o, bool whole)
    {
        if (o is WeaponBase || o.IsAirUnit && !whole) return null;
        try
        {
            if (!o.IsPlayerObject && !(Of(o)?.Unit is Vehicle { HasReportedIdentity: true })) return null;
            string name = o.DisplayNameShort, type = o.ClassNameShort;
            if (string.IsNullOrWhiteSpace(name)) return null;
            // ("VP-45" says less than "P-3C VP-45")
            return o.IsAirUnit && !string.IsNullOrEmpty(type) && name.IndexOf(type, StringComparison.OrdinalIgnoreCase) < 0 ? type + " " + name : name;
        }
        catch (Exception e) { Mod.LogOnce("chart-name", e); return null; }
    }

    /// <summary>What the layers of the map's own menu leave out: wingmen, sonobuoys.</summary>
    internal static bool Hidden(ObjectBase o)
    {
        if (o is WeaponBase w) return w._ap != null && w._ap._subType == Ammunition.Type.Sonobuoy && !LayerOn("WEAPON_SONOBUOYS");
        return !LayerOn("CONTACT_WINGMEN") && o.IsAirUnit && o.Formation != null && !o.IsFormationLeader && Of(o) != null;
    }

    /// <summary>Units the game's map merges when their symbols overlap: your own and your allies' of one formation. Another side's never: it would tell who belongs together.</summary>
    internal static object FormationOf(ObjectBase o)
    {
        if (o is WeaponBase || o.IsDestroyed || o.Formation == null || o._taskforce == null) return null;
        Taskforce us = Globals._playerTaskforce;
        return o._taskforce == us || us != null && us.RelationshipTo(o._taskforce) == RelationsState.Friendly ? o.Formation : null;
    }

    internal static string FormationName(ObjectBase o) => string.IsNullOrWhiteSpace(o.Formation?.Name) ? null : o.Formation.Name;

    private static readonly StringBuilder _b = new StringBuilder();

    /// <summary>The map's first line: quick number, track number and type. Its signs in words, or left out where the label says it.</summary>
    internal static string Head(ObjectBase o)
    {
        MapUnitViewModel m = Of(o);
        string line = m?.ContactInfoLine1;
        if (string.IsNullOrEmpty(line)) return null;
        // (not identified: its number is its name already)
        if (m.Unit != null && !m.Unit.Identified.Value && !SensorView.SensorViewApi.Info.ShowAllUnits) line = line.Replace(m.Unit.Id.ToString(), "");
        // (how far the selected unit's crew has got with it, last in brackets: Sensor View has that behind the name)
        int last = line.LastIndexOf("  (", StringComparison.Ordinal);
        if (last >= 0 && line.EndsWith(")")) line = line.Substring(0, last);
        _b.Clear();
        foreach (char c in line)
            switch (c)
            {
                case '\u2567': _b.Append("lased"); break;
                case '\u2660': _b.Append("lead "); break;
                case '^': _b.Append("wing "); break;
                case '\u25D8': case '\u0192': case '\u25B2': case '\u25BC': break;   // seen by, decoyed, jammed
                default: _b.Append(c); break;
            }
        string s = _b.ToString().Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s.Length == 0 ? null : s;
    }

    /// <summary>True bearing and range from the selected unit, how far its jammed radar still sees. (Which sensors hold it stands behind its name.)</summary>
    internal static string Foot(Picture pic, ObjectBase o)
    {
        _b.Clear();
        ObjectBase from = Game.Selected;
        if (from != null && from != o && LayerOn("CONTACT_INFO_RANGE") && pic.View.PlaceOf(from, out Vector3 a) && pic.View.PlaceOf(o, out Vector3 b))
        {
            float x = b.x - a.x, z = b.z - a.z, nm = Mathf.Sqrt(x * x + z * z) / Game.UnitsPerNm;
            float bearing = Mathf.Repeat(Mathf.Atan2(x, z) * Mathf.Rad2Deg - Game.North(pic.Centre), 360f);
            _b.Append(Mathf.RoundToInt(bearing) % 360 is int deg && deg < 10 ? "00" : deg < 100 ? "0" : "").Append(deg).Append("\u00B0  ").Append(nm.ToString(nm < 10f ? "0.00" : nm < 100f ? "0.0" : "0")).Append(" nm");
        }
        MapUnitViewModel m = Of(o);
        if (m != null && !o.IsPlayerObject && !o.IsDestroyed)
        {
            string jam = m.ContactInfoLine4;
            if (!string.IsNullOrEmpty(jam)) _b.Append(_b.Length > 0 ? "  " : "").Append("jammed").Append(jam.Length > 1 ? ", sees" + jam.Substring(1) : "");
        }
        return _b.Length == 0 ? null : _b.ToString();
    }
}
