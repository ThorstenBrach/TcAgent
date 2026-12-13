// TcAgentBridge - which condition stands at the cursor of an ST editor: the selection, an IF/ELSIF/WHILE/UNTIL up to
// THEN/DO/;, the input of a call ("Halt(Axis := Axis, Execute := NOT Run AND Power.Status);" - the expression after := of the
// parameter at the cursor), or a boolean assignment. Pure text logic without WPF, so the tests compile it as well.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    internal static class ConditionSpan
    {
        static readonly Regex Logic = new Regex(@"\b(AND|OR|XOR|NOT|AND_THEN|OR_ELSE)\b", RegexOptions.IgnoreCase);

        /// <summary>The condition around the caret with its place in the text (start, length; start -1 = a selection that is not found again).</summary>
        public static (string Cond, int Line, int Start, int Length) At(string text, int caret, string selected)
        {
            int LineOf(int idx) => text.Take(Math.Max(0, Math.Min(idx, text.Length))).Count(c => c == '\n');
            caret = Math.Max(0, Math.Min(caret, text.Length));
            if (!string.IsNullOrWhiteSpace(selected) && selected.Trim().Length > 0)
            {
                // the occurrence at the caret (the same text may stand more than once), without the blanks around it
                int at = -1;
                for (int i = text.IndexOf(selected, StringComparison.Ordinal); i >= 0; i = text.IndexOf(selected, i + 1, StringComparison.Ordinal))
                    if (at < 0 || Math.Abs(i - caret) < Math.Abs(at - caret) || i <= caret && caret <= i + selected.Length) { at = i; if (i <= caret && caret <= i + selected.Length) break; }
                if (at < 0) return (selected, 0, -1, 0);
                var lead = selected.Length - selected.TrimStart().Length;
                return (selected, LineOf(at + lead), at + lead, selected.Trim().Length);
            }
            foreach (Match m in Regex.Matches(text, @"(?is)\b(IF|ELSIF|WHILE|UNTIL)\b.*?(\bTHEN\b|\bDO\b|;)"))
                if (m.Index <= caret && caret <= m.Index + m.Length + 1) return (m.Value, LineOf(m.Index), m.Index, m.Length);
            // a statement around the caret, also over several lines: from the ; before it to the ; after it
            int from = caret > 0 ? text.LastIndexOf(';', caret - 1) + 1 : 0;
            int to = text.IndexOf(';', caret);
            if (to < 0) return (null, 0, -1, 0);
            var stmt = text.Substring(from, to - from + 1);
            // what stands before the statement on its lines: THEN, ELSE, DO, a CASE label, comments
            var head = Regex.Match(stmt, @"(?ism)\A.*(\bTHEN\b|\bELSE\b|\bDO\b|\bREPEAT\b|\bOF\b|^[ \t]*[\w.#]+(?:[ \t]*(?:,|\.\.)[ \t]*[\w.#]+)*[ \t]*:(?!=)[ \t]*\r?$)");
            int cut = head.Success ? head.Length : 0;
            // comments, pragmas ({warning ...}) and blank lines before the statement
            var lead2 = Regex.Match(stmt.Substring(cut), @"\A(\s*(//[^\n]*\n|\(\*.*?\*\)|\{[^}]*\}))*\s*", RegexOptions.Singleline);
            int stmtAt = from + cut + lead2.Length;
            stmt = text.Substring(stmtAt, to + 1 - stmtAt);
            var call = CallInput(text, stmtAt, to, caret);
            if (call.Start >= 0) return (text.Substring(call.Start, call.Length), LineOf(call.Start), call.Start, call.Length);
            if (stmt.Contains(":=") && Logic.IsMatch(stmt))
            {
                var t = stmt.Trim();
                return (t, LineOf(stmtAt), stmtAt, t.Length);
            }
            return (null, 0, -1, 0);
        }

        /// <summary>
        /// The statement text[start..semi] is a call "Name(p := expr, q => out, ...);": the expression of the input at the caret when it
        /// holds logic, otherwise of the first input that does. (-1, 0) when it is no call or no input holds logic.
        /// </summary>
        internal static (int Start, int Length) CallInput(string text, int start, int semi, int caret)
        {
            var name = new Regex(@"\G[A-Za-z_][\w.\[\]^]*\s*\(").Match(text, start);
            if (!name.Success) return (-1, 0);
            // the parameters at depth 1, split at commas; strings and comments are skipped
            var args = new List<(int From, int To)>();
            int depth = 1, argFrom = name.Index + name.Length, close = -1;
            for (int i = argFrom; i < semi && close < 0; i++)
            {
                char c = text[i];
                if (c == '\'' || c == '"') { int e = text.IndexOf(c, i + 1); i = e < 0 ? semi : e; continue; }
                if (c == '(' && i + 1 < semi && text[i + 1] == '*') { int e = text.IndexOf("*)", i + 2, StringComparison.Ordinal); i = e < 0 ? semi : e + 1; continue; }
                if (c == '/' && i + 1 < semi && text[i + 1] == '/') { int e = text.IndexOf('\n', i); i = e < 0 ? semi : e; continue; }
                if (c == '(' || c == '[') depth++;
                else if (c == ')' || c == ']') { if (--depth == 0) { args.Add((argFrom, i)); close = i; } }
                else if (c == ',' && depth == 1) { args.Add((argFrom, i)); argFrom = i + 1; }
            }
            // only "Name( ... ) ;" - anything after the closing bracket (x := F(a) AND b;) is no call statement
            if (close < 0 || text.Substring(close + 1, semi - close - 1).Trim().Length > 0) return (-1, 0);
            (int Start, int Length)? Input((int From, int To) a)
            {
                var m = new Regex(@"\G\s*(?:(?://[^\n]*\n|\(\*.*?\*\))\s*)*[A-Za-z_]\w*\s*:=", RegexOptions.Singleline).Match(text, a.From);
                if (!m.Success || m.Index + m.Length > a.To) return null;
                var expr = text.Substring(m.Index + m.Length, a.To - m.Index - m.Length);
                // trailing comments (the comment of the parameter line) and blanks do not belong to the expression
                var core = Regex.Replace(expr, @"(\s*(//[^\n]*|\(\*(?:(?!\*\)).)*\*\)))+\s*\z|\s+\z", "", RegexOptions.Singleline);
                int lead = core.Length - core.TrimStart().Length;
                core = core.Trim();
                if (core.Length == 0 || !Logic.IsMatch(core)) return null;
                return (m.Index + m.Length + lead, core.Length);
            }
            foreach (var a in args)
                if (a.From <= caret && caret <= a.To) { var hit = Input(a); if (hit != null) return hit.Value; break; }
            foreach (var a in args) { var hit = Input(a); if (hit != null) return hit.Value; }
            return (-1, 0);
        }
    }
}
