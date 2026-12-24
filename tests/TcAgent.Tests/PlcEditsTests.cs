// tc_plc_write with edits: single passages instead of the whole part (PlcEdits.cs, TcAgent#13).
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public class PlcEditsTests
{
    const string Impl = "IF nTicks > nLimit THEN\r\n  nStep := 90;\r\nEND_IF\r\nnCount := nCount + 1; // keep  this\r\nnCount := nCount + 1;\r\n";

    static PlcEdit E(string old, string @new, string part = PlcEdit.Implementation) => new() { Part = part, Old = old, New = @new };
    static string Apply(string text, params PlcEdit[] edits) => PlcEdits.Apply(PlcEdit.Implementation, text, edits);
    static string Fail(string text, params PlcEdit[] edits) => Assert.ThrowsAny<Exception>(() => Apply(text, edits)).Message;

    [Fact]
    public void Replaces_only_the_passage()
        => Assert.Equal(Impl.Replace("nTicks > nLimit", "nTicks >= nLimit"), Apply(Impl, E("nTicks > nLimit", "nTicks >= nLimit")));

    [Fact]
    public void Line_ends_of_the_agent_do_not_matter_and_those_of_the_ide_stay()
        => Assert.Equal(Impl.Replace("nStep := 90;\r\nEND_IF", "nStep := 91;\r\n  bError := TRUE;\r\nEND_IF"),
                        Apply(Impl, E("nStep := 90;\nEND_IF", "nStep := 91;\n  bError := TRUE;\nEND_IF")));

    [Fact]
    public void Edits_apply_in_order_and_report_their_lines()
    {
        var lines = new List<int>();
        var r = PlcEdits.Apply(PlcEdit.Implementation, "a\nb\nc", new[] { E("a", "a1\na2"), E("x", "y", PlcEdit.Declaration), E("a2\nb", "B") }, lines);
        Assert.Equal("a1\nB\nc", r);
        Assert.Equal(new[] { 1, 2 }, lines);
    }

    [Fact]
    public void Empty_new_deletes() => Assert.Equal("a\nc", Apply("a\nb\nc", E("b\n", "")));

    [Fact]
    public void Text_that_occurs_twice_is_refused_with_its_lines()
    {
        var m = Fail(Impl, E("nCount := nCount + 1;", "nCount := 0;"));
        Assert.Contains("occurs 2 times", m); Assert.Contains("lines 4, 5", m); Assert.Contains("nothing was written", m);
    }

    [Fact]
    public void Overlapping_hits_count() => Assert.Contains("occurs 2 times", Fail("aaa", E("aa", "b")));

    [Fact]
    public void Missing_text_is_refused() => Assert.Contains("edit 2: old was not found", Fail(Impl, E("nStep := 90;", "nStep := 91;"), E("nStep := 90;", "x")));

    [Fact]
    public void Other_blanks_or_case_show_the_real_text()
    {
        var m = Fail(Impl, E("if nTicks>nLimit then\n\tnStep := 90;", "x"));
        Assert.Contains("at line 1 is:\nIF nTicks > nLimit THEN\n  nStep := 90;", m);
    }

    [Fact]
    public void Summary_names_the_lines_per_part()
    {
        Assert.Equal("2 edits: declaration line 3; implementation line 1", PlcEdits.Summary(new[] { 3 }, new[] { 1 }));
        Assert.Equal("1 edit: implementation line 7", PlcEdits.Summary(new int[0], new[] { 7 }));
        Assert.Equal("2 edits: implementation lines 7, 9", PlcEdits.Summary(new int[0], new[] { 7, 9 }));
    }

    [Fact]
    public void Passages_show_old_and_new()
    {
        var (o, n) = PlcEdits.Passages(new[] { E("a := 1;", "a := 2;"), E("x : INT;", "", PlcEdit.Declaration) });
        Assert.Equal("(* Edit 1, implementation *)\na := 1;\n\n(* Edit 2, declaration *)\nx : INT;\n\n", o);
        Assert.Equal("(* Edit 1, implementation *)\na := 2;\n\n(* Edit 2, declaration *)\n\n\n", n);
    }

    [Fact]
    public void Same_old_and_new_is_refused() => Assert.Contains("are the same", Fail(Impl, E("nStep", "nStep")));

    [Theory]
    [InlineData(null, "a", "b", "part must be")]
    [InlineData("decl", "", "b", "old is missing")]
    [InlineData("impl", "a", null, "new is missing")]
    public void Incomplete_entries_are_refused(string part, string old, string @new, string expected)
        => Assert.Contains(expected, Assert.ThrowsAny<Exception>(() => PlcEdit.From(k => k == "part" ? part : k == "old" ? old : @new, 1)).Message);
}
