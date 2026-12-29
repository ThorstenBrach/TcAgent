// Usage statistics of the TcAgent Chat (TcAgent-internal#620): tokens and cost over time, per project, per model and reasoning
// effort, per question (= changeset of the window TcAgent Changes, #625), per conversation, workflow and backend.
//
// One record per answer, kept LOCAL only, apart from the conversations (those are removed after 90 days / 50 per project):
//
//   %LOCALAPPDATA%\TcAgent\usage\usage-<yyyy-MM>.jsonl     one JSON object per line, one file per month
//
//   {t, solution, solutionKey, conversation, turn, question, changeset, title, source: chat|compact|imported, backend, model,
//    effort, models, workflow, in, out, cacheRead, cacheWrite, cost, seconds, tools, fails, stopped, context, window}
//
// Only numbers, names and the first 80 characters of the question (as the chat window shows it) - no answers, no code.
// cost: what the backend reports (Claude Code: total_cost_usd per question, #602) - for a subscription (Pro/Max) that is the
// API price of the same tokens, not what was paid. Backends without a cost have none; nothing is estimated here.
// The conversations saved before this version are taken over once (Import, "imported"): their "tokens" lines have the same
// numbers. Records are told apart by the id of the question (turn), older ones by conversation and number.
// Ratings (👍/👎, #579) are not copied: they are joined by the id of the question from the feedback store.
//
// The chat window writes and shows (vsbridge links this file, .NET Framework), `TcAgent.exe stats usage` reads (.NET 8) - so
// this file uses only ChatHistory's JSON helpers. Pure file logic: the unit tests link it.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent
{
    public static class UsageStats
    {
        public static string RootOverride;      // tests
        public static string Root => RootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "usage");
        const string ImportMarker = "imported-chats.done";
        const string RepairMarker = "cost-repair-1.done";
        const string ToolsMarker = "imported-tool-calls.done";
        /// <summary>Corrected costs of records already written: {id, cost, was} - applied by Read (#620).</summary>
        const string FixesFile = "cost-fixes.jsonl";

        static readonly object writeLock = new object();

        // ------------------------------------------------------------------ one record
        public sealed class Usage
        {
            public DateTime Time;
            public string Solution, SolutionKey, Conversation, Turn, Changeset, Title, Source = "chat", Backend, Model, Effort, Models, Workflow;
            public int Question;
            public long? In, Out, CacheRead, CacheWrite, Context, Window;
            public double? Cost, Seconds;
            public int? Tools, Fails;
            public bool Stopped;
            /// <summary>The tool calls of the answer, in order (only in the tools-yyyy-MM.jsonl records, #687); null: not known.</summary>
            public List<ToolCall> Calls;
            /// <summary>The cost before ChatHistory.RepairCosts corrected it (not stored).</summary>
            public double? CostWas;
            /// <summary>The rating of the answer: "up", "down" or null - joined from the feedback store (JoinRatings), not stored.</summary>
            public string Rating;

            /// <summary>A copy without the numbers: when, where, which question and model.</summary>
            public Usage Meta() => new Usage
            {
                Time = Time, Solution = Solution, SolutionKey = SolutionKey, Conversation = Conversation, Turn = Turn, Changeset = Changeset, Title = Title,
                Source = Source, Backend = Backend, Model = Model, Effort = Effort, Models = Models, Workflow = Workflow, Question = Question
            };

            /// <summary>Tokens the model read: input + cache read + cache write.</summary>
            public long Input => (In ?? 0) + (CacheRead ?? 0) + (CacheWrite ?? 0);
            public bool HasTokens => In != null || Out != null || CacheRead != null || CacheWrite != null;
            /// <summary>The key that tells two records of the same answer apart (live record and import).</summary>
            public string Id => !string.IsNullOrEmpty(Turn) ? "turn:" + Turn : (Conversation ?? "") + "#" + Question.ToString(CultureInfo.InvariantCulture);
            /// <summary>Model and reasoning effort, as the chat bar shows them ("Opus · high").</summary>
            public string ModelEffort => (string.IsNullOrEmpty(Model) ? "(model not known)" : Plain(Model)) + (string.IsNullOrEmpty(Effort) ? "" : " · " + Plain(Effort));

            /// <summary>"Default model" and "Default effort" of older versions are the same as "Default".</summary>
            static string Plain(string s) => s.StartsWith("Default", StringComparison.OrdinalIgnoreCase) ? "Default" : s;

            public Dictionary<string, object> ToDict()
            {
                var d = new Dictionary<string, object> { ["t"] = Time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) };
                void S(string k, string v) { if (!string.IsNullOrEmpty(v)) d[k] = v; }
                void L(string k, long? v) { if (v != null) d[k] = v.Value; }
                S("solution", Solution); S("solutionKey", SolutionKey); S("conversation", Conversation); S("turn", Turn);
                if (Question > 0) d["question"] = Question;
                S("changeset", Changeset); S("title", Title); S("source", Source); S("backend", Backend); S("model", Model); S("effort", Effort);
                S("models", Models); S("workflow", Workflow);
                L("in", In); L("out", Out); L("cacheRead", CacheRead); L("cacheWrite", CacheWrite);
                if (Cost != null) d["cost"] = Math.Round(Cost.Value, 6);
                if (Seconds != null) d["seconds"] = Math.Round(Seconds.Value);
                if (Tools != null) d["tools"] = Tools.Value;
                if (Fails != null) d["fails"] = Fails.Value;
                if (Stopped) d["stopped"] = true;
                L("context", Context); L("window", Window);
                if (Calls != null) d["calls"] = Calls.Select(c => (object)c.ToDict()).ToList();
                return d;
            }

            public static Usage FromDict(Dictionary<string, object> d)
            {
                if (d == null) return null;
                var u = new Usage
                {
                    Solution = Str(d, "solution"), SolutionKey = Str(d, "solutionKey"), Conversation = Str(d, "conversation"), Turn = Str(d, "turn"),
                    Changeset = Str(d, "changeset"), Title = Str(d, "title"), Source = Str(d, "source") ?? "chat", Backend = Str(d, "backend"),
                    Model = Str(d, "model"), Effort = Str(d, "effort"), Models = Str(d, "models"), Workflow = Str(d, "workflow"),
                    Question = (int)(Long(d, "question") ?? 0), In = Long(d, "in"), Out = Long(d, "out"), CacheRead = Long(d, "cacheRead"),
                    CacheWrite = Long(d, "cacheWrite"), Context = Long(d, "context"), Window = Long(d, "window"), Cost = Dbl(d, "cost"),
                    Seconds = Dbl(d, "seconds"), Tools = (int?)Long(d, "tools"), Fails = (int?)Long(d, "fails"),
                    Stopped = d.TryGetValue("stopped", out var st) && st is bool b && b
                };
                if (!DateTime.TryParse(Str(d, "t"), CultureInfo.InvariantCulture, DateTimeStyles.None, out u.Time)) return null;
                if (d.TryGetValue("calls", out var cl) && cl is IEnumerable items && !(cl is string))
                    u.Calls = items.OfType<IDictionary<string, object>>().Select(ToolCall.FromDict).Where(c => c != null).ToList();
                return u;
            }
        }

        /// <summary>One tool call of an answer, as the chat saw it (#687) - measured, nothing estimated: the backends report tokens and
        /// cost per answer, not per tool call.</summary>
        public sealed class ToolCall
        {
            public string Name;
            public bool Ok = true;
            /// <summary>From the call to its result as the chat sees them (a confirmation the user gives is in it); null: not known.</summary>
            public long? Ms;
            /// <summary>The size of the result in characters; null: not known.</summary>
            public long? Chars;

            public Dictionary<string, object> ToDict()
            {
                var d = new Dictionary<string, object> { ["n"] = Name ?? "" };
                if (!Ok) d["ok"] = false;
                if (Ms != null) d["ms"] = Ms.Value;
                if (Chars != null) d["ch"] = Chars.Value;
                return d;
            }

            public static ToolCall FromDict(IDictionary<string, object> d)
            {
                var n = Str(d, "n");
                if (string.IsNullOrEmpty(n)) return null;
                return new ToolCall { Name = n, Ok = !(d.TryGetValue("ok", out var ok) && ok is bool b && !b), Ms = Long(d, "ms"), Chars = Long(d, "ch") };
            }
        }

        static string Str(IDictionary<string, object> d, string k) =>
            d != null && d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
        static long? Long(IDictionary<string, object> d, string k)
        {
            if (d == null || !d.TryGetValue(k, out var v) || v == null) return null;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return null; }
        }
        static double? Dbl(IDictionary<string, object> d, string k)
        {
            if (d == null || !d.TryGetValue(k, out var v) || v == null) return null;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return null; }
        }

        // ------------------------------------------------------------------ the project of a record
        /// <summary>The project name and its key (the folder name of its conversations, "&lt;name&gt;-&lt;hash&gt;") for a solution folder.</summary>
        public static (string Name, string Key) Project(string solutionDir)
        {
            var folder = Path.GetFileName(ChatHistory.FolderFor(solutionDir));
            return (ChatHistory.ProjectName(solutionDir) ?? "(no solution)", folder);
        }

        // ------------------------------------------------------------------ writing
        public static string FileFor(DateTime t) => Path.Combine(Root, "usage-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".jsonl");

        /// <summary>One record at the end of the file of its month. Never throws: the chat goes on without its statistics.</summary>
        public static bool Append(Usage u)
        {
            if (u == null) return false;
            try
            {
                var line = ChatHistory.ToJson(u.ToDict()).Replace("\r", "").Replace("\n", "\\n") + "\n";
                lock (writeLock)
                {
                    Directory.CreateDirectory(Root);
                    File.AppendAllText(FileFor(u.Time), line, new UTF8Encoding(false));
                }
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ reading
        /// <summary>Every record from <paramref name="from"/> (inclusive) to <paramref name="to"/> (exclusive), oldest first; the same
        /// answer twice (live and imported) only once.</summary>
        public static List<Usage> Read(DateTime? from = null, DateTime? to = null)
        {
            var list = ReadMonths("usage", from, to);
            // the live record wins over an imported one of the same answer; then the corrected costs
            var result = list.GroupBy(u => u.Id).Select(g => g.FirstOrDefault(u => u.Source != "imported") ?? g.First()).OrderBy(u => u.Time).ToList();
            var fixes = CostFixes();
            if (fixes.Count > 0)
                foreach (var u in result)
                    if (fixes.TryGetValue(u.Id, out var fix)) { u.CostWas = u.Cost; u.Cost = fix; }
            return result;
        }

        /// <summary>The records of the month files <c>&lt;prefix&gt;-yyyy-MM.jsonl</c> in a range, in file order.</summary>
        static List<Usage> ReadMonths(string prefix, DateTime? from, DateTime? to)
        {
            var list = new List<Usage>();
            if (!Directory.Exists(Root)) return list;
            foreach (var f in Directory.GetFiles(Root, prefix + "-*.jsonl").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                // the month of the file: skip whole months outside the range
                var m = Regex.Match(Path.GetFileName(f), "^" + Regex.Escape(prefix) + @"-(\d{4})-(\d{2})\.jsonl$");
                if (m.Success)
                {
                    var month = new DateTime(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), 1);
                    if (to != null && month >= to.Value) continue;
                    if (from != null && month.AddMonths(1) <= from.Value) continue;
                }
                foreach (var line in ReadLines(f))
                {
                    if (line.Trim().Length == 0) continue;
                    Usage u;
                    try { u = Usage.FromDict(ChatHistory.FromJson(line)); } catch { continue; }     // a line cut off by a crash
                    if (u == null || from != null && u.Time < from.Value || to != null && u.Time >= to.Value) continue;
                    list.Add(u);
                }
            }
            return list;
        }

        // ------------------------------------------------------------------ tool calls (#687)
        /// <summary>One record per answer with its tool calls, any backend (also without tokens): tools-yyyy-MM.jsonl.</summary>
        public static string ToolsFileFor(DateTime t) => Path.Combine(Root, "tools-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".jsonl");

        public static bool AppendTools(Usage u)
        {
            if (u?.Calls == null || u.Calls.Count == 0) return false;
            try
            {
                var line = ChatHistory.ToJson(u.ToDict()).Replace("\r", "").Replace("\n", "\\n") + "\n";
                lock (writeLock)
                {
                    Directory.CreateDirectory(Root);
                    File.AppendAllText(ToolsFileFor(u.Time), line, new UTF8Encoding(false));
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>The answers with their tool calls in a range, oldest first; the same answer twice (live and imported) only once.</summary>
        public static List<Usage> ReadTools(DateTime? from = null, DateTime? to = null) =>
            ReadMonths("tools", from, to).Where(u => u.Calls != null)
                .GroupBy(u => u.Id).Select(g => g.FirstOrDefault(u => u.Source != "imported") ?? g.First()).OrderBy(u => u.Time).ToList();

        /// <summary>The ways to group the tool calls: the key of the CLI (--by) and the label of the window.</summary>
        public static readonly string[][] ToolGroupings =
        {
            new[] { "tool", "Tool" }, new[] { "day", "Day" }, new[] { "week", "Week" }, new[] { "month", "Month" }, new[] { "project", "Project" },
            new[] { "model", "Model + reasoning" },
        };

        /// <summary>The numbers of a group of tool calls - all measured.</summary>
        public sealed class ToolRow
        {
            public string Key, Label;
            public int Calls, Failed;
            public readonly HashSet<string> Answers = new HashSet<string>(StringComparer.Ordinal);
            public readonly List<long> Ms = new List<long>(), Chars = new List<long>();
            public readonly List<Usage> Items = new List<Usage>();
            public DateTime Last = DateTime.MinValue;
            public long? MedianMs => Median(Ms); public long? MaxMs => Ms.Count > 0 ? Ms.Max() : (long?)null;
            public long? MedianChars => Median(Chars); public long? MaxChars => Chars.Count > 0 ? Chars.Max() : (long?)null;
            public long TotalChars => Chars.Sum();
            public double? FailedShare => Calls > 0 ? (double)Failed / Calls : (double?)null;
            static long? Median(List<long> v)
            {
                if (v.Count == 0) return null;
                var o = v.OrderBy(x => x).ToList();
                return o.Count % 2 == 1 ? o[o.Count / 2] : (o[o.Count / 2 - 1] + o[o.Count / 2]) / 2;
            }
        }

        /// <summary>The tool calls of answers grouped: per tool (most calls first), per time (oldest first), project or model
        /// (most calls first); "all": one row. <paramref name="tool"/>: only the calls of this tool (null or empty = all).</summary>
        public static List<ToolRow> GroupTools(IEnumerable<Usage> answers, string by, string tool = null)
        {
            var rows = new Dictionary<string, ToolRow>(StringComparer.Ordinal);
            foreach (var u in answers)
                foreach (var c in u.Calls ?? new List<ToolCall>())
                {
                    if (!string.IsNullOrEmpty(tool) && c.Name != tool) continue;
                    (string Key, string Label) k;
                    switch (by)
                    {
                        case "tool": k = (c.Name, c.Name); break;
                        case "all": k = ("", "All"); break;
                        case "project": k = (u.SolutionKey ?? u.Solution ?? "", u.Solution ?? "(no solution)"); break;
                        case "model": k = (u.ModelEffort, u.ModelEffort); break;
                        default: k = TimeKey(u.Time, by); break;
                    }
                    if (!rows.TryGetValue(k.Key, out var r)) rows[k.Key] = r = new ToolRow { Key = k.Key, Label = k.Label };
                    r.Calls++; if (!c.Ok) r.Failed++;
                    if (c.Ms != null) r.Ms.Add(c.Ms.Value);
                    if (c.Chars != null) r.Chars.Add(c.Chars.Value);
                    if (r.Answers.Add(u.Id)) r.Items.Add(u);
                    if (u.Time > r.Last) r.Last = u.Time;
                }
            var all = rows.Values.ToList();
            return IsTime(by) ? all.OrderBy(r => r.Key, StringComparer.Ordinal).ToList()
                              : all.OrderByDescending(r => r.Calls).ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The rows of a grouping of tool calls as CSV.</summary>
        public static string ToolRowsCsv(List<ToolRow> rows, string by)
        {
            var sb = new StringBuilder(by).Append(",calls,failed,answers,median_ms,max_ms,median_chars,max_chars,total_chars,last\n");
            foreach (var r in rows)
                sb.Append(Csv(r.Label)).Append(',').Append(r.Calls).Append(',').Append(r.Failed).Append(',').Append(r.Answers.Count).Append(',')
                  .Append(r.MedianMs?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',').Append(r.MaxMs?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',')
                  .Append(r.MedianChars?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',').Append(r.MaxChars?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',')
                  .Append(r.TotalChars).Append(',').Append(r.Calls > 0 ? r.Last.ToString("s", CultureInfo.InvariantCulture) : "").Append('\n');
            return sb.ToString();
        }

        /// <summary>Every tool call as one CSV line.</summary>
        public static string ToolCallsCsv(IEnumerable<Usage> answers, string tool = null)
        {
            var sb = new StringBuilder("time,project,conversation,question,title,backend,model,effort,tool,ok,ms,chars\n");
            foreach (var u in answers)
                foreach (var c in u.Calls ?? new List<ToolCall>())
                {
                    if (!string.IsNullOrEmpty(tool) && c.Name != tool) continue;
                    sb.Append(u.Time.ToString("s", CultureInfo.InvariantCulture)).Append(',').Append(Csv(u.Solution)).Append(',').Append(Csv(u.Conversation)).Append(',')
                      .Append(u.Question).Append(',').Append(Csv(u.Title)).Append(',').Append(Csv(u.Backend)).Append(',').Append(Csv(u.Model)).Append(',').Append(Csv(u.Effort)).Append(',')
                      .Append(Csv(c.Name)).Append(',').Append(c.Ok ? "true" : "false").Append(',').Append(c.Ms?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',')
                      .Append(c.Chars?.ToString(CultureInfo.InvariantCulture) ?? "").Append('\n');
                }
            return sb.ToString();
        }

        static Dictionary<string, double> CostFixes()
        {
            var r = new Dictionary<string, double>(StringComparer.Ordinal);
            var f = Path.Combine(Root, FixesFile);
            if (!File.Exists(f)) return r;
            foreach (var line in ReadLines(f))
            {
                if (line.Trim().Length == 0) continue;
                try
                {
                    var d = ChatHistory.FromJson(line);
                    if (Str(d, "id") is string id && Dbl(d, "cost") is double c) r[id] = c;
                }
                catch { }
            }
            return r;
        }

        static IEnumerable<string> ReadLines(string f)
        {
            var lines = new List<string>();
            try
            {
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs, Encoding.UTF8))
                {
                    string l;
                    while ((l = r.ReadLine()) != null) lines.Add(l);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return lines;
        }

        // ------------------------------------------------------------------ taking over the saved conversations (once)
        /// <summary>The questions of the saved conversations (ChatHistory.Root) that have token numbers, as records. Runs once per
        /// PC (a marker file in the usage folder); <paramref name="force"/> runs it again (records already there are skipped).
        /// Returns the number of records added.</summary>
        public static int ImportChats(bool force = false, string chatsRoot = null)
        {
            var root = chatsRoot ?? ChatHistory.Root;
            var marker = Path.Combine(Root, ImportMarker); var repairMarker = Path.Combine(Root, RepairMarker);
            var import = force || !File.Exists(marker); var repair = force || !File.Exists(repairMarker);
            var toolsMarker = Path.Combine(Root, ToolsMarker); var importTools = force || !File.Exists(toolsMarker);
            if (!import && !repair && !importTools) return 0;

            // every saved conversation, with the costs corrected where a continued agent session was counted twice (#620)
            var chats = new List<(ChatHistory.Conversation Conv, string Name, string Key)>();
            if (Directory.Exists(root))
                foreach (var dir in Directory.GetDirectories(root))
                {
                    string name = null;
                    try
                    {
                        var info = Path.Combine(dir, "solution.json");
                        if (File.Exists(info)) name = Str(ChatHistory.FromJson(File.ReadAllText(info, Encoding.UTF8)), "name");
                    }
                    catch { }
                    var key = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name)) name = key == ChatHistory.NoSolution ? "(no solution)" : Regex.Replace(key, @"-[0-9a-f]{8}$", "");
                    foreach (var file in Directory.GetFiles(dir, "*.jsonl"))
                        chats.Add((ChatHistory.Load(file), name, key));
                }
            var totals = new ChatHistory.SessionTotals();
            foreach (var c in chats) totals.Add(c.Conv);
            foreach (var c in chats) ChatHistory.RepairCosts(c.Conv, totals);
            var records = chats.SelectMany(c => FromConversation(c.Conv, c.Name, c.Key)).ToList();

            var existing = Read();
            var n = 0;
            if (import)
            {
                var known = new HashSet<string>(existing.Select(u => u.Id), StringComparer.Ordinal);
                foreach (var u in records)
                {
                    if (!known.Add(u.Id)) continue;
                    if (Append(u)) n++;
                }
                try { Directory.CreateDirectory(Root); File.WriteAllText(marker, DateTime.Now.ToString("s", CultureInfo.InvariantCulture)); } catch { }
            }
            if (importTools)
            {
                // the tool calls of the saved conversations (#687): calls, failures, result sizes - the time only comes with new answers
                var known = new HashSet<string>(ReadTools().Select(u => u.Id), StringComparer.Ordinal);
                foreach (var c in chats)
                    foreach (var u in ToolsFromConversation(c.Conv, c.Name, c.Key))
                        if (known.Add(u.Id)) AppendTools(u);
                try { Directory.CreateDirectory(Root); File.WriteAllText(toolsMarker, DateTime.Now.ToString("s", CultureInfo.InvariantCulture)); } catch { }
            }
            if (repair)
            {
                // records written before the correction (live or imported): their corrected cost goes into the fixes file
                var corrected = records.Where(u => u.CostWas != null && u.Cost != null).GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First().Cost.Value, StringComparer.Ordinal);
                var sb = new StringBuilder();
                foreach (var u in existing)
                    if (u.Cost != null && corrected.TryGetValue(u.Id, out var c) && Math.Abs(u.Cost.Value - c) > 1e-6)
                        sb.Append(ChatHistory.ToJson(new Dictionary<string, object> { ["id"] = u.Id, ["cost"] = c, ["was"] = Math.Round(u.Cost.Value, 6), ["t"] = DateTime.Now.ToString("s", CultureInfo.InvariantCulture) })).Append('\n');
                try
                {
                    Directory.CreateDirectory(Root);
                    if (sb.Length > 0) File.AppendAllText(Path.Combine(Root, FixesFile), sb.ToString(), new UTF8Encoding(false));
                    File.WriteAllText(repairMarker, DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
                }
                catch { }
            }
            return n;
        }

        /// <summary>The answers of one saved conversation with their tool calls ("tool" lines: name, ok, ms and chars when saved;
        /// older lines without chars take the size from the question's "tokens" line, tools [{name, chars}], in order).</summary>
        public static List<Usage> ToolsFromConversation(ChatHistory.Conversation c, string solution, string solutionKey)
        {
            var list = new List<Usage>();
            var conv = Path.GetFileNameWithoutExtension(c.File ?? "");
            Usage cur = null; int q = 0;
            void Close() { if (cur != null && cur.Calls.Count > 0) list.Add(cur); cur = null; }
            foreach (var e in c.Entries)
            {
                switch (e.Type)
                {
                    case "question":
                        Close(); q++;
                        cur = new Usage { Time = e.Time, Solution = solution, SolutionKey = solutionKey, Conversation = conv, Turn = e.S("turn"), Question = q,
                                          Title = ChatHistory.Short(e.S("text"), 80), Source = "imported", Backend = c.Backend, Calls = new List<ToolCall>() };
                        break;
                    case "tool":
                        if (cur == null || string.IsNullOrEmpty(e.S("name"))) break;
                        cur.Calls.Add(new ToolCall { Name = e.S("name"), Ok = !(e.Data.TryGetValue("ok", out var ok) && ok is bool b && !b),
                                                     Ms = Long(e.Data, "ms"), Chars = Long(e.Data, "chars") });
                        break;
                    case "answer":
                        if (cur == null) break;
                        cur.Model = e.S("model"); cur.Effort = e.S("effort"); cur.Backend = e.S("backend") ?? cur.Backend; cur.Workflow = e.S("workflow");
                        break;
                    case "tokens":
                        if (cur == null || e.Data == null || !e.Data.TryGetValue("tools", out var tl) || !(tl is IEnumerable sizes) || tl is string) break;
                        var used = new HashSet<int>();
                        var items = sizes.OfType<IDictionary<string, object>>().ToList();
                        foreach (var call in cur.Calls.Where(x => x.Chars == null))
                        {
                            var i = items.FindIndex(x => !used.Contains(items.IndexOf(x)) && Str(x, "name") == call.Name);
                            if (i < 0) continue;
                            used.Add(i); call.Chars = Long(items[i], "chars");
                        }
                        break;
                }
            }
            Close();
            return list;
        }

        /// <summary>The records of one saved conversation: one per question with a "tokens" line.</summary>
        public static List<Usage> FromConversation(ChatHistory.Conversation c, string solution, string solutionKey)
        {
            var list = new List<Usage>();
            var conv = Path.GetFileNameWithoutExtension(c.File ?? "");
            Usage cur = null; int q = 0;
            foreach (var e in c.Entries)
            {
                switch (e.Type)
                {
                    case "question":
                        q++;
                        cur = new Usage { Time = e.Time, Solution = solution, SolutionKey = solutionKey, Conversation = conv, Turn = e.S("turn"), Question = q,
                                          Title = ChatHistory.Short(e.S("text"), 80), Source = "imported", Backend = c.Backend };
                        break;
                    case "answer":
                        if (cur == null) break;
                        cur.Model = e.S("model"); cur.Effort = e.S("effort"); cur.Backend = e.S("backend") ?? cur.Backend; cur.Workflow = e.S("workflow");
                        cur.Seconds = Dbl(e.Data, "seconds"); cur.Tools = (int?)Long(e.Data, "tools"); cur.Fails = (int?)Long(e.Data, "fails");
                        break;
                    case "stopped": if (cur != null) cur.Stopped = true; break;
                    case "tokens":
                        if (cur == null || e.Data == null) break;
                        cur.In = Long(e.Data, "in"); cur.Out = Long(e.Data, "out"); cur.CacheRead = Long(e.Data, "cacheRead"); cur.CacheWrite = Long(e.Data, "cacheWrite");
                        cur.Cost = Dbl(e.Data, "cost"); cur.CostWas = Dbl(e.Data, "costWas"); cur.Context = Long(e.Data, "context"); cur.Window = Long(e.Data, "window");
                        if (cur.HasTokens || cur.Cost != null) list.Add(cur);
                        cur = null;         // one tokens line per question; a /compact afterwards has no question of its own
                        break;
                }
            }
            return list;
        }

        /// <summary>Tokens and cost of a whole conversation: every "tokens" line, a /compact too (internal#570). Correct the
        /// costs with ChatHistory.RepairCosts before.</summary>
        public static Row OfConversation(ChatHistory.Conversation c)
        {
            var r = new Row { Label = c.Title };
            foreach (var e in c.Entries.Where(x => x.Type == "tokens" && x.Data != null))
                r.Add(new Usage { Time = e.Time, In = Long(e.Data, "in"), Out = Long(e.Data, "out"), CacheRead = Long(e.Data, "cacheRead"), CacheWrite = Long(e.Data, "cacheWrite"), Cost = Dbl(e.Data, "cost") });
            return r;
        }

        /// <summary>"1.2M tokens · $4.31" for a list; only what the backend reported, empty when it reported nothing.</summary>
        public static string Summary(Row r) =>
            string.Join(" · ", new[] { r.Tokens > 0 ? Tok(r.Tokens) + " tokens" : null, r.WithCost > 0 ? Money(r.Cost) : null }.Where(x => x != null));

        // ------------------------------------------------------------------ ratings
        /// <summary>The newest rating per answer (turn id) from the lines of the feedback store: "up" or "down" ("clear" removes it).</summary>
        public static Dictionary<string, string> Ratings(IEnumerable<string> feedbackLines)
        {
            var r = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in feedbackLines ?? Enumerable.Empty<string>())
            {
                if (line.IndexOf("\"rating\"", StringComparison.Ordinal) < 0) continue;
                Dictionary<string, object> d;
                try { d = ChatHistory.FromJson(line); } catch { continue; }
                if (Str(d, "kind") != "rating") continue;
                var turn = Str(d, "turn"); var value = Str(d, "value");
                if (string.IsNullOrEmpty(turn)) continue;
                if (value == "up" || value == "down") r[turn] = value; else r.Remove(turn);
            }
            return r;
        }

        public static void JoinRatings(IEnumerable<Usage> list, Dictionary<string, string> ratings)
        {
            foreach (var u in list) u.Rating = !string.IsNullOrEmpty(u.Turn) && ratings != null && ratings.TryGetValue(u.Turn, out var v) ? v : null;
        }

        /// <summary>The files of the feedback store as the extension sees them: TCAGENT_FEEDBACK (a file or a team folder) or the
        /// default of the VSIX installation (%LOCALAPPDATA%\TcAgent\feedback\feedback.jsonl). Same rules as Feedback.cs.</summary>
        public static List<string> FeedbackFiles()
        {
            var p = Environment.GetEnvironmentVariable("TCAGENT_FEEDBACK")?.Trim().Trim('"');
            if (string.IsNullOrEmpty(p))
                p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "feedback", "feedback.jsonl");
            var folder = Directory.Exists(p) || p.EndsWith("\\") || p.EndsWith("/") || !File.Exists(p) && string.IsNullOrEmpty(Path.GetExtension(p));
            if (!folder) return File.Exists(p) ? new List<string> { p } : new List<string>();
            return Directory.Exists(p) ? Directory.GetFiles(p, "*.jsonl").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList() : new List<string>();
        }

        public static List<string> FeedbackLines(IEnumerable<string> files) => files.SelectMany(ReadLines).ToList();

        // ------------------------------------------------------------------ filtering and grouping
        /// <summary>The ways to group: the key of the CLI (--by) and the label of the window.</summary>
        public static readonly string[][] Groupings =
        {
            new[] { "day", "Day" }, new[] { "week", "Week" }, new[] { "month", "Month" }, new[] { "project", "Project" },
            new[] { "model", "Model + reasoning" }, new[] { "backend", "Backend" }, new[] { "question", "Question / changeset" },
            new[] { "conversation", "Conversation" }, new[] { "workflow", "Workflow" },
        };

        public static bool IsTime(string by) => by == "day" || by == "week" || by == "month";

        /// <summary>The numbers of a group of answers.</summary>
        public sealed class Row
        {
            public string Key, Label, Project;
            public DateTime First = DateTime.MaxValue, Last = DateTime.MinValue;
            public int Answers, WithCost, Up, Down, Stopped;
            public long In, Out, CacheRead, CacheWrite;
            public double Cost, Seconds;
            public readonly List<Usage> Items = new List<Usage>();

            public long Tokens => In + Out + CacheRead + CacheWrite;
            /// <summary>Share of the input the model read from its cache (cache read / all input), null without input.</summary>
            public double? CacheHit => In + CacheRead + CacheWrite > 0 ? (double)CacheRead / (In + CacheRead + CacheWrite) : (double?)null;
            public double? CostPerAnswer => WithCost > 0 ? Cost / WithCost : (double?)null;
            public double? GoodShare => Up + Down > 0 ? (double)Up / (Up + Down) : (double?)null;

            public void Add(Usage u)
            {
                Items.Add(u); Answers++;
                In += u.In ?? 0; Out += u.Out ?? 0; CacheRead += u.CacheRead ?? 0; CacheWrite += u.CacheWrite ?? 0;
                if (u.Cost != null) { Cost += u.Cost.Value; WithCost++; }
                Seconds += u.Seconds ?? 0;
                if (u.Rating == "up") Up++; else if (u.Rating == "down") Down++;
                if (u.Stopped) Stopped++;
                if (u.Time < First) First = u.Time;
                if (u.Time > Last) Last = u.Time;
            }
        }

        public static List<Usage> Filter(IEnumerable<Usage> list, DateTime? from, DateTime? to, string project = null, string modelEffort = null, string conversation = null)
        {
            return list.Where(u => (from == null || u.Time >= from.Value) && (to == null || u.Time < to.Value)
                                   && (string.IsNullOrEmpty(project) || string.Equals(u.SolutionKey, project, StringComparison.OrdinalIgnoreCase)
                                                                     || string.Equals(u.Solution, project, StringComparison.OrdinalIgnoreCase))
                                   && (string.IsNullOrEmpty(modelEffort) || u.ModelEffort == modelEffort)
                                   && (string.IsNullOrEmpty(conversation) || ConversationKey(u) == conversation)).ToList();
        }

        /// <summary>One conversation: the folder of its project and the name of its file - the file name alone is a time and not unique.</summary>
        public static string ConversationKey(string file) => (Path.GetFileName(Path.GetDirectoryName(file)) + "/" + Path.GetFileNameWithoutExtension(file)).ToLowerInvariant();
        static string ConversationKey(Usage u) => u.Conversation == null ? null : (u.SolutionKey + "/" + u.Conversation).ToLowerInvariant();

        /// <summary>Monday of the ISO week of a day.</summary>
        public static DateTime WeekStart(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

        /// <summary>The key (sorts in time order) and label of the day, ISO week or month of a time.</summary>
        public static (string Key, string Label) TimeKey(DateTime t, string by)
        {
            switch (by)
            {
                case "week":
                    var ws = WeekStart(t);
                    var cal = CultureInfo.InvariantCulture.Calendar;
                    var wk = cal.GetWeekOfYear(ws.AddDays(3), CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);     // ISO 8601: the week of its Thursday
                    return (ws.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ws.AddDays(3).Year.ToString(CultureInfo.InvariantCulture) + "-W" + wk.ToString("00", CultureInfo.InvariantCulture)
                                                                                    + " (from " + ws.ToString("MM-dd", CultureInfo.InvariantCulture) + ")");
                case "month": return (t.ToString("yyyy-MM", CultureInfo.InvariantCulture), t.ToString("yyyy-MM", CultureInfo.InvariantCulture));
                default: return (t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), t.ToString("yyyy-MM-dd ddd", CultureInfo.InvariantCulture));
            }
        }

        static (string Key, string Label) KeyOf(Usage u, string by)
        {
            switch (by)
            {
                case "day": case "week": case "month": return TimeKey(u.Time, by);
                case "project": return (u.SolutionKey ?? u.Solution ?? "", u.Solution ?? "(no solution)");
                case "model": return (u.ModelEffort, u.ModelEffort);
                case "backend": return (u.Backend ?? "", string.IsNullOrEmpty(u.Backend) ? "(not known)" : u.Backend);
                case "conversation": return (u.Conversation ?? "", u.Conversation ?? "(not saved)");
                case "workflow": return (u.Workflow ?? "", string.IsNullOrEmpty(u.Workflow) ? "(no workflow)" : u.Workflow);
                default:        // question: one row per answer; the changeset of TcAgent Changes is the question (#625)
                    return (u.Changeset ?? u.Id, u.Title ?? "(question)");
            }
        }

        /// <summary>The rows of a grouping. Time: oldest first; question: newest first; the others: most expensive first.</summary>
        public static List<Row> Group(IEnumerable<Usage> list, string by)
        {
            var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
            foreach (var u in list)
            {
                var (key, label) = KeyOf(u, by);
                if (!rows.TryGetValue(key, out var r)) rows[key] = r = new Row { Key = key, Label = label, Project = u.Solution };
                r.Add(u);
            }
            var all = rows.Values.ToList();
            if (IsTime(by)) return all.OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
            if (by == "question") return all.OrderByDescending(r => r.Last).ToList();
            return all.OrderByDescending(r => r.Cost).ThenByDescending(r => r.Tokens).ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static Row Total(IEnumerable<Usage> list)
        {
            var r = new Row { Key = "", Label = "Total" };
            foreach (var u in list) r.Add(u);
            return r;
        }

        /// <summary>The cost of the month of <paramref name="today"/> up to now, and the same pace to the end of the month.</summary>
        public static (double SoFar, double Forecast) Month(IEnumerable<Usage> all, DateTime today)
        {
            var start = new DateTime(today.Year, today.Month, 1);
            var soFar = all.Where(u => u.Time >= start && u.Time < start.AddMonths(1) && u.Cost != null).Sum(u => u.Cost.Value);
            var days = DateTime.DaysInMonth(today.Year, today.Month);
            var elapsed = Math.Max(1.0, (today - start).TotalDays);
            return (soFar, soFar / Math.Min(elapsed, days) * days);
        }

        /// <summary>The range of a period of the window and the CLI: today, 7d, 30d, month, lastmonth, 90d, year, all.</summary>
        public static (DateTime? From, DateTime? To) Period(string period, DateTime now)
        {
            var today = now.Date;
            switch ((period ?? "").ToLowerInvariant())
            {
                case "today": return (today, null);
                case "7d": return (today.AddDays(-6), null);
                case "30d": return (today.AddDays(-29), null);
                case "month": return (new DateTime(today.Year, today.Month, 1), null);
                case "lastmonth": var m = new DateTime(today.Year, today.Month, 1); return (m.AddMonths(-1), m);
                case "90d": return (today.AddDays(-89), null);
                case "year": return (new DateTime(today.Year, 1, 1), null);
                default: return (null, null);
            }
        }

        // ------------------------------------------------------------------ web searches (tc_docs search services)
        // tc_docs writes one line per real request to a search API: searches-<yyyy-MM>.jsonl in the same folder,
        // {t, provider, ok, error?, results?, client?, solution?, cached?} - cached answers are no requests and are left out.
        public sealed class Search
        {
            public DateTime Time;
            public string Provider, Error, Client, Solution;
            public bool Ok = true, Cached;
            public int? Results;
        }

        public static List<Search> ReadSearches(DateTime? from = null, DateTime? to = null)
        {
            var list = new List<Search>();
            if (!Directory.Exists(Root)) return list;
            foreach (var f in Directory.GetFiles(Root, "searches-*.jsonl").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                foreach (var line in ReadLines(f))
                {
                    if (line.Trim().Length == 0) continue;
                    Dictionary<string, object> d;
                    try { d = ChatHistory.FromJson(line); } catch { continue; }
                    if (d == null || !DateTime.TryParse(Str(d, "t"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
                    if (from != null && t < from.Value || to != null && t >= to.Value) continue;
                    var s = new Search
                    {
                        Time = t, Provider = (Str(d, "provider") ?? "unknown").ToLowerInvariant(), Error = Str(d, "error"), Client = Str(d, "client"), Solution = Str(d, "solution"),
                        Ok = !(d.TryGetValue("ok", out var ok) && ok is bool b && !b), Cached = d.TryGetValue("cached", out var c) && c is bool cb && cb,
                        Results = d.TryGetValue("results", out var rv) && rv != null && int.TryParse(Convert.ToString(rv, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rn) ? rn : (int?)null
                    };
                    if (!s.Cached) list.Add(s);
                }
            return list;
        }

        /// <summary>The searches of one provider: in the range, failed, in the calendar month of <c>today</c>, and its free monthly quota if known.</summary>
        public sealed class SearchRow
        {
            public string Provider;
            public int Count, Failed, ThisMonth;
            public int? FreePerMonth;
            public double? QuotaUsed => FreePerMonth > 0 ? (double)ThisMonth / FreePerMonth.Value : (double?)null;
        }

        /// <summary>Per provider, most used first. <paramref name="allSearches"/>: every search (for the month count);
        /// <paramref name="free"/>: the free searches per month of a provider (from the list of search services), may be null.</summary>
        public static List<SearchRow> SearchRows(IEnumerable<Search> inRange, IEnumerable<Search> allSearches, DateTime today, IDictionary<string, int> free = null)
        {
            var start = new DateTime(today.Year, today.Month, 1);
            var month = allSearches.Where(s => s.Time >= start && s.Time < start.AddMonths(1)).GroupBy(s => s.Provider).ToDictionary(g => g.Key, g => g.Count());
            return inRange.GroupBy(s => s.Provider).Select(g => new SearchRow
            {
                Provider = g.Key, Count = g.Count(), Failed = g.Count(s => !s.Ok),
                ThisMonth = month.TryGetValue(g.Key, out var m) ? m : 0,
                FreePerMonth = free != null && free.TryGetValue(g.Key, out var f) ? f : (int?)null
            }).OrderByDescending(r => r.Count).ThenBy(r => r.Provider, StringComparer.Ordinal).ToList();
        }

        /// <summary>The ways to group the web searches: the key of the CLI (--by) and the label of the window.</summary>
        public static readonly string[][] SearchGroupings =
        {
            new[] { "day", "Day" }, new[] { "week", "Week" }, new[] { "month", "Month" }, new[] { "project", "Project" },
            new[] { "service", "Search service" }, new[] { "client", "Client" },
        };

        /// <summary>The web searches in a range, of one project (solution name) and one search service; null or empty = all.</summary>
        public static List<Search> FilterSearches(IEnumerable<Search> list, DateTime? from, DateTime? to, string solution, string provider)
            => list.Where(x => (from == null || x.Time >= from.Value) && (to == null || x.Time < to.Value)
                            && (string.IsNullOrEmpty(solution) || string.Equals(x.Solution, solution, StringComparison.OrdinalIgnoreCase))
                            && (string.IsNullOrEmpty(provider) || x.Provider == provider)).ToList();

        /// <summary>The numbers of a group of web searches.</summary>
        public sealed class SearchGroupRow
        {
            public string Key, Label;
            public int Count, Failed, WithResults, Results;
            public DateTime First = DateTime.MaxValue, Last = DateTime.MinValue;
            public List<Search> Items = new List<Search>();
            public double? FailedShare => Count > 0 ? (double)Failed / Count : (double?)null;
            public double? ResultsPerSearch => WithResults > 0 ? (double)Results / WithResults : (double?)null;
        }

        /// <summary>The web searches grouped. Time: oldest first, the others: most searches first.
        /// <paramref name="names"/>: the display name of a search service id, may be null.</summary>
        public static List<SearchGroupRow> GroupSearches(IEnumerable<Search> list, string by, IDictionary<string, string> names = null)
        {
            var rows = new Dictionary<string, SearchGroupRow>(StringComparer.Ordinal);
            foreach (var x in list)
            {
                (string Key, string Label) k;
                switch (by)
                {
                    case "project": k = ((x.Solution ?? "").ToLowerInvariant(), string.IsNullOrEmpty(x.Solution) ? "(no solution)" : x.Solution); break;
                    case "service": k = (x.Provider ?? "", names != null && x.Provider != null && names.TryGetValue(x.Provider, out var n) ? n : x.Provider ?? "(not known)"); break;
                    case "client": k = (x.Client ?? "", string.IsNullOrEmpty(x.Client) ? "(not known)" : x.Client); break;
                    default: k = TimeKey(x.Time, by); break;
                }
                if (!rows.TryGetValue(k.Key, out var r)) rows[k.Key] = r = new SearchGroupRow { Key = k.Key, Label = k.Label };
                r.Count++; if (!x.Ok) r.Failed++;
                if (x.Results != null) { r.WithResults++; r.Results += x.Results.Value; }
                if (x.Time < r.First) r.First = x.Time;
                if (x.Time > r.Last) r.Last = x.Time;
                r.Items.Add(x);
            }
            var all = rows.Values.ToList();
            return IsTime(by) ? all.OrderBy(r => r.Key, StringComparer.Ordinal).ToList()
                              : all.OrderByDescending(r => r.Count).ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The rows of a grouping of web searches as CSV.</summary>
        public static string SearchGroupsCsv(List<SearchGroupRow> rows, string by)
        {
            var sb = new StringBuilder(by).Append(",searches,failed,results_per_search,first,last\n");
            foreach (var r in rows)
                sb.Append(Csv(r.Label)).Append(',').Append(r.Count).Append(',').Append(r.Failed).Append(',').Append(Num(r.ResultsPerSearch, "0.##")).Append(',')
                  .Append(r.Count > 0 ? r.First.ToString("s", CultureInfo.InvariantCulture) : "").Append(',')
                  .Append(r.Count > 0 ? r.Last.ToString("s", CultureInfo.InvariantCulture) : "").Append('\n');
            return sb.ToString();
        }

        /// <summary>Every web search as one CSV line.</summary>
        public static string SearchRecordsCsv(IEnumerable<Search> list)
        {
            var sb = new StringBuilder("time,service,ok,error,results,client,project\n");
            foreach (var x in list)
                sb.Append(x.Time.ToString("s", CultureInfo.InvariantCulture)).Append(',').Append(Csv(x.Provider)).Append(',').Append(x.Ok ? "true" : "false").Append(',')
                  .Append(Csv(x.Error)).Append(',').Append(x.Results?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',').Append(Csv(x.Client)).Append(',').Append(Csv(x.Solution)).Append('\n');
            return sb.ToString();
        }

        public static string FormatSearches(List<SearchRow> rows)
        {
            if (rows.Count == 0) return "Web searches (tc_docs): none in this range.\n";
            var sb = new StringBuilder("Web searches (tc_docs)\n  Service            Searches  Failed  This month\n");
            foreach (var r in rows)
                sb.Append("  ").Append(r.Provider.PadRight(18)).Append(r.Count.ToString(CultureInfo.InvariantCulture).PadLeft(9))
                  .Append(r.Failed.ToString(CultureInfo.InvariantCulture).PadLeft(8))
                  .Append((r.ThisMonth.ToString(CultureInfo.InvariantCulture) + (r.FreePerMonth > 0 ? " of " + r.FreePerMonth.Value.ToString(CultureInfo.InvariantCulture) + " free*" : "")).PadLeft(12)).Append('\n');
            if (rows.Any(r => r.FreePerMonth > 0)) sb.Append("  * free searches per month without guarantee - plans change, check the service's own page.\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ text, CSV
        /// <summary>An amount always with two decimals and thousands separators, so the column lines up ($1,234.50, $0.95).</summary>
        public static string Money(double v) => "$" + v.ToString("#,##0.00", CultureInfo.InvariantCulture);
        public static string Tok(long n) => n >= 1000000 ? (n / 1000000.0).ToString("0.0", CultureInfo.InvariantCulture) + "M"
                                          : n >= 10000 ? (n / 1000.0).ToString("0", CultureInfo.InvariantCulture) + "k"
                                          : n >= 1000 ? (n / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "k" : n.ToString(CultureInfo.InvariantCulture);
        public static string Pct(double? v) => v == null ? "–" : (v.Value * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        static string Csv(string s)
        {
            s = s ?? "";
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r', ';' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        static string Num(double? v, string f = "0.######") => v == null ? "" : v.Value.ToString(f, CultureInfo.InvariantCulture);

        /// <summary>The rows of a grouping as CSV (comma, invariant numbers) - for a spreadsheet or an invoice per customer project.</summary>
        public static string RowsCsv(List<Row> rows, string by)
        {
            var sb = new StringBuilder();
            sb.Append(by).Append(",project,answers,cost_usd,answers_with_cost,cost_per_answer_usd,tokens_in,tokens_out,cache_read,cache_write,cache_hit,seconds,good,bad,first,last\n");
            foreach (var r in rows)
                sb.Append(Csv(r.Label)).Append(',').Append(Csv(by == "question" || by == "conversation" ? r.Project : "")).Append(',')
                  .Append(r.Answers).Append(',').Append(Num(r.Cost)).Append(',').Append(r.WithCost).Append(',').Append(Num(r.CostPerAnswer)).Append(',')
                  .Append(r.In).Append(',').Append(r.Out).Append(',').Append(r.CacheRead).Append(',').Append(r.CacheWrite).Append(',')
                  .Append(Num(r.CacheHit, "0.####")).Append(',').Append(Num(r.Seconds, "0")).Append(',').Append(r.Up).Append(',').Append(r.Down).Append(',')
                  .Append(r.Answers > 0 ? r.First.ToString("s", CultureInfo.InvariantCulture) : "").Append(',')
                  .Append(r.Answers > 0 ? r.Last.ToString("s", CultureInfo.InvariantCulture) : "").Append('\n');
            return sb.ToString();
        }

        /// <summary>Every answer as one CSV line.</summary>
        public static string RecordsCsv(IEnumerable<Usage> list)
        {
            var sb = new StringBuilder("time,project,conversation,question,changeset,title,source,backend,model,effort,workflow,tokens_in,tokens_out,cache_read,cache_write,cost_usd,seconds,tools,fails,stopped,rating\n");
            foreach (var u in list)
                sb.Append(u.Time.ToString("s", CultureInfo.InvariantCulture)).Append(',').Append(Csv(u.Solution)).Append(',').Append(Csv(u.Conversation)).Append(',')
                  .Append(u.Question > 0 ? u.Question.ToString(CultureInfo.InvariantCulture) : "").Append(',').Append(Csv(u.Changeset)).Append(',').Append(Csv(u.Title)).Append(',')
                  .Append(Csv(u.Source)).Append(',').Append(Csv(u.Backend)).Append(',').Append(Csv(u.Model)).Append(',').Append(Csv(u.Effort)).Append(',').Append(Csv(u.Workflow)).Append(',')
                  .Append(u.In).Append(',').Append(u.Out).Append(',').Append(u.CacheRead).Append(',').Append(u.CacheWrite).Append(',').Append(Num(u.Cost)).Append(',')
                  .Append(Num(u.Seconds, "0")).Append(',').Append(u.Tools).Append(',').Append(u.Fails).Append(',').Append(u.Stopped ? "1" : "").Append(',').Append(u.Rating).Append('\n');
            return sb.ToString();
        }

        /// <summary>A text table for the console.</summary>
        public static string Format(List<Row> rows, Row total, string by, string heading, int max = 40)
        {
            var sb = new StringBuilder();
            sb.Append(heading).Append('\n');
            if (total.Answers == 0) { sb.Append("  No answers with token numbers in this range.\n"); return sb.ToString(); }
            var label = Groupings.FirstOrDefault(g => g[0] == by)?[1] ?? by;
            var shown = rows.Take(max).ToList();
            var w = Math.Min(60, Math.Max(label.Length, shown.Select(r => r.Label.Length).DefaultIfEmpty(5).Max()));
            string Cut(string s) => s.Length <= w ? s.PadRight(w) : s.Substring(0, w - 1) + "…";
            sb.Append("  ").Append(Cut(label)).Append("  Answers      Cost  Per answer    In+cache     Out  Cache hit  👍/👎\n");
            foreach (var r in shown.Concat(new[] { total }))
                sb.Append("  ").Append(Cut(r == total ? "Total" : r.Label)).Append(' ')
                  .Append(r.Answers.ToString(CultureInfo.InvariantCulture).PadLeft(8))
                  .Append((r.WithCost > 0 ? Money(r.Cost) : "–").PadLeft(10))
                  .Append((r.CostPerAnswer != null ? Money(r.CostPerAnswer.Value) : "–").PadLeft(12))
                  .Append(Tok(r.In + r.CacheRead + r.CacheWrite).PadLeft(12))
                  .Append(Tok(r.Out).PadLeft(8))
                  .Append(Pct(r.CacheHit).PadLeft(11))
                  .Append((r.Up + r.Down > 0 ? r.Up.ToString(CultureInfo.InvariantCulture) + "/" + r.Down.ToString(CultureInfo.InvariantCulture) : "–").PadLeft(7)).Append('\n');
            if (rows.Count > max) sb.Append("  … ").Append(rows.Count - max).Append(" more (--format csv lists all)\n");
            sb.Append("  Cost: as the backend reports it (Claude Code: API price of the tokens - with a Pro/Max subscription not what was paid).\n");
            return sb.ToString();
        }
    }
}
