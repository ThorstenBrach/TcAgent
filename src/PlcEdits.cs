// Partial changes of a text part of a PLC object: tc_plc_write with `edits` replaces single passages instead of the whole
// declaration or implementation. Shared with the extension (the diff of the chat), so no JSON and no TwinCAT types here.
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TcAgent
{
    /// <summary>One replacement: Old must occur exactly once in the part.</summary>
    public sealed class PlcEdit
    {
        public const string Declaration = "declaration", Implementation = "implementation";
        public string Part, Old, New;

        /// <summary>From the fields of one entry of `edits` (get returns null for a missing field).</summary>
        public static PlcEdit From(Func<string, string> get, int number)
        {
            string part;
            switch ((get("part") ?? "").Trim().ToLowerInvariant())
            {
                case "declaration": case "decl": part = Declaration; break;
                case "implementation": case "impl": part = Implementation; break;
                default: throw new Exception($"edit {number}: part must be declaration or implementation - nothing was written");
            }
            var old = get("old");
            if (string.IsNullOrEmpty(old)) throw new Exception($"edit {number}: old is missing (the existing text to replace) - nothing was written");
            var @new = get("new") ?? throw new Exception($"edit {number}: new is missing (\"\" deletes the passage) - nothing was written");
            return new PlcEdit { Part = part, Old = old, New = @new };
        }
    }

    public static class PlcEdits
    {
        /// <summary>The text of one part after its edits, applied in order. Throws when an old text is not there exactly once;
        /// the caller writes only after every part went through, so the edits of a call apply all or not at all.
        /// Line ends do not matter (the IDE uses CR LF, agents send LF), everything else is compared exactly.</summary>
        /// <param name="lines">The line of each edit, for the result.</param>
        public static string Apply(string part, string text, IList<PlcEdit> edits, List<int> lines = null)
        {
            bool crlf = (text ?? "").Contains("\r\n");
            var t = Lf(text);
            for (int i = 0; i < edits.Count; i++)
            {
                if (edits[i].Part != part) continue;
                string old = Lf(edits[i].Old), @new = Lf(edits[i].New);
                if (old == @new) throw new Exception($"edit {i + 1}: old and new are the same - nothing was written");
                var hits = Hits(t, old);
                if (hits.Count == 0) throw new Exception($"edit {i + 1}: old was not found in the {part} - nothing was written. {Nearest(t, old)}");
                if (hits.Count > 1)
                    throw new Exception($"edit {i + 1}: old occurs {hits.Count} times in the {part} (lines {string.Join(", ", hits.Take(10).Select(h => LineOf(t, h)))}" +
                                        $"{(hits.Count > 10 ? ", ..." : "")}) - nothing was written. Take in neighbouring text until it is unique.");
                lines?.Add(LineOf(t, hits[0]));
                t = t.Substring(0, hits[0]) + @new + t.Substring(hits[0] + old.Length);
            }
            return crlf ? t.Replace("\n", "\r\n") : t;
        }

        /// <summary>"2 edits: declaration line 3; implementation line 1".</summary>
        public static string Summary(IList<int> declaration, IList<int> implementation)
        {
            int n = declaration.Count + implementation.Count;
            var parts = new[] { (PlcEdit.Declaration, declaration), (PlcEdit.Implementation, implementation) }.Where(p => p.Item2.Count > 0)
                .Select(p => $"{p.Item1} line{(p.Item2.Count == 1 ? "" : "s")} {string.Join(", ", p.Item2)}");
            return $"{n} edit{(n == 1 ? "" : "s")}: {string.Join("; ", parts)}";
        }

        /// <summary>Only the passages, old and new - for a diff when the edits do not fit the saved file (the object has changes
        /// in the IDE that are not saved yet).</summary>
        public static (string Old, string New) Passages(IList<PlcEdit> edits)
        {
            string All(Func<PlcEdit, string> text) => string.Concat(edits.Select((e, i) => $"(* Edit {i + 1}, {e.Part} *)\n{Lf(text(e)).TrimEnd('\n')}\n\n"));
            return (All(e => e.Old), All(e => e.New));
        }

        static string Lf(string s) => (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

        static List<int> Hits(string text, string old)
        {
            var hits = new List<int>();
            for (int p = text.IndexOf(old, StringComparison.Ordinal); p >= 0; p = text.IndexOf(old, p + 1, StringComparison.Ordinal)) hits.Add(p);
            return hits;
        }

        static int LineOf(string text, int pos) => text.Take(pos).Count(c => c == '\n') + 1;

        // most misses are only other blanks, tabs or upper/lower case: show the text as it really is, so that the next try fits
        static string Nearest(string text, string old)
        {
            const string again = "Read the object again (tc_plc_read) and copy the passage exactly.";
            var (t, map) = Squeeze(text);
            var (o, _) = Squeeze(old);
            if (o.Length == 0) return again;
            int p = t.IndexOf(o, StringComparison.OrdinalIgnoreCase);
            if (p < 0) return again;
            int from = map[p], to = map[p + o.Length - 1] + 1;
            if (to - from > 2000) return $"A passage from line {LineOf(text, from)} differs only in blanks or upper/lower case. {again}";
            while (from > 0 && (text[from - 1] == ' ' || text[from - 1] == '\t')) from--;     // with its indentation
            return $"Only blanks or upper/lower case differ; the text at line {LineOf(text, from)} is:\n{text.Substring(from, to - from)}";
        }

        // without white space, with the position of every character that is left
        static (string Text, List<int> Map) Squeeze(string s)
        {
            var sb = new StringBuilder(); var map = new List<int>();
            for (int i = 0; i < s.Length; i++) if (!char.IsWhiteSpace(s[i])) { sb.Append(s[i]); map.Add(i); }
            return (sb.ToString(), map);
        }
    }
}
