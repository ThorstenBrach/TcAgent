using System.Collections.Generic;
using System.Linq;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

/// <summary>Which messages of the chat follow a new width first (#682).</summary>
public class MessageRowsTests
{
    // 10 messages of 100, the view shows 400..600
    static readonly List<(double, double)> Rows = Enumerable.Range(0, 10).Select(i => (i * 100.0, 100.0)).ToList();

    [Fact]
    public void Only_messages_in_or_close_to_the_view_follow_at_once() =>
        Assert.Equal(new[] { 3, 4, 5, 6 }, Enumerable.Range(0, 10).Where(i => MessageRows.Near(Rows[i].Item1, Rows[i].Item2, 400, 200)));

    [Fact]
    public void A_message_taller_than_the_view_counts_as_visible() => Assert.True(MessageRows.Near(0, 5000, 2000, 300));

    [Fact]
    public void The_others_follow_from_the_view_outwards()
    {
        var order = MessageRows.ByDistance(Rows, 400, 200);
        Assert.Equal(10, order.Distinct().Count());
        Assert.Equal(new[] { 3, 4, 5, 6 }, order.Take(4).OrderBy(i => i));
        Assert.Equal(new[] { 0, 9 }, order.Skip(8).OrderBy(i => i));
    }

    [Fact]
    public void The_message_at_the_upper_edge_stays_in_place()
    {
        Assert.Equal(4, MessageRows.First(Rows, 450));
        Assert.Equal(5, MessageRows.First(Rows, 500));
        Assert.Equal(-1, MessageRows.First(Rows, 1000));
    }
}
