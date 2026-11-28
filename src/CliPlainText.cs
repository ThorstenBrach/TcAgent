// TcAgent.exe st export|check|import - PLC code as plain-text ST files and back (PlainText.cs). Works on the project files,
// no IDE is started:
//
//   TcAgent.exe st export --solution <sln> [--plc <names>] [--out <folder>] [--clean]   project -> .st files (only changed files written)
//   TcAgent.exe st check  --solution <sln> [--plc <names>] [--out <folder>]             exit 1 if the .st files differ from the project
//   TcAgent.exe st import --solution <sln> [--plc <names>] [--from <folder>] [--dry-run] [--force]   .st files -> existing project
//   TcAgent.exe st import --attach <pid> [--solution <sln>] ...                        through that running IDE (like tc_plaintext; not saved)
//
// --json (export, check, import --dry-run): one JSON line instead of the text - the state of every object / the planned changes,
// for the "Export ST" / "Import ST" dialogs of the extension.
// --only <folder or object>[,...] limits all three to a part of the PLC project (PlainText.Scope), e.g. --only POUs\Motors,GVL_Main
// (the "Export ST ..." / "Import ST ..." context menu of the TcAgent extension uses it).
//
// Default folder: <solution folder>\st. export/check also write/compare <folder>\<PLC project>\references.json (library
// references of the .plcproj); import ignores it. Format: docs/PLAINTEXT.md.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static partial class Cli
{
    static void ValidateSt(Options o)
    {
        if (o.Sub is not ("export" or "check" or "import"))
            throw new Exception("st needs export, check or import, e.g. TcAgent.exe st export --solution <sln>");
        if (o.Attach != null && o.Sub != "import") throw new Exception("st export/check work on the project files - use --solution, not --attach (--attach is for st import through a running IDE)");
        if (o.Attach != null && o.Force) throw new Exception("--force is not needed with --attach: the import writes through that IDE");
        if (o.Solution == null && o.Attach == null) throw new Exception("--solution <path to .sln> is required");
        if (o.Solution != null && !File.Exists(o.Solution)) throw new Exception(SolutionNotFound(o.Solution));
        if (o.Only != null && string.IsNullOrWhiteSpace(o.Only)) throw new Exception("--only needs folders or objects of the PLC project, e.g. --only POUs\\Motors,FB_Valve");
        if (o.Sub != "import" && (o.From != null || o.DryRun || o.Force)) throw new Exception("--from, --dry-run and --force are options of st import");
        if (o.Sub == "import" && o.Out != null) throw new Exception("st import reads the folder given with --from (--out is for export/check)");
        if (o.Clean && o.Sub != "export") throw new Exception("--clean is an option of st export");
        if (o.CheckLock) throw new Exception("--check is an option of lock - use TcAgent.exe st check");
        if (o.Json && o.Sub == "import" && (!o.DryRun || o.Attach != null)) throw new Exception("--json is for st export, st check and st import --dry-run (without --attach)");
    }

    static List<string> OnlyList(Options o) =>
        (o.Only ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    static int PlainTextCli(Options o)
    {
        if (o.Attach != null) return PlainTextImportThroughIde(o);
        var sln = Path.GetFullPath(o.Solution);
        var slnDir = Path.GetDirectoryName(sln) ?? ".";
        var folder = Path.GetFullPath(o.Sub == "import" ? o.From ?? Path.Combine(slnDir, "st") : o.Out ?? Path.Combine(slnDir, "st"));
        var tag = "ST " + o.Sub.ToUpperInvariant();
        PlainText.Report rep;
        try
        {
            rep = o.Sub == "import" ? PlainText.Import(slnDir, o.Plc, folder, o.FromPlc, OnlyList(o))
                                    : PlainText.Export(slnDir, o.Plc, folder, check: o.Sub == "check", clean: o.Clean, only: OnlyList(o));
        }
        catch (Exception ex) { return InfraError(o, "st", Msg(ex)); }

        if (o.Json) return PlainTextJson(o, rep);
        foreach (var l in rep.Lines) Console.WriteLine("  " + l);
        foreach (var w in rep.Warnings) Console.WriteLine("WARNING: " + w);
        foreach (var d in rep.Differences) Console.WriteLine("  " + d);
        foreach (var e in rep.Errors) Console.Error.WriteLine("ERROR: " + e);
        if (rep.Errors.Count > 0)
        {
            Say($"{tag} FAILED: {rep.Errors.Count} error(s)" + (o.Sub == "import" ? " - nothing was written" : ""));
            if (rep.Plcs.Count == 0 && rep.Errors.All(e => e.StartsWith("no (matching) PLC project", StringComparison.Ordinal))) return Usage;
            return o.Sub == "import" ? Failed : Infra;
        }

        if (o.Sub == "export")
        {
            Say($"{tag} OK: {rep.Objects} object(s), {rep.Written} file(s) written, {rep.Unchanged} unchanged" +
                (rep.Removed > 0 ? $", {rep.Removed} removed" : "") +
                (rep.NonSt > 0 ? $", {rep.NonSt} graphical implementation(s) only as marker" : "") + $" - {folder}");
            return Ok;
        }
        if (o.Sub == "check")
        {
            if (rep.Differences.Count == 0) { Say($"{tag} OK: the text folder matches the project ({rep.Objects} object(s)) - {folder}"); return Ok; }
            var msg = $"{rep.Differences.Count} difference(s) between {folder} and the project - run TcAgent.exe st export and commit the .st files and references.json";
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") Console.WriteLine($"::error title=TcAgent st check::{msg}");
            else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TF_BUILD"))) Console.WriteLine($"##vso[task.logissue type=error]TcAgent st check: {msg}");
            Say($"{tag} FAILED: {msg}");
            return Failed;
        }

        // import
        if (rep.Files.Count == 0) { Say($"{tag} OK: nothing to change ({rep.Objects} object(s) compared) - {folder}"); return Ok; }
        if (o.DryRun)
        {
            foreach (var (path, _) in rep.Files) Console.WriteLine("  would write " + path);
            Say($"{tag} (dry run): {rep.Files.Count} file(s) would be written, nothing was written");
            return Ok;
        }
        // TwinCAT keeps the project in memory: files changed behind an open IDE are overwritten on the next save
        var (open, info) = SolutionOpenInIde(sln);
        if (open == true)
            return Refused(o, "st", $"the solution is open in the IDE ({info}) - close it first, or let the agent import with tc_plaintext action=import (it writes through the IDE)");
        if (open == null)
        {
            if (!o.Force) return Refused(o, "st", $"could not check whether the solution is open in an IDE ({info}) - close the IDE and pass --force");
            Say($"WARNING: could not check whether the solution is open in an IDE ({info}) - writing anyway (--force)");
        }
        try { PlainText.WriteFiles(rep); }
        catch (Exception ex) { return InfraError(o, "st", "Writing failed: " + Msg(ex)); }
        Say($"{tag} OK: {rep.Files.Count} file(s) written ({rep.Changes.Count} object(s) changed or new) - reload the solution in the IDE");
        return Ok;
    }

    /// <summary>--json: one line {"ok", "folder", "items":[{path, kind, status}], "changes":[{path, text}], "warnings", "errors"}.
    /// Exit code as without --json (check: 1 when something differs).</summary>
    static int PlainTextJson(Options o, PlainText.Report rep)
    {
        var j = new System.Text.Json.Nodes.JsonObject
        {
            ["ok"] = rep.Errors.Count == 0,
            ["items"] = new System.Text.Json.Nodes.JsonArray(rep.Items.Select(i => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                { ["path"] = i.Path, ["kind"] = i.Kind, ["status"] = i.Status }).ToArray()),
            ["changes"] = new System.Text.Json.Nodes.JsonArray(rep.ChangeLines.Select(c => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                { ["path"] = c.Path, ["text"] = c.Text }).ToArray()),
            ["warnings"] = new System.Text.Json.Nodes.JsonArray(rep.Warnings.Select(w => (System.Text.Json.Nodes.JsonNode)w).ToArray()),
            ["errors"] = new System.Text.Json.Nodes.JsonArray(rep.Errors.Select(e => (System.Text.Json.Nodes.JsonNode)e).ToArray()),
        };
        Console.WriteLine(j.ToJsonString());
        if (rep.Errors.Count > 0) return o.Sub == "import" ? Failed : Infra;
        return o.Sub == "check" && rep.Differences.Count > 0 ? Failed : Ok;
    }

    /// <summary>st import --attach &lt;pid&gt;: the same import as tc_plaintext action=import, written through that running IDE
    /// (changed blocks like tc_plc_write, new sub-objects like tc_plc_create, new objects as imported files). Nothing is saved:
    /// the user sees the changed objects in the IDE and saves. Used by the "Import ST ..." context menu of the extension.
    /// The agent gates of the MCP server (coding rules, workflows) do not apply: the user started it.</summary>
    static int PlainTextImportThroughIde(Options o)
    {
        using var sta = new StaWorker();
        var tc = new TwinCatSession(sta);
        try
        {
            int.TryParse(o.Attach, out var pid);
            Say(sta.Run(() => tc.Attach(pid > 0 ? null : (o.Attach.Length > 0 ? o.Attach : null), pid), 60_000));
        }
        catch (Exception ex) { return InfraError(o, "connect", "Could not attach to the IDE: " + Msg(ex)); }
        var args = new System.Text.Json.Nodes.JsonObject { ["action"] = "import" };
        if (o.Solution != null) args["solution"] = Path.GetFullPath(o.Solution);
        if (o.Plc.Count > 0) args["plc"] = string.Join(",", o.Plc);
        if (o.From != null) args["folder"] = Path.GetFullPath(o.From);
        if (o.FromPlc != null) args["fromPlc"] = o.FromPlc;
        if (o.Only != null) args["only"] = o.Only;
        if (o.DryRun) args["dryRun"] = true;
        try
        {
            Console.WriteLine(new ToolRegistry(tc).PlainTextForUser(args).TrimEnd());
            Say(o.DryRun ? "ST IMPORT (dry run): nothing was written" : "ST IMPORT OK: written through the IDE - not saved yet");
            return Ok;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(Msg(ex));
            Say("ST IMPORT FAILED");
            return Failed;
        }
    }

    /// <summary>true = open in a running Visual Studio/XAE Shell (Running Object Table), false = not open,
    /// null = could not be checked (info says why).</summary>
    static (bool? Open, string Info) SolutionOpenInIde(string sln)
    {
        try
        {
            using var sta = new StaWorker();
            var tc = new TwinCatSession(sta);
            var list = sta.Run(() => tc.ListInstances().Select(i => (i.Pid, i.Solution)).ToList(), 60_000);
            var hits = list.Where(i =>
            {
                if (string.IsNullOrEmpty(i.Solution)) return false;
                try { return string.Equals(Path.GetFullPath(i.Solution), sln, StringComparison.OrdinalIgnoreCase); } catch { return false; }
            }).ToList();
            if (hits.Count > 0) return (true, "pid " + string.Join(", ", hits.Select(h => h.Pid)));
            return (false, $"{list.Count} IDE instance(s) running");
        }
        catch (Exception ex) { return (null, Msg(ex)); }
    }
}
