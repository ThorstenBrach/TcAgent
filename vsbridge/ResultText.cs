// The result of a tool call taken apart for its "details" in the chat (TcAgent-internal#699): headings, "Label: value" lines,
// tree paths, sentences - and code, logs and output in columns, which stay as they are. When in doubt a line is code: then
// nothing of it is lost or moved. Pure, no WPF (tested in ResultTextTests.cs); the view is in ChatToolDetails.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    internal static class ResultText
    {
        internal enum Kind { Text, Head, Fact, Path, Code }

        internal sealed class Part
        {
            public Kind Kind;
            public string Key = "";      // Head: the title; Fact: the label; Path: the text before the path
            public string Text = "";     // Fact: the value; Path: the text behind the path; Text and Code: the lines
            public string Path;          // Head and Path: the raw tree path
            public string Note = "";     // Head and Path: what stood in [ ]
            public int Indent;           // Path and Text: the depth
            public bool St;              // Code: Structured Text
        }

        // the output of these is a file, a console or a list of hits: never taken apart
        static readonly HashSet<string> Raw = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Bash", "PowerShell", "BashOutput", "Read", "Grep", "Glob", "NotebookRead", "Shell", "run_shell_command", "read_file", "view", "command_execution"
        };

        static readonly Regex HeadRx = new Regex(@"^(?:#{1,4} (?<t>.+)|--- (?<t>[^-].*?) ---)$");
        static readonly Regex FactRx = new Regex(@"^(?<k>[A-Z][\p{L}\p{N} ()/.&'+-]{1,38}):[ \t]+(?<v>\S.*)$");
        static readonly Regex LabelRx = new Regex(@"^(?<k>[A-Z][\p{L}\p{N} ()/.&'+-]{1,48}):$");
        static readonly Regex NoteRx = new Regex(@"\s*\[(?<n>[^\]]*)\]\s*");
        static readonly Regex ColumnsRx = new Regex(@"\S(?: {2,}|\t)\S");
        static readonly Regex CodeRx = new Regex(@";\s*(?://.*|\(\*.*)?$|:=|^\s*(?:[{}\[\]<|+@]|//|\(\*|\d+[\t→|:])|[│├└─]");

        /// <summary>The parts of a result. tool = the name of the tool without the prefix of the server.</summary>
        public static List<Part> Split(string tool, string result)
        {
            var parts = new List<Part>();
            var text = (result ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n');
            if (text.Length == 0) return parts;
            var start = text.TrimStart();
            if (Raw.Contains(tool ?? "")) { parts.Add(new Part { Kind = Kind.Code, Text = text }); return parts; }
            if ((start[0] == '{' || start[0] == '[') && (text.TrimEnd().EndsWith("}") || text.TrimEnd().EndsWith("]")))
            { parts.Add(new Part { Kind = Kind.Code, Text = text.IndexOf('\n') < 0 ? Indent(text) : text }); return parts; }

            var lines = text.Split('\n');
            var kinds = new Kind[lines.Length];
            var st = new bool[lines.Length];
            // code of the PLC: everything behind its heading, up to the next heading (or label, behind "Selected text:")
            var inSt = tool == "tc_plc_read" && !start.StartsWith("#");
            var untilLabel = false;
            var fence = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.TrimStart().StartsWith("```")) { fence = !fence; kinds[i] = Kind.Code; continue; }
                if (fence) { kinds[i] = Kind.Code; continue; }
                var h = HeadRx.Match(l);
                if (h.Success)
                {
                    kinds[i] = Kind.Head; untilLabel = false;
                    var t = h.Groups["t"].Value;
                    inSt = t == "Declaration" || t == "Implementation" || (l.StartsWith("### ") && t.Contains("[sub="));
                    continue;
                }
                var label = LabelRx.IsMatch(l);
                var fact = FactRx.Match(l);
                var isFact = fact.Success && (fact.Groups["k"].Value.Contains(" ") || !CodeRx.IsMatch(l));
                if (inSt && !(untilLabel && (label || isFact))) { kinds[i] = Kind.Code; st[i] = true; continue; }
                inSt = untilLabel = false;
                if (label)
                {
                    kinds[i] = Kind.Head;
                    if (l == "Selection:" || l == "Selected text:") inSt = untilLabel = true;
                }
                else if (OnePath(l, out _, out _)) kinds[i] = Kind.Path;
                else if (isFact) kinds[i] = Kind.Fact;
                else kinds[i] = l.Trim().Length > 0 && (CodeRx.IsMatch(l) || ColumnsRx.IsMatch(l.TrimStart())) ? Kind.Code : Kind.Text;
            }
            // a single other line inside code belongs to it
            for (var i = 1; i < lines.Length - 1; i++)
                if (kinds[i] != Kind.Code && kinds[i] != Kind.Head && kinds[i] != Kind.Path && kinds[i - 1] == Kind.Code && kinds[i + 1] == Kind.Code && st[i - 1] == st[i + 1])
                { kinds[i] = Kind.Code; st[i] = st[i - 1]; }

            Part last = null;
            var open = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i].TrimEnd();
                switch (kinds[i])
                {
                    case Kind.Code:
                        if (l.TrimStart().StartsWith("```")) { open = !open; last = null; continue; }
                        if (last?.Kind == Kind.Code && last.St == st[i]) last.Text += "\n" + l;
                        else parts.Add(last = new Part { Kind = Kind.Code, Text = l, St = st[i] });
                        continue;
                    case Kind.Head:
                    {
                        var h = HeadRx.Match(l);
                        var p = new Part { Kind = Kind.Head, Key = h.Success ? h.Groups["t"].Value : l.TrimEnd(':') };
                        if (OnePath(p.Key, out var at, out var n)) { p.Path = p.Key.Substring(at, n); p.Key = p.Key.Remove(at, n); }
                        if (h.Success) { p.Note = Notes(p.Key); p.Key = NoteRx.Replace(p.Key, " "); }
                        p.Key = p.Key.Trim();
                        parts.Add(p); last = null;
                        continue;
                    }
                    case Kind.Fact:
                    {
                        var f = FactRx.Match(l);
                        parts.Add(new Part { Kind = Kind.Fact, Key = f.Groups["k"].Value, Text = f.Groups["v"].Value }); last = null;
                        continue;
                    }
                    case Kind.Path:
                    {
                        OnePath(l, out var at, out var n);
                        var before = l.Substring(0, at);
                        var p = new Part { Kind = Kind.Path, Path = l.Substring(at, n), Indent = Depth(l) };
                        var behind = l.Substring(at + n);
                        // "[type=602 sub=0]" says nothing to a person, but the "[implementation line 12]" of a hit does
                        p.Note = string.Join(" ", new[] { Notes(before), Notes(behind) }.Where(x => x.Length > 0));
                        p.Key = NoteRx.Replace(before, " ").Trim().TrimStart('-', '*', '\u2022').Trim();
                        p.Text = NoteRx.Replace(behind, " ").Trim();
                        parts.Add(p); last = null;
                        continue;
                    }
                    default:
                        if (l.Trim().Length == 0) { if (last?.Kind != Kind.Code) last = null; else last.Text += "\n"; continue; }
                        var d = Depth(l);
                        if (last?.Kind == Kind.Text && last.Indent == d) last.Text += "\n" + l.Trim();
                        else parts.Add(last = new Part { Kind = Kind.Text, Text = l.Trim(), Indent = d });
                        continue;
                }
            }
            foreach (var p in parts.Where(p => p.Kind == Kind.Code)) p.Text = p.Text.Trim('\n');
            parts.RemoveAll(p => p.Kind == Kind.Code && p.Text.Trim().Length == 0);
            return parts;
        }

        static string Notes(string s) => string.Join(" ", NoteRx.Matches(s).Cast<Match>().Select(m => m.Groups["n"].Value.Trim()).Where(x => x.Length > 0));

        static int Depth(string l) => Math.Min(6, (l.Length - l.TrimStart().Length) / 2);

        // exactly one tree path in the line; a sentence with several ones stays a sentence
        static bool OnePath(string l, out int at, out int length)
        {
            var hits = TcAgent.TreePaths.Find(l);
            (at, length) = hits.Count == 1 ? hits[0] : (0, 0);
            if (hits.Count != 1) return false;
            // names have single spaces ("Plant Project"): two of them, or a "[", end the path of a list of hits
            var path = l.Substring(at, length);
            var end = path.IndexOf("  ", StringComparison.Ordinal);
            var note = path.IndexOf(" [", StringComparison.Ordinal);
            if (note >= 0 && (end < 0 || note < end)) end = note;
            if (end > 0) length = end;
            // a "Label: path" is a value, a path in the middle of a sentence is text
            var before = NoteRx.Replace(l.Substring(0, at), " ").Trim();
            return !before.EndsWith(":") && before.Split(' ').Length <= 4;
        }

        /// <summary>JSON in one line with line breaks and indentation, the values as they are.</summary>
        public static string Indent(string json)
        {
            var sb = new StringBuilder();
            var depth = 0;
            var text = false;
            void Line() => sb.Append('\n').Append(' ', Math.Max(0, depth) * 2);
            for (var i = 0; i < json.Length; i++)
            {
                var c = json[i];
                if (text)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length) sb.Append(json[++i]);
                    else if (c == '"') text = false;
                    continue;
                }
                if (c == '"') { text = true; sb.Append(c); }
                else if (c == '{' || c == '[')
                {
                    var j = i + 1;
                    while (j < json.Length && json[j] == ' ') j++;
                    if (j < json.Length && (json[j] == '}' || json[j] == ']')) { sb.Append(c).Append(json[j]); i = j; continue; }
                    sb.Append(c); depth++; Line();
                }
                else if (c == '}' || c == ']') { depth--; Line(); sb.Append(c); }
                else if (c == ',') { sb.Append(c); Line(); }
                else if (c == ':') sb.Append(": ");
                else if (c != ' ') sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>A long file path with its beginning and its end: D:\Work\...\POUs\Main.TcPOU.</summary>
        public static string ShortFile(string path, int max = 60)
        {
            if (path == null || path.Length <= max) return path;
            var steps = path.Split('\\');
            if (steps.Length < 5) return path;
            var end = steps[steps.Length - 1];
            var i = steps.Length - 2;
            var begin = steps[0].Length == 0 ? "\\\\" + steps[2] : steps[0] + "\\" + steps[1];      // \\server or D:\folder
            var first = steps[0].Length == 0 ? 2 : 1;
            while (i > first && begin.Length + 3 + end.Length + steps[i].Length + 1 <= max) end = steps[i--] + "\\" + end;
            return i == first ? path : begin + "\\\u2026\\" + end;
        }
    }
}
