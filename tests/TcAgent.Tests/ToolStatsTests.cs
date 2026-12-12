// Unit tests: per-tool statistics from the daily logs (TcAgent-internal#424).
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class ToolStatsTests
{
    [Fact]
    public void DoneAndFailedLinesAreParsed()
    {
        var c = ToolStats.Parse("20:19:03.963 [65848 chat:claude] tc_plc_project_add done (7679 ms, 412 chars)");
        Assert.Equal(("tc_plc_project_add", 7679L, (long?)412, false), (c.Tool, c.Ms, c.Chars, c.Failed));
        var f = ToolStats.Parse("20:19:47.804 [65848] tc_import failed (312 ms, 1200 chars)");
        Assert.True(f.Failed);
        var old = ToolStats.Parse("20:19:29.265 [65848 chat:claude] tc_tree done (95 ms)");
        Assert.Null(old.Chars);
        Assert.Null(ToolStats.Parse("20:19:29.170 [65848 chat:claude] tc_tree started"));
        Assert.Null(ToolStats.Parse("20:18:35.753 [65848] TcAgent 0.61.0 started (pid 65848)"));
    }

    [Fact]
    public void RowsGiveMediansAndSortBySize()
    {
        var rows = ToolStats.Summarise(new[]
        {
            "1 [1] tc_tree done (10 ms, 100 chars)", "1 [1] tc_tree done (30 ms, 300 chars)", "1 [1] tc_tree failed (20 ms, 200 chars)",
            "1 [1] tc_check done (1000 ms, 50 chars)", "1 [1] tc_version done (5 ms)",
        });
        Assert.Equal(new[] { "tc_tree", "tc_check", "tc_version" }, rows.Select(r => r.Tool));
        var t = rows[0];
        Assert.Equal((3, 1, 20L, 30L, (long?)200, (long?)300, 600L), (t.Calls, t.Failed, t.MedianMs, t.MaxMs, t.MedianChars, t.MaxChars, t.TotalChars));
        Assert.Null(rows[2].MedianChars);
        Assert.Contains("tc_tree", ToolStats.Format(rows, 7, 1));
    }

    [Fact]
    public void LogFilesAreTheExistingDaysOldestFirst()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tcagent-stats-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var today = new DateTime(2026, 12, 12);
            File.WriteAllText(Path.Combine(dir, "tcagent-20261212.log"), "");
            File.WriteAllText(Path.Combine(dir, "tcagent-20261210.log"), "");
            File.WriteAllText(Path.Combine(dir, "tcagent-20261201.log"), "");
            Assert.Equal(new[] { "tcagent-20261210.log", "tcagent-20261212.log" },
                         ToolStats.LogFiles(dir, 7, today).Select(Path.GetFileName));
        }
        finally { Directory.Delete(dir, true); }
    }
}
