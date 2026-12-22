// TcAgent Chat - what "codex exec" needs so that the tools of TcAgent run from the chat (TcAgent#10).
// Codex asks for its own approval before a tool of an MCP server; "codex exec" cannot show that question and cancels the
// call before TcAgent sees it ("interactive approval is unavailable in exec mode"). So the chat approves the tools of
// TcAgent for its own Codex runs, like "--allow-tool tcagent" for Copilot. TcAgent's own confirmation (Confirm.cs) stays.
// Codex also hands only a fixed list of environment variables to an MCP server: the ones the chat sets are named here.
// Pure logic (no WPF), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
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
            if (!exec.Success || !Registered(configToml)) return args;
            var add = "";
            if (!args.Contains(Server + "default_tools_approval_mode")) add += " -c " + Server + "default_tools_approval_mode=approve";
            // TOML literal strings ('...') without blanks: no quoting on the Windows command line
            if (!args.Contains(Server + "env_vars")) add += " -c " + Server + "env_vars=['TCAGENT_CLIENT','TCAGENT_VS_PID','TCAGENT_QUESTION_FILE']";
            return args.Insert(exec.Index + exec.Length, add);
        }

        /// <summary>Whether config.toml has the section [mcp_servers.tcagent] (written by setup-clients.ps1).</summary>
        public static bool Registered(string configToml) =>
            Regex.IsMatch(configToml ?? "", @"^[ \t]*\[[ \t]*mcp_servers[ \t]*\.[ \t]*(tcagent|""tcagent""|'tcagent')[ \t]*\]", RegexOptions.Multiline);
    }
}
