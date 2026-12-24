using System;
using System.Linq;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class ChangesRefreshTests
{
    static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    static DateTime At(int ms) => T0.AddMilliseconds(ms);

    [Fact]
    public void Cost_of_a_changeset_is_at_its_newest_decision_only()
    {
        (System.Collections.Generic.IEnumerable<string>, bool) A(bool undone, params string[] groups) => (groups, undone);
        var rows = CostRows.Of(new[] { A(true, "c"), A(false, "c", "x"), A(false, "a", "b", "c"), A(false, "a"), A(true, "d") }, g => g != "x");
        Assert.Equal(new[] { "", "c", "a,b", "", "d" }, rows.Select(r => string.Join(",", r)));
    }

    [Fact]
    public void Gate_waits_until_the_writes_are_over()
    {
        var g = new RefreshGate();
        Assert.False(g.Due(At(0)));
        g.Touch(At(0)); g.Touch(At(500));
        Assert.False(g.Due(At(800)));
        Assert.True(g.Due(At(1200)));
        g.Taken();
        Assert.False(g.Due(At(9000)));
    }

    [Fact]
    public void Gate_does_not_wait_forever_while_writes_go_on()
    {
        var g = new RefreshGate();
        for (int ms = 0; ms <= 2900; ms += 100) { g.Touch(At(ms)); Assert.False(g.Due(At(ms))); }
        g.Touch(At(3000));
        Assert.True(g.Due(At(3000)));
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(60)] [InlineData(74)] [InlineData(75)] [InlineData(1000)]
    public void Pieces_cover_every_row_once(int rows)
    {
        var p = DiffPieces.Cut(rows);
        Assert.Equal(Enumerable.Range(0, rows), p.SelectMany(x => Enumerable.Range(x.Start, x.Count)));
        Assert.All(p, x => Assert.InRange(x.Count, 1, 2 * DiffPieces.PieceRows));
    }

    [Fact]
    public void Pieces_start_only_where_allowed()
    {
        var p = DiffPieces.Cut(300, r => r % 7 == 0);
        Assert.True(p.Count > 1);
        Assert.All(p, x => Assert.Equal(0, x.Start % 7));
        Assert.Equal(300, p.Sum(x => x.Count));
    }

    [Theory]
    [InlineData("a := 1; (* open", false, true)]
    [InlineData("still open", true, true)]
    [InlineData("end *) b := 2;", true, false)]
    [InlineData("// (* only a line comment", false, false)]
    [InlineData("s := '(* text';", false, false)]
    [InlineData("a (* x *) b (* y", false, true)]
    [InlineData(null, true, true)]
    public void Comment_state_after_a_line(string line, bool before, bool after) => Assert.Equal(after, DiffPieces.CommentAfter(line, before));
}
