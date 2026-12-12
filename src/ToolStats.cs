// Per-tool statistics from the daily logs (TcAgent-internal#424): every call logs "<tool> done (N ms, M chars)" or
// "<tool> failed (N ms, M chars)"; `TcAgent.exe stats [--days N]` summarises calls, median/max duration and median/max
// result size per tool, so the token cost of tool outputs can be measured before and after an optimisation.
// Pure text logic, no IDE - tested in ToolStatsTests.
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class ToolStats
{
    // 20:19:03.963 [65848 chat:claude] tc_plc_project_add done (7679 ms, 412 chars)
    static readonly Regex Line = new(@"\]\s+(?<tool>[a-z][a-z0-9_]*)\s+(?<state>done|failed)\s+\((?<ms>\d+) ms(?:, (?<chars>\d+) chars)?\)\s*$",
                                     RegexOptions.Compiled);

    public record Call(string Tool, long Ms, long? Chars, bool Failed);

    public record Row(string Tool, int Calls, int Failed, long MedianMs, long MaxMs, long? MedianChars, long? MaxChars, long TotalChars);

    public static Call Parse(string line)
    {
        var m = Line.Match(line ?? "");
        if (!m.Success) return null;
        return new Call(m.Groups["tool"].Value, long.Parse(m.Groups["ms"].Value),
                        m.Groups["chars"].Success ? long.Parse(m.Groups["chars"].Value) : null, m.Groups["state"].Value == "failed");
    }

    public static List<Row> Summarise(IEnumerable<string> lines)
    {
        var calls = lines.Select(Parse).Where(c => c != null).ToList();
        return calls.GroupBy(c => c.Tool).Select(g =>
        {
            var ms = g.Select(c => c.Ms).OrderBy(x => x).ToList();
            var ch = g.Where(c => c.Chars.HasValue).Select(c => c.Chars!.Value).OrderBy(x => x).ToList();
            return new Row(g.Key, ms.Count, g.Count(c => c.Failed), Median(ms), ms[^1],
                           ch.Count > 0 ? Median(ch) : null, ch.Count > 0 ? ch[^1] : null, ch.Sum());
        }).OrderByDescending(r => r.TotalChars).ThenByDescending(r => r.Calls).ThenBy(r => r.Tool).ToList();
    }

    static long Median(List<long> sorted) => sorted.Count == 0 ? 0
        : sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;

    /// <summary>The daily log files of the last <paramref name="days"/> days (today included) that exist.</summary>
    public static List<string> LogFiles(string logDir, int days, DateTime today) =>
        Enumerable.Range(0, Math.Max(1, days)).Select(k => Path.Combine(logDir, $"tcagent-{today.AddDays(-k):yyyyMMdd}.log"))
                  .Where(File.Exists).Reverse().ToList();

    public static string Format(List<Row> rows, int days, int files)
    {
        var o = new StringBuilder($"Tool calls of the last {days} day(s) ({files} log file(s)), sorted by result size in total:\n");
        if (rows.Count == 0) return o.Append("(no tool calls logged)\n").ToString();
        o.AppendLine($"{"tool",-28} {"calls",6} {"failed",6} {"med ms",8} {"max ms",8} {"med chars",10} {"max chars",10} {"sum chars",11}");
        foreach (var r in rows)
            o.AppendLine($"{r.Tool,-28} {r.Calls,6} {r.Failed,6} {r.MedianMs,8} {r.MaxMs,8} {(r.MedianChars?.ToString() ?? "-"),10} {(r.MaxChars?.ToString() ?? "-"),10} {r.TotalChars,11}");
        o.AppendLine("chars = length of the result text the client got (about 4 chars per token). '-' = logged before TcAgent 0.61.");
        return o.ToString();
    }
}
