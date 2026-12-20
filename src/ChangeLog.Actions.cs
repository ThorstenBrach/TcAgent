// The user's review decisions in order ("Aktionen" in the window TcAgent Changes), each one can be taken back (TcAgent-internal#434).
//
// Every keep / revert (one line, one block, one object, a folder, everything) is one step in <solution>\.tcagent\changes\actions.json:
// per object the entry file as it was before and after the decision, and for a revert also the object's code before and after.
// Taking a step back writes both back - but only while nothing changed since (the entry file and the code read as the decision
// left them); otherwise it is refused, like a revert over lines edited after the agent. A step that a later step (not taken back)
// touched on the same object can only go back together with that later one (cascade). The newest 50 steps are kept.
//
// SPDX-License-Identifier: MIT
#nullable enable
using System.Text.Json;

namespace TcAgent;

public static partial class ChangeLog
{
    public static int MaxActions = 50;

    public sealed class ActionItem
    {
        public string Group { get; set; } = "";
        public string Path { get; set; } = "";
        public string Kind { get; set; } = "st";
        public string? EntryBefore { get; set; }
        public string? EntryAfter { get; set; }
        /// <summary>A revert changed the project: the object's code before and after the decision (null = object missing).</summary>
        public bool Code { get; set; }
        public Dictionary<string, string>? CodeBefore { get; set; }
        public Dictionary<string, string>? CodeAfter { get; set; }
        /// <summary>The revert deleted the object (added by the agent): its backup, to bring it back.</summary>
        public string? Backup { get; set; }
    }

    public sealed class ActionStep
    {
        public string Id { get; set; } = "";
        public DateTime At { get; set; }
        public string Action { get; set; } = "keep";          // keep | revert
        public string Scope { get; set; } = "block";          // line | block | object | folder | changeset | all
        public string? Path { get; set; }                     // the object (or folder) when it is one
        public string? Detail { get; set; }                   // block title or the line
        public string? Batch { get; set; }                    // one folder decision made of several calls
        public bool Undone { get; set; }
        public List<ActionItem> Items { get; set; } = new();
    }

    /// <summary>A reject (or its undo) changed code and no tc_check ran since: the window runs one once nothing is open any more.</summary>
    public static bool CheckNeeded(string solutionDir) => File.Exists(Path.Combine(Root(solutionDir), "check-needed"));

    public static void SetCheckNeeded(string solutionDir, bool on)
    {
        var f = Path.Combine(Root(solutionDir), "check-needed");
        try
        {
            if (on) { Directory.CreateDirectory(Root(solutionDir)); File.WriteAllText(f, DateTime.Now.ToString("s")); }
            else if (File.Exists(f)) File.Delete(f);
        }
        catch (Exception ex) { Log.Info("Change log check marker: " + ex.Message); }
    }

    static string ActionsFile(string solutionDir) => Path.Combine(Root(solutionDir), "actions.json");

    public static List<ActionStep> Actions(string solutionDir)
    {
        try
        {
            var f = ActionsFile(solutionDir);
            return File.Exists(f) ? JsonSerializer.Deserialize<List<ActionStep>>(File.ReadAllText(f), Json) ?? new() : new();
        }
        catch (Exception ex) { Log.Info("Change log actions: " + ex.Message); return new(); }
    }

    static void SaveActions(string solutionDir, List<ActionStep> steps) =>
        WriteAtomic(ActionsFile(solutionDir), JsonSerializer.Serialize(steps.Skip(Math.Max(0, steps.Count - MaxActions)).ToList(), Json));

    /// <summary>The entry file of an object as it is now (null = none).</summary>
    public static string? RawEntry(string solutionDir, string groupId, string path)
    {
        var f = Path.Combine(Root(solutionDir), groupId, FileOf(path));
        try { return File.Exists(f) ? File.ReadAllText(f) : null; } catch { return null; }
    }

    /// <summary>Starts a step: the entry files of the objects as they are before the decision.</summary>
    public static ActionStep BeginAction(string solutionDir, string action, string scope, string? path, string? detail,
                                         IEnumerable<(string Group, string Path, string Kind)> objects, string? batch = null) =>
        new()
        {
            Id = DateTime.Now.ToString("yyyyMMddHHmmssfff") + "-" + Environment.ProcessId, At = DateTime.Now, Action = action, Scope = scope,
            Path = path, Detail = detail, Batch = string.IsNullOrEmpty(batch) ? null : batch,
            Items = objects.Select(o => new ActionItem { Group = o.Group, Path = o.Path, Kind = o.Kind, EntryBefore = RawEntry(solutionDir, o.Group, o.Path) }).ToList(),
        };

    /// <summary>Ends a step: reads the entry files after the decision; objects that did not change are dropped, a step with
    /// nothing left is not stored. A step of the same batch as the newest one is merged into it (folder).</summary>
    public static void EndAction(string solutionDir, ActionStep step)
    {
        foreach (var it in step.Items) it.EntryAfter = RawEntry(solutionDir, it.Group, it.Path);
        step.Items.RemoveAll(it => it.EntryBefore == it.EntryAfter && !(it.Code && !SameCode(it.CodeBefore, it.CodeAfter)));
        if (step.Items.Count == 0) return;
        Locked(() =>
        {
            var steps = Actions(solutionDir);
            var last = steps.LastOrDefault();
            if (step.Batch != null && last != null && last.Batch == step.Batch && !last.Undone && last.Action == step.Action)
            {
                last.Items.AddRange(step.Items);
                last.Scope = "folder";
                last.At = step.At;
            }
            else steps.Add(step);
            SaveActions(solutionDir, steps);
            return 0;
        });
    }

    static bool SameCode(Dictionary<string, string>? a, Dictionary<string, string>? b) =>
        a == null ? b == null : b != null && a.Count == b.Count &&
        a.All(p => b.TryGetValue(p.Key, out var v) && (v ?? "").Replace("\r\n", "\n") == (p.Value ?? "").Replace("\r\n", "\n"));

    /// <summary>The later steps (not taken back) that touched an object of this step: they must go back first.</summary>
    public static List<ActionStep> LaterOnSameObjects(List<ActionStep> steps, ActionStep step)
    {
        var mine = step.Items.Select(i => i.Group + "|" + i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var res = new List<ActionStep>();
        foreach (var s in steps.SkipWhile(s => s.Id != step.Id).Skip(1).Where(s => !s.Undone))
            if (s.Items.Any(i => mine.Contains(i.Group + "|" + i.Path)))
            {
                res.Add(s);
                foreach (var i in s.Items) mine.Add(i.Group + "|" + i.Path);   // and what those touched afterwards
            }
        return res;
    }

    /// <summary>The steps to take back for 'id' (null = the newest one not taken back), newest first. Throws when later steps
    /// touched the same objects and cascade is false.</summary>
    public static List<ActionStep> StepsToTakeBack(string solutionDir, string? id, bool cascade)
    {
        var steps = Actions(solutionDir);
        var step = id == null ? steps.LastOrDefault(s => !s.Undone) : steps.FirstOrDefault(s => s.Id == id);
        if (step == null) throw new Exception(id == null ? "Nothing to take back." : $"No action '{id}'.");
        if (step.Undone) throw new Exception("This action was already taken back.");
        var later = LaterOnSameObjects(steps, step);
        if (later.Count > 0 && !cascade)
            throw new Exception($"{later.Count} later action(s) changed the same objects - take them back too (cascade) or first.");
        return later.AsEnumerable().Reverse().Append(step).ToList();
    }

    /// <summary>Takes one step back. checkCode / writeCode handle the project (IDE) for reverts; both are only called for items
    /// with Code. Returns a result line; throws (nothing changed) when an entry or the code changed since.</summary>
    public static string TakeBack(string solutionDir, ActionStep step, Func<ActionItem, bool>? checkCode, Action<ActionItem>? writeCode)
    {
        foreach (var it in step.Items)
        {
            var now = RawEntry(solutionDir, it.Group, it.Path);
            if (now != it.EntryAfter)
                throw new Exception($"{it.Path} changed since this action (new agent change or another decision) - not taken back.");
            if (it.Code && (checkCode == null || !checkCode(it)))
                throw new Exception($"{it.Path}: the code was changed after this action - not taken back, so nothing is lost. Compare it first.");
        }
        foreach (var it in step.Items.Where(i => i.Code)) writeCode!(it);
        Locked(() =>
        {
            foreach (var it in step.Items)
            {
                var file = Path.Combine(Root(solutionDir), it.Group, FileOf(it.Path));
                if (it.EntryBefore == null) { try { File.Delete(file); } catch { } }
                else WriteAtomic(file, it.EntryBefore);
            }
            var steps = Actions(solutionDir);
            var s = steps.FirstOrDefault(x => x.Id == step.Id);
            if (s != null) s.Undone = true;
            SaveActions(solutionDir, steps);
            return 0;
        });
        foreach (var g in step.Items.GroupBy(i => i.Group))
            AddEvent(solutionDir, g.Key, step.Action == "revert"
                ? $"The user took back their rejection of {string.Join(", ", g.Select(i => i.Path))}: your change is in the project again."
                : $"The user reopened your change of {string.Join(", ", g.Select(i => i.Path))} for review (accept taken back).");
        return $"Taken back: {(step.Action == "revert" ? "reject" : "accept")} of {(step.Items.Count == 1 ? step.Items[0].Path : step.Items.Count + " objects")}.";
    }
}
