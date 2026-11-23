// TcAgent command line: TcUnit tests of a solution (part of Cli, see Cli.cs; the logic is in TcUnitDiscovery.cs / TcUnitRun.cs).
//
//   TcAgent.exe tcunit list --solution <sln> [--plc <name>]          tests from the code as JSON, no IDE
//   TcAgent.exe tcunit run  --solution <sln>|--attach [pid] [--tests <a,b>] [--target ...] [--junit <file>]
//                                                                    one JSON event per line (TcUnit Tests window)
//   TcAgent.exe tcunit report --solution <sln> [--junit <file>] [--out <file.html>] [--builtin] [--approve <id>]
//                                                                    HTML report of the last run (TcUnitReport.cs)
//   TcAgent.exe tcunit watch --solution <sln> [--plc <name>] [--target ...]
//                                                                    follows runs started elsewhere, read only (TcUnit window)
//   TcAgent.exe tcunit ensure --solution <sln>|--attach [pid] [--plc <name>]
//                                                                    installs the shipped TcUnit if it is missing or older
//                                                                    (TcUnitInstall.cs), reports the reference, saves nothing
// tcunit run stops when a line "cancel" arrives on stdin (or Ctrl+C): the PLC is reset, open tests stay "notrun".
//
// SPDX-License-Identifier: MIT
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TcAgent;

public static partial class Cli
{
    /// <summary>The solution open in a running IDE: --attach &lt;pid&gt;, or --attach alone when exactly one IDE has a solution open.</summary>
    static string SolutionOfIde(string pid)
    {
        using var sta = new StaWorker();
        var tc = new TwinCatSession(sta);
        var list = sta.Run(() => tc.ListInstances().Where(i => !string.IsNullOrEmpty(i.Solution)).Select(i => (i.Pid, i.Solution)).ToList(), 60_000);
        var hits = string.IsNullOrEmpty(pid) ? list : list.Where(i => i.Pid.ToString() == pid.Trim()).ToList();
        return hits.Count == 1 ? hits[0].Solution
             : throw new Exception(hits.Count == 0 ? (string.IsNullOrEmpty(pid) ? "no running IDE with an open solution" : $"no running IDE with pid {pid} and an open solution")
                                                   : "several IDEs with a solution - --attach <pid>: " + string.Join(", ", hits.Select(h => $"{h.Pid} {h.Solution}")));
    }

    static void ValidateTcUnit(Options o)
    {
        if (o.Sub is not ("list" or "run" or "report" or "watch" or "ensure")) throw new Exception("tcunit needs list, run, report, watch or ensure, e.g. TcAgent.exe tcunit list --solution <sln>");
        if (o.Sub != "ensure" && (o.TcAgentLib || o.Yes || o.Reference)) throw new Exception("--tcagent-lib, --yes and --reference are options of tcunit ensure");
        if (o.Sub == "ensure" && (o.Tests.Count > 0 || o.Download || o.Junit != null || o.Target != null)) throw new Exception("tcunit ensure only installs TcUnit - --tests, --download, --junit and --target are options of tcunit run");
        // list, report and watch read files: --attach only names the IDE whose solution they read (feedback FB-D902BE21)
        if (o.Sub is "list" or "report" or "watch" && o.Solution == null && o.Attach != null) { o.Solution = SolutionOfIde(o.Attach); o.Attach = null; }
        if (o.Sub is "list" or "report" or "watch" && o.Solution == null) throw new Exception($"tcunit {o.Sub} needs --solution <path to .sln>");
        if (o.Sub == "watch" && (o.Tests.Count > 0 || o.Download || o.Junit != null)) throw new Exception("tcunit watch only follows runs - --tests, --download and --junit are options of tcunit run");
        if (o.Sub == "report" && (o.Tests.Count > 0 || o.Download)) throw new Exception("--tests and --download are options of tcunit run");
        if ((o.Out != null || o.BuiltIn || o.Approve != null) && o.Sub != "report") throw new Exception("--out, --builtin and --approve are options of tcunit report");
        if (o.Approve != null && !System.Text.RegularExpressions.Regex.IsMatch(o.Approve, "^[0-9a-f]{16}$")) throw new Exception("--approve: the id shown by tcunit report expected");
        if (o.Sub == "list" && (o.Tests.Count > 0 || o.Download || o.Junit != null)) throw new Exception("--tests, --download and --junit are options of tcunit run");
        if (o.Solution == null && o.Attach == null) throw new Exception("--solution <path to .sln> (or --attach) is required");
        if (o.Solution != null && o.Attach != null) throw new Exception("use either --solution or --attach");
        if (o.Solution != null && !File.Exists(o.Solution)) throw new Exception(SolutionNotFound(o.Solution));
        if (o.Plc.Count > 1) throw new Exception("tcunit: one PLC project (--plc <name>)");
        if (o.TimeoutGiven && o.TimeoutSec < 10) throw new Exception("--timeout is in seconds (min. 10)");
        if (o.Target != null && !o.Target.Equals("local", StringComparison.OrdinalIgnoreCase) &&
            !System.Text.RegularExpressions.Regex.IsMatch(o.Target, @"^\d{1,3}(\.\d{1,3}){5}$"))
            throw new Exception($"--target: AmsNetId like 5.12.34.56.1.1 or 'local' expected, not '{o.Target}'");
    }

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly JsonSerializerOptions Compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static int TcUnitList(Options o)
    {
        var d = TcUnitDiscovery.Discover(o.Solution);
        var json = TcUnitDiscovery.ToJson(d);
        if (o.Plc.Count > 0)
        {
            var keep = d.Projects.Where(p => p.Name.Equals(o.Plc[0], StringComparison.OrdinalIgnoreCase)).ToList();
            if (keep.Count == 0) { Console.Error.WriteLine($"Error: PLC project '{o.Plc[0]}' not found - the solution has: {string.Join(", ", d.Projects.Select(p => p.Name))}" + (d.Notes.Count > 0 ? " - " + string.Join("; ", d.Notes) : "")); return Usage; }
            json["projects"] = new JsonArray(keep.Select(p => (JsonNode)TcUnitDiscovery.ToJson(p)).ToArray());
        }
        var cfg = TcUnitConfig.Load(Path.GetDirectoryName(Path.GetFullPath(o.Solution)));
        json["config"] = new JsonObject
        {
            ["file"] = cfg.File, ["exists"] = File.Exists(cfg.File), ["plcProject"] = cfg.PlcProject, ["target"] = cfg.Target,
            ["timeoutSec"] = (int)cfg.Timeout.TotalSeconds, ["progress"] = cfg.Progress,
            ["errors"] = new JsonArray(cfg.Errors.Select(e => (JsonNode)e).ToArray())
        };
        Console.WriteLine(json.ToJsonString(Indented));
        return Ok;
    }

    /// <summary>HTML report of the last run: the command of "report" in .tcagent\tcunit.json or TcAgent's own report.
    /// Writes the file and a JSON line {"event":"report","html":...} for the window.</summary>
    static int TcUnitReportCli(Options o)
    {
        var sln = Path.GetFullPath(o.Solution);
        var cfg = TcUnitConfig.Load(Path.GetDirectoryName(sln));
        try
        {
            if (o.BuiltIn) cfg.Report = null;
            var html = TcUnitReport.Make(sln, o.Junit, o.Out, cfg, Say, o.Approve, out var pending);
            Say("REPORT OK: " + html);
            var ev = new JsonObject { ["event"] = "report", ["ok"] = true, ["html"] = html };
            // the window asks the user whether the command of tcunit.json may run (tcunit report --approve <id>)
            if (pending != null) ev["approval"] = new JsonObject { ["id"] = pending, ["command"] = cfg.Report, ["file"] = cfg.File };
            Console.WriteLine(ev.ToJsonString(Compact));
            return Ok;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERROR (report): " + Msg(ex));
            Console.WriteLine(new JsonObject { ["event"] = "report", ["ok"] = false, ["message"] = Msg(ex) }.ToJsonString(Compact));
            return ex is FileNotFoundException ? Failed : Infra;
        }
    }

    /// <summary>tcunit watch: follows runs started elsewhere until stdin closes or says "cancel" (the window ends it that way).</summary>
    static int TcUnitWatchCli(Options o)
    {
        var cancel = false;
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel = true; };
        new Thread(() =>
        {
            try { for (string l; (l = Console.In.ReadLine()) != null;) if (l.Trim().Trim('\uFEFF').Equals("cancel", StringComparison.OrdinalIgnoreCase)) break; }
            catch { }
            cancel = true;      // the window closed stdin (or said cancel): stop watching
        }) { IsBackground = true, Name = "tcunit-watch-stdin" }.Start();
        var gate = new object();
        void Emit(JsonObject e) { lock (gate) Console.WriteLine(e.ToJsonString(Compact)); }
        var ro = new TcUnitRun.Options { Solution = Path.GetFullPath(o.Solution), Plc = o.Plc.FirstOrDefault(), Target = o.Target };
        return new TcUnitRun(null, Emit, () => cancel).Watch(ro);
    }

    static int TcUnitCli(Options o, TwinCatSession tc)
    {
        if (o.Sub == "ensure") return TcUnitEnsureCli(o, tc);
        var cancel = false;
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel = true; };
        // the window sends "cancel" on stdin; a pipeline without stdin just ends the reader
        new Thread(() =>
        {
            // a writer may start the stream with a byte order mark (PowerShell, .NET Framework): not part of the word
            try { for (string l; (l = Console.In.ReadLine()) != null;) if (l.Trim().Trim('﻿').Equals("cancel", StringComparison.OrdinalIgnoreCase)) { cancel = true; break; } }
            catch { }
        }) { IsBackground = true, Name = "tcunit-cancel" }.Start();

        var gate = new object();
        void Emit(JsonObject e)
        {
            lock (gate) Console.WriteLine(e.ToJsonString(Compact));
        }
        var ro = new TcUnitRun.Options
        {
            Solution = o.Solution != null ? Path.GetFullPath(o.Solution) : null, Plc = o.Plc.FirstOrDefault(), Target = o.Target,
            Junit = o.Junit, NoBuild = o.NoBuild, Download = o.Download,
            Timeout = o.TimeoutGiven ? TimeSpan.FromSeconds(o.TimeoutSec) : null
        };
        ro.Tests.AddRange(o.Tests);
        var run = new TcUnitRun(tc, Emit, () => cancel);
        var rc = run.Run(ro);
        Say(run.Summary ?? "");
        return rc;
    }

    /// <summary>tcunit ensure: the shipped TcUnit into the library repository if it is missing or older. The repository
    /// is changed for good; the project is not (the IDE closes without saving), so a missing reference is only reported.</summary>
    static int TcUnitEnsureCli(Options o, TwinCatSession tc)
    {
        if (o.TcAgentLib && !o.Yes)
        {
            // the library repository of this PC is changed for good: only after a yes
            var what = $"Install the PLC library TcAgent {HilProtocol.ShippedLibraryVersion} into the TwinCAT library repository of this PC (if missing or older)" +
                       (o.Reference ? " and add the reference to the PLC project" : "") + "?";
            if (Console.IsInputRedirected) { Say("NOT installed: " + what + " - confirm with --yes."); return Usage; }
            Console.Write(what + " [y/N] ");
            if (!(Console.ReadLine() ?? "").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { Say("Nothing installed."); return Ok; }
        }
        var text = tc.Sta.Run(() =>
        {
            var plcs = SelectedPlcs(o, tc);
            if (plcs.Count == 0) throw new Exception("no PLC project found");
            if (plcs.Count > 1) throw new Exception("Several PLC projects - choose one with --plc.");
            return o.TcAgentLib ? TcUnitInstall.EnsureTcAgent(plcs[0], addReference: o.Reference, ToolRegistry.DescribeLib)
                                : TcUnitInstall.Ensure(plcs[0], addReference: false, ToolRegistry.DescribeLib);
        }, 300_000);
        Say(text);
        return Ok;
    }
}
