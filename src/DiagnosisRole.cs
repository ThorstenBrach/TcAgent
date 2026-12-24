// The diagnosis role of the MCP server (ADR 0024, TcAgent-internal#647): TCAGENT_ROLE=diagnosis. The web Advisor's operator
// chat (DiagServer.cs) starts its MCP server with it. The server then lists only an explicit allow list of reading tools and
// refuses every other tool, also when a client calls one by name - plugin tools included. A tool of class Read is not enough:
// tc_build, tc_open, tc_editor_open or tc_export count as read but change the IDE or write files. For an allowed tool with
// actions, only the actions named here run, and the call must still be of class Read (PolicyClasses.cs).
//
// Pure logic, linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public static class DiagnosisRole
{
    public const string EnvName = "TCAGENT_ROLE";
    public const string Name = "diagnosis";

    // tool -> the actions that may run (null = the tool has no action parameter, every call reads)
    static readonly Dictionary<string, string[]> Allowed = new(StringComparer.Ordinal)
    {
        ["ads_read"] = null,
        ["ads_symbols"] = null,
        ["tc_plc_state"] = null,
        ["tc_condition"] = null,
        ["tc_plc_read"] = null,
        ["tc_plc_search"] = null,
        ["tc_plc_references"] = null,
        ["tc_tree"] = null,
        ["tc_status"] = null,
        ["tc_io_vars"] = null,
        ["tc_lib_signatures"] = null,
        ["tc_version"] = null,
        ["tc_advisor"] = new[] { "list", "stats", "watch_list", "watch_check" },
    };

    /// <summary>The tools the role lists, sorted.</summary>
    public static IReadOnlyList<string> Tools => Allowed.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>The actions an allowed tool may run (null = no action parameter).</summary>
    public static IReadOnlyList<string> ActionsOf(string tool) => Allowed.TryGetValue(tool ?? "", out var a) ? a : null;

    /// <summary>true when this process runs with the diagnosis role.</summary>
    public static bool Active => Is(Environment.GetEnvironmentVariable(EnvName));

    public static bool Is(string role) => string.Equals((role ?? "").Trim(), Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Does the role list this tool?</summary>
    public static bool Lists(string tool) => tool != null && Allowed.ContainsKey(tool);

    /// <summary>null when the call may run; otherwise the text the client gets. classOfCall: Policy.ClassOf(name, args).</summary>
    public static string Refusal(string tool, JsonObject args, ToolClass classOfCall)
    {
        if (!Lists(tool))
            return $"NOT executed: {tool} is not available here. This session only reads for diagnosis (web Advisor) - it cannot change code, " +
                   "values or the PLC state. Write what should be done as an order for an engineer.";
        var actions = ActionsOf(tool);
        if (actions != null)
        {
            var action = (args?["action"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "").Trim().ToLowerInvariant();
            if (!actions.Contains(action))
                return $"NOT executed: {tool} action={(action.Length == 0 ? "(none)" : action)} is not available here. Allowed: {string.Join(", ", actions)}.";
        }
        if (classOfCall != ToolClass.Read)
            return $"NOT executed: this call of {tool} would change something. This session only reads for diagnosis (web Advisor).";
        return null;
    }

    /// <summary>The MCP instructions of a server in the diagnosis role.</summary>
    public const string Instructions =
        "TcAgent in the diagnosis role (web Advisor): it only reads. You help a person at a running machine. Read values with ads_read " +
        "and ads_symbols, the code with tc_plc_search and tc_plc_read, conditions with tc_condition, the plant state with tc_plc_state " +
        "and tc_advisor action=watch_check. No tool changes code, values or the PLC state; the server refuses every other tool.";
}
