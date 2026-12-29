// Pure part of tc_watch: the names and the new content of a watch list of the IDE and its text for the agent (no IDE, no ADS,
// so the unit tests link this file). An entry is written like in the window: device.PLC project.object.variable; the agent
// uses the ADS path (MAIN.nCounter), the first two parts are added and removed here.
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json.Nodes;

namespace TcAgent;

public static class WatchLists
{
    public const int Count = 4, Default = 4, MaxEntries = 100;

    /// <summary>One PLC project of the solution and its name in the watch lists (Station.PlcProject), null when the IDE does not know it.</summary>
    public sealed record Plc(string Name, string Prefix, int Port);

    /// <summary>The names of the call: a list, the JSON text of a list, or one name.</summary>
    public static List<string> Names(JsonNode n)
    {
        if (n is JsonValue v)
        {
            var s = v.ToString().Trim();
            if (s.StartsWith('[') && s.EndsWith(']')) try { n = JsonNode.Parse(s); } catch (System.Text.Json.JsonException) { }
            if (n is JsonValue) return s.Split(new[] { '\n', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }
        return (n as JsonArray)?.Select(x => x?.ToString().Trim()).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new List<string>();
    }

    /// <summary>The lists to read: null = all.</summary>
    public static List<int> Lists(string list) =>
        string.IsNullOrWhiteSpace(list) ? Enumerable.Range(1, Count).ToList() : new List<int> { One(list) };

    /// <summary>The list to change or show, default Watch 4: the lists of the user stay as they are.</summary>
    public static int One(string list) =>
        string.IsNullOrWhiteSpace(list) ? Default
        : int.TryParse(list.Trim(), out var i) && i is >= 1 and <= Count ? i
        : throw new Exception($"list must be 1 to {Count} (Watch 1 to Watch {Count})");

    /// <summary>PLC project and ADS path of an entry; plc null: the entry belongs to no PLC project of the solution.</summary>
    public static (Plc Plc, string Path) Split(string entry, IEnumerable<Plc> plcs)
    {
        foreach (var p in plcs)
            if (p.Prefix != null && entry.StartsWith(p.Prefix + ".", StringComparison.OrdinalIgnoreCase)) return (p, entry[(p.Prefix.Length + 1)..]);
        return (null, entry);
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The content after add or set: the order is kept, an entry comes once.</summary>
    public static List<string> Target(IReadOnlyList<string> before, string action, IReadOnlyList<string> entries)
    {
        var r = new List<string>(action == "set" ? Array.Empty<string>() : before);
        foreach (var e in entries) if (!r.Any(x => Same(x, e))) r.Add(e);
        if (r.Count > MaxEntries && r.Count > before.Count) throw new Exception($"At most {MaxEntries} entries per watch list - every entry costs time in the IDE while it is online.");
        return r;
    }

    /// <summary>The content after remove: a name is the whole entry or its ADS path. missing: names that are not in the list.</summary>
    public static List<string> Without(IReadOnlyList<string> before, IReadOnlyList<string> names, IReadOnlyList<Plc> plcs, out List<string> missing)
    {
        bool Hit(string entry, string name) => Same(entry, name) || Same(Split(entry, plcs).Path, name);
        missing = names.Where(n => !before.Any(b => Hit(b, n))).ToList();
        return before.Where(b => !names.Any(n => Hit(b, n))).ToList();
    }

    /// <summary>What changed, one line per entry.</summary>
    public static string Changes(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var o = new StringBuilder();
        foreach (var x in before.Where(b => !after.Any(a => Same(a, b)))) o.Append("  - ").Append(x).Append('\n');
        foreach (var x in after.Where(a => !before.Any(b => Same(a, b)))) o.Append("  + ").Append(x).Append('\n');
        return o.Length == 0 ? "  (no change)\n" : o.ToString();
    }

    /// <summary>One list with its values. entries null: the window is closed and its content could not be read.</summary>
    public static string Text(int list, bool open, IReadOnlyList<string> entries, Func<string, int, string> value)
    {
        var o = new StringBuilder($"Watch {list}{(open ? "" : " (window closed)")}: ");
        if (entries == null) return o.Append("content not readable while the window is closed - action=show opens it\n").ToString();
        if (entries.Count == 0) return o.Append("empty\n").ToString();
        o.Append(entries.Count).Append(entries.Count == 1 ? " entry\n" : " entries\n");
        for (int i = 0; i < entries.Count; i++)
        {
            o.Append("  ").Append(entries[i]);
            if (value?.Invoke(entries[i], i) is { } v) o.Append(" = ").Append(v);
            o.Append('\n');
        }
        return o.ToString();
    }

    /// <summary>The value of an entry: the one the IDE shows, else the one read over ADS (null = none).</summary>
    public static string Shown(IReadOnlyList<string> ide, int index, Func<string> ads) =>
        At(ide, index) is { Length: > 0 } v ? Cut(v) : ads();

    /// <summary>The first part of the path that does not exist below one that does: MAIN.fb.Typo for MAIN.fb.Typo.x. null when
    /// the whole path exists, or not even its first part.</summary>
    public static string Missing(string path, Func<string, bool> exists)
    {
        if (exists(path)) return null;
        for (var p = path; p.LastIndexOf('.') is > 0 and var dot; p = p[..dot])
            if (exists(p[..dot])) return p;
        return null;
    }

    /// <summary>Where the names were checked. ads_symbols without netId reads this PC, which can run another program.</summary>
    public static string Checked(string net) =>
        $"Checked: the declarations of the project and the PLC on its target {(string.IsNullOrEmpty(net) ? "(local)" : net)}. To search with ads_symbols give this netId - " +
        "without it, it lists the PLC of this PC, which can run another program. A property without {attribute 'monitoring'} is refused too: the IDE has no value of it.";

    /// <summary>A long value (an array, a text) shortened.</summary>
    public static string Cut(string s) => s.Length > 200 ? s[..200] + " ..." : s;

    /// <summary>In place of the value of a property the IDE does not have either. note: the words of the IDE.</summary>
    public static string PropertyValue(string note) =>
        string.IsNullOrWhiteSpace(note) ? "(property: only the IDE has its value - this window must be open and the IDE logged in)" : $"(property, the IDE has no value: {note.Trim().Trim('<', '>')})";

    public static string At(IReadOnlyList<string> l, int i) => l != null && i < l.Count ? l[i] : null;

    public static List<string> Strings(JsonNode n) => (n as JsonArray)?.Select(x => x?.ToString() ?? "").ToList();
}
