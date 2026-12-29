// The previews of the TcAgent Knowledge window (TcAgent-internal#683): Markdown split into the parts the window draws.
// Pure, no WPF (tested in PreviewTextTests.cs); PreviewBox.cs draws the parts.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgentBridge
{
    enum PreviewKind { Heading, Text, Item, Code, Prose, Quote, Table, Rule, Facts }

    /// <summary>One part of a preview. Level: 1-6 of a heading, the indent of a list item. Mark: "•" or "1.".
    /// Text: the raw text with its inline Markdown (code and prose: as it is).</summary>
    sealed class PreviewPart
    {
        public PreviewKind Kind;
        public int Level;
        public string Mark, Text;
        public List<string[]> Rows;                     // Table
        public List<KeyValuePair<string, string>> Facts;  // the front matter of a skill, workflow or rule
    }

    static class PreviewText
    {
        static readonly Regex Fence = new Regex(@"^\s*(`{3,}|~{3,})\s*([\w+#-]*)[^`]*$");
        static readonly Regex HeadingLine = new Regex(@"^\s{0,3}(#{1,6})\s+(.*?)\s*#*\s*$");
        static readonly Regex ItemLine = new Regex(@"^(\s*)([-*+•]|\d+[.)])\s+(.*)$");
        static readonly Regex RuleLine = new Regex(@"^\s{0,3}([-*_])(\s*\1){2,}\s*$");
        static readonly Regex QuoteLine = new Regex(@"^\s{0,3}>\s?");
        static readonly Regex TableRule = new Regex(@"^\s*\|?[\s:|-]*-[\s:|-]*\|?\s*$");
        static readonly Regex BoldLine = new Regex(@"^\*\*([^*]+)\*\*:?$");

        /// <summary>Whether the file is shown as formatted text; everything else (JSON, scripts, ST) stays in the code font.</summary>
        public static bool IsMarkdown(string file)
        {
            var i = (file ?? "").LastIndexOf('.');
            var e = i < 0 ? "" : file.Substring(i).ToLowerInvariant();
            return e == ".md" || e == ".markdown";
        }

        /// <summary>keepBreaks: a line break in the text is one in the preview (issue texts, as on GitHub); otherwise the lines
        /// of a paragraph are joined (files wrapped at a fixed width).</summary>
        public static List<PreviewPart> Parse(string text, bool keepBreaks = false)
        {
            var lines = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF').Split('\n');
            var parts = new List<PreviewPart>();
            var i = FrontMatter(lines, parts);
            PreviewPart open = null;        // the paragraph or list item the next line continues
            for (; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Trim().Length == 0) { open = null; continue; }
                var f = Fence.Match(line);
                if (f.Success)
                {
                    open = null;
                    var end = f.Groups[1].Value;
                    var indent = line.Length - line.TrimStart().Length;
                    var code = new List<string>();
                    for (i++; i < lines.Length && !Closes(lines[i], end); i++) code.Add(Outdent(lines[i], indent));
                    var body = string.Join("\n", code).TrimEnd();
                    parts.Add(new PreviewPart { Kind = f.Groups[2].Value == "text" && IsProse(code) ? PreviewKind.Prose : PreviewKind.Code, Text = body });
                    continue;
                }
                if (QuoteLine.IsMatch(line))
                {
                    open = null;
                    var quote = new List<string>();
                    for (; i < lines.Length && QuoteLine.IsMatch(lines[i]); i++) quote.Add(QuoteLine.Replace(lines[i], "", 1));
                    i--;
                    parts.Add(new PreviewPart { Kind = PreviewKind.Quote, Text = string.Join(keepBreaks ? "\n" : " ", quote).Trim() });
                    continue;
                }
                if (RuleLine.IsMatch(line)) { open = null; parts.Add(new PreviewPart { Kind = PreviewKind.Rule }); continue; }
                var h = HeadingLine.Match(line);
                if (h.Success) { open = null; parts.Add(new PreviewPart { Kind = PreviewKind.Heading, Level = h.Groups[1].Length, Text = h.Groups[2].Value }); continue; }
                if (line.TrimStart().StartsWith("|", StringComparison.Ordinal))
                {
                    open = null;
                    var rows = new List<string[]>();
                    for (; i < lines.Length && lines[i].TrimStart().StartsWith("|", StringComparison.Ordinal); i++)
                        if (!TableRule.IsMatch(lines[i])) rows.Add(Cells(lines[i]));
                    i--;
                    if (rows.Count > 0) parts.Add(new PreviewPart { Kind = PreviewKind.Table, Rows = rows });
                    continue;
                }
                var li = ItemLine.Match(line);
                if (li.Success)
                {
                    var mark = li.Groups[2].Value;
                    parts.Add(open = new PreviewPart
                    {
                        Kind = PreviewKind.Item, Level = li.Groups[1].Value.Replace("\t", "    ").Length / 2,
                        Mark = char.IsDigit(mark[0]) ? mark : "•", Text = li.Groups[3].Value.TrimEnd()
                    });
                    continue;
                }
                if (open != null) { open.Text += (keepBreaks ? "\n" : " ") + line.Trim(); continue; }
                // a line of its own in bold is a heading ("**Details**" of an issue text)
                var b = BoldLine.Match(line.Trim());
                if (b.Success && (i + 1 >= lines.Length || lines[i + 1].Trim().Length == 0))
                { parts.Add(new PreviewPart { Kind = PreviewKind.Heading, Level = 3, Text = b.Groups[1].Value }); continue; }
                parts.Add(open = new PreviewPart { Kind = PreviewKind.Text, Text = line.Trim() });
            }
            return parts;
        }

        /// <summary>The issue text of a feedback report: its first line is the title.</summary>
        public static List<PreviewPart> ParseIssue(string text)
        {
            var parts = Parse(text, true);
            if (parts.Count > 0 && parts[0].Kind == PreviewKind.Text && !parts[0].Text.Contains("\n")) { parts[0].Kind = PreviewKind.Heading; parts[0].Level = 1; }
            return parts;
        }

        /// <summary>The contents of a backup: its file, then a heading per folder with the number of files. A skill, workflow or
        /// platform (a folder of its own) is one item with its files; files on the top level come first.</summary>
        public static List<PreviewPart> Contents(string zip, IEnumerable<string> paths)
        {
            var parts = new List<PreviewPart> { new PreviewPart { Kind = PreviewKind.Facts, Facts = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("File", zip) } } };
            void Item(string text) => parts.Add(new PreviewPart { Kind = PreviewKind.Item, Mark = "•", Text = text });
            var files = (paths ?? new string[0]).Select(p => (p ?? "").Replace('\\', '/').Split(new[] { '/' }, 2)).Where(p => p[0].Length > 0).ToList();
            foreach (var group in files.GroupBy(p => p.Length > 1 ? p[0] : "", StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                parts.Add(new PreviewPart { Kind = PreviewKind.Heading, Level = 3, Text = $"{(group.Key.Length == 0 ? "Top level" : Title(group.Key))} ({group.Count()})" });
                if (group.Key.Length == 0) { foreach (var f in group) Item(f[0]); continue; }
                var inner = group.Select(p => p[1].Split(new[] { '/' }, 2)).ToList();
                foreach (var f in inner.Where(p => p.Length == 1)) Item(f[0]);
                foreach (var folder in inner.Where(p => p.Length > 1).GroupBy(p => p[0], StringComparer.OrdinalIgnoreCase))
                    Item($"**{folder.Key}** – {string.Join(", ", folder.Select(p => p[1]))}");
            }
            return parts;
        }

        // "coding-rules" as "Coding rules"
        static string Title(string folder)
        {
            var t = folder.Replace('-', ' ');
            return char.ToUpperInvariant(t[0]) + t.Substring(1);
        }

        /// <summary>The text as a code block whatever it contains (a diff with ``` in it).</summary>
        public static string CodeBlock(string text, string language = "")
        {
            var longest = Regex.Matches(text ?? "", "`{3,}").Cast<Match>().Select(m => m.Length).DefaultIfEmpty(2).Max();
            var fence = new string('`', longest + 1);
            return $"{fence}{language}\n{text}\n{fence}";
        }

        // "---" key: value "---" at the beginning of a skill, workflow or rule; returns the first line after it
        static int FrontMatter(string[] lines, List<PreviewPart> parts)
        {
            if (lines[0].Trim() != "---") return 0;
            var end = Array.FindIndex(lines, 1, l => l.Trim() == "---");
            if (end < 0) return 0;
            var facts = new List<KeyValuePair<string, string>>();
            for (int i = 1; i < end; i++)
            {
                var m = Regex.Match(lines[i], @"^([\w.-]+):\s*(.*)$");
                if (m.Success) facts.Add(new KeyValuePair<string, string>(m.Groups[1].Value, Regex.IsMatch(m.Groups[2].Value, @"^[>|][+-]?\s*$") ? "" : Unquote(m.Groups[2].Value.Trim())));
                else if (facts.Count > 0 && lines[i].Trim().Length > 0)
                {
                    var last = facts[facts.Count - 1];
                    facts[facts.Count - 1] = new KeyValuePair<string, string>(last.Key, (last.Value + " " + lines[i].Trim()).Trim());
                }
                else if (lines[i].Trim().Length > 0) return 0;      // not a front matter
            }
            if (facts.Count > 0) parts.Add(new PreviewPart { Kind = PreviewKind.Facts, Facts = facts });
            return end + 1;
        }

        static string Unquote(string s) => s.Length > 1 && (s[0] == '"' || s[0] == '\'') && s[s.Length - 1] == s[0] ? s.Substring(1, s.Length - 2) : s;

        static bool Closes(string line, string fence)
        {
            var t = line.Trim();
            return t.Length >= fence.Length && t.All(c => c == fence[0]);
        }

        static string Outdent(string line, int n)
        {
            var i = 0;
            while (i < n && i < line.Length && line[i] == ' ') i++;
            return line.Substring(i);
        }

        // sentences, not columns: nothing indented or aligned with spaces
        static bool IsProse(List<string> lines) => !lines.Any(l => l.StartsWith(" ", StringComparison.Ordinal) || l.Contains("\t") || l.TrimEnd().Contains("  "));

        // the cells of a row; a | in `code` or written \| belongs to the cell
        static string[] Cells(string line)
        {
            var t = line.Trim().Substring(1);
            var cells = new List<string>();
            var cell = new StringBuilder();
            var code = false;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == '\\' && i + 1 < t.Length && t[i + 1] == '|') { cell.Append('|'); i++; continue; }
                if (t[i] == '`') code = !code && t.IndexOf('`', i + 1) >= 0;
                if (t[i] == '|' && !code) { cells.Add(cell.ToString().Trim()); cell.Clear(); }
                else cell.Append(t[i]);
            }
            if (cell.ToString().Trim().Length > 0) cells.Add(cell.ToString().Trim());
            return cells.ToArray();
        }
    }
}
