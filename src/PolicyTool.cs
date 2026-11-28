// tc_policy: shows the guardrails; action=audit_check compares the daily log with the audit log (AuditCheck.cs).
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public sealed partial class ToolRegistry
{
    void RegisterPolicy()
    {
        Add("tc_policy", "Shows the guardrails: approved target systems for runtime operations, read-only mode, path of the audit log. " +
                         "action=audit_check [date] (read-only) compares the day's TcAgent log (every tool call of every TcAgent process) with " +
                         "the audit log and lists changing calls that are missing in the audit, with the likely reason.",
            Schema(P("action", "string", "show (default) or audit_check"),
                   P("date", "string", "audit_check: day to check, e.g. 2026-10-12, 12.10. or yesterday (default today)"),
                   P("max", "integer", "audit_check: max. listed calls (default 100)")),
            a => (Str(a, "action") ?? "show").Trim().ToLowerInvariant() switch
            {
                "show" or "" => policy.Describe(),
                "audit_check" or "audit" => AuditCheck.Run(policy.AuditPath, Str(a, "date"), Math.Max(1, Int(a, "max", 100))),
                _ => throw new Exception("action: show (default) or audit_check")
            });
    }
}
