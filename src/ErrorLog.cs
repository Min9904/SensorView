using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using BepInEx.Logging;
using SeaPower;
using UnityEngine;
using LogLevel = BepInEx.Logging.LogLevel;

namespace SensorView;

/// <summary>
/// What goes into LogOutput.log when something fails (user 2026-12-24: "more verbose error logs, the better"). An error that comes every frame is written in full once - and once more for each
/// other error at the same place (up to five) - then only counted: at 100, 1,000, 10,000 times ... With it: what was going on, the versions, and for a member the game no longer has, what
/// is like it there now. Used by Sensor View (Plugin.LogOnce, NoteOnce) and by addons (SensorViewApi.LogError).
/// </summary>
internal static class ErrorLog
{
    private sealed class Told
    {
        internal int Count;
        internal readonly List<(Type type, string message)> Kinds = new List<(Type, string)>();
    }

    private const int MostKinds = 5;
    private static readonly Dictionary<(string source, string key), Told> _told = new Dictionary<(string, string), Told>();
    private static int _mainThread;

    /// <summary>At start-up, on Unity's own thread (what was going on can be asked for only there).</summary>
    internal static void Begin() => _mainThread = System.Threading.Thread.CurrentThread.ManagedThreadId;

    /// <summary>True: the first error with this key. Throws nothing: it is called from the guards.</summary>
    internal static bool Tell(ManualLogSource log, string key, Exception e, LogLevel level = LogLevel.Error)
    {
        if (log == null || e == null) return false;
        try
        {
            int kinds = 0, count;
            lock (_told)   // (only for the count: the text is made and written outside)
            {
                var id = (log.SourceName, key);
                if (!_told.TryGetValue(id, out Told t)) _told[id] = t = new Told();
                count = ++t.Count;
                if (t.Kinds.Count < MostKinds)
                {
                    var kind = (e.GetType(), e.Message);
                    if (!t.Kinds.Contains(kind)) { t.Kinds.Add(kind); kinds = t.Kinds.Count; }
                }
            }
            if (kinds > 0) log.Log(level, $"[{key}] {(kinds > 1 ? $"another error at the same place ({count - 1} before it): " : "")}{e}{Explain(e)}{Going()}{Versions()}");
            else if (count >= 100 && IsPower(count)) log.Log(level, $"[{key}] {count:N0} times now, the last: {e.GetType().Name}: {e.Message}");
            return count == 1;
        }
        catch (Exception x)
        {
            try { log.LogError($"[{key}] {e.GetType().Name} (its report failed: {x.GetType().Name})"); } catch { }
            return false;
        }
    }

    private static bool IsPower(int n) { while (n % 10 == 0) n /= 10; return n == 1; }

    // ---- what was going on ----

    private static string Going()
    {
        if (System.Threading.Thread.CurrentThread.ManagedThreadId != _mainThread) return "\n  while: working on another thread";
        var s = new StringBuilder("\n  while: ");
        // (each part for itself: the game may lack what one of them asks for)
        Part(s, () => $"frame {Time.frameCount}");
        Part(s, Mission);
        Part(s, () => $"view {(Runner.On ? "on" : "off")}, {Plugin.Visibility.Value}{(Plugin.HybridView.Value ? ", hybrid" : "")}{(OptionsMenu.Open ? ", menu open" : "")}");
        Part(s, () => $"{Runner.Contacts.Count} contacts");
        Part(s, () => "following " + Name(Runner.Spectated));
        Part(s, () => "selected " + Name(Runner.ActiveObject));
        return s.ToString().TrimEnd(',', ' ');
    }

    private static void Part(StringBuilder s, Func<string> what)
    {
        try { string t = what(); if (!string.IsNullOrEmpty(t)) s.Append(t).Append(", "); }
        catch (Exception x) { s.Append('(').Append(x.GetType().Name).Append("), "); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Mission() => $"mission {GameTime.missionElapsedTime:F0} s in, x{GameTime.TimeCompression:0.#}";

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Name(ObjectBase o) => ReferenceEquals(o, null) ? "nothing" : o == null ? "something destroyed" : $"{o.ClassNameShort} ({o._obp?._objectIniName ?? o.name})";

    private static string _versions;

    /// <summary>Which Sensor View on which game: the two dlls, told apart also when the version text stays the same.</summary>
    internal static string Versions()
    {
        if (_versions != null) return _versions;
        var s = new StringBuilder("\n  with: ");
        Part(s, () => $"Sensor View {Plugin.Version} (dll of {File.GetLastWriteTime(Path.Combine(Plugin.ModDirectory, "SensorView.dll")):yyyy-MM-dd HH:mm})");
        Part(s, () => $"game {Application.version} (dll {typeof(ObjectBase).Module.ModuleVersionId.ToString("N").Substring(0, 8)})");
        Part(s, () => $"Unity {Application.unityVersion}, {SystemInfo.graphicsDeviceType}");
        return _versions = s.ToString().TrimEnd(',', ' ');
    }

    // ---- a member the game no longer has ----

    /// <summary>For an error of a missing member or type: which, and what the game has now that is like it. Else nothing.</summary>
    internal static string Explain(Exception e)
    {
        try
        {
            for (Exception x = e; x != null; x = x.InnerException)
            {
                if (x is TypeLoadException && !(x is MissingMemberException)) return "\n  missing: a class the game or another mod no longer has. An update took it away or renamed it: this mod needs an update; what does not need it goes on.";
                if (!(x is MissingMemberException)) continue;
                string s = x.Message;
                int at = s.IndexOf("not found: ", StringComparison.Ordinal);
                if (at < 0) return "\n  missing: " + s;
                s = s.Substring(at + 11);
                foreach (string end in new[] { "(", " Due to" }) { int i = s.IndexOf(end, StringComparison.Ordinal); if (i >= 0) s = s.Substring(0, i); }
                s = s.Trim().TrimEnd('\'').Split(' ').Last().Trim('\'');
                int dot = s.EndsWith("..ctor", StringComparison.Ordinal) ? s.Length - 6 : s.LastIndexOf('.');
                if (dot <= 0) return "\n  missing: " + s;
                string type = s.Substring(0, dot), member = s.Substring(dot + 1);
                Type t = HarmonyLib.AccessTools.TypeByName(type.Replace('/', '+'));
                return $"\n  missing: this game has no {type}.{member} as this mod uses it. {(t != null ? Alike(t, member) : "The class is gone too.")} A game update renamed, changed or removed it: " +
                       "this mod needs an update; what does not need it goes on.";
            }
        }
        catch (Exception x) { return $"\n  (could not look further: {x.Message})"; }
        return "";
    }

    /// <summary>"Like it there: bool _towedDecoy, ...": members of a class with a name like the one looked for, with their types.</summary>
    internal static string Alike(Type t, string name)
    {
        try
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            string want = Bare(name);
            var found = new List<(int score, string text)>();
            for (Type c = t; c != null && c != typeof(object) && c != typeof(MonoBehaviour); c = c.BaseType)
                foreach (MemberInfo m in c.GetMembers(all))
                {
                    if (m is MethodInfo { IsSpecialName: true } || m.Name.IndexOf('<') >= 0) continue;
                    string has = Bare(m.Name);
                    int common = has == want ? 1000 : Common(has, want);
                    if (common < 4 || common < want.Length * 0.4f) continue;
                    found.Add((common * 10 - Math.Abs(has.Length - want.Length), Text(m)));
                }
            var best = found.OrderByDescending(f => f.score).Select(f => f.text).Distinct().Take(5).ToList();
            return best.Count > 0 ? "Like it there: " + string.Join("; ", best) + "." : "Nothing there has a name like it.";
        }
        catch (Exception x) { return $"(could not look for the like: {x.Message})"; }
    }

    private static string Bare(string n)
    {
        if (n.StartsWith("get_", StringComparison.Ordinal) || n.StartsWith("set_", StringComparison.Ordinal)) n = n.Substring(4);
        return n.Replace("_", "").ToLowerInvariant();
    }

    /// <summary>The longest run of letters both have.</summary>
    private static int Common(string a, string b)
    {
        int best = 0;
        var run = new int[b.Length + 1];
        for (int i = 0; i < a.Length; i++)
            for (int k = b.Length; k > 0; k--)
            {
                run[k] = a[i] == b[k - 1] ? run[k - 1] + 1 : 0;
                if (run[k] > best) best = run[k];
            }
        return best;
    }

    private static string Text(MemberInfo m) => m switch
    {
        FieldInfo f => $"{Short(f.FieldType)} {f.Name}",
        PropertyInfo p => $"{Short(p.PropertyType)} {p.Name} {{ }}",
        MethodBase b => $"{(b is MethodInfo i ? Short(i.ReturnType) + " " : "")}{b.Name}({string.Join(", ", b.GetParameters().Select(p => Short(p.ParameterType) + " " + p.Name))})",
        _ => m.MemberType + " " + m.Name,
    };

    private static string Short(Type t) => !t.IsGenericType ? t.Name : t.Name.Split('`')[0] + "<" + string.Join(", ", t.GetGenericArguments().Select(Short)) + ">";
}
