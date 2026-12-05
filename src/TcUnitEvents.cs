// Events of a TcUnit run handed to the TcUnit Tests window in the IDE (tc_test_run -> TcAgentBridge "tcunit_event").
// A display-only event (step, running, progress, suite) is replaced by the next one of the same kind; when several are
// waiting, only the newest is sent. Results, the plan, compile errors and the end are never dropped and keep their order.
// The same rule runs in the bridge (TcAgentBridge.cs) for the events waiting for the UI thread.
// TcUnitOutcome: the verdict of a finished run (TESTS OK / FAILED / INCOMPLETE).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class TcUnitEvents
{
    static readonly Regex Kind = new(@"""event""\s*:\s*""(\w+)""", RegexOptions.CultureInvariant);
    static readonly HashSet<string> DisplayOnly = new(StringComparer.Ordinal) { "step", "running", "progress", "suite" };

    public static string KindOf(string json) => json == null ? null : Kind.Match(json) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The events to send, in order: a display-only event is left out when a newer event of the same kind follows
    /// before the next event that must not be dropped.</summary>
    public static List<string> Coalesce(IReadOnlyList<string> events)
    {
        var keep = new List<string>(events.Count);
        for (int i = 0; i < events.Count; i++)
        {
            var kind = KindOf(events[i]);
            if (kind != null && DisplayOnly.Contains(kind))
            {
                bool replaced = false;
                for (int j = i + 1; j < events.Count; j++)
                {
                    var k = KindOf(events[j]);
                    if (k == null || !DisplayOnly.Contains(k)) break;      // a result, plan, done ... in between: keep this one
                    if (k == kind) { replaced = true; break; }
                }
                if (replaced) continue;
            }
            keep.Add(events[i]);
        }
        return keep;
    }
}

/// <summary>The result of a finished TcUnit run. A selected test without a result is not a pass: TcUnit finished, but the
/// test never reported (not registered by TcUnit, never finished, or a name in TEST() other than the one in the code) - the
/// run is INCOMPLETE and fails; it was reported as "TESTS OK" before.</summary>
public static class TcUnitOutcome
{
    public static (string Status, bool Ok, string Head) Of(int failed, IReadOnlyList<string> notRun)
    {
        if (failed > 0) return ("failed", false, "TESTS FAILED: ");
        if (notRun.Count > 0)
            return ("failed", false, $"TESTS INCOMPLETE - {notRun.Count} selected test(s) gave no result although TcUnit finished: " +
                    string.Join(", ", notRun.Take(10)) + (notRun.Count > 10 ? " ..." : "") +
                    " (a test must call TEST()/TEST_ORDERED with the same name in every cycle until TEST_FINISHED; compare with the TcUnit log in tc_errors kind=runtime): ");
        return ("passed", true, "TESTS OK: ");
    }
}
