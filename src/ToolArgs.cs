// Checks the arguments of a tool call against the tool's input schema before anything runs.
// A call with a wrong parameter name (tc_plc_search query=... instead of pattern=...) used to run into the tool and failed
// deep inside with "Value cannot be null (Parameter 'str')" - fifteen times in a row in one session, because the message did
// not say what was wrong. Now a missing required parameter is refused at once with the parameter names of the tool and the
// likely meant one ("query -> pattern?"); an unknown parameter next to complete required ones only gets a note.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public static class ToolArgs
{
    /// <summary>Refusal text when a required parameter is missing (null = the call may run).</summary>
    public static string Refusal(string tool, JsonObject schema, JsonObject args)
    {
        var props = Properties(schema);
        if (props.Count == 0) return null;
        var missing = Required(schema).Where(r => !Has(args, r)).ToList();
        if (missing.Count == 0) return null;
        var unknown = Unknown(schema, args);
        var guesses = unknown.Select(u => (u, Closest(u, missing.Concat(props).Distinct()))).Where(x => x.Item2 != null).ToList();
        return $"NOT executed: {tool} needs {string.Join(", ", missing)}" +
               (unknown.Count > 0 ? $"; unknown parameter(s): {string.Join(", ", unknown)}" : "") +
               (guesses.Count > 0 ? $" ({string.Join(", ", guesses.Select(g => $"{g.u} -> {g.Item2}?"))})" : "") +
               $". Parameters of {tool}: {string.Join(", ", props.Select(p => Required(schema).Contains(p) ? p + " (required)" : p))}.";
    }

    /// <summary>A note for unknown parameters of a call that runs (they are ignored), "" when there are none.</summary>
    public static string UnknownNote(string tool, JsonObject schema, JsonObject args)
    {
        var props = Properties(schema);
        if (props.Count == 0) return "";
        var unknown = Unknown(schema, args);
        if (unknown.Count == 0) return "";
        return $"\nNOTE: {tool} ignored unknown parameter(s) " +
               string.Join(", ", unknown.Select(u => Closest(u, props) is { } c ? $"{u} (did you mean {c}?)" : u)) +
               $". Parameters of {tool}: {string.Join(", ", props)}.";
    }

    // These two decide whether a call only reads or only shows (PolicyClasses.cs, Confirm.cs). A tool that does not know them would
    // act for real while the checks before it believe otherwise - so such a call is refused, not run with a note.
    static readonly string[] Deciding = { "dryRun", "action" };

    /// <summary>Refusal text when a changing tool gets one of the deciding parameters without having it (null = the call may run).</summary>
    public static string DecidingRefusal(string tool, JsonObject schema, JsonObject args, ToolClass toolClass)
    {
        if (args == null || toolClass == ToolClass.Read) return null;
        var props = Properties(schema);
        var wrong = args.Select(a => a.Key).Where(k => !props.Contains(k) && Deciding.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        if (wrong.Count == 0) return null;
        return $"NOT executed: {tool} has no parameter {string.Join(", ", wrong)}" +
               (wrong.Any(k => k.Equals("dryRun", StringComparison.OrdinalIgnoreCase) && !props.Contains("dryRun")) ? " - it cannot only show what it would do" : "") +
               $". Call it without. Parameters of {tool}: {(props.Count == 0 ? "none" : string.Join(", ", props))}.";
    }

    /// <summary>The action of a built-in tool as all checks and the tool itself compare it: without blanks around it, lower case.
    /// Plugin tools get theirs unchanged.</summary>
    public static void NormalizeAction(string tool, JsonObject args)
    {
        if (tool.StartsWith("x_", StringComparison.Ordinal)) return;
        if (args?["action"] is JsonValue v && v.TryGetValue<string>(out var s) && s.Trim().ToLowerInvariant() is var n && n != s) args["action"] = n;
    }

    static List<string> Properties(JsonObject schema) =>
        (schema?["properties"] as JsonObject)?.Select(p => p.Key).ToList() ?? new List<string>();

    static List<string> Required(JsonObject schema) =>
        (schema?["required"] as JsonArray)?.Select(x => x?.ToString()).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new List<string>();

    static bool Has(JsonObject args, string key) =>
        args != null && args.TryGetPropertyValue(key, out var v) && v != null;

    static List<string> Unknown(JsonObject schema, JsonObject args)
    {
        var props = new HashSet<string>(Properties(schema), StringComparer.Ordinal);
        // _meta and similar protocol fields are not parameters of the tool
        // expectSolution is checked for every tool (ToolRegistry.CallTool), even where the schema does not list it
        return args == null ? new List<string>() : args.Select(a => a.Key).Where(k => !props.Contains(k) && !k.StartsWith("_") && k != "expectSolution").ToList();
    }

    // words agents use for a parameter that has another name in TcAgent
    static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pattern"] = new[] { "query", "search", "text", "term", "regex", "searchText", "q" },
        ["path"] = new[] { "treePath", "itemPath", "objectPath", "node" },
        ["name"] = new[] { "library", "libraryName", "objectName" },
        ["netId"] = new[] { "amsNetId", "target", "targetNetId" },
        ["declaration"] = new[] { "decl" },
        ["implementation"] = new[] { "impl", "code", "body" },
    };

    /// <summary>The parameter most likely meant: same name in another case, a known synonym, or a small typing distance.</summary>
    public static string Closest(string given, IEnumerable<string> candidates)
    {
        var list = candidates.ToList();
        if (list.FirstOrDefault(c => c.Equals(given, StringComparison.OrdinalIgnoreCase)) is { } same) return same;
        foreach (var c in list)
            if (Synonyms.TryGetValue(c, out var syn) && syn.Contains(given, StringComparer.OrdinalIgnoreCase)) return c;
        string best = null; int bestD = int.MaxValue;
        foreach (var c in list)
        {
            int d = Distance(given.ToLowerInvariant(), c.ToLowerInvariant());
            if (d < bestD) { bestD = d; best = c; }
        }
        return best != null && bestD <= Math.Max(1, Math.Min(given.Length, best.Length) / 3) ? best : null;
    }

    static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }
}
