// Runtime messages a test writes while it runs (ADSLOGSTR, F_... log calls) - the "Output" of the test in the TcUnit
// window, last.json, the HTML report and JUnit (system-out). TcAgent-internal#411.
//
// TcUnit does not mark where a test starts in the log, so a message is assigned
//   1. by name: it names the test ("MAIN.fbMotor@TestStart", "fbMotor.TestStart" or the test name as a word) and only one
//      test fits (several: the one that ran at that time);
//   2. otherwise by time: exactly one test ran when the message was written (local target, tests one after another).
// TcUnit's own lines ("| ...", "FAILED TEST ...") are never output. A message that fits no test stays unassigned.
//
// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;

namespace TcAgent;

public static class TcUnitOutput
{
    /// <summary>A test and when it ran: From = first seen running, To = seen finished (null: unknown).</summary>
    public sealed record Window(string Instance, string Name, DateTime? From, DateTime? To);

    /// <summary>Slack around a window: the runtime stamps and the poll of the test table are not exact.</summary>
    static readonly TimeSpan Slack = TimeSpan.FromSeconds(1);

    public static bool IsTcUnitLine(string text)
    {
        var t = (text ?? "").Trim();
        return t.StartsWith("|", StringComparison.Ordinal) || t.Contains("FAILED TEST", StringComparison.Ordinal) ||
               t.Contains("TESTS FINISHED RUNNING", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The output lines per test, key "instance@name", in the order of the messages. byTime=false: name only
    /// (remote target with another clock, tests that run at the same time).</summary>
    public static Dictionary<string, List<string>> Assign(IEnumerable<(DateTime? Stamp, string Text)> messages, IReadOnlyList<Window> tests, bool byTime)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (stamp, raw) in messages)
        {
            var text = raw?.Trim();
            if (string.IsNullOrEmpty(text) || IsTcUnitLine(text)) continue;
            var named = tests.Where(t => Names(text, t)).ToList();
            Window hit = null;
            if (named.Count == 1) hit = named[0];
            else if (named.Count > 1) hit = Single(named.Where(t => In(stamp, t)));
            else if (byTime) hit = Single(tests.Where(t => In(stamp, t)));
            if (hit == null) continue;
            var key = hit.Instance + "@" + hit.Name;
            if (!result.TryGetValue(key, out var list)) result[key] = list = new List<string>();
            list.Add(text);
        }
        return result;
    }

    static Window Single(IEnumerable<Window> ws) { var l = ws.Take(2).ToList(); return l.Count == 1 ? l[0] : null; }

    static bool In(DateTime? stamp, Window t) =>
        stamp is { } s && t.From is { } f && t.To is { } e && s >= f - Slack && s <= e + Slack;

    static bool Names(string text, Window t)
    {
        var inst = t.Instance ?? "";
        var shortInst = inst.Contains('.') ? inst[(inst.LastIndexOf('.') + 1)..] : inst;
        if (text.Contains(inst + "@" + t.Name, StringComparison.OrdinalIgnoreCase) ||
            text.Contains(shortInst + "@" + t.Name, StringComparison.OrdinalIgnoreCase) ||
            text.Contains(shortInst + "." + t.Name, StringComparison.OrdinalIgnoreCase)) return true;
        return Regex.IsMatch(text, @"(?<![\w.])" + Regex.Escape(t.Name) + @"(?!\w)", RegexOptions.IgnoreCase);
    }
}
