// Readable TwinCAT tree paths for people (TcAgent-internal#575). TwinCAT addresses tree items with '^' as separator
// (ITcSmTreeItem.PathName), e.g. TIPC^Machine^Machine Project^POUs^Conveyor^ConveyorFB. People read
// PLC › Machine › POUs › Conveyor › ConveyorFB: known roots get a name, the PLC project node and its nested "<name> Project"
// node become one segment, long paths are shortened in the middle. Only the display changes - tools, arguments, JSON, logs
// for machines and Copy keep the raw '^' path. Pure logic (no TwinCAT, no IDE): the bridge links this file, the unit tests too.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent
{
    public static class TreePaths
    {
        /// <summary>One segment of a readable path: the text shown and the raw path of its node (for reveal and copy).</summary>
        public sealed class Segment
        {
            public string Text;
            public string Raw;
            public override string ToString() => Text;
        }

        /// <summary>The separator of the readable form.</summary>
        public const string Separator = " \u203A ";

        /// <summary>The shortcut of a root node and its name (TwinCAT XAE tree).</summary>
        public static readonly IReadOnlyDictionary<string, string> Roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["TIPC"] = "PLC",
            ["TIIC"] = "I/O",
            ["TIID"] = "I/O \u203A Devices",
            ["TIRC"] = "SYSTEM",
            ["TIRT"] = "SYSTEM \u203A Tasks",
            ["TIRS"] = "Real-Time settings",
            ["TIRR"] = "Routes",
            ["TINC"] = "Motion",
            ["TICC"] = "C++",
            ["TIAC"] = "Analytics",
        };

        static readonly Regex RootRx = new Regex(@"^TI[A-Z]{2}$");

        /// <summary>Whether the text is a raw tree path (a root shortcut and at least one more segment).</summary>
        public static bool IsPath(string s) =>
            !string.IsNullOrEmpty(s) && s.IndexOf('^') > 0 && RootRx.IsMatch(s.Substring(0, s.IndexOf('^')).Trim());

        /// <summary>The segments of a raw path: the root named, "&lt;name&gt;^&lt;name&gt; Project" as one segment (its raw path is the
        /// project node). Empty for null or "".</summary>
        public static List<Segment> Split(string raw)
        {
            var list = new List<Segment>();
            if (string.IsNullOrEmpty(raw)) return list;
            var parts = raw.Split('^');
            var sb = new StringBuilder();
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0) sb.Append('^');
                sb.Append(parts[i]);
                var text = parts[i].Trim();
                if (i == 0 && Roots.TryGetValue(text, out var name)) text = name;
                // "Machine" followed by "Machine Project": one segment, pointing at the project node
                if (i + 1 < parts.Length && string.Equals(parts[i + 1].Trim(), text + " Project", StringComparison.OrdinalIgnoreCase) && i > 0)
                {
                    sb.Append('^').Append(parts[i + 1]);
                    i++;
                }
                list.Add(new Segment { Text = text, Raw = sb.ToString() });
            }
            return list;
        }

        /// <summary>The segments to show for at most max segments (0 = all): the first two, "…", the last two. The "…" entry has
        /// Raw = null; Hidden gets the segments it stands for.</summary>
        public static List<Segment> Shorten(List<Segment> segs, int max, out List<Segment> hidden)
        {
            hidden = new List<Segment>();
            if (max <= 0 || segs.Count <= Math.Max(max, 4)) return segs.ToList();
            const int head = 2, tail = 2;
            hidden = segs.Skip(head).Take(segs.Count - head - tail).ToList();
            var r = segs.Take(head).ToList();
            r.Add(new Segment { Text = "\u2026", Raw = null });
            r.AddRange(segs.Skip(segs.Count - tail));
            return r;
        }

        /// <summary>The readable form of a raw path (unchanged if it is no tree path); max &gt; 0 shortens in the middle.</summary>
        public static string Readable(string raw, int max = 0)
        {
            if (!IsPath(raw)) return raw;
            return string.Join(Separator, Shorten(Split(raw), max, out _).Select(s => s.Text));
        }

        static bool IsGap(string seg) => seg.Trim() == "\u2026" || seg.Trim() == "...";

        /// <summary>Whether somebody left out the middle of the raw path ("TIPC^\u2026^POUs^FB"): there is no such node.</summary>
        public static bool IsAbbreviated(string raw) => IsPath(raw) && raw.Split('^').Any(IsGap);

        static readonly HashSet<string> GuessedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "POUs", "DUTs", "GVLs", "ITFs", "Interfaces", "VISUs" };

        /// <summary>The known raw paths an abbreviated path can stand for: same start, same end. When none fits, a standard folder
        /// right after the gap is left out - an agent that shortens a path guesses it (#643). Empty for a path that ends in the gap.</summary>
        public static List<string> Complete(string raw, IEnumerable<string> known)
        {
            var parts = raw.Split('^').Select(p => p.Trim()).ToList();
            var head = parts.TakeWhile(p => !IsGap(p)).ToList();
            var tail = parts.Skip(parts.FindLastIndex(IsGap) + 1).ToList();
            var all = known.Distinct(StringComparer.OrdinalIgnoreCase).Select(k => (Raw: k, Segs: k.Split('^'))).ToList();
            while (tail.Count > 0)
            {
                var hits = all.Where(k => k.Segs.Length >= head.Count + tail.Count && Same(k.Segs.Take(head.Count), head)
                                          && Same(k.Segs.Skip(k.Segs.Length - tail.Count), tail)).Select(k => k.Raw).ToList();
                if (hits.Count > 0 || !GuessedFolders.Contains(tail[0])) return hits;
                tail.RemoveAt(0);
            }
            return new List<string>();
            bool Same(IEnumerable<string> a, IEnumerable<string> b) => a.SequenceEqual(b, StringComparer.OrdinalIgnoreCase);
        }

        // a whole line that is a path (a list line "- TIPC^...", "path: TIPC^..." is not): segments may hold anything but '^'
        static readonly Regex LineRx = new Regex(@"^(?<lead>[ \t]*(?:[-*\u2022][ \t]+)?)(?<p>TI[A-Z]{2}(?:\^[^\^\r\n]+)+?)[ \t]*\r?$", RegexOptions.Multiline);
        // a path inside a sentence: inner segments run up to the next '^' (spaces allowed), the last one stops at a space,
        // a comma, a quote ...; a trailing '.' or an unbalanced ')' belongs to the sentence
        static readonly Regex InlineRx = new Regex(
            @"\bTI[A-Z]{2}(?:\^(?:(?!TI[A-Z]{2}\^)[^\^\r\n""'`<>|=,;])+?(?=\^))*\^[^\s\^,;""'`<>|=]+");

        /// <summary>The raw paths in a text: start and length, in order, not overlapping.</summary>
        public static List<(int Index, int Length)> Find(string text)
        {
            var hits = new List<(int, int)>();
            if (string.IsNullOrEmpty(text) || text.IndexOf('^') < 0) return hits;
            foreach (Match m in LineRx.Matches(text))
            {
                var g = m.Groups["p"];
                hits.Add((g.Index, g.Length));
            }
            foreach (Match m in InlineRx.Matches(text))
            {
                var len = m.Length;
                var s = m.Value;
                while (len > 0 && (s[len - 1] == '.' || s[len - 1] == ':' || (s[len - 1] == ')' && Count(s, '(', len) < Count(s, ')', len)))) len--;
                if (len <= 0 || !IsPath(s.Substring(0, len))) continue;
                // "...^Plc^Plc Project": the last segment stops at the space - take " Project" along when it repeats the segment before
                var parts = s.Substring(0, len).Split('^');
                if (len == m.Length && parts.Length >= 3 && parts[parts.Length - 1] == parts[parts.Length - 2].Trim()
                    && string.Compare(text, m.Index + len, " Project", 0, 8, StringComparison.Ordinal) == 0
                    && (m.Index + len + 8 == text.Length || !char.IsLetterOrDigit(text[m.Index + len + 8])))
                    len += 8;
                // I/O names have spaces: "Term 2 (EL6001)", "Device 1 (EtherCAT)" - take " 2 (EL6001)" / " (EtherCAT)" along
                if (len == m.Length)
                {
                    var io = IoTail.Match(text, m.Index + len);
                    if (io.Success && io.Index == m.Index + len) len += io.Length;
                }
                if (hits.Any(h => m.Index < h.Item1 + h.Item2 && h.Item1 < m.Index + len)) continue;
                hits.Add((m.Index, len));
            }
            return hits.Where(h => IsPath(text.Substring(h.Item1, h.Item2))).OrderBy(h => h.Item1).ToList();
        }

        static readonly Regex IoTail = new Regex(@"\G(?: \d+)? \([^()\r\n^]{1,40}\)");

        static int Count(string s, char c, int len)
        {
            var n = 0;
            for (var i = 0; i < len; i++) if (s[i] == c) n++;
            return n;
        }

        /// <summary>The text with every raw path in the readable form (max &gt; 0 shortens each path).</summary>
        public static string ReplaceAll(string text, int max = 0)
        {
            var hits = Find(text);
            if (hits.Count == 0) return text;
            var sb = new StringBuilder();
            var at = 0;
            foreach (var (i, n) in hits)
            {
                sb.Append(text, at, i - at).Append(Readable(text.Substring(i, n), max));
                at = i + n;
            }
            return sb.Append(text, at, text.Length - at).ToString();
        }

        static readonly Regex KindSuffixRx = new Regex(@"\s+\([^()]*\)$");   // "FB_Axis (FB)" in the Solution Explorer

        /// <summary>The raw tree path of a Solution Explorer node from the names of the nodes down to it (solution first), or
        /// null if it is not below a known root. PLC: the kind "(FB)" and ".TcPOU" are dropped and the PLC project node
        /// (shown as "&lt;Plc&gt;" under "&lt;Plc&gt;") is "&lt;Plc&gt; Project"; I/O, Motion, C++ and System (tasks, TcCOM objects) names are
        /// taken as they are.</summary>
        public static string FromExplorer(IList<string> names)
        {
            if (names == null) return null;
            for (int i = 0; i < names.Count - 1; i++)
            {
                var n = (names[i] ?? "").Trim();
                var rest = names.Skip(i + 1).Select(x => (x ?? "").Trim()).ToList();
                if (rest.Any(x => x.Length == 0 || x.Contains('^'))) return null;
                if (n.Equals("PLC", StringComparison.OrdinalIgnoreCase))
                {
                    var segs = rest.Select(x =>
                    {
                        x = KindSuffixRx.Replace(x, "").Trim();
                        var dot = x.LastIndexOf('.');
                        return dot > 0 && x.Substring(dot).StartsWith(".Tc", StringComparison.OrdinalIgnoreCase) ? x.Substring(0, dot) : x;
                    }).ToList();
                    if (segs.Count >= 2 && segs[1].Equals(segs[0], StringComparison.OrdinalIgnoreCase)) segs[1] = segs[0] + " Project";
                    return "TIPC^" + string.Join("^", segs);
                }
                if (n.Equals("I/O", StringComparison.OrdinalIgnoreCase))
                {
                    if (rest[0].Equals("Devices", StringComparison.OrdinalIgnoreCase) || rest[0].Equals("Geräte", StringComparison.OrdinalIgnoreCase))
                        return rest.Count > 1 ? "TIID^" + string.Join("^", rest.Skip(1)) : null;
                    return "TIIC^" + string.Join("^", rest);
                }
                if (n.Equals("MOTION", StringComparison.OrdinalIgnoreCase)) return "TINC^" + string.Join("^", rest);
                if (n.Equals("C++", StringComparison.OrdinalIgnoreCase)) return "TICC^" + string.Join("^", rest);
                if (n.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase))
                {
                    if (rest[0].Equals("Tasks", StringComparison.OrdinalIgnoreCase)) return rest.Count > 1 ? "TIRT^" + string.Join("^", rest.Skip(1)) : null;
                    return rest[0].Equals("TcCOM Objects", StringComparison.OrdinalIgnoreCase) ? "TIRC^" + string.Join("^", rest) : null;
                }
            }
            return null;
        }

        const int BoxType = 5, TermType = 6;        // ITcSmTreeItem.ItemType of an I/O box / terminal

        /// <summary>The position of the terminal or box in the raw I/O path that a relative path counts from, or -1 if the node is
        /// not below one: the nearest one (EL1008, not its coupler); modules below "API" of a fieldbus device belong to the
        /// device. itemType gives the ItemType of a raw path (null: no such node).</summary>
        public static int RelativeBase(string raw, Func<string, int?> itemType)
        {
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith("TIID^", StringComparison.OrdinalIgnoreCase)) return -1;
            var parts = raw.Split('^');
            var at = -1;
            for (var i = 2; i < parts.Length; i++)                    // 0 = TIID, 1 = the device (master)
            {
                if (at >= 0 && parts[i] == "API") break;
                var t = itemType(string.Join("^", parts.Take(i + 1)));
                if (t == BoxType || t == TermType) at = i;
                else if (t == null) return -1;
            }
            return at == parts.Length - 1 ? -1 : at;                  // the terminal itself has no path below it
        }

        /// <summary>The path below its terminal as positions counted from 0 among all siblings: "{0}^{2}" (third element of the
        /// first child of the terminal); null if the node is not below a terminal or box. children gives the names of the
        /// child nodes of a raw path in tree order.</summary>
        public static string Relative(string raw, Func<string, int?> itemType, Func<string, IEnumerable<string>> children)
        {
            var at = RelativeBase(raw, itemType);
            if (at < 0) return null;
            var parts = raw.Split('^');
            var r = new List<string>();
            for (var i = at + 1; i < parts.Length; i++)
            {
                var n = (children(string.Join("^", parts.Take(i))) ?? Enumerable.Empty<string>()).ToList().IndexOf(parts[i]);
                if (n < 0) return null;
                r.Add("{" + n + "}");
            }
            return string.Join("^", r);
        }

        /// <summary>Whether the display style setting (TCAGENT_PATHS) asks for raw paths ("raw"); anything else is readable.</summary>
        public static bool WantsRaw(string setting) => string.Equals((setting ?? "").Trim(), "raw", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>File system paths in a text (#596): "C:\...", "\\server\share\...", "%LOCALAPPDATA%\...".</summary>
    public static class FilePaths
    {
        static readonly Regex StartRx = new Regex(@"(?<![\w\\/%])(?:[A-Za-z]:(?:\\|/(?![/\\]))|\\\\[A-Za-z0-9._$-]+\\|%[A-Za-z_][A-Za-z0-9_()]*%[\\/])");
        static readonly char[] Stop = "\"<>|*?\r\n`'".ToCharArray();
        static readonly HashSet<string> Runnable = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp",
            ".scr", ".lnk", ".url", ".reg", ".hta", ".cpl", ".jar", ".py", ".pyw", ".sh", ".appref-ms", ".application", ".msc", ".pif",
        };

        /// <summary>Whether opening the file would run something (programs, scripts, installers): such files are only shown.</summary>
        public static bool IsRunnable(string path)
        {
            var dot = (path ?? "").LastIndexOf('.');
            var slash = (path ?? "").LastIndexOfAny(new[] { '\\', '/' });
            return dot > slash && Runnable.Contains(path.Substring(dot));
        }

        /// <summary>The nearest folder above the path that exists (for a file that is not there yet), or null.</summary>
        public static string NearestFolder(string path, Func<string, bool> folderExists)
        {
            try
            {
                for (var d = System.IO.Path.GetDirectoryName(path); !string.IsNullOrEmpty(d); d = System.IO.Path.GetDirectoryName(d))
                    if (folderExists(d)) return d;
            }
            catch { }                                                 // not a valid path
            return null;
        }

        /// <summary>The paths in the text: start and length. A path with spaces is the longest part that exists
        /// (exists = null: up to the first space); a trailing '.', ',', ';', ':' or unbalanced ')' belongs to the sentence.</summary>
        public static List<(int Index, int Length)> Find(string text, Func<string, bool> exists = null)
        {
            var r = new List<(int Index, int Length)>();
            if (string.IsNullOrEmpty(text)) return r;
            var from = 0;
            while (from < text.Length)
            {
                var m = StartRx.Match(text, from);
                if (!m.Success) break;
                var end = text.IndexOfAny(Stop, m.Index);
                if (end < 0) end = text.Length;
                var cand = text.Substring(m.Index, Math.Min(end - m.Index, 400));
                var len = Choose(cand, exists);
                if (len > m.Length) r.Add((m.Index, len));
                from = m.Index + Math.Max(len, m.Length);
            }
            return r;
        }

        static int Choose(string cand, Func<string, bool> exists)
        {
            if (exists != null)
                for (var i = cand.Length; i > 3; i--)
                {
                    if (i < cand.Length && cand[i] != ' ' && cand[i] != '\t') continue;
                    var p = Trim(cand.Substring(0, i));
                    bool ok;
                    try { ok = p.Length > 3 && exists(p); } catch { ok = false; }
                    if (ok) return p.Length;
                }
            var ws = cand.IndexOfAny(new[] { ' ', '\t' });
            return Trim(ws < 0 ? cand : cand.Substring(0, ws)).Length;
        }

        static string Trim(string p)
        {
            while (p.Length > 0)
            {
                var c = p[p.Length - 1];
                if (c == ' ' || c == '\t' || c == '.' || c == ',' || c == ';' || c == ':') p = p.Substring(0, p.Length - 1);
                else if (c == ')' && p.Count(x => x == ')') > p.Count(x => x == '(')) p = p.Substring(0, p.Length - 1);
                else break;
            }
            return p;
        }
    }
}
