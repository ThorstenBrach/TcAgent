// TcAgent Chat - what "codex exec" needs so that the tools of TcAgent run from the chat (TcAgent#10).
// Codex asks for its own approval before a tool of an MCP server; "codex exec" cannot show that question and cancels the
// call before TcAgent sees it ("interactive approval is unavailable in exec mode"). So the chat approves the tools of
// TcAgent for its own Codex runs, like "--allow-tool tcagent" for Copilot. TcAgent's own confirmation (Confirm.cs) stays.
// Codex also hands only a fixed list of environment variables to an MCP server: the ones the chat sets are named here.
// "--json" gives one event per line while Codex works: without it the answer comes only after the process has shut down, which
// can take minutes (TcAgent-internal#644).
// Pure logic (no WPF), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    internal static class CodexArgs
    {
        const string Server = "mcp_servers.tcagent.";

        /// <summary>The arguments of the Codex backend with the approval and the environment variables for TcAgent.
        /// Unchanged for anything but "codex exec", for settings the user wrote into the arguments, and when TcAgent is not
        /// registered in Codex (<paramref name="configToml"/>): Codex refuses settings of a server it does not know.</summary>
        public static string ForChat(string args, string configToml)
        {
            args = args ?? "";
            var exec = Regex.Match(args, @"^\s*(exec|e)(?=\s|$)");
            if (!exec.Success) return args;
            var add = IsJson(args) ? "" : " --json";
            if (!Registered(configToml)) return args.Insert(exec.Index + exec.Length, add);
            if (!args.Contains(Server + "default_tools_approval_mode")) add += " -c " + Server + "default_tools_approval_mode=approve";
            // TOML literal strings ('...') without blanks: no quoting on the Windows command line
            if (!args.Contains(Server + "env_vars")) add += " -c " + Server + "env_vars=['TCAGENT_CLIENT','TCAGENT_VS_PID','TCAGENT_QUESTION_FILE']";
            return args.Insert(exec.Index + exec.Length, add);
        }

        /// <summary>Whether Codex writes its events as JSON lines (CodexEvent).</summary>
        public static bool IsJson(string args) => Regex.IsMatch(args ?? "", @"(^|\s)--(experimental-)?json(\s|$)");

        /// <summary>Whether config.toml has the section [mcp_servers.tcagent] (written by setup-clients.ps1).</summary>
        public static bool Registered(string configToml) =>
            Regex.IsMatch(configToml ?? "", @"^[ \t]*\[[ \t]*mcp_servers[ \t]*\.[ \t]*(tcagent|""tcagent""|'tcagent')[ \t]*\]", RegexOptions.Multiline);
    }

    /// <summary>One event of "codex exec --json" as the chat needs it.</summary>
    internal sealed class CodexEvent
    {
        public string Text;                                 // a text of the agent
        public string Id, Tool;                             // a tool call starts (Tool set) or ends (Ended)
        public Dictionary<string, object> Input;
        public bool Ended, Ok;
        public string Result;
        public bool Done;                                   // the turn has ended ...
        public string Error;                                // ... with this error; without Done only a notice (e.g. "reconnecting")

        static string S(IDictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as string : null;
        static Dictionary<string, object> D(IDictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;

        /// <summary>The event of a line (its JSON as dictionaries and lists); null for events without use for the chat.</summary>
        public static CodexEvent Of(Dictionary<string, object> e)
        {
            var type = S(e, "type");
            if (type == "turn.completed") return new CodexEvent { Done = true };
            if (type == "turn.failed") return new CodexEvent { Done = true, Error = S(D(e, "error"), "message") ?? "the turn failed" };
            if (type == "error") return new CodexEvent { Error = S(e, "message") };
            var item = D(e, "item");
            bool start = type == "item.started", end = type == "item.completed";
            if (item == null || !start && !end) return null;
            var kind = S(item, "type");
            if (kind == "agent_message") return end && !string.IsNullOrWhiteSpace(S(item, "text")) ? new CodexEvent { Text = S(item, "text") } : null;
            if (kind == "error") return end ? new CodexEvent { Error = S(item, "message") } : null;
            var r = new CodexEvent { Id = S(item, "id"), Ended = end, Ok = S(item, "status") != "failed" && S(item, "status") != "declined" };
            switch (kind)
            {
                case "mcp_tool_call":
                    r.Tool = S(item, "tool");
                    r.Input = D(item, "arguments");
                    var content = D(item, "result") is Dictionary<string, object> res && res.TryGetValue("content", out var c) ? c as IEnumerable : null;
                    r.Result = S(D(item, "error"), "message")
                        ?? string.Join("\n", (content?.OfType<Dictionary<string, object>>() ?? Enumerable.Empty<Dictionary<string, object>>()).Select(x => S(x, "text")).Where(x => x != null));
                    return r;
                case "command_execution":
                    r.Tool = "shell";
                    r.Input = new Dictionary<string, object> { ["command"] = S(item, "command") };
                    r.Result = S(item, "aggregated_output");
                    return r;
                case "web_search":
                    r.Tool = "web_search";
                    r.Input = new Dictionary<string, object> { ["query"] = S(item, "query") };
                    return r;
                case "file_change":
                    r.Tool = "file_change";
                    return r;
                default: return null;                       // reasoning, to-do list ...
            }
        }
    }
}
