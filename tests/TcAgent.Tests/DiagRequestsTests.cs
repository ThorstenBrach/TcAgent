// Tests for the request checks, limits, traces and chat events of the web Advisor (DiagRequests.cs, TcAgent-internal#647).
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

public sealed class DiagRequestsTests
{
    [Theory]
    [InlineData("localhost:8851", true)]
    [InlineData("LOCALHOST:8851", true)]
    [InlineData("127.0.0.1:8851", true)]
    [InlineData("[::1]:8851", true)]
    [InlineData("localhost:8852", false)]
    [InlineData("localhost", false)]
    [InlineData("evil.example:8851", false)]
    [InlineData("localhost.evil.example:8851", false)]
    [InlineData("192.168.1.10:8851", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyLocalHostNames(string host, bool ok) => Assert.Equal(ok, DiagRequests.IsLocalHost(host, 8851));

    [Theory]
    [InlineData("/api/stream", "cross-site", true)]
    [InlineData("/api/stream", "same-site", true)]          // another port of this PC is another page
    [InlineData("/API/stream", "cross-site", true)]
    [InlineData("/api/stream", "same-origin", false)]
    [InlineData("/api/stream", "none", false)]              // typed into the address bar
    [InlineData("/api/stream", null, false)]                // no browser
    [InlineData("/p/station-3", "cross-site", false)]       // an HMI shows the page in a frame
    public void DataOnlyForOurOwnPage(string path, string site, bool refused) => Assert.Equal(refused, DiagRequests.ForeignPageRefusal(path, site) != null);

    [Theory]
    [InlineData(851, true)]
    [InlineData(858, true)]
    [InlineData(801, true)]         // the one of the settings
    [InlineData(850, false)]
    [InlineData(10000, false)]      // the system service
    public void OnlyThePlcs(int port, bool ok) => Assert.Equal(ok, DiagRequests.PortRefusal(port, 801) == null);

    [Fact]
    public void PostNeedsJsonAndTheHeader()
    {
        Assert.Null(DiagRequests.PostRefusal("application/json", "1", 10));
        Assert.Null(DiagRequests.PostRefusal("application/json; charset=utf-8", "1", 10));
        Assert.NotNull(DiagRequests.PostRefusal("text/plain", "1", 10));                       // a form or a simple request of a foreign page
        Assert.NotNull(DiagRequests.PostRefusal("application/x-www-form-urlencoded", "1", 10));
        Assert.NotNull(DiagRequests.PostRefusal("application/json", null, 10));
        Assert.NotNull(DiagRequests.PostRefusal("application/json", "1", DiagRequests.MaxBodyBytes + 1));
    }

    [Fact]
    public void FrameAncestorsLocalAndGiven()
    {
        var csp = DiagRequests.ContentSecurityPolicy(new[] { "https://hmi.local:1010", "javascript:alert(1)", "https://x.y/path" });
        Assert.Contains("frame-ancestors 'self' http://localhost:*", csp);
        Assert.Contains("https://hmi.local:1010", csp);
        Assert.DoesNotContain("javascript", csp);
        Assert.DoesNotContain("x.y/path", csp);
        Assert.Contains("connect-src 'self'", csp);
        Assert.Contains("object-src 'none'", csp);
    }

    [Theory]
    [InlineData("MAIN.nCount", true)]
    [InlineData("MAIN.fbStation.aUnits[3].bReady", true)]
    [InlineData("TwinCAT_SystemInfoVarList._TaskInfo[1].CycleTime", true)]
    [InlineData("GVL.aMatrix[1, 2]", true)]
    [InlineData("852:MAIN.fbCell.nStep", true)]
    [InlineData("99999:MAIN.x", false)]
    [InlineData("852:852:MAIN.x", false)]
    [InlineData("MAIN.x := 5", false)]
    [InlineData("MAIN.x;DROP", false)]
    [InlineData("1abc", false)]
    [InlineData("", false)]
    [InlineData("MAIN.<script>", false)]
    public void SymbolPaths(string s, bool ok) => Assert.Equal(ok, DiagRequests.IsSymbolPath(s));

    [Fact]
    public void SymbolListCheckedAndLimited()
    {
        Assert.Equal(new[] { "MAIN.a", "MAIN.b" }, DiagRequests.Symbols(new[] { "MAIN.a; MAIN.b;main.A" }, 5));
        Assert.Throws<ArgumentException>(() => DiagRequests.Symbols(new[] { "MAIN.a;MAIN.b;MAIN.c" }, 2));
        Assert.Throws<ArgumentException>(() => DiagRequests.Symbols(new[] { "" }, 2));
        Assert.Throws<ArgumentException>(() => DiagRequests.Symbols(new[] { "MAIN.a := 1" }, 2));
    }

    [Fact]
    public void TraceSettingsLimited()
    {
        Assert.Equal(20, DiagRequests.TraceSettings(new[] { "MAIN.a" }, null, null).intervalMs);
        Assert.Throws<ArgumentException>(() => DiagRequests.TraceSettings(new[] { "MAIN.a" }, 1, 10));
        Assert.Throws<ArgumentException>(() => DiagRequests.TraceSettings(new[] { "MAIN.a" }, 20, DiagRequests.MaxTraceSeconds + 1));
        Assert.Throws<ArgumentException>(() => DiagRequests.TraceSettings(Enumerable.Range(0, DiagRequests.MaxTraceChannels + 1).Select(i => "MAIN.a" + i), 20, 5));
    }

    static DiagRequests.Trace Sample()
    {
        var t = new DiagRequests.Trace { Id = "T-1", Names = new() { "MAIN.bReady", "MAIN.fSpeed" }, IntervalMs = 10, Seconds = 1 };
        t.Rows.Add(new double[] { 0, 0, 0.0 });
        t.Rows.Add(new double[] { 10, 1, 0.5 });
        t.Rows.Add(new double[] { 20, 1, double.NaN });
        t.Rows.Add(new double[] { 60, 0, 1.5 });     // 40 ms after the last one: a gap
        return t;
    }

    [Fact]
    public void EvaluateEdgesMinMaxGaps()
    {
        var e = DiagRequests.Evaluate(Sample());
        var b = e["channels"]![0]!; var a = e["channels"]![1]!;
        Assert.True(b["binary"]!.GetValue<bool>());
        Assert.Equal(10.0, b["rising"]![0]!.GetValue<double>());
        Assert.Equal(60.0, b["falling"]![0]!.GetValue<double>());
        Assert.False(a["binary"]!.GetValue<bool>());
        Assert.Equal(3, a["samples"]!.GetValue<int>());
        Assert.Equal(1.5, a["max"]!.GetValue<double>());
        Assert.Equal(1, e["gaps"]!.GetValue<int>());
        Assert.Equal(60.0, e["durationMs"]!.GetValue<double>());
    }

    [Fact]
    public void CsvInvariantWithEmptyCells()
    {
        var csv = DiagRequests.Csv(Sample()).Split('\n');
        Assert.Equal("time_ms,MAIN.bReady,MAIN.fSpeed", csv[0]);
        Assert.Equal("10,1,0.5", csv[2]);
        Assert.Equal("20,1,", csv[3]);
    }

    [Fact]
    public void PointsThinnedOut()
    {
        var t = new DiagRequests.Trace { Names = new() { "MAIN.a" }, IntervalMs = 10 };
        for (int i = 0; i < 10_000; i++) t.Rows.Add(new double[] { i * 10, i % 2 });
        Assert.True(DiagRequests.Points(t, 1500).Count <= 1500);
    }

    [Fact]
    public void NumbersOfSamples()
    {
        Assert.Equal(1, DiagRequests.Number(true));
        Assert.Equal(1500, DiagRequests.Number(TimeSpan.FromSeconds(1.5)));
        Assert.Equal(42, DiagRequests.Number((short)42));
        Assert.True(double.IsNaN(DiagRequests.Number("abc")));
        Assert.True(double.IsNaN(DiagRequests.Number(null)));
    }

    [Fact]
    public void ClaudeWithoutBuiltInTools()
    {
        var a = DiagRequests.ClaudeArgs(@"C:\t\mcp.json", "prompt");
        Assert.Contains("--strict-mcp-config", a);
        Assert.Contains("--mcp-config \"C:\\t\\mcp.json\"", a);
        Assert.Contains("--allowedTools mcp__tcagent ", a);
        Assert.Contains(" --tools \"\" ", a);                    // none at all, also none a later version of the CLI brings along
        Assert.Contains(" --disable-slash-commands ", a);
        Assert.Contains(" --permission-mode dontAsk ", a);      // the person's own settings could name a mode that allows everything
        foreach (var t in new[] { "Bash", "Edit", "Write", "Read", "Glob", "Grep", "WebFetch", "WebSearch", "Task", "Agent", "PowerShell", "Artifact" })
            Assert.Contains(" " + t + " ", " " + a[a.IndexOf("--disallowedTools", StringComparison.Ordinal)..a.IndexOf("--append-system-prompt", StringComparison.Ordinal)] + " ");
    }

    [Fact]
    public void APortInFrontNamesThePlc()
    {
        Assert.Equal((852, "MAIN.nStep"), DiagRequests.SplitPlc("852:MAIN.nStep"));
        Assert.Equal((null, "MAIN.nStep"), DiagRequests.SplitPlc("MAIN.nStep"));
        var p = DiagRequests.OperatorPrompt("en", null, "local", 851, "LineA on ADS port 851, CellB on ADS port 852");
        Assert.Contains("CellB on ADS port 852", p);
        Assert.DoesNotContain("several PLC projects", DiagRequests.OperatorPrompt("en", null, "local", 851));
    }

    [Fact]
    public void ThePageWishIsPartOfThePromptOnlyWhenPagesCanBeChanged()
    {
        Assert.Contains(DiagPages.PageWish, DiagRequests.OperatorPrompt("de", null, "local", 851));
        Assert.DoesNotContain(DiagPages.PageWish, DiagRequests.OperatorPrompt("de", null, "local", 851, null, false));
        Assert.True(DiagPages.IsPageWish(" [PAGE]\n"));
        Assert.False(DiagPages.IsPageWish("The page [PAGE] is ..."));
        Assert.False(DiagPages.IsPageWish(null));
        Assert.True(DiagPages.IsPageWish("`[PAGE station-3]`", out var name));
        Assert.Equal("station-3", name);
        Assert.True(DiagPages.IsPageWish("[PAGE]", out name));
        Assert.Null(name);
        Assert.False(DiagPages.IsPageWish("[PAGE ../x]"));
    }

    [Fact]
    public void OperatorPromptPassesTheCommandLine()
    {
        foreach (var lang in DiagLang.Names.Select(l => l.Code))
        {
            var p = DiagRequests.OperatorPrompt(lang, @"D:\Plants\Line 1", "local", 851);
            Assert.DoesNotMatch("[\"&|<>^%!\\r\\n]", p);
            Assert.Contains("cannot change anything", p);
            Assert.Contains("Evidence:", p);
            Assert.Contains("safety", p, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Equal("a b  c", DiagRequests.CmdSafe("a\"b&\nc"));
    }

    [Fact]
    public void UserLineIsStreamJson()
    {
        var o = JsonNode.Parse(DiagRequests.ClaudeUserLine("Warum \"steht\" sie?"))!;
        Assert.Equal("user", o["type"]!.ToString());
        Assert.Equal("Warum \"steht\" sie?", o["message"]!["content"]![0]!["text"]!.ToString());
    }

    [Fact]
    public void ClaudeEventsTextToolDone()
    {
        Assert.Equal("ready", DiagRequests.ClaudeEvents("""{"type":"system","subtype":"init","session_id":"s1"}""")[0].Kind);
        var ev = DiagRequests.ClaudeEvents("""{"type":"assistant","message":{"content":[{"type":"text","text":"The door is open."},{"type":"tool_use","name":"mcp__tcagent__ads_read","input":{"symbol":"MAIN.bDoor"}}]}}""");
        Assert.Equal(2, ev.Count);
        Assert.Equal(("text", "The door is open."), (ev[0].Kind, ev[0].Text));
        Assert.Equal(("tool", "ads_read"), (ev[1].Kind, ev[1].Tool));
        Assert.Contains("MAIN.bDoor", ev[1].Input);
        var done = DiagRequests.ClaudeEvents("""{"type":"result","subtype":"success","is_error":false,"result":"x","total_cost_usd":0.012}""");
        Assert.Single(done);
        Assert.Equal(0.012, done[0].Cost);
        var failed = DiagRequests.ClaudeEvents("""{"type":"result","subtype":"error_during_execution","is_error":true,"result":"Invalid API key"}""");
        Assert.Equal(new[] { "error", "done" }, failed.Select(e => e.Kind));
        Assert.Empty(DiagRequests.ClaudeEvents("not json"));
        Assert.Empty(DiagRequests.ClaudeEvents("""{"type":"user","message":{"content":[{"type":"tool_result"}]}}"""));
        Assert.Equal("error", DiagRequests.ClaudeEvents("""{"type":"assistant","error":"authentication_failed","message":{"content":[{"type":"text","text":"Please run /login"}]}}""")[0].Kind);
    }

    [Theory]
    [InlineData(false, 0, 0, null, false)]       // in use
    [InlineData(false, 60, 2, 10, false)]        // closed just now: it may be loaded again
    [InlineData(false, 60, 2, 21, true)]         // closed
    [InlineData(false, 60, 90, null, false)]     // in the background, the browser asks once a minute
    [InlineData(false, 60, 301, null, true)]     // killed, without a goodbye
    [InlineData(false, 1801, 2, null, true)]     // open, but nobody asks
    [InlineData(true, 9999, 9999, 9999, false)]  // never while it answers
    public void A_chat_ends_with_its_page(bool answering, int question, int seen, int? goodbye, bool over) =>
        Assert.Equal(over, DiagRequests.ChatIsOver(answering, TimeSpan.FromSeconds(question), TimeSpan.FromSeconds(seen), goodbye is { } g ? TimeSpan.FromSeconds(g) : null));
}
