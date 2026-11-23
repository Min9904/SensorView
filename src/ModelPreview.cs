using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The game's own models for the "?" pictures (plan: SensorView/PLAN-help-pictures.md), put together the way the game builds a unit
/// (ObjectBaseLoader.BuildModelHierarchy / createObjectPartObject, read 2026-11-11):
///  - the unit's prefab ([Models] ResourcesFolder + ResourcesRoot) is a flat bag of named children, one per part and per level of
///    detail (name_lod1, name_lod2) and damage state (name_d); their own positions in the prefab mean nothing;
///  - the visible unit is the main mesh ([Models] ResourcesMesh) at the origin plus every submodel listed in [Submodels] (or [Models]
///    SubModel1..N): its section gives Mesh (the child's name), Parent (another submodel, else the unit), Position, Rotation, Scale.
/// So model space is the unit's own space in game units (Runner.MetersPerUnit): z forward, y up, a ship's origin on the waterline
/// amidships, an aircraft's or munition's at its middle. Nothing is instantiated; the prefab's shared meshes are drawn in place.
/// Left out, as the live view leaves them out or as they are not shown in flight / submerged: crew, afterburner flames, parts with
/// IsVisible false or DisplayWhenTransport, a submarine's surfaced-only parts (EnabledSurfaced), aircraft landing gear.
/// </summary>
internal static class PvModels
{
    /// <summary>One assembled model: mesh parts with their matrices in model space, the submodels' places by name, the box round it all.</summary>
    internal sealed class Set
    {
        internal readonly List<(Mesh mesh, Matrix4x4 local)> Parts = new List<(Mesh, Matrix4x4)>();
        internal readonly Dictionary<string, Matrix4x4> Nodes = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        internal Bounds Bounds;
        internal bool Ok => Parts.Count > 0;
        /// <summary>Its length (model z) in game units at true size.</summary>
        internal float Length => Mathf.Max(1e-5f, Bounds.size.z);
        /// <summary>A submodel's place in model space (e.g. a radar dish), or fallback when the unit has none of that name.</summary>
        internal Vector3 Node(string name, Vector3 fallback) => Nodes.TryGetValue(name, out Matrix4x4 m) ? (Vector3)m.GetColumn(3) : fallback;
    }

    private static readonly Dictionary<string, Set> _cache = new Dictionary<string, Set>();

    /// <summary>
    /// folder: "/ammunition", "/vessels" or "/aircraft"; file: the ini's base name. far: the game's lowest level of detail (fewer
    /// triangles; used when models go triangle by triangle). damaged: a destroyed ship (the _d parts). Empty set when it has no model.
    /// </summary>
    internal static Set Get(string folder, string file, bool far = false, bool damaged = false)
    {
        string key = folder + "|" + file + "|" + far + "|" + damaged;
        if (_cache.TryGetValue(key, out Set s)) return s;
        s = new Set();
        _cache[key] = s;
        try
        {
            Load(s, folder, file, far, damaged);
            int tris = 0;
            foreach (var (mesh, _) in s.Parts) for (int i = 0; i < mesh.subMeshCount; i++) tris += (int)(mesh.GetIndexCount(i) / 3);
            Plugin.Log.LogInfo($"\"?\" picture model {file}{(far ? " (far)" : "")}{(damaged ? " (damaged)" : "")}: {s.Parts.Count} part(s), {tris} triangles, " +
                               $"{s.Nodes.Count} submodel(s), size {s.Bounds.size * Runner.MetersPerUnit} m");
        }
        catch (Exception e) { Plugin.LogOnce("pvmodel-" + key, e); }
        return s;
    }

    private static void Load(Set s, string folder, string file, bool far, bool damaged)
    {
        IniHandler ini = Utils.openIniFile(folder, "/" + file + ".ini", logErrors: false);
        if (ini == null) return;
        string dir = ini.readValue("Models", "ResourcesFolder", "", false), root = ini.readValue("Models", "ResourcesRoot", "", false);
        string mainMesh = ini.readValue("Models", "ResourcesMesh", "", false);
        GameObject prefab = Singleton<ResourceLoader>.Instance.getGameObjectResource(dir + root, true);
        if (prefab == null) return;
        // the prefab's direct children by name, the first of a name wins (ObjectBaseLoader.FindPrefabChild)
        var children = new Dictionary<string, Transform>();
        foreach (Transform t in prefab.transform) if (!children.ContainsKey(t.name)) children[t.name] = t;
        Transform Child(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name.IndexOf('/') >= 0) return prefab.transform.Find(name);
            return children.TryGetValue(name, out Transform t) ? t : null;
        }
        int lod = far ? Mathf.Max(0, ini.readValue("Models", "LODLevels", 0, false)) : 0;
        string suffix = lod > 0 ? "_lod" + lod : "";
        bool aircraft = folder.Trim('/').Equals("aircraft", StringComparison.OrdinalIgnoreCase);
        bool hideAll = ini.readValue("Models", "HideAllMeshesWithActiveDamageModel", aircraft, false);
        bool first = true;

        // one part: the child's own meshes (it and anything under it) at m; with damaged, its _d twin instead when it has one
        void AddMeshes(string meshName, Matrix4x4 m, bool hideWhenDamaged)
        {
            Transform child = Child(meshName + suffix);
            if (child == null && suffix.Length == 0 && prefab.name == meshName) child = prefab.transform;
            if (damaged)
            {
                Transform twin = Child(meshName + "_d" + suffix);
                if (twin != null) child = twin;
                else if (hideWhenDamaged) return;
            }
            if (child == null) return;
            Matrix4x4 toChild = child.worldToLocalMatrix;
            foreach (MeshFilter mf in child.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                Matrix4x4 local = m * (toChild * mf.transform.localToWorldMatrix);
                s.Parts.Add((mesh, local));
                Bounds b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 w = local.MultiplyPoint3x4(c);
                    if (first) { s.Bounds = new Bounds(w, Vector3.zero); first = false; }
                    else s.Bounds.Encapsulate(w);
                }
            }
        }
        Vector3 ScaleOf(string meshName) { Transform c = Child(meshName + suffix); return c != null ? c.localScale : Vector3.one; }

        // the main mesh: at the origin, unrotated, with the prefab child's own scale
        AddMeshes(mainMesh, Matrix4x4.TRS(Vector3.zero, Quaternion.identity, ScaleOf(mainMesh)), false);

        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // submodels left out: what hangs under them goes too
        var names = new List<string>();
        if (ini.doesSectionExist("Submodels")) names.AddRange(ini.GetAllValuesOfSection("Submodels"));
        else
        {
            int n = ini.readValue("Models", "NumberOfSubModels", 0, false);
            for (int j = 1; j <= n; j++) names.Add(ini.readValue("Models", "SubModel" + j, "", false));
        }
        foreach (string raw in names)
        {
            string name = (raw ?? "").Trim();
            if (name.Length == 0 || !ini.doesSectionExist(name) || s.Nodes.ContainsKey(name)) continue;
            string mesh = ini.readValue(name, "Mesh", "", false), parent = ini.readValue(name, "Parent", "", false);
            Vector3 pos = ini.readValue(name, "Position", Vector3.zero, false), rot = ini.readValue(name, "Rotation", Vector3.zero, false);
            Vector3 scale = ini.doesKeyExist(name, "Scale") ? ini.readValue(name, "Scale", Vector3.one, false) : ScaleOf(mesh);
            // a part with a mesh exists only when the prefab has it at this level of detail (as in game); a part with none is a pivot
            if (mesh.Length > 0 && Child(mesh + suffix) == null) continue;
            Matrix4x4 up = parent.Length > 0 && s.Nodes.TryGetValue(parent, out Matrix4x4 pm) ? pm : Matrix4x4.identity;
            Matrix4x4 m = up * Matrix4x4.TRS(pos, Quaternion.Euler(rot), scale);
            s.Nodes[name] = m;
            string low = name.ToLowerInvariant();
            bool leftOut = parent.Length > 0 && hidden.Contains(parent);                                 // under a part that is left out
            if (low == "crew" || low.Contains("_crew")) leftOut = true;                                  // (the game's own crew test)
            if (low.Contains("afterburner") || ini.readValue(name, "Type", "", false).Equals("Afterburner", StringComparison.OrdinalIgnoreCase)) leftOut = true;
            if (!ini.readValue(name, "IsVisible", true, false)) leftOut = true;
            if (ini.readValue(name, "DisplayWhenTransport", -1, false) > 0) leftOut = true;
            if (ini.doesKeyExist(name, "EnabledSurfaced") && ini.readValue(name, "EnabledSurfaced", false, false)) leftOut = true;   // submerged in the pictures
            if (aircraft && (low.Contains("gear") || low.Contains("wheel")) && !low.Contains("door") && !low.Contains("well")) leftOut = true;   // in flight
            if (leftOut) { hidden.Add(name); continue; }
            if (mesh.Length == 0) continue;
            bool hide = hideAll;
            try { hide = ini.readValue(name, "HideWithActiveDamageModel", hideAll, false); } catch (Exception) { }
            AddMeshes(mesh, m, hide);
        }
    }
}
