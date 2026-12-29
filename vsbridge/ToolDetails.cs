// What the "details" of a tool call show as a comparison: the old and the new text in its parameters (TcAgent-internal#698).
// Pure, no WPF (tested in ToolDetailsTests.cs); the view is in ChatToolDetails.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace TcAgentBridge
{
    internal static class ToolDetails
    {
        // the names the agents use for a passage and what replaces it (Edit, MultiEdit, tc_plc_write edits, str_replace ...)
        static readonly (string Old, string New)[] Names = { ("old_string", "new_string"), ("old_str", "new_str"), ("oldText", "newText"), ("oldString", "newString"), ("old", "new") };

        /// <summary>The passages old / new of the parameters; used = the parameters they stand in.</summary>
        public static List<(string Old, string New)> Passages(IDictionary<string, object> input, ICollection<string> used)
        {
            var found = new List<(string, string)>();
            if (input == null) return found;
            foreach (var (o, n) in Names)
                if (input.TryGetValue(o, out var a) && input.TryGetValue(n, out var b) && a is string from && b is string to)
                {
                    found.Add((from, to));
                    used?.Add(o); used?.Add(n);
                    break;
                }
            if (input.TryGetValue("edits", out var list) && list is IEnumerable items && !(list is string))
            {
                var entries = items.Cast<object>().ToList();
                var all = entries.OfType<IDictionary<string, object>>().Select(e => Passages(e, null)).ToList();
                // only when every entry is such a pair: nothing of the call may be missing in the details
                if (entries.Count > 0 && all.Count == entries.Count && all.All(x => x.Count == 1)) { found.AddRange(all.Select(x => x[0])); used?.Add("edits"); }
            }
            return found;
        }

        /// <summary>The changed lines with two lines around them; numbers = false: a passage, its place in the file is not known.</summary>
        public static List<ProposalText.Line> Compare(string before, string after, bool numbers)
        {
            var p = ProposalText.Parse("Change 1 of 1: -\n--- - (declaration)\n" + TcAgent.LineDiff.Unified(before, after, "declaration"));
            var lines = p.Parts.Count > 0 ? p.Parts[0].Lines : new List<ProposalText.Line>();
            if (!numbers) foreach (var l in lines) l.No = 0;
            return lines;
        }
    }
}
