// Write classes of the tools (Read, ProjectWrite, RuntimeWrite) - the part of the policy without environment, registry
// or IDE, so the tests can check it: every tool has an explicit class (ADR 0023), read-only actions of changing tools.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public enum ToolClass { Read, ProjectWrite, RuntimeWrite }

public sealed partial class Policy
{
    static readonly Dictionary<string, ToolClass> Classes = new()
    {
        ["tc_xml_set"] = ToolClass.ProjectWrite, ["tc_delete"] = ToolClass.ProjectWrite,
        ["tc_link"] = ToolClass.ProjectWrite, ["tc_unlink"] = ToolClass.ProjectWrite,
        ["tc_plc_write"] = ToolClass.ProjectWrite, ["tc_plc_create"] = ToolClass.ProjectWrite,
        ["tc_plc_library_add"] = ToolClass.ProjectWrite, ["tc_save"] = ToolClass.ProjectWrite,
        ["tc_coding_rules_add"] = ToolClass.ProjectWrite, ["tc_risk_rules"] = ToolClass.ProjectWrite, ["tc_docs_add"] = ToolClass.ProjectWrite, ["tc_io_add"] = ToolClass.ProjectWrite, ["tc_task"] = ToolClass.ProjectWrite, ["tc_boot_project"] = ToolClass.ProjectWrite, ["tc_dialogs"] = ToolClass.Read,
        ["tc_runtime_startup"] = ToolClass.RuntimeWrite, ["tc_runtime_mode"] = ToolClass.RuntimeWrite, ["tc_io_scan_add"] = ToolClass.ProjectWrite, ["tc_motion_add"] = ToolClass.ProjectWrite, ["tc_motion"] = ToolClass.ProjectWrite,
        ["tc_new_solution"] = ToolClass.ProjectWrite, ["tc_plc_project_add"] = ToolClass.ProjectWrite, ["tc_import"] = ToolClass.ProjectWrite,
        ["tc_library"] = ToolClass.ProjectWrite, ["tc_library_save"] = ToolClass.ProjectWrite, ["tc_mapping_import"] = ToolClass.ProjectWrite,
        ["tc_sbom"] = ToolClass.ProjectWrite, ["tc_library_lock"] = ToolClass.ProjectWrite, ["tc_plaintext"] = ToolClass.ProjectWrite,
        ["tc_twincat_version"] = ToolClass.ProjectWrite, ["tc_platform"] = ToolClass.ProjectWrite, ["tc_variant"] = ToolClass.ProjectWrite,
        ["tc_tccom"] = ToolClass.ProjectWrite, ["tc_scope_new"] = ToolClass.ProjectWrite, ["tc_scope"] = ToolClass.ProjectWrite,
        ["tc_hmi_page"] = ToolClass.ProjectWrite, ["tc_hmi_control"] = ToolClass.ProjectWrite, ["tc_hmi_symbol"] = ToolClass.ProjectWrite, ["tc_packages_change"] = ToolClass.RuntimeWrite,
        ["tc_realtime"] = ToolClass.ProjectWrite, ["tc_sfc"] = ToolClass.ProjectWrite, ["tc_doc"] = ToolClass.ProjectWrite, ["tc_userdoc"] = ToolClass.ProjectWrite, ["tc_refactor"] = ToolClass.ProjectWrite, ["tc_lessons"] = ToolClass.ProjectWrite, ["tc_coe"] = ToolClass.ProjectWrite, ["tc_route_add"] = ToolClass.RuntimeWrite,
        ["tc_activate"] = ToolClass.RuntimeWrite, ["tc_plc_online"] = ToolClass.RuntimeWrite,
        ["ads_write"] = ToolClass.RuntimeWrite, ["tc_test_run"] = ToolClass.RuntimeWrite, ["tc_backup"] = ToolClass.RuntimeWrite,
        ["tc_knowledge"] = ToolClass.ProjectWrite, ["tc_improve"] = ToolClass.ProjectWrite, ["tc_sources"] = ToolClass.ProjectWrite, ["tc_test_skeleton"] = ToolClass.ProjectWrite,
        // skill files of the project, the user or a team; mirror copies into the agent CLIs' skill folders (list/show read)
        ["tc_skills"] = ToolClass.ProjectWrite,
        // the review of the agents' changes (ChangeTool.cs): list/diff/checkpoints read, keep/revert/undo change the project or the log
        ["tc_changes"] = ToolClass.ProjectWrite,

        // read-only tools - explicit as well, so a new tool cannot slip through as "read" by forgetting it here (ADR 0023,
        // GAP-001: a test fails for a tool without a class). Local files only (export, archive, feedback, workflow state,
        // build output) count as read until the local-file class exists.
        ["tc_instances"] = ToolClass.Read, ["tc_attach"] = ToolClass.Read, ["tc_open"] = ToolClass.Read, ["tc_status"] = ToolClass.Read,
        ["tc_version"] = ToolClass.Read, ["tc_tree"] = ToolClass.Read, ["tc_xml_get"] = ToolClass.Read, ["tc_plc_read"] = ToolClass.Read,
        ["tc_plc_search"] = ToolClass.Read, ["tc_plc_references"] = ToolClass.Read, ["tc_check"] = ToolClass.Read, ["tc_build"] = ToolClass.Read,
        ["tc_errors"] = ToolClass.Read, ["tc_coding_rules"] = ToolClass.Read, ["tc_feedback"] = ToolClass.Read, ["tc_policy"] = ToolClass.Read,
        ["tc_ask_user"] = ToolClass.Read, ["tc_ide"] = ToolClass.Read, ["tc_editor_context"] = ToolClass.Read, ["tc_editor_open"] = ToolClass.Read,
        ["tc_goto_definition"] = ToolClass.Read, ["tc_find_references"] = ToolClass.Read, ["tc_lib_signatures"] = ToolClass.Read,
        ["tc_export"] = ToolClass.Read, ["tc_condition"] = ToolClass.Read, ["tc_test_results"] = ToolClass.Read, ["tc_static_analysis"] = ToolClass.Read,
        ["tc_plc_state"] = ToolClass.Read, ["tc_callstack"] = ToolClass.Read, ["tc_watch"] = ToolClass.Read, ["ads_read"] = ToolClass.Read, ["ads_symbols"] = ToolClass.Read, ["tc_io_scan"] = ToolClass.Read,
        ["tc_io_vars"] = ToolClass.Read, ["tc_mapping_export"] = ToolClass.Read, ["tc_hmi"] = ToolClass.Read, ["tc_safety"] = ToolClass.Read,
        ["tc_docs"] = ToolClass.Read, ["tc_workflow"] = ToolClass.Read, ["tc_advisor"] = ToolClass.Read, ["tc_chat_history"] = ToolClass.Read,
        ["tc_packages"] = ToolClass.Read, ["tc_licenses"] = ToolClass.Read, ["tc_archive"] = ToolClass.Read, ["tc_route_search"] = ToolClass.Read,
    };

    /// <summary>true when the tool has an entry in the class table (every built-in tool must have one).</summary>
    public static bool HasExplicitClass(string tool) => Classes.ContainsKey(tool);

    public static ToolClass ClassOf(string tool) =>
        Classes.TryGetValue(tool, out var c) ? c : Plugins.IsPluginTool(tool) ? Plugins.ClassOf(tool) : ToolClass.Read;   // a plugin tool: its declared class (Plugins.cs)

    // read-only actions of otherwise changing tools (tc_task list, tc_realtime show, tc_coe list, tc_scope list ...)
    static readonly HashSet<string> ReadActions = new(StringComparer.OrdinalIgnoreCase) { "list", "show", "info", "read", "runtimes", "controls", "xml", "outline", "memory", "pending", "risks", "analyze", "data", "templates", "template", "result", "search", "platforms", "effective", "why", "runs", "history", "status", "diff", "checkpoints" };

    // as the tools read a boolean (ToolRegistry.Bool)
    static bool IsTrue(JsonNode n) => n is JsonValue v && bool.TryParse(v.ToString(), out var b) && b;

    /// <summary>Class of a concrete call: read-only actions count as Read (no confirmation, allowed in ask/propose mode).</summary>
    public static ToolClass ClassOf(string tool, JsonObject args)
    {
        var cls = ClassOf(tool);
        if (cls == ToolClass.ProjectWrite && args?["action"] is JsonValue v && ReadActions.Contains(v.ToString())) return ToolClass.Read;
        // tc_backup: only restore writes to the PLC (backup writes a file on this PC, list and diff only read)
        if (tool == "tc_backup" && !(args?["action"] is JsonValue ba && ba.ToString().Trim().Equals("restore", StringComparison.OrdinalIgnoreCase)
                                     && !(args?["dryRun"] is JsonValue bd && bd.ToString().Equals("true", StringComparison.OrdinalIgnoreCase))))
            return ToolClass.Read;
        // tc_test_run action=list only reads the code
        if (tool == "tc_test_run" && args?["action"] is JsonValue ta && ta.ToString().Trim().Equals("list", StringComparison.OrdinalIgnoreCase)) return ToolClass.Read;
        if (cls == ToolClass.ProjectWrite && args?["action"] == null && tool is "tc_userdoc" or "tc_refactor" or "tc_motion" or "tc_lessons" or "tc_changes") return ToolClass.Read;   // default action: data / analyze / list / search
        // tc_risk_rules: only add/builtin/check write a file; show and test only read
        if (cls == ToolClass.ProjectWrite && tool == "tc_risk_rules" && !(args?["action"] is JsonValue ra && ra.ToString().ToLowerInvariant() is "add" or "builtin" or "check"))
            return ToolClass.Read;
        // tc_boot_project: autostart and boot project are on the target, not in the project; without both, or with dryRun, it only shows
        if (tool == "tc_boot_project")
            return args?["autostart"] == null && !IsTrue(args?["generate"]) || IsTrue(args?["dryRun"]) ? ToolClass.Read : ToolClass.RuntimeWrite;
        // tc_library_lock: only action=write writes the lock file; check (the default) only reads
        if (cls == ToolClass.ProjectWrite && tool == "tc_library_lock" && !(args?["action"] is JsonValue la && la.ToString().Trim().ToLowerInvariant() == "write"))
            return ToolClass.Read;
        // tc_sfc comments/flags without values only list the step comments / SFC flags
        if (cls == ToolClass.ProjectWrite && tool == "tc_sfc" && args?["action"] is JsonValue sa && sa.ToString().ToLowerInvariant() is "comments" or "flags"
            && args["comments"] == null && args["flags"] == null) return ToolClass.Read;
        // tc_plaintext: export/check only write the text folder (like tc_export); an import with dryRun only plans
        if (cls == ToolClass.ProjectWrite && tool == "tc_plaintext" &&
            !(args?["action"] is JsonValue pa && pa.ToString().Trim().ToLowerInvariant() == "import" &&
              !(args["dryRun"] is JsonValue pd && pd.ToString().Equals("true", StringComparison.OrdinalIgnoreCase))))
            return ToolClass.Read;
        // tc_skills add/mirror with dryRun only show what would be written (list/show are read actions above)
        if (cls == ToolClass.ProjectWrite && tool == "tc_skills" && args?["dryRun"] is JsonValue kd && kd.ToString().Equals("true", StringComparison.OrdinalIgnoreCase))
            return ToolClass.Read;
        // tc_scope remove_config/remove_project with dryRun only describe what would be removed
        if (tool == "tc_scope" && args?["action"] is JsonValue sca && sca.ToString().Trim().ToLowerInvariant() is "remove_config" or "remove_project"
            && args["dryRun"] is JsonValue scd && scd.ToString().Equals("true", StringComparison.OrdinalIgnoreCase))
            return ToolClass.Read;
        // tc_hmi only reads, except action=new (adds an HMI project to the solution) without dryRun
        if (tool == "tc_hmi" && args?["action"] is JsonValue ha && ha.ToString().Trim().Equals("new", StringComparison.OrdinalIgnoreCase)
            && !(args["dryRun"] is JsonValue hd && hd.ToString().Equals("true", StringComparison.OrdinalIgnoreCase)))
            return ToolClass.ProjectWrite;
        // a static analysis run only reads - loading a settings file (.csa) changes the PLC project's settings
        if (tool == "tc_static_analysis" && args?["settingsFile"] is JsonValue sf && sf.ToString().Trim().Length > 0) return ToolClass.ProjectWrite;
        return cls;
    }
}
