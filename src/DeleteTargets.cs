// The objects of one tc_delete call (TcAgent-internal#586): one object (parentPath + name, as before) or several (paths: full
// tree paths). Several objects are confirmed with ONE question that lists all of them, so an agent that cleans up unused
// objects collects them first and the user sees the whole list before anything is deleted. Pure logic (no TwinCAT, no IDE),
// so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public static class DeleteTargets
{
    /// <summary>The most objects of one call.</summary>
    public const int Max = 50;

    /// <summary>The objects to delete: (parent, child) in the given order, without duplicates. Throws with a hint for the agent
    /// when the arguments are missing, mixed or a path has no parent.</summary>
    public static List<(string Parent, string Child)> Parse(JsonObject a)
    {
        var parent = Text(a?["parentPath"]);
        var name = Text(a?["name"]);
        var paths = Paths(a?["paths"]);
        if (paths.Count > 0 && (parent != null || name != null))
            throw new Exception("Give either paths (several objects) or parentPath + name (one object), not both.");
        if (paths.Count == 0)
            return new List<(string, string)>
            {
                (parent ?? throw new Exception("parentPath is required: the path of the parent item (or paths for several objects)"),
                 name ?? throw new Exception("name is required: the name of the child to delete, without its path"))
            };
        if (paths.Count > Max) throw new Exception($"At most {Max} objects per call - split the list.");
        var list = new List<(string, string)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in paths)
        {
            var cut = p.LastIndexOf('^');
            if (cut <= 0 || cut == p.Length - 1) throw new Exception($"'{p}' is not a full tree path (parent^name), e.g. 'TIPC^Plc^Plc Project^POUs^FB_Old'.");
            if (seen.Add(p)) list.Add((p[..cut], p[(cut + 1)..]));
        }
        return list;
    }

    /// <summary>The question for several objects: one line per object with its backup and, if any, a warning.</summary>
    public static string Describe(IReadOnlyList<(string Parent, string Child)> targets, IReadOnlyList<string> backups, IReadOnlyList<string> warnings)
    {
        if (targets.Count == 1)
            return $"Delete {targets[0].Child} from {targets[0].Parent} in the project. Backup: {At(backups, 0)}" +
                   (At(warnings, 0) is { } w ? " WARNING: " + w : "");
        var lines = new List<string> { $"Delete these {targets.Count} objects from the project (one backup each, restorable with tc_import kind=plcopen):" };
        for (var i = 0; i < targets.Count; i++)
        {
            lines.Add($"- {targets[i].Parent}^{targets[i].Child}");
            if (At(warnings, i) is { } w) lines.Add("  WARNING: " + w);
        }
        if (backups?.Count > 0) lines.Add("Backups in: " + (Path.GetDirectoryName(backups[0]) ?? backups[0]));
        return string.Join("\n", lines);
    }

    static string At(IReadOnlyList<string> l, int i) => l != null && i < l.Count ? l[i] : null;

    static string Text(JsonNode n) => n is JsonValue v && v.ToString().Trim() is { Length: > 0 } s ? s : null;

    // a JSON array of strings, or one string with the paths separated by new lines or ';'
    static List<string> Paths(JsonNode n)
    {
        IEnumerable<string> raw = n switch
        {
            JsonArray arr => arr.Select(x => x is JsonValue v ? v.ToString() : null),
            JsonValue v => v.ToString().Split(new[] { '\n', '\r', ';' }),
            _ => Enumerable.Empty<string>()
        };
        return raw.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
    }
}
