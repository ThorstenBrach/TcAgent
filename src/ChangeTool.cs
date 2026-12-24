// The change log in the server (TcAgent-internal#434): recording the agent's project changes around each tool call, the
// checkpoint before the first change of a group, the reverts the agent must hear about, and the tool tc_changes
// (list, diff, keep, revert, undo) that the review window "TcAgent Changes" uses through `TcAgent.exe changes`.
//
// Recorded per object (ChangeLog.cs): tc_plc_write and tc_plc_create (ST text, revert per block), tc_delete (restored from
// its backup), tc_sfc (the chain text, revert as a whole), tc_xml_set (the item's XML, revert as a whole), tc_plaintext
// import through the IDE (every object it changes or creates, #629). Calls that change many objects at once in other ways
// (tc_refactor apply, tc_import ...) are covered by the checkpoint only.
// Recording never fails a tool call: an error here is logged and the call's result stays as it is.
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json.Nodes;
using TCatSysManagerLib;

namespace TcAgent;

public sealed partial class ToolRegistry
{
    ChangeLog.Group changeGroup;
    ChangeCapture changeCapture;
    string changeGroupSolution;

    static bool ChangesOn => Environment.GetEnvironmentVariable("TCAGENT_CHANGES") != "0";
    static bool CheckpointOn => Environment.GetEnvironmentVariable("TCAGENT_CHANGES_CHECKPOINT") != "0";

    /// <summary>What a call is about to change: the objects with their state before.</summary>
    sealed class ChangeCapture
    {
        public string Solution, Tool;
        public readonly List<(string Path, string Kind, Dictionary<string, string> Before)> Items = new();
        public List<string> Backups;   // tc_delete: the backups of the confirmation step, in the order of Items
    }

    /// <summary>Called after the checks and confirmations, right before the handler. Null when the call changes nothing tracked.</summary>
    ChangeCapture ChangesBefore(string name, JsonObject args)
    {
        if (!ChangesOn || args == null || DryRun(args) || Policy.ClassOf(name, args) == ToolClass.Read) return null;
        try
        {
            var targets = new List<(string Path, string Kind)>();
            switch (name)
            {
                case "tc_plc_write": if (Str(args, "path") is { Length: > 0 } p) targets.Add((p, "st")); break;
                case "tc_plc_create": if (Str(args, "parentPath") is { Length: > 0 } pp && Str(args, "name") is { Length: > 0 } n) targets.Add((pp + "^" + n, "new")); break;
                case "tc_delete": targets.AddRange(DeleteTargets.Parse(args).Select(t => (t.Parent + "^" + t.Child, "any"))); break;
                case "tc_sfc": if (Str(args, "path") is { Length: > 0 } sp) targets.Add((sp, "sfc")); break;
                case "tc_xml_set": if (Str(args, "path") is { Length: > 0 } xp) targets.Add((xp, "xml")); break;
                default: return null;
            }
            var sol = SolutionDir(5000) ?? lastSolutionDir;
            if (sol == null) return null;
            var c = new ChangeCapture { Solution = sol, Tool = name, Backups = name == "tc_delete" ? deleteBackups : null };
            foreach (var (path, kind) in targets)
            {
                if (kind == "new") { c.Items.Add((path, "st", null)); continue; }
                var (k, before) = ReadForLog(path, kind);
                c.Items.Add((path, k, before));
            }
            EnsureChangeGroup(sol, c.Items.Select(i => i.Path).FirstOrDefault());
            return c;
        }
        catch (Exception ex) { Log.Info("Change log (before): " + ex.Message); return null; }
    }

    /// <summary>tc_plaintext import (#629): its objects are known only from its plan, so the import fills the capture while it
    /// runs and hands it to ChangesAfter. Starts the changeset (and the checkpoint) before the first write. STA.</summary>
    ChangeCapture BeginImportCapture(string anyPath)
    {
        if (!ChangesOn) return null;
        try
        {
            var sol = SolutionDir(5000) ?? lastSolutionDir;
            if (sol == null) return null;
            EnsureChangeGroup(sol, anyPath);
            return new ChangeCapture { Solution = sol, Tool = "tc_plaintext" };
        }
        catch (Exception ex) { Log.Info("Change log (import): " + ex.Message); return null; }
    }

    /// <summary>An object a tc_plaintext import created, with its methods, properties, accessors and actions. STA.</summary>
    List<string> ImportedObjectPaths(string path)
    {
        var all = new List<string>();
        void Walk(string p, ITcSmTreeItem it, int depth)
        {
            if (it.DeclPart() != null || it.ImplPart() != null) all.Add(p);
            if (depth < 3) foreach (var ch in TwinCatSession.Children(it)) Walk(p + "^" + ch.Name, ch, depth + 1);
        }
        try { Walk(path, tc.Item(path), 0); } catch (Exception ex) { Log.Info("Change log (import): " + ex.Message); }
        if (all.Count == 0) all.Add(path);
        return all;
    }

    /// <summary>Called after the handler: records the state after. Returns a note for the result or "".</summary>
    string ChangesAfter(ChangeCapture c, bool isError)
    {
        if (c == null || isError) return "";
        try
        {
            int n = 0;
            foreach (var (path, kind, before) in c.Items)
            {
                if (c.Tool == "tc_delete" && tc.Sta.Run(() => ItemExists(path))) { n++; continue; }   // not deleted (several objects: one failed)
                Dictionary<string, string> after = null;
                string k = kind;
                if (c.Tool != "tc_delete")
                {
                    var r = ReadForLog(path, kind == "st" ? "any" : kind);
                    k = before == null ? r.Kind : kind;
                    after = r.State;
                }
                string summary = k == "xml" && before != null && after != null ? XmlSummary(before["xml"], after["xml"]) : null;
                ChangeLog.Record(c.Solution, changeGroup.Id, path, k, before, after, c.Tool, DateTime.Now,
                                 c.Backups != null && n < c.Backups.Count ? c.Backups[n] : null, summary);
                n++;
            }
            return "";
        }
        catch (Exception ex) { Log.Info("Change log (after): " + ex.Message); return ""; }
    }

    /// <summary>Reverts and other decisions of the user in the review window that this agent has not heard about yet.</summary>
    string ChangeNotes()
    {
        if (changeGroup == null || changeGroupSolution == null) return "";
        try
        {
            var events = myGroups.DefaultIfEmpty(changeGroup.Id).SelectMany(id => ChangeLog.TakeEvents(changeGroupSolution, id)).ToList();
            return events.Count == 0 ? "" :
                "\n\nREVIEW (TcAgent Changes window) - the user decided about your changes; do NOT apply reverted code again unless the user asks:\n- " +
                string.Join("\n- ", events);
        }
        catch (Exception ex) { Log.Info("Change log (events): " + ex.Message); return ""; }
    }

    string changeQuestion;                                   // the chat question of changeGroup (#625)
    int changeQuestions;                                     // questions of this process with changes so far
    string processCheckpoint;                                // one checkpoint per process, also with several changesets
    readonly List<string> myGroups = new();                  // every group of this process (events of earlier changesets too)

    void EnsureChangeGroup(string sol, string anyPath)
    {
        // the TcAgent chat starts a new changeset with every question (#625); other clients: one per agent session
        var q = ChangeLog.CurrentQuestion();
        if (changeGroup != null && string.Equals(changeGroupSolution, sol, StringComparison.OrdinalIgnoreCase) && q?.Id == changeQuestion) return;
        if (!string.Equals(changeGroupSolution, sol, StringComparison.OrdinalIgnoreCase)) { processCheckpoint = null; myGroups.Clear(); }
        var started = System.Diagnostics.Process.GetCurrentProcess().StartTime;
        var g = new ChangeLog.Group
        {
            Id = ChangeLog.NewGroupId(started, Environment.ProcessId), Client = Program.ClientName, Pid = Environment.ProcessId, Started = started,
        };
        if (q is { } qq)
        {
            changeQuestions++;
            var no = qq.N > 0 ? qq.N : changeQuestions;                      // the chat's own count (a new chat starts at 1)
            g.Id += "-q" + no;
            g.Question = no;
            g.Title = qq.Title;
            g.Started = qq.At;
            g.QuestionId = qq.Id;
        }
        changeGroup = ChangeLog.EnsureGroup(sol, g);
        changeGroupSolution = sol;
        changeQuestion = q?.Id;
        if (!myGroups.Contains(changeGroup.Id)) myGroups.Add(changeGroup.Id);
        if (changeGroup.Checkpoint == null && processCheckpoint != null)
        {
            changeGroup.Checkpoint = processCheckpoint;                      // the project export before the first changeset
            ChangeLog.SaveGroup(sol, changeGroup);
        }
        if (changeGroup.Checkpoint == null && CheckpointOn && anyPath != null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                changeGroup.Checkpoint = tc.Sta.Run(() => WriteCheckpoint(sol, anyPath));
                ChangeLog.SaveGroup(sol, changeGroup);
                ChangeLog.Checkpoints(sol);                                  // keeps the newest 10
                Log.Info($"Change log: checkpoint {changeGroup.Checkpoint} ({sw.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex) { Log.Info("Change log: no checkpoint - " + ex.Message); }
        }
        processCheckpoint ??= changeGroup.Checkpoint;
    }

    /// <summary>PLCopen export of the whole PLC project the path belongs to (every top-level folder and object). STA.</summary>
    string WriteCheckpoint(string sol, string path)
    {
        var parts = path.Split('^');
        for (int i = 1; i < parts.Length; i++)
        {
            ITcSmTreeItem it;
            try { it = tc.Item(string.Join("^", parts.Take(i + 1))); } catch { continue; }
            if (it.ItemType != 600) continue;
            // besides folders and objects the project holds the .tmc and task references, which the export refuses as a
            // whole ("Selection 'PlcProject.tmc' not found", #629): left out, and any other name it refuses is dropped
            var top = TwinCatSession.Children(it).Select(ch => ch.Name)
                      .Where(nm => !(nm is "References" or "External Types" or "Referenzen" or "Externe Typen") &&
                                   !nm.EndsWith(".tmc", StringComparison.OrdinalIgnoreCase)).ToList();
            var dir = Path.Combine(ChangeLog.Root(sol), "checkpoints");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}-{Safe(parts[i])}.xml");
            var tmp = Path.Combine(Path.GetTempPath(), $"tcagent-cp-{Guid.NewGuid():N}.xml");
            for (int tries = 0; ; tries++)
            {
                try { ComCall.Invoke(it, "PlcOpenExport", tmp, string.Join(";", top)); break; }
                catch (Exception ex) when (tries < 5 && System.Text.RegularExpressions.Regex.Match(ex.ToString(), @"Selection '([^']+)' not found") is { Success: true } m
                                           && top.Remove(m.Groups[1].Value) && top.Count > 0)
                {
                    Log.Info($"Change log: checkpoint without '{m.Groups[1].Value}' (not exportable)");
                    try { File.Delete(tmp); } catch { }
                }
            }
            if (!File.Exists(tmp)) throw new Exception("the PLCopen export wrote no file");
            File.Copy(tmp, file, true); try { File.Delete(tmp); } catch { }
            return file;
        }
        throw new Exception("no PLC project above " + path);
    }

    static string Safe(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch == ' ' ? '_' : ch));

    /// <summary>The state of an object as the log keeps it. kind: st, sfc, xml or any (decided by the object). Null state = missing.</summary>
    (string Kind, Dictionary<string, string> State) ReadForLog(string path, string kind) => tc.Sta.Run(() =>
    {
        ITcSmTreeItem item;
        try { item = tc.Item(path); } catch { return (kind == "any" ? "st" : kind, (Dictionary<string, string>)null); }
        // Get/Set of an interface property: reading their text hung the IDE until it ended (#630)
        if (item.IsInterfaceAccessor()) return ("object", new Dictionary<string, string>());
        if (kind is "st" or "any" or "sfc")
        {
            string decl = null, impl = null;
            try { if (item.DeclPart() is { } d) decl = d.DeclarationText; } catch { }
            try { if (item.ImplPart() is { } im) impl = im.ImplementationText; } catch { }
            if (decl != null || impl != null)
            {
                if (impl != null && GraphicalBody.IsMatch(impl))
                {
                    // SFC: the chain as text (revert as a whole through tc_sfc write); other graphical bodies: the editor XML
                    string chain = null;
                    try { chain = Sfc(new JsonObject { ["action"] = "read", ["path"] = path }); } catch { }
                    return (chain != null ? "sfc" : "object", new Dictionary<string, string> { ["decl"] = decl ?? "", [chain != null ? "chain" : "impl"] = chain ?? impl });
                }
                var st = new Dictionary<string, string>();
                if (decl != null) st["decl"] = decl;
                if (impl != null) st["impl"] = impl;
                return ("st", st);
            }
        }
        try { return ("xml", new Dictionary<string, string> { ["xml"] = (string)((dynamic)item).ProduceXml(false) }); }
        catch { return ("object", new Dictionary<string, string>()); }
    });

    /// <summary>A short line for an XML change: the first few element values that differ.</summary>
    static string XmlSummary(string before, string after)
    {
        try
        {
            var a = System.Xml.Linq.XDocument.Parse(before).Descendants().Where(e => !e.HasElements).ToList();
            var b = System.Xml.Linq.XDocument.Parse(after).Descendants().Where(e => !e.HasElements).ToList();
            string Key(System.Xml.Linq.XElement e) => string.Join("/", e.AncestorsAndSelf().Reverse().Select(x => x.Name.LocalName));
            var old = a.GroupBy(Key).ToDictionary(g => g.Key, g => string.Join(",", g.Select(e => e.Value)));
            var diffs = b.GroupBy(Key).Select(g => (g.Key, Val: string.Join(",", g.Select(e => e.Value))))
                         .Where(x => !old.TryGetValue(x.Key, out var v) || v != x.Val)
                         .Select(x => $"{x.Key.Split('/').Last()}: {(old.TryGetValue(x.Key, out var v) ? v : "–")} → {x.Val}").Take(3).ToList();
            return diffs.Count == 0 ? null : string.Join(" · ", diffs);
        }
        catch { return null; }
    }

    // ================================================================== tc_changes

    void RegisterChanges()
    {
        Add("tc_changes", "The review of the agents' project changes (window TcAgent Changes): action=list shows every changed object not yet " +
                          "reviewed (grouped by agent session) with its blocks and their state; diff shows the blocks of one object; keep marks a block " +
                          "(or the whole object) as reviewed; revert takes a block or the whole object back out of the project (refused for lines edited " +
                          "after the agent: conflict); undo puts a reverted block back; back takes the user's last keep/revert decision back (step=<id> from " +
                          "list's actions, cascade=true with the later ones on the same objects). Revert, keep, undo and back are the USER's decisions in the review " +
                          "window - an agent calls them only when the user asks for exactly that.",
            Schema(P("action", "string", "list (default), diff, keep, revert, undo, back, check (tc_check after the review), checkpoints"),
                   P("path", "string", "diff/keep/revert/undo: tree path of the changed object; keep/revert/undo without path = ALL open objects (of group, if given)"),
                   P("block", "string", "keep/revert/undo: the block id from list/diff, or 'object' / 'all' (default all)"),
                   P("line", "string", "keep/revert with a block id: only one line of the block - '-n' old line n, '+n' new line n (from 0)"),
                   P("group", "string", "the agent session (id from list); default: the newest group that changed the object"),
                   P("history", "boolean", "list: also reviewed objects (kept/reverted) of the last days"),
                   P("step", "string", "back: the action id from list (json: actions); default the newest"),
                   P("cascade", "boolean", "back: also take back later actions on the same objects"),
                   P("folder", "string", "keep/revert: the folder these per-object calls decide (one action in the list)"),
                   P("batch", "string", "keep/revert: calls with the same batch are one action in the list"),
                   P("json", "boolean", "machine-readable answer (for the review window)")),
            a => ChangesTool(a));
    }

    string ChangesTool(JsonObject a)
    {
        var sol = SolutionDir(10000) ?? lastSolutionDir ?? throw new Exception("No solution is open.");
        var action = (Str(a, "action") ?? "list").Trim().ToLowerInvariant();
        bool json = Bool(a, "json", false);
        switch (action)
        {
            case "list":
            {
                var groups = ChangeLog.List(sol);
                if (json) { var j = ChangesJson(groups, Bool(a, "history", false)); j["actions"] = ActionsJson(sol); j["checkNeeded"] = ChangeLog.CheckNeeded(sol); return j.ToJsonString(); }
                var sb = new StringBuilder();
                foreach (var g in groups)
                {
                    var shown = g.Entries.Where(e => Bool(a, "history", false) || ChangeLog.OpenCount(e) > 0).ToList();
                    if (shown.Count == 0) continue;
                    sb.AppendLine($"## {(g.Group.Title != null ? "\"" + g.Group.Title + "\" · " : "")}{g.Group.Client} · since {g.Group.Started:yyyy-MM-dd HH:mm} · group {g.Group.Id} · {g.Open} open");
                    foreach (var e in shown)
                        sb.AppendLine($"- {e.Change} {e.Path} ({e.Kind}): " +
                                      string.Join(", ", ChangeLog.Units(e).Select(u => $"{u}={ChangeLog.StateOf(e, u)}")) + (e.Summary != null ? " · " + e.Summary : ""));
                }
                return sb.Length == 0 ? "No agent changes waiting for review." : sb.ToString();
            }
            case "checkpoints":
                return string.Join("\n", ChangeLog.Checkpoints(sol).DefaultIfEmpty("No checkpoint yet."));
            case "diff":
            {
                var (g, e) = FindEntry(sol, a);
                if (json) return EntryJson(e, g.Group.Id).ToJsonString();
                var sb = new StringBuilder($"{e.Change} {e.Path} ({e.Kind}) · group {g.Group.Id}\n");
                foreach (var b in ChangeLog.Blocks(e))
                {
                    sb.AppendLine($"@@ block {b.Id} · {b.Title} · {ChangeLog.StateOf(e, b.Id)} @@");
                    foreach (var l in b.Old) sb.Append('-').AppendLine(l);
                    foreach (var l in b.New) sb.Append('+').AppendLine(l);
                }
                if (e.Kind != "st" || e.Before == null || e.After == null) sb.AppendLine($"(whole object: {ChangeLog.StateOf(e, "object")}){(e.Summary != null ? " " + e.Summary : "")}");
                return sb.ToString();
            }
            case "keep":
            case "revert":
            case "undo":
            {
                // no path = every object with open changes (of one group with group=..., else of all groups): "Keep all" / "Revert all"
                var targets = string.IsNullOrEmpty(Str(a, "path"))
                    ? ChangeLog.List(sol, prune: false).Where(g => Str(a, "group") == null || g.Group.Id == Str(a, "group"))
                                .SelectMany(g => g.Entries.Where(e => action == "undo"
                                                     ? ChangeLog.Units(e).Any(u => ChangeLog.StateOf(e, u) == ChangeLog.Reverted)
                                                     : ChangeLog.OpenCount(e) > 0).Select(e => (G: g, E: e))).ToList()
                    : new List<(ChangeLog.GroupView G, ChangeLog.Entry E)> { FindEntry(sol, a) };
                if (targets.Count == 0) return "Nothing to do: no open agent changes.";
                var res = new StringBuilder();
                int okObjects = 0, failed = 0;
                // the decision as one step of the "Aktionen" list, so it can be taken back (not for undo = apply again)
                ChangeLog.ActionStep step = null;
                if (action != "undo")
                    try { step = BeginActionStep(sol, a, action, targets); }
                    catch (Exception ex) { Log.Info("Change log action (begin): " + ex.Message); }
                foreach (var (g, e) in targets)
                {
                    try
                    {
                        var line = targets.Count == 1 && !string.IsNullOrEmpty(Str(a, "line"))
                            ? DecideLine(sol, g, e, action, Str(a, "block"), Str(a, "line"))
                            : Decide(sol, g, e, action, targets.Count == 1 ? Str(a, "block") : "all");
                        if (line != null) { res.AppendLine(line); okObjects++; }
                    }
                    catch (Exception ex) { failed++; res.AppendLine($"FAILED {e.Path}: {ex.Message}"); }
                }
                if (step != null)
                    try
                    {
                        foreach (var it in step.Items.Where(i => i.Code))
                        {
                            it.CodeAfter = ReadForLog(it.Path, it.Kind == "st" ? "any" : it.Kind).State;
                            if (it.CodeAfter == null && it.CodeBefore != null && deletedBackups.TryGetValue(it.Path, out var backup)) it.Backup = backup;
                        }
                        ChangeLog.EndAction(sol, step);
                    }
                    catch (Exception ex) { Log.Info("Change log action (end): " + ex.Message); }
                if (action != "keep") tc.InvalidatePlcIndex();
                if (targets.Count > 1) res.Insert(0, $"{action} all: {targets.Count} object(s){(failed > 0 ? $", {failed} failed (the others are done; not atomic)" : "")}.\n");
                if (action != "keep" && okObjects > 0) { ChangeLog.SetCheckNeeded(sol, true); res.AppendLine("Check with tc_check."); }
                if (failed > 0 && targets.Count == 1) throw new Exception(res.ToString().Trim());
                return res.Length == 0 ? "Nothing to do." : res.ToString().Trim();
            }
            case "check":
            {
                // the one tc_check after a review (the window calls it once nothing is open any more)
                var r = Call("tc_check", new JsonObject());
                var text = r["content"]?[0]?["text"]?.GetValue<string>() ?? "";
                if (r["isError"]?.GetValue<bool>() == true) throw new Exception(text);
                ChangeLog.SetCheckNeeded(sol, false);
                return text;
            }
            case "back":
            {
                // take a decision back (the "Aktionen" list of the window): the newest, or step=<id> (cascade: with later ones)
                var steps = ChangeLog.StepsToTakeBack(sol, Str(a, "step"), Bool(a, "cascade", false));
                var res = new StringBuilder();
                bool code = false;
                foreach (var st in steps)
                {
                    res.AppendLine(ChangeLog.TakeBack(sol, st,
                        it => SameState(ReadForLog(it.Path, it.Kind == "st" ? "any" : it.Kind).State, it.CodeAfter),
                        it => tc.Sta.Run(() => { RestoreCode(it); return true; })));
                    code |= st.Items.Any(i => i.Code);
                }
                if (code) { tc.InvalidatePlcIndex(); ChangeLog.SetCheckNeeded(sol, true); res.AppendLine("Check with tc_check."); }
                return res.ToString().Trim();
            }
            default: throw new Exception("action: list, diff, keep, revert, undo, back, check or checkpoints");
        }
    }

    /// <summary>keep/revert/undo of one object's blocks; returns a result line, null when nothing changed.</summary>
    string Decide(string sol, ChangeLog.GroupView g, ChangeLog.Entry e, string action, string block)
    {
        var units = SelectedUnits(e, block);
        if (action == "keep")
        {
            var open = units.Where(u => ChangeLog.StateOf(e, u) is var s && s != ChangeLog.Reverted && s != ChangeLog.Kept).ToList();
            if (string.IsNullOrEmpty(block) || block == "all") units = open;
            foreach (var u in units) ChangeLog.SetState(sol, g.Group.Id, e.Path, u, ChangeLog.Kept);
            return units.Count == 0 ? null : $"Kept (reviewed): {e.Path} - {units.Count} block(s).";
        }
        var undo = action == "undo";
        var done = new List<string>(); var conflicts = new List<string>();
        foreach (var u in units)
        {
            var state = ChangeLog.StateOf(e, u);
            if (undo ? state != ChangeLog.Reverted : state == ChangeLog.Reverted) continue;
            var ok = tc.Sta.Run(() => u == "object" ? RevertObject(e, undo) : RevertBlock(e, u, undo));
            if (ok) { ChangeLog.SetState(sol, g.Group.Id, e.Path, u, undo ? ChangeLog.Open : ChangeLog.Reverted); done.Add(u); }
            else { ChangeLog.SetState(sol, g.Group.Id, e.Path, u, ChangeLog.Conflict); conflicts.Add(u); }
        }
        if (done.Count > 0)
        {
            ChangeLog.AddEvent(sol, g.Group.Id, undo
                ? $"The user applied your change of {e.Path} again ({done.Count} block(s))."
                : $"The user REVERTED {(units.Count == 1 && units[0] == "object" ? "your whole change" : done.Count + " block(s) of your change")} of {e.Path}{BlockLines(e, done)}.");
        }
        var res = new StringBuilder();
        if (done.Count > 0) res.Append($"{(undo ? "Applied again" : "Reverted")}: {e.Path} - {done.Count} block(s). ");
        if (conflicts.Count > 0) res.Append($"NOT {(undo ? "applied" : "reverted")} {e.Path} (conflict - the lines were changed after the agent): {string.Join(", ", conflicts)}. Compare the current text first.");
        return res.Length == 0 ? null : res.ToString().Trim();
    }

    /// <summary>keep/revert of ONE line of a block ("-i" old line, "+j" new line): keep moves it into the base, revert puts the
    /// old state of just this line back in the project. The rest of the block stays open.</summary>
    string DecideLine(string sol, ChangeLog.GroupView g, ChangeLog.Entry e, string action, string block, string line)
    {
        if (action == "undo") throw new Exception("undo works on whole blocks, not on single lines");
        var b = ChangeLog.Blocks(e).FirstOrDefault(x => x.Id == block) ?? throw new Exception($"No block '{block}' in {e.Path} (line needs a block id).");
        var text = (b.Old.Count > 0 && line[0] == '-' ? b.Old : b.New).ElementAtOrDefault(int.TryParse(line[1..], out var li) ? li : -1);
        var before = e.Before!.ToDictionary(p => p.Key, p => p.Value);
        var after = e.After!.ToDictionary(p => p.Key, p => p.Value);
        if (action == "keep")
        {
            before[b.Part] = ChangeLog.AcceptLine(before.GetValueOrDefault(b.Part), b, line);
            ChangeLog.SetTexts(sol, g.Group.Id, e.Path, before, after);
            return $"Kept (reviewed): {e.Path} - line {line} of block {b.Id}.";
        }
        var ok = tc.Sta.Run(() =>
        {
            var item = tc.Item(e.Path);
            RefuseInterfaceAccessor(item);
            string current = b.Part == "decl" ? ((ITcPlcDeclaration)item).DeclarationText : ((ITcPlcImplementation)item).ImplementationText;
            var t = ChangeLog.RejectLine(current, after[b.Part], b, line);
            if (t == null) return false;
            PlcWrite(item, b.Part == "decl" ? t : null, b.Part == "impl" ? t : null);
            return true;
        });
        if (!ok)
        {
            ChangeLog.SetState(sol, g.Group.Id, e.Path, b.Id, ChangeLog.Conflict);
            return $"NOT reverted {e.Path} line {line} (conflict - the lines were changed after the agent). Compare the current text first.";
        }
        // the agent's version without this line change: the diff shows the rest of the block only
        after[b.Part] = ChangeLog.RejectLine(after[b.Part], after[b.Part], b, line) ?? after[b.Part];
        ChangeLog.SetTexts(sol, g.Group.Id, e.Path, before, after);
        ChangeLog.AddEvent(sol, g.Group.Id, $"The user REVERTED one line of your change of {e.Path} ({(line[0] == '+' ? "removed your line" : "restored the old line")}: {text?.Trim()}).");
        return $"Reverted: {e.Path} - line {line} of block {b.Id}.";
    }

    static string BlockLines(ChangeLog.Entry e, List<string> ids)
    {
        var bs = ChangeLog.Blocks(e).Where(b => ids.Contains(b.Id)).ToList();
        return bs.Count == 0 ? "" : " (" + string.Join("; ", bs.Select(b => b.Title)) + ")";
    }

    static List<string> SelectedUnits(ChangeLog.Entry e, string block)
    {
        var all = ChangeLog.Units(e);
        if (string.IsNullOrEmpty(block) || block == "all") return all;
        if (!all.Contains(block)) throw new Exception($"No block '{block}' in {e.Path}. Blocks: {string.Join(", ", all)}");
        return new List<string> { block };
    }

    static (ChangeLog.GroupView G, ChangeLog.Entry E) FindEntry(string sol, JsonObject a)
    {
        var path = Str(a, "path") ?? throw new Exception("path is required");
        var group = Str(a, "group");
        foreach (var g in ChangeLog.List(sol, prune: false))
        {
            if (group != null && g.Group.Id != group) continue;
            var e = g.Entries.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            if (e != null) return (g, e);
        }
        throw new Exception($"No recorded agent change of {path}{(group != null ? " in group " + group : "")}.");
    }

    /// <summary>One ST block out (or in again). false = conflict. STA.</summary>
    bool RevertBlock(ChangeLog.Entry e, string id, bool undo)
    {
        var b = ChangeLog.Blocks(e).First(x => x.Id == id);
        var item = tc.Item(e.Path);
        RefuseInterfaceAccessor(item);
        string current = b.Part == "decl" ? ((ITcPlcDeclaration)item).DeclarationText : ((ITcPlcImplementation)item).ImplementationText;
        var text = undo ? ChangeLog.ReapplyBlock(current, e.Before![b.Part], b) : ChangeLog.RevertBlock(current, e.After![b.Part], b);
        if (text == null) return false;
        PlcWrite(item, b.Part == "decl" ? text : null, b.Part == "impl" ? text : null);
        return true;
    }

    /// <summary>The whole object back to its state before (or to the agent's state on undo). false = conflict. STA.</summary>
    bool RevertObject(ChangeLog.Entry e, bool undo)
    {
        var target = undo ? e.After : e.Before;
        var expected = undo ? e.Before : e.After;
        var (_, current) = ReadForLog(e.Path, e.Kind == "st" ? "any" : e.Kind);
        if (!SameState(current, expected)) return false;
        var cut = e.Path.LastIndexOf('^');
        if (target == null)
        {
            // added by the agent: delete it again (a backup first, like tc_delete)
            var backup = BackupBeforeDelete(e.Path[..cut], e.Path[(cut + 1)..]) ?? throw new Exception("no backup could be written - nothing deleted");
            tc.Item(e.Path[..cut]).DeleteChild(e.Path[(cut + 1)..]);
            deletedBackups[e.Path] = backup;                                   // to bring it back when the reject is taken back
            Log.Info($"tc_changes: {e.Path} removed again, backup {backup}");
            return true;
        }
        if (current == null)
        {
            // deleted by the agent: back from its backup (PLCopen into the same folder)
            if (e.Backup == null || !File.Exists(e.Backup) || !e.Backup.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || e.Backup.EndsWith(".producexml.xml", StringComparison.OrdinalIgnoreCase))
                throw new Exception($"{e.Path} cannot be restored automatically: no PLCopen backup ({e.Backup ?? "none"}). Import it with tc_import.");
            var plc = FindPlcProject(e.Path) ?? throw new Exception("no PLC project above " + e.Path);
            ComCall.Invoke(plc, "PlcOpenImport", e.Backup, 0);
            return true;
        }
        WriteObject(e.Kind, e.Path, target);
        return true;
    }

    /// <summary>tc_changes revert: the backups of objects it deleted (added by the agent), by path.</summary>
    readonly Dictionary<string, string> deletedBackups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One step of the "Aktionen" list for keep/revert: scope, detail and the objects (for a revert with their code).</summary>
    ChangeLog.ActionStep BeginActionStep(string sol, JsonObject a, string action, List<(ChangeLog.GroupView G, ChangeLog.Entry E)> targets)
    {
        string block = Str(a, "block"), line = Str(a, "line"), folder = Str(a, "folder");
        bool one = targets.Count == 1 && !string.IsNullOrEmpty(Str(a, "path"));
        string scope = !string.IsNullOrEmpty(folder) ? "folder" : !one ? (string.IsNullOrEmpty(Str(a, "group")) ? "all" : "changeset") : !string.IsNullOrEmpty(line) ? "line"
                     : string.IsNullOrEmpty(block) || block == "all" || block == "object" ? "object" : "block";
        string detail = null;
        if (scope is "line" or "block")
        {
            var b = ChangeLog.Blocks(targets[0].E).FirstOrDefault(x => x.Id == block);
            if (b != null && scope == "block") detail = b.Title;
            if (b != null && scope == "line")
            {
                var (side, i) = ChangeLog.ParseLine(line, b);
                detail = (side == '-' ? "- " : "+ ") + ((side == '-' ? b.Old : b.New).ElementAtOrDefault(i) ?? "").Trim();
            }
        }
        if (scope == "changeset") detail = targets[0].G.Group.Title ?? targets[0].G.Group.Client;
        var step = ChangeLog.BeginAction(sol, action, scope, scope == "folder" ? folder : one ? targets[0].E.Path : null, detail,
                                         targets.Select(t => (t.G.Group.Id, t.E.Path, t.E.Kind)), Str(a, "batch"));
        if (action == "revert")
            foreach (var it in step.Items)
            {
                it.Code = true;
                it.CodeBefore = ReadForLog(it.Path, it.Kind == "st" ? "any" : it.Kind).State;
            }
        return step;
    }

    /// <summary>Taking a reject back: the object's code as it was before the reject (deleted again, restored from the backup,
    /// or written). The caller checked that the code is still as the reject left it. STA.</summary>
    void RestoreCode(ChangeLog.ActionItem it)
    {
        var (_, current) = ReadForLog(it.Path, it.Kind == "st" ? "any" : it.Kind);
        var cut = it.Path.LastIndexOf('^');
        if (it.CodeBefore == null)
        {
            if (current == null) return;
            var backup = BackupBeforeDelete(it.Path[..cut], it.Path[(cut + 1)..]) ?? throw new Exception("no backup could be written - nothing deleted");
            tc.Item(it.Path[..cut]).DeleteChild(it.Path[(cut + 1)..]);
            Log.Info($"tc_changes back: {it.Path} removed again, backup {backup}");
            return;
        }
        if (current == null)
        {
            if (it.Backup == null || !File.Exists(it.Backup))
                throw new Exception($"{it.Path} cannot be brought back automatically: no backup ({it.Backup ?? "none"}). Import it with tc_import.");
            var plc = FindPlcProject(it.Path) ?? throw new Exception("no PLC project above " + it.Path);
            ComCall.Invoke(plc, "PlcOpenImport", it.Backup, 0);
            return;
        }
        WriteObject(it.Kind, it.Path, it.CodeBefore);
    }

    /// <summary>Writes an object's state (as ReadForLog gives it). STA.</summary>
    void WriteObject(string kind, string path, Dictionary<string, string> target)
    {
        var item = tc.Item(path);
        switch (kind)
        {
            case "st": PlcWrite(item, target.GetValueOrDefault("decl"), target.GetValueOrDefault("impl")); return;
            case "xml": ((dynamic)item).ConsumeXml(target["xml"]); return;
            case "sfc":
            {
                var chain = target["chain"];
                var nl = chain.IndexOf('\n');                                  // "SFC <name>" first line
                var cutObj = chain.IndexOf("\nObjects of the POU", StringComparison.Ordinal);
                var body = chain[(nl + 1)..(cutObj >= 0 ? cutObj : chain.Length)];
                Sfc(new JsonObject { ["action"] = "write", ["path"] = path, ["chain"] = body, ["force"] = true });
                if (target.TryGetValue("decl", out var d) && item is ITcPlcDeclaration) PlcWrite(item, d, null);
                return;
            }
            default: throw new Exception($"{path} ({kind}) cannot be written back automatically.");
        }
    }

    ITcSmTreeItem FindPlcProject(string path)
    {
        var parts = path.Split('^');
        for (int i = 1; i < parts.Length; i++)
            try { var it = tc.Item(string.Join("^", parts.Take(i + 1))); if (it.ItemType == 600) return it; } catch { }
        return null;
    }

    static bool SameState(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a == null ? b == null : b != null && b.All(p => a.TryGetValue(p.Key, out var v) && (v ?? "").Replace("\r\n", "\n") == (p.Value ?? "").Replace("\r\n", "\n"));

    // ------------------------------------------------------------------ JSON for the window

    /// <summary>The decisions in order, newest first ("Aktionen" in the window); later = how many later actions must go back with it.</summary>
    internal static JsonArray ActionsJson(string sol)
    {
        var steps = ChangeLog.Actions(sol);
        var arr = new JsonArray();
        foreach (var s in steps.AsEnumerable().Reverse())
            arr.Add(new JsonObject
            {
                ["id"] = s.Id, ["at"] = s.At.ToString("s"), ["action"] = s.Action, ["scope"] = s.Scope, ["path"] = s.Path, ["detail"] = s.Detail,
                ["objects"] = s.Items.Count, ["undone"] = s.Undone, ["code"] = s.Items.Any(i => i.Code),
                ["later"] = s.Undone ? 0 : ChangeLog.LaterOnSameObjects(steps, s).Count,
                ["paths"] = new JsonArray(s.Items.Take(20).Select(i => (JsonNode)JsonValue.Create(i.Path)).ToArray()),
                ["groups"] = new JsonArray(s.Items.Select(i => i.Group).Distinct().Select(g => (JsonNode)JsonValue.Create(g)).ToArray()),
            });
        return arr;
    }

    internal static JsonObject ChangesJson(List<ChangeLog.GroupView> groups, bool history, bool full = false) => new()
    {
        ["groups"] = new JsonArray(groups.Select(g => (JsonNode)new JsonObject
        {
            ["id"] = g.Group.Id, ["client"] = g.Group.Client, ["started"] = g.Group.Started.ToString("s"), ["open"] = g.Open,
            ["checkpoint"] = g.Group.Checkpoint, ["title"] = g.Group.Title, ["question"] = g.Group.Question, ["questionId"] = g.Group.QuestionId,
            ["objects"] = new JsonArray(g.Entries.Where(e => history || ChangeLog.OpenCount(e) > 0).Select(e => (JsonNode)EntryJson(e, g.Group.Id, full)).ToArray()),
        }).ToArray()),
    };

    internal static JsonObject EntryJson(ChangeLog.Entry e, string group, bool full = false)
    {
        var o = EntryJsonCore(e, group);
        if (full)   // the whole text before / after (window: Compare in the IDE's compare window)
        {
            o["beforeText"] = StText(e.Before); o["afterText"] = StText(e.After);
            o["beforeParts"] = Parts(e.Before); o["afterParts"] = Parts(e.After);
        }
        return o;
    }

    static JsonObject Parts(Dictionary<string, string> s)
    {
        var o = new JsonObject();
        if (s != null) foreach (var kv in s) o[kv.Key] = kv.Value;
        return o;
    }

    static string StText(Dictionary<string, string> s) =>
        s == null ? null
        : s.ContainsKey("decl") || s.ContainsKey("impl") ? "(* Declaration *)\n" + s.GetValueOrDefault("decl") + "\n\n(* Implementation *)\n" + s.GetValueOrDefault("impl")
        : string.Join("\n\n", s.Values);

    static JsonObject EntryJsonCore(ChangeLog.Entry e, string group) => new()
    {
        ["group"] = group, ["path"] = e.Path, ["kind"] = e.Kind, ["change"] = e.Change, ["summary"] = e.Summary, ["backup"] = e.Backup,
        ["open"] = ChangeLog.OpenCount(e),
        ["calls"] = new JsonArray(e.Calls.Select(c => (JsonNode)new JsonObject { ["tool"] = c.Tool, ["at"] = c.At.ToString("s") }).ToArray()),
        ["objectState"] = ChangeLog.StateOf(e, "object"),
        ["blocks"] = new JsonArray(ChangeLog.Blocks(e).Select(b => (JsonNode)new JsonObject
        {
            ["id"] = b.Id, ["part"] = b.Part, ["title"] = b.Title, ["state"] = ChangeLog.StateOf(e, b.Id),
            ["oldStart"] = b.OldStart + 1, ["newStart"] = b.NewStart + 1,
            ["old"] = new JsonArray(b.Old.Select(l => (JsonNode)JsonValue.Create(l)).ToArray()),
            ["new"] = new JsonArray(b.New.Select(l => (JsonNode)JsonValue.Create(l)).ToArray()),
            ["before"] = Context(e.After?.GetValueOrDefault(b.Part), b.NewStart - 1, -1),
            ["after"] = Context(e.After?.GetValueOrDefault(b.Part), b.NewStart + b.New.Count, 1),
            ["ctxBefore"] = ContextLines(e.After?.GetValueOrDefault(b.Part), b.NewStart - 3, b.NewStart),
            ["ctxAfter"] = ContextLines(e.After?.GetValueOrDefault(b.Part), b.NewStart + b.New.Count, b.NewStart + b.New.Count + 3),
        }).ToArray()),
    };

    /// <summary>Context lines [from, to) of the agent's version around a block (diff view of the window).</summary>
    static JsonArray ContextLines(string text, int from, int to)
    {
        var res = new JsonArray();
        if (text == null) return res;
        var l = text.Replace("\r\n", "\n").Split('\n');
        for (int i = Math.Max(0, from); i < Math.Min(l.Length, to); i++) res.Add(JsonValue.Create(l[i]));
        return res;
    }

    /// <summary>One context line next to a block (for the window), or null.</summary>
    static string Context(string text, int index, int dir)
    {
        if (text == null) return null;
        var l = text.Replace("\r\n", "\n").Split('\n');
        return index >= 0 && index < l.Length ? l[index] : null;
    }
}
