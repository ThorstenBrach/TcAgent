// The conversations of the TcAgent Chat, kept per TwinCAT solution - LOCAL only, never in Git (docs/USER_GUIDE.md, "Chat
// history"):
//
//   %LOCALAPPDATA%\TcAgent\chats\<solution>-<hash>\solution.json                  the solution folder of the conversations
//   %LOCALAPPDATA%\TcAgent\chats\<solution>-<hash>\<yyyyMMdd-HHmmss>-<id>.jsonl   one conversation, one event per line
//
// <hash>: 8 hex digits of the full solution folder, so two checkouts with the same solution name do not mix.
// An event is one JSON object: {"t":"2026-11-11T17:42:03","type":"question","text":"..."}. Types:
//   start {backend}   question {text, where, attachments[]}   answer {text, seconds, tools}   tool {name, ok, result}
//   plan {items[{text, status}]}   card {question, answer}   stopped {}   session {id}
//   knowledge {loaded} = the skills and lessons a question loaded, "skills/<name>=<fingerprint>;lessons/<id>=" (internal#603)
//   added {text} = a message sent while the agent still worked, at the time it read it (internal#681)
//   title {text} = the name the user gave the conversation (the last one counts, empty: none again, internal#570)
//   question {turn} = the id of the question; deleted {turn} = the user deleted that question and its answer in the chat
//   (#579): Load leaves out everything from that question up to the next one
// Only names and first lines of tool results are kept, no attachment contents.
//
// The chat window writes (vsbridge links this file, .NET Framework), tc_chat_history reads (TcAgent server, .NET 8) - so this
// file has no dependencies besides the JSON of each framework. Pure file logic: the unit tests link it.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent
{
    public static class ChatHistory
    {
        public const int KeepDays = 90, KeepPerProject = 50;
        /// <summary>A conversation without an event for this long is finished; the next question starts a new one.</summary>
        public static readonly TimeSpan IdleLimit = TimeSpan.FromHours(8);
        public const string NoSolution = "_no-solution";

        public static string RootOverride;      // tests
        public static string Root => RootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "chats");

        static readonly object writeLock = new object();

        // ------------------------------------------------------------------ the folder of a solution
        /// <summary>The name of a project: the solution file if there is exactly one, otherwise the folder.</summary>
        public static string ProjectName(string solutionDir)
        {
            if (string.IsNullOrEmpty(solutionDir)) return null;
            try { var s = Directory.GetFiles(solutionDir, "*.sln"); if (s.Length == 1) return Path.GetFileNameWithoutExtension(s[0]); } catch { }
            return Path.GetFileName(solutionDir.TrimEnd('\\', '/'));
        }

        public static string Key(string solutionDir)
        {
            if (string.IsNullOrWhiteSpace(solutionDir)) return null;
            string full;
            try { full = Path.GetFullPath(solutionDir.Trim()); } catch { full = solutionDir.Trim(); }
            return full.TrimEnd('\\', '/').ToLowerInvariant();
        }

        public static string FolderFor(string solutionDir)
        {
            var key = Key(solutionDir);
            if (key == null) return Path.Combine(Root, NoSolution);
            byte[] hash;
            using (var sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
            var name = Regex.Replace(ProjectName(solutionDir) ?? "solution", @"[^\w.-]+", "_");
            if (name.Length > 40) name = name.Substring(0, 40);
            return Path.Combine(Root, name + "-" + string.Concat(hash.Take(4).Select(b => b.ToString("x2"))));
        }

        // ------------------------------------------------------------------ writing
        /// <summary>A new conversation file (created with its first event).</summary>
        public static string NewFile(string solutionDir, DateTime now)
        {
            var folder = FolderFor(solutionDir);
            Directory.CreateDirectory(folder);
            var info = Path.Combine(folder, "solution.json");
            if (!string.IsNullOrEmpty(solutionDir) && !File.Exists(info))
                try { File.WriteAllText(info, ToJson(new Dictionary<string, object> { ["solutionDir"] = solutionDir, ["name"] = ProjectName(solutionDir) }), new UTF8Encoding(false)); } catch { }
            var id = Guid.NewGuid().ToString("N").Substring(0, 4);
            return Path.Combine(folder, now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + id + ".jsonl");
        }

        /// <summary>One event at the end of the conversation file. Never throws: the chat goes on without its history.</summary>
        public static bool Append(string file, string type, Dictionary<string, object> data = null, DateTime? time = null)
        {
            if (string.IsNullOrEmpty(file)) return false;
            var e = new Dictionary<string, object> { ["t"] = (time ?? DateTime.Now).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), ["type"] = type };
            if (data != null) foreach (var kv in data) if (kv.Value != null) e[kv.Key] = kv.Value;
            try
            {
                var line = ToJson(e).Replace("\r", "").Replace("\n", "\\n") + "\n";
                lock (writeLock)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.AppendAllText(file, line, new UTF8Encoding(false));
                }
                return true;
            }
            catch { return false; }
        }

        public const int NameLength = 80;

        /// <summary>A name in one line, at most NameLength characters; null when nothing is left.</summary>
        public static string CleanName(string name)
        {
            var s = Regex.Replace(name ?? "", @"\s+", " ").Trim();
            if (s.Length > NameLength) s = s.Substring(0, char.IsHighSurrogate(s[NameLength - 1]) ? NameLength - 1 : NameLength).TrimEnd();
            return s.Length == 0 ? null : s;
        }

        /// <summary>Gives a saved conversation a name; an empty one takes it away again (the first question is shown).
        /// False when the file is gone or cannot be written.</summary>
        public static bool Rename(string file, string name) =>
            !string.IsNullOrEmpty(file) && File.Exists(file) && Append(file, "title", new Dictionary<string, object> { ["text"] = CleanName(name) ?? "" });

        /// <summary>Removes conversations older than <paramref name="days"/> and all but the newest <paramref name="max"/> of
        /// the project; the conversation in use stays. Returns the number removed.</summary>
        public static int Prune(string solutionDir, int days = KeepDays, int max = KeepPerProject, string keep = null, DateTime? now = null)
        {
            var n = 0;
            var files = Files(solutionDir);
            var limit = (now ?? DateTime.Now) - TimeSpan.FromDays(Math.Max(1, days));
            for (int i = 0; i < files.Count; i++)
            {
                var f = files[i];
                if (keep != null && string.Equals(Path.GetFullPath(f), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase)) continue;
                if (i < max && LastWrite(f) >= limit) continue;
                try { File.Delete(f); n++; } catch { }
            }
            return n;
        }

        /// <summary>Deletes every conversation of the project. Returns the number deleted.</summary>
        public static int DeleteProject(string solutionDir)
        {
            var folder = FolderFor(solutionDir);
            if (!Directory.Exists(folder)) return 0;
            var n = Directory.GetFiles(folder, "*.jsonl").Length;
            try { Directory.Delete(folder, true); } catch { }
            return n;
        }

        /// <summary>A question with a message that was added while the agent worked on it (TcAgent-internal#681).</summary>
        public static string WithAdded(string question, string added) => question + "\n\n+ " + added;

        // ------------------------------------------------------------------ reading
        public sealed class Entry
        {
            public DateTime Time;
            public string Type;
            public Dictionary<string, object> Data;
            public string S(string key) => Data != null && Data.TryGetValue(key, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
        }

        public sealed class PlanItem
        {
            public string Text, Status;
            public bool Open => !string.Equals(Status, "completed", StringComparison.OrdinalIgnoreCase);
        }

        public sealed class Conversation
        {
            public string File;
            public List<Entry> Entries = new List<Entry>();
            public DateTime Started => Entries.Count > 0 ? Entries[0].Time : DateTime.MinValue;
            public DateTime Last => Entries.Count > 0 ? Entries[Entries.Count - 1].Time : DateTime.MinValue;
            public string Backend => Entries.LastOrDefault(e => e.Type == "start")?.S("backend");
            public List<Entry> Questions => Entries.Where(e => e.Type == "question").ToList();
            /// <summary>The name the user gave it, null: none (Rename).</summary>
            public string Name;
            /// <summary>What a list shows: the name, otherwise the first question.</summary>
            public string Title => Name ?? FirstQuestion;
            public string FirstQuestion => Short(Questions.FirstOrDefault()?.S("text"), 80) ?? "(no question)";
            public string SessionId => Entries.LastOrDefault(e => e.Type == "session")?.S("id");

            /// <summary>The skills and lessons the agent has loaded in this conversation, with the fingerprint of the text (null: not known).</summary>
            public Dictionary<string, string> Loaded()
            {
                var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var part in Entries.Where(e => e.Type == "knowledge").SelectMany(e => (e.S("loaded") ?? "").Split(';')))
                {
                    var at = part.IndexOf('=');
                    if (at > 0) r[part.Substring(0, at)] = at + 1 < part.Length ? part.Substring(at + 1) : null;
                }
                return r;
            }

            /// <summary>Question and answer pairs, in order (a question without an answer has null). What was added while the
            /// agent worked belongs to the question.</summary>
            public List<KeyValuePair<string, string>> Pairs()
            {
                var list = new List<KeyValuePair<string, string>>();
                foreach (var e in Entries)
                {
                    if (e.Type == "question") list.Add(new KeyValuePair<string, string>(e.S("text") ?? "", null));
                    else if (e.Type == "added" && list.Count > 0 && list[list.Count - 1].Value == null)
                        list[list.Count - 1] = new KeyValuePair<string, string>(WithAdded(list[list.Count - 1].Key, e.S("text")), null);
                    else if (e.Type == "answer" && list.Count > 0 && list[list.Count - 1].Value == null)
                        list[list.Count - 1] = new KeyValuePair<string, string>(list[list.Count - 1].Key, e.S("text") ?? "");
                }
                return list;
            }

            /// <summary>The newest plan (task list) of the agent.</summary>
            public List<PlanItem> Plan()
            {
                var p = Entries.LastOrDefault(e => e.Type == "plan");
                if (p == null || !(p.Data.TryGetValue("items", out var items) && items is IEnumerable list) || items is string) return new List<PlanItem>();
                return list.OfType<object>().Select(o => o as IDictionary<string, object>).Where(d => d != null)
                           .Select(d => new PlanItem { Text = d.TryGetValue("text", out var t) ? Convert.ToString(t) : "", Status = d.TryGetValue("status", out var s) ? Convert.ToString(s) : "" })
                           .Where(i => !string.IsNullOrWhiteSpace(i.Text)).ToList();
            }

            /// <summary>The last question was stopped by the user or got no answer.</summary>
            public bool Unfinished
            {
                get
                {
                    var last = Entries.LastOrDefault(e => e.Type == "question" || e.Type == "answer" || e.Type == "stopped");
                    return last != null && last.Type != "answer";
                }
            }
        }

        /// <summary>The cost per question from total_cost_usd, which counts up over the agent's session - also when a saved
        /// conversation continues it (--resume). The last total is saved with the conversation; in one saved without it the first
        /// result only gives the total to go on from, that question has no cost of its own (TcAgent-internal#602).</summary>
        public sealed class SessionCost
        {
            public const string Key = "costTotal";
            /// <summary>The last total of the session, null when it is not known.</summary>
            public double? Total { get; private set; } = 0;

            public void Reset() => Total = 0;

            /// <summary>A process of the agent started: only a continued session keeps its total.</summary>
            public void Started(bool resumed) { if (!resumed) Total = 0; }

            /// <param name="before">The last known total of an agent session before a time, from the other conversations of the
            /// project (SessionTotals): a session continued from another conversation starts with its total there, not at 0.</param>
            public void Restore(Conversation c, Func<string, DateTime, double?> before = null)
            {
                Total = 0;
                foreach (var e in c.Entries)
                {
                    if (e.Type == "session") Total = before?.Invoke(e.S("id"), e.Time) ?? 0;     // a new session counts from 0
                    else if (e.Type == "tokens")
                        Total = double.TryParse(e.S(Key), NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : (double?)null;
                }
            }

            /// <summary>The share of the question that ended with this total, null when it cannot be told.</summary>
            public double? Next(double total)
            {
                var own = Total == null ? (double?)null : total >= Total ? total - Total : total;
                Total = total;
                return own;
            }
        }

        /// <summary>The totals (costTotal) of the agent sessions in saved conversations: a session can go on in another
        /// conversation (--resume), and Claude Code's total_cost_usd then still counts the cost of the session before (#620).</summary>
        public sealed class SessionTotals
        {
            readonly Dictionary<string, List<KeyValuePair<DateTime, double>>> totals = new Dictionary<string, List<KeyValuePair<DateTime, double>>>(StringComparer.Ordinal);

            public SessionTotals Add(Conversation c)
            {
                string session = null;
                foreach (var e in c.Entries)
                    if (e.Type == "session") session = e.S("id");
                    else if (e.Type == "tokens" && session != null
                             && double.TryParse(e.S(SessionCost.Key), NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                    {
                        if (!totals.TryGetValue(session, out var l)) totals[session] = l = new List<KeyValuePair<DateTime, double>>();
                        l.Add(new KeyValuePair<DateTime, double>(e.Time, t));
                    }
                return this;
            }

            /// <summary>The newest total of a session strictly before a time, null if none is known.</summary>
            public double? Before(string session, DateTime time)
            {
                if (session == null || !totals.TryGetValue(session, out var l)) return null;
                var best = l.Where(x => x.Key < time).OrderBy(x => x.Key).LastOrDefault();
                return best.Key == default(DateTime) ? (double?)null : best.Value;
            }
        }

        /// <summary>Corrects the cost of the "tokens" lines of a conversation in memory (the file stays as it is) where the
        /// cost of the agent session before was counted to the first answer of a continued session (#620):
        /// <list type="bullet">
        /// <item>a line with the session total (costTotal): its cost is the total minus the session's last total before it -
        /// also from another conversation that ran the same session;</item>
        /// <item>an older line without it: a cost at least as large as everything the session cost in this conversation so far,
        /// after a pause of 10 minutes or more (the agent was started again and continued the session), is that sum plus its own.</item>
        /// </list>
        /// The old value stays in "costWas". Returns the number of corrected lines.</summary>
        public static int RepairCosts(Conversation c, SessionTotals totals)
        {
            var n = 0;
            string session = null; double sum = 0; DateTime? last = null;
            foreach (var e in c.Entries)
            {
                if (e.Type == "session") { session = e.S("id"); sum = 0; continue; }
                if (e.Type != "tokens" || e.Data == null) continue;
                if (!double.TryParse(e.S("cost"), NumberStyles.Float, CultureInfo.InvariantCulture, out var cost)) { last = e.Time; continue; }
                var own = cost;
                if (e.Data.ContainsKey("costWas"))      // corrected before (the same conversation in memory): only count on
                {
                    sum = double.TryParse(e.S(SessionCost.Key), NumberStyles.Float, CultureInfo.InvariantCulture, out var known) ? known : sum + cost;
                    last = e.Time;
                    continue;
                }
                if (double.TryParse(e.S(SessionCost.Key), NumberStyles.Float, CultureInfo.InvariantCulture, out var total))
                {
                    if (totals?.Before(session, e.Time) is double before && total >= before - 1e-9 && cost > total - before + 0.0005) own = total - before;
                    sum = total;
                }
                else
                {
                    if (sum > 0.0005 && cost >= sum - 1e-9 && last != null && (e.Time - last.Value).TotalMinutes >= 10) own = cost - sum;
                    sum += own;
                }
                last = e.Time;
                if (Math.Abs(own - cost) < 1e-9) continue;
                if (!e.Data.ContainsKey("costWas")) e.Data["costWas"] = cost;
                e.Data["cost"] = Math.Round(own, 6);
                n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ the list of the chat (internal#570)
        /// <summary>What a list needs to know of a conversation.</summary>
        public sealed class Overview
        {
            public string File, Name, Title, FirstQuestion, Backend;
            public DateTime Started, Last;
            public int Questions;
            /// <summary>Name and questions in small letters, for the search.</summary>
            public string Text;
            /// <summary>Tokens and cost of the whole conversation.</summary>
            public UsageStats.Row Sum;
            /// <summary>The last reported fill of the context window and its size in tokens, null: not reported.</summary>
            public long? Context, Window;
            /// <summary>The share of the context window in use (0..1), null when it is not known.</summary>
            public double? Fill => Context != null && Window > 0 ? Math.Min(1.0, (double)Context.Value / Window.Value) : (double?)null;
        }

        /// <summary>The conversations of a project for a list, the last used first. A file is read again only when it changed; of
        /// the others just the lines with tokens stay in memory.</summary>
        public sealed class OverviewCache
        {
            sealed class Item { public DateTime Stamp; public long Length; public Overview View; public Conversation Tokens; }
            Dictionary<string, Item> items = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            /// <summary>The number of files the last Read had to load (tests).</summary>
            public int Loaded { get; private set; }

            public List<Overview> Read(string solutionDir)
            {
                lock (this)
                {
                    var now = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
                    Loaded = 0;
                    foreach (var f in Files(solutionDir))
                    {
                        FileInfo info;
                        try { info = new FileInfo(f); if (!info.Exists) continue; } catch { continue; }
                        if (items.TryGetValue(f, out var it) && it.Stamp == info.LastWriteTimeUtc && it.Length == info.Length) { now[f] = it; continue; }
                        it = new Item { Stamp = info.LastWriteTimeUtc, Length = info.Length };      // before reading: a line added meanwhile is found the next time
                        var c = Load(f);
                        Loaded++;
                        var questions = c.Questions;
                        it.View = new Overview { File = f, Name = c.Name, Title = c.Title, FirstQuestion = c.FirstQuestion, Backend = c.Backend, Started = c.Started, Last = c.Last, Questions = questions.Count,
                                                 Text = (c.Name + "\n" + string.Join("\n", questions.Select(q => q.S("text")))).ToLowerInvariant() };
                        it.Tokens = new Conversation { File = f, Entries = c.Entries.Where(e => e.Type == "session" || e.Type == "tokens").ToList() };
                        long? Last(string key) => it.Tokens.Entries.Select(e => long.TryParse(e.S(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : (long?)null).LastOrDefault(n => n != null);
                        it.View.Context = Last("context"); it.View.Window = Last("window");
                        foreach (var e in it.Tokens.Entries) e.Data.Remove("tools");
                        now[f] = it;
                    }
                    items = now;
                    // a session continued from another conversation counts only its own share (#620)
                    var totals = new SessionTotals();
                    foreach (var i in now.Values) totals.Add(i.Tokens);
                    foreach (var i in now.Values) { RepairCosts(i.Tokens, totals); i.View.Sum = UsageStats.OfConversation(i.Tokens); }
                    return now.Values.Select(i => i.View).Where(v => v.Questions > 0).OrderByDescending(v => v.Last).ThenByDescending(v => v.File, StringComparer.Ordinal).ToList();
                }
            }
        }

        /// <summary>The group of a conversation in the list, by its last use.</summary>
        public static string LastUse(DateTime last, DateTime now) =>
            last.Date >= now.Date ? "Today" : last.Date == now.Date.AddDays(-1) ? "Yesterday" : last.Date > now.Date.AddDays(-7) ? "Last 7 days" : "Older";

        /// <summary>The conversation files of a project, newest first.</summary>
        public static List<string> Files(string solutionDir)
        {
            var folder = FolderFor(solutionDir);
            if (!Directory.Exists(folder)) return new List<string>();
            return Directory.GetFiles(folder, "*.jsonl").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToList();
        }

        /// <summary>The file of a conversation by its id (the file name without extension), in whatever project; null if it is gone.</summary>
        public static string FileOf(string id)
        {
            if (string.IsNullOrEmpty(id) || !Regex.IsMatch(id, @"^[\w-]{1,80}$") || !Directory.Exists(Root)) return null;
            return Directory.EnumerateDirectories(Root).Select(d => Path.Combine(d, id + ".jsonl")).FirstOrDefault(File.Exists);
        }

        /// <summary>One question and its answer as text (the rated answer of the Ratings tab, TcAgent-internal#597), null if it is gone.</summary>
        public static string TurnText(string conversation, string turn)
        {
            var f = FileOf(conversation);
            if (f == null || string.IsNullOrEmpty(turn)) return null;
            var entries = Load(f).Entries;
            var at = entries.FindIndex(e => e.Type == "question" && e.S("turn") == turn);
            if (at < 0) return null;
            var answer = entries.Skip(at + 1).TakeWhile(e => e.Type != "question").Where(e => e.Type == "answer").Select(e => e.S("text")).ToList();
            var question = entries.Skip(at + 1).TakeWhile(e => e.Type != "question").Where(e => e.Type == "added").Aggregate(entries[at].S("text"), (q, e) => WithAdded(q, e.S("text")));
            return "Question\n" + question + "\n\nAnswer\n" + (answer.Count == 0 ? "(no answer saved)" : string.Join("\n\n", answer));
        }

        /// <summary>The arguments for explorer.exe that show the folder of the conversations: the file marked when it exists,
        /// otherwise the folder itself; null when the folder does not exist (nothing is created).</summary>
        public static string ExplorerArgs(string folder, string selectedFile)
        {
            if (!string.IsNullOrEmpty(selectedFile) && File.Exists(selectedFile)) return "/select,\"" + selectedFile + "\"";
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) return "\"" + folder + "\"";
            return null;
        }

        static DateTime LastWrite(string f) { try { return File.GetLastWriteTime(f); } catch { return DateTime.MinValue; } }

        public static Conversation Load(string file)
        {
            var c = new Conversation { File = file };
            string[] lines;
            try { lines = File.ReadAllLines(file, Encoding.UTF8); } catch { return c; }
            foreach (var line in lines)
            {
                if (line.Trim().Length == 0) continue;
                Dictionary<string, object> d;
                try { d = FromJson(line); } catch { continue; }      // a line cut off by a crash
                if (d == null) continue;
                var e = new Entry { Data = d, Type = d.TryGetValue("type", out var ty) ? Convert.ToString(ty) : "" };
                DateTime.TryParse(d.TryGetValue("t", out var t) ? Convert.ToString(t) : "", CultureInfo.InvariantCulture, DateTimeStyles.None, out e.Time);
                c.Entries.Add(e);
            }
            // the name is no event of the conversation: it must not change its end (Last), nor go with a deleted question
            c.Name = CleanName(c.Entries.LastOrDefault(e => e.Type == "title")?.S("text"));
            c.Entries.RemoveAll(e => e.Type == "title");
            RemoveDeleted(c.Entries);
            return c;
        }

        /// <summary>Leaves out the questions deleted in the chat ("deleted" {turn}) with everything up to the next question.</summary>
        public static void RemoveDeleted(List<Entry> entries)
        {
            var gone = new HashSet<string>(entries.Where(e => e.Type == "deleted").Select(e => e.S("turn")).Where(t => !string.IsNullOrEmpty(t)), StringComparer.Ordinal);
            entries.RemoveAll(e => e.Type == "deleted");
            if (gone.Count == 0) return;
            var skip = false;
            entries.RemoveAll(e =>
            {
                if (e.Type == "question") skip = gone.Contains(e.S("turn") ?? "");
                return skip;
            });
        }

        /// <summary>The newest conversation of the project that has a question, or null.</summary>
        public static Conversation Latest(string solutionDir)
        {
            foreach (var f in Files(solutionDir))
            {
                var c = Load(f);
                if (c.Questions.Count > 0) return c;
            }
            return null;
        }

        // ------------------------------------------------------------------ text for the agent
        /// <summary>The short handover for the first question after the project was opened again: when, what was asked,
        /// the open tasks of the agent's plan, whether it was stopped. About 2000 characters at most.</summary>
        public static string Handover(Conversation c, int maxChars = 2000)
        {
            if (c == null || c.Questions.Count == 0) return null;
            var sb = new StringBuilder();
            var qs = c.Questions;
            sb.Append($"{c.Started:yyyy-MM-dd HH:mm} to {c.Last:HH:mm}").Append(c.Backend != null ? " with " + c.Backend : "")
              .Append($", {qs.Count} question{(qs.Count == 1 ? "" : "s")}.\n");
            sb.Append("Questions (oldest first):\n");
            foreach (var q in qs.Skip(Math.Max(0, qs.Count - 8))) sb.Append("- ").Append(Short(q.S("text"), 160)).Append('\n');
            var answer = c.Entries.LastOrDefault(e => e.Type == "answer")?.S("text");
            if (!string.IsNullOrWhiteSpace(answer)) sb.Append("Last answer (shortened): ").Append(Short(answer, 500)).Append('\n');
            var open = c.Plan().Where(i => i.Open).ToList();
            if (open.Count > 0)
            {
                sb.Append("Open tasks of your plan then:\n");
                foreach (var i in open.Take(10)) sb.Append("- [").Append(i.Status).Append("] ").Append(Short(i.Text, 140)).Append('\n');
            }
            if (c.Unfinished) sb.Append("The last question was stopped or got no answer.\n");
            var text = sb.ToString();
            if (text.Length > maxChars) text = text.Substring(0, maxChars) + "...\n";
            return text + "The project may have changed since then (other people, Git) - check open tasks against the current state before you continue. " +
                          "Details: tcagent tool tc_chat_history (action=read; list, search).";
        }

        /// <summary>The conversations of the project, newest first, one line each.</summary>
        public static string ListText(string solutionDir, int max = 20)
        {
            var files = Files(solutionDir);
            if (files.Count == 0) return "No saved chat conversations for this project (folder " + FolderFor(solutionDir) + ").";
            var sb = new StringBuilder($"{files.Count} conversation(s), newest first:\n");
            foreach (var f in files.Take(max))
            {
                var c = Load(f);
                var open = c.Plan().Count(i => i.Open);
                sb.Append($"  {Path.GetFileNameWithoutExtension(f)}  {c.Started:yyyy-MM-dd HH:mm}  {c.Questions.Count} question(s)")
                  .Append(open > 0 ? $", {open} open task(s)" : "").Append(c.Unfinished ? ", stopped" : "").Append("  ").Append(c.Title).Append('\n');
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>A conversation as text: questions, answers (shortened unless full), tool calls in one line, the plan.</summary>
        public static string Format(Conversation c, bool full = false)
        {
            if (c == null || c.Entries.Count == 0) return "Conversation not found or empty.";
            var sb = new StringBuilder();
            sb.Append($"Conversation {Path.GetFileNameWithoutExtension(c.File)}{(c.Name != null ? " \"" + c.Name + "\"" : "")}, {c.Started:yyyy-MM-dd HH:mm} to {c.Last:yyyy-MM-dd HH:mm}")
              .Append(c.Backend != null ? ", " + c.Backend : "").Append("\n\n");
            var tools = new List<string>();
            void FlushTools() { if (tools.Count > 0) { sb.Append("  (tools: ").Append(string.Join(", ", tools)).Append(")\n"); tools.Clear(); } }
            foreach (var e in c.Entries)
                switch (e.Type)
                {
                    case "question":
                        FlushTools();
                        sb.Append($"[{e.Time:HH:mm}] User: ").Append(e.S("text")).Append(e.S("where") != null ? "  (" + e.S("where") + ")" : "").Append('\n');
                        break;
                    case "added": FlushTools(); sb.Append($"[{e.Time:HH:mm}] User (added while the agent worked): ").Append(e.S("text")).Append('\n'); break;
                    case "answer":
                        FlushTools();
                        var a = e.S("text") ?? "";
                        sb.Append($"[{e.Time:HH:mm}] Agent: ").Append(full ? a : Short(a, 1200)).Append("\n\n");
                        break;
                    case "tool": tools.Add((e.S("ok") == "False" ? "✗ " : "") + e.S("name")); break;
                    case "card": FlushTools(); sb.Append("  Asked: ").Append(Short(e.S("question"), 200)).Append(" -> ").Append(Short(e.S("answer") ?? "(no answer)", 200)).Append('\n'); break;
                    case "stopped": FlushTools(); sb.Append("  (stopped by the user)\n"); break;
                }
            FlushTools();
            var plan = c.Plan();
            if (plan.Count > 0)
            {
                sb.Append("\nPlan of the agent at the end:\n");
                foreach (var i in plan) sb.Append("- [").Append(i.Status).Append("] ").Append(i.Text).Append('\n');
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>Questions and answers of the project's conversations that contain all words of the query.</summary>
        public static string Search(string solutionDir, string query, int max = 10)
        {
            var words = (query ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()).ToArray();
            if (words.Length == 0) return "query: one or more words.";
            var hits = new List<string>();
            foreach (var f in Files(solutionDir))
            {
                var c = Load(f);
                if (c.Name != null && words.All(c.Name.ToLowerInvariant().Contains)) hits.Add($"{Path.GetFileNameWithoutExtension(f)}  {c.Started:yyyy-MM-dd HH:mm}  Name: {c.Name}");
                if (hits.Count >= max) break;
                foreach (var e in c.Entries.Where(x => x.Type == "question" || x.Type == "added" || x.Type == "answer"))
                {
                    var text = e.S("text") ?? "";
                    var low = text.ToLowerInvariant();
                    if (!words.All(low.Contains)) continue;
                    var at = Math.Max(0, low.IndexOf(words[0], StringComparison.Ordinal) - 80);
                    hits.Add($"{Path.GetFileNameWithoutExtension(f)}  {e.Time:yyyy-MM-dd HH:mm}  {(e.Type == "answer" ? "Agent" : "User")}: " +
                             (at > 0 ? "..." : "") + Short(text.Substring(at), 240));
                    if (hits.Count >= max) break;
                }
                if (hits.Count >= max) break;
            }
            return hits.Count == 0 ? "No match in the saved conversations of this project." : string.Join("\n", hits);
        }

        /// <summary>The conversation file of an id ("20261111-174203-a1b2", its start, or "latest").</summary>
        public static string Find(string solutionDir, string id)
        {
            var files = Files(solutionDir);
            if (string.IsNullOrWhiteSpace(id) || id.Trim().Equals("latest", StringComparison.OrdinalIgnoreCase))
                return files.FirstOrDefault(f => Load(f).Questions.Count > 0) ?? files.FirstOrDefault();
            id = id.Trim();
            return files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(id, StringComparison.OrdinalIgnoreCase))
                ?? files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).StartsWith(id, StringComparison.OrdinalIgnoreCase));
        }

        public static string Short(string s, int n)
        {
            if (s == null) return null;
            s = Regex.Replace(s.Replace("\r", ""), @"\s*\n\s*", " ").Trim();
            return s.Length <= n ? s : s.Substring(0, n) + "...";
        }

        // ------------------------------------------------------------------ JSON of each framework
        // Values come back as string, bool, double/int/decimal, Dictionary<string, object> and a list (IEnumerable).
#if !NET5_0_OR_GREATER     // .NET Framework: the extension (also built with csc by vsbridge\build.ps1, without symbols)
        static System.Web.Script.Serialization.JavaScriptSerializer Js() => new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static string ToJson(object o) => Js().Serialize(o);
        public static Dictionary<string, object> FromJson(string s) => Js().Deserialize<Dictionary<string, object>>(s);
#else
        static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        public static string ToJson(object o) => System.Text.Json.JsonSerializer.Serialize(o, JsonOptions);
        public static Dictionary<string, object> FromJson(string s)
        {
            using (var doc = System.Text.Json.JsonDocument.Parse(s)) return Value(doc.RootElement) as Dictionary<string, object>;
        }

        static object Value(System.Text.Json.JsonElement e)
        {
            switch (e.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Object: return e.EnumerateObject().ToDictionary(p => p.Name, p => Value(p.Value));
                case System.Text.Json.JsonValueKind.Array: return e.EnumerateArray().Select(Value).ToList();
                case System.Text.Json.JsonValueKind.String: return e.GetString();
                case System.Text.Json.JsonValueKind.Number: return e.TryGetInt64(out var l) ? l : (object)e.GetDouble();
                case System.Text.Json.JsonValueKind.True: return true;
                case System.Text.Json.JsonValueKind.False: return false;
                default: return null;
            }
        }
#endif
    }
}
