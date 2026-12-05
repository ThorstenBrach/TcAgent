// Tests for the fixes of the tc_feedback reports of 05.12.2026: argument check of tool calls (ToolArgs.cs), the target list
// with semicolons (Targets.SplitList), coalescing of TcUnit window events and the verdict of a run with tests without a
// result (TcUnitEvents.cs).
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

public sealed class FeedbackFixes20261205Tests
{
    static JsonObject SearchSchema() => JsonNode.Parse("""
        { "type": "object",
          "properties": { "pattern": {"type":"string"}, "regex": {"type":"boolean"}, "path": {"type":"string"}, "max": {"type":"integer"} },
          "required": ["pattern"] }
        """)!.AsObject();

    // tc_plc_search query=... failed deep inside with "Value cannot be null (Parameter 'str')" (FB-4D84F133)
    [Fact]
    public void MissingRequiredParameterIsRefusedWithTheLikelyMeantName()
    {
        var text = ToolArgs.Refusal("tc_plc_search", SearchSchema(), new JsonObject { ["query"] = "FB_Conveyor" });
        Assert.NotNull(text);
        Assert.StartsWith("NOT executed: tc_plc_search needs pattern", text);
        Assert.Contains("query -> pattern?", text);
        Assert.Contains("pattern (required)", text);
    }

    [Fact]
    public void CompleteCallRunsAndUnknownParametersGetANote()
    {
        var args = new JsonObject { ["pattern"] = "x", ["pathh"] = "TIPC" };
        Assert.Null(ToolArgs.Refusal("tc_plc_search", SearchSchema(), args));
        var note = ToolArgs.UnknownNote("tc_plc_search", SearchSchema(), args);
        Assert.Contains("pathh (did you mean path?)", note);
        Assert.Equal("", ToolArgs.UnknownNote("tc_plc_search", SearchSchema(), new JsonObject { ["pattern"] = "x", ["expectSolution"] = "a.sln", ["_meta"] = 1 }));
    }

    [Fact]
    public void EmptyStringCountsAsGiven()
    {
        Assert.Null(ToolArgs.Refusal("tc_plc_search", SearchSchema(), new JsonObject { ["pattern"] = "" }));
        Assert.NotNull(ToolArgs.Refusal("tc_plc_search", SearchSchema(), new JsonObject { ["pattern"] = null }));
        Assert.Null(ToolArgs.Refusal("t", new JsonObject { ["type"] = "object" }, new JsonObject()));          // no schema properties: no check
    }

    [Theory]
    [InlineData("Pattern", "pattern")]
    [InlineData("searchText", "pattern")]
    [InlineData("pathx", "path")]
    [InlineData("completelyOther", null)]
    public void ClosestParameter(string given, string expected) =>
        Assert.Equal(expected, ToolArgs.Closest(given, new[] { "pattern", "path", "regex", "max" }));

    // "127.0.0.1.1.1;192.168.2.119.1.1;199.4.42.250.1.1, 5.52..." was one entry: every target refused (FB-13B557AB, FB-1E6590C9, FB-7BDE4F26)
    [Fact]
    public void TargetListAcceptsSemicolonsCommasAndBlanks()
    {
        Assert.Equal(new[] { "127.0.0.1.1.1", "192.168.2.119.1.1", "199.4.42.250.1.1", "5.52.10.1.1.1", "local" },
                     Targets.SplitList("127.0.0.1.1.1;192.168.2.119.1.1;199.4.42.250.1.1, 5.52.10.1.1.1\tlocal ;;").ToArray());
        Assert.Empty(Targets.SplitList(null));
    }

    [Fact]
    public void DisplayOnlyEventsAreCoalescedResultsNever()
    {
        string E(string kind, int n) => $"{{\"event\":\"{kind}\",\"n\":{n}}}";
        var input = new List<string> { E("running", 1), E("progress", 1), E("running", 2), E("result", 1), E("running", 3), E("step", 1), E("step", 2), E("done", 1) };
        var kept = TcUnitEvents.Coalesce(input);
        Assert.Equal(new[] { E("progress", 1), E("running", 2), E("result", 1), E("running", 3), E("step", 2), E("done", 1) }, kept.ToArray());
        Assert.Equal("running", TcUnitEvents.KindOf("{\"event\": \"running\"}"));
    }

    // tc_test_run reported "TESTS OK" with "1 not run" (FB-E8C630F9)
    [Fact]
    public void ARunWithTestsWithoutResultIsIncomplete()
    {
        Assert.Equal(("passed", true, "TESTS OK: "), TcUnitOutcome.Of(0, new List<string>()));
        var (status, ok, head) = TcUnitOutcome.Of(0, new List<string> { "MAIN.fbSuite.WhenX" });
        Assert.False(ok);
        Assert.Equal("failed", status);
        Assert.StartsWith("TESTS INCOMPLETE", head);
        Assert.Contains("MAIN.fbSuite.WhenX", head);
        Assert.StartsWith("TESTS FAILED", TcUnitOutcome.Of(2, new List<string> { "x" }).Head);
    }
}
