// Guard rails: target system whitelist for runtime operations, optional read-only mode and audit log.
// Configured via environment variables (in the MCP configuration under "env"):
//   TCAGENT_ALLOW_TARGETS  Comma-separated list of AmsNetIds allowed for activate/online/ADS write.
//                          "local" (default) = this PC only (127.0.0.1.1.1 or its own NetId).
//   TCAGENT_MODE           agent (default) = everything within the whitelist
//                          propose = change nothing; tc_plc_write/tc_plc_create only return a diff (dryRun)
//                          ask     = read only (no project and no runtime changes)
//                          (German aliases also accepted: vorschlag = propose, fragen = ask; read = ask)
//   TCAGENT_READONLY       1/true = same as TCAGENT_MODE=ask (older spelling).
//   TCAGENT_AUDIT          Path of the audit log (default %LOCALAPPDATA%\TcAgent\audit.jsonl)
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace TcAgent;

public enum AgentMode { Agent, Propose, Ask }

public sealed partial class Policy
{
    readonly HashSet<string> allowedTargets;
    public AgentMode Mode { get; }
    readonly string auditPath;
    readonly string localNetId;

    public Policy()
    {
        localNetId = ReadLocalNetId();
        var cfg = Environment.GetEnvironmentVariable("TCAGENT_ALLOW_TARGETS");
        allowedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in (string.IsNullOrWhiteSpace(cfg) ? "local" : cfg).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (t.Equals("local", StringComparison.OrdinalIgnoreCase))
            {
                allowedTargets.Add("127.0.0.1.1.1");
                if (localNetId != null) allowedTargets.Add(localNetId);
            }
            else allowedTargets.Add(t);
        }
        var ro = Environment.GetEnvironmentVariable("TCAGENT_READONLY");
        var m = (Environment.GetEnvironmentVariable("TCAGENT_MODE") ?? "agent").Trim().ToLowerInvariant();
        Mode = m switch { "propose" or "vorschlag" => AgentMode.Propose, "ask" or "read" or "fragen" => AgentMode.Ask, _ => AgentMode.Agent };
        if (ro == "1" || string.Equals(ro, "true", StringComparison.OrdinalIgnoreCase)) Mode = AgentMode.Ask;
        auditPath = AuditLog.DefaultPath();
        try { Directory.CreateDirectory(Path.GetDirectoryName(auditPath)!); }
        catch (Exception ex) { Log.Error($"Audit: folder of {auditPath} cannot be created - {ex.Message}"); }
        Log.Info($"Policy: targets=[{string.Join(", ", allowedTargets)}] mode={Mode} audit={auditPath}");
        // audit_check (AuditCheck.cs) reads this line: the files of this process may be a private copy of the package
        if (PackageIdentity.FamilyName is { } pkg) Log.Info($"Package: {pkg} - %LOCALAPPDATA% is redirected for this process");
    }

    /// <summary>Command line only (TcAgent.exe hil --allow): targets a person allowed explicitly in the pipeline definition,
    /// in addition to TCAGENT_ALLOW_TARGETS. Never used by the MCP server, so an agent cannot widen the whitelist.</summary>
    public Policy(IEnumerable<string> extraTargets) : this()
    {
        var added = new List<string>();
        foreach (var t in extraTargets ?? Enumerable.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            if (t.Trim().Equals("local", StringComparison.OrdinalIgnoreCase))
            {
                allowedTargets.Add("127.0.0.1.1.1");
                if (localNetId != null) allowedTargets.Add(localNetId);
            }
            else allowedTargets.Add(t.Trim());
            added.Add(t.Trim());
        }
        if (added.Count > 0) Log.Info($"Policy: additionally allowed by the command line (--allow): {string.Join(", ", added)}");
    }

    /// <summary>true for the runtime of this PC: empty, "local", 127.0.0.1.1.1 or the own AmsNetId.</summary>
    public bool IsLocal(string netId) =>
        string.IsNullOrWhiteSpace(netId) || netId.Trim().Equals("local", StringComparison.OrdinalIgnoreCase) || netId.Trim() == "127.0.0.1.1.1" ||
        (localNetId != null && netId.Trim().Equals(localNetId, StringComparison.OrdinalIgnoreCase));

    /// <summary>File the audit entries of this process go to (TCAGENT_AUDIT or %LOCALAPPDATA%\TcAgent\audit.jsonl).</summary>
    public string AuditPath => auditPath;

    /// <summary>Targets the agent may write to now: TCAGENT_ALLOW_TARGETS (and --allow) plus the releases of targets.json.</summary>
    public List<string> AllowedForWriting()
    {
        var now = DateTime.Now;
        return allowedTargets.Concat(Targets.Load().Where(t => t.WritableAt(now)).Select(t => t.NetId)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public string Describe()
    {
        var now = DateTime.Now;
        var released = Targets.Load();
        return $"Mode: {Mode} ({ModeText})\nReading: every target system\n" +
               $"Writing allowed by the configuration (TCAGENT_ALLOW_TARGETS): {string.Join(", ", allowedTargets)}\n" +
               (released.Count == 0 ? "Released in the settings window: none\n"
                   : "Released in the settings window:\n" + string.Join("\n", released.Select(t => "  " + Targets.Describe(t, now))) + "\n") +
               AuditLog.StatusLine(auditPath);
    }

    string ModeText => Mode switch
    {
        AgentMode.Ask => "read only",
        AgentMode.Propose => "proposals only: tc_plc_write/tc_plc_create return a diff, nothing is changed",
        _ => "changes allowed, runtime operations only against allowed targets"
    };

    /// <summary>In propose mode, code changes are only returned as a diff.</summary>
    public bool ForceDryRun => Mode == AgentMode.Propose;

    /// <summary>Throws an exception if the call is not allowed. targetNetId = target for runtime operations.</summary>
    public void Check(string tool, Func<string> targetNetId, JsonObject args = null)
    {
        var cls = ClassOf(tool, args);
        if (cls != ToolClass.Read && Mode == AgentMode.Ask)
            throw new UnauthorizedAccessException($"{tool} blocked: TcAgent is running in mode 'ask' (read only).");
        // TwinSAFE configuration is never changed by TcAgent (tc_safety is read only): no write tool may address the TISC subtree
        if (cls != ToolClass.Read && args != null &&
            args.Any(kv => kv.Value is JsonValue jv && System.Text.RegularExpressions.Regex.IsMatch(jv.ToString(), @"(?:^|\n|=>)\s*TISC(?:\^|\s*$)",
                                                                                                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline)))
            throw new UnauthorizedAccessException($"{tool} blocked: the TwinSAFE configuration (TISC) is read only in TcAgent - change, verify and download it in the TwinSAFE editor.");
        if (cls != ToolClass.Read && Mode == AgentMode.Propose && tool is not ("tc_plc_write" or "tc_plc_create" or "tc_plaintext"))   // these only return a proposal (DryRun)
            throw new UnauthorizedAccessException($"{tool} blocked: TcAgent is running in mode 'propose' - changes only as a proposal via tc_plc_write/tc_plc_create (diff).");
        if (cls == ToolClass.RuntimeWrite)
        {
            var target = targetNetId();
            if (string.IsNullOrEmpty(target) || target.Equals("local", StringComparison.OrdinalIgnoreCase)) target = "127.0.0.1.1.1";
            // released in the settings window (targets.json): read on every call, so a release that ran out stops at once
            if (!allowedTargets.Contains(target) && !Targets.WriteAllowed(target))
            {
                var released = Targets.Load().FirstOrDefault(t => t.NetId.Equals(target, StringComparison.OrdinalIgnoreCase));
                var why = released == null ? "is not allowed"
                        : released.Expired(DateTime.Now) ? $"was released until {released.Until:dd.MM. HH:mm} - that time is over"
                        : "is released for reading only";
                throw new UnauthorizedAccessException(
                    $"{tool} blocked: target system {target} {why}. Allowed for writing: {string.Join(", ", AllowedForWriting())}. " +
                    "Only the person can release a target: TcAgent settings > Target systems (or TCAGENT_ALLOW_TARGETS in the MCP configuration). Do not try to change this yourself - ask the person.");
            }
        }
    }

    /// <summary>One line per changing call (and per failed call). note = e.g. "completed after an IDE dialog", "job ... finished".</summary>
    public void Audit(string tool, JsonObject args, bool ok, string resultOrError, long ms, string note = null)
    {
        try
        {
            var a = (args ?? new JsonObject()).DeepClone().AsObject();
            foreach (var k in a.Select(p => p.Key).ToList())   // shorten long texts (code, XML), never log secrets
                if (k.Contains("password", StringComparison.OrdinalIgnoreCase) || k.Contains("secret", StringComparison.OrdinalIgnoreCase)) a[k] = "***";
                else if (a[k] is JsonValue v && v.ToString().Length > 300) a[k] = v.ToString()[..300] + "...";
            var line = new JsonObject
            {
                ["time"] = DateTime.Now.ToString("o"), ["tool"] = tool, ["class"] = ClassOf(tool, args).ToString(),
                ["ok"] = ok, ["ms"] = ms, ["args"] = a,
                ["result"] = resultOrError == null ? "" : resultOrError.Length > 300 ? resultOrError[..300] + "..." : resultOrError,
                ["pid"] = Environment.ProcessId, ["client"] = Program.ClientName
            };
            if (note != null) line["note"] = note;
            // shared append with retries: several TcAgent processes (chat, Claude, CLI) write the same audit file;
            // a failure is logged as error and shown by tc_status (AuditLog.cs) - never silent
            AuditLog.Append(auditPath, line.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
        catch (Exception ex) { AuditLog.Failed(auditPath, $"{tool}: entry not built - {ex.Message}"); }
    }

    // Own AmsNetId from the TwinCAT registry (6 bytes)
    static string ReadLocalNetId()
    {
        foreach (var key in new[] { @"SOFTWARE\WOW6432Node\Beckhoff\TwinCAT3\System", @"SOFTWARE\Beckhoff\TwinCAT3\System" })
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(key);
                if (k?.GetValue("AmsNetId") is byte[] b && b.Length == 6) return string.Join(".", b);
            }
            catch { }
        }
        return null;
    }
}
