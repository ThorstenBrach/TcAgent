// TcAgent Chat over the Agent Client Protocol (ACP, agentclientprotocol.com) - backend format "acp".
// One protocol for every agent CLI that speaks it (GitHub Copilot CLI: copilot --acp, Gemini CLI: gemini --experimental-acp,
// Claude Code and Codex through their ACP adapters): JSON-RPC 2.0, one message per line on stdin/stdout.
//
//   initialize           protocol version, client capabilities (no file system / terminal of our own - the agent uses its tools)
//   session/new          working folder = solution folder, MCP server "tcagent" (TcAgent.exe of mcp-copilot.json, with the
//                        IDE's process id so TcAgent works in THIS instance)
//   session/prompt       the request (same prompt as for the other backends); the answer streams as session/update:
//                        agent_message_chunk (text), tool_call / tool_call_update (one line per tool), usage_update;
//                        the prompt returns with its stopReason when the turn is done
//   session/request_permission   the permission card of the chat (allow once / always for this session / deny)
//   session/cancel       Stop - the session stays open for the next question
//
// The session stays open like the persistent Claude session: follow-up questions keep the agent's own history.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Task = System.Threading.Tasks.Task;
using System.Threading.Tasks;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        static bool IsAcp(Backend be) => be?.Format == "acp";

        sealed class AcpState
        {
            public string SessionId, ResumeId;      // ResumeId: continue this session with session/load (ChatRecord.cs)
            public long NextId = 100;
            public readonly Dictionary<long, TaskCompletionSource<Dictionary<string, object>>> Pending = new Dictionary<long, TaskCompletionSource<Dictionary<string, object>>>();
            public Task Opening;
            public bool LastNewline = true;
            public readonly Dictionary<string, string> ToolTitles = new Dictionary<string, string>();
            public string Usage;
            public bool InThink, SkipNl;            // inside <think>..</think> of a local model; skip the newlines after it (StripThink)
            public string Hold = "";                // the end of a chunk that may be the start of a tag
            public readonly HashSet<string> Commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // available_commands_update ("compact", #599)
        }

        // Local reasoning models (Qwen3, DeepSeek-R1 over LM Studio or Ollama) send their thoughts as <think>..</think>
        // inside the answer text. The chat shows only the answer; a tag may be split across chunks.
        static string StripThink(AcpState a, string text)
        {
            var t = a.Hold + text; a.Hold = "";
            var sb = new StringBuilder();
            var i = 0;
            if (a.SkipNl)
            {
                while (i < t.Length && (t[i] == '\n' || t[i] == '\r')) i++;
                if (i < t.Length) a.SkipNl = false;
            }
            while (i < t.Length)
            {
                var tag = a.InThink ? "</think>" : "<think>";
                var at = t.IndexOf(tag, i, StringComparison.Ordinal);
                if (at < 0)
                {
                    // keep a possible beginning of the tag for the next chunk
                    var keep = 0;
                    for (var n = Math.Min(tag.Length - 1, t.Length - i); n > 0; n--)
                        if (string.CompareOrdinal(t, t.Length - n, tag, 0, n) == 0) { keep = n; break; }
                    if (!a.InThink) sb.Append(t, i, t.Length - i - keep);
                    a.Hold = t.Substring(t.Length - keep);
                    break;
                }
                if (!a.InThink) sb.Append(t, i, at - i);
                i = at + tag.Length;
                a.InThink = !a.InThink;
                if (!a.InThink)
                {
                    while (i < t.Length && (t[i] == '\n' || t[i] == '\r')) i++;         // the blank lines after </think>
                    a.SkipNl = i >= t.Length;                                           // ... maybe in the next chunk
                }
            }
            return sb.ToString();
        }

        static JavaScriptSerializer Js() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        // off the UI thread, in order (WriteIn, ChatWindow.cs) - the task fails if the session has ended
        Task AcpWrite(Session s, Dictionary<string, object> msg, string what = "a message") => WriteIn(s, Js().Serialize(msg) + "\n", what);

        /// <summary>A request to the agent; the task ends with its result (or throws with the error of the agent).</summary>
        async Task<Dictionary<string, object>> AcpCall(Session s, string method, Dictionary<string, object> prms)
        {
            var tcs = new TaskCompletionSource<Dictionary<string, object>>(TaskCreationOptions.RunContinuationsAsynchronously);
            long id;
            lock (s.Acp.Pending) { id = s.Acp.NextId++; s.Acp.Pending[id] = tcs; }
            await AcpWrite(s, new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = prms }, method == "session/prompt" ? "the question" : method);
            var done = await Task.WhenAny(tcs.Task, Task.Run(async () => { while (!s.Exited) await Task.Delay(200); }));
            if (done != tcs.Task) throw new Exception("the agent ended");
            var m = await tcs.Task;
            if (m.TryGetValue("error", out var eo) && eo is Dictionary<string, object> err)
                throw new Exception($"{method}: {(err.TryGetValue("message", out var em) ? em : "error")}" +
                                    (err.TryGetValue("data", out var ed) && ed != null ? " - " + Short(Js().Serialize(ed), 300) : ""));
            return m.TryGetValue("result", out var r) ? r as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
        }

        /// <summary>initialize + session/new; started once per process (also in advance by WarmUp).</summary>
        Task AcpOpen(Session s)
        {
            lock (s) return s.Acp.Opening ?? (s.Acp.Opening = Open());
            async Task Open()
            {
                var init = await AcpCall(s, "initialize", new Dictionary<string, object>
                {
                    ["protocolVersion"] = 1,
                    ["clientCapabilities"] = new Dictionary<string, object> { ["fs"] = new Dictionary<string, object> { ["readTextFile"] = false, ["writeTextFile"] = false }, ["terminal"] = false },
                    ["clientInfo"] = new Dictionary<string, object> { ["name"] = "tcagent-chat", ["version"] = BridgePackage.BridgeVersion }
                });
                // the session of the reopened conversation, if the agent can load sessions; otherwise a new one with the handover
                var caps = init.TryGetValue("agentCapabilities", out var ac) ? ac as Dictionary<string, object> : null;
                if (s.Acp.ResumeId != null && caps != null && caps.TryGetValue("loadSession", out var ls) && ls is bool canLoad && canLoad)
                    try
                    {
                        var loaded = await AcpCall(s, "session/load", new Dictionary<string, object> { ["sessionId"] = s.Acp.ResumeId, ["cwd"] = SolutionDir() ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ["mcpServers"] = AcpMcpServers(s.Be) });
                        s.Acp.SessionId = s.Acp.ResumeId;
                        s.Greeted = true; s.Resumed = true;
                        _ = Dispatcher.BeginInvoke(new Action(() => { handover = null; SystemLine("↻ Continues the agent's session of the last conversation."); }));
                        NoteSession(s.Acp.SessionId, s.Be);
                        _ = AcpPickOpened(s, loaded);       // model and effort of the session (ChatModels.cs)
                        return;
                    }
                    catch (Exception ex) { BridgePackage.Instance?.LogLine("Chat: session/load failed, new session - " + ex.Message); }
                Dictionary<string, object> sn;
                try { sn = await AcpCall(s, "session/new", new Dictionary<string, object> { ["cwd"] = SolutionDir() ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ["mcpServers"] = AcpMcpServers(s.Be) }); }
                catch (Exception ex) when (ex.Message.IndexOf("auth", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var how = (init.TryGetValue("authMethods", out var am) ? am as IEnumerable : null)?.OfType<Dictionary<string, object>>()
                              .Select(x => x.TryGetValue("description", out var d) ? d as string : null).FirstOrDefault(x => x != null);
                    throw new Exception($"{s.Be.Name} is not signed in. {how ?? "Sign in once in a terminal."} Then ask again.");
                }
                s.Acp.SessionId = sn.TryGetValue("sessionId", out var sid) ? sid as string : throw new Exception("session/new returned no sessionId");
                NoteSession(s.Acp.SessionId, s.Be);
                _ = AcpPickOpened(s, sn);           // model and effort of the session (ChatModels.cs)
            }
        }

        // The tcagent MCP server for the session: TcAgent.exe from mcp-copilot.json (written by the client setup), with the
        // process id of this IDE and the backend as client name
        static object[] AcpMcpServers(Backend be)
        {
            string command = null; var args = new List<string>(); var env = new Dictionary<string, string>();
            try
            {
                var j = Js().Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(Dir, "mcp-copilot.json")));
                if (j["mcpServers"] is Dictionary<string, object> ms && ms.TryGetValue("tcagent", out var t) && t is Dictionary<string, object> tc)
                {
                    command = tc.TryGetValue("command", out var c) ? c as string : null;
                    if (tc.TryGetValue("args", out var a) && a is IEnumerable aa) args.AddRange(aa.OfType<object>().Select(Convert.ToString));
                    if (tc.TryGetValue("env", out var e) && e is Dictionary<string, object> ee) foreach (var kv in ee) env[kv.Key] = Convert.ToString(kv.Value);
                }
            }
            catch { }
            if (string.IsNullOrEmpty(command) || !File.Exists(command)) command = TcUnitControl.TcAgentExe();
            if (command == null) return new object[0];       // the agent may still have tcagent in its own configuration
            env["TCAGENT_CLIENT"] = "chat:" + be.Key;
            env["TCAGENT_VS_PID"] = Process.GetCurrentProcess().Id.ToString();
            env["TCAGENT_QUESTION_FILE"] = QuestionFile;                         // one changeset per question (#625)
            return new object[]
            {
                new Dictionary<string, object>
                {
                    ["name"] = "tcagent", ["command"] = command, ["args"] = args.ToArray(),
                    ["env"] = env.Select(kv => (object)new Dictionary<string, object> { ["name"] = kv.Key, ["value"] = kv.Value }).ToArray()
                }
            };
        }

        // One line from the agent: an answer to our request, a request of the agent, or a notification
        void OnAcpLine(Session s, string line)
        {
            Dictionary<string, object> m;
            try { m = Js().Deserialize<Dictionary<string, object>>(line); } catch { return; }
            if (m == null) return;
            var method = m.TryGetValue("method", out var mo) ? mo as string : null;
            if (method == null && m.TryGetValue("id", out var rid))
            {
                TaskCompletionSource<Dictionary<string, object>> tcs = null;
                lock (s.Acp.Pending) { var id = Convert.ToInt64(rid); if (s.Acp.Pending.TryGetValue(id, out tcs)) s.Acp.Pending.Remove(id); }
                tcs?.TrySetResult(m);
                return;
            }
            var prms = m.TryGetValue("params", out var po) ? po as Dictionary<string, object> : null;
            if (m.TryGetValue("id", out var reqId))
            {
                // requests of the agent: permission (a card in the chat); others are not offered by this client
                if (method == "session/request_permission") Task.Run(() => AcpPermission(s, reqId, prms));
                else _ = AcpWrite(s, new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = reqId, ["error"] = new Dictionary<string, object> { ["code"] = -32601, ["message"] = "not supported by the TcAgent Chat: " + method } })
                         .ContinueWith(t => { _ = t.Exception; });
                return;
            }
            // the slash commands the agent offers (it sends them after session/new, also outside a turn): Compact only where "compact" is one (#599)
            if (method == "session/update" && prms?["update"] is Dictionary<string, object> ac && ac.TryGetValue("sessionUpdate", out var acu) && acu as string == "available_commands_update")
            {
                if (ac.TryGetValue("availableCommands", out var list) && list is IEnumerable cmds)
                    lock (s.Acp.Commands)
                    {
                        s.Acp.Commands.Clear();
                        foreach (var c in cmds.OfType<Dictionary<string, object>>())
                            if (c.TryGetValue("name", out var n) && n is string name) s.Acp.Commands.Add(name.TrimStart('/'));
                    }
                return;
            }
            if (method == "session/update" && prms?["update"] is Dictionary<string, object> cu && cu.TryGetValue("sessionUpdate", out var su) && su as string == "config_option_update")
            {
                AcpPickUpdate(s, cu);               // the agent changed model or effort itself (fallback, rate limit) - ChatModels.cs
                return;
            }
            if (method == "session/update" && prms?["update"] is Dictionary<string, object> u && s.Turn != null) AcpUpdate(s, u);
        }

        void AcpUpdate(Session s, Dictionary<string, object> u)
        {
            var kind = u.TryGetValue("sessionUpdate", out var k) ? k as string : null;
            var t = s.TurnSw?.Elapsed.TotalSeconds ?? 0;
            switch (kind)
            {
                case "agent_message_chunk":
                    if (u.TryGetValue("content", out var co) && co is Dictionary<string, object> c && c.TryGetValue("text", out var tx) && tx is string raw
                        && StripThink(s.Acp, raw) is string text && text.Length > 0)
                    {
                        s.Answer.Append(text);
                        AgentAppend(text);
                        ProxyHint(text);
                        s.Acp.LastNewline = text.EndsWith("\n");
                    }
                    break;
                case "tool_call":
                {
                    // one compact line per call (ChatView.cs): ◐ while it runs, ✓ / ✗ with the result and the time afterwards
                    var id = u.TryGetValue("toolCallId", out var ti) ? ti as string : "";
                    var title = (u.TryGetValue("title", out var to) ? to as string : null) ?? "tool";
                    s.Acp.ToolTitles[id ?? ""] = title;
                    var input = u.TryGetValue("rawInput", out var ri) ? ri as Dictionary<string, object> : null;
                    AgentAppend((s.Acp.LastNewline ? "" : "\n") + ToolStart(id, title, input, t));
                    s.Acp.LastNewline = true;
                    break;
                }
                case "tool_call_update":
                {
                    var st = u.TryGetValue("status", out var so) ? so as string : null;
                    if (st == "completed" || st == "failed")
                    {
                        var id = u.TryGetValue("toolCallId", out var ti) ? ti as string : "";
                        ToolEnd(id, st == "completed", ContentText(u), t);
                    }
                    break;
                }
                case "plan":            // the agent's task list: {"entries":[{"content":..,"priority":..,"status":..}]} (ChatRecord.cs)
                    if (u.TryGetValue("entries", out var entries)) RecordPlan(entries);
                    break;
                case "usage_update":
                    if (u.TryGetValue("used", out var used) && u.TryGetValue("size", out var size))
                    {
                        s.Acp.Usage = $"context {Convert.ToInt64(used) / 1000}k of {Convert.ToInt64(size) / 1000}k";
                        TokensAcpContext(Convert.ToInt64(used), Convert.ToInt64(size));       // ChatTokens.cs
                    }
                    break;
            }
        }

        /// <summary>A local model server that loaded the model with too small a context (LM Studio "n_keep >= n_ctx", Ollama,
        /// llama.cpp "context length"): a hint what to do - the first question alone needs about 14k tokens with TcAgent's tools.</summary>
        static string ContextTooSmall(string error)
        {
            if (string.IsNullOrEmpty(error)) return "";
            var m = System.Text.RegularExpressions.Regex.Match(error, @"n_ctx\s*[:=]\s*(\d+)");
            if (!m.Success && !System.Text.RegularExpressions.Regex.IsMatch(error, @"context (length|window|size)|exceeds? the (maximum )?context|maximum context", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return "";
            return "\n\nThe model was loaded with too small a context" + (m.Success ? $" ({m.Groups[1].Value} tokens)" : "") +
                   ". TcAgent's tools and instructions alone need about 14k tokens: load the model with a context length of 32768 " +
                   "(LM Studio: Developer > model settings > Context Length, then reload it - also set it as the model's default, " +
                   "otherwise a model loaded on demand gets 4096; Ollama: OLLAMA_CONTEXT_LENGTH=32768). Then click New chat. See docs/OFFLINE.md.";
        }

        // "tcagent-tc_status" / "tc_status (MCP: tcagent)" / a title with the arguments -> a short line
        static string ToolTitle(Dictionary<string, object> u)
        {
            var title = (u.TryGetValue("title", out var to) ? to as string : null) ?? "tool";
            title = System.Text.RegularExpressions.Regex.Replace(title, @"^(?:tcagent[-_/:.]|mcp__tcagent__)", "");
            if (u.TryGetValue("rawInput", out var ri) && ri is Dictionary<string, object> d && d.Count > 0 && title.IndexOf(' ') < 0)
                title += " " + string.Join(", ", d.Take(4).Select(kv => kv.Key + "=" + Short(ArgText(kv.Value), 60)));
            return Short(title, 160);
        }

        // the text of an update: "content":[{"type":"content","content":{"type":"text","text":".."}}] or "rawOutput"
        static string ContentText(Dictionary<string, object> u)
        {
            var parts = new List<string>();
            if (u.TryGetValue("content", out var co) && co is IEnumerable items)
                foreach (var it in items.OfType<Dictionary<string, object>>())
                    if (it.TryGetValue("content", out var inner) && inner is Dictionary<string, object> c && c.TryGetValue("text", out var tx) && tx is string text) parts.Add(text);
            if (parts.Count == 0 && u.TryGetValue("rawOutput", out var ro) && ro != null) parts.Add(ro as string ?? Js().Serialize(ro));
            return string.Join("\n", parts);
        }

        // session/request_permission: options allow_once / allow_always / reject_once / reject_always -> the permission card
        void AcpPermission(Session s, object reqId, Dictionary<string, object> prms)
        {
            var options = (prms != null && prms.TryGetValue("options", out var oo) ? oo as IEnumerable : null)?.OfType<Dictionary<string, object>>().ToList() ?? new List<Dictionary<string, object>>();
            string Opt(string kindPrefix) => options.Where(o => (o.TryGetValue("kind", out var k) ? k as string : "").StartsWith(kindPrefix))
                                                    .Select(o => o.TryGetValue("optionId", out var id) ? id as string : null).FirstOrDefault();
            var call = prms != null && prms.TryGetValue("toolCall", out var tc) ? tc as Dictionary<string, object> : null;
            var title = call != null ? ToolTitle(call) : "a tool";
            var input = call != null && call.TryGetValue("rawInput", out var ri) ? ri as Dictionary<string, object> : null;
            var always = options.FirstOrDefault(o => (o.TryGetValue("kind", out var k) ? k as string : "") == "allow_always");
            var choice = AskPermission(title, null, null, input, always != null ? (always.TryGetValue("name", out var n) ? n as string : "always") : null, s.Be.Name);
            var pick = choice == "session" ? Opt("allow_always") ?? Opt("allow") : choice == "once" ? Opt("allow_once") ?? Opt("allow") : Opt("reject_once") ?? Opt("reject");
            var outcome = pick != null ? new Dictionary<string, object> { ["outcome"] = "selected", ["optionId"] = pick } : new Dictionary<string, object> { ["outcome"] = "cancelled" };
            _ = AcpWrite(s, new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = reqId, ["result"] = new Dictionary<string, object> { ["outcome"] = outcome } }, "the answer to its request")
                    .ContinueWith(t => { _ = t.Exception; });
        }

        async Task SendAcp(Backend be, string text, string ctx)
        {
            var warm = sess != null && !sess.Exited && sess.Be == be && sess.Acp?.SessionId != null;
            if (!warm) status.Text = $"{be.Name} is starting ...";
            var s = await EnsureSession(be);
            await AcpOpen(s);
            s.Answer.Clear(); s.Summary = null; s.Acp.LastNewline = true; s.Acp.Usage = null; s.Acp.InThink = s.Acp.SkipNl = false; s.Acp.Hold = "";
            s.TurnSw = Stopwatch.StartNew();
            s.Turn = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var prompt = compacting ? text : BuildPrompt(text, ctx, followUp: s.Greeted, askTool: true);
            if (!compacting) s.Greeted = true;
            StartAgent(be.Name);
            string stop;
            try
            {
                var r = await AcpCall(s, "session/prompt", new Dictionary<string, object>
                {
                    ["sessionId"] = s.Acp.SessionId,
                    ["prompt"] = new object[] { new Dictionary<string, object> { ["type"] = "text", ["text"] = prompt } }
                });
                stop = r.TryGetValue("stopReason", out var sr) ? sr as string : "end_turn";
                TokensAcpResult(r);                                                         // ChatTokens.cs
                if (!s.Acp.InThink && s.Acp.Hold.Length > 0) { s.Answer.Append(s.Acp.Hold); AgentAppend(s.Acp.Hold); }    // "<" at the very end
                s.Acp.Hold = "";
            }
            catch (Exception ex)
            {
                string err; lock (s.Err) err = s.Err.ToString().Trim();
                FlushAgent();
                SystemLine($"{be.Name}: {ex.Message}" + (s.Exited && err.Length > 0 ? "\n" + Tail(err, 2500) : "") + ContextTooSmall(ex.Message), true);
                doneText = s.Exited ? "Session ended - the next question starts a new one." : "Error - see the conversation.";
                SetState(be, "error", ex.Message);
                if (s.Exited && sess == s) sess = null;
                s.Turn = null;
                return;
            }
            s.Turn = null;
            var answer = s.Answer.ToString();
            if (stop == "cancelled") SystemLine("⊘ Stopped by you.");
            else if (stop != "end_turn") SystemLine($"{be.Name} stopped: {stop}", true);
            doneText = Done(s.TurnSw.Elapsed.TotalSeconds) + (s.Acp.Usage != null ? " · " + s.Acp.Usage : "");
            if (stop == "end_turn") ChatSounds.TurnEnded(s.TurnSw.Elapsed);     // the "done" notice after a long turn (ChatSounds.cs)
            if (answer.Trim().Length > 0 && !compacting) history.Add(new KeyValuePair<string, string>(text, answer.Trim()));
        }

        /// <summary>Stop: session/cancel - the agent ends the turn, the session stays open.</summary>
        void AcpCancel(Session s)
        {
            AcpWrite(s, new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["method"] = "session/cancel", ["params"] = new Dictionary<string, object> { ["sessionId"] = s.Acp.SessionId } }, "the stop request")
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { if (sess == s) KillSession(); })), TaskContinuationOptions.OnlyOnFaulted);
            CancelOpenCards();
        }
    }
}
