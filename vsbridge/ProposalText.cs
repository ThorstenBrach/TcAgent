// The text of a refactoring proposal (tc_refactor, src/Refactor.cs) taken apart for the card in the chat and the dialog:
// what changes, reason, affected objects, warnings, comparison (TcAgent-internal#698). The text stays what it was, so an older
// server and the other AI clients that show it as it is keep working. Pure, no WPF (tested in ProposalTextTests.cs).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    internal sealed class ProposalText
    {
        public sealed class Line { public char Sign; public string Text; public int No; }      // Sign: ' ', '-', '+', '~' = lines left out, '!' = a note

        public sealed class Part { public string Path, Name; public readonly List<Line> Lines = new List<Line>(); }

        public int Number, Count;
        /// <summary>"Rename", "Rename DUT", or the whole title when nothing is renamed (From and To are null then).</summary>
        public string What, From, To;
        public readonly List<string> Notes = new List<string>(), Affected = new List<string>(), Warnings = new List<string>();
        public string Reason;
        public readonly List<Part> Parts = new List<Part>();
        /// <summary>The comparison was cut off by the server.</summary>
        public bool Cut;

        static readonly Regex Head = new Regex(@"^Change (\d+) of (\d+): (.+)$"), Renamed = new Regex(@"^(Rename(?: [a-z_]+)?) (\S+) -> (\S+)$"),
                              Object = new Regex(@"^--- (.+) \((declaration|implementation|sfc)\)$"), Hunk = new Regex(@"^@@ old line (\d+), new line (\d+) @@$"),
                              End = new Regex(@"^\.\.\. \(\d+ objects\)$");

        /// <summary>null = not such a text: show it as it is.</summary>
        public static ProposalText Parse(string text)
        {
            var all = (text ?? "").Replace("\r\n", "\n").Split('\n');
            var head = Head.Match(all[0]);
            if (!head.Success) return null;
            var p = new ProposalText { Number = int.Parse(head.Groups[1].Value), Count = int.Parse(head.Groups[2].Value), What = head.Groups[3].Value };
            var r = Renamed.Match(p.What);
            if (r.Success)
            {
                p.From = r.Groups[2].Value; p.To = r.Groups[3].Value;
                p.What = r.Groups[1].Value.Replace("dut", "DUT").Replace('_', ' ');
            }
            int i = 1;
            for (; i < all.Length && !StartsObject(all, i); i++)
            {
                var l = all[i].TrimEnd();
                if (l.Length == 0) continue;
                if (l.StartsWith("Affected: ", StringComparison.Ordinal)) p.Affected.AddRange(l.Substring(10).Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries));
                else if (l.StartsWith("Reason: ", StringComparison.Ordinal)) p.Reason = l.Substring(8);
                else if (l.StartsWith("WARNING: ", StringComparison.Ordinal)) p.Warnings.Add(l.Substring(9));
                else if (p.Reason != null && p.Warnings.Count == 0) p.Reason += "\n" + l;         // a reason of several lines
                else if (!(p.To != null && Says(l, p))) p.Notes.Add(l);
            }
            Part part = null;
            int oldNo = 0, newNo = 0;
            bool code = false;
            for (; i < all.Length; i++)
            {
                var l = all[i];
                if (End.IsMatch(l)) { p.Cut = true; continue; }
                if (StartsObject(all, i))
                {
                    var m = Object.Match(l);
                    p.Parts.Add(part = new Part { Path = m.Groups[1].Value, Name = m.Groups[2].Value });
                    code = false;
                    if (all[i + 1].EndsWith(" (old)", StringComparison.Ordinal)) i += 2;       // the two lines that name old and new
                    continue;
                }
                var h = Hunk.Match(l);
                if (h.Success)
                {
                    if (part.Lines.Count > 0) part.Lines.Add(new Line { Sign = '~' });
                    oldNo = int.Parse(h.Groups[1].Value); newNo = int.Parse(h.Groups[2].Value); code = true;
                    continue;
                }
                if (l.Length == 0) continue;            // the end of the text; an empty line of code has its sign in front
                if (!code) { part.Lines.Add(new Line { Sign = '!', Text = l.StartsWith("--- ", StringComparison.Ordinal) ? l.Substring(4) : l }); continue; }
                var c = l[0];
                if (c == '-') part.Lines.Add(new Line { Sign = c, Text = l.Substring(1), No = oldNo++ });
                else if (c == '+') part.Lines.Add(new Line { Sign = c, Text = l.Substring(1), No = newNo++ });
                else { part.Lines.Add(new Line { Sign = ' ', Text = l.Substring(1), No = newNo++ }); oldNo++; }
            }
            return p;
        }

        // "--- path (part)" with "--- part" below it - a removed line of code can look like the first one only
        static bool StartsObject(string[] all, int i)
        {
            if (i + 1 >= all.Length) return false;
            var m = Object.Match(all[i]);
            return m.Success && all[i + 1].StartsWith("--- " + m.Groups[2].Value, StringComparison.Ordinal);
        }

        // the line "old -> new" that only repeats the title
        static bool Says(string line, ProposalText p) => line == p.From + " -> " + p.To || line == p.From.Split('.').Last() + " -> " + p.To;
    }
}
