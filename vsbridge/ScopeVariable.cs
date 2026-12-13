// TcAgentBridge - which variable the Inline-Scope shows for the cursor: the name chain under the caret (a.b[i]^.c); a formal
// parameter of a call ("Override" in "Power(Override := 100.0);", also an output "Done => x") becomes the parameter of the
// called instance (Power.Override). Pure text logic without WPF, so the tests compile it as well.
//
// SPDX-License-Identifier: MIT
using System;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    internal static class ScopeVariable
    {
        /// <summary>The variable under the caret, a formal parameter of a call with the instance in front; null when there is none.</summary>
        public static string At(string text, int caret)
        {
            var (name, start, end) = ChainAt(text, caret);
            if (name == null) return null;
            var callee = name.IndexOf('.') < 0 && name.IndexOf('[') < 0 && name.IndexOf('^') < 0 ? CalleeOfFormal(text, start, end) : null;
            return callee != null ? callee + "." + name : name;
        }

        /// <summary>The name chain under the caret: letters, digits, _, ., ^ and [index], with its place in the text.</summary>
        internal static (string Name, int Start, int End) ChainAt(string text, int caret)
        {
            caret = Math.Max(0, Math.Min(caret, text.Length));
            bool Part(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '^';
            int s = caret, e = caret, depth = 0;
            while (s > 0 && (Part(text[s - 1]) || text[s - 1] == ']' || text[s - 1] == '[' && depth > 0 || depth > 0))
            {
                var c = text[s - 1];
                if (c == ']') depth++; else if (c == '[') depth--;
                if (depth < 0) break;
                s--;
            }
            depth = 0;
            while (e < text.Length && (Part(text[e]) || text[e] == '[' || depth > 0))
            {
                if (text[e] == '[') depth++; else if (text[e] == ']') { depth--; if (depth < 0) break; }
                e++;
            }
            var raw = text.Substring(s, e - s);
            var name = raw.Trim('.', '^');
            int lead = raw.Length - raw.TrimStart('.', '^').Length;
            if (!Regex.IsMatch(name, @"^[A-Za-z_]") || StKeyword(name)) return (null, -1, -1);
            return (name, s + lead, s + lead + name.Length);
        }

        static bool StKeyword(string w) => Regex.IsMatch(w, @"^(IF|THEN|ELSE|ELSIF|END_IF|CASE|OF|END_CASE|FOR|TO|BY|DO|END_FOR|WHILE|END_WHILE|REPEAT|UNTIL|END_REPEAT|AND|OR|XOR|NOT|MOD|TRUE|FALSE|RETURN|EXIT|AND_THEN|OR_ELSE)$", RegexOptions.IgnoreCase);

        /// <summary>
        /// text[start..end] is followed by := or => and stands directly inside the brackets of a call "Inst(" (after "(" or ","):
        /// the instance (Inst, fbs[i].Inst ...); otherwise null - then it is a plain assignment or something else.
        /// </summary>
        internal static string CalleeOfFormal(string text, int start, int end)
        {
            if (!Regex.IsMatch(text.Substring(end), @"\A[ \t]*(:=|=>)")) return null;
            // backwards to the open bracket of the call at depth 0; a ; or an unbalanced ] ends the search
            int depth = 0, i = start - 1;
            bool sawSep = false;
            for (; i >= 0; i--)
            {
                char c = text[i];
                // comments are skipped: // up to the end of its line, (* ... *)
                int lc = LineCommentStart(text, i);
                if (lc >= 0) { i = lc; continue; }
                if (c == ')' && i > 0 && text[i - 1] == '*') { int o = text.LastIndexOf("(*", i - 1, StringComparison.Ordinal); if (o < 0) return null; i = o; continue; }
                if ((c == '\'' || c == '"') && i > 0) { int o = text.LastIndexOf(c, i - 1); if (o < 0) return null; i = o; continue; }
                if (c == ';') return null;
                if (c == ')' || c == ']') depth++;
                else if (c == '[') { if (depth == 0) return null; depth--; }
                else if (c == '(') { if (depth == 0) break; depth--; }
                else if (depth == 0 && !sawSep && !char.IsWhiteSpace(c))
                {
                    // directly before the formal name only "(" (handled above) or ","; anything else (THEN x :=) is no call
                    if (c != ',') return null;
                    sawSep = true;
                }
            }
            if (i < 0) return null;
            // the callee right before the bracket: a name chain, possibly with indexes
            int e = i;
            while (e > 0 && char.IsWhiteSpace(text[e - 1]) && text[e - 1] != '\n') e--;
            var m = Regex.Match(text.Substring(0, e), @"([A-Za-z_]\w*(?:\s*\[[^\]]*\])?(?:\.[A-Za-z_]\w*(?:\s*\[[^\]]*\])?)*)\z");
            if (!m.Success || StKeyword(m.Value)) return null;
            return Regex.Replace(m.Value, @"\s+", "");
        }

        /// <summary>The start of the // comment that position i lies in, or -1 (a // inside a string is not looked at).</summary>
        static int LineCommentStart(string text, int i)
        {
            int ls = i > 0 ? text.LastIndexOf('\n', i - 1) + 1 : 0;
            int c = text.IndexOf("//", ls, StringComparison.Ordinal);
            return c >= 0 && c <= i && c < (text.IndexOf('\n', ls) is int nl && nl >= 0 ? nl : text.Length) ? c : -1;
        }
    }
}
