// TcAgent Chat - the rules behind the action bar under an answer (TcAgent-internal#579): which tool calls of a turn changed
// something (Regenerate asks first then), the reasons of a 👎 (the same list as Ratings.cs of the server) and the follow-up
// prompt that lets the agent propose a lesson. Pure logic (no WPF), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    internal static class ChatTurnActions
    {
        /// <summary>The reasons of a 👎, in the order of the picker (= Ratings.Reasons of the server).</summary>
        public static readonly string[] Reasons =
        {
            "wrong code", "did not build", "wrong / missing tool used", "too slow", "too many tokens", "did not ask first",
            "changed too much", "misunderstood the task", "other"
        };

        // tools of the agent CLIs that change files or run commands
        static readonly HashSet<string> CliWriters = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "Write", "Edit", "MultiEdit", "NotebookEdit", "Bash", "PowerShell", "shell", "write_file", "replace", "run_shell_command", "apply_patch" };

        // a TcAgent tool (or its action) that changes the project, the target or files: the verb in its name or action
        static readonly Regex Verb = new Regex(@"(^|_)(write|create|delete|set|link|unlink|import|activate|rename|apply|add|remove|assign|save|download|online|start|stop|reset|install|uninstall|format|change|restore|move|promote|pull|resolve|new)($|_)",
                                               RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Whether a tool call changed something (conservative: unknown TcAgent verbs count as reading).</summary>
        public static bool IsWriting(string tool, string action = null)
        {
            if (string.IsNullOrEmpty(tool)) return false;
            if (CliWriters.Contains(tool)) return true;
            if (!(tool.StartsWith("tc_", StringComparison.OrdinalIgnoreCase) || tool.StartsWith("ads_", StringComparison.OrdinalIgnoreCase))) return false;
            if (!string.IsNullOrWhiteSpace(action)) return Verb.IsMatch(action.Trim());
            return Verb.IsMatch(tool.Substring(tool.IndexOf('_') + 1));
        }

        /// <summary>The action of a call from its short argument text ("action=write, path=...").</summary>
        public static string ActionOf(string args)
        {
            var m = Regex.Match(args ?? "", @"(?:^|,\s*)action=([A-Za-z_\-]+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>The changing calls of a turn as lines for the Regenerate question ("tc_plc_write ×2").</summary>
        public static List<string> WritingLines(IEnumerable<KeyValuePair<string, string>> calls) =>
            (calls ?? Enumerable.Empty<KeyValuePair<string, string>>())
                .Where(c => IsWriting(c.Key, ActionOf(c.Value)))
                .GroupBy(c => c.Key + (ActionOf(c.Value) is string a ? " action=" + a : ""))
                .Select(g => g.Key + (g.Count() > 1 ? " ×" + g.Count() : "")).ToList();

        /// <summary>The follow-up prompt after a 👎 with "Let the agent propose a lesson". English (knowledge rule).</summary>
        public static string LessonPrompt(IEnumerable<string> reasons, string comment)
        {
            var r = (reasons ?? Enumerable.Empty<string>()).ToList();
            return "I rated your last answer as not good" + (r.Count > 0 ? " (" + string.Join(", ", r) + ")" : "") +
                   (string.IsNullOrWhiteSpace(comment) ? "." : ": " + comment.Trim()) +
                   " Please analyse briefly what went wrong and propose ONE lesson that would avoid it next time. " +
                   "Show me the lesson text and ask with tc_ask_user before you save it with tc_lessons - do not save it without my yes. " +
                   "Write the lesson in English. Do not change the project now.";
        }

        /// <summary>The elapsed time of a turn: "0:07", "12:34", from one hour "1:02:03" (#588).</summary>
        public static string Elapsed(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
        }

        /// <summary>A new id for a question and its answer.</summary>
        public static string NewTurnId() => DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
    }
}
