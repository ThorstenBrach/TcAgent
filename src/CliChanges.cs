// TcAgent.exe changes: the review window "TcAgent Changes" (vsbridge) reads and decides through this (TcAgent-internal#434).
//
//   changes list  --solution <sln|dir> [--history] [--full: whole texts]                            files only, JSON
//   changes diff  --solution <sln|dir> --path <tree path> [--group <id>]        files only, JSON
//   changes keep  --solution <sln|dir> [--path <p>] [--block <id|object|all>] [--group <id>]   files only; no path = keep all
//   changes revert|undo --attach <IDE pid> [--path <p>] [--block ...] [--group <id>]   no path = all open objects
//   changes back --solution <sln|dir> [--attach <IDE pid>] [--step <id>] [--cascade]   take a keep/revert decision back
//                                                    (a reject needs --attach: the code goes back through the IDE, then tc_check)
//   changes check --attach <IDE pid>               tc_check once after the review (revert/undo/back --no-check leave a marker)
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
            var call = new JsonObject { ["action"] = action, ["path"] = Opt("path"), ["block"] = Opt("block"), ["line"] = Opt("line"), ["group"] = Opt("group"),
                                       ["folder"] = Opt("folder"), ["batch"] = Opt("batch"), ["step"] = Opt("step"), ["cascade"] = Flag("cascade"), ["json"] = true };
            switch (action)
            {
                case "list":
                {
                    var j = ToolRegistry.ChangesJson(ChangeLog.List(Need(dir)), Flag("history"), Flag("full"));
                    j["actions"] = ToolRegistry.ActionsJson(dir);
                    j["checkNeeded"] = ChangeLog.CheckNeeded(dir);
                    Console.WriteLine(j.ToJsonString());
                    return 0;
                }
                case "back" when !ChangeLog.StepsToTakeBack(Need(dir), Opt("step"), Flag("cascade")).Any(s => s.Items.Any(i => i.Code)):
                {
                    // only accepts to take back: files only, no IDE needed
                    var text = string.Join("\n", ChangeLog.StepsToTakeBack(dir, Opt("step"), Flag("cascade")).Select(s => ChangeLog.TakeBack(dir, s, null, null)));
                    Console.WriteLine(new JsonObject { ["ok"] = true, ["text"] = text }.ToJsonString());
                    return 0;
                }
                case "keep" when Opt("path") == null:
                {
                    // "Keep all": every open block of every object (of --group, if given)
                    int n = 0;
                    var groups = ChangeLog.List(Need(dir), prune: false).Where(x => Opt("group") == null || x.Group.Id == Opt("group")).ToList();
                    var cs = Opt("group") != null ? groups.FirstOrDefault() : null;     // one changeset (#625)
                    var step = ChangeLog.BeginAction(dir, "keep", cs != null ? "changeset" : "all", null, cs != null ? cs.Group.Title ?? cs.Group.Client : null,
                                                     groups.SelectMany(g => g.Entries.Where(e => ChangeLog.OpenCount(e) > 0).Select(e => (g.Group.Id, e.Path, e.Kind))));
                    foreach (var g in groups)
                        foreach (var e in g.Entries)
                            foreach (var u in ChangeLog.Units(e).Where(u => ChangeLog.StateOf(e, u) is var st && st != ChangeLog.Kept && st != ChangeLog.Reverted))
                            { ChangeLog.SetState(dir, g.Group.Id, e.Path, u, ChangeLog.Kept); n++; }
                    ChangeLog.EndAction(dir, step);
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
                        // one step of the "Aktionen" list (a folder: --folder/--batch make the per-object calls one step)
                        var scope = Opt("folder") != null ? "folder" : !string.IsNullOrEmpty(Opt("line")) ? "line"
                                  : string.IsNullOrEmpty(block) || block == "all" || block == "object" ? "object" : "block";
                        var bl = ChangeLog.Blocks(e).FirstOrDefault(x => x.Id == block);
                        string detail = scope == "block" ? bl?.Title : null;
                        if (scope == "line" && bl != null)
                        {
                            var (side, li) = ChangeLog.ParseLine(Opt("line"), bl);
                            detail = (side == '-' ? "- " : "+ ") + ((side == '-' ? bl.Old : bl.New).ElementAtOrDefault(li) ?? "").Trim();
                        }
                        var step = ChangeLog.BeginAction(dir, "keep", scope, Opt("folder") ?? e.Path, detail, new[] { (g.Group.Id, e.Path, e.Kind) }, Opt("batch"));
                        try { return Keep(block); } finally { ChangeLog.EndAction(dir, step); }
                    }
                    Console.WriteLine(ToolRegistry.EntryJson(e, g.Group.Id, full: true).ToJsonString());
                    return 0;

                    int Keep(string block)
                    {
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
                }
                case "revert":
                case "undo":
                case "back":
                case "check":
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
                    if (ok && !Flag("no-check") && action != "check")
                    {
                        var c = tools.Call("tc_check", new JsonObject());
                        check = c["content"]?[0]?["text"]?.GetValue<string>();
                    }
                    Console.WriteLine(new JsonObject { ["ok"] = ok, ["text"] = text, ["check"] = check }.ToJsonString());
                    return ok ? 0 : 1;
                }
                default: throw new Exception("changes list|diff|keep|revert|undo|back|check");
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
