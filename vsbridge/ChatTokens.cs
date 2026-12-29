// TcAgent Chat - token usage and context window fill (internal#468), and the token profile as a preview (internal#467).
//
// The input row shows a small ring with the context fill in percent; its tooltip has the tokens of the last question and of
// the conversation, a click opens the details (per question, the tools with the largest results, cost).
// Sources - only what the backend reports, nothing is estimated:
//   Claude Code    stream-json: "usage" of each assistant message (context = input + cache read + cache write of the last
//                  model call), the "result" message per question (usage, total_cost_usd, modelUsage.<model>.contextWindow)
//   ACP            usage_update {used, size} (context), the session/prompt answer "usage" {inputTokens, outputTokens, ...}
//   others         "not reported"
// Tool results: their size in characters as TcAgent's chat receives them (about 4 characters per token).
// The token profile (lean / balanced / max quality) is only a preview here: shown, greyed out, without any effect.
// Saved with the conversation: after each question a line "tokens" (in, out, cache, cost, context, tool sizes) goes into its
// .jsonl (ChatRecord.cs); a conversation shown again brings its statistics back, the ring the last known fill.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        sealed class TokenTurn
        {
            public int Number; public string Question;
            public long? In, Out, CacheRead, CacheWrite;         // null: not reported
            public double? Cost;
            public string Models;                                // the models the backend names in its result (Claude Code: modelUsage), for the usage statistics (#620)
            public readonly List<KeyValuePair<string, int>> Tools = new List<KeyValuePair<string, int>>();   // tool, result characters
            public readonly List<UsageStats.ToolCall> Calls = new List<UsageStats.ToolCall>();             // every call, measured (#687)
        }

        readonly object tokenLock = new object();
        readonly List<TokenTurn> tokenTurns = new List<TokenTurn>();
        long? contextUsed, contextSize;                          // the last known fill of the context window
        bool tokensReported;                                     // the backend reported anything at all in this conversation
        readonly TcAgent.ChatHistory.SessionCost sessionCost = new TcAgent.ChatHistory.SessionCost();   // total_cost_usd of the Claude session -> cost per question (#602)

        readonly Button tokenButton = new Button { Visibility = Visibility.Collapsed };
        readonly Path tokenArc = new Path { StrokeThickness = 2.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        readonly TextBlock tokenText = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        readonly ChatPicker profileBox = new ChatPicker(110, ChatIcons.Coins(), "Token profile");

        static readonly Brush WarnFill = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0x8A, 0x1E))), FullFill = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0x31, 0x2B)));

        /// <summary>The ring with the percentage and the greyed-out token profile, for the input row (ChatView.cs).</summary>
        void InitTokens()
        {
            tokenButton.Template = TcUnitControl.FlatButton;
            tokenButton.Focusable = false;
            tokenButton.Padding = new Thickness(5, 2, 5, 2);
            tokenButton.Margin = new Thickness(0, 0, 2, 0);
            tokenButton.VerticalAlignment = VerticalAlignment.Center;
            var track = new Ellipse { Width = 14, Height = 14, StrokeThickness = 2.2, Opacity = 0.25 };
            track.SetResourceReference(Shape.StrokeProperty, EnvironmentColors.ToolWindowTextBrushKey);
            tokenArc.SetResourceReference(Shape.StrokeProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var ring = new Grid { Width = 14, Height = 14 };
            ring.Children.Add(track); ring.Children.Add(tokenArc);
            tokenText.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(ring); sp.Children.Add(tokenText);
            tokenButton.Content = sp;
            tokenButton.Click += (s, e) => ShowTokens();
            // right-click: compact the conversation (#599); the item is greyed where the backend or the moment does not allow it
            var menu = new ContextMenu();
            var compactItem = new MenuItem { Header = "Compact conversation" };
            compactItem.Click += (s, e) => CompactConversation();
            var details = new MenuItem { Header = "Details …" };
            details.Click += (s, e) => ShowTokens();
            var usage = new MenuItem { Header = "Usage and cost …", ToolTip = "Tokens and cost over time, per project, per model and per question", Icon = CatalogIcon(545) };     // ColumnChart
            usage.Click += (s, e) => ShowUsage();
            menu.Items.Add(compactItem); menu.Items.Add(details); menu.Items.Add(usage);
            menu.Opened += (s, e) =>
            {
                var why = CompactBlocked();
                compactItem.IsEnabled = why == null;
                compactItem.ToolTip = why;
                ToolTipService.SetShowOnDisabled(compactItem, true);
            };
            tokenButton.ContextMenu = menu;

            // token profile: a preview of a coming setting - visible, greyed out, without any effect
            profileBox.Set(new List<PickOption>
            {
                new PickOption { Value = "lean", Name = "Lean" }, new PickOption { Value = "balanced", Name = "Balanced" }, new PickOption { Value = "max-quality", Name = "Max quality" },
            }, "balanced", "Preview, not active yet: lean, balanced or max quality. It has no effect in this version.", "Token profile");
            profileBox.IsEnabled = false;
            ToolTipService.SetShowOnDisabled(profileBox, true);
            UpdateTokens();
        }

        // ------------------------------------------------------------------ collecting (reader threads)
        void TokensTurnStart(string question)
        {
            lock (tokenLock) tokenTurns.Add(new TokenTurn { Number = tokenTurns.Count + 1, Question = question });
        }

        TokenTurn CurrentTokens() => tokenTurns.Count > 0 ? tokenTurns[tokenTurns.Count - 1] : null;

        void TokensClear()
        {
            lock (tokenLock) { tokenTurns.Clear(); contextUsed = contextSize = null; tokensReported = false; sessionCost.Reset(); compactBefore = null; }
            Dispatcher.BeginInvoke(new Action(UpdateTokens));
        }

        static long? L(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out var v) || v == null) return null;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return null; }
        }

        /// <summary>Claude Code: an assistant message - its usage is the context of this model call.</summary>
        void TokensClaudeAssistant(Dictionary<string, object> message)
        {
            if (!(message.TryGetValue("usage", out var u) && u is Dictionary<string, object> us)) return;
            var ctx = (L(us, "input_tokens") ?? 0) + (L(us, "cache_read_input_tokens") ?? 0) + (L(us, "cache_creation_input_tokens") ?? 0);
            if (ctx <= 0) return;
            lock (tokenLock) { contextUsed = ctx; tokensReported = true; }
            Dispatcher.BeginInvoke(new Action(UpdateTokens));
        }

        /// <summary>Claude Code: the result of a question - the totals as the CLI reports them, the cost and the window size.</summary>
        void TokensClaudeResult(Dictionary<string, object> e)
        {
            var us = e.TryGetValue("usage", out var u) ? u as Dictionary<string, object> : null;
            lock (tokenLock)
            {
                var t = CurrentTokens();
                if (t != null && us != null)
                {
                    // added up: a message sent while it works can bring a second result (#681)
                    long? Sum(long? had, string key) => L(us, key) is long n ? (had ?? 0) + n : had;
                    t.In = Sum(t.In, "input_tokens"); t.Out = Sum(t.Out, "output_tokens");
                    t.CacheRead = Sum(t.CacheRead, "cache_read_input_tokens"); t.CacheWrite = Sum(t.CacheWrite, "cache_creation_input_tokens");
                    tokensReported = true;
                }
                // total_cost_usd counts up over the CLI session, also after --resume: the question's share is the difference
                if (t != null && e.TryGetValue("total_cost_usd", out var c) && c != null)
                    try
                    {
                        var total = Convert.ToDouble(c, CultureInfo.InvariantCulture);
                        if (sessionCost.Next(total) is double own) t.Cost = (t.Cost ?? 0) + own;
                    }
                    catch { }
                if (e.TryGetValue("modelUsage", out var mu) && mu is Dictionary<string, object> models)
                {
                    foreach (var m in models.Values.OfType<Dictionary<string, object>>())
                        if (L(m, "contextWindow") is long w && w > 0) contextSize = Math.Max(contextSize ?? 0, w);
                    if (t != null && models.Count > 0) t.Models = string.Join(", ", models.Keys.OrderBy(k => k, StringComparer.Ordinal));
                }
            }
            Dispatcher.BeginInvoke(new Action(UpdateTokens));
        }

        /// <summary>ACP: usage_update {used, size}.</summary>
        void TokensAcpContext(long used, long size)
        {
            lock (tokenLock) { contextUsed = used; if (size > 0) contextSize = size; tokensReported = true; }
            Dispatcher.BeginInvoke(new Action(UpdateTokens));
        }

        /// <summary>ACP: the answer of session/prompt - usage {inputTokens, outputTokens, cachedReadTokens, cachedWriteTokens}.</summary>
        void TokensAcpResult(Dictionary<string, object> r)
        {
            if (!(r != null && r.TryGetValue("usage", out var u) && u is Dictionary<string, object> us)) return;
            lock (tokenLock)
            {
                var t = CurrentTokens();
                if (t == null) return;
                t.In = L(us, "inputTokens"); t.Out = L(us, "outputTokens");
                t.CacheRead = L(us, "cachedReadTokens"); t.CacheWrite = L(us, "cachedWriteTokens");
                tokensReported = true;
            }
            Dispatcher.BeginInvoke(new Action(UpdateTokens));
        }

        /// <summary>A tool result arrived (ChatView.cs ToolEnd): its size for the details.</summary>
        void TokensTool(string name, string result, bool ok, long? ms)
        {
            lock (tokenLock)
            {
                var t = CurrentTokens();
                if (t == null) return;
                t.Tools.Add(new KeyValuePair<string, int>(name ?? "tool", (result ?? "").Length));
                if (name != "TodoWrite") t.Calls.Add(new UsageStats.ToolCall { Name = name ?? "tool", Ok = ok, Ms = ms, Chars = (result ?? "").Length });
            }
        }

        // ------------------------------------------------------------------ saved with the conversation
        /// <summary>At the end of a question: its numbers as a line "tokens" of the conversation (nothing if none were reported).</summary>
        void RecordTokens()
        {
            Dictionary<string, object> d;
            lock (tokenLock)
            {
                var t = CurrentTokens();
                if (t == null || !tokensReported) return;
                d = new Dictionary<string, object> { ["n"] = t.Number };
                void Put(string k, long? v) { if (v != null) d[k] = v.Value; }
                Put("in", t.In); Put("out", t.Out); Put("cacheRead", t.CacheRead); Put("cacheWrite", t.CacheWrite);
                if (t.Cost != null) d["cost"] = Math.Round(t.Cost.Value, 6);
                if (sessionCost.Total > 0) d[TcAgent.ChatHistory.SessionCost.Key] = sessionCost.Total.Value;     // where a continued session goes on (#602)
                Put("context", contextUsed); Put("window", contextSize);
                if (t.Tools.Count > 0)
                    d["tools"] = t.Tools.Select(x => (object)new Dictionary<string, object> { ["name"] = x.Key, ["chars"] = x.Value }).ToList();
            }
            Record("tokens", d);
        }

        /// <summary>At the end of a question: one record for the usage statistics (src/UsageStats.cs, #620) - kept apart from the
        /// conversation, so the numbers stay when conversations are removed. Nothing if the backend reported nothing.</summary>
        void RecordUsage(string turnId, string question, bool compact, double seconds)
        {
            UsageStats.Usage u;
            List<UsageStats.ToolCall> calls;
            bool hasTokens;
            lock (tokenLock)
            {
                var t = CurrentTokens();
                if (t == null) return;
                hasTokens = tokensReported && !(t.In == null && t.Out == null && t.CacheRead == null && t.CacheWrite == null && t.Cost == null);
                calls = compact ? new List<UsageStats.ToolCall>() : t.Calls.ToList();
                if (!hasTokens && calls.Count == 0) return;
                u = new UsageStats.Usage
                {
                    Time = DateTime.Now, In = t.In, Out = t.Out, CacheRead = t.CacheRead, CacheWrite = t.CacheWrite, Cost = t.Cost, Models = t.Models,
                    Context = contextUsed, Window = contextSize, Question = t.Number
                };
            }
            string dir, conv;
            lock (writesLock) { dir = convDir; conv = convFile != null ? System.IO.Path.GetFileNameWithoutExtension(convFile) : null; }
            if (dir == null) try { dir = SolutionDir(); } catch { }
            var project = UsageStats.Project(dir);
            u.Solution = project.Name; u.SolutionKey = project.Key; u.Conversation = conv;
            u.Turn = compact ? null : turnId; u.Changeset = compact ? null : questionId;
            if (compact) { u.Source = "compact"; u.Title = "/compact"; u.Turn = "compact-" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture); }
            else u.Title = TcAgent.ChatHistory.Short(question, 80);
            u.Backend = workingName; u.Workflow = turnWorkflow ?? workflowName; u.Seconds = seconds; u.Tools = turnTools; u.Fails = turnFails; u.Stopped = stoppedByUser;
            u.Model = modelBox.Visibility == Visibility.Visible ? modelBox.Selected?.Name : null;
            u.Effort = effortBox.Visibility == Visibility.Visible ? effortBox.Selected?.Name : null;
            // "Default" in the picker says nothing about the model: the one the backend named in its result instead
            if ((string.IsNullOrEmpty(u.Model) || u.Model.StartsWith("Default", StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrEmpty(u.Models))
                u.Model = u.Models.Split(',')[0].Trim();
            // the tool calls in their own record: also for backends without tokens (#687)
            var tools = calls.Count > 0 ? u.Meta() : null;
            if (tools != null) tools.Calls = calls;
            Task.Run(() => { if (hasTokens) UsageStats.Append(u); if (tools != null) UsageStats.AppendTools(tools); });
        }

        /// <summary>A saved conversation is shown again: its token lines become the statistics, the last one the context fill.</summary>
        void TokensRestore(TcAgent.ChatHistory.Conversation c)
        {
            // the totals of the project's agent sessions: a session continued from another conversation goes on from its total
            // there, and the costs saved before that was known are corrected for the display (#620)
            var totals = new TcAgent.ChatHistory.SessionTotals();
            try { foreach (var f in TcAgent.ChatHistory.Files(SolutionDir())) totals.Add(string.Equals(f, c.File, StringComparison.OrdinalIgnoreCase) ? c : TcAgent.ChatHistory.Load(f)); } catch { }
            TcAgent.ChatHistory.RepairCosts(c, totals);
            lock (tokenLock)
            {
                tokenTurns.Clear(); contextUsed = contextSize = null; tokensReported = false; sessionCost.Restore(c, totals.Before); compactBefore = null;
                tokenTurns.AddRange(SavedTurns(c, out contextUsed, out contextSize));
                tokensReported = tokenTurns.Count > 0;
            }
            UpdateTokens();
        }

        /// <summary>The token lines of a saved conversation, one per question, and the last known fill of its context window.</summary>
        static List<TokenTurn> SavedTurns(TcAgent.ChatHistory.Conversation c, out long? used, out long? size)
        {
            var turns = new List<TokenTurn>();
            used = size = null;
            string question = null;
            foreach (var e in c.Entries)
            {
                if (e.Type == "question") { question = e.S("text"); continue; }
                if (e.Type != "tokens" || e.Data == null) continue;
                var t = new TokenTurn { Number = turns.Count + 1, Question = question,
                                        In = L(e.Data, "in"), Out = L(e.Data, "out"), CacheRead = L(e.Data, "cacheRead"), CacheWrite = L(e.Data, "cacheWrite") };
                if (e.Data.TryGetValue("cost", out var co) && co != null) try { t.Cost = Convert.ToDouble(co, CultureInfo.InvariantCulture); } catch { }
                if (e.Data.TryGetValue("tools", out var tl) && tl is IEnumerable items && !(tl is string))
                    foreach (var x in items.OfType<IDictionary<string, object>>())
                        t.Tools.Add(new KeyValuePair<string, int>(x.TryGetValue("name", out var n) ? Convert.ToString(n) : "tool", (int)(L(new Dictionary<string, object>(x), "chars") ?? 0)));
                turns.Add(t);
                used = L(e.Data, "context") ?? used; size = L(e.Data, "window") ?? size;
                question = null;
            }
            return turns;
        }

        // ------------------------------------------------------------------ showing
        static string K(long? n) => n == null ? "–" : n.Value >= 10000 ? (n.Value / 1000.0).ToString("0", CultureInfo.InvariantCulture) + "k"
                                                     : n.Value >= 1000 ? (n.Value / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "k" : n.Value.ToString(CultureInfo.InvariantCulture);

        static long? Sum(IEnumerable<long?> values) { var l = values.Where(v => v != null).ToList(); return l.Count == 0 ? (long?)null : l.Sum(v => v.Value); }

        void UpdateTokens()
        {
            long? used, size; bool any; TokenTurn last; long? sIn, sOut, sRead; double? cost;
            lock (tokenLock)
            {
                used = contextUsed; size = contextSize; any = tokensReported; last = tokenTurns.LastOrDefault(t => t.In != null || t.Out != null);
                sIn = Sum(tokenTurns.Select(t => t.In)); sOut = Sum(tokenTurns.Select(t => t.Out)); sRead = Sum(tokenTurns.Select(t => t.CacheRead));
                var costs = tokenTurns.Where(t => t.Cost != null).ToList(); cost = costs.Count == 0 ? (double?)null : costs.Sum(t => t.Cost.Value);
            }
            if (!any)
            {
                // always there: before the first answer "–", the details open with "no data yet" and the profile preview
                tokenText.Text = "–";
                tokenArc.Data = Geometry.Empty;
                tokenText.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                FillCloud(TokenTip(), "Context window", new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("Tokens", "no data yet") },
                          "They come with the first answer (if the backend reports them). Click: details");
                tokenButton.Visibility = Visibility.Visible;
                return;
            }
            var pct = used != null && size > 0 ? Math.Min(1.0, (double)used.Value / size.Value) : (double?)null;
            tokenText.Text = pct != null ? (pct.Value * 100).ToString("0", CultureInfo.InvariantCulture) + "%" : K(used ?? last?.In);
            tokenArc.Data = Arc(pct ?? 0, 7, 1.1);
            UpdateSidebarFill(pct);     // the same in the bar with the conversations (ChatSidebar.cs, #570)
            // the ring and the number: theme colour below 70 %, orange from 70 %, red from 90 %
            if (pct >= 0.9) { tokenArc.Stroke = FullFill; tokenText.Foreground = FullFill; }
            else if (pct >= 0.7) { tokenArc.Stroke = WarnFill; tokenText.Foreground = WarnFill; }
            else
            {
                tokenArc.SetResourceReference(Shape.StrokeProperty, EnvironmentColors.ToolWindowTextBrushKey);
                tokenText.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            }
            // the same cloud as the statistics of an answer: heading, "label  value" table, hint in small print
            var lines = new List<KeyValuePair<string, string>>();
            void Line(string k, string v) => lines.Add(new KeyValuePair<string, string>(k, v));
            Line("Context", pct != null ? $"{pct.Value * 100:0} % full ({K(used)} of {K(size)} tokens)" : used != null ? $"{K(used)} tokens (window size not reported)" : "not reported");
            if (last != null) Line("Last question", $"{K(last.In)} in · {K(last.Out)} out · {K(last.CacheRead)} cache read");
            Line("Conversation", $"{K(sIn)} in · {K(sOut)} out · {K(sRead)} cache read");
            if (cost != null) Line("Cost", "$" + cost.Value.ToString("#,##0.00", CultureInfo.InvariantCulture));
            if (pct >= 0.8) Line("Tip", "Compact recommended - right-click the ring");
            FillCloud(TokenTip(), "Context window", lines, "Click: details · right-click: compact");
            tokenButton.Visibility = Visibility.Visible;
        }

        Grid tokenTipGrid;

        // ------------------------------------------------------------------ compact the conversation (#599)
        // Claude Code: "/compact" in the open stream-json session. ACP backends: "/compact" as the prompt, only when the agent
        // offers a "compact" command (available_commands_update, ChatAcp.cs). Codex and Gemini start a new process per question
        // and get the history from the chat: there is no agent session to compact - New chat empties the context.
        bool compacting;

        /// <summary>Why Compact is not possible now (null = it is).</summary>
        string CompactBlocked()
        {
            var be = Current;
            if (be == null) return "No backend selected.";
            if (!IsPersistent(be)) return be.Name + " has no session of its own (a new process per question) - New chat empties the context.";
            if (busy) return "Not while an answer is running.";
            var s = sess;
            if (s == null || s.Exited || s.Be != be || !s.Greeted) return "No conversation yet.";
            if (IsAcp(be))
            {
                bool has; lock (s.Acp.Commands) has = s.Acp.Commands.Contains("compact");
                if (!has) return be.Name + " does not offer a compact command.";
            }
            return null;
        }

        void CompactConversation()
        {
            var why = CompactBlocked();
            if (why != null) { status.Text = "Compact: " + why; return; }
            compactSeen = false; compactError = null; compactMeasured = false; compactBefore = null;
            Send("/compact", null, null, compact: true);
        }

        /// <summary>The fill of the context window in percent, null if not known.</summary>
        double? ContextPercent()
        {
            lock (tokenLock) return contextUsed != null && contextSize > 0 ? 100.0 * contextUsed.Value / contextSize.Value : (double?)null;
        }

        // Claude Code reports a compaction as {"type":"system","subtype":"compact_boundary",...}; a failure comes as a
        // "compact_result" other than success. It sends no new fill by itself: the chat asks for it (AskContextUsage).
        volatile bool compactSeen; volatile string compactError;
        double? compactBefore;             // the fill before the last compaction, shown once the next answer has the new one

        void CompactEvent(string type, Dictionary<string, object> e)
        {
            if (!compacting) return;
            if (type == "system" && (e.TryGetValue("subtype", out var st) ? st as string : null) == "compact_boundary") compactSeen = true;
            if (e.TryGetValue("compact_result", out var cr) && cr != null)
            {
                var r = cr as string ?? (cr is Dictionary<string, object> d && d.TryGetValue("status", out var s) ? s as string : Convert.ToString(cr));
                if (r != null && r.IndexOf("success", StringComparison.OrdinalIgnoreCase) < 0) compactError = r;
                else compactSeen = true;
            }
            if (type == "result" && e.TryGetValue("is_error", out var ie) && ie is bool b && b)
                compactError = compactError ?? (e.TryGetValue("result", out var rr) ? rr as string : null) ?? "error";
        }

        void CompactDone(double? before)
        {
            var claude = Current?.Format == "claude-stream";
            var err = compactError; var seen = compactSeen;
            compactError = null; compactSeen = false;
            if (err != null) { SystemLine("✗ Compacting failed: " + err, true); return; }
            if (claude && !seen) { SystemLine("⚠ The agent did not confirm the compaction - the conversation may be unchanged.", true); return; }
            var now = ContextPercent();
            // the new fill is already known (Claude Code: AskContextUsage; an ACP agent: its usage_update)
            if (before != null && now != null && (compactMeasured || now < before)) { SystemLine($"✓ Conversation compacted - context {before:0} % → {now:0} %"); return; }
            compactBefore = before;
            SystemLine("✓ Conversation compacted" + (before != null ? $" (context before: {before:0} %)" : "") + " - the new size comes with the next answer.");
        }

        // ---- the fill right after a compaction: Claude Code answers {"subtype":"get_context_usage"} from its own count - no
        // question to the model, no tokens, nothing in the conversation. An older version that does not know it: the next answer.
        const int ContextAskMs = 8000;
        bool compactMeasured;              // the fill was asked after this compaction (UI thread)
        volatile string contextAskId; volatile TaskCompletionSource<long?> contextAsk;

        async Task AskContextUsage(Session s)
        {
            var id = "context-" + Guid.NewGuid().ToString("N");
            var ask = new TaskCompletionSource<long?>(TaskCreationOptions.RunContinuationsAsynchronously);
            contextAsk = ask; contextAskId = id;
            try
            {
                var written = WriteIn(s, new JavaScriptSerializer().Serialize(new Dictionary<string, object>
                {
                    ["type"] = "control_request", ["request_id"] = id,
                    ["request"] = new Dictionary<string, object> { ["subtype"] = "get_context_usage" }
                }) + "\n", "the question for the context size");
                _ = written.ContinueWith(t => { _ = t.Exception; ask.TrySetResult(null); }, System.Threading.CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                await Task.WhenAny(ask.Task, Task.Delay(ContextAskMs));
                var used = ask.Task.IsCompleted ? await ask.Task : null;
                if (used == null || sess != s) return;
                // only the fill: the window size stays the one of the answers, so before and after compare
                lock (tokenLock) { contextUsed = used; tokensReported = true; }
                compactMeasured = true;
                UpdateTokens();
            }
            finally { contextAskId = null; contextAsk = null; }
        }

        /// <summary>The answer to AskContextUsage (reader thread): {"type":"control_response","response":{"subtype":"success",
        /// "request_id":..,"response":{"totalTokens":..}}}. False: another line.</summary>
        bool ContextAnswer(string line)
        {
            var id = contextAskId; var ask = contextAsk;
            if (id == null || ask == null || line.IndexOf(id, StringComparison.Ordinal) < 0) return false;
            try
            {
                var e = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(line);
                if ((e.TryGetValue("type", out var ty) ? ty as string : null) != "control_response") return false;
                var r = e.TryGetValue("response", out var ro) ? ro as Dictionary<string, object> : null;
                var usage = r != null && r.TryGetValue("response", out var uo) ? uo as Dictionary<string, object> : null;
                var total = L(usage, "totalTokens");
                ask.TrySetResult(total > 0 ? total : null);
            }
            catch { ask.TrySetResult(null); }
            return true;
        }

        /// <summary>After the first answer that follows a compaction: the fill before and now.</summary>
        void CompactAfterNextAnswer()
        {
            var before = compactBefore; compactBefore = null;
            var now = ContextPercent();
            if (before != null && now != null) SystemLine($"Context after compacting: {before:0} % → {now:0} %");
        }

        /// <summary>The cloud tooltip of the context ring (#598), created once; returns its content grid.</summary>
        Grid TokenTip()
        {
            if (tokenTipGrid != null) return tokenTipGrid;
            tokenTipGrid = new Grid { MaxWidth = 380 };
            var tip = new ToolTip { Template = CloudTemplate, Content = tokenTipGrid, Placement = PlacementMode.Top, HasDropShadow = false, BorderBrush = DimBrush };
            tip.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            tip.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            tokenButton.ToolTip = tip;
            ToolTipService.SetShowDuration(tokenButton, int.MaxValue);
            ToolTipService.SetInitialShowDelay(tokenButton, 250);
            return tokenTipGrid;
        }

        /// <summary>The arc of a ring of radius r (centre r, r) from the top, clockwise, for the share p.</summary>
        static Geometry Arc(double p, double r, double inset)
        {
            if (p <= 0.001) return Geometry.Empty;
            var rr = r - inset;
            if (p >= 0.999) return new EllipseGeometry(new Point(r, r), rr, rr);
            var a = p * 2 * Math.PI;
            var end = new Point(r + rr * Math.Sin(a), r - rr * Math.Cos(a));
            var fig = new PathFigure { StartPoint = new Point(r, r - rr), IsClosed = false };
            fig.Segments.Add(new ArcSegment(end, new Size(rr, rr), 0, p > 0.5, SweepDirection.Clockwise, true));
            var g = new PathGeometry(); g.Figures.Add(fig); return g;
        }

        // ------------------------------------------------------------------ tables
        /// <summary>One line of a table in the details: its cells as text; Bold for the total.</summary>
        public sealed class TokenTableRow
        {
            public TokenTableRow(params string[] cells) { Cells = cells; }
            public string[] Cells { get; }
            public bool Bold { get; set; }
            public FontWeight Weight => Bold ? FontWeights.SemiBold : FontWeights.Normal;
        }

        /// <summary>A table whose columns can be resized and moved with the mouse on their headers (GridView); numbers right-aligned.
        /// maxHeight &gt; 0: at most that high, then the rows scroll below the header; the wheel scrolls the dialog at either end.</summary>
        static ListView Table(List<TokenTableRow> rows, double maxHeight, params (string Header, double Width, bool Right)[] cols)
        {
            var g = new GridView { AllowsColumnReorder = true };
            var header = new Style(typeof(GridViewColumnHeader));
            header.Setters.Add(new Setter(Control.TemplateProperty, TcUnitControl.HeaderTemplate()));
            header.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension(ThemedDialogColors.WindowPanelBrushKey)));
            header.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(ThemedDialogColors.WindowPanelTextBrushKey)));
            g.ColumnHeaderContainerStyle = header;
            for (int i = 0; i < cols.Length; i++)
            {
                var text = new FrameworkElementFactory(typeof(TextBlock));
                text.SetBinding(TextBlock.TextProperty, new Binding($"Cells[{i}]"));
                text.SetBinding(TextBlock.FontWeightProperty, new Binding(nameof(TokenTableRow.Weight)));
                text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
                text.SetValue(TextBlock.TextAlignmentProperty, cols[i].Right ? TextAlignment.Right : TextAlignment.Left);
                text.SetBinding(FrameworkElement.ToolTipProperty, new Binding($"Cells[{i}]"));
                g.Columns.Add(new GridViewColumn { Header = cols[i].Header, Width = cols[i].Width, CellTemplate = new DataTemplate { VisualTree = text } });
            }
            var item = new Style(typeof(ListViewItem));
            item.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            item.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(ThemedDialogColors.WindowPanelTextBrushKey)));
            // rows of a scrolling table can be selected (the per-question table marks the bar), the others not
            if (maxHeight <= 0) item.Setters.Add(new Setter(UIElement.FocusableProperty, false));
            item.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0, 1, 0, 1)));
            var l = new ListView { View = g, ItemsSource = rows, ItemContainerStyle = item, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                                   HorizontalAlignment = HorizontalAlignment.Stretch };
            l.SetResourceReference(Control.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            KnowledgeControl.WithHeaderRow(l);                     // the themed dialog styles leave the column headers out (#601)
            // a long table scrolls by itself below its fixed header row; a short one lets the wheel scroll the dialog
            if (maxHeight > 0) { l.MaxHeight = maxHeight; ScrollViewer.SetVerticalScrollBarVisibility(l, ScrollBarVisibility.Auto); }
            else ScrollViewer.SetVerticalScrollBarVisibility(l, ScrollBarVisibility.Disabled);
            l.PreviewMouseWheel += (s, e) =>
            {
                if (e.Handled) return;
                if (maxHeight > 0 && FindScroll(l) is ScrollViewer sv && sv.ScrollableHeight > 0
                    && !(e.Delta > 0 && sv.VerticalOffset <= 0) && !(e.Delta < 0 && sv.VerticalOffset >= sv.ScrollableHeight)) return;
                e.Handled = true;
                var up = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = s };
                ((UIElement)((FrameworkElement)s).Parent)?.RaiseEvent(up);
            };
            return l;
        }

        static ScrollViewer FindScroll(DependencyObject d)
        {
            if (d is ScrollViewer sv) return sv;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                if (FindScroll(VisualTreeHelper.GetChild(d, i)) is ScrollViewer found) return found;
            return null;
        }

        // ------------------------------------------------------------------ details
        /// <summary>The token details of a conversation of the list: the one in the chat as it is now, another one from its file.</summary>
        async void ShowTokensOf(ChatHistory.Overview o)
        {
            if (SameFile(o.File, ActiveFile)) { ShowTokens(o); return; }
            try
            {
                var dir = System.IO.Path.GetDirectoryName(o.File);
                var c = await Task.Run(() =>
                {
                    // the costs as everywhere: corrected with the totals of the project's agent sessions (#620)
                    TcAgent.ChatHistory.Conversation own = null;
                    var totals = new TcAgent.ChatHistory.SessionTotals();
                    foreach (var f in System.IO.Directory.GetFiles(dir, "*.jsonl"))
                    {
                        var x = TcAgent.ChatHistory.Load(f);
                        if (SameFile(f, o.File)) own = x;
                        totals.Add(x);
                    }
                    if (own != null) TcAgent.ChatHistory.RepairCosts(own, totals);
                    return own;
                });
                if (c == null) status.Text = "The conversation is no longer saved.";
                else ShowTokens(o, c);
            }
            catch (Exception ex) { status.Text = "Could not read the conversation: " + ex.Message; }
        }

        /// <summary>The token window: the conversation in the chat, or <paramref name="saved"/>, another one of the list.</summary>
        void ShowTokens(ChatHistory.Overview of = null, TcAgent.ChatHistory.Conversation saved = null)
        {
            List<TokenTurn> turns; long? used, size;
            if (saved != null) turns = SavedTurns(saved, out used, out size);
            else lock (tokenLock)
            {
                turns = tokenTurns.Select(t => { var c = new TokenTurn { Number = t.Number, Question = t.Question, In = t.In, Out = t.Out, CacheRead = t.CacheRead, CacheWrite = t.CacheWrite, Cost = t.Cost }; c.Tools.AddRange(t.Tools); return c; }).ToList();
                used = contextUsed; size = contextSize;
            }
            var w = Dialog(saved != null ? "Tokens - " + Short(of.Title, 60) : "Tokens of this conversation", 640, 780);
            var body = new StackPanel { Margin = new Thickness(14, 10, 14, 6) };
            TextBlock Line(string text, double size2 = 0, bool bold = false, double opacity = 1)
            {
                var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity, Margin = new Thickness(0, 1, 0, 1) };
                if (size2 > 0) t.FontSize = size2; if (bold) t.FontWeight = FontWeights.SemiBold;
                body.Children.Add(t); return t;
            }
            // questions, chart and tools: a splitter above and below the chart (#690); without a chart all below each other
            DockPanel upper = null; BarChart chart = null; double wish = 0;
            void Head(string text) { var h = Line(text, 11, false, 0.7); h.Margin = new Thickness(0, 12, 0, 3); }

            Line("Backend: " + (saved != null ? ShortName(of.Backend) ?? "not known" : ShortName(Current?.Name)), 0, true);
            bool anyData; lock (tokenLock) anyData = saved != null ? turns.Count > 0 : tokensReported;
            Line(used != null && size > 0 ? $"Context window: {100.0 * used.Value / size.Value:0}% full - {K(used)} of {K(size)} tokens"
                 : used != null ? $"Context: {K(used)} tokens (the backend does not report the window size)"
                 : !anyData && saved != null ? "No numbers saved: the backend reported none."
                 : !anyData ? "No data yet - the numbers come with the first answer, if the backend reports them."
                 : "Context window: not reported by this backend");
            if (saved == null)
            {
                // compact the conversation from here too (#599)
                var why = CompactBlocked();
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                var b = new Button { Content = "Compact conversation", Padding = new Thickness(10, 2, 10, 2), IsEnabled = why == null };
                b.Click += (s, e) => { w.Close(); CompactConversation(); };
                row.Children.Add(b);
                row.Children.Add(new TextBlock { Text = why ?? "The agent summarises the conversation so far and goes on with the summary.", Opacity = 0.65,
                                                 VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 });
                body.Children.Add(row);
            }

            Head("PER QUESTION");
            if (turns.Count == 0) Line(saved != null ? "No question with token numbers." : "No question yet.", 0, false, 0.7);
            else
            {
                var rows = new List<TokenTableRow>();
                foreach (var t in turns)
                    rows.Add(new TokenTableRow(t.Number.ToString(CultureInfo.InvariantCulture), Short(t.Question, 120), K(t.In), K(t.Out), K(t.CacheRead), K(t.CacheWrite),
                                          t.Cost != null ? "$" + t.Cost.Value.ToString("#,##0.00", CultureInfo.InvariantCulture) : "–"));
                var costs = turns.Where(t => t.Cost != null).ToList();
                rows.Add(new TokenTableRow("", "Total", K(Sum(turns.Select(t => t.In))), K(Sum(turns.Select(t => t.Out))), K(Sum(turns.Select(t => t.CacheRead))),
                                      K(Sum(turns.Select(t => t.CacheWrite))),
                                      costs.Count > 0 ? "$" + costs.Sum(t => t.Cost.Value).ToString("#,##0.00", CultureInfo.InvariantCulture) : "–") { Bold = true });
                var table = Table(rows, double.PositiveInfinity, ("#", 28, false), ("Question", 190, false), ("In", 50, true), ("Out", 50, true),
                                  ("Cache read", 76, true), ("Cache write", 80, true), ("Cost", 60, true));
                // the tokens per question as bars; the heatmap colors them by cost (by tokens where the backend reports none) (#684)
                long All(TokenTurn t) => (t.In ?? 0) + (t.Out ?? 0) + (t.CacheRead ?? 0) + (t.CacheWrite ?? 0);
                if (!turns.Any(t => All(t) > 0)) { table.MaxHeight = 300; body.Children.Add(table); }
                else
                {
                    upper = new DockPanel { Margin = body.Margin };
                    body.Margin = new Thickness(0); DockPanel.SetDock(body, Dock.Top);
                    upper.Children.Add(body); upper.Children.Add(table);        // the table fills the rest
                    var byCost = costs.Any(t => t.Cost > 0);
                    chart = new BarChart { Margin = new Thickness(14, 2, 14, 2) };
                    // a click on a bar selects its question in the table
                    chart.BarClicked += i => { table.SelectedIndex = i; table.ScrollIntoView(rows[i]); };
                    Func<double, string> tokens = v => UsageStats.Tok((long)Math.Round(v));
                    chart.Show("TOKENS PER QUESTION",
                               turns.Select((t, i) => new BarChart.Bar
                               {
                                   Value = All(t), Heat = byCost ? t.Cost : All(t), Label = i == 0 || t.Number % 5 == 0 ? t.Number.ToString(CultureInfo.InvariantCulture) : null,
                                   Tip = $"#{t.Number}: {Short(t.Question, 80)}\n{K(t.In)} in, {K(t.Out)} out, {K(t.CacheRead)} cache read, {K(t.CacheWrite)} cache write"
                                         + (t.Cost != null ? "\n" + UsageStats.Money(t.Cost.Value) : ""),
                               }).ToList(),
                               tokens, 1, byCost ? UsageStats.Money : tokens, byCost ? 0.01 : 1,
                               "Height: all tokens of the question. Click a row or a bar to mark the question.",
                               byCost ? "Height: tokens, color: cost. Click a row or a bar to mark the question." : "Height and color: tokens. Click a row or a bar to mark the question.");
                    wish = 130 + 22 * (rows.Count + 1);                          // the lines above the table, its rows
                    body = new StackPanel { Margin = new Thickness(14, 0, 14, 6) };
                    // the selected question: its bar stays, the others fade; the table scrolled: the bars follow
                    table.SelectionChanged += (s2, e2) => chart.Select(table.SelectedIndex);
                    table.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s2, e2) =>
                    {
                        if (e2.OriginalSource is ScrollViewer sv && sv.TemplatedParent == table && e2.VerticalChange != 0)
                            chart.ScrollTo(e2.VerticalOffset);     // item scrolling: offset = first row
                    }));
                }
            }

            Head("TOOLS WITH THE LARGEST RESULTS");
            var tools = turns.SelectMany(t => t.Tools).GroupBy(t => t.Key).Select(gr => new { Name = gr.Key, Calls = gr.Count(), Chars = gr.Sum(x => (long)x.Value) })
                             .OrderByDescending(x => x.Chars).Take(10).ToList();
            if (tools.Count == 0) Line("No tool calls yet.", 0, false, 0.7);
            else body.Children.Add(Table(tools.Select(t => new TokenTableRow(t.Name, t.Calls.ToString(CultureInfo.InvariantCulture), t.Chars.ToString("N0", CultureInfo.CurrentCulture),
                                                                        "≈ " + K(t.Chars / 4))).ToList(), 0,
                                         ("Tool", 190, false), ("Calls", 50, true), ("Characters", 90, true), ("Tokens", 70, true)));

            Head("TOKEN PROFILE - PREVIEW");
            var preview = new StackPanel { IsEnabled = false, Opacity = 0.55, ToolTip = "Not active yet: a coming setting. It changes nothing in this version." };
            ToolTipService.SetShowOnDisabled(preview, true);
            foreach (var (name, text) in new[] { ("Lean", "fewer tokens: shorter results and history, fewer details up front"),
                                                 ("Balanced", "the default"),
                                                 ("Max quality", "more context and self-checks, for the best result") })
                preview.Children.Add(new RadioButton { Content = $"{name} - {text}", IsChecked = name == "Balanced", GroupName = "tcagent-token-profile-preview", Margin = new Thickness(0, 2, 0, 2) });
            body.Children.Add(preview);
            Line("Preview: the profile is not active yet and changes nothing.", 11, false, 0.6);

            var bottom = new DockPanel { Margin = new Thickness(14, 6, 14, 12) };
            var ok = OkButton(w); DockPanel.SetDock(ok, Dock.Right); bottom.Children.Add(ok);
            var usageButton = new Button { Content = "Usage and cost …", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0),
                                           ToolTip = of != null ? "The tokens and cost of this conversation, per question, day or model" : "All conversations: tokens and cost over time, per project, per model and per question" };
            usageButton.Click += (s, e) => { w.Close(); ShowUsage(of); };
            DockPanel.SetDock(usageButton, Dock.Right); bottom.Children.Add(usageButton);
            bottom.Children.Add(new TextBlock { Text = "Only what the backend reports; tool results as characters received.", Opacity = 0.6, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var root = new DockPanel();
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
            root.Children.Add(chart != null ? new ChartRows("tokens", upper, chart, body, true, 200, 110, wish)
                                            : (UIElement)new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            w.Content = root;
            w.ShowDialog();
        }
    }
}
