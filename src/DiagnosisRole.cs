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
    /// <summary>The one target the session may read: "local" or an AmsNetId. Not set: no limit.</summary>
    public const string TargetEnvName = "TCAGENT_ROLE_TARGET";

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
        ["tc_lessons"] = new[] { "search" },            // what the engineers found out before, also from an answer an operator rated as bad (#677)
    };

    /// <summary>The reference documents only when the person allowed them (setting TCAGENT_WEB_DOCS); the chat passes it on with this variable.</summary>
    public const string DocsEnvName = "TCAGENT_ROLE_DOCS";
    static readonly string[] DocsActions = { "search", "read" };
    static bool Docs => Environment.GetEnvironmentVariable(DocsEnvName) == "1";

    /// <summary>The tools the role lists, sorted.</summary>
    public static IReadOnlyList<string> Tools => Allowed.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>The actions an allowed tool may run (null = no action parameter).</summary>
    public static IReadOnlyList<string> ActionsOf(string tool) => tool == "tc_docs" ? DocsActions : Allowed.TryGetValue(tool ?? "", out var a) ? a : null;

    /// <summary>true when this process runs with the diagnosis role.</summary>
    public static bool Active => Is(Environment.GetEnvironmentVariable(EnvName));

    public static bool Is(string role) => string.Equals((role ?? "").Trim(), Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Does the role list this tool?</summary>
    public static bool Lists(string tool) => tool != null && (Allowed.ContainsKey(tool) || tool == "tc_docs" && Docs);

    public static string Target => Environment.GetEnvironmentVariable(TargetEnvName);

    /// <summary>null when the call may run; otherwise the text the client gets. classOfCall: Policy.ClassOf(name, args);
    /// target: the only one that may be read (null = no limit).</summary>
    public static string Refusal(string tool, JsonObject args, ToolClass classOfCall, string target = null)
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
        // another controller with a route on this PC is not the machine the person stands at
        var net = args?["netId"]?.ToString().Trim();
        if (!string.IsNullOrEmpty(net) && !string.IsNullOrWhiteSpace(target) && !net.Equals(target.Trim(), StringComparison.OrdinalIgnoreCase) && !(IsLocal(net) && IsLocal(target)))
            return $"NOT executed: this session reads the target {target} only. " + (IsLocal(target) ? "Leave netId out." : $"Use netId={target}.");
        return null;
    }

    static bool IsLocal(string net) => net.Trim().ToLowerInvariant() is "local" or "127.0.0.1.1.1";

    /// <summary>The MCP instructions of a server in the diagnosis role.</summary>
    public const string Instructions =
        "TcAgent in the diagnosis role (web Advisor): it only reads. You help a person at a running machine. Read values with ads_read " +
        "and ads_symbols, the code with tc_plc_search and tc_plc_read, conditions with tc_condition, the plant state with tc_plc_state " +
        "and tc_advisor action=watch_check. No tool changes code, values or the PLC state; the server refuses every other tool.";
}
