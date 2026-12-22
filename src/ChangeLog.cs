// Change log of the agent's project changes, for the review window "TcAgent Changes" and tc_changes (TcAgent-internal#434).
//
// Every code-changing call of an agent is recorded per object: the state before the first change of its group and the state
// after the latest one. A group is one client process (client + start time): a TcAgent.exe process is not always one
// conversation (Claude Desktop shares one for all chats), so the window shows everything not reviewed yet, grouped this way.
// ST text (declaration, implementation) is split into blocks; each block can be kept (marked reviewed - the code is already
// in the project) or reverted. A revert changes only the lines of that block and only while they still read as the agent
// left them: lines edited afterwards (in the editor, by another session) are a conflict and are never overwritten.
// Other objects (SFC, task, I/O, system configuration: kind "xml"/"object") are kept or reverted as a whole.
//
// Storage: <solution>\.tcagent\changes\<group>\ - group.json, one JSON file per object, events.jsonl (reverts the agent
// is told about with its next tool result). .tcagent\.gitignore keeps it out of Git, like the tc_delete backups.
// This file has no IDE access: reading and writing PLC objects is done by the caller (ChangeTool.cs).
//
// SPDX-License-Identifier: MIT
#nullable enable
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TcAgent;

public static partial class ChangeLog
{
    public const string Open = "open", Kept = "kept", Reverted = "reverted", Conflict = "conflict";

    /// <summary>Days a group with nothing open is kept as history.</summary>
    public static int HistoryDays = 7;

    // ------------------------------------------------------------------ model

    /// <summary>One changed object. Before/After: "decl" and "impl" for ST, "xml" for configuration; null = did not exist.</summary>
    public sealed class Entry
    {
        public string Path { get; set; } = "";
        public string Kind { get; set; } = "st";             // st | xml | object
        public Dictionary<string, string>? Before { get; set; }
        public Dictionary<string, string>? After { get; set; }
        public List<Call> Calls { get; set; } = new();
        /// <summary>Block id -> state (open is not stored). Whole-object kinds use the id "object".</summary>
        public Dictionary<string, string> States { get; set; } = new();
        /// <summary>tc_delete: the backup that brings the object back.</summary>
        public string? Backup { get; set; }
        /// <summary>A change summary for kinds without text diff (e.g. "cycle time 10 ms -> 4 ms").</summary>
        public string? Summary { get; set; }

        public string Change => Before == null ? "added" : After == null ? "deleted" : "changed";
    }

    public sealed record Call(string Tool, DateTime At);

    public sealed class Group
    {
        public string Id { get; set; } = "";
        public string Client { get; set; } = "";
        public int Pid { get; set; }
        public DateTime Started { get; set; }
        public string? Checkpoint { get; set; }
        /// <summary>One changeset per question of the TcAgent chat (#625): the question's number in this agent process and the
        /// start of its text. Null for other clients: one changeset per agent session.</summary>
        public int? Question { get; set; }
        public string? Title { get; set; }
        /// <summary>The id of the chat question (TCAGENT_QUESTION_FILE "id"): the usage statistics name it, so the window shows
        /// the cost of the changeset (#620). Null for other clients.</summary>
        public string? QuestionId { get; set; }
    }

    /// <summary>The question the TcAgent chat is working on now (#625): the chat writes {id, title, at} to the file named in
    /// TCAGENT_QUESTION_FILE when a question starts (n: its number in the
    /// conversation, 1 again in a new chat). Null without that file (other clients).</summary>
    public static (string Id, string Title, DateTime At, int N)? CurrentQuestion()
    {
        var file = Environment.GetEnvironmentVariable("TCAGENT_QUESTION_FILE");
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
        try
        {
            var j = JsonNode.Parse(File.ReadAllText(file));
            var id = j?["id"]?.GetValue<string>();
            if (string.IsNullOrEmpty(id)) return null;
            DateTime.TryParse(j?["at"]?.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var at);
            int n = 0;
            try { n = j?["n"]?.GetValue<int>() ?? 0; } catch { }                // the question's number in the chat conversation
            return (id, j?["title"]?.GetValue<string>() ?? "", at == default ? DateTime.Now : at, n);
        }
        catch (Exception ex) { Log.Info("Change log question: " + ex.Message); return null; }
    }

    /// <summary>One block of a ST diff: lines [OldStart, OldStart+Old.Count) of Before became [NewStart, NewStart+New.Count) of After.</summary>
    public sealed record Block(string Id, string Part, int OldStart, List<string> Old, int NewStart, List<string> New)
    {
        public string Title => $"{(Part == "decl" ? "declaration" : "implementation")} · lines " +
                               (New.Count == 0 ? $"{NewStart + 1} (removed {Old.Count})" : $"{NewStart + 1}–{NewStart + New.Count}");
    }

    // ------------------------------------------------------------------ blocks

    static string[] Lines(string? s) => string.IsNullOrEmpty(s) ? Array.Empty<string>() : s.Replace("\r\n", "\n").Split('\n');

    /// <summary>Line operations of an LCS diff: ' ' equal, '-' only in a, '+' only in b, with the indices in a and b.</summary>
    public static List<(char Op, int A, int B)> Ops(string[] a, string[] b)
    {
        // common prefix/suffix first: an agent edit is mostly local, so the LCS table stays small
        int pre = 0; while (pre < a.Length && pre < b.Length && a[pre] == b[pre]) pre++;
        int suf = 0; while (suf < a.Length - pre && suf < b.Length - pre && a[a.Length - 1 - suf] == b[b.Length - 1 - suf]) suf++;
        int n = a.Length - pre - suf, m = b.Length - pre - suf;
        var ops = new List<(char, int, int)>(a.Length + m);
        for (int i = 0; i < pre; i++) ops.Add((' ', i, i));
        if ((long)n * m > 9_000_000)
        {
            for (int i = 0; i < n; i++) ops.Add(('-', pre + i, pre));
            for (int j = 0; j < m; j++) ops.Add(('+', pre + n, pre + j));
        }
        else
        {
            var l = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
                for (int j = m - 1; j >= 0; j--)
                    l[i, j] = a[pre + i] == b[pre + j] ? l[i + 1, j + 1] + 1 : Math.Max(l[i + 1, j], l[i, j + 1]);
            int x = 0, y = 0;
            while (x < n && y < m)
            {
                if (a[pre + x] == b[pre + y]) { ops.Add((' ', pre + x, pre + y)); x++; y++; }
                else if (l[x + 1, y] >= l[x, y + 1]) { ops.Add(('-', pre + x, pre + y)); x++; }
                else { ops.Add(('+', pre + x, pre + y)); y++; }
            }
            while (x < n) { ops.Add(('-', pre + x, pre + y)); x++; }
            while (y < m) { ops.Add(('+', pre + x, pre + y)); y++; }
        }
        for (int i = 0; i < suf; i++) ops.Add((' ', a.Length - suf + i, b.Length - suf + i));
        return ops;
    }

    /// <summary>The blocks of one part: every run of changed lines (no context merged in, so each block is as small as it can be).</summary>
    public static List<Block> Blocks(string part, string? before, string? after)
    {
        var a = Lines(before); var b = Lines(after);
        var ops = Ops(a, b);
        var list = new List<Block>();
        for (int k = 0; k < ops.Count;)
        {
            if (ops[k].Op == ' ') { k++; continue; }
            int oldStart = ops[k].A, newStart = ops[k].B;
            var o = new List<string>(); var n = new List<string>();
            while (k < ops.Count && ops[k].Op != ' ')
            {
                if (ops[k].Op == '-') o.Add(a[ops[k].A]); else n.Add(b[ops[k].B]);
                k++;
            }
            list.Add(new Block(BlockId(part, o, n, list.Count(x => x.Part == part && SameContent(x, o, n))), part, oldStart, o, newStart, n));
        }
        return list;
    }

    static bool SameContent(Block x, List<string> o, List<string> n) => x.Old.SequenceEqual(o) && x.New.SequenceEqual(n);

    /// <summary>A block id from its content, so its state survives later changes of other blocks of the object.</summary>
    static string BlockId(string part, List<string> o, List<string> n, int occurrence)
    {
        var h = SHA256.HashData(Encoding.UTF8.GetBytes(part + "\u0001" + string.Join("\n", o) + "\u0002" + string.Join("\n", n) + "\u0003" + occurrence));
        return part + "-" + Convert.ToHexString(h, 0, 4).ToLowerInvariant();
    }

    public static List<Block> Blocks(Entry e) =>
        e.Kind != "st" ? new List<Block>()
        : Blocks("decl", e.Before?.GetValueOrDefault("decl"), e.After?.GetValueOrDefault("decl"))
          .Concat(Blocks("impl", e.Before?.GetValueOrDefault("impl"), e.After?.GetValueOrDefault("impl"))).ToList();

    /// <summary>Ids that are reviewed as a unit: the ST blocks, or "object" for added/deleted objects and other kinds.</summary>
    public static List<string> Units(Entry e) =>
        e.Kind == "st" && e.Before != null && e.After != null ? Blocks(e).Select(b => b.Id).ToList() : new List<string> { "object" };

    public static string StateOf(Entry e, string unit) => e.States.TryGetValue(unit, out var s) ? s : Open;

    /// <summary>Number of units still to review (open; a conflict counts as open until it is kept).</summary>
    public static int OpenCount(Entry e) => Units(e).Count(u => StateOf(e, u) is Open or Conflict);

    // ------------------------------------------------------------------ revert of one block

    /// <summary>Takes one block back out of the current text: the lines the agent wrote are replaced by the lines before. Null
    /// when the lines (or the lines around a pure removal) no longer read as the agent left them - a conflict.</summary>
    public static string? RevertBlock(string? current, string? after, Block b) => Swap(current, after, b.NewStart, b.New, b.Old);

    /// <summary>Undo of a revert: the lines before are replaced by the agent's lines again (same conflict rule).</summary>
    public static string? ReapplyBlock(string? current, string? before, Block b) => Swap(current, before, b.OldStart, b.Old, b.New);

    // ------------------------------------------------------------------ one line of a block (TcAgent-internal#434)
    // A line is named by its side and its index in the block: "-2" = the third old line, "+0" = the first new line.

    public static (char Side, int Index) ParseLine(string line, Block b)
    {
        if (string.IsNullOrEmpty(line) || (line[0] != '-' && line[0] != '+') || !int.TryParse(line[1..], out var i) || i < 0)
            throw new Exception($"line: '-n' (old line n of the block) or '+n' (new line n), counted from 0 - not '{line}'");
        if (i >= (line[0] == '-' ? b.Old.Count : b.New.Count)) throw new Exception($"line {line}: the block has {b.Old.Count} old and {b.New.Count} new line(s)");
        return (line[0], i);
    }

    /// <summary>Accept one line: it becomes part of the base ('before'), so it no longer shows as a change; the rest of the block
    /// stays open. "-i": the old line i is dropped from 'before'; "+j": the new line j is put into 'before' at the block.</summary>
    public static string AcceptLine(string? before, Block b, string line)
    {
        var (side, i) = ParseLine(line, b);
        var a = Lines(before).ToList();
        if (side == '-') a.RemoveAt(b.OldStart + i);
        else a.Insert(b.OldStart + Math.Min(i, b.Old.Count), b.New[i]);
        return string.Join(before != null && before.Contains("\r\n") ? "\r\n" : "\n", a);
    }

    /// <summary>The block's new lines after rejecting one line: "+j" takes the new line j out, "-i" puts the old line i back
    /// (at its place among the new lines).</summary>
    public static List<string> RejectedRegion(Block b, string line)
    {
        var (side, i) = ParseLine(line, b);
        var n = b.New.ToList();
        if (side == '+') n.RemoveAt(i); else n.Insert(Math.Min(i, n.Count), b.Old[i]);
        return n;
    }

    /// <summary>Reject one line in the current text (null = conflict, as for a block).</summary>
    public static string? RejectLine(string? current, string? after, Block b, string line) =>
        Swap(current, after, b.NewStart, b.New, RejectedRegion(b, line));

    /// <summary>New texts of an object after a decision on single lines; states of blocks that are gone are dropped,
    /// an object without differences left is removed from the log.</summary>
    public static void SetTexts(string solutionDir, string groupId, string path, Dictionary<string, string>? before, Dictionary<string, string>? after) => Locked(() =>
    {
        var file = Path.Combine(Root(solutionDir), groupId, FileOf(path));
        if (!File.Exists(file)) throw new Exception($"No recorded change of {path} in group {groupId}.");
        var e = JsonSerializer.Deserialize<Entry>(File.ReadAllText(file), Json)!;
        e.Before = before; e.After = after;
        var units = Units(e).ToHashSet();
        foreach (var k in e.States.Keys.Where(k => !units.Contains(k)).ToList()) e.States.Remove(k);
        if (Same(e.Before, e.After) && e.Backup == null) { try { File.Delete(file); } catch { } return 0; }
        WriteAtomic(file, JsonSerializer.Serialize(e, Json));
        return 0;
    });

    /// <summary>In <paramref name="reference"/> the lines [start, start+from.Count) are 'from'. Finds them in 'current' (by an
    /// LCS of reference and current: every one of these lines and the line before and after must be unchanged) and puts 'to'
    /// in their place. The line ending of 'current' is kept.</summary>
    static string? Swap(string? current, string? reference, int start, List<string> from, List<string> to)
    {
        var cur = Lines(current); var refl = Lines(reference);
        if (start < 0 || start + from.Count > refl.Length) return null;
        for (int i = 0; i < from.Count; i++) if (refl[start + i] != from[i]) return null;
        var map = new Dictionary<int, int>();                   // reference line -> current line, for unchanged lines
        foreach (var (op, a, b) in Ops(refl, cur)) if (op == ' ') map[a] = b;
        int at;
        if (from.Count > 0)
        {
            if (!map.TryGetValue(start, out at)) return null;
            for (int i = 1; i < from.Count; i++) if (!map.TryGetValue(start + i, out var c) || c != at + i) return null;
        }
        else
        {
            // a pure removal (or insertion on undo): its neighbours anchor the place
            if (start > 0) { if (!map.TryGetValue(start - 1, out var p)) return null; at = p + 1; }
            else at = 0;
        }
        // the neighbours must still be next to it, so nothing was inserted into the block meanwhile
        if (start > 0 && from.Count > 0 && (!map.TryGetValue(start - 1, out var prev) || prev != at - 1)) return null;
        int endRef = start + from.Count;
        if (endRef < refl.Length && (!map.TryGetValue(endRef, out var next) || next != at + from.Count)) return null;
        var result = cur.Take(at).Concat(to).Concat(cur.Skip(at + from.Count)).ToList();
        var nl = current != null && current.Contains("\r\n") ? "\r\n" : "\n";
        return string.Join(nl, result);
    }

    // ------------------------------------------------------------------ storage

    public static string Root(string solutionDir) => Path.Combine(solutionDir, ".tcagent", "changes");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>One writer at a time across the TcAgent processes (server, CLI of the window).</summary>
    static T Locked<T>(Func<T> f)
    {
        using var m = new Mutex(false, "TcAgentChangeLog");
        bool got = false;
        try { try { got = m.WaitOne(10000); } catch (AbandonedMutexException) { got = true; } return f(); }
        finally { if (got) m.ReleaseMutex(); }
    }

    static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, true);
    }

    static void EnsureIgnored(string solutionDir)
    {
        try
        {
            var ign = Path.Combine(solutionDir, ".tcagent", ".gitignore");
            if (!File.Exists(ign)) { Directory.CreateDirectory(Path.GetDirectoryName(ign)!); File.WriteAllText(ign, "# TcAgent backups and change log - local only\n*\n"); }
        }
        catch { }
    }

    /// <summary>File name of an object: readable part plus a hash of the full path.</summary>
    public static string FileOf(string path)
    {
        var last = path.Split('^').Last();
        var safe = string.Concat(last.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ' ' ? '_' : c));
        if (safe.Length > 60) safe = safe[..60];
        return safe + "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())), 0, 4).ToLowerInvariant() + ".json";
    }

    public static string NewGroupId(DateTime started, int pid) => started.ToString("yyyyMMdd-HHmmss") + "-" + pid;

    public static Group EnsureGroup(string solutionDir, Group g) => Locked(() =>
    {
        EnsureIgnored(solutionDir);
        var file = Path.Combine(Root(solutionDir), g.Id, "group.json");
        if (File.Exists(file)) return JsonSerializer.Deserialize<Group>(File.ReadAllText(file), Json) ?? g;
        WriteAtomic(file, JsonSerializer.Serialize(g, Json));
        return g;
    });

    public static void SaveGroup(string solutionDir, Group g) => Locked(() =>
    {
        WriteAtomic(Path.Combine(Root(solutionDir), g.Id, "group.json"), JsonSerializer.Serialize(g, Json));
        return 0;
    });

    public static Entry? Load(string solutionDir, string groupId, string path)
    {
        var file = Path.Combine(Root(solutionDir), groupId, FileOf(path));
        return File.Exists(file) ? JsonSerializer.Deserialize<Entry>(File.ReadAllText(file), Json) : null;
    }

    public static void Save(string solutionDir, string groupId, Entry e) => Locked(() =>
    {
        WriteAtomic(Path.Combine(Root(solutionDir), groupId, FileOf(e.Path)), JsonSerializer.Serialize(e, Json));
        return 0;
    });

    /// <summary>Records one change: the first record of an object keeps its 'before', every later one only moves 'after'.
    /// An object that ends where it started (created and deleted again, or written back) is removed from the log.</summary>
    public static Entry Record(string solutionDir, string groupId, string path, string kind, Dictionary<string, string>? before,
                               Dictionary<string, string>? after, string tool, DateTime at, string? backup = null, string? summary = null) => Locked(() =>
    {
        var file = Path.Combine(Root(solutionDir), groupId, FileOf(path));
        var e = File.Exists(file) ? JsonSerializer.Deserialize<Entry>(File.ReadAllText(file), Json)! : new Entry { Path = path, Kind = kind, Before = before };
        e.After = after;
        e.Kind = kind;
        e.Calls.Add(new Call(tool, at));
        if (backup != null) e.Backup = backup;
        if (summary != null) e.Summary = summary;
        // states of blocks that no longer exist are dropped
        var units = Units(e).ToHashSet();
        foreach (var k in e.States.Keys.Where(k => !units.Contains(k)).ToList()) e.States.Remove(k);
        // a block the user rejected that is still there after this write: the agent wrote it again (the revert had taken it out
        // of the project) - open again. A conflict is over too: After is the text in the project now.
        foreach (var k in e.States.Where(p => p.Value is Reverted or Conflict).Select(p => p.Key).ToList()) e.States.Remove(k);
        if (Same(e.Before, e.After) && e.Backup == null) { try { File.Delete(file); } catch { } return e; }
        WriteAtomic(file, JsonSerializer.Serialize(e, Json));
        return e;
    });

    static bool Same(Dictionary<string, string>? a, Dictionary<string, string>? b) =>
        a == null ? b == null : b != null && a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && Norm(v) == Norm(p.Value));

    static string Norm(string? s) => (s ?? "").Replace("\r\n", "\n");

    public static void SetState(string solutionDir, string groupId, string path, string unit, string state) => Locked(() =>
    {
        var file = Path.Combine(Root(solutionDir), groupId, FileOf(path));
        if (!File.Exists(file)) throw new Exception($"No recorded change of {path} in group {groupId}.");
        var e = JsonSerializer.Deserialize<Entry>(File.ReadAllText(file), Json)!;
        if (state == Open) e.States.Remove(unit); else e.States[unit] = state;
        WriteAtomic(file, JsonSerializer.Serialize(e, Json));
        return 0;
    });

    public sealed record GroupView(Group Group, List<Entry> Entries)
    {
        public int Open => Entries.Sum(OpenCount);
    }

    /// <summary>All groups of the solution, newest first. Groups with nothing open older than HistoryDays are deleted here.</summary>
    public static List<GroupView> List(string solutionDir, bool prune = true)
    {
        var root = Root(solutionDir);
        var list = new List<GroupView>();
        if (!Directory.Exists(root)) return list;
        foreach (var dir in Directory.GetDirectories(root))
        {
            try
            {
                var gf = Path.Combine(dir, "group.json");
                if (!File.Exists(gf)) continue;
                var g = JsonSerializer.Deserialize<Group>(File.ReadAllText(gf), Json)!;
                var entries = Directory.GetFiles(dir, "*.json").Where(f => !f.EndsWith("group.json", StringComparison.OrdinalIgnoreCase))
                    .Select(f => { try { return JsonSerializer.Deserialize<Entry>(File.ReadAllText(f), Json); } catch { return null; } })
                    .Where(e => e != null).Select(e => e!).OrderBy(e => e.Calls.FirstOrDefault()?.At).ToList();
                var view = new GroupView(g, entries);
                var last = entries.SelectMany(e => e.Calls).Select(c => c.At).DefaultIfEmpty(g.Started).Max();
                if (prune && view.Open == 0 && last < DateTime.Now.AddDays(-HistoryDays))
                {
                    try { Directory.Delete(dir, true); } catch { }
                    continue;
                }
                list.Add(view);
            }
            catch (Exception ex) { Log.Info("Change log: " + dir + ": " + ex.Message); }
        }
        return list.OrderByDescending(v => v.Group.Started).ToList();
    }

    // ------------------------------------------------------------------ events for the agent

    /// <summary>A revert (or keep all, undo ...) the agent of this group must know about.</summary>
    public static void AddEvent(string solutionDir, string groupId, string text) =>
        SharedFile.Append(Path.Combine(Root(solutionDir), groupId, "events.jsonl"),
                          new JsonObject { ["at"] = DateTime.Now.ToString("s"), ["text"] = text }.ToJsonString() + Environment.NewLine);

    /// <summary>Events not yet passed to the agent; marks them as passed.</summary>
    public static List<string> TakeEvents(string solutionDir, string groupId) => Locked(() =>
    {
        var file = Path.Combine(Root(solutionDir), groupId, "events.jsonl");
        if (!File.Exists(file)) return new List<string>();
        var seenFile = file + ".seen";
        int seen = 0;
        try { if (File.Exists(seenFile)) int.TryParse(File.ReadAllText(seenFile).Trim(), out seen); } catch { }
        var lines = SharedFile.ReadLines(file).Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count <= seen) return new List<string>();
        WriteAtomic(seenFile, lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return lines.Skip(seen).Select(l => { try { return JsonNode.Parse(l)?["text"]?.GetValue<string>() ?? l; } catch { return l; } }).ToList();
    });

    /// <summary>Checkpoints of the solution (PLC project exports), newest first; older than the newest 'keep' are deleted.</summary>
    public static List<string> Checkpoints(string solutionDir, int keep = 10)
    {
        var dir = Path.Combine(Root(solutionDir), "checkpoints");
        if (!Directory.Exists(dir)) return new List<string>();
        var files = Directory.GetFiles(dir, "*.xml").OrderByDescending(f => Path.GetFileName(f)).ToList();
        foreach (var old in files.Skip(keep)) try { File.Delete(old); } catch { }
        return files.Take(keep).ToList();
    }
}
