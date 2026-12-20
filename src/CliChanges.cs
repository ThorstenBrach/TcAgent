// TcAgent.exe changes: the review window "TcAgent Changes" (vsbridge) reads and decides through this (TcAgent-internal#434).
//
//   changes list  --solution <sln|dir> [--history] [--full: whole texts]                            files only, JSON
//   changes diff  --solution <sln|dir> --path <tree path> [--group <id>]        files only, JSON
//   changes keep  --solution <sln|dir> [--path <p>] [--block <id|object|all>] [--group <id>]   files only; no path = keep all
//   changes revert|undo --attach <IDE pid> [--path <p>] [--block ...] [--group <id>]   no path = all open objects
//   keep / revert with --block <id> --line <-n|+n>: only one line of the block (old line n / new line n, from 0)
//                                                    through the IDE (tc_changes), then tc_check; JSON {ok, text, check}
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public static class CliChanges
{
    /// <summary>`TcAgent.exe changes ...` (kept apart from Cli.IsCommand so parallel branches merge cleanly).</summary>
    public static bool IsCommand(string[] args) => args.Length > 0 && args[0].Equals("changes", StringComparison.OrdinalIgnoreCase);

    public static int Run(string[] args)
    {
        Program.ClientName = "cli:changes";
        string action = args.Length > 1 ? args[1].ToLowerInvariant() : "list";
        string Opt(string name) { var i = Array.FindIndex(args, a => a.Equals("--" + name, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        bool Flag(string name) => args.Any(a => a.Equals("--" + name, StringComparison.OrdinalIgnoreCase));
        try
        {
            var sln = Opt("solution");
            var dir = sln == null ? null : Directory.Exists(sln) ? sln : Path.GetDirectoryName(Path.GetFullPath(sln));
            var call = new JsonObject { ["action"] = action, ["path"] = Opt("path"), ["block"] = Opt("block"), ["line"] = Opt("line"), ["group"] = Opt("group"), ["json"] = true };
            switch (action)
            {
                case "list":
                    Console.WriteLine(ToolRegistry.ChangesJson(ChangeLog.List(Need(dir)), Flag("history"), Flag("full")).ToJsonString());
                    return 0;
                case "keep" when Opt("path") == null:
                {
                    // "Keep all": every open block of every object (of --group, if given)
                    int n = 0;
                    foreach (var g in ChangeLog.List(Need(dir), prune: false).Where(x => Opt("group") == null || x.Group.Id == Opt("group")))
                        foreach (var e in g.Entries)
                            foreach (var u in ChangeLog.Units(e).Where(u => ChangeLog.StateOf(e, u) is var st && st != ChangeLog.Kept && st != ChangeLog.Reverted))
                            { ChangeLog.SetState(dir, g.Group.Id, e.Path, u, ChangeLog.Kept); n++; }
                    Console.WriteLine(new JsonObject { ["ok"] = true, ["text"] = $"Kept all: {n} block(s)" }.ToJsonString());
                    return 0;
                }
                case "diff":
                case "keep":
                {
                    var path = Opt("path") ?? throw new Exception("--path is required");
                    var g = ChangeLog.List(Need(dir), prune: false).FirstOrDefault(x => (Opt("group") == null || x.Group.Id == Opt("group")) &&
                                                                                      x.Entries.Any(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase)))
                            ?? throw new Exception("No recorded agent change of " + path);
                    var e = g.Entries.First(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
                    if (action == "keep")
                    {
                        var block = Opt("block");
                        if (!string.IsNullOrEmpty(Opt("line")))
                        {
                            var b = ChangeLog.Blocks(e).FirstOrDefault(x => x.Id == block) ?? throw new Exception($"No block '{block}' in {e.Path} (--line needs --block).");
                            var before = e.Before!.ToDictionary(p => p.Key, p => p.Value);
                            before[b.Part] = ChangeLog.AcceptLine(before.GetValueOrDefault(b.Part), b, Opt("line"));
                            ChangeLog.SetTexts(dir, g.Group.Id, e.Path, before, e.After);
                            Console.WriteLine(new JsonObject { ["ok"] = true, ["text"] = $"Kept: {e.Path} line {Opt("line")}" }.ToJsonString());
                            return 0;
                        }
                        var units = string.IsNullOrEmpty(block) || block == "all" ? ChangeLog.Units(e) : new List<string> { block };
                        foreach (var u in units) ChangeLog.SetState(dir, g.Group.Id, e.Path, u, ChangeLog.Kept);
                        Console.WriteLine(new JsonObject { ["ok"] = true, ["text"] = $"Kept: {e.Path} ({units.Count})" }.ToJsonString());
                        return 0;
                    }
                    Console.WriteLine(ToolRegistry.EntryJson(e, g.Group.Id, full: true).ToJsonString());
                    return 0;
                }
                case "revert":
                case "undo":
                {
                    var attach = Opt("attach") ?? throw new Exception("--attach <IDE process id> is required");
                    int.TryParse(attach, out var pid);
                    var sta = new StaWorker();
                    var tc = new TwinCatSession(sta);
                    sta.Run(() => tc.Attach(pid > 0 ? null : attach, pid));
                    var tools = new ToolRegistry(tc);
                    var r = tools.Call("tc_changes", call);
                    var text = r["content"]?[0]?["text"]?.GetValue<string>() ?? "";
                    bool ok = r["isError"]?.GetValue<bool>() != true;
                    string check = null;
                    if (ok && !Flag("no-check"))
                    {
                        var c = tools.Call("tc_check", new JsonObject());
                        check = c["content"]?[0]?["text"]?.GetValue<string>();
                    }
                    Console.WriteLine(new JsonObject { ["ok"] = ok, ["text"] = text, ["check"] = check }.ToJsonString());
                    return ok ? 0 : 1;
                }
                default: throw new Exception("changes list|diff|keep|revert|undo");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(new JsonObject { ["ok"] = false, ["text"] = ex.Message }.ToJsonString());
            return 2;
        }
    }

    static string Need(string dir) => dir ?? throw new Exception("--solution <.sln or its folder> is required");
}
